// LiTer Windows — Create / Edit Project Modal (Wizard Terpandu & Mode Manual + Live Build Console)
// Responsive Dock + TableLayoutPanel UI using ModernUi primitives (DPI-safe, UseMnemonic=false).
// License: GNU GPLv3

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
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
        public int ContainerPort;
        public bool IsDatabase;
    }

    internal sealed class TechStackTemplate
    {
        public string Id;
        public string Title;
        public string Subtitle;
        public string DefaultProjectName;
        public string[] CoreModules;
        public string[] OptionalModules;
        public bool NeedsSqlDb;
        public bool IsCustom;
    }

    internal static class ProjectModuleCatalog
    {
        public static readonly Dictionary<string, ProjectModuleDef> ById = new Dictionary<string, ProjectModuleDef>
        {
            { "php",        new ProjectModuleDef { Id = "php",        DisplayName = "PHP 8.3 (Apache+SQLite)", Hint = "Web PHP + Apache + SQLite",             Image = "php:8.3-apache",         DefaultPort = 8080, ContainerPort = 80 } },
            { "nodejs",     new ProjectModuleDef { Id = "nodejs",     DisplayName = "Node.js 22 (App)",        Hint = "Runtime Node.js HTTP server",           Image = "node:22-alpine",         DefaultPort = 3000, ContainerPort = 3000 } },
            { "python",     new ProjectModuleDef { Id = "python",     DisplayName = "Python 3.12 (App)",       Hint = "HTTP server Python 3.12",               Image = "python:3.12-alpine",     DefaultPort = 8000, ContainerPort = 8000 } },
            { "wordpress",  new ProjectModuleDef { Id = "wordpress",  DisplayName = "WordPress (Apache)",      Hint = "CMS WordPress siap pakai",              Image = "wordpress:latest",       DefaultPort = 8085, ContainerPort = 80 } },
            { "nginx",      new ProjectModuleDef { Id = "nginx",      DisplayName = "Nginx (Web Server)",      Hint = "Static HTML / reverse proxy",           Image = "nginx:alpine",           DefaultPort = 8088, ContainerPort = 80 } },
            { "n8n",        new ProjectModuleDef { Id = "n8n",        DisplayName = "n8n (Automation)",        Hint = "Workflow automation self-hosted",       Image = "n8nio/n8n:latest",       DefaultPort = 5678, ContainerPort = 5678 } },
            { "openwebui",  new ProjectModuleDef { Id = "openwebui",  DisplayName = "Open WebUI (AI Chat UI)", Hint = "ChatGPT UI lokal -> Ollama Portable",   Image = "ghcr.io/open-webui/open-webui:main", DefaultPort = 3080, ContainerPort = 8080 } },
            { "mariadb",    new ProjectModuleDef { Id = "mariadb",    DisplayName = "MariaDB 11 (Database)",   Hint = "Database SQL ringan (kompatibel MySQL)",Image = "mariadb:11",             DefaultPort = 3307, ContainerPort = 3306, IsDatabase = true } },
            { "mysql",      new ProjectModuleDef { Id = "mysql",      DisplayName = "MySQL 8 (Database)",      Hint = "Server database MySQL 8",               Image = "mysql:8",                DefaultPort = 3306, ContainerPort = 3306, IsDatabase = true } },
            { "postgres",   new ProjectModuleDef { Id = "postgres",   DisplayName = "PostgreSQL 16 (DB)",      Hint = "Database relasional modern",            Image = "postgres:16-alpine",     DefaultPort = 5432, ContainerPort = 5432, IsDatabase = true } },
            { "redis",      new ProjectModuleDef { Id = "redis",      DisplayName = "Redis 7 (Cache/Queue)",   Hint = "In-memory cache & queue",               Image = "redis:7-alpine",         DefaultPort = 6379, ContainerPort = 6379, IsDatabase = true } },
            { "sqliteweb",  new ProjectModuleDef { Id = "sqliteweb",  DisplayName = "SQLite Web UI",           Hint = "Kelola database.sqlite di browser",     Image = "coleifer/sqlite-web",    DefaultPort = 8083, ContainerPort = 8080 } },
            { "adminer",    new ProjectModuleDef { Id = "adminer",    DisplayName = "Adminer (DB Web UI)",     Hint = "1 Web UI untuk MySQL/MariaDB/Postgres", Image = "adminer:latest",         DefaultPort = 8082, ContainerPort = 8080 } },
            { "phpmyadmin", new ProjectModuleDef { Id = "phpmyadmin", DisplayName = "phpMyAdmin (MySQL UI)",   Hint = "Web UI khusus MySQL / MariaDB",         Image = "phpmyadmin:latest",      DefaultPort = 8081, ContainerPort = 80 } },
            { "mailpit",    new ProjectModuleDef { Id = "mailpit",    DisplayName = "Mailpit (Email Tester)",  Hint = "Tangkap email testing SMTP lokal",      Image = "axllent/mailpit:latest", DefaultPort = 8025, ContainerPort = 8025 } }
        };

        public static readonly List<TechStackTemplate> Stacks = new List<TechStackTemplate>
        {
            new TechStackTemplate
            {
                Id = "php-sqlite",
                Title = "🐘 PHP 8.3 + SQLite",
                Subtitle = "Web PHP + Apache + SQLite Web UI. Cocok untuk mulai cepat tanpa server DB.",
                DefaultProjectName = "php-sqlite-app",
                CoreModules = new[] { "php", "sqliteweb" },
                OptionalModules = new[] { "mailpit", "redis" },
                NeedsSqlDb = false
            },
            new TechStackTemplate
            {
                Id = "php-mysql",
                Title = "🐬 PHP 8.3 + MySQL + Adminer",
                Subtitle = "Stack PHP klasik dengan MySQL 8 dan Adminer untuk kelola tabel SQL.",
                DefaultProjectName = "php-mysql-app",
                CoreModules = new[] { "php", "mysql", "adminer" },
                OptionalModules = new[] { "phpmyadmin", "redis", "mailpit" },
                NeedsSqlDb = true
            },
            new TechStackTemplate
            {
                Id = "wordpress",
                Title = "📝 WordPress + MariaDB",
                Subtitle = "CMS WordPress lengkap dengan database MariaDB yang otomatis tersambung.",
                DefaultProjectName = "wordpress-site",
                CoreModules = new[] { "wordpress", "mariadb" },
                OptionalModules = new[] { "phpmyadmin", "adminer", "mailpit" },
                NeedsSqlDb = true
            },
            new TechStackTemplate
            {
                Id = "node-pg",
                Title = "🟢 Node.js 22 + Postgres + Redis",
                Subtitle = "Backend API Node.js modern dengan PostgreSQL 16 & cache Redis 7.",
                DefaultProjectName = "node-api",
                CoreModules = new[] { "nodejs", "postgres", "redis" },
                OptionalModules = new[] { "adminer", "mailpit" },
                NeedsSqlDb = true
            },
            new TechStackTemplate
            {
                Id = "python-pg",
                Title = "🐍 Python 3.12 + PostgreSQL",
                Subtitle = "App/otomasi Python 3.12 dengan database PostgreSQL 16.",
                DefaultProjectName = "python-app",
                CoreModules = new[] { "python", "postgres" },
                OptionalModules = new[] { "redis", "adminer" },
                NeedsSqlDb = true
            },
            new TechStackTemplate
            {
                Id = "n8n",
                Title = "⚡ n8n Automation",
                Subtitle = "Platform otomasi workflow self-hosted (siap sambung ke Ollama Portable).",
                DefaultProjectName = "n8n-automation",
                CoreModules = new[] { "n8n" },
                OptionalModules = new[] { "postgres", "redis", "openwebui" },
                NeedsSqlDb = false
            },
            new TechStackTemplate
            {
                Id = "openwebui",
                Title = "🤖 Open WebUI (AI Chat Lokal)",
                Subtitle = "Antarmuka web ala ChatGPT yang langsung terhubung ke Ollama Portable (:11434).",
                DefaultProjectName = "ai-chat",
                CoreModules = new[] { "openwebui" },
                OptionalModules = new[] { "n8n", "postgres", "redis" },
                NeedsSqlDb = false
            },
            new TechStackTemplate
            {
                Id = "custom",
                Title = "🐳 Custom Image (Docker Hub)",
                Subtitle = "Gunakan image bebas dari hub.docker.com + opsional DB/Redis.",
                DefaultProjectName = "custom-app",
                CoreModules = new string[0],
                OptionalModules = new[] { "mariadb", "postgres", "redis" },
                NeedsSqlDb = false,
                IsCustom = true
            }
        };
    }

    internal sealed class ContainerModalForm : Form
    {
        private sealed class StepModuleRow
        {
            public ProjectModuleDef Def;
            public CheckBox Chk;
            public NumericUpDown NumPort;
        }

        private readonly Dictionary<int, string> usedPorts;
        private readonly Dictionary<string, int> allocatedPorts = new Dictionary<string, int>();
        private readonly bool editMode;
        private readonly bool lockFolderName;

        private Panel stepBar;
        private readonly Label[] stepLabels = new Label[4];
        private Panel pageChoose;
        private Panel pageWiz1;
        private Panel pageWiz2;
        private Panel pageWiz3;
        private Panel pageBuild;
        private Panel pageManual;

        private TechStackTemplate selectedStack = ProjectModuleCatalog.Stacks[0];
        private readonly List<RoundedPanel> stackCards = new List<RoundedPanel>();
        private TextBox txtWizName;
        private TextBox txtWizDbName;
        private TextBox txtWizDbPass;
        private Panel pnlWizDbBox;
        private RoundedPanel pnlWizCustomBox;
        private TextBox txtCustomImg;
        private NumericUpDown numCustomHostPort;
        private NumericUpDown numCustomContPort;
        private TextBox txtCustomVol;
        private TextBox txtCustomEnv;
        private Panel pnlWizModules;
        private Label lblWiz2Note;
        private Label lblWiz2PortWarn;
        private readonly List<StepModuleRow> wizRows = new List<StepModuleRow>();

        private TextBox txtReviewSummary;
        private TextBox txtReviewYaml;
        private ModernButton btnToggleReviewYaml;
        private ModernButton btnCopyConn;
        private Label lblReviewPortWarn;
        private bool showingReviewYaml;
        private string lastConnSnippet = "";

        private Label lblBuildTitle;
        private ProgressBar buildProgress;
        private TextBox txtBuildLog;
        private ModernButton btnBuildOpenBrowser;
        private ModernButton btnBuildBack;
        private ModernButton btnBuildDone;
        private bool buildInProgress;
        private string returnPageOnBuildFail = "wiz3";
        private int primaryHttpPort;

        private TextBox txtManualName;
        private TextBox txtManualYaml;
        private Label lblManualPortWarn;
        private ModernButton btnManualBackMode;

        public string StackName { get; private set; }
        public string ComposeYaml { get; private set; }
        public bool RunAfterSave { get; private set; }
        public bool BuildAlreadyCompleted { get; private set; }
        public bool HasNginx { get; private set; }
        public bool HasPhp { get; private set; }
        public bool HasSqlite { get; private set; }
        public bool HasAppFolder { get; private set; }

        public ContainerModalForm(string existingName, string existingYaml, Dictionary<int, string> existingUsedPorts, string presetStackId = null)
        {
            usedPorts = existingUsedPorts ?? new Dictionary<int, string>();
            lockFolderName = !string.IsNullOrWhiteSpace(existingName);
            editMode = lockFolderName && !string.IsNullOrWhiteSpace(existingYaml);

            Text = editMode
                ? "Edit Project — " + existingName
                : (lockFolderName ? "Setup Empty Project — " + existingName : "Create Project — LiTer Docker Builder");
            Size = new Size(940, 640);
            MinimumSize = new Size(820, 560);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9.5f);
            DoubleBuffered = true;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            ComputeSafeInitialPorts();
            BuildShell();
            HandleCreated += (s, e) => NativeUi.ApplyDarkTitleBar(Handle);

            if (editMode)
            {
                txtManualName.Text = existingName;
                txtManualName.ReadOnly = true;
                txtManualYaml.Text = existingYaml.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                btnManualBackMode.Visible = false;
                ShowPage("manual");
                ValidateManualPorts();
            }
            else
            {
                if (lockFolderName)
                {
                    txtWizName.Text = existingName;
                    txtWizName.ReadOnly = true;
                    txtManualName.Text = existingName;
                    txtManualName.ReadOnly = true;
                }
                if (!string.IsNullOrWhiteSpace(presetStackId))
                {
                    TechStackTemplate matched = null;
                    foreach (var st in ProjectModuleCatalog.Stacks)
                    {
                        if (st.Id.Equals(presetStackId, StringComparison.OrdinalIgnoreCase)) { matched = st; break; }
                    }
                    if (matched != null)
                    {
                        SelectStackCard(matched);
                        GoToWizStep2();
                    }
                    else ShowPage("choose");
                }
                else
                {
                    ShowPage("choose");
                }
            }
        }

        private void ComputeSafeInitialPorts()
        {
            var taken = new HashSet<int>(usedPorts.Keys);
            foreach (var kv in ProjectModuleCatalog.ById)
            {
                int p = kv.Value.DefaultPort;
                while (taken.Contains(p) && p < 65535) p++;
                allocatedPorts[kv.Key] = p;
                taken.Add(p);
            }
            int cp = 8090;
            while (taken.Contains(cp) && cp < 65535) cp++;
            allocatedPorts["custom"] = cp;
        }

        private void BuildShell()
        {
            stepBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(18, 0, 18, 0),
                Visible = false
            };
            stepBar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(pen, 0, stepBar.Height - 1, stepBar.Width, stepBar.Height - 1);
            };
            var stepTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = Theme.BgSidebar
            };
            for (int i = 0; i < 4; i++) stepTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            string[] titles = { "1. Pilih Tech Stack", "2. Template Standar", "3. Cek & Yakin", "4. Build & Jalankan" };
            for (int i = 0; i < 4; i++)
            {
                stepLabels[i] = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = titles[i],
                    UseMnemonic = false,
                    TextAlign = ContentAlignment.MiddleLeft,
                    ForeColor = Theme.TextMuted,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold)
                };
                stepTable.Controls.Add(stepLabels[i], i, 0);
            }
            stepBar.Controls.Add(stepTable);

            var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };
            pageChoose = BuildChoosePage();
            pageWiz1 = BuildWiz1Page();
            pageWiz2 = BuildWiz2Page();
            pageWiz3 = BuildWiz3Page();
            pageBuild = BuildStep4Page();
            pageManual = BuildManualPage();

            host.Controls.AddRange(new Control[] { pageManual, pageBuild, pageWiz3, pageWiz2, pageWiz1, pageChoose });
            Controls.Add(host);
            Controls.Add(stepBar);
        }

        private void ShowPage(string key)
        {
            pageChoose.Visible = key == "choose";
            pageWiz1.Visible = key == "wiz1";
            pageWiz2.Visible = key == "wiz2";
            pageWiz3.Visible = key == "wiz3";
            pageBuild.Visible = key == "build";
            pageManual.Visible = key == "manual";

            int stepIdx = key == "wiz1" ? 0 : (key == "wiz2" ? 1 : (key == "wiz3" ? 2 : (key == "build" ? 3 : -1)));
            stepBar.Visible = stepIdx >= 0;
            if (stepIdx >= 0)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (i < stepIdx) stepLabels[i].ForeColor = Theme.AccentGreen;
                    else if (i == stepIdx) stepLabels[i].ForeColor = Theme.AccentBlue;
                    else stepLabels[i].ForeColor = Theme.TextMuted;
                }
            }
        }

        // ---------------------------------------------------------------------
        // 0. Mode Chooser (100% Dock + TableLayoutPanel — never clips on high DPI)
        // ---------------------------------------------------------------------
        private Panel BuildChoosePage()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };

            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow, Padding = new Padding(26, 22, 26, 18) };

            var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Theme.BgWindow };
            var lblH = new Label
            {
                Dock = DockStyle.Top,
                Height = 32,
                Text = "Pilih Cara Membuat Project",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary
            };
            var lblSub = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Pemula disarankan pakai Wizard agar otomatis mendapat template standar & panduan koneksi.",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Theme.TextMuted
            };
            header.Controls.Add(lblSub);
            header.Controls.Add(lblH);

            var cardGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.BgWindow,
                Padding = new Padding(0, 10, 0, 8)
            };
            cardGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            cardGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            cardGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var cWiz = MakeModeCard(
                "🪄  Wizard Terpandu (Direkomendasikan)",
                Theme.AccentGreen,
                "Cocok untuk pemula & setup cepat tanpa ribet:\n\n" +
                "• Step 1: Pilih Tech Stack (PHP, WordPress, Node, Python, n8n)\n" +
                "• Step 2: Pakai template standar & port anti-bentrok\n" +
                "• Step 3: Cek modul & panduan koneksi sebelum jalan\n" +
                "• Step 4: Create + Build dengan log live di modal ini",
                "Mulai Wizard →",
                Theme.AccentGreenBg,
                Color.FromArgb(46, 160, 67),
                Color.White,
                () =>
                {
                    SelectStackCard(selectedStack);
                    ShowPage("wiz1");
                });
            cWiz.Margin = new Padding(0, 0, 10, 0);

            var cMan = MakeModeCard(
                "🛠  Mode Manual (Edit Compose Bebas)",
                Theme.AccentBlue,
                "Cocok jika kamu sudah terbiasa dengan Docker Compose:\n\n" +
                "• Langsung tulis atau paste docker-compose.yml sendiri\n" +
                "• Bebas menyusun multi-service atau image dari Docker Hub\n" +
                "• Tetap dilengkapi pengecekan bentrok port OS otomatis\n" +
                "• Bisa langsung Simpan Saja atau Simpan & Build Live",
                "Buka Mode Manual →",
                Theme.BtnSurface,
                Theme.BgCardHover,
                Theme.AccentBlue,
                () =>
                {
                    if (string.IsNullOrWhiteSpace(txtManualYaml.Text))
                        txtManualYaml.Text = DefaultManualYaml();
                    ValidateManualPorts();
                    ShowPage("manual");
                });
            cMan.Margin = new Padding(10, 0, 0, 0);

            cardGrid.Controls.Add(cWiz, 0, 0);
            cardGrid.Controls.Add(cMan, 1, 0);

            body.Controls.Add(cardGrid);
            body.Controls.Add(header);

            var foot = MakeFooterBar(
                null,
                null,
                MakeBtn("Batal", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 100, 34),
                null,
                null,
                () => { DialogResult = DialogResult.Cancel; Close(); }
            );

            p.Controls.Add(body);
            p.Controls.Add(foot);
            return p;
        }

        private RoundedPanel MakeModeCard(string title, Color accent, string desc, string btnText, Color btnBg, Color btnHover, Color btnFg, Action onClick)
        {
            var card = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = accent,
                Padding = new Padding(20, 18, 20, 18)
            };

            var lblT = new Label
            {
                Dock = DockStyle.Top,
                Height = 34,
                Text = title,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                ForeColor = accent
            };

            var lblD = new Label
            {
                Dock = DockStyle.Fill,
                Text = desc.Replace("\n", Environment.NewLine),
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9.2f),
                ForeColor = Theme.TextPrimary,
                Padding = new Padding(0, 8, 0, 8)
            };

            var btnRow = new Panel { Dock = DockStyle.Bottom, Height = 42, BackColor = Theme.BgCard };
            var btn = MakeBtn(btnText, btnBg, btnHover, btnFg, 210, 38);
            btn.BorderColor = btnBg == Theme.AccentGreenBg ? Color.Transparent : Theme.BorderSubtle;
            btn.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btn.Location = new Point(0, 2);
            btn.Click += (s, e) => onClick();
            btnRow.Controls.Add(btn);

            card.Controls.Add(lblD);
            card.Controls.Add(lblT);
            card.Controls.Add(btnRow);
            return card;
        }

        // ---------------------------------------------------------------------
        // 1. Wizard Step 1 — Pilih Tech Stack (2-column TableLayoutPanel)
        // ---------------------------------------------------------------------
        private Panel BuildWiz1Page()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };

            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow, Padding = new Padding(22, 14, 22, 10) };

            var top = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Theme.BgWindow };
            var lblTitle = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Pilih Tech Stack yang ingin kamu buat:",
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary
            };
            var nameFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgWindow,
                Padding = new Padding(0, 8, 0, 0)
            };
            var lblN = new Label
            {
                Text = "Nama Project:",
                UseMnemonic = false,
                AutoSize = true,
                ForeColor = Theme.TextMuted,
                Padding = new Padding(0, 5, 6, 0)
            };
            txtWizName = MakeInput(0, 0, 220, selectedStack.DefaultProjectName);
            txtWizName.Font = new Font("Consolas", 9.5f);
            nameFlow.Controls.AddRange(new Control[] { lblN, txtWizName });
            top.Controls.Add(lblTitle);
            top.Controls.Add(nameFlow);

            var scrollWrap = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.BgWindow, Padding = new Padding(0, 6, 0, 0) };
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                BackColor = Theme.BgWindow
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

            int idx = 0;
            foreach (var st in ProjectModuleCatalog.Stacks)
            {
                int row = idx / 2;
                int col = idx % 2;
                if (col == 0) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));

                var card = new RoundedPanel
                {
                    Dock = DockStyle.Fill,
                    FillColor = Theme.BgCard,
                    BorderColor = Theme.BorderSubtle,
                    TopAccentColor = Color.Transparent,
                    Margin = new Padding(col == 0 ? 0 : 6, 4, col == 0 ? 6 : 0, 6),
                    Padding = new Padding(14, 12, 14, 10),
                    Cursor = Cursors.Hand,
                    Tag = st
                };

                var lblC = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 26,
                    Text = st.Title,
                    UseMnemonic = false,
                    Font = new Font("Segoe UI", 10.2f, FontStyle.Bold),
                    ForeColor = Theme.TextPrimary,
                    Cursor = Cursors.Hand
                };
                var lblS = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = st.Subtitle,
                    UseMnemonic = false,
                    Font = new Font("Segoe UI", 8.5f),
                    ForeColor = Theme.TextMuted,
                    Cursor = Cursors.Hand
                };

                EventHandler pick = (s, e) => SelectStackCard(st);
                EventHandler pickNext = (s, e) => { SelectStackCard(st); GoToWizStep2(); };
                card.Click += pick; lblC.Click += pick; lblS.Click += pick;
                card.DoubleClick += pickNext; lblC.DoubleClick += pickNext; lblS.DoubleClick += pickNext;

                card.Controls.Add(lblS);
                card.Controls.Add(lblC);
                grid.Controls.Add(card, col, row);
                stackCards.Add(card);
                idx++;
            }

            scrollWrap.Controls.Add(grid);
            body.Controls.Add(scrollWrap);
            body.Controls.Add(top);

            var foot = MakeFooterBar(
                MakeBtn("← Kembali", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 115, 34),
                null,
                MakeBtn("Lanjut: Template Standar →", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 225, 34),
                () => ShowPage("choose"),
                null,
                () => GoToWizStep2()
            );

            p.Controls.Add(body);
            p.Controls.Add(foot);
            return p;
        }

        private void SelectStackCard(TechStackTemplate st)
        {
            selectedStack = st;
            if (!lockFolderName)
                txtWizName.Text = st.DefaultProjectName;
            foreach (var c in stackCards)
            {
                var item = (TechStackTemplate)c.Tag;
                bool active = item.Id == st.Id;
                c.FillColor = active ? Theme.BgCardHover : Theme.BgCard;
                c.BorderColor = active ? Theme.AccentGreen : Theme.BorderSubtle;
                c.TopAccentColor = active ? Theme.AccentGreen : Color.Transparent;
                c.Controls[1].ForeColor = active ? Theme.AccentGreen : Theme.TextPrimary;
                c.Invalidate();
            }
        }

        // ---------------------------------------------------------------------
        // 2. Wizard Step 2 — Standar Template & Pengaturan Dasar
        // ---------------------------------------------------------------------
        private Panel BuildWiz2Page()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow, Padding = new Padding(22, 12, 22, 8) };

            var header = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 96,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentBlue,
                Padding = new Padding(14, 12, 14, 10)
            };
            lblWiz2Note = new Label
            {
                Dock = DockStyle.Top,
                Height = 38,
                UseMnemonic = false,
                ForeColor = Theme.AccentBlue,
                Font = new Font("Segoe UI", 9f)
            };

            pnlWizDbBox = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 34,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgCard
            };
            var lDb = new Label { Text = "Nama DB:", UseMnemonic = false, AutoSize = true, ForeColor = Theme.TextMuted, Padding = new Padding(0, 5, 6, 0) };
            txtWizDbName = MakeInput(0, 0, 150, "app_db");
            var lPw = new Label { Text = "Password DB:", UseMnemonic = false, AutoSize = true, ForeColor = Theme.TextMuted, Padding = new Padding(16, 5, 6, 0) };
            txtWizDbPass = MakeInput(0, 0, 165, "liter123");
            pnlWizDbBox.Controls.AddRange(new Control[] { lDb, txtWizDbName, lPw, txtWizDbPass });

            header.Controls.Add(pnlWizDbBox);
            header.Controls.Add(lblWiz2Note);

            pnlWizCustomBox = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 138,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Padding = new Padding(14, 10, 14, 10),
                Visible = false
            };

            var customGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 2,
                BackColor = Theme.BgCard
            };
            customGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
            customGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16f));
            customGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16f));
            customGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22f));
            customGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            customGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

            txtCustomImg = MakeInput(0, 0, 260, "nginx:alpine");
            txtCustomImg.Dock = DockStyle.Fill;
            txtCustomImg.Font = new Font("Consolas", 9f);

            numCustomHostPort = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 1, Maximum = 65535, Value = allocatedPorts["custom"], BackColor = Theme.BgInput, ForeColor = Theme.AccentGreen };
            numCustomHostPort.ValueChanged += (s, e) => ValidateWiz2Ports();

            numCustomContPort = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 1, Maximum = 65535, Value = 80, BackColor = Theme.BgInput, ForeColor = Theme.TextPrimary };

            var btnHub = MakeBtn("🔍 Docker Hub", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 130, 30);
            btnHub.Dock = DockStyle.Bottom;
            btnHub.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo { FileName = "https://hub.docker.com/search?type=image", UseShellExecute = true }); } catch { }
            };

            txtCustomVol = MakeInput(0, 0, 220, "");
            txtCustomVol.Dock = DockStyle.Fill;
            txtCustomEnv = MakeInput(0, 0, 220, "TZ=Asia/Jakarta");
            txtCustomEnv.Dock = DockStyle.Fill;

            customGrid.Controls.Add(WrapField("Image:Tag (hub.docker.com):", txtCustomImg), 0, 0);
            customGrid.Controls.Add(WrapField("Port Host:", numCustomHostPort), 1, 0);
            customGrid.Controls.Add(WrapField("Port Container:", numCustomContPort), 2, 0);
            customGrid.Controls.Add(btnHub, 3, 0);
            var volCell = WrapField("Volume (opsional, cth: ./data/app:/data):", txtCustomVol);
            var envCell = WrapField("Env (opsional, KEY=VAL):", txtCustomEnv);
            customGrid.Controls.Add(volCell, 0, 1);
            customGrid.SetColumnSpan(envCell, 3);
            customGrid.Controls.Add(envCell, 1, 1);

            pnlWizCustomBox.Controls.Add(customGrid);

            pnlWizModules = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.BgWindow, Padding = new Padding(0, 8, 0, 4) };

            lblWiz2PortWarn = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 26,
                UseMnemonic = false,
                ForeColor = Theme.AccentGreen,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            body.Controls.Add(pnlWizModules);
            body.Controls.Add(pnlWizCustomBox);
            body.Controls.Add(header);
            body.Controls.Add(lblWiz2PortWarn);

            var foot = MakeFooterBar(
                MakeBtn("← Ganti Tech Stack", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 160, 34),
                null,
                MakeBtn("Lanjut: Cek Modul →", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 195, 34),
                () => ShowPage("wiz1"),
                null,
                () => GoToWizStep3()
            );

            p.Controls.Add(body);
            p.Controls.Add(foot);
            return p;
        }

        private Panel WrapField(string labelText, Control ctrl)
        {
            var cell = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgCard, Padding = new Padding(0, 0, 8, 2) };
            var lbl = new Label { Dock = DockStyle.Top, Height = 18, Text = labelText, UseMnemonic = false, ForeColor = Theme.TextMuted, Font = new Font("Segoe UI", 8f) };
            cell.Controls.Add(ctrl);
            cell.Controls.Add(lbl);
            return cell;
        }

        private void GoToWizStep2()
        {
            string proj = SanitizeName(txtWizName.Text);
            if (string.IsNullOrEmpty(proj))
            {
                MessageBox.Show("Isi Nama Project terlebih dahulu (huruf, angka, atau strip).", "Validasi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            txtWizName.Text = proj;

            lblWiz2Note.Text =
                "Template standar untuk [" + selectedStack.Title + "] — modul utama sudah dipilih otomatis.\n" +
                "File project disimpan di containers\\" + proj + "\\ dan semua service saling terhubung di network app-net.";

            pnlWizDbBox.Visible = selectedStack.NeedsSqlDb;
            pnlWizCustomBox.Visible = selectedStack.IsCustom;
            if (selectedStack.IsCustom)
                numCustomHostPort.Value = allocatedPorts["custom"];

            pnlWizModules.Controls.Clear();
            wizRows.Clear();

            // Controls docked Top stack in reverse add order, so add groups top-to-bottom using a single vertical TableLayoutPanel
            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                BackColor = Theme.BgWindow
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            if (selectedStack.CoreModules.Length > 0)
                AddWizModuleGroup(stack, "MODUL STANDAR (Direkomendasikan untuk stack ini):", Theme.AccentGreen, selectedStack.CoreModules, true);
            if (selectedStack.OptionalModules.Length > 0)
                AddWizModuleGroup(stack, "MODUL TAMBAHAN OPSIONAL (Centang jika perlu):", Theme.AccentAmber, selectedStack.OptionalModules, false);

            pnlWizModules.Controls.Add(stack);
            ValidateWiz2Ports();
            ShowPage("wiz2");
        }

        private void AddWizModuleGroup(TableLayoutPanel stack, string title, Color color, string[] ids, bool defaultChecked)
        {
            var lbl = new Label
            {
                Dock = DockStyle.Top,
                Height = 26,
                Text = title,
                UseMnemonic = false,
                ForeColor = color,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft,
                Margin = new Padding(0, 6, 0, 4)
            };
            stack.Controls.Add(lbl);

            foreach (string id in ids)
            {
                ProjectModuleDef def;
                if (!ProjectModuleCatalog.ById.TryGetValue(id, out def)) continue;

                var row = new RoundedPanel
                {
                    Dock = DockStyle.Top,
                    Height = 44,
                    FillColor = Theme.BgCard,
                    BorderColor = Theme.BorderSubtle,
                    Padding = new Padding(12, 8, 12, 8),
                    Margin = new Padding(0, 0, 0, 5)
                };

                var num = new NumericUpDown
                {
                    Dock = DockStyle.Right,
                    Width = 86,
                    Minimum = 1,
                    Maximum = 65535,
                    Value = allocatedPorts.ContainsKey(id) ? allocatedPorts[id] : def.DefaultPort,
                    BackColor = Theme.BgInput,
                    ForeColor = Theme.AccentGreen,
                    Enabled = defaultChecked
                };

                var chk = new CheckBox
                {
                    Dock = DockStyle.Left,
                    Width = 370,
                    Text = def.DisplayName + "  (" + def.Image + ")",
                    UseMnemonic = false,
                    Checked = defaultChecked,
                    ForeColor = Theme.TextPrimary,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold)
                };

                var lblH = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = def.Hint,
                    UseMnemonic = false,
                    ForeColor = Theme.TextMuted,
                    Font = new Font("Segoe UI", 8.3f),
                    TextAlign = ContentAlignment.MiddleLeft
                };

                chk.CheckedChanged += (s, e) =>
                {
                    num.Enabled = chk.Checked;
                    if (def.IsDatabase) pnlWizDbBox.Visible = true;
                    ValidateWiz2Ports();
                };
                num.ValueChanged += (s, e) => ValidateWiz2Ports();

                row.Controls.Add(lblH);
                row.Controls.Add(chk);
                row.Controls.Add(num);
                stack.Controls.Add(row);
                wizRows.Add(new StepModuleRow { Def = def, Chk = chk, NumPort = num });
            }
        }

        private List<string> ValidateWiz2Ports()
        {
            var conflicts = new List<string>();
            var seen = new Dictionary<int, string>();
            foreach (var r in wizRows)
            {
                if (!r.Chk.Checked) { r.NumPort.ForeColor = Theme.TextMuted; continue; }
                int p = (int)r.NumPort.Value;
                bool bad = CheckPort(p, r.Def.Id, seen, conflicts);
                r.NumPort.ForeColor = bad ? Theme.AccentRed : Theme.AccentGreen;
            }
            if (selectedStack.IsCustom)
            {
                int cp = (int)numCustomHostPort.Value;
                bool bad = CheckPort(cp, "custom", seen, conflicts);
                numCustomHostPort.ForeColor = bad ? Theme.AccentRed : Theme.AccentGreen;
            }

            if (conflicts.Count > 0)
            {
                lblWiz2PortWarn.ForeColor = Theme.AccentRed;
                lblWiz2PortWarn.Text = "⚠ " + conflicts[0];
            }
            else
            {
                lblWiz2PortWarn.ForeColor = Theme.AccentGreen;
                lblWiz2PortWarn.Text = "✓ Semua port aman (bebas bentrok dengan project lain & Windows Host).";
            }
            return conflicts;
        }

        // ---------------------------------------------------------------------
        // 3. Wizard Step 3 — Konfirmasi & Cek Modul Composer
        // ---------------------------------------------------------------------
        private Panel BuildWiz3Page()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow, Padding = new Padding(22, 12, 22, 8) };

            var top = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Theme.BgWindow };
            var lblQ = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Apakah susunan modul Composer di bawah ini sudah benar?",
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary
            };
            var topRight = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = Theme.BgWindow,
                Padding = new Padding(0, 2, 0, 0)
            };
            btnCopyConn = MakeBtn("📋 Copy Koneksi", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentGreen, 130, 30);
            btnCopyConn.Margin = new Padding(8, 0, 0, 0);
            btnCopyConn.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(lastConnSnippet))
                {
                    Clipboard.SetText(lastConnSnippet);
                    btnCopyConn.Text = "✓ Tersalin!";
                }
            };
            btnToggleReviewYaml = MakeBtn("📄 Lihat / Edit YAML", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 155, 30);
            btnToggleReviewYaml.Click += (s, e) =>
            {
                showingReviewYaml = !showingReviewYaml;
                txtReviewSummary.Visible = !showingReviewYaml;
                txtReviewYaml.Visible = showingReviewYaml;
                btnToggleReviewYaml.Text = showingReviewYaml ? "🧭 Kembali ke Ringkasan" : "📄 Lihat / Edit YAML";
            };
            topRight.Controls.AddRange(new Control[] { btnCopyConn, btnToggleReviewYaml });
            top.Controls.Add(lblQ);
            top.Controls.Add(topRight);

            var contentBox = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgInput, Padding = new Padding(0, 6, 0, 6) };
            txtReviewSummary = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.BgInput,
                ForeColor = Color.FromArgb(214, 222, 245),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.3f)
            };
            txtReviewYaml = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                AcceptsTab = true,
                BackColor = Theme.BgInput,
                ForeColor = Color.FromArgb(205, 214, 244),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9f),
                Visible = false
            };
            contentBox.Controls.Add(txtReviewYaml);
            contentBox.Controls.Add(txtReviewSummary);

            lblReviewPortWarn = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                UseMnemonic = false,
                ForeColor = Theme.AccentGreen,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            body.Controls.Add(contentBox);
            body.Controls.Add(lblReviewPortWarn);
            body.Controls.Add(top);

            var foot = MakeFooterBar(
                MakeBtn("← Kembali Ubah", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 145, 34),
                MakeBtn("💾 Simpan Saja", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentGreen, 135, 34),
                MakeBtn("🚀 Create & Build Sekarang", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 215, 34),
                () => ShowPage("wiz2"),
                () => SaveOnlyAndClose(false),
                () => StartLiveBuildFromWizard()
            );

            p.Controls.Add(body);
            p.Controls.Add(foot);
            return p;
        }

        private void GoToWizStep3()
        {
            var selected = new List<StepModuleRow>();
            foreach (var r in wizRows) if (r.Chk.Checked) selected.Add(r);

            if (selected.Count == 0 && (!selectedStack.IsCustom || string.IsNullOrWhiteSpace(txtCustomImg.Text)))
            {
                MessageBox.Show("Pilih minimal 1 modul atau isi Custom Image terlebih dahulu.", "Validasi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string proj = SanitizeName(txtWizName.Text);
            string dbName = string.IsNullOrWhiteSpace(txtWizDbName.Text) ? "app_db" : txtWizDbName.Text.Trim();
            string dbPass = string.IsNullOrWhiteSpace(txtWizDbPass.Text) ? "liter123" : txtWizDbPass.Text.Trim();

            string yaml = BuildComposeYaml(proj, dbName, dbPass, selected);
            txtReviewYaml.Text = yaml.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            BuildReviewSummary(proj, dbName, dbPass, selected);

            var conflicts = ValidateWiz2Ports();
            if (conflicts.Count > 0)
            {
                lblReviewPortWarn.ForeColor = Theme.AccentRed;
                lblReviewPortWarn.Text = "⚠ " + conflicts[0];
            }
            else
            {
                lblReviewPortWarn.ForeColor = Theme.AccentGreen;
                lblReviewPortWarn.Text = "✓ Modul & port sudah dicek siap untuk di-build!";
            }

            showingReviewYaml = false;
            txtReviewSummary.Visible = true;
            txtReviewYaml.Visible = false;
            btnToggleReviewYaml.Text = "📄 Lihat / Edit YAML";
            btnCopyConn.Text = "📋 Copy Koneksi";
            ShowPage("wiz3");
        }

        private void BuildReviewSummary(string proj, string dbName, string dbPass, List<StepModuleRow> selected)
        {
            var on = new HashSet<string>();
            primaryHttpPort = 0;

            foreach (var r in selected)
            {
                on.Add(r.Def.Id);
                int hp = (int)r.NumPort.Value;
                if (primaryHttpPort == 0 && !r.Def.IsDatabase) primaryHttpPort = hp;
            }
            if (selectedStack.IsCustom && !string.IsNullOrWhiteSpace(txtCustomImg.Text))
            {
                int cp = (int)numCustomHostPort.Value;
                if (primaryHttpPort == 0) primaryHttpPort = cp;
            }

            var sb = new StringBuilder();
            var conn = new StringBuilder();

            sb.AppendLine("PROJECT : " + proj);
            sb.AppendLine("FOLDER  : containers\\" + proj + "\\docker-compose.yml");
            sb.AppendLine("NETWORK : app-net (semua modul saling terhubung)");
            sb.AppendLine("================================================================");
            sb.AppendLine();
            sb.AppendLine("1. MODUL & PORT YANG AKAN DIBUAT:");
            foreach (var r in selected)
            {
                int hp = (int)r.NumPort.Value;
                string akses = r.Def.IsDatabase
                    ? "localhost:" + hp + " (port DB/cache)"
                    : "http://localhost:" + hp;
                sb.AppendLine("   ✓ " + r.Def.DisplayName.PadRight(28) + " -> " + akses);
                if (!r.Def.IsDatabase) conn.AppendLine(r.Def.Id.ToUpperInvariant() + "_URL=http://localhost:" + hp);
            }
            if (selectedStack.IsCustom && !string.IsNullOrWhiteSpace(txtCustomImg.Text))
            {
                string curl = "http://localhost:" + (int)numCustomHostPort.Value;
                sb.AppendLine("   ✓ Custom (" + txtCustomImg.Text.Trim() + ") -> " + curl);
                conn.AppendLine("CUSTOM_URL=" + curl);
            }

            sb.AppendLine();
            sb.AppendLine("2. LOKASI FILE CODINGAN & DATA:");
            if (on.Contains("php") || on.Contains("nodejs") || on.Contains("python"))
                sb.AppendLine("   • File App  : containers\\" + proj + "\\app\\");
            if (on.Contains("nginx"))
                sb.AppendLine("   • File HTML : containers\\" + proj + "\\html\\");
            if (on.Contains("wordpress"))
                sb.AppendLine("   • WordPress : Docker Volume (WSL2 ext4 — boot & akses jauh lebih cepat)");
            if (on.Contains("mysql") || on.Contains("mariadb") || on.Contains("postgres") || on.Contains("redis") || on.Contains("n8n"))
                sb.AppendLine("   • Data DB   : Docker Volume (WSL2 ext4 — aman saat Stop/Start & cepat)");
            else
                sb.AppendLine("   • Data Aman : containers\\" + proj + "\\data\\ (tidak hilang saat Stop)");

            sb.AppendLine();
            sb.AppendLine("3. CARA KONEKSI ANTAR-MODUL (JANGAN PAKAI localhost DARI DALAM APP!):");
            if (on.Contains("mysql") || on.Contains("mariadb"))
            {
                string h = on.Contains("mysql") ? "mysql" : "mariadb";
                sb.AppendLine("   • DB_HOST=" + h + "   DB_PORT=3306   DB_NAME=" + dbName + "   DB_USER=root   DB_PASS=" + dbPass);
                conn.AppendLine("DB_HOST=" + h);
                conn.AppendLine("DB_PORT=3306");
                conn.AppendLine("DB_NAME=" + dbName);
                conn.AppendLine("DB_USER=root");
                conn.AppendLine("DB_PASS=" + dbPass);
            }
            if (on.Contains("postgres"))
            {
                sb.AppendLine("   • PG_HOST=postgres   PG_PORT=5432   PG_DB=" + dbName + "   PG_USER=postgres   PG_PASS=" + dbPass);
                conn.AppendLine("PG_HOST=postgres");
                conn.AppendLine("PG_PORT=5432");
                conn.AppendLine("PG_DB=" + dbName);
                conn.AppendLine("PG_USER=postgres");
                conn.AppendLine("PG_PASS=" + dbPass);
            }
            if (on.Contains("redis"))
            {
                sb.AppendLine("   • REDIS_HOST=redis   REDIS_PORT=6379");
                conn.AppendLine("REDIS_HOST=redis");
                conn.AppendLine("REDIS_PORT=6379");
            }
            if (on.Contains("php") && !on.Contains("mysql") && !on.Contains("mariadb") && !on.Contains("postgres"))
            {
                sb.AppendLine("   • SQLite path di container: /var/www/data/database.sqlite");
                conn.AppendLine("SQLITE_PATH=/var/www/data/database.sqlite");
            }
            if (on.Contains("wordpress"))
                sb.AppendLine("   • WordPress otomatis terhubung ke database di atas saat container menyala.");
            if (on.Contains("openwebui") || on.Contains("n8n"))
            {
                sb.AppendLine("   • Ollama Portable (Windows Host): OLLAMA_BASE_URL=http://host.docker.internal:11434");
                conn.AppendLine("OLLAMA_BASE_URL=http://host.docker.internal:11434");
            }

            lastConnSnippet = conn.ToString().Trim();
            txtReviewSummary.Text = sb.ToString();
        }

        // ---------------------------------------------------------------------
        // 4. Step 4 — Create + Live Building Console Inside Modal
        // ---------------------------------------------------------------------
        private Panel BuildStep4Page()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow, Padding = new Padding(22, 14, 22, 10) };

            lblBuildTitle = new Label
            {
                Dock = DockStyle.Top,
                Height = 30,
                UseMnemonic = false,
                Text = "⏳ Menyiapkan project & menjalankan Docker Compose...",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Theme.AccentAmber
            };

            buildProgress = new ProgressBar
            {
                Dock = DockStyle.Top,
                Height = 10,
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 28
            };

            var spacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Theme.BgWindow };

            txtBuildLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                BackColor = Theme.BgInput,
                ForeColor = Color.FromArgb(205, 214, 244),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9f)
            };

            body.Controls.Add(txtBuildLog);
            body.Controls.Add(spacer);
            body.Controls.Add(buildProgress);
            body.Controls.Add(lblBuildTitle);

            btnBuildBack = MakeBtn("← Kembali Perbaiki", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 160, 34);
            btnBuildOpenBrowser = MakeBtn("🌐 Buka di Browser", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 165, 34);
            btnBuildDone = MakeBtn("✓ Selesai", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 130, 34);

            var foot = MakeFooterBar(
                btnBuildBack,
                btnBuildOpenBrowser,
                btnBuildDone,
                () => { if (!buildInProgress) ShowPage(returnPageOnBuildFail); },
                () =>
                {
                    if (primaryHttpPort > 0)
                    {
                        try { Process.Start(new ProcessStartInfo { FileName = "http://localhost:" + primaryHttpPort, UseShellExecute = true }); } catch { }
                    }
                },
                () =>
                {
                    if (buildInProgress) return;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            );

            p.Controls.Add(body);
            p.Controls.Add(foot);
            return p;
        }

        private async void StartLiveBuildFromWizard()
        {
            var conflicts = ValidateWiz2Ports();
            if (conflicts.Count > 0)
            {
                var ans = MessageBox.Show(
                    "Terdeteksi bentrok port:\n• " + string.Join("\n• ", conflicts.ToArray()) + "\n\nTetap lanjut build dengan port ini?",
                    "Peringatan Port", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (ans != DialogResult.Yes) return;
            }

            string proj = SanitizeName(txtWizName.Text);
            string yaml = txtReviewYaml.Text.Replace("\r\n", "\n");
            bool nginx = false, php = false, sqlite = false, appDir = false;
            foreach (var r in wizRows)
            {
                if (!r.Chk.Checked) continue;
                if (r.Def.Id == "nginx") nginx = true;
                if (r.Def.Id == "php") { php = true; appDir = true; }
                if (r.Def.Id == "sqliteweb") sqlite = true;
                if (r.Def.Id == "nodejs" || r.Def.Id == "python") appDir = true;
            }
            returnPageOnBuildFail = "wiz3";
            await ExecuteLiveBuildAsync(proj, yaml, nginx, php, sqlite, appDir);
        }

        private async void StartLiveBuildFromManual()
        {
            string proj = SanitizeName(txtManualName.Text);
            string yaml = (txtManualYaml.Text ?? "").Replace("\r\n", "\n");
            if (string.IsNullOrEmpty(proj) || !Regex.IsMatch(yaml, @"(?m)^\s*services\s*:"))
            {
                MessageBox.Show("Isi Nama Project dan docker-compose.yml yang valid terlebih dahulu.", "Validasi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var conflicts = ValidateManualPorts();
            if (conflicts.Count > 0)
            {
                var ans = MessageBox.Show(
                    "Terdeteksi bentrok port:\n• " + string.Join("\n• ", conflicts.ToArray()) + "\n\nTetap lanjut build?",
                    "Peringatan Port", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (ans != DialogResult.Yes) return;
            }
            primaryHttpPort = 0;
            Match pm = Regex.Match(yaml, @"""?(\d+):\d+""?");
            if (pm.Success) int.TryParse(pm.Groups[1].Value, out primaryHttpPort);

            returnPageOnBuildFail = "manual";
            await ExecuteLiveBuildAsync(proj, yaml, false, false, false, false);
        }

        private async Task ExecuteLiveBuildAsync(string proj, string yaml, bool nginx, bool php, bool sqlite, bool appDir)
        {
            StackName = proj;
            ComposeYaml = yaml;
            HasNginx = nginx;
            HasPhp = php;
            HasSqlite = sqlite;
            HasAppFolder = appDir;

            buildInProgress = true;
            txtBuildLog.Clear();
            lblBuildTitle.ForeColor = Theme.AccentAmber;
            lblBuildTitle.Text = "⏳ Membuat folder & building container '" + proj + "' (pull image / docker compose up)...";
            buildProgress.Style = ProgressBarStyle.Marquee;
            buildProgress.Visible = true;
            btnBuildBack.Visible = false;
            btnBuildOpenBrowser.Visible = false;
            btnBuildDone.Enabled = false;
            ShowPage("build");

            Action<string> append = line =>
            {
                if (IsDisposed) return;
                if (InvokeRequired) { BeginInvoke(new Action<string>(AppendBuildLine), line); }
                else { AppendBuildLine(line); }
            };

            int rc = 1;
            bool httpReady = false;
            try
            {
                rc = await Task.Run(() =>
                {
                    append("[LiTer] Menyimpan containers\\" + proj + "\\docker-compose.yml ...");
                    LiTerEngine.SaveStack(proj, yaml, nginx, php, sqlite, appDir);

                    if (!LiTerEngine.IsDistroInstalled())
                    {
                        append("[LiTer] WSL2 Alpine belum terpasang — memasang otomatis (sekali saja)...");
                        LiTerEngine.InstallDistro(false, append);
                    }

                    append("[LiTer] Menjalankan: docker compose up -d");
                    int upRc = LiTerEngine.ComposeUp(proj, append);
                    if (upRc == 0 && primaryHttpPort > 0)
                    {
                        if (!IsDisposed)
                        {
                            BeginInvoke(new Action(() =>
                            {
                                lblBuildTitle.ForeColor = Theme.AccentAmber;
                                lblBuildTitle.Text = "⏳ Container aktif — menunggu layanan siap di http://localhost:" + primaryHttpPort + " ...";
                            }));
                        }
                        httpReady = LiTerEngine.WaitForHttpReady(primaryHttpPort, 40, append);
                    }
                    return upRc;
                });
            }
            catch (Exception ex)
            {
                append("ERROR: " + ex.Message);
                rc = 1;
            }

            buildInProgress = false;
            buildProgress.Style = ProgressBarStyle.Continuous;
            buildProgress.Value = rc == 0 ? 100 : 0;
            btnBuildDone.Enabled = true;

            if (rc == 0)
            {
                BuildAlreadyCompleted = true;
                RunAfterSave = true;
                lblBuildTitle.ForeColor = Theme.AccentGreen;
                lblBuildTitle.Text = primaryHttpPort > 0
                    ? (httpReady
                        ? "✓ Project '" + proj + "' siap dibuka di browser (http://localhost:" + primaryHttpPort + ")!"
                        : "✓ Container '" + proj + "' berjalan (layanan masih inisialisasi — coba buka browser beberapa detik lagi).")
                    : "✓ Project '" + proj + "' berhasil di-build & sedang berjalan!";
                btnBuildOpenBrowser.Visible = primaryHttpPort > 0;
                btnBuildDone.Text = "✓ Selesai";
                append(primaryHttpPort > 0
                    ? (httpReady
                        ? "[LiTer] Siap! Layanan merespons di http://localhost:" + primaryHttpPort
                        : "[LiTer] Container aktif. Jika browser belum terbuka, tunggu beberapa detik lalu refresh http://localhost:" + primaryHttpPort)
                    : "[LiTer] Selesai! Container aktif.");
            }
            else
            {
                BuildAlreadyCompleted = false;
                lblBuildTitle.ForeColor = Theme.AccentRed;
                lblBuildTitle.Text = "⚠ Build gagal (kode " + rc + ") — cek log di bawah atau kembali perbaiki konfigurasi.";
                btnBuildBack.Visible = true;
                btnBuildDone.Text = "Tutup";
            }
        }

        private void AppendBuildLine(string line)
        {
            if (IsDisposed) return;
            txtBuildLog.AppendText(line + Environment.NewLine);
        }

        // ---------------------------------------------------------------------
        // Mode Manual (Edit Compose Bebas)
        // ---------------------------------------------------------------------
        private Panel BuildManualPage()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow, Padding = new Padding(22, 12, 22, 8) };

            var top = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 52,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Padding = new Padding(14, 10, 14, 10)
            };
            var leftFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgCard
            };
            var lN = new Label
            {
                Text = "Nama Project (folder di containers\\):",
                UseMnemonic = false,
                AutoSize = true,
                ForeColor = Theme.TextMuted,
                Padding = new Padding(0, 6, 8, 0)
            };
            txtManualName = MakeInput(0, 0, 220, "my-project");
            txtManualName.Font = new Font("Consolas", 9.5f);
            leftFlow.Controls.AddRange(new Control[] { lN, txtManualName });

            btnManualBackMode = MakeBtn("← Pilih Mode Wizard / Manual", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 215, 30);
            btnManualBackMode.Dock = DockStyle.Right;
            btnManualBackMode.Click += (s, e) => ShowPage("choose");

            top.Controls.Add(leftFlow);
            top.Controls.Add(btnManualBackMode);

            var lblH = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                UseMnemonic = false,
                Text = "DOCKER-COMPOSE.YML (Tulis atau paste konfigurasi bebas, lalu Simpan / Build):",
                ForeColor = Theme.AccentBlue,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft
            };

            txtManualYaml = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                AcceptsTab = true,
                BackColor = Theme.BgInput,
                ForeColor = Color.FromArgb(205, 214, 244),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.2f)
            };
            txtManualYaml.TextChanged += (s, e) => ValidateManualPorts();

            lblManualPortWarn = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 26,
                UseMnemonic = false,
                ForeColor = Theme.AccentGreen,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            body.Controls.Add(txtManualYaml);
            body.Controls.Add(lblH);
            body.Controls.Add(lblManualPortWarn);
            body.Controls.Add(top);

            var foot = MakeFooterBar(
                MakeBtn("Batal", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 100, 34),
                MakeBtn("💾 Simpan Saja", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentGreen, 135, 34),
                MakeBtn("🚀 Simpan & Build Sekarang", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 215, 34),
                () => { DialogResult = DialogResult.Cancel; Close(); },
                () => SaveOnlyAndClose(true),
                () => StartLiveBuildFromManual()
            );

            p.Controls.Add(body);
            p.Controls.Add(foot);
            return p;
        }

        private List<string> ValidateManualPorts()
        {
            var conflicts = new List<string>();
            foreach (Match pm in Regex.Matches(txtManualYaml.Text ?? "", @"""?(\d+):\d+""?"))
            {
                int p;
                if (int.TryParse(pm.Groups[1].Value, out p) && usedPorts.ContainsKey(p))
                    conflicts.Add(FormatPortConflict(p, null, usedPorts[p]));
            }
            if (conflicts.Count > 0)
            {
                lblManualPortWarn.ForeColor = Theme.AccentRed;
                lblManualPortWarn.Text = "⚠ " + conflicts[0];
            }
            else
            {
                lblManualPortWarn.ForeColor = Theme.AccentGreen;
                lblManualPortWarn.Text = "✓ Port terdeteksi aman dari bentrok project lain & Windows Host.";
            }
            return conflicts;
        }

        private void SaveOnlyAndClose(bool isManual)
        {
            string proj = SanitizeName(isManual ? txtManualName.Text : txtWizName.Text);
            string yaml = (isManual ? txtManualYaml.Text : txtReviewYaml.Text) ?? "";
            if (string.IsNullOrEmpty(proj) || !Regex.IsMatch(yaml, @"(?m)^\s*services\s*:"))
            {
                MessageBox.Show("Nama Project dan konfigurasi services: tidak boleh kosong.", "Validasi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            StackName = proj;
            ComposeYaml = yaml.Replace("\r\n", "\n");
            RunAfterSave = false;
            BuildAlreadyCompleted = false;
            if (!isManual)
            {
                foreach (var r in wizRows)
                {
                    if (!r.Chk.Checked) continue;
                    if (r.Def.Id == "nginx") HasNginx = true;
                    if (r.Def.Id == "php") { HasPhp = true; HasAppFolder = true; }
                    if (r.Def.Id == "sqliteweb") HasSqlite = true;
                    if (r.Def.Id == "nodejs" || r.Def.Id == "python") HasAppFolder = true;
                }
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        private string DefaultManualYaml()
        {
            int port = allocatedPorts.ContainsKey("nginx") ? allocatedPorts["nginx"] : 8088;
            return
                "services:\n" +
                "  app:\n" +
                "    image: nginx:alpine\n" +
                "    restart: unless-stopped\n" +
                "    ports:\n" +
                "      - \"" + port + ":80\"\n" +
                "    volumes:\n" +
                "      - ./html:/usr/share/nginx/html\n" +
                "    networks: [app-net]\n\n" +
                "networks:\n" +
                "  app-net:\n" +
                "    driver: bridge\n";
        }

        private string BuildComposeYaml(string proj, string dbName, string dbPass, List<StepModuleRow> selected)
        {
            bool hasMysql = false, hasMariadb = false;
            foreach (var r in selected)
            {
                if (r.Def.Id == "mysql") hasMysql = true;
                if (r.Def.Id == "mariadb") hasMariadb = true;
            }
            string linkedDb = hasMysql ? "mysql" : (hasMariadb ? "mariadb" : null);

            var namedVolumes = new List<string>();
            var sb = new StringBuilder();
            sb.AppendLine("# Docker Compose otomatis untuk project: " + proj);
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
                        sb.AppendLine("    ports: [\"" + port + ":80\"]");
                        sb.AppendLine("    volumes: [\"./app:/var/www/html\", \"./data:/var/www/data\"]");
                        sb.AppendLine("    extra_hosts: [\"host.docker.internal:host-gateway\"]");
                        sb.AppendLine("    networks: [app-net]");
                        break;
                    case "sqliteweb":
                        sb.AppendLine("  sqliteweb:");
                        sb.AppendLine("    image: coleifer/sqlite-web:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    environment: { SQLITE_DATABASE: \"database.sqlite\" }");
                        sb.AppendLine("    ports: [\"" + port + ":8080\"]");
                        sb.AppendLine("    volumes: [\"./data:/data\"]");
                        sb.AppendLine("    networks: [app-net]");
                        break;
                    case "nginx":
                        sb.AppendLine("  nginx:");
                        sb.AppendLine("    image: nginx:alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports: [\"" + port + ":80\"]");
                        sb.AppendLine("    volumes: [\"./html:/usr/share/nginx/html\"]");
                        sb.AppendLine("    networks: [app-net]");
                        break;
                    case "nodejs":
                        sb.AppendLine("  nodejs:");
                        sb.AppendLine("    image: node:22-alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    working_dir: /app");
                        sb.AppendLine("    command: [\"sh\", \"-c\", \"node -e \\\"require('http').createServer((req,res)=>res.end('LiTer Node.js Ready!')).listen(3000)\\\"\"]");
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports: [\"" + port + ":3000\"]");
                        sb.AppendLine("    volumes: [\"./app:/app\", \"./data:/data\"]");
                        sb.AppendLine("    extra_hosts: [\"host.docker.internal:host-gateway\"]");
                        sb.AppendLine("    networks: [app-net]");
                        break;
                    case "python":
                        sb.AppendLine("  python:");
                        sb.AppendLine("    image: python:3.12-alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    working_dir: /app");
                        sb.AppendLine("    command: [\"python\", \"-m\", \"http.server\", \"8000\"]");
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports: [\"" + port + ":8000\"]");
                        sb.AppendLine("    volumes: [\"./app:/app\", \"./data:/data\"]");
                        sb.AppendLine("    extra_hosts: [\"host.docker.internal:host-gateway\"]");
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
                        sb.AppendLine("    ports: [\"" + port + ":3306\"]");
                        sb.AppendLine("    volumes: [\"mysql_data:/var/lib/mysql\"]");
                        sb.AppendLine("    healthcheck:");
                        sb.AppendLine("      test: [\"CMD-SHELL\", \"mysqladmin ping -h 127.0.0.1 -uroot -p$$MYSQL_ROOT_PASSWORD --silent\"]");
                        sb.AppendLine("      interval: 3s");
                        sb.AppendLine("      timeout: 3s");
                        sb.AppendLine("      retries: 20");
                        sb.AppendLine("    networks: [app-net]");
                        namedVolumes.Add("mysql_data");
                        break;
                    case "mariadb":
                        sb.AppendLine("  mariadb:");
                        sb.AppendLine("    image: mariadb:11");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    environment:");
                        sb.AppendLine("      MARIADB_ROOT_PASSWORD: \"" + dbPass + "\"");
                        sb.AppendLine("      MARIADB_DATABASE: \"" + dbName + "\"");
                        sb.AppendLine("    ports: [\"" + port + ":3306\"]");
                        sb.AppendLine("    volumes: [\"mariadb_data:/var/lib/mysql\"]");
                        sb.AppendLine("    healthcheck:");
                        sb.AppendLine("      test: [\"CMD\", \"healthcheck.sh\", \"--connect\", \"--innodb_initialized\"]");
                        sb.AppendLine("      interval: 3s");
                        sb.AppendLine("      timeout: 3s");
                        sb.AppendLine("      retries: 20");
                        sb.AppendLine("    networks: [app-net]");
                        namedVolumes.Add("mariadb_data");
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
                        sb.AppendLine("    ports: [\"" + port + ":5432\"]");
                        sb.AppendLine("    volumes: [\"postgres_data:/var/lib/postgresql/data\"]");
                        sb.AppendLine("    healthcheck:");
                        sb.AppendLine("      test: [\"CMD-SHELL\", \"pg_isready -U postgres\"]");
                        sb.AppendLine("      interval: 3s");
                        sb.AppendLine("      timeout: 3s");
                        sb.AppendLine("      retries: 15");
                        sb.AppendLine("    networks: [app-net]");
                        namedVolumes.Add("postgres_data");
                        break;
                    case "redis":
                        sb.AppendLine("  redis:");
                        sb.AppendLine("    image: redis:7-alpine");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    command: [\"redis-server\", \"--appendonly\", \"yes\"]");
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports: [\"" + port + ":6379\"]");
                        sb.AppendLine("    volumes: [\"redis_data:/data\"]");
                        sb.AppendLine("    networks: [app-net]");
                        namedVolumes.Add("redis_data");
                        break;
                    case "phpmyadmin":
                        sb.AppendLine("  phpmyadmin:");
                        sb.AppendLine("    image: phpmyadmin:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        if (linkedDb != null)
                        {
                            sb.AppendLine("    depends_on:");
                            sb.AppendLine("      " + linkedDb + ":");
                            sb.AppendLine("        condition: service_healthy");
                            sb.AppendLine("    environment: { PMA_HOST: \"" + linkedDb + "\", PMA_ARBITRARY: \"1\" }");
                        }
                        else sb.AppendLine("    environment: { PMA_ARBITRARY: \"1\" }");
                        sb.AppendLine("    ports: [\"" + port + ":80\"]");
                        sb.AppendLine("    networks: [app-net]");
                        break;
                    case "adminer":
                        sb.AppendLine("  adminer:");
                        sb.AppendLine("    image: adminer:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports: [\"" + port + ":8080\"]");
                        sb.AppendLine("    networks: [app-net]");
                        break;
                    case "wordpress":
                        sb.AppendLine("  wordpress:");
                        sb.AppendLine("    image: wordpress:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        if (linkedDb != null)
                        {
                            sb.AppendLine("    depends_on:");
                            sb.AppendLine("      " + linkedDb + ":");
                            sb.AppendLine("        condition: service_healthy");
                            sb.AppendLine("    environment:");
                            sb.AppendLine("      WORDPRESS_DB_HOST: \"" + linkedDb + ":3306\"");
                            sb.AppendLine("      WORDPRESS_DB_USER: \"root\"");
                            sb.AppendLine("      WORDPRESS_DB_PASSWORD: \"" + dbPass + "\"");
                            sb.AppendLine("      WORDPRESS_DB_NAME: \"" + dbName + "\"");
                        }
                        sb.AppendLine("    ports: [\"" + port + ":80\"]");
                        sb.AppendLine("    volumes: [\"wp_html:/var/www/html\"]");
                        sb.AppendLine("    networks: [app-net]");
                        namedVolumes.Add("wp_html");
                        break;
                    case "n8n":
                        sb.AppendLine("  n8n:");
                        sb.AppendLine("    image: n8nio/n8n:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    environment:");
                        sb.AppendLine("      OLLAMA_HOST: \"http://host.docker.internal:11434\"");
                        sb.AppendLine("    ports: [\"" + port + ":5678\"]");
                        sb.AppendLine("    volumes: [\"n8n_data:/home/node/.n8n\"]");
                        sb.AppendLine("    extra_hosts: [\"host.docker.internal:host-gateway\"]");
                        sb.AppendLine("    networks: [app-net]");
                        namedVolumes.Add("n8n_data");
                        break;
                    case "openwebui":
                        sb.AppendLine("  openwebui:");
                        sb.AppendLine("    image: ghcr.io/open-webui/open-webui:main");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    environment:");
                        sb.AppendLine("      OLLAMA_BASE_URL: \"http://host.docker.internal:11434\"");
                        sb.AppendLine("      WEBUI_AUTH: \"False\"");
                        sb.AppendLine("    ports: [\"" + port + ":8080\"]");
                        sb.AppendLine("    volumes: [\"openwebui_data:/app/backend/data\"]");
                        sb.AppendLine("    extra_hosts: [\"host.docker.internal:host-gateway\"]");
                        sb.AppendLine("    networks: [app-net]");
                        namedVolumes.Add("openwebui_data");
                        break;
                    case "mailpit":
                        sb.AppendLine("  mailpit:");
                        sb.AppendLine("    image: axllent/mailpit:latest");
                        sb.AppendLine("    container_name: " + cname);
                        sb.AppendLine("    restart: unless-stopped");
                        sb.AppendLine("    ports: [\"" + port + ":8025\", \"1025:1025\"]");
                        sb.AppendLine("    networks: [app-net]");
                        break;
                }
                sb.AppendLine();
            }

            if (selectedStack.IsCustom && !string.IsNullOrWhiteSpace(txtCustomImg.Text))
            {
                sb.AppendLine("  custom_app:");
                sb.AppendLine("    image: " + txtCustomImg.Text.Trim());
                sb.AppendLine("    container_name: liter-" + proj + "-custom");
                sb.AppendLine("    restart: unless-stopped");
                sb.AppendLine("    ports: [\"" + (int)numCustomHostPort.Value + ":" + (int)numCustomContPort.Value + "\"]");
                if (!string.IsNullOrWhiteSpace(txtCustomEnv.Text) && txtCustomEnv.Text.Contains("="))
                {
                    sb.AppendLine("    environment:");
                    foreach (string part in txtCustomEnv.Text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int eq = part.IndexOf('=');
                        if (eq > 0) sb.AppendLine("      " + part.Substring(0, eq).Trim() + ": \"" + part.Substring(eq + 1).Trim() + "\"");
                    }
                }
                if (!string.IsNullOrWhiteSpace(txtCustomVol.Text))
                    sb.AppendLine("    volumes: [\"" + txtCustomVol.Text.Trim() + "\"]");
                sb.AppendLine("    networks: [app-net]");
                sb.AppendLine();
            }

            if (namedVolumes.Count > 0)
            {
                sb.AppendLine("volumes:");
                foreach (string v in namedVolumes)
                    sb.AppendLine("  " + v + ":");
                sb.AppendLine();
            }

            sb.AppendLine("networks:");
            sb.AppendLine("  app-net:");
            sb.AppendLine("    driver: bridge");
            return sb.ToString();
        }

        private bool CheckPort(int port, string label, Dictionary<int, string> seen, List<string> conflicts)
        {
            if (usedPorts.ContainsKey(port)) { conflicts.Add(FormatPortConflict(port, label, usedPorts[port])); return true; }
            if (seen.ContainsKey(port)) { conflicts.Add("Port " + port + " bentrok antara " + seen[port] + " & " + label); return true; }
            seen[port] = label;
            return false;
        }

        private static string FormatPortConflict(int port, string label, string owner)
        {
            string svc = string.IsNullOrEmpty(label) ? "" : " (" + label + ")";
            if (string.Equals(owner, "Windows Host", StringComparison.OrdinalIgnoreCase))
                return "Port " + port + svc + " sedang dipakai proses Windows lain — ubah angkanya!";
            return "Port " + port + svc + " sudah dipakai project '" + owner + "'";
        }

        private static string SanitizeName(string raw)
        {
            return Regex.Replace((raw ?? "").Trim().ToLowerInvariant(), @"[^a-z0-9\-_]", "");
        }

        private Panel MakeFooterBar(ModernButton leftBtn, ModernButton midBtn, ModernButton rightBtn, Action onLeft, Action onMid, Action onRight)
        {
            var bar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(18, 10, 18, 10)
            };
            bar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(pen, 0, 0, bar.Width, 0);
            };
            if (leftBtn != null)
            {
                leftBtn.Dock = DockStyle.Left;
                leftBtn.Click += (s, e) => { if (onLeft != null) onLeft(); };
                bar.Controls.Add(leftBtn);
            }
            var rightFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = Theme.BgSidebar
            };
            if (rightBtn != null)
            {
                rightBtn.Font = new Font("Segoe UI", 9.2f, FontStyle.Bold);
                rightBtn.Margin = new Padding(8, 0, 0, 0);
                rightBtn.Click += (s, e) => { if (onRight != null) onRight(); };
                rightFlow.Controls.Add(rightBtn);
            }
            if (midBtn != null)
            {
                midBtn.Margin = new Padding(0, 0, 0, 0);
                midBtn.Click += (s, e) => { if (onMid != null) onMid(); };
                rightFlow.Controls.Add(midBtn);
            }
            bar.Controls.Add(rightFlow);
            return bar;
        }

        private TextBox MakeInput(int x, int y, int w, string initial)
        {
            return new TextBox
            {
                Location = new Point(x, y),
                Size = new Size(w, 26),
                Text = initial,
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private ModernButton MakeBtn(string text, Color bg, Color hover, Color fg, int w, int h)
        {
            var b = new ModernButton
            {
                Text = text,
                BaseColor = bg,
                HoverColor = hover,
                ForeColor = fg,
                BorderColor = bg == Theme.AccentGreenBg ? Color.Transparent : Theme.BorderSubtle,
                MinWidth = w,
                Size = new Size(w, h)
            };
            b.FitText(26);
            return b;
        }
    }
}
