// LiTer Windows — Multi-Module Project CRUD Modal (Docker Compose Generator)
// Includes lean Quick Presets, PHP 8.3 + SQLite, smart dependency hints & port conflict detection.
// License: GNU GPLv3

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace LiTerWindows
{
    internal sealed class ProjectModuleDef
    {
        public string Id;
        public string DisplayName;
        public string Hint;
        public string Image;
        public int DefaultPort;
        public bool DefaultChecked;
    }

    internal static class ProjectModuleCatalog
    {
        public static readonly List<ProjectModuleDef> Modules = new List<ProjectModuleDef>
        {
            new ProjectModuleDef { Id = "php",        DisplayName = "PHP 8.3 (Apache+SQLite)", Hint = "Built-in Apache + SQLite (tanpa Nginx)", Image = "php:8.3-apache",         DefaultPort = 8080, DefaultChecked = true },
            new ProjectModuleDef { Id = "sqliteweb",  DisplayName = "SQLite Web UI",           Hint = "UI browser untuk file database.sqlite",   Image = "coleifer/sqlite-web",    DefaultPort = 8083 },
            new ProjectModuleDef { Id = "nginx",      DisplayName = "Nginx (Web Server)",      Hint = "Web server statis / reverse proxy",       Image = "nginx:alpine",           DefaultPort = 8088 },
            new ProjectModuleDef { Id = "nodejs",     DisplayName = "Node.js 22 (App)",        Hint = "Built-in HTTP server + SQLite",           Image = "node:22-alpine",         DefaultPort = 3000 },
            new ProjectModuleDef { Id = "python",     DisplayName = "Python 3.12 (App)",       Hint = "Built-in HTTP server + SQLite",           Image = "python:3.12-alpine",     DefaultPort = 8000 },
            new ProjectModuleDef { Id = "mysql",      DisplayName = "MySQL 8 (Database)",      Hint = "Server database relasional",              Image = "mysql:8",                DefaultPort = 3306 },
            new ProjectModuleDef { Id = "mariadb",    DisplayName = "MariaDB 11 (Database)",   Hint = "Database ringan (kompatibel MySQL)",      Image = "mariadb:11",             DefaultPort = 3307 },
            new ProjectModuleDef { Id = "postgres",   DisplayName = "PostgreSQL 16 (DB)",      Hint = "Database relasional modern",              Image = "postgres:16-alpine",     DefaultPort = 5432 },
            new ProjectModuleDef { Id = "redis",      DisplayName = "Redis 7 (Cache/Queue)",   Hint = "In-memory cache & message broker",        Image = "redis:7-alpine",         DefaultPort = 6379 },
            new ProjectModuleDef { Id = "wordpress",  DisplayName = "WordPress (Apache)",      Hint = "Built-in Apache — butuh MariaDB/MySQL",   Image = "wordpress:latest",       DefaultPort = 8085 },
            new ProjectModuleDef { Id = "phpmyadmin", DisplayName = "phpMyAdmin (Opsional)",   Hint = "Web UI opsional — butuh MySQL/MariaDB",   Image = "phpmyadmin:latest",      DefaultPort = 8081 },
            new ProjectModuleDef { Id = "adminer",    DisplayName = "Adminer (Opsional)",      Hint = "Web UI ringan untuk MySQL/Postgres/dll",  Image = "adminer:latest",         DefaultPort = 8082 },
            new ProjectModuleDef { Id = "n8n",        DisplayName = "n8n (Automation)",        Hint = "Workflow automation (built-in UI)",       Image = "n8nio/n8n:latest",       DefaultPort = 5678 },
            new ProjectModuleDef { Id = "mailpit",    DisplayName = "Mailpit (Email Tester)",  Hint = "SMTP & Web UI testing email lokal",       Image = "axllent/mailpit:latest", DefaultPort = 8025 }
        };
    }

    internal sealed class ContainerModalForm : Form
    {
        private static readonly Color BgDark = Color.FromArgb(18, 18, 22);
        private static readonly Color CardBg = Color.FromArgb(27, 28, 34);
        private static readonly Color BorderCol = Color.FromArgb(46, 49, 61);
        private static readonly Color TextPrimary = Color.FromArgb(228, 230, 235);
        private static readonly Color TextMuted = Color.FromArgb(142, 149, 168);
        private static readonly Color AccentGreen = Color.FromArgb(80, 250, 123);
        private static readonly Color AccentBlue = Color.FromArgb(122, 162, 247);
        private static readonly Color AccentAmber = Color.FromArgb(224, 175, 104);
        private static readonly Color AccentRed = Color.FromArgb(247, 118, 142);
        private static readonly Color InputBg = Color.FromArgb(13, 14, 18);

        private sealed class ModuleRowUi
        {
            public ProjectModuleDef Def;
            public CheckBox Chk;
            public NumericUpDown NumPort;
        }

        private readonly List<ModuleRowUi> rows = new List<ModuleRowUi>();
        private readonly Dictionary<int, string> usedPorts;
        private readonly ToolTip toolTip = new ToolTip();

        private TextBox txtProjectName;
        private TextBox txtDbName;
        private TextBox txtDbPass;
        private TextBox txtYaml;
        private Label lblDepHint;
        private Label lblPortWarning;

        private readonly bool editMode;
        private readonly bool lockFolderName;
        private bool suppressAutoYaml;

        public string StackName { get; private set; }
        public string ComposeYaml { get; private set; }
        public bool RunAfterSave { get; private set; }
        public bool HasNginx { get; private set; }
        public bool HasPhp { get; private set; }
        public bool HasSqlite { get; private set; }
        public bool HasAppFolder { get; private set; }

        public ContainerModalForm(string existingName, string existingYaml, Dictionary<int, string> existingUsedPorts)
        {
            usedPorts = existingUsedPorts ?? new Dictionary<int, string>();
            lockFolderName = !string.IsNullOrWhiteSpace(existingName);
            // If folder exists but has no compose YAML yet (Empty Project), let user pick modules!
            editMode = lockFolderName && !string.IsNullOrWhiteSpace(existingYaml);
            Text = editMode
                ? "Edit Project — " + existingName
                : (lockFolderName ? "Setup Empty Project — " + existingName : "Create Project (Pilih Multi-Modul Docker)");
            Size = new Size(920, 680);
            MinimumSize = new Size(880, 640);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = BgDark;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9f);

            BuildForm();
            HandleCreated += (s, e) => NativeUi.ApplyDarkTitleBar(Handle);

            if (editMode)
            {
                suppressAutoYaml = true;
                txtProjectName.Text = existingName;
                txtProjectName.ReadOnly = true;
                foreach (var r in rows)
                {
                    r.Chk.Checked = false;
                    r.Chk.Enabled = false;
                    r.NumPort.Enabled = false;
                }
                txtYaml.Text = existingYaml.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                suppressAutoYaml = false;
                ValidatePorts();
            }
            else
            {
                if (lockFolderName)
                {
                    suppressAutoYaml = true;
                    txtProjectName.Text = existingName;
                    txtProjectName.ReadOnly = true;
                    suppressAutoYaml = false;
                }
                AutoAvoidUsedPorts();
                RegenerateYaml();
                ValidateDependencies();
                ValidatePorts();
            }
        }

        private void BuildForm()
        {
            // 1. Top Project Settings + Quick Presets Bar
            var topCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = editMode ? 72 : 112,
                BackColor = CardBg,
                Padding = new Padding(16, 10, 16, 10)
            };

            var lblName = MakeLabel("Nama Project (folder di containers\\):", 16, 10);
            txtProjectName = MakeInput(16, 30, 230, "my-project");
            txtProjectName.TextChanged += (s, e) => OnFieldChanged();

            var lblDbName = MakeLabel("Database Name (jika pilih DB):", 268, 10);
            txtDbName = MakeInput(268, 30, 160, "app_db");
            txtDbName.TextChanged += (s, e) => OnFieldChanged();

            var lblDbPass = MakeLabel("DB Root Password:", 448, 10);
            txtDbPass = MakeInput(448, 30, 170, "liter123");
            txtDbPass.TextChanged += (s, e) => OnFieldChanged();

            var lblNet = new Label
            {
                Text = "Semua modul otomatis terhubung\ndalam 1 network (app-net)",
                Location = new Point(640, 24),
                AutoSize = true,
                ForeColor = AccentBlue,
                Font = new Font("Segoe UI", 8f)
            };

            topCard.Controls.AddRange(new Control[] {
                lblName, txtProjectName, lblDbName, txtDbName, lblDbPass, txtDbPass, lblNet
            });

            if (!editMode)
            {
                var presetBar = new FlowLayoutPanel
                {
                    Location = new Point(14, 68),
                    Size = new Size(870, 34),
                    FlowDirection = FlowDirection.LeftToRight,
                    WrapContents = false,
                    BackColor = CardBg
                };

                var lblPreset = new Label
                {
                    Text = "Quick Preset:",
                    ForeColor = TextMuted,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    AutoSize = true,
                    Padding = new Padding(0, 6, 6, 0)
                };

                var pPhpSqlite = MakePresetBtn("PHP + SQLite", new[] { "php", "sqliteweb" }, "php-sqlite-app");
                var pPhpMysql  = MakePresetBtn("PHP + MySQL", new[] { "php", "mysql" }, "php-mysql-app");
                var pWordpress = MakePresetBtn("WordPress", new[] { "wordpress", "mariadb" }, "wordpress-site");
                var pNodePg    = MakePresetBtn("Node + Postgres + Redis", new[] { "nodejs", "postgres", "redis" }, "node-api");
                var pClear     = MakeBtn("Reset", Color.FromArgb(38, 41, 52), TextMuted, 64, 28);
                pClear.Click += (s, e) => ApplyPreset(new string[0], "my-project");

                presetBar.Controls.AddRange(new Control[] {
                    lblPreset, pPhpSqlite, pPhpMysql, pWordpress, pNodePg, pClear
                });
                topCard.Controls.Add(presetBar);
            }

            // 2. Center Split: Left = Multi-Module Checklist + Hints + Ports, Right = Live docker-compose.yml Preview
            var centerPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 10, 14, 10),
                BackColor = BgDark
            };

            var leftPanel = new Panel
            {
                Dock = DockStyle.Left,
                Width = 395,
                BackColor = CardBg,
                Padding = new Padding(10, 8, 10, 8)
            };

            var lblModHeader = new Label
            {
                Text = editMode ? "EDIT YAML LANGSUNG DI KANAN →" : "CENTANG MODUL & ATUR HOST PORT:",
                Dock = DockStyle.Top,
                Height = 22,
                ForeColor = AccentGreen,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold)
            };

            var modScroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = CardBg
            };

            int y = 4;
            foreach (var def in ProjectModuleCatalog.Modules)
            {
                var rowPanel = new Panel
                {
                    Location = new Point(0, y),
                    Size = new Size(355, 42),
                    BackColor = CardBg
                };

                var chk = new CheckBox
                {
                    Text = def.DisplayName,
                    Checked = def.DefaultChecked,
                    Location = new Point(4, 2),
                    Size = new Size(255, 20),
                    ForeColor = TextPrimary,
                    Font = new Font("Segoe UI", 8.8f, FontStyle.Bold)
                };

                var lblHint = new Label
                {
                    Text = def.Hint,
                    Location = new Point(22, 22),
                    Size = new Size(245, 16),
                    ForeColor = TextMuted,
                    Font = new Font("Segoe UI", 7.5f)
                };

                var num = new NumericUpDown
                {
                    Location = new Point(272, 8),
                    Size = new Size(76, 24),
                    Minimum = 1,
                    Maximum = 65535,
                    Value = def.DefaultPort,
                    BackColor = InputBg,
                    ForeColor = AccentGreen,
                    Enabled = def.DefaultChecked
                };

                toolTip.SetToolTip(chk, def.Hint + " (" + def.Image + ")");
                toolTip.SetToolTip(lblHint, def.Hint + " (" + def.Image + ")");

                chk.CheckedChanged += (s, e) =>
                {
                    num.Enabled = chk.Checked;
                    OnFieldChanged();
                };
                num.ValueChanged += (s, e) => OnFieldChanged();

                rowPanel.Controls.Add(chk);
                rowPanel.Controls.Add(lblHint);
                rowPanel.Controls.Add(num);
                modScroll.Controls.Add(rowPanel);

                rows.Add(new ModuleRowUi { Def = def, Chk = chk, NumPort = num });
                y += 43;
            }

            leftPanel.Controls.Add(modScroll);
            leftPanel.Controls.Add(lblModHeader);

            var rightPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 0, 0, 0),
                BackColor = BgDark
            };

            var lblYaml = new Label
            {
                Text = "PREVIEW / EDIT DOCKER-COMPOSE.YML (AUTO-GENERATED):",
                Dock = DockStyle.Top,
                Height = 22,
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold)
            };

            txtYaml = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                AcceptsTab = true,
                BackColor = InputBg,
                ForeColor = Color.FromArgb(205, 214, 244),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9f)
            };
            txtYaml.TextChanged += (s, e) => { if (editMode) ValidatePorts(); };

            lblDepHint = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                ForeColor = AccentAmber,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Text = "",
                Padding = new Padding(0, 4, 0, 0)
            };

            lblPortWarning = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                ForeColor = AccentRed,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Text = "",
                Padding = new Padding(0, 2, 0, 0)
            };

            rightPanel.Controls.Add(txtYaml);
            rightPanel.Controls.Add(lblYaml);
            rightPanel.Controls.Add(lblDepHint);
            rightPanel.Controls.Add(lblPortWarning);

            centerPanel.Controls.Add(rightPanel);
            centerPanel.Controls.Add(leftPanel);

            // 3. Bottom Action Bar
            var bottomBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 58,
                BackColor = CardBg,
                Padding = new Padding(16, 10, 16, 10)
            };

            var btnSaveAndRun = MakeBtn("💾 Simpan & ▶ Run Project", Color.FromArgb(35, 134, 54), Color.White, 210, 36);
            btnSaveAndRun.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnSaveAndRun.Location = new Point(16, 11);
            btnSaveAndRun.Click += (s, e) => Submit(true);

            var btnSaveOnly = MakeBtn("💾 Simpan Saja", Color.FromArgb(38, 41, 52), AccentGreen, 135, 36);
            btnSaveOnly.Location = new Point(236, 11);
            btnSaveOnly.Click += (s, e) => Submit(false);

            var btnCancel = MakeBtn("Batal", Color.FromArgb(38, 41, 52), TextMuted, 95, 36);
            btnCancel.Location = new Point(790, 11);
            btnCancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            bottomBar.Controls.AddRange(new Control[] { btnSaveAndRun, btnSaveOnly, btnCancel });

            Controls.Add(centerPanel);
            Controls.Add(topCard);
            Controls.Add(bottomBar);
        }

        private Button MakePresetBtn(string label, string[] moduleIds, string suggestedName)
        {
            var b = MakeBtn(label, Color.FromArgb(38, 41, 52), AccentBlue, 0, 28);
            b.AutoSize = true;
            b.Padding = new Padding(8, 0, 8, 0);
            b.Margin = new Padding(0, 0, 6, 0);
            b.Click += (s, e) => ApplyPreset(moduleIds, suggestedName);
            return b;
        }

        private void ApplyPreset(string[] moduleIds, string suggestedName)
        {
            suppressAutoYaml = true;
            var set = new HashSet<string>(moduleIds);
            foreach (var r in rows)
            {
                bool on = set.Contains(r.Def.Id);
                r.Chk.Checked = on;
                r.NumPort.Enabled = on;
            }
            if (!lockFolderName && !string.IsNullOrEmpty(suggestedName))
                txtProjectName.Text = suggestedName;
            suppressAutoYaml = false;
            RegenerateYaml();
            ValidateDependencies();
            ValidatePorts();
        }

        private void OnFieldChanged()
        {
            if (suppressAutoYaml || editMode) return;
            RegenerateYaml();
            ValidateDependencies();
            ValidatePorts();
        }

        private void AutoAvoidUsedPorts()
        {
            suppressAutoYaml = true;
            var taken = new HashSet<int>(usedPorts.Keys);
            foreach (var r in rows)
            {
                int p = r.Def.DefaultPort;
                while (taken.Contains(p) && p < 65535) p++;
                r.NumPort.Value = p;
                taken.Add(p);
            }
            suppressAutoYaml = false;
        }

        private void ValidateDependencies()
        {
            if (editMode) { lblDepHint.Text = ""; return; }

            var on = new HashSet<string>();
            foreach (var r in rows) if (r.Chk.Checked) on.Add(r.Def.Id);

            bool hasSqlDb = on.Contains("mysql") || on.Contains("mariadb");
            bool hasAnyDb = hasSqlDb || on.Contains("postgres");
            bool hasAppEngine = on.Contains("php") || on.Contains("nodejs") || on.Contains("python");

            if (on.Contains("wordpress") && !hasSqlDb)
            {
                lblDepHint.ForeColor = AccentAmber;
                lblDepHint.Text = "💡 WordPress membutuhkan database — centang MariaDB 11 atau MySQL 8!";
            }
            else if (on.Contains("phpmyadmin") && !hasSqlDb)
            {
                lblDepHint.ForeColor = AccentAmber;
                lblDepHint.Text = "💡 phpMyAdmin membutuhkan MySQL 8 atau MariaDB 11.";
            }
            else if (on.Contains("adminer") && !hasAnyDb)
            {
                lblDepHint.ForeColor = AccentAmber;
                lblDepHint.Text = "💡 Adminer adalah UI database — centang MySQL, MariaDB, atau PostgreSQL.";
            }
            else if (on.Contains("sqliteweb") && !hasAppEngine)
            {
                lblDepHint.ForeColor = AccentAmber;
                lblDepHint.Text = "💡 SQLite berbasis file (.db) — pasangkan dengan PHP, Node.js, atau Python.";
            }
            else if (on.Contains("php") && on.Contains("nginx"))
            {
                lblDepHint.ForeColor = AccentBlue;
                lblDepHint.Text = "ℹ PHP 8.3 sudah membawa Apache sendiri (Nginx bersifat opsional).";
            }
            else if (on.Count > 0)
            {
                lblDepHint.ForeColor = AccentGreen;
                lblDepHint.Text = "✓ Kombinasi modul siap dijalankan (" + on.Count + " service dalam 1 network app-net).";
            }
            else
            {
                lblDepHint.Text = "";
            }
        }

        private List<string> ValidatePorts()
        {
            var conflicts = new List<string>();
            if (editMode)
            {
                foreach (Match pm in Regex.Matches(txtYaml.Text ?? "", @"""(\d+):\d+"""))
                {
                    int p;
                    if (int.TryParse(pm.Groups[1].Value, out p) && usedPorts.ContainsKey(p))
                        conflicts.Add("Port " + p + " sudah dipakai project '" + usedPorts[p] + "'");
                }
            }
            else
            {
                var seenInThisProject = new Dictionary<int, string>();
                foreach (var r in rows)
                {
                    if (!r.Chk.Checked)
                    {
                        r.NumPort.ForeColor = TextMuted;
                        continue;
                    }
                    int p = (int)r.NumPort.Value;
                    bool bad = false;
                    if (usedPorts.ContainsKey(p))
                    {
                        conflicts.Add("Port " + p + " (" + r.Def.Id + ") sudah dipakai project '" + usedPorts[p] + "'");
                        bad = true;
                    }
                    else if (seenInThisProject.ContainsKey(p))
                    {
                        conflicts.Add("Port " + p + " bentrok antara " + seenInThisProject[p] + " & " + r.Def.Id);
                        bad = true;
                    }
                    else
                    {
                        seenInThisProject[p] = r.Def.Id;
                    }
                    r.NumPort.ForeColor = bad ? AccentRed : AccentGreen;
                }
            }

            if (conflicts.Count > 0)
            {
                lblPortWarning.ForeColor = AccentRed;
                lblPortWarning.Text = "⚠ " + conflicts[0] + (conflicts.Count > 1 ? " (+" + (conflicts.Count - 1) + " lainnya)" : "");
            }
            else if (usedPorts.Count > 0)
            {
                lblPortWarning.ForeColor = AccentGreen;
                lblPortWarning.Text = "✓ Semua port aman (tidak bentrok dengan " + usedPorts.Count + " port container lain).";
            }
            else
            {
                lblPortWarning.Text = "";
            }
            return conflicts;
        }

        private void RegenerateYaml()
        {
            string proj = SanitizeName(txtProjectName.Text);
            if (string.IsNullOrEmpty(proj)) proj = "my-project";
            string dbName = string.IsNullOrWhiteSpace(txtDbName.Text) ? "app_db" : txtDbName.Text.Trim();
            string dbPass = string.IsNullOrWhiteSpace(txtDbPass.Text) ? "liter123" : txtDbPass.Text.Trim();

            var selected = new List<ModuleRowUi>();
            bool hasMysql = false, hasMariadb = false;
            foreach (var r in rows)
            {
                if (r.Chk.Checked)
                {
                    selected.Add(r);
                    if (r.Def.Id == "mysql") hasMysql = true;
                    if (r.Def.Id == "mariadb") hasMariadb = true;
                }
            }

            if (selected.Count == 0)
            {
                txtYaml.Text = "# Centang minimal 1 modul di sebelah kiri atau pilih Quick Preset di atas.";
                return;
            }

            string linkedDbHost = hasMysql ? "mysql" : (hasMariadb ? "mariadb" : null);

            var sb = new StringBuilder();
            sb.AppendLine("services:");
            foreach (var r in selected)
            {
                int port = (int)r.NumPort.Value;
                string cname = "liter-" + proj + "-" + r.Def.Id;
                switch (r.Def.Id)
                {
                    case "php":
                        sb.AppendLine("  php:");
                        sb.AppendLine("    image: php:8.3-apache");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":80\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./app:/var/www/html");
                        sb.AppendLine("      - ./data:/var/www/data");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "sqliteweb":
                        sb.AppendLine("  sqliteweb:");
                        sb.AppendLine("    image: coleifer/sqlite-web:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    environment:");
                        sb.AppendLine("      SQLITE_DATABASE: \"database.sqlite\"");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":8080\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./data:/data");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "nginx":
                        sb.AppendLine("  nginx:");
                        sb.AppendLine("    image: nginx:alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":80\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./html:/usr/share/nginx/html");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "nodejs":
                        sb.AppendLine("  nodejs:");
                        sb.AppendLine("    image: node:22-alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    working_dir: /app");
                        sb.AppendLine("    command: [\"sh\", \"-c\", \"node -e \\\"require('http').createServer((req,res)=>res.end('LiTer Node.js Ready!')).listen(3000)\\\"\"]");
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":3000\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./app:/app");
                        sb.AppendLine("      - ./data:/data");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "python":
                        sb.AppendLine("  python:");
                        sb.AppendLine("    image: python:3.12-alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    working_dir: /app");
                        sb.AppendLine("    command: [\"python\", \"-m\", \"http.server\", \"8000\"]");
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":8000\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./app:/app");
                        sb.AppendLine("      - ./data:/data");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "mysql":
                        sb.AppendLine("  mysql:");
                        sb.AppendLine("    image: mysql:8");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    environment:");
                        sb.AppendLine("      MYSQL_ROOT_PASSWORD: \"" + dbPass + "\"");
                        sb.AppendLine("      MYSQL_DATABASE: \"" + dbName + "\"");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":3306\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./data/mysql:/var/lib/mysql");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "mariadb":
                        sb.AppendLine("  mariadb:");
                        sb.AppendLine("    image: mariadb:11");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    environment:");
                        sb.AppendLine("      MARIADB_ROOT_PASSWORD: \"" + dbPass + "\"");
                        sb.AppendLine("      MARIADB_DATABASE: \"" + dbName + "\"");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":3306\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./data/mariadb:/var/lib/mysql");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "postgres":
                        sb.AppendLine("  postgres:");
                        sb.AppendLine("    image: postgres:16-alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    environment:");
                        sb.AppendLine("      POSTGRES_USER: \"postgres\"");
                        sb.AppendLine("      POSTGRES_PASSWORD: \"" + dbPass + "\"");
                        sb.AppendLine("      POSTGRES_DB: \"" + dbName + "\"");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":5432\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./data/postgres:/var/lib/postgresql/data");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "redis":
                        sb.AppendLine("  redis:");
                        sb.AppendLine("    image: redis:7-alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    command: [\"redis-server\", \"--appendonly\", \"yes\"]");
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":6379\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./data/redis:/data");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "phpmyadmin":
                        sb.AppendLine("  phpmyadmin:");
                        sb.AppendLine("    image: phpmyadmin:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        if (linkedDbHost != null)
                        {
                            sb.AppendLine("    depends_on: [" + linkedDbHost + "]");
                            sb.AppendLine("    environment:");
                            sb.AppendLine("      PMA_HOST: \"" + linkedDbHost + "\"");
                            sb.AppendLine("      PMA_ARBITRARY: \"1\"");
                        }
                        else
                        {
                            sb.AppendLine("    environment:");
                            sb.AppendLine("      PMA_ARBITRARY: \"1\"");
                        }
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":80\"");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "adminer":
                        sb.AppendLine("  adminer:");
                        sb.AppendLine("    image: adminer:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":8080\"");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "wordpress":
                        sb.AppendLine("  wordpress:");
                        sb.AppendLine("    image: wordpress:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        if (linkedDbHost != null)
                        {
                            sb.AppendLine("    depends_on: [" + linkedDbHost + "]");
                            sb.AppendLine("    environment:");
                            sb.AppendLine("      WORDPRESS_DB_HOST: \"" + linkedDbHost + ":3306\"");
                            sb.AppendLine("      WORDPRESS_DB_USER: \"root\"");
                            sb.AppendLine("      WORDPRESS_DB_PASSWORD: \"" + dbPass + "\"");
                            sb.AppendLine("      WORDPRESS_DB_NAME: \"" + dbName + "\"");
                        }
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":80\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./wp_html:/var/www/html");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "n8n":
                        sb.AppendLine("  n8n:");
                        sb.AppendLine("    image: n8nio/n8n:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":5678\"");
                        sb.AppendLine("    volumes:");
                        sb.AppendLine("      - ./data/n8n:/home/node/.n8n");
                        sb.AppendLine("    networks: [app-net]");
                        break;

                    case "mailpit":
                        sb.AppendLine("  mailpit:");
                        sb.AppendLine("    image: axllent/mailpit:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports:");
                        sb.AppendLine("      - \"" + port + ":8025\"");
                        sb.AppendLine("      - \"1025:1025\"");
                        sb.AppendLine("    networks: [app-net]");
                        break;
                }
                sb.AppendLine();
            }

            sb.AppendLine("networks:");
            sb.AppendLine("  app-net:");
            sb.AppendLine("    driver: bridge");

            txtYaml.Text = sb.ToString().Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        }

        private void Submit(bool runNow)
        {
            string cleanName = SanitizeName(txtProjectName.Text);
            if (string.IsNullOrEmpty(cleanName))
            {
                MessageBox.Show("Nama project tidak boleh kosong (gunakan huruf/angka/strip).", "Validasi",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(txtYaml.Text) || txtYaml.Text.TrimStart().StartsWith("#"))
            {
                MessageBox.Show("Pilih minimal 1 modul atau isi docker-compose.yml terlebih dahulu.", "Validasi",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var conflicts = ValidatePorts();
            if (conflicts.Count > 0)
            {
                var ans = MessageBox.Show(
                    "Terdeteksi bentrok port:\n• " + string.Join("\n• ", conflicts.ToArray()) + "\n\nTetap simpan dengan port ini?",
                    "Peringatan Port Terpakai",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (ans != DialogResult.Yes) return;
            }

            bool nginx = false, php = false, sqlite = false, appDir = false;
            foreach (var r in rows)
            {
                if (r.Chk.Checked)
                {
                    if (r.Def.Id == "nginx") nginx = true;
                    if (r.Def.Id == "php") { php = true; appDir = true; }
                    if (r.Def.Id == "sqliteweb") sqlite = true;
                    if (r.Def.Id == "nodejs" || r.Def.Id == "python") appDir = true;
                }
            }

            StackName = cleanName;
            ComposeYaml = txtYaml.Text.Replace("\r\n", "\n");
            RunAfterSave = runNow;
            HasNginx = nginx;
            HasPhp = php;
            HasSqlite = sqlite;
            HasAppFolder = appDir;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static string SanitizeName(string raw)
        {
            return Regex.Replace((raw ?? "").Trim().ToLowerInvariant(), @"[^a-z0-9\-_]", "");
        }

        private Label MakeLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5f)
            };
        }

        private TextBox MakeInput(int x, int y, int w, string initial)
        {
            return new TextBox
            {
                Location = new Point(x, y),
                Size = new Size(w, 26),
                Text = initial,
                BackColor = InputBg,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private Button MakeBtn(string text, Color bg, Color fg, int w, int h)
        {
            var b = new Button
            {
                Text = text,
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(w, h),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = BorderCol;
            b.FlatAppearance.BorderSize = 1;
            return b;
        }
    }
}
