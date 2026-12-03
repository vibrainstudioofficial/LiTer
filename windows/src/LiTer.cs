// LiTer — Linux Terminal for Windows (Alpine WSL2 + Native Docker Engine)
// Single-file standalone Dashboard GUI + CLI manager. License: GNU GPLv3.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyVersion("1.0.4.0")]
[assembly: AssemblyFileVersion("1.0.4.0")]

namespace LiTerWindows
{
    internal static class Program
    {
        internal const string AppVersion = "1.0.4";
        internal const string DistroName = "LiTer";
        internal const string TaskName = "LiTer-Docker-Autostart";
        internal const string FallbackAlpineUrl =
            "https://dl-cdn.alpinelinux.org/alpine/v3.21/releases/x86_64/alpine-minirootfs-3.21.3-x86_64.tar.gz";

        internal static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        internal static readonly bool IsPortable = DetectPortableMode();
        internal static readonly string DataDir = ResolveDataDir();
        internal static readonly string WslDir = Path.Combine(DataDir, "wsl");
        internal static readonly string ContainersDir = Path.Combine(DataDir, "containers");
        internal static readonly string CacheDir = Path.Combine(DataDir, "cache");
        internal static readonly string OllamaDir = Path.Combine(DataDir, "ollama");
        internal static readonly string OllamaExe = Path.Combine(OllamaDir, "ollama.exe");
        internal static readonly string OllamaModelsDir = Path.Combine(OllamaDir, "models");
        internal static readonly string OllamaPidFile = Path.Combine(OllamaDir, "ollama.pid");
        internal static readonly string SettingsIniPath = Path.Combine(DataDir, "liter-settings.ini");
        internal static string ModeLabel { get { return IsPortable ? "Portable" : "Installed (Setup)"; } }

        private static bool DetectPortableMode()
        {
            try
            {
                string exeName = Path.GetFileName(Application.ExecutablePath) ?? "";
                if (exeName.IndexOf("portable", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                string cfg = Path.Combine(AppDir, "liter-config.ini");
                if (File.Exists(cfg))
                {
                    foreach (string raw in File.ReadAllLines(cfg))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("DataDir=", StringComparison.OrdinalIgnoreCase))
                        {
                            string val = line.Substring("DataDir=".Length).Trim();
                            if (!string.IsNullOrWhiteSpace(val)) return false;
                        }
                    }
                }
            }
            catch { }
            return true;
        }

        private static string ResolveDataDir()
        {
            if (IsPortable) return AppDir;
            try
            {
                string cfg = Path.Combine(AppDir, "liter-config.ini");
                if (File.Exists(cfg))
                {
                    foreach (string raw in File.ReadAllLines(cfg))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("DataDir=", StringComparison.OrdinalIgnoreCase))
                        {
                            string val = Environment.ExpandEnvironmentVariables(line.Substring("DataDir=".Length).Trim()).TrimEnd('\\');
                            if (!string.IsNullOrWhiteSpace(val)) return val;
                        }
                    }
                }
            }
            catch { }
            return AppDir;
        }

        internal static string ToWslPath(string winPath)
        {
            if (string.IsNullOrEmpty(winPath) || winPath.Length < 2 || winPath[1] != ':')
                return "/root";
            char drive = char.ToLowerInvariant(winPath[0]);
            string rest = winPath.Substring(2).Replace('\\', '/');
            return "/mnt/" + drive + rest;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            NativeUi.EnableHighDpi();
            ServicePointManager.SecurityProtocol =
                SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;

            // CLI mode when arguments are passed (e.g. LiTer.exe stop / status / autostart on)
            if (args.Length > 0)
            {
                return RunCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new DashboardForm());
            return 0;
        }

        private static int RunCli(string[] args)
        {
            string cmd = args[0].Trim().ToLowerInvariant();
            try
            {
                switch (cmd)
                {
                    case "boot":
                        if (LiTerEngine.IsDistroInstalled()) LiTerEngine.StartDockerEngine();
                        if (OllamaEngine.IsInstalled() && OllamaEngine.LoadSettings().AutoSyncWithLiTer)
                        {
                            string omsg;
                            OllamaEngine.StartServer(msg => Console.WriteLine(msg), out omsg);
                        }
                        return 0;
                    case "ollama":
                        string sub = args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "status";
                        if (sub == "start")
                        {
                            string sm;
                            bool ok = OllamaEngine.StartServer(msg => Console.WriteLine(msg), out sm);
                            Console.WriteLine(sm);
                            return ok ? 0 : 1;
                        }
                        if (sub == "stop")
                        {
                            OllamaEngine.StopServer(msg => Console.WriteLine(msg));
                            return 0;
                        }
                        if (sub == "pull" && args.Length > 2)
                            return OllamaEngine.PullModel(args[2], msg => Console.WriteLine(msg));
                        if (sub == "install")
                        {
                            OllamaEngine.DownloadAndInstallPortable(null, msg => Console.WriteLine(msg), CancellationToken.None);
                            return 0;
                        }
                        if (sub == "catalog")
                        {
                            string q = args.Length > 2 ? args[2] : "";
                            string srcInfo;
                            var cat = OllamaEngine.FetchCatalog(q, "popular", true, out srcInfo);
                            Console.WriteLine(srcInfo);
                            for (int ci = 0; ci < Math.Min(10, cat.Count); ci++)
                                Console.WriteLine("  " + cat[ci].Name + " [" + cat[ci].ParamsText + "] (" + cat[ci].Capabilities + ")");
                            return 0;
                        }
                        if (sub == "tags" && args.Length > 2)
                        {
                            var inst = OllamaEngine.GetInstalledModelNames();
                            var tags = OllamaEngine.FetchModelTags(args[2], inst);
                            for (int ti = 0; ti < Math.Min(10, tags.Count); ti++)
                                Console.WriteLine("  " + tags[ti].FullName + " | " + tags[ti].SizeText + " | " + tags[ti].ContextText);
                            return 0;
                        }
                        var ost = OllamaEngine.GetStatus();
                        Console.WriteLine("Installed=" + ost.Installed + " Running=" + ost.Running + " Models=" + ost.ModelCount + " (" + ost.ModelsSizeText + ")");
                        return 0;
                    case "stop":
                        OllamaEngine.StopServer(null);
                        return LiTerEngine.StopDistro(null);
                    case "autostart":
                        string mode = args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "";
                        if (mode == "on" || mode == "enable") return LiTerEngine.SetAutostart(true, null);
                        if (mode == "off" || mode == "disable") return LiTerEngine.SetAutostart(false, null);
                        return 1;
                    case "uninstall":
                        return LiTerEngine.UninstallDistro(msg => Console.WriteLine(msg));
                    case "install":
                        bool forceInstall = args.Length > 1 && args[1].Trim().Equals("--force", StringComparison.OrdinalIgnoreCase);
                        LiTerEngine.InstallDistro(forceInstall, msg => Console.WriteLine(msg));
                        return 0;
                    default:
                        return 0;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
    }

    internal sealed class DashboardForm : Form
    {
        private Label lblDistroVal;
        private Label lblDockerVal;
        private Label lblOllamaVal;
        private Label lblAutostartVal;
        private Label lblDiskVal;
        private Label lblSidebarStatus;
        private Label lblDataPath;
        private Label lblProjectCount;

        // Sidebar nav
        private ModernButton navDashboard;
        private ModernButton navOllama;
        private ModernButton navConsole;
        private ModernButton navSettings;

        // Pages
        private Panel pageDashboard;
        private Panel pageOllama;
        private Panel pageConsole;
        private Panel pageSettings;

        // Ollama Portable controls
        private Label lblOllamaEngineBadge;
        private Label lblOllamaPathInfo;
        private Label lblOllamaProgress;
        private ProgressBar ollamaProgress;
        private ModernButton btnOllamaStart;
        private ModernButton btnOllamaStop;
        private ModernButton btnOllamaInstall;
        private ModernButton btnOllamaCancelDl;
        private ModernButton btnOllamaImportZip;
        private ModernButton btnOllamaCopySys;
        private ModernButton btnOllamaOpenFolder;
        private ModernButton btnOllamaOpenWebUi;
        private CheckBox chkOllamaAutoSync;
        private CheckBox chkOllamaExpose;
        private ComboBox cmbOllamaModel;
        private ModernButton btnOllamaBrowse;
        private ModernButton btnOllamaPull;
        private ModernButton btnOllamaCancelPull;
        private ModernButton btnOllamaDelModel;
        private ModernButton btnOllamaChat;
        private DataGridView gridOllamaModels;
        private CancellationTokenSource ollamaCts;
        private CancellationTokenSource ollamaPullCts;
        private bool suppressOllamaOptionEvent;
        private string lastOllamaGridSig = "";

        // Quick & engine controls
        private ModernButton btnStartAll;
        private ModernButton btnOpenTerminal;
        private ModernButton btnOpenContainers;
        private ModernButton btnDockerPs;
        private ModernButton btnStopVm;
        private ModernButton btnRefresh;

        // Settings controls
        private CheckBox chkSidebarAutostart;
        private CheckBox chkSettingsAutostart;
        private ModernButton btnEditWslConfig;
        private ModernButton btnPrune;
        private ModernButton btnCheckUpdate;
        private ModernButton btnUpdateSidebar;
        private ModernButton btnInstall;
        private ModernButton btnUninstall;

        // Container Manager controls (Modern Dark DataGridView)
        private DataGridView gridStacks;
        private ModernButton btnStackAdd;
        private ModernButton btnStackEdit;
        private ModernButton btnStackRun;
        private ModernButton btnStackStop;
        private ModernButton btnStackBrowser;
        private ModernButton btnStackDelete;

        // Mini log on Dashboard + Full log on Console tab
        private TextBox txtLogMini;
        private TextBox txtLogFull;

        private bool busy;
        private bool isRefreshing;
        private bool suppressAutostartEvent;
        private bool isInstalled;
        private bool isAutostartOn;
        private System.Windows.Forms.Timer liveStatusTimer;
        private string lastGridSignature = "";
        private List<StackInfo> currentStacks = new List<StackInfo>();
        private UpdateInfo latestUpdate;

        public DashboardForm()
        {
            Text = "LiTer v" + Program.AppVersion + " — Linux Terminal & Docker Homelab (" + Program.ModeLabel + ")";
            Size = new Size(1160, 760);
            MinimumSize = new Size(1040, 680);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9.5f);
            DoubleBuffered = true;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Directory.CreateDirectory(Program.ContainersDir);

            BuildUi();
            liveStatusTimer = new System.Windows.Forms.Timer { Interval = 7000 };
            liveStatusTimer.Tick += async (s, e) =>
            {
                if (busy || isRefreshing || !Visible || WindowState == FormWindowState.Minimized) return;
                await RefreshStatusAsync(true);
            };
            HandleCreated += (s, e) => NativeUi.ApplyDarkTitleBar(Handle);
            Shown += async (s, e) =>
            {
                NativeUi.ApplyDarkTitleBar(Handle);
                await RefreshStatusAsync(false);
                liveStatusTimer.Start();
                if (OllamaEngine.IsInstalled() && OllamaEngine.LoadSettings().AutoSyncWithLiTer)
                {
                    await Task.Run(() =>
                    {
                        string sm;
                        OllamaEngine.StartServer(AppendLog, out sm);
                    });
                    await RefreshStatusAsync(true);
                }
                await OnCheckUpdateAsync(true);
                await SyncOllamaDropdownAsync();
            };
            FormClosed += (s, e) =>
            {
                if (liveStatusTimer != null) liveStatusTimer.Stop();
                if (ollamaCts != null) ollamaCts.Cancel();
                if (ollamaPullCts != null) ollamaPullCts.Cancel();
            };
        }

        private void BuildUi()
        {
            // 1. Left Modern Sidebar (248px so labels never clip at 125%/150% DPI)
            var sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 248,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(14, 16, 14, 16)
            };
            sidebar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
            };

            // Brand header inside sidebar
            var lblBrand = new Label
            {
                Text = ">_ LiTer",
                Font = new Font("Consolas", 19f, FontStyle.Bold),
                ForeColor = Theme.AccentGreen,
                AutoSize = true,
                Location = new Point(16, 14)
            };

            var lblTag = new Label
            {
                Text = "v" + Program.AppVersion + " • " + Program.ModeLabel,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = Theme.TextMuted,
                AutoSize = true,
                Location = new Point(18, 52)
            };

            navDashboard = MakeNavBtn("▣   Dashboard & Projects", 90, true);
            navDashboard.Click += (s, e) => ShowPage("dashboard");

            navOllama = MakeNavBtn("🤖   Local AI (Ollama)", 134, false);
            navOllama.Click += (s, e) => ShowPage("ollama");

            navConsole = MakeNavBtn("⌘   Activity Console", 178, false);
            navConsole.Click += (s, e) => ShowPage("console");

            navSettings = MakeNavBtn("⚙   Settings & WSL2", 222, false);
            navSettings.Click += (s, e) => ShowPage("settings");

            btnUpdateSidebar = MakeModernBtn("⬆  Update Tersedia", Color.FromArgb(24, 62, 36), Color.FromArgb(34, 86, 52), Theme.AccentGreen, 220, 32);
            btnUpdateSidebar.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnUpdateSidebar.Location = new Point(14, 268);
            btnUpdateSidebar.Visible = false;
            btnUpdateSidebar.Click += async (s, e) => await OnCheckUpdateAsync(false);

            // Sidebar bottom quick-engine card
            var engineCard = new RoundedPanel
            {
                Dock = DockStyle.Bottom,
                Height = 194,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Padding = new Padding(12, 10, 12, 10)
            };

            lblSidebarStatus = new Label
            {
                Text = "● Checking engine...",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(12, 10),
                Size = new Size(196, 20)
            };

            btnStartAll = MakeModernBtn("▶  Start All", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 196, 34);
            btnStartAll.BorderColor = Color.Transparent;
            btnStartAll.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnStartAll.Location = new Point(12, 36);
            btnStartAll.Click += async (s, e) => await OnStartAllAsync();

            btnOpenTerminal = MakeModernBtn(">_  Open Terminal", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentGreen, 196, 34);
            btnOpenTerminal.Font = new Font("Consolas", 9f, FontStyle.Bold);
            btnOpenTerminal.Location = new Point(12, 78);
            btnOpenTerminal.Click += async (s, e) => await OnOpenTerminalAsync();

            btnStopVm = MakeModernBtn("⏹  Stop All (0 MB)", Color.FromArgb(52, 36, 22), Color.FromArgb(72, 48, 28), Theme.AccentAmber, 196, 34);
            btnStopVm.Location = new Point(12, 120);
            btnStopVm.Click += async (s, e) => await OnStopVmAsync();

            chkSidebarAutostart = new CheckBox
            {
                Text = "Autostart saat Windows nyala",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 8.1f, FontStyle.Bold),
                Location = new Point(14, 161),
                Size = new Size(194, 24),
                Cursor = Cursors.Hand
            };
            chkSidebarAutostart.CheckedChanged += async (s, e) =>
            {
                if (!suppressAutostartEvent) await OnSetAutostartAsync(chkSidebarAutostart.Checked);
            };

            engineCard.Controls.AddRange(new Control[] { lblSidebarStatus, btnStartAll, btnOpenTerminal, btnStopVm, chkSidebarAutostart });
            sidebar.Controls.AddRange(new Control[] { lblBrand, lblTag, navDashboard, navOllama, navConsole, navSettings, btnUpdateSidebar, engineCard });

            // 2. Right Main Content Container
            var contentHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgWindow,
                Padding = new Padding(22, 16, 22, 18)
            };

            // Top bar inside content
            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = Theme.BgWindow
            };

            var lblPageHeading = new Label
            {
                Text = "Managed Docker Homelab",
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(0, 4)
            };

            var topRightFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0)
            };

            btnRefresh = MakeModernBtn("↻  Refresh", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 108, 34);
            btnRefresh.Click += async (s, e) => await RefreshStatusAsync();

            btnDockerPs = MakeModernBtn("🐳  Docker PS", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 126, 34);
            btnDockerPs.Margin = new Padding(0, 0, 8, 0);
            btnDockerPs.Click += async (s, e) => await OnCheckDockerAsync();

            btnOpenContainers = MakeModernBtn("📂  Containers", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 134, 34);
            btnOpenContainers.Margin = new Padding(0, 0, 8, 0);
            btnOpenContainers.Click += (s, e) => OnOpenContainersFolder();

            topRightFlow.Controls.AddRange(new Control[] { btnRefresh, btnDockerPs, btnOpenContainers });
            topBar.Controls.Add(lblPageHeading);
            topBar.Controls.Add(topRightFlow);

            // Build the 4 pages
            pageDashboard = BuildDashboardPage();
            pageOllama = BuildOllamaPage();
            pageConsole = BuildConsolePage();
            pageSettings = BuildSettingsPage();

            var pagesContainer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgWindow,
                Padding = new Padding(0, 8, 0, 0)
            };
            pagesContainer.Controls.Add(pageSettings);
            pagesContainer.Controls.Add(pageConsole);
            pagesContainer.Controls.Add(pageOllama);
            pagesContainer.Controls.Add(pageDashboard);

            contentHost.Controls.Add(pagesContainer);
            contentHost.Controls.Add(topBar);

            Controls.Add(contentHost);
            Controls.Add(sidebar);

            ShowPage("dashboard");
            AppendLog("LiTer Dashboard siap. Folder project: " + Program.ContainersDir);
            AppendLog("Klik '+ Create Project' untuk membuat stack multi-modul, atau '▶ Start All' untuk menyalakan Docker Engine.");
        }

        private Panel BuildDashboardPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };

            // 1. 5 Stat Cards with colored top accent strips
            var statGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 86,
                ColumnCount = 5,
                RowCount = 1,
                BackColor = Theme.BgWindow
            };
            for (int i = 0; i < 5; i++) statGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));

            statGrid.Controls.Add(MakeStatCard("WSL2 DISTRO", Theme.AccentGreen, out lblDistroVal), 0, 0);
            statGrid.Controls.Add(MakeStatCard("DOCKER ENGINE", Theme.AccentBlue, out lblDockerVal), 1, 0);
            statGrid.Controls.Add(MakeStatCard("OLLAMA AI", Theme.AccentGreen, out lblOllamaVal), 2, 0);
            statGrid.Controls.Add(MakeStatCard("AUTOSTART", Theme.AccentPurple, out lblAutostartVal), 3, 0);
            statGrid.Controls.Add(MakeStatCard("DISK (VHDX)", Theme.AccentAmber, out lblDiskVal), 4, 0);

            // 2. Projects / Container Manager Rounded Card (separate title row & toolbar row so text NEVER overlaps)
            var projectsCard = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Padding = new Padding(16, 12, 16, 14)
            };

            var projTitleRow = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = Theme.BgCard };
            lblProjectCount = new Label
            {
                Text = "PROJECTS & CONTAINERS",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(0, 2)
            };
            projTitleRow.Controls.Add(lblProjectCount);

            var projToolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 42,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgCard,
                Padding = new Padding(0, 4, 0, 6)
            };

            btnStackAdd = MakeModernBtn("+ Create Project", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 150, 32);
            btnStackAdd.BorderColor = Color.Transparent;
            btnStackAdd.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnStackAdd.FitText(28);
            btnStackAdd.Margin = new Padding(0, 0, 8, 0);
            btnStackAdd.Click += async (s, e) => await OnAddStackAsync();

            btnStackEdit = MakeModernBtn("✏ Edit", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 84, 32);
            btnStackEdit.Margin = new Padding(0, 0, 8, 0);
            btnStackEdit.Click += async (s, e) => await OnEditStackAsync();

            btnStackRun = MakeModernBtn("▶ Run", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentGreen, 84, 32);
            btnStackRun.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnStackRun.Margin = new Padding(0, 0, 8, 0);
            btnStackRun.Click += async (s, e) => await OnRunStackAsync();

            btnStackStop = MakeModernBtn("⏹ Stop", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentAmber, 84, 32);
            btnStackStop.Margin = new Padding(0, 0, 8, 0);
            btnStackStop.Click += async (s, e) => await OnStopStackAsync();

            btnStackBrowser = MakeModernBtn("🌐 Open", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 92, 32);
            btnStackBrowser.Margin = new Padding(0, 0, 8, 0);
            btnStackBrowser.Click += async (s, e) => await OnOpenStackBrowserAsync();

            btnStackDelete = MakeModernBtn("🗑 Hapus", Color.FromArgb(58, 26, 34), Color.FromArgb(80, 34, 44), Theme.AccentRed, 96, 32);
            btnStackDelete.Click += async (s, e) => await OnDeleteStackAsync();

            projToolbar.Controls.AddRange(new Control[] {
                btnStackAdd, btnStackEdit, btnStackRun, btnStackStop, btnStackBrowser, btnStackDelete
            });

            gridStacks = CreateModernDarkGrid();
            gridStacks.CellDoubleClick += async (s, e) => { if (e.RowIndex >= 0) await OnEditStackAsync(); };

            projectsCard.Controls.Add(gridStacks);
            projectsCard.Controls.Add(projToolbar);
            projectsCard.Controls.Add(projTitleRow);

            // 3. Compact Live Activity Log at Bottom
            var miniLogCard = new RoundedPanel
            {
                Dock = DockStyle.Bottom,
                Height = 138,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Padding = new Padding(14, 8, 14, 10)
            };

            var lblMiniLog = new Label
            {
                Text = "RECENT ACTIVITY",
                Dock = DockStyle.Top,
                Height = 20,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 7.8f, FontStyle.Bold)
            };

            txtLogMini = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.BgInput,
                ForeColor = Color.FromArgb(196, 206, 236),
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 8.8f)
            };

            miniLogCard.Controls.Add(txtLogMini);
            miniLogCard.Controls.Add(lblMiniLog);

            var wrapProjects = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 12, 0, 12), BackColor = Theme.BgWindow };
            wrapProjects.Controls.Add(projectsCard);

            page.Controls.Add(wrapProjects);
            page.Controls.Add(miniLogCard);
            page.Controls.Add(statGrid);
            return page;
        }

        private Panel BuildOllamaPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };
            var cfg = OllamaEngine.LoadSettings();

            var cardEngine = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 250,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentGreen,
                Padding = new Padding(18, 14, 18, 14)
            };

            var hdrRow = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = Theme.BgCard };
            var lblTitle = new Label
            {
                Text = "Full Portable Local AI — Ollama Engine (Windows GPU/CPU)",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(0, 2)
            };
            lblOllamaEngineBadge = new Label
            {
                Text = "Checking...",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Theme.TextMuted,
                AutoSize = true,
                Dock = DockStyle.Right,
                TextAlign = ContentAlignment.MiddleRight
            };
            hdrRow.Controls.Add(lblTitle);
            hdrRow.Controls.Add(lblOllamaEngineBadge);

            lblOllamaPathInfo = new Label
            {
                Text = "Folder Portable : " + Program.OllamaDir +
                       "\nModels Folder   : " + Program.OllamaModelsDir +
                       "\nAPI Lokal / LAN : http://localhost:11434  |  Dari Container Docker: http://host.docker.internal:11434",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Consolas", 8.6f),
                Location = new Point(18, 44),
                AutoSize = true
            };

            suppressOllamaOptionEvent = true;
            chkOllamaAutoSync = new CheckBox
            {
                Text = "Ikut aktif otomatis saat LiTer dibuka / Start All, & mati 0 MB saat Stop All",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Location = new Point(18, 102),
                AutoSize = true,
                Checked = cfg.AutoSyncWithLiTer,
                Cursor = Cursors.Hand
            };
            chkOllamaExpose = new CheckBox
            {
                Text = "Expose ke Container Docker & LAN (OLLAMA_HOST=0.0.0.0:11434)",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 8.8f),
                Location = new Point(18, 126),
                AutoSize = true,
                Checked = cfg.ExposeNetwork,
                Cursor = Cursors.Hand
            };
            suppressOllamaOptionEvent = false;

            chkOllamaAutoSync.CheckedChanged += (s, e) => SaveOllamaSettingsFromUi();
            chkOllamaExpose.CheckedChanged += (s, e) => SaveOllamaSettingsFromUi();

            var btnRow = new FlowLayoutPanel
            {
                Location = new Point(18, 154),
                Size = new Size(850, 40),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgCard
            };

            btnOllamaStart = MakeModernBtn("▶  Start Ollama", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 130, 34);
            btnOllamaStart.BorderColor = Color.Transparent;
            btnOllamaStart.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnOllamaStart.Margin = new Padding(0, 0, 8, 0);
            btnOllamaStart.Click += async (s, e) => await OnOllamaStartAsync();

            btnOllamaStop = MakeModernBtn("⏹  Stop (0 MB)", Color.FromArgb(52, 36, 22), Color.FromArgb(72, 48, 28), Theme.AccentAmber, 125, 34);
            btnOllamaStop.Margin = new Padding(0, 0, 8, 0);
            btnOllamaStop.Click += async (s, e) => await OnOllamaStopAsync();

            btnOllamaInstall = MakeModernBtn("⬇  Download Portable", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 168, 34);
            btnOllamaInstall.Margin = new Padding(0, 0, 8, 0);
            btnOllamaInstall.Click += async (s, e) => await OnOllamaDownloadInstallAsync();

            btnOllamaCancelDl = MakeModernBtn("✕ Batal", Color.FromArgb(62, 26, 34), Color.FromArgb(88, 36, 46), Theme.AccentRed, 80, 34);
            btnOllamaCancelDl.Margin = new Padding(0, 0, 8, 0);
            btnOllamaCancelDl.Visible = false;
            btnOllamaCancelDl.Click += (s, e) => { if (ollamaCts != null) ollamaCts.Cancel(); };

            btnOllamaImportZip = MakeModernBtn("📦 Import ZIP", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 118, 34);
            btnOllamaImportZip.Margin = new Padding(0, 0, 8, 0);
            btnOllamaImportZip.Click += async (s, e) => await OnOllamaImportZipAsync();

            btnOllamaCopySys = MakeModernBtn("📋 Salin Sistem", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 126, 34);
            btnOllamaCopySys.Margin = new Padding(0, 0, 8, 0);
            btnOllamaCopySys.Visible = OllamaEngine.FindSystemOllamaDir() != null;
            btnOllamaCopySys.Click += async (s, e) => await OnOllamaCopySystemAsync();

            btnOllamaOpenFolder = MakeModernBtn("📂 Folder", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 96, 34);
            btnOllamaOpenFolder.Click += (s, e) =>
            {
                Directory.CreateDirectory(Program.OllamaDir);
                Process.Start("explorer.exe", "\"" + Program.OllamaDir + "\"");
            };

            btnRow.Controls.AddRange(new Control[] {
                btnOllamaStart, btnOllamaStop, btnOllamaInstall, btnOllamaCancelDl, btnOllamaImportZip, btnOllamaCopySys, btnOllamaOpenFolder
            });

            ollamaProgress = new ProgressBar
            {
                Location = new Point(18, 202),
                Size = new Size(520, 10),
                Style = ProgressBarStyle.Continuous,
                Visible = false
            };

            lblOllamaProgress = new Label
            {
                Text = "Tips: seluruh biner ollama.exe + lib GPU + folder models/ ikut pindah ke mana pun LiTer dibuka.",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(18, 218),
                AutoSize = true
            };

            cardEngine.Controls.AddRange(new Control[] {
                hdrRow, lblOllamaPathInfo, chkOllamaAutoSync, chkOllamaExpose, btnRow, ollamaProgress, lblOllamaProgress
            });

            var spacer = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgWindow };

            var cardModels = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Padding = new Padding(16, 12, 16, 14)
            };

            var mHdr = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = Theme.BgCard };
            var lblModels = new Label
            {
                Text = "PORTABLE MODELS (Tersimpan di ollama\\models\\)",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(0, 2)
            };
            mHdr.Controls.Add(lblModels);

            var mBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 42,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgCard,
                Padding = new Padding(0, 4, 0, 6)
            };

            cmbOllamaModel = new ComboBox
            {
                Width = 195,
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Consolas", 9.3f),
                FlatStyle = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDown,
                Margin = new Padding(0, 2, 6, 0)
            };
            cmbOllamaModel.Items.AddRange(new object[] {
                "qwen2.5-coder:1.5b",
                "llama3.2:3b",
                "qwen2.5:3b",
                "gemma2:2b",
                "deepseek-r1:1.5b",
                "nomic-embed-text"
            });
            cmbOllamaModel.SelectedIndex = 0;

            btnOllamaBrowse = MakeModernBtn("🔍 Browse / Sync", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 134, 32);
            btnOllamaBrowse.Margin = new Padding(0, 0, 6, 0);
            btnOllamaBrowse.Click += async (s, e) => await OnOllamaBrowseCatalogAsync();

            btnOllamaPull = MakeModernBtn("⬇ Pull", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 84, 32);
            btnOllamaPull.BorderColor = Color.Transparent;
            btnOllamaPull.Margin = new Padding(0, 0, 6, 0);
            btnOllamaPull.Click += async (s, e) => await OnOllamaPullModelAsync();

            btnOllamaCancelPull = MakeModernBtn("✕ Batal", Color.FromArgb(62, 26, 34), Color.FromArgb(88, 36, 46), Theme.AccentRed, 76, 32);
            btnOllamaCancelPull.Margin = new Padding(0, 0, 6, 0);
            btnOllamaCancelPull.Visible = false;
            btnOllamaCancelPull.Click += (s, e) => { if (ollamaPullCts != null) ollamaPullCts.Cancel(); };

            btnOllamaChat = MakeModernBtn("💬 Chat CLI", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentGreen, 108, 32);
            btnOllamaChat.Margin = new Padding(0, 0, 6, 0);
            btnOllamaChat.Click += (s, e) => OnOllamaChatCli();

            btnOllamaDelModel = MakeModernBtn("🗑 Hapus", Color.FromArgb(58, 26, 34), Color.FromArgb(80, 34, 44), Theme.AccentRed, 88, 32);
            btnOllamaDelModel.Margin = new Padding(0, 0, 6, 0);
            btnOllamaDelModel.Click += async (s, e) => await OnOllamaDeleteModelAsync();

            btnOllamaOpenWebUi = MakeModernBtn("🚀 Open WebUI", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentPurple, 128, 32);
            btnOllamaOpenWebUi.Click += async (s, e) => await OnAddStackWithPresetAsync("openwebui");

            mBar.Controls.AddRange(new Control[] { cmbOllamaModel, btnOllamaBrowse, btnOllamaPull, btnOllamaCancelPull, btnOllamaChat, btnOllamaDelModel, btnOllamaOpenWebUi });

            gridOllamaModels = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Theme.BgInput,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(30, 33, 44),
                EnableHeadersVisualStyles = false,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                ColumnHeadersHeight = 32,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowTemplate = { Height = 34 }
            };
            gridOllamaModels.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(20, 22, 30),
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                Padding = new Padding(8, 0, 8, 0)
            };
            gridOllamaModels.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Consolas", 9.2f),
                SelectionBackColor = Color.FromArgb(36, 42, 58),
                SelectionForeColor = Color.White,
                Padding = new Padding(8, 0, 8, 0)
            };
            gridOllamaModels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "MODEL NAME", FillWeight = 52 });
            gridOllamaModels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SIZE", FillWeight = 22 });
            gridOllamaModels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "MEMORY STATUS", FillWeight = 26 });

            cardModels.Controls.Add(gridOllamaModels);
            cardModels.Controls.Add(mBar);
            cardModels.Controls.Add(mHdr);

            page.Controls.Add(cardModels);
            page.Controls.Add(spacer);
            page.Controls.Add(cardEngine);
            return page;
        }

        private Panel BuildConsolePage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };
            var card = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Padding = new Padding(16, 12, 16, 14)
            };

            var hdr = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Theme.BgCard };
            var lbl = new Label
            {
                Text = "LIVE ENGINE & DOCKER ACTIVITY CONSOLE",
                ForeColor = Theme.TextPrimary,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(0, 8)
            };
            var btnClear = MakeModernBtn("Clear Log", Theme.BtnSurface, Theme.BgCardHover, Theme.TextMuted, 90, 28);
            btnClear.Dock = DockStyle.Right;
            btnClear.Click += (s, e) => { txtLogMini.Clear(); txtLogFull.Clear(); };

            hdr.Controls.Add(lbl);
            hdr.Controls.Add(btnClear);

            txtLogFull = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.BgInput,
                ForeColor = Color.FromArgb(205, 214, 244),
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9.5f)
            };

            card.Controls.Add(txtLogFull);
            card.Controls.Add(hdr);
            page.Controls.Add(card);
            return page;
        }

        private Panel BuildSettingsPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };

            var cardWs = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 208,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentBlue,
                Padding = new Padding(18, 16, 18, 14)
            };

            var lblWsTitle = new Label
            {
                Text = "Workspace & Resource Configuration",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(18, 16)
            };

            lblDataPath = new Label
            {
                Text = "Versi      : v" + Program.AppVersion + " (" + Program.ModeLabel + ")\nApp Dir    : " + Program.AppDir + "\nContainers : " + Program.ContainersDir + "\nWSL2 Disk  : " + Program.WslDir + "\\ext4.vhdx",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Consolas", 8.8f),
                AutoSize = true,
                Location = new Point(18, 46)
            };

            chkSettingsAutostart = new CheckBox
            {
                Text = "Jalankan layanan LiTer & Docker Engine otomatis saat Windows dimulai (Autostart)",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                Location = new Point(18, 118),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkSettingsAutostart.CheckedChanged += async (s, e) =>
            {
                if (!suppressAutostartEvent) await OnSetAutostartAsync(chkSettingsAutostart.Checked);
            };

            var row1 = new FlowLayoutPanel
            {
                Location = new Point(18, 152),
                Size = new Size(820, 44),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgCard
            };

            btnEditWslConfig = MakeModernBtn("⚙  Edit .wslconfig (RAM)", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 185, 36);
            btnEditWslConfig.Margin = new Padding(0, 0, 10, 0);
            btnEditWslConfig.Click += (s, e) => OnEditWslConfig();

            btnPrune = MakeModernBtn("🧹  Prune Docker & Shrink Disk", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 215, 36);
            btnPrune.Margin = new Padding(0, 0, 10, 0);
            btnPrune.Click += async (s, e) => await OnPruneDockerAsync();

            btnCheckUpdate = MakeModernBtn("🔄  Cek Update (v" + Program.AppVersion + ")", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentGreen, 185, 36);
            btnCheckUpdate.Click += async (s, e) => await OnCheckUpdateAsync(false);

            row1.Controls.AddRange(new Control[] { btnEditWslConfig, btnPrune, btnCheckUpdate });
            cardWs.Controls.AddRange(new Control[] { lblWsTitle, lblDataPath, chkSettingsAutostart, row1 });

            var spacer = new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Theme.BgWindow };

            var cardDanger = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 128,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentRed,
                Padding = new Padding(18, 16, 18, 14)
            };

            var lblDanger = new Label
            {
                Text = "Distro Lifecycle (Install / Reinstall / Uninstall)",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(18, 16)
            };

            var lblDangerHint = new Label
            {
                Text = "Folder containers\\ milikmu tidak akan dihapus saat Reinstall atau Uninstall.",
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.8f),
                AutoSize = true,
                Location = new Point(18, 44)
            };

            var row2 = new FlowLayoutPanel
            {
                Location = new Point(18, 76),
                Size = new Size(640, 44),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgCard
            };

            btnInstall = MakeModernBtn("⬇  Install / Setup LiTer", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 185, 36);
            btnInstall.BorderColor = Color.Transparent;
            btnInstall.Margin = new Padding(0, 0, 10, 0);
            btnInstall.Click += async (s, e) => await OnInstallAsync();

            btnUninstall = MakeModernBtn("🗑  Uninstall LiTer", Color.FromArgb(62, 26, 34), Color.FromArgb(88, 36, 46), Theme.AccentRed, 155, 36);
            btnUninstall.Click += async (s, e) => await OnUninstallAsync();

            row2.Controls.AddRange(new Control[] { btnInstall, btnUninstall });
            cardDanger.Controls.AddRange(new Control[] { lblDanger, lblDangerHint, row2 });

            page.Controls.Add(cardDanger);
            page.Controls.Add(spacer);
            page.Controls.Add(cardWs);
            return page;
        }

        private DataGridView CreateModernDarkGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Theme.BgInput,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(30, 33, 44),
                EnableHeadersVisualStyles = false,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                ColumnHeadersHeight = 34,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowTemplate = { Height = 36 }
            };

            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(20, 22, 30),
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                Padding = new Padding(8, 0, 8, 0),
                SelectionBackColor = Color.FromArgb(20, 22, 30),
                SelectionForeColor = Theme.TextMuted
            };

            g.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Consolas", 9.2f),
                SelectionBackColor = Color.FromArgb(36, 42, 58),
                SelectionForeColor = Color.White,
                Padding = new Padding(8, 0, 8, 0)
            };

            g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(17, 19, 26),
                ForeColor = Theme.TextPrimary,
                SelectionBackColor = Color.FromArgb(36, 42, 58),
                SelectionForeColor = Color.White
            };

            g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PROJECT", FillWeight = 22 });
            g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "MODULES / IMAGES", FillWeight = 36 });
            g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PORTS", FillWeight = 20 });
            g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STATUS", FillWeight = 22 });

            return g;
        }

        private RoundedPanel MakeStatCard(string title, Color accent, out Label valueLabel)
        {
            var card = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = accent,
                Margin = new Padding(0, 0, 10, 0),
                Padding = new Padding(14, 12, 14, 10)
            };

            var lblTitle = new Label
            {
                Text = title,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 7.6f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 14)
            };

            valueLabel = new Label
            {
                Text = "Checking...",
                ForeColor = Theme.TextPrimary,
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 38)
            };

            card.Controls.Add(lblTitle);
            card.Controls.Add(valueLabel);
            return card;
        }

        private ModernButton MakeNavBtn(string text, int y, bool active)
        {
            return new ModernButton
            {
                Text = text,
                Location = new Point(12, y),
                Size = new Size(222, 38),
                BaseColor = Theme.BgSidebar,
                HoverColor = Theme.BgCard,
                BorderColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                IsNavActive = active,
                Font = new Font("Segoe UI", 9.2f, active ? FontStyle.Bold : FontStyle.Regular)
            };
        }

        private ModernButton MakeModernBtn(string text, Color bg, Color hover, Color fg, int width, int height)
        {
            var btn = new ModernButton
            {
                Text = text,
                BaseColor = bg,
                HoverColor = hover,
                ForeColor = fg,
                BorderColor = Theme.BorderSubtle,
                MinWidth = width,
                Size = new Size(width, height)
            };
            btn.FitText(26);
            return btn;
        }

        private void ShowPage(string key)
        {
            pageDashboard.Visible = key == "dashboard";
            pageOllama.Visible = key == "ollama";
            pageConsole.Visible = key == "console";
            pageSettings.Visible = key == "settings";

            navDashboard.IsNavActive = key == "dashboard";
            navOllama.IsNavActive = key == "ollama";
            navConsole.IsNavActive = key == "console";
            navSettings.IsNavActive = key == "settings";

            if (navDashboard != null)
            {
                navDashboard.Font = new Font("Segoe UI", 9.2f, navDashboard.IsNavActive ? FontStyle.Bold : FontStyle.Regular);
                navOllama.Font = new Font("Segoe UI", 9.2f, navOllama.IsNavActive ? FontStyle.Bold : FontStyle.Regular);
                navConsole.Font = new Font("Segoe UI", 9.2f, navConsole.IsNavActive ? FontStyle.Bold : FontStyle.Regular);
                navSettings.Font = new Font("Segoe UI", 9.2f, navSettings.IsNavActive ? FontStyle.Bold : FontStyle.Regular);
            }

            navDashboard.Invalidate();
            navOllama.Invalidate();
            navConsole.Invalidate();
            navSettings.Invalidate();
        }

        private void AppendLog(string line)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLog), line);
                return;
            }
            string formatted = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line + Environment.NewLine;
            txtLogMini.AppendText(formatted);
            txtLogFull.AppendText(formatted);
        }

        private void SetBusy(bool state)
        {
            busy = state;
            btnStartAll.Enabled = !state;
            btnOpenTerminal.Enabled = !state;
            btnOpenContainers.Enabled = !state;
            btnDockerPs.Enabled = !state && isInstalled;
            btnStopVm.Enabled = !state && isInstalled;
            btnPrune.Enabled = !state && isInstalled;
            chkSidebarAutostart.Enabled = !state && isInstalled;
            chkSettingsAutostart.Enabled = !state && isInstalled;
            btnInstall.Enabled = !state;
            btnUninstall.Enabled = !state && isInstalled;
            btnRefresh.Enabled = !state;
            btnStackAdd.Enabled = !state;
            btnStackEdit.Enabled = !state;
            btnStackRun.Enabled = !state;
            btnStackStop.Enabled = !state && isInstalled;
            btnStackBrowser.Enabled = !state;
            btnStackDelete.Enabled = !state;
            if (btnOllamaStart != null)
            {
                bool olInst = OllamaEngine.IsInstalled();
                btnOllamaStart.Enabled = !state && olInst;
                btnOllamaStop.Enabled = !state && olInst;
                btnOllamaInstall.Enabled = !state;
                btnOllamaImportZip.Enabled = !state;
                btnOllamaCopySys.Enabled = !state;
                btnOllamaBrowse.Enabled = !state;
                btnOllamaPull.Enabled = !state && olInst;
                btnOllamaDelModel.Enabled = !state && olInst;
                btnOllamaChat.Enabled = !state && olInst;
                btnOllamaOpenWebUi.Enabled = !state;
            }
            Cursor = state ? Cursors.WaitCursor : Cursors.Default;
        }

        private async Task RefreshStatusAsync(bool silent = false)
        {
            if (isRefreshing || (!silent && busy)) return;
            isRefreshing = true;
            if (!silent) SetBusy(true);
            try
            {
                string runningPsLines = null;
                var info = await Task.Run(() => LiTerEngine.GetStatus(!silent, out runningPsLines));
                var stacks = await Task.Run(() => LiTerEngine.ListStacks(info.DistroInstalled && info.DockerRunning, runningPsLines));
                var olStatus = await Task.Run(() => OllamaEngine.GetStatus());
                var olModels = await Task.Run(() => OllamaEngine.ListModels(olStatus.Running));
                isInstalled = info.DistroInstalled;
                isAutostartOn = info.AutostartEnabled;

                lblDistroVal.Text = info.DistroInstalled ? "Installed" : "Not Installed";
                lblDistroVal.ForeColor = info.DistroInstalled ? Theme.AccentGreen : Theme.AccentAmber;

                lblDockerVal.Text = !info.DistroInstalled
                    ? "—"
                    : (info.DockerRunning ? "Running" : "Idle (Auto)");
                lblDockerVal.ForeColor = info.DockerRunning ? Theme.AccentGreen : Theme.TextMuted;

                if (lblOllamaVal != null)
                {
                    lblOllamaVal.Text = !olStatus.Installed
                        ? "Not Installed"
                        : (olStatus.Running ? "Running :11434" : "Stopped (0 MB)");
                    lblOllamaVal.ForeColor = !olStatus.Installed
                        ? Theme.TextMuted
                        : (olStatus.Running ? Theme.AccentGreen : Theme.AccentAmber);
                }
                RenderOllamaPanel(olStatus, olModels);

                lblSidebarStatus.Text = !info.DistroInstalled
                    ? "○ Not Installed"
                    : (info.DockerRunning
                        ? (string.IsNullOrEmpty(info.DockerVersion) ? "● Docker Running" : "● Docker " + info.DockerVersion)
                        : "○ Docker Idle");
                lblSidebarStatus.ForeColor = info.DockerRunning ? Theme.AccentGreen : Theme.TextMuted;

                lblAutostartVal.Text = info.AutostartEnabled ? "ON" : "OFF";
                lblAutostartVal.ForeColor = info.AutostartEnabled ? Theme.AccentPurple : Theme.TextMuted;

                lblDiskVal.Text = info.VhdxSizeText;
                lblDiskVal.ForeColor = Theme.AccentAmber;

                suppressAutostartEvent = true;
                chkSidebarAutostart.Checked = info.AutostartEnabled;
                chkSidebarAutostart.ForeColor = info.AutostartEnabled ? Theme.AccentPurple : Theme.TextMuted;
                chkSettingsAutostart.Checked = info.AutostartEnabled;
                chkSettingsAutostart.ForeColor = info.AutostartEnabled ? Theme.AccentPurple : Theme.TextPrimary;
                suppressAutostartEvent = false;
                btnInstall.Text = info.DistroInstalled ? "↻  Reinstall LiTer" : "⬇  Install Sekarang";
                btnInstall.FitText(28);

                if (!busy)
                {
                    btnDockerPs.Enabled = isInstalled;
                    btnStopVm.Enabled = isInstalled;
                    btnPrune.Enabled = isInstalled;
                    chkSidebarAutostart.Enabled = isInstalled;
                    chkSettingsAutostart.Enabled = isInstalled;
                    btnUninstall.Enabled = isInstalled;
                    btnStackStop.Enabled = isInstalled;
                }

                RenderStacks(stacks);
            }
            catch (Exception ex)
            {
                if (!silent) AppendLog("ERROR cek status: " + ex.Message);
            }
            finally
            {
                if (!silent) SetBusy(false);
                isRefreshing = false;
            }
        }

        private void RenderStacks(List<StackInfo> stacks)
        {
            var sigBuilder = new StringBuilder();
            foreach (var st in stacks)
            {
                sigBuilder.Append(st.Name).Append('|').Append(st.Image).Append('|')
                    .Append(st.PortsDisplay).Append('|').Append(st.HasCompose).Append('|')
                    .Append(st.IsRunning).Append(';');
            }
            string sig = sigBuilder.ToString();
            if (sig == lastGridSignature && gridStacks.Rows.Count == stacks.Count)
            {
                currentStacks = stacks;
                return;
            }
            lastGridSignature = sig;

            string prevSelected = gridStacks.SelectedRows.Count > 0
                ? Convert.ToString(gridStacks.SelectedRows[0].Cells[0].Value)
                : null;

            currentStacks = stacks;
            gridStacks.Rows.Clear();
            lblProjectCount.Text = "PROJECTS & CONTAINERS (" + stacks.Count + ")";

            foreach (var st in stacks)
            {
                string statusText = !st.HasCompose
                    ? "○ Empty Project"
                    : (st.IsRunning ? "● Running" : "○ Stopped");

                int idx = gridStacks.Rows.Add(
                    st.Name,
                    st.HasCompose ? st.Image : "(Empty Project — klik Edit untuk pilih modul)",
                    string.IsNullOrEmpty(st.PortsDisplay) ? "—" : st.PortsDisplay,
                    statusText
                );

                var row = gridStacks.Rows[idx];
                row.Tag = st;
                row.Cells[3].Style.ForeColor = !st.HasCompose
                    ? Theme.AccentAmber
                    : (st.IsRunning ? Theme.AccentGreen : Theme.TextMuted);
                if (!st.HasCompose)
                    row.Cells[1].Style.ForeColor = Theme.TextMuted;

                if (prevSelected != null && st.Name == prevSelected)
                    row.Selected = true;
            }
        }

        private StackInfo GetSelectedStack()
        {
            if (gridStacks.SelectedRows.Count == 0)
            {
                MessageBox.Show("Pilih salah satu project di tabel terlebih dahulu.", "Container Manager",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }
            return gridStacks.SelectedRows[0].Tag as StackInfo;
        }

        private Task OnAddStackAsync()
        {
            return OnAddStackWithPresetAsync(null);
        }

        private async Task OnAddStackWithPresetAsync(string presetStackId)
        {
            var usedPorts = LiTerEngine.GetUsedPortsByStacks(null);
            using (var modal = new ContainerModalForm(null, null, usedPorts, presetStackId))
            {
                if (modal.ShowDialog(this) != DialogResult.OK) return;
                if (modal.BuildAlreadyCompleted)
                {
                    AppendLog("Project '" + modal.StackName + "' dibuat & dijalankan via modal.");
                    await RefreshStatusAsync();
                    return;
                }
                LiTerEngine.SaveStack(modal.StackName, modal.ComposeYaml, modal.HasNginx, modal.HasPhp, modal.HasSqlite, modal.HasAppFolder);
                AppendLog("Project '" + modal.StackName + "' dibuat di containers\\" + modal.StackName + "\\docker-compose.yml");
                if (modal.RunAfterSave)
                {
                    await RunStackByNameAsync(modal.StackName);
                }
                else
                {
                    await RefreshStatusAsync();
                }
            }
        }

        private async Task OnEditStackAsync()
        {
            var st = GetSelectedStack();
            if (st == null) return;
            string composeFile = LiTerEngine.FindComposeFile(st.FolderPath);
            string existingYaml = composeFile != null ? File.ReadAllText(composeFile) : null;
            var usedPorts = LiTerEngine.GetUsedPortsByStacks(st.Name);

            using (var modal = new ContainerModalForm(st.Name, existingYaml, usedPorts))
            {
                if (modal.ShowDialog(this) != DialogResult.OK) return;
                if (modal.BuildAlreadyCompleted)
                {
                    AppendLog("Project '" + modal.StackName + "' diperbarui & dijalankan via modal.");
                    await RefreshStatusAsync();
                    return;
                }
                LiTerEngine.SaveStack(modal.StackName, modal.ComposeYaml, modal.HasNginx, modal.HasPhp, modal.HasSqlite, modal.HasAppFolder);
                AppendLog("Project '" + modal.StackName + "' diperbarui.");
                if (modal.RunAfterSave)
                {
                    await RunStackByNameAsync(modal.StackName);
                }
                else
                {
                    await RefreshStatusAsync();
                }
            }
        }

        private async Task OnRunStackAsync()
        {
            var st = GetSelectedStack();
            if (st == null) return;
            if (!st.HasCompose)
            {
                var ans = MessageBox.Show(
                    "Folder '" + st.Name + "' masih Empty Project (belum memiliki docker-compose.yml).\nBuka pengaturan modul untuk mengisinya sekarang?",
                    "Empty Project",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (ans == DialogResult.Yes) await OnEditStackAsync();
                return;
            }
            await RunStackByNameAsync(st.Name);
        }

        private async Task RunStackByNameAsync(string stackName)
        {
            if (!isInstalled)
            {
                await OnInstallAsync();
                if (!isInstalled) return;
            }

            SetBusy(true);
            AppendLog("Menjalankan stack '" + stackName + "' (docker compose up -d)...");
            try
            {
                int hostPort = 0;
                foreach (var item in currentStacks)
                {
                    if (string.Equals(item.Name, stackName, StringComparison.OrdinalIgnoreCase))
                    {
                        hostPort = item.HostPort;
                        break;
                    }
                }
                int rc = await Task.Run(() =>
                {
                    int upRc = LiTerEngine.ComposeUp(stackName, AppendLog);
                    if (upRc == 0 && hostPort > 0)
                        LiTerEngine.WaitForHttpReady(hostPort, 30, AppendLog);
                    return upRc;
                });
                AppendLog(rc == 0
                    ? "Stack '" + stackName + "' berhasil dijalankan" + (hostPort > 0 ? " (http://localhost:" + hostPort + ")" : "!")
                    : "docker compose up selesai dengan kode " + rc);
            }
            catch (Exception ex)
            {
                AppendLog("ERROR Run stack: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnStopStackAsync()
        {
            var st = GetSelectedStack();
            if (st == null) return;
            SetBusy(true);
            AppendLog("Menghentikan stack '" + st.Name + "' (docker compose down)...");
            try
            {
                await Task.Run(() => LiTerEngine.ComposeDown(st.Name, false, AppendLog));
                AppendLog("Stack '" + st.Name + "' dihentikan.");
            }
            catch (Exception ex)
            {
                AppendLog("ERROR Stop stack: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnOpenStackBrowserAsync()
        {
            var st = GetSelectedStack();
            if (st == null) return;
            if (st.HostPort <= 0)
            {
                MessageBox.Show("Stack '" + st.Name + "' tidak memiliki port HTTP yang terdeteksi.", "Buka Browser",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string url = "http://localhost:" + st.HostPort;
            bool readyNow = await Task.Run(() => LiTerEngine.ProbeHttpOnce(st.HostPort));
            if (!readyNow)
            {
                AppendLog("Layanan " + url + " belum merespons — menunggu hingga siap (maks 20 detik)...");
                SetBusy(true);
                try
                {
                    readyNow = await Task.Run(() => LiTerEngine.WaitForHttpReady(st.HostPort, 20, AppendLog));
                }
                finally
                {
                    SetBusy(false);
                }
            }
            AppendLog(readyNow
                ? "Membuka browser: " + url
                : "Membuka browser: " + url + " (jika belum tampil, tunggu beberapa detik lalu refresh)");
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }

        private async Task OnDeleteStackAsync()
        {
            var st = GetSelectedStack();
            if (st == null) return;
            var r = MessageBox.Show(
                "Hentikan container dan hapus folder stack '" + st.Name + "' beserta file di:\n" + st.FolderPath + " ?",
                "Konfirmasi Hapus Container",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;

            SetBusy(true);
            try
            {
                await Task.Run(() =>
                {
                    if (isInstalled) LiTerEngine.ComposeDown(st.Name, true, AppendLog);
                    if (Directory.Exists(st.FolderPath))
                    {
                        Directory.Delete(st.FolderPath, true);
                        AppendLog("Folder stack dihapus: " + st.FolderPath);
                    }
                });
            }
            catch (Exception ex)
            {
                AppendLog("ERROR Hapus stack: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnStartAllAsync()
        {
            if (!isInstalled)
            {
                await OnInstallAsync();
                if (!isInstalled) return;
            }
            SetBusy(true);
            AppendLog("Menyalakan LiTer WSL2 & Docker Engine (dockerd)...");
            try
            {
                string msg = await Task.Run(() => LiTerEngine.StartDockerEngine());
                AppendLog(msg);

                if (OllamaEngine.IsInstalled() && OllamaEngine.LoadSettings().AutoSyncWithLiTer)
                {
                    string omsg = await Task.Run(() =>
                    {
                        string sm;
                        OllamaEngine.StartServer(AppendLog, out sm);
                        return sm;
                    });
                    AppendLog(omsg);
                }
            }
            catch (Exception ex)
            {
                AppendLog("ERROR Start All: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnOpenTerminalAsync()
        {
            if (!isInstalled)
            {
                await OnInstallAsync();
                if (!isInstalled) return;
            }
            AppendLog("Membuka terminal Linux LiTer di /containers ...");
            try
            {
                LiTerEngine.OpenTerminal();
                await Task.Delay(1200);
                await RefreshStatusAsync();
            }
            catch (Exception ex)
            {
                AppendLog("ERROR membuka terminal: " + ex.Message);
            }
        }

        private async Task OnInstallAsync()
        {
            bool force = false;
            if (isInstalled)
            {
                var r = MessageBox.Show(
                    "Distro 'LiTer' sudah terpasang.\nApakah kamu ingin REINSTALL bersih (menghapus container/data lama di dalam LiTer)?",
                    "Konfirmasi Reinstall",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return;
                force = true;
            }

            SetBusy(true);
            AppendLog("Memulai instalasi LiTer (Alpine WSL2 + Docker Engine + Compose)...");
            try
            {
                await Task.Run(() => LiTerEngine.InstallDistro(force, AppendLog));
                AppendLog("Instalasi selesai! Klik '▶ Buka Terminal Linux' untuk mulai.");
            }
            catch (Exception ex)
            {
                AppendLog("ERROR instalasi: " + ex.Message);
                if (ex.Message.IndexOf("wsl.exe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ex.Message.IndexOf("WSL2", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var ask = MessageBox.Show(
                        ex.Message + "\n\nIngin menjalankan aktivasi WSL2 otomatis sebagai Administrator sekarang?\n(Setelah selesai, jika diminta restart PC silakan restart; atau gunakan LiTer-Setup.exe untuk panduan cek requirement penuh.)",
                        "Aktivasi WSL2 Diperlukan",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);
                    if (ask == DialogResult.Yes)
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = "powershell.exe",
                                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"Enable-WindowsOptionalFeature -Online -FeatureName Microsoft-Windows-Subsystem-Linux -All -NoRestart | Out-Null; Enable-WindowsOptionalFeature -Online -FeatureName VirtualMachinePlatform -All -NoRestart | Out-Null; wsl --install --no-distribution; Write-Host ''; Write-Host 'Selesai. Jika baru pertama kali mengaktifkan WSL2, silakan Restart PC.'; Read-Host 'Tekan Enter untuk menutup'\"",
                                Verb = "runas",
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    }
                }
                else
                {
                    MessageBox.Show(ex.Message, "Instalasi Gagal", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnCheckDockerAsync()
        {
            SetBusy(true);
            AppendLog("Memeriksa Docker Engine & daftar container...");
            try
            {
                string output = await Task.Run(() => LiTerEngine.CheckDockerContainers());
                foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    AppendLog("  " + line);
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnStopVmAsync()
        {
            SetBusy(true);
            AppendLog("Menghentikan seluruh layanan LiTer (Docker + Ollama -> 0 MB RAM)...");
            try
            {
                await Task.Run(() =>
                {
                    OllamaEngine.StopServer(AppendLog);
                    LiTerEngine.StopDistro(AppendLog);
                });
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private void RenderOllamaPanel(OllamaStatus st, List<OllamaModelInfo> models)
        {
            if (lblOllamaEngineBadge == null) return;
            if (!st.Installed)
            {
                lblOllamaEngineBadge.Text = "○ Belum Terpasang";
                lblOllamaEngineBadge.ForeColor = Theme.TextMuted;
            }
            else if (st.Running)
            {
                string v = string.IsNullOrEmpty(st.Version) ? "" : " v" + st.Version;
                lblOllamaEngineBadge.Text = "● Running" + v + " (:11434) | " + st.ModelCount + " model (" + st.ModelsSizeText + ")";
                lblOllamaEngineBadge.ForeColor = Theme.AccentGreen;
            }
            else
            {
                lblOllamaEngineBadge.Text = "○ Stopped (0 MB RAM) | " + st.ModelCount + " model (" + st.ModelsSizeText + ")";
                lblOllamaEngineBadge.ForeColor = Theme.AccentAmber;
            }

            if (!busy)
            {
                btnOllamaStart.Enabled = st.Installed && !st.Running;
                btnOllamaStop.Enabled = st.Installed && st.Running;
                btnOllamaPull.Enabled = st.Installed;
                btnOllamaDelModel.Enabled = st.Installed;
                btnOllamaChat.Enabled = st.Installed;
            }
            btnOllamaInstall.Text = st.Installed ? "↻  Update Portable" : "⬇  Download Portable";
            btnOllamaInstall.FitText(26);

            var sig = new StringBuilder();
            foreach (var m in models)
                sig.Append(m.Name).Append('|').Append(m.SizeText).Append('|').Append(m.IsLoaded).Append(';');
            string curSig = sig.ToString();
            if (curSig == lastOllamaGridSig) return;
            lastOllamaGridSig = curSig;

            gridOllamaModels.Rows.Clear();
            foreach (var m in models)
            {
                int rowIdx = gridOllamaModels.Rows.Add(
                    m.Name,
                    m.SizeText,
                    m.IsLoaded ? "● Loaded in RAM/VRAM" : "○ Ready on Disk (0 MB)"
                );
                gridOllamaModels.Rows[rowIdx].Cells[2].Style.ForeColor = m.IsLoaded ? Theme.AccentGreen : Theme.TextMuted;
            }
        }

        private void SaveOllamaSettingsFromUi()
        {
            if (suppressOllamaOptionEvent) return;
            var cfg = OllamaEngine.LoadSettings();
            cfg.AutoSyncWithLiTer = chkOllamaAutoSync.Checked;
            cfg.ExposeNetwork = chkOllamaExpose.Checked;
            OllamaEngine.SaveSettings(cfg);
            AppendLog("Pengaturan Ollama Portable disimpan (AutoSync=" + (cfg.AutoSyncWithLiTer ? "ON" : "OFF") + ", Expose=" + (cfg.ExposeNetwork ? "0.0.0.0:11434" : "127.0.0.1:11434") + ").");
        }

        private async Task OnOllamaStartAsync()
        {
            SetBusy(true);
            try
            {
                await Task.Run(() =>
                {
                    string msg;
                    OllamaEngine.StartServer(AppendLog, out msg);
                });
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnOllamaStopAsync()
        {
            SetBusy(true);
            try
            {
                await Task.Run(() => OllamaEngine.StopServer(AppendLog));
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnOllamaDownloadInstallAsync()
        {
            var r = MessageBox.Show(
                "Unduh paket resmi Ollama Portable Windows (~1.7 GB ZIP) dan ekstrak ke:\n" +
                Program.OllamaDir + "\n\nSemua runtime GPU/CPU + model tersimpan mandiri agar ikut pindah bersama LiTer. Lanjutkan?",
                "Install Ollama Full Portable",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            SetBusy(true);
            btnOllamaCancelDl.Visible = true;
            btnOllamaCancelDl.Enabled = true;
            ollamaProgress.Visible = true;
            ollamaProgress.Value = 0;
            ollamaCts = new CancellationTokenSource();

            Action<int, string> onProg = (pct, text) =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    ollamaProgress.Value = Math.Max(0, Math.Min(100, pct));
                    lblOllamaProgress.Text = text;
                }));
            };

            try
            {
                await Task.Run(() => OllamaEngine.DownloadAndInstallPortable(onProg, AppendLog, ollamaCts.Token));
                if (chkOllamaAutoSync.Checked)
                {
                    await Task.Run(() =>
                    {
                        string sm;
                        OllamaEngine.StartServer(AppendLog, out sm);
                    });
                }
                lblOllamaProgress.Text = "✓ Ollama Portable terpasang di " + Program.OllamaDir;
            }
            catch (OperationCanceledException)
            {
                AppendLog("Unduhan Ollama Portable dibatalkan.");
                lblOllamaProgress.Text = "Unduhan dibatalkan.";
            }
            catch (Exception ex)
            {
                AppendLog("ERROR Install Ollama: " + ex.Message);
                lblOllamaProgress.Text = "Gagal: " + ex.Message;
                MessageBox.Show("Gagal mengunduh Ollama Portable:\n" + ex.Message, "Install Ollama", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnOllamaCancelDl.Visible = false;
                if (ollamaCts != null) { ollamaCts.Dispose(); ollamaCts = null; }
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnOllamaImportZipAsync()
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = "Pilih ollama-windows-amd64.zip";
                ofd.Filter = "Ollama Windows Portable ZIP (*.zip)|*.zip|All files (*.*)|*.*";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                SetBusy(true);
                ollamaProgress.Visible = true;
                ollamaProgress.Value = 0;
                Action<int, string> onProg = (pct, text) =>
                {
                    if (IsDisposed) return;
                    BeginInvoke(new Action(() =>
                    {
                        ollamaProgress.Value = Math.Max(0, Math.Min(100, pct));
                        lblOllamaProgress.Text = text;
                    }));
                };
                try
                {
                    await Task.Run(() => OllamaEngine.InstallFromLocalZip(ofd.FileName, onProg, AppendLog));
                    lblOllamaProgress.Text = "✓ Ollama Portable berhasil diimpor dari ZIP lokal.";
                }
                catch (Exception ex)
                {
                    AppendLog("ERROR Import ZIP Ollama: " + ex.Message);
                    MessageBox.Show(ex.Message, "Import ZIP Ollama", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    SetBusy(false);
                }
            }
            await RefreshStatusAsync();
        }

        private async Task OnOllamaCopySystemAsync()
        {
            string sysDir = OllamaEngine.FindSystemOllamaDir();
            if (string.IsNullOrEmpty(sysDir))
            {
                MessageBox.Show("Instalasi Ollama sistem tidak ditemukan.", "Salin Ollama", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SetBusy(true);
            ollamaProgress.Visible = true;
            ollamaProgress.Value = 0;
            Action<int, string> onProg = (pct, text) =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    ollamaProgress.Value = Math.Max(0, Math.Min(100, pct));
                    lblOllamaProgress.Text = text;
                }));
            };
            try
            {
                await Task.Run(() => OllamaEngine.CopyFromSystemOllama(sysDir, onProg, AppendLog));
                lblOllamaProgress.Text = "✓ Runtime Ollama sistem berhasil disalin ke folder portable.";
            }
            catch (Exception ex)
            {
                AppendLog("ERROR Salin Ollama: " + ex.Message);
                MessageBox.Show(ex.Message, "Salin Ollama", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task SyncOllamaDropdownAsync()
        {
            try
            {
                string srcInfo = "";
                var list = await Task.Run(() => OllamaEngine.FetchCatalog("", "popular", true, out srcInfo));
                if (list == null || list.Count == 0 || IsDisposed) return;

                string cur = cmbOllamaModel.Text;
                cmbOllamaModel.BeginUpdate();
                cmbOllamaModel.Items.Clear();
                foreach (var it in list)
                {
                    if (!cmbOllamaModel.Items.Contains(it.Name))
                        cmbOllamaModel.Items.Add(it.Name);
                }
                if (!string.IsNullOrEmpty(cur)) cmbOllamaModel.Text = cur;
                else if (cmbOllamaModel.Items.Count > 0) cmbOllamaModel.SelectedIndex = 0;
                cmbOllamaModel.EndUpdate();
            }
            catch { }
        }

        private async Task OnOllamaBrowseCatalogAsync()
        {
            using (var modal = new OllamaCatalogForm())
            {
                if (modal.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(modal.SelectedModelTag))
                    return;

                cmbOllamaModel.Text = modal.SelectedModelTag;
                if (!OllamaEngine.IsInstalled())
                {
                    var ask = MessageBox.Show(
                        "Model '" + modal.SelectedModelTag + "' sudah dipilih, namun Ollama Portable belum terpasang.\n\nInstall Ollama Portable sekarang?",
                        "Ollama Belum Terpasang",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (ask == DialogResult.Yes)
                        await OnOllamaDownloadInstallAsync();
                    if (!OllamaEngine.IsInstalled()) return;
                }
                await OnOllamaPullModelAsync();
            }
        }

        private async Task OnOllamaPullModelAsync()
        {
            string model = (cmbOllamaModel.Text ?? "").Trim();
            if (string.IsNullOrEmpty(model))
            {
                MessageBox.Show("Ketik atau pilih nama model terlebih dahulu (mis. qwen2.5-coder:1.5b).", "Pull Model", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetBusy(true);
            btnOllamaCancelPull.Visible = true;
            btnOllamaCancelPull.Enabled = true;
            ollamaPullCts = new CancellationTokenSource();
            lblOllamaProgress.Text = "⏳ Mengunduh model '" + model + "' (lihat Activity Console untuk detail)...";
            try
            {
                int rc = await Task.Run(() => OllamaEngine.PullModel(model, AppendLog, ollamaPullCts.Token));
                lblOllamaProgress.Text = rc == 0
                    ? "✓ Model '" + model + "' siap digunakan!"
                    : "⚠ Pull model selesai dengan kode " + rc;
            }
            catch (OperationCanceledException)
            {
                AppendLog("Download model '" + model + "' dibatalkan.");
                lblOllamaProgress.Text = "Download model dibatalkan.";
            }
            catch (Exception ex)
            {
                AppendLog("ERROR pull model: " + ex.Message);
                lblOllamaProgress.Text = "Gagal: " + ex.Message;
            }
            finally
            {
                btnOllamaCancelPull.Visible = false;
                if (ollamaPullCts != null) { ollamaPullCts.Dispose(); ollamaPullCts = null; }
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnOllamaDeleteModelAsync()
        {
            string model = gridOllamaModels.SelectedRows.Count > 0
                ? Convert.ToString(gridOllamaModels.SelectedRows[0].Cells[0].Value)
                : (cmbOllamaModel.Text ?? "").Trim();
            if (string.IsNullOrEmpty(model))
            {
                MessageBox.Show("Pilih model di tabel atau ketik nama model yang ingin dihapus.", "Hapus Model", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var r = MessageBox.Show("Hapus model portable '" + model + "' dari disk?", "Konfirmasi Hapus Model", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;

            SetBusy(true);
            try
            {
                await Task.Run(() => OllamaEngine.DeleteModel(model, AppendLog));
            }
            catch (Exception ex)
            {
                AppendLog("ERROR hapus model: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private void OnOllamaChatCli()
        {
            string model = gridOllamaModels.SelectedRows.Count > 0
                ? Convert.ToString(gridOllamaModels.SelectedRows[0].Cells[0].Value)
                : (cmbOllamaModel.Text ?? "").Trim();
            if (string.IsNullOrEmpty(model)) model = "llama3.2:3b";
            AppendLog("Membuka terminal Chat Ollama untuk model '" + model + "'...");
            OllamaEngine.OpenChatTerminal(model);
        }

        private async Task OnPruneDockerAsync()
        {
            var r = MessageBox.Show(
                "Hapus container berhenti, image tidak terpakai, dan build cache Docker untuk mengecilkan disk (sparseVhd)?",
                "Prune Docker",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            SetBusy(true);
            AppendLog("Menjalankan 'docker system prune -af'...");
            try
            {
                string output = await Task.Run(() => LiTerEngine.PruneDocker());
                foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    AppendLog("  " + line);
                AppendLog("Prune selesai!");
            }
            catch (Exception ex)
            {
                AppendLog("ERROR prune: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private async Task OnCheckUpdateAsync(bool silent)
        {
            if (btnCheckUpdate != null) btnCheckUpdate.Enabled = !silent ? false : btnCheckUpdate.Enabled;
            try
            {
                var info = await Task.Run(() => LiTerEngine.CheckLatestRelease());
                latestUpdate = info;
                if (info != null && info.UpdateAvailable)
                {
                    if (btnUpdateSidebar != null)
                    {
                        btnUpdateSidebar.Text = "⬆  Update " + info.LatestTag;
                        btnUpdateSidebar.Visible = true;
                    }
                    if (btnCheckUpdate != null)
                        btnCheckUpdate.Text = "⬆  Update ke " + info.LatestTag;

                    if (!silent)
                    {
                        var ans = MessageBox.Show(
                            "Versi baru LiTer " + info.LatestTag + " sudah tersedia!\n" +
                            "Versi terpasang : v" + Program.AppVersion + " (" + Program.ModeLabel + ")\n\n" +
                            "Unduh & terapkan pembaruan otomatis sekarang?",
                            "Update LiTer Tersedia",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Information);
                        if (ans == DialogResult.Yes)
                            await ApplySelfUpdateAsync(info);
                    }
                    else
                    {
                        AppendLog("Update tersedia: LiTer " + info.LatestTag + " (klik tombol Update di sidebar).");
                    }
                }
                else if (!silent)
                {
                    string msg = (info != null && !string.IsNullOrEmpty(info.Error))
                        ? "Gagal cek update: " + info.Error
                        : "Kamu sudah memakai versi terbaru (v" + Program.AppVersion + ").";
                    MessageBox.Show(msg, "Cek Update LiTer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                if (!silent) MessageBox.Show("Gagal cek update: " + ex.Message, "Cek Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (btnCheckUpdate != null) btnCheckUpdate.Enabled = true;
            }
        }

        private async Task ApplySelfUpdateAsync(UpdateInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.DownloadUrl))
            {
                MessageBox.Show("Link download release belum tersedia di GitHub.", "Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetBusy(true);
            AppendLog("Mengunduh pembaruan " + info.LatestTag + " (" + info.AssetName + ")...");
            try
            {
                string tempFile = Path.Combine(Path.GetTempPath(), "liter-update-" + info.AssetName);
                await Task.Run(() =>
                {
                    using (var wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "LiTer-Windows/" + Program.AppVersion);
                        wc.DownloadFile(info.DownloadUrl, tempFile);
                    }
                    if (!File.Exists(tempFile) || new FileInfo(tempFile).Length < 50 * 1024)
                        throw new InvalidOperationException("File update tidak lengkap.");
                });

                if (Program.IsPortable || info.AssetName.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    string currentExe = Application.ExecutablePath;
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = "/c ping 127.0.0.1 -n 3 >nul & move /y \"" + tempFile + "\" \"" + currentExe + "\" & start \"\" \"" + currentExe + "\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                }
                else
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = tempFile,
                        UseShellExecute = true
                    });
                }
                Application.Exit();
            }
            catch (Exception ex)
            {
                AppendLog("ERROR update: " + ex.Message);
                MessageBox.Show("Gagal mengunduh update: " + ex.Message, "Update Gagal", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task OnSetAutostartAsync(bool target)
        {
            if (busy || target == isAutostartOn) return;
            SetBusy(true);
            try
            {
                await Task.Run(() => LiTerEngine.SetAutostart(target, AppendLog));
            }
            catch (Exception ex)
            {
                AppendLog("ERROR autostart: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }

        private void OnEditWslConfig()
        {
            try
            {
                string cfg = LiTerEngine.EnsureWslConfig(AppendLog);
                Process.Start("notepad.exe", "\"" + cfg + "\"");
                AppendLog("Membuka " + cfg + " di Notepad (jalankan Stop VM setelah mengubah batas RAM).");
            }
            catch (Exception ex)
            {
                AppendLog("ERROR membuka .wslconfig: " + ex.Message);
            }
        }

        private void OnOpenContainersFolder()
        {
            Directory.CreateDirectory(Program.ContainersDir);
            Process.Start("explorer.exe", "\"" + Program.ContainersDir + "\"");
        }

        private async Task OnUninstallAsync()
        {
            var r = MessageBox.Show(
                "Yakin ingin menghapus distro 'LiTer', autostart task, dan folder WSL:\n" + Program.WslDir + "\n\n(Folder 'containers\\' milikmu TIDAK akan dihapus agar proyekmu tetap aman.)",
                "Konfirmasi Uninstall LiTer",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;

            SetBusy(true);
            try
            {
                await Task.Run(() => LiTerEngine.UninstallDistro(AppendLog));
            }
            catch (Exception ex)
            {
                AppendLog("ERROR uninstall: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshStatusAsync();
        }
    }

    internal sealed class StatusInfo
    {
        public bool DistroInstalled;
        public bool DockerRunning;
        public string DockerVersion = "";
        public bool AutostartEnabled;
        public string VhdxSizeText = "0 MB";
    }

    internal sealed class StackInfo
    {
        public string Name;
        public string Image;
        public int HostPort;
        public string PortsDisplay;
        public bool HasCompose;
        public bool IsRunning;
        public string FolderPath;
    }

    internal sealed class UpdateInfo
    {
        public string LatestTag;
        public string LatestVersion;
        public string AssetName;
        public string DownloadUrl;
        public bool UpdateAvailable;
        public string Error;
    }

    internal static class LiTerEngine
    {
        public static string FindComposeFile(string folderPath)
        {
            string[] candidates = { "docker-compose.yml", "docker-compose.yaml", "compose.yml", "compose.yaml" };
            foreach (string c in candidates)
            {
                string full = Path.Combine(folderPath, c);
                if (File.Exists(full)) return full;
            }
            return null;
        }

        public static Dictionary<int, string> GetUsedPortsByStacks(string excludeStackName)
        {
            var map = new Dictionary<int, string>();
            Directory.CreateDirectory(Program.ContainersDir);
            foreach (string dir in Directory.GetDirectories(Program.ContainersDir))
            {
                string name = Path.GetFileName(dir);
                if (!string.IsNullOrEmpty(excludeStackName) &&
                    name.Equals(excludeStackName, StringComparison.OrdinalIgnoreCase))
                    continue;

                string composePath = FindComposeFile(dir);
                if (composePath == null) continue;

                string yaml = File.ReadAllText(composePath);
                foreach (Match pm in Regex.Matches(yaml, @"""?(\d+):\d+""?"))
                {
                    int p;
                    if (int.TryParse(pm.Groups[1].Value, out p) && !map.ContainsKey(p))
                        map[p] = name;
                }
            }
            try
            {
                foreach (IPEndPoint ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                {
                    if (ep.Port > 0 && !map.ContainsKey(ep.Port))
                        map[ep.Port] = "Windows Host";
                }
            }
            catch { }
            return map;
        }

        public static List<StackInfo> ListStacks(bool checkRunningDocker, string preloadedRunningLines = null)
        {
            var result = new List<StackInfo>();
            Directory.CreateDirectory(Program.ContainersDir);

            int rc = 0;
            string runningLines;
            if (!checkRunningDocker)
            {
                runningLines = "";
            }
            else if (preloadedRunningLines != null)
            {
                runningLines = preloadedRunningLines;
            }
            else
            {
                runningLines = RunProcessStdout("wsl.exe", "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin docker ps --format '{{.Names}}|{{.Labels}}' 2>/dev/null\"", out rc);
                if (rc != 0) runningLines = "";
            }

            var runningNames = new List<string>();
            var runningComposeProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string rawLine in (runningLines ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = rawLine.Split('|');
                if (parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]))
                    runningNames.Add(parts[0].Trim());
                if (parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]))
                {
                    Match pm = Regex.Match(parts[1], @"com\.docker\.compose\.project=([^,\s]+)");
                    if (pm.Success) runningComposeProjects.Add(pm.Groups[1].Value.Trim());
                }
            }

            foreach (string dir in Directory.GetDirectories(Program.ContainersDir))
            {
                string name = Path.GetFileName(dir);
                if (name.StartsWith(".")) continue;

                string composePath = FindComposeFile(dir);
                if (composePath == null)
                {
                    result.Add(new StackInfo
                    {
                        Name = name,
                        Image = "(Empty Project)",
                        HostPort = 0,
                        PortsDisplay = "—",
                        HasCompose = false,
                        IsRunning = false,
                        FolderPath = dir
                    });
                    continue;
                }

                string yaml = File.ReadAllText(composePath);

                var images = new List<string>();
                foreach (Match im in Regex.Matches(yaml, @"image:\s*([^\s#]+)"))
                {
                    string img = im.Groups[1].Value;
                    int colon = img.IndexOf(':');
                    if (colon > 0) img = img.Substring(0, colon);
                    if (!images.Contains(img)) images.Add(img);
                }

                var ports = new List<string>();
                int firstPort = 0;
                foreach (Match pm in Regex.Matches(yaml, @"""?(\d+):\d+""?"))
                {
                    int p;
                    if (int.TryParse(pm.Groups[1].Value, out p))
                    {
                        if (firstPort == 0) firstPort = p;
                        string ps = ":" + p;
                        if (!ports.Contains(ps)) ports.Add(ps);
                    }
                }

                bool running = runningComposeProjects.Contains(name);
                if (!running)
                {
                    foreach (string rn in runningNames)
                    {
                        if (rn.StartsWith("liter-" + name, StringComparison.OrdinalIgnoreCase) ||
                            rn.StartsWith(name + "-", StringComparison.OrdinalIgnoreCase) ||
                            rn.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase))
                        {
                            running = true;
                            break;
                        }
                    }
                }

                result.Add(new StackInfo
                {
                    Name = name,
                    Image = images.Count > 0 ? string.Join(", ", images.ToArray()) : "custom",
                    HostPort = firstPort,
                    PortsDisplay = ports.Count > 0 ? string.Join(", ", ports.ToArray()) : "—",
                    HasCompose = true,
                    IsRunning = running,
                    FolderPath = dir
                });
            }
            return result;
        }

        public static void SaveStack(
            string stackName,
            string composeYaml,
            bool createDefaultNginxHtml,
            bool createDefaultPhpIndex,
            bool createDefaultSqliteFile,
            bool createAppDir)
        {
            string stackDir = Path.Combine(Program.ContainersDir, stackName);
            Directory.CreateDirectory(stackDir);
            File.WriteAllText(Path.Combine(stackDir, "docker-compose.yml"),
                composeYaml.Replace("\r\n", "\n"), new UTF8Encoding(false));

            if (createDefaultNginxHtml)
            {
                string htmlDir = Path.Combine(stackDir, "html");
                Directory.CreateDirectory(htmlDir);
                string indexPath = Path.Combine(htmlDir, "index.html");
                if (!File.Exists(indexPath))
                {
                    File.WriteAllText(indexPath,
                        "<!doctype html><html><body style='background:#121216;color:#50fa7b;font-family:monospace;padding:40px;'>" +
                        "<h1>&gt;_ LiTer Project: " + stackName + "</h1><p style='color:#e4e6eb'>Edit file di folder <code>containers/" +
                        stackName + "/html/index.html</code>.</p></body></html>\n",
                        new UTF8Encoding(false));
                }
            }
            if (createAppDir || createDefaultPhpIndex)
            {
                string appDir = Path.Combine(stackDir, "app");
                Directory.CreateDirectory(appDir);
                if (createDefaultPhpIndex)
                {
                    string phpIndex = Path.Combine(appDir, "index.php");
                    if (!File.Exists(phpIndex))
                    {
                        File.WriteAllText(phpIndex,
                            "<?php\n" +
                            "$dbFile = '/var/www/data/database.sqlite';\n" +
                            "$pdo = new PDO('sqlite:' . $dbFile);\n" +
                            "$pdo->exec('CREATE TABLE IF NOT EXISTS notes (id INTEGER PRIMARY KEY, msg TEXT, created_at DATETIME DEFAULT CURRENT_TIMESTAMP)');\n" +
                            "echo '<body style=\"background:#121216;color:#50fa7b;font-family:monospace;padding:40px;\">';\n" +
                            "echo '<h1>&gt;_ LiTer PHP ' . phpversion() . ' + SQLite Ready!</h1>';\n" +
                            "echo '<p style=\"color:#e4e6eb\">Project: <b>" + stackName + "</b> | SQLite DB: <code>data/database.sqlite</code></p>';\n" +
                            "echo '</body>';\n",
                            new UTF8Encoding(false));
                    }
                }
            }
            if (createDefaultSqliteFile || createDefaultPhpIndex)
            {
                string dataDir = Path.Combine(stackDir, "data");
                Directory.CreateDirectory(dataDir);
                string dbPath = Path.Combine(dataDir, "database.sqlite");
                if (!File.Exists(dbPath))
                {
                    File.WriteAllBytes(dbPath, new byte[0]);
                }
            }
        }

        public static int ComposeUp(string stackName, Action<string> log)
        {
            EnsureContainersLink();
            string ver = EnsureDockerReady(18);
            if (string.IsNullOrWhiteSpace(ver))
            {
                string errTail = RunProcessCapture("wsl.exe", "-d " + Program.DistroName + " -- /bin/sh -c \"tail -n 10 /var/log/dockerd.log 2>/dev/null\"");
                Log(log, "Docker Engine gagal siap dalam 18 detik." + (string.IsNullOrWhiteSpace(errTail) ? "" : " Log: " + errTail.Trim()));
                return 1;
            }
            string wslDir = Program.ToWslPath(Path.Combine(Program.ContainersDir, stackName));
            return RunProcessStream("wsl.exe",
                "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin; cd '" + wslDir + "' && docker compose up -d\"", log);
        }

        public static int ComposeDown(string stackName, bool removeVolumes, Action<string> log)
        {
            string wslDir = Program.ToWslPath(Path.Combine(Program.ContainersDir, stackName));
            string flags = removeVolumes ? "down -v" : "down";
            return RunProcessStream("wsl.exe",
                "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin; cd '" + wslDir + "' && docker compose " + flags + "\"", log);
        }
        public static bool ProbeHttpOnce(int port)
        {
            if (port <= 0) return false;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/");
                req.Method = "GET";
                req.Timeout = 1500;
                req.ReadWriteTimeout = 1500;
                req.AllowAutoRedirect = false;
                req.Proxy = null;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    return code >= 100 && code < 500;
                }
            }
            catch (WebException wex)
            {
                var resp = wex.Response as HttpWebResponse;
                if (resp != null)
                {
                    int code = (int)resp.StatusCode;
                    resp.Dispose();
                    return code >= 100 && code < 500;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static bool WaitForHttpReady(int port, int maxWaitSeconds, Action<string> log)
        {
            if (port <= 0) return true;
            var sw = Stopwatch.StartNew();
            int lastLogSec = -3;
            while (sw.Elapsed.TotalSeconds < maxWaitSeconds)
            {
                if (ProbeHttpOnce(port))
                {
                    Log(log, "Layanan siap merespons di http://localhost:" + port + " (" + sw.Elapsed.TotalSeconds.ToString("0.0") + " detik).");
                    return true;
                }
                int sec = (int)sw.Elapsed.TotalSeconds;
                if (sec - lastLogSec >= 3)
                {
                    lastLogSec = sec;
                    Log(log, "Menunggu layanan siap di http://localhost:" + port + "... (" + sec + "d)");
                }
                System.Threading.Thread.Sleep(600);
            }
            return false;
        }

        private static bool cachedAutostartLoaded;
        private static bool cachedAutostartEnabled;

        public static StatusInfo GetStatus(bool refreshAutostart, out string runningPsLines)
        {
            runningPsLines = "";
            var info = new StatusInfo();
            info.DistroInstalled = IsDistroInstalled();
            if (info.DistroInstalled)
            {
                int rc;
                string running = RunProcessStdout("wsl.exe", "-l --running -q", out rc);
                bool distroRunning = ContainsLine(running, Program.DistroName);
                if (distroRunning)
                {
                    // Single combined WSL probe for Docker ServerVersion + running containers (avoids spawning multiple wsl.exe processes per poll)
                    int dvRc;
                    string combined = RunProcessStdout("wsl.exe",
                        "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin; if [ -S /var/run/docker.sock ]; then v=$(docker info --format '{{.ServerVersion}}' 2>/dev/null); if [ -n \\\"$v\\\" ]; then echo \\\"VER:$v\\\"; docker ps --format '{{.Names}}|{{.Labels}}' 2>/dev/null; fi; fi\"",
                        out dvRc);
                    if (dvRc == 0 && !string.IsNullOrWhiteSpace(combined))
                    {
                        var psBuilder = new StringBuilder();
                        foreach (string rawLine in combined.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (rawLine.StartsWith("VER:", StringComparison.Ordinal))
                            {
                                info.DockerRunning = true;
                                info.DockerVersion = rawLine.Substring(4).Trim();
                            }
                            else
                            {
                                psBuilder.AppendLine(rawLine);
                            }
                        }
                        runningPsLines = psBuilder.ToString();
                    }
                }
            }

            if (refreshAutostart || !cachedAutostartLoaded)
            {
                string task = RunProcessCapture("schtasks.exe", "/Query /TN \"" + Program.TaskName + "\"");
                cachedAutostartEnabled = task.IndexOf(Program.TaskName, StringComparison.OrdinalIgnoreCase) >= 0;
                cachedAutostartLoaded = true;
            }
            info.AutostartEnabled = cachedAutostartEnabled;

            string vhdx = Path.Combine(Program.WslDir, "ext4.vhdx");
            if (File.Exists(vhdx))
            {
                double mb = new FileInfo(vhdx).Length / (1024.0 * 1024.0);
                info.VhdxSizeText = mb >= 1024.0 ? string.Format("{0:F2} GB", mb / 1024.0) : string.Format("{0:F0} MB", mb);
            }
            else
            {
                info.VhdxSizeText = "—";
            }

            return info;
        }

        private static string EnsureDockerReady(int maxWaitSeconds)
        {
            // Self-heal existing installs via stdin (no outer shell quoting) so dockerd passes --host-gateway-ip dynamically
            const string repairScript = @"#!/bin/sh
if ! grep -q -- '--host-gateway-ip=\$WIN_GW' /usr/local/bin/liter-boot.sh 2>/dev/null; then
cat > /usr/local/bin/liter-boot.sh <<'EOF'
#!/bin/sh
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
mkdir -p /var/log /run
WIN_GW=$(ip route 2>/dev/null | awk '/default/{print $3; exit}')
GW_FLAG=""""
[ -n ""$WIN_GW"" ] && GW_FLAG=""--host-gateway-ip=$WIN_GW""
if ! docker info >/dev/null 2>&1 && ! pgrep -f /usr/bin/dockerd >/dev/null 2>&1; then
    nohup /usr/bin/dockerd --userland-proxy-path=/usr/bin/docker-proxy $GW_FLAG >/var/log/dockerd.log 2>&1 </dev/null &
fi
EOF
chmod 755 /usr/local/bin/liter-boot.sh
if pgrep -f /usr/bin/dockerd >/dev/null 2>&1 && ! ps -ef 2>/dev/null | grep -F '/usr/bin/dockerd' | grep -q 'host-gateway-ip'; then
    p=$(pidof dockerd 2>/dev/null || true)
    [ -n ""$p"" ] && kill -TERM $p 2>/dev/null && sleep 2
fi
fi
if ! grep -q 'sleep infinity </dev/null' /usr/local/bin/liter-keepalive 2>/dev/null; then
cat > /usr/local/bin/liter-keepalive <<'EOF'
#!/bin/sh
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
echo $$ > /var/run/liter-keepalive.pid
/usr/local/bin/liter-boot.sh
exec sleep infinity </dev/null >/dev/null 2>&1
EOF
chmod 755 /usr/local/bin/liter-keepalive
fi
/usr/local/bin/liter-boot.sh
";
            RunWslStdinScript(Program.DistroName, repairScript, null);

            // Keep WSL2 distro alive in background while Docker is active (detached so parent pipes never hang)
            int kaRc;
            RunProcessStdout("wsl.exe", "-d " + Program.DistroName + " -- /bin/sh -c \"[ -s /var/run/liter-keepalive.pid ] && kill -0 $(cat /var/run/liter-keepalive.pid) 2>/dev/null\"", out kaRc);
            if (kaRc != 0)
            {
                try
                {
                    var p = Process.Start(new ProcessStartInfo
                    {
                        FileName = "wsl.exe",
                        Arguments = "-d " + Program.DistroName + " --exec /usr/local/bin/liter-keepalive",
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    });
                    if (p != null) p.Dispose();
                }
                catch { }
            }

            int attempts = Math.Max(1, (maxWaitSeconds * 1000) / 400);
            for (int i = 0; i < attempts; i++)
            {
                int rc;
                string ver = RunProcessStdout("wsl.exe",
                    "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin docker info --format '{{.ServerVersion}}' 2>/dev/null\"",
                    out rc);
                if (rc == 0 && !string.IsNullOrWhiteSpace(ver))
                    return ver.Trim();
                System.Threading.Thread.Sleep(400);
            }
            return null;
        }

        public static string StartDockerEngine()
        {
            EnsureContainersLink();
            string ver = EnsureDockerReady(15);
            if (!string.IsNullOrWhiteSpace(ver))
                return "Docker Engine " + ver + " aktif & siap dipakai!";
            string errTail = RunProcessCapture("wsl.exe", "-d " + Program.DistroName + " -- /bin/sh -c \"tail -n 5 /var/log/dockerd.log 2>/dev/null\"");
            return string.IsNullOrWhiteSpace(errTail)
                ? "LiTer WSL2 & dockerd dinyalakan (tunggu 1-2 detik untuk siap)."
                : "Dockerd gagal start: " + errTail.Trim();
        }

        public static void EnsureContainersLink()
        {
            Directory.CreateDirectory(Program.ContainersDir);
            string wslContainers = Program.ToWslPath(Program.ContainersDir);
            RunProcessCapture("wsl.exe", "-d " + Program.DistroName +
                " -- /bin/sh -c \"ln -sfn '" + wslContainers + "' /containers && ln -sfn '" + wslContainers + "' /root/containers\"");
        }

        public static void OpenTerminal()
        {
            EnsureContainersLink();
            string wslContainers = Program.ToWslPath(Program.ContainersDir);
            string wt = FindInPath("wt.exe");
            if (!string.IsNullOrEmpty(wt))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = wt,
                    Arguments = "--title \"LiTer - Linux Terminal\" --tabColor \"#121216\" wsl.exe -d " + Program.DistroName + " --cd \"" + wslContainers + "\"",
                    UseShellExecute = true
                });
            }
            else
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "wsl.exe",
                    Arguments = "-d " + Program.DistroName + " --cd \"" + wslContainers + "\"",
                    UseShellExecute = true
                });
            }
        }

        public static void InstallDistro(bool force, Action<string> log)
        {
            if (string.IsNullOrEmpty(FindInPath("wsl.exe")))
                throw new InvalidOperationException(
                    "wsl.exe tidak ditemukan. Aktifkan WSL2 dulu lewat PowerShell Administrator: 'wsl --install --no-distribution' lalu restart PC.");

            if (IsDistroInstalled())
            {
                if (!force) return;
                Log(log, "Menghapus distro lama '" + Program.DistroName + "'...");
                RunProcessCapture("wsl.exe", "--terminate " + Program.DistroName);
                RunProcessCapture("wsl.exe", "--unregister " + Program.DistroName);
            }

            Directory.CreateDirectory(Program.ContainersDir);
            Directory.CreateDirectory(Program.CacheDir);

            string url = ResolveLatestAlpineUrl();
            string fileName = Path.GetFileName(new Uri(url).AbsolutePath);
            string rootfsPath = Path.Combine(Program.CacheDir, fileName);
            string partPath = rootfsPath + ".part";

            if (!File.Exists(rootfsPath) || new FileInfo(rootfsPath).Length < 1024 * 1024)
            {
                Log(log, "Mengunduh " + fileName + " (~3.4 MB)...");
                using (var wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "LiTer-Windows/1.0");
                    wc.DownloadFile(url, partPath);
                }
                if (File.Exists(rootfsPath)) File.Delete(rootfsPath);
                File.Move(partPath, rootfsPath);
            }
            else
            {
                Log(log, "Memakai cache Alpine rootfs: " + fileName);
            }

            Log(log, "Mengimpor '" + Program.DistroName + "' (WSL2) ke " + Program.WslDir + "...");
            int importRc = RunProcessStream("wsl.exe",
                "--import " + Program.DistroName + " \"" + Program.WslDir + "\" \"" + rootfsPath + "\" --version 2", log);
            if (importRc != 0)
                throw new InvalidOperationException("wsl --import gagal (kode " + importRc + "). Pastikan fitur WSL2 sudah aktif.");

            Log(log, "Mengaktifkan sparseVhd=true (auto-shrink disk)...");
            RunProcessCapture("wsl.exe", "--manage " + Program.DistroName + " --set-sparse true");

            Log(log, "Memasang Bash, Docker Engine, Docker Compose, Git, SSH, & utilitas LiTer...");
            int provRc = RunWslStdinScript(Program.DistroName, EmbeddedSetupScript, log);
            if (provRc != 0)
                throw new InvalidOperationException("Provisioning Alpine gagal (kode " + provRc + ").");

            EnsureContainersLink();
            EnsureWslConfig(log);

            Log(log, "Me-restart distro untuk mengaktifkan autostart dockerd...");
            RunProcessCapture("wsl.exe", "--terminate " + Program.DistroName);
        }

        public static string CheckDockerContainers()
        {
            string ready = EnsureDockerReady(15);
            if (string.IsNullOrWhiteSpace(ready))
                return "Dockerd belum siap atau gagal start (cek /var/log/dockerd.log).";
            int rc;
            string ver = RunProcessStdout("wsl.exe", "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin docker version --format 'Docker {{.Server.Version}} (API {{.Server.APIVersion}})'\"", out rc);
            string ps = RunProcessStdout("wsl.exe", "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin docker ps -a --format 'table {{.Names}}\\t{{.Image}}\\t{{.Status}}'\"", out rc);
            return (string.IsNullOrWhiteSpace(ver) ? "Dockerd aktif" : ver.Trim()) + "\n" + ps;
        }

        public static string PruneDocker()
        {
            EnsureDockerReady(15);
            return RunProcessCapture("wsl.exe", "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin docker system prune -af\"");
        }

        public static int StopDistro(Action<string> log)
        {
            // Gracefully stop running containers & dockerd before terminating WSL so next boot skips crash/dead-shim recovery
            try
            {
                int runningRc;
                string running = RunProcessStdout("wsl.exe", "-l --running -q", out runningRc);
                if (ContainsLine(running, Program.DistroName))
                {
                    Log(log, "Menghentikan container & dockerd secara bersih...");
                    RunProcessCapture("wsl.exe",
                        "-d " + Program.DistroName + " -- /bin/sh -c \"PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin; ids=$(docker ps -q 2>/dev/null); [ -n \\\"$ids\\\" ] && docker stop -t 5 $ids >/dev/null 2>&1; p=$(pidof dockerd 2>/dev/null); [ -n \\\"$p\\\" ] && kill -TERM $p 2>/dev/null && sleep 1\"");
                }
            }
            catch { }

            int rc = RunProcessStream("wsl.exe", "--terminate " + Program.DistroName, log);
            if (rc == 0) Log(log, "VM LiTer berhasil dihentikan (RAM dibebaskan).");
            return rc;
        }

        public static int SetAutostart(bool enable, Action<string> log)
        {
            if (enable)
            {
                string exePath = Application.ExecutablePath;
                string psCmd =
                    "$a = New-ScheduledTaskAction -Execute '" + exePath.Replace("'", "''") + "' -Argument 'boot';" +
                    "$t = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME;" +
                    "$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0);" +
                    "Register-ScheduledTask -TaskName '" + Program.TaskName + "' -Action $a -Trigger $t -Settings $s -Force | Out-Null";
                int rc = RunProcessStream("powershell.exe", "-NoProfile -Command \"" + psCmd.Replace("\"", "\\\"") + "\"", log);
                if (rc == 0) Log(log, "Autostart diaktifkan (dockerd & Ollama Portable ikut menyala saat Windows login).");
                return rc;
            }
            else
            {
                RunProcessCapture("schtasks.exe", "/End /TN \"" + Program.TaskName + "\"");
                int rc = RunProcessStream("schtasks.exe", "/Delete /TN \"" + Program.TaskName + "\" /F", log);
                if (rc == 0) Log(log, "Autostart dimatikan.");
                return rc;
            }
        }

        public static int UninstallDistro(Action<string> log)
        {
            Log(log, "Menghapus autostart task (jika ada)...");
            RunProcessCapture("schtasks.exe", "/End /TN \"" + Program.TaskName + "\"");
            RunProcessCapture("schtasks.exe", "/Delete /TN \"" + Program.TaskName + "\" /F");

            Log(log, "Menghentikan dan unregister distro '" + Program.DistroName + "'...");
            RunProcessCapture("wsl.exe", "--terminate " + Program.DistroName);
            RunProcessCapture("wsl.exe", "--unregister " + Program.DistroName);

            if (Directory.Exists(Program.WslDir))
            {
                Directory.Delete(Program.WslDir, true);
                Log(log, "Folder WSL dihapus: " + Program.WslDir + " (folder containers\\ tetap aman).");
            }
            Log(log, "Uninstall selesai.");
            return 0;
        }

        public static string EnsureWslConfig(Action<string> log)
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string cfgPath = Path.Combine(userProfile, ".wslconfig");
            if (!File.Exists(cfgPath))
            {
                File.WriteAllText(cfgPath, EmbeddedWslConfig, new UTF8Encoding(false));
                Log(log, "Membuat " + cfgPath + " (hemat RAM: memory=2GB, autoMemoryReclaim=gradual).");
            }
            return cfgPath;
        }

        public static bool IsDistroInstalled()
        {
            return ContainsLine(RunProcessCapture("wsl.exe", "-l -q"), Program.DistroName);
        }

        private static bool ContainsLine(string output, string target)
        {
            if (string.IsNullOrEmpty(output)) return false;
            foreach (string raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (raw.Replace("\0", "").Trim().Equals(target, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string ResolveLatestAlpineUrl()
        {
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "LiTer-Windows/" + Program.AppVersion);
                    string yaml = wc.DownloadString(
                        "https://dl-cdn.alpinelinux.org/alpine/latest-stable/releases/x86_64/latest-releases.yaml");
                    Match m = Regex.Match(yaml, @"file:\s*(alpine-minirootfs-[0-9\.]+-x86_64\.tar\.gz)");
                    if (m.Success)
                        return "https://dl-cdn.alpinelinux.org/alpine/latest-stable/releases/x86_64/" + m.Groups[1].Value;
                }
            }
            catch { }
            return Program.FallbackAlpineUrl;
        }

        public static UpdateInfo CheckLatestRelease()
        {
            var res = new UpdateInfo();
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "LiTer-Windows/" + Program.AppVersion);
                    wc.Headers.Add("Accept", "application/vnd.github+json");
                    string json = wc.DownloadString("https://api.github.com/repos/vibrainstudioofficial/LiTer/releases/latest");
                    Match mTag = Regex.Match(json, @"""tag_name""\s*:\s*""([^""]+)""");
                    if (!mTag.Success) return res;

                    res.LatestTag = mTag.Groups[1].Value.Trim();
                    res.LatestVersion = res.LatestTag.TrimStart('v', 'V');

                    string preferred = Program.IsPortable ? "LiTer-Portable.exe" : "LiTer-Setup.exe";
                    string fallbackAsset = "LiTer.exe";
                    string bestUrl = "";
                    string bestName = "";

                    int assetsIdx = json.IndexOf("\"assets\"", StringComparison.OrdinalIgnoreCase);
                    string assetsJson = assetsIdx >= 0 ? json.Substring(assetsIdx) : json;
                    foreach (Match mAsset in Regex.Matches(assetsJson, @"""name""\s*:\s*""([^""]+\.(?:exe|apk|deb))"".*?""browser_download_url""\s*:\s*""([^""]+)""", RegexOptions.Singleline))
                    {
                        string name = mAsset.Groups[1].Value;
                        string url = mAsset.Groups[2].Value;
                        if (name.Equals(preferred, StringComparison.OrdinalIgnoreCase))
                        {
                            bestName = name;
                            bestUrl = url;
                            break;
                        }
                        if (string.IsNullOrEmpty(bestUrl) && name.Equals(fallbackAsset, StringComparison.OrdinalIgnoreCase))
                        {
                            bestName = name;
                            bestUrl = url;
                        }
                    }
                    res.AssetName = bestName;
                    res.DownloadUrl = bestUrl;

                    Version curV;
                    Version remV;
                    if (Version.TryParse(Program.AppVersion, out curV) && Version.TryParse(res.LatestVersion, out remV))
                        res.UpdateAvailable = remV > curV;
                }
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
            }
            return res;
        }

        private static string FindInPath(string exe)
        {
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string candidate = Path.Combine(dir.Trim(), exe);
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
            return null;
        }

        private static string RunProcessStdout(string fileName, string arguments, out int exitCode)
        {
            exitCode = -1;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    exitCode = p.ExitCode;
                    return stdout ?? "";
                }
            }
            catch
            {
                return "";
            }
        }

        private static string RunProcessCapture(string fileName, string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    return string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
                }
            }
            catch
            {
                return "";
            }
        }

        private static int RunProcessStream(string fileName, string arguments, Action<string> log)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                p.OutputDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log(log, e.Data.Replace("\0", "")); };
                p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log(log, e.Data.Replace("\0", "")); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        private static int RunWslStdinScript(string distro, string script, Action<string> log)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "wsl.exe",
                Arguments = "-d " + distro + " -u root -- /bin/sh -s",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                p.OutputDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log(log, e.Data); };
                p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log(log, e.Data); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();

                byte[] bytes = new UTF8Encoding(false).GetBytes(script.Replace("\r\n", "\n"));
                p.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                p.StandardInput.Close();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        private static void Log(Action<string> log, string msg)
        {
            if (log != null) log(msg);
        }

        private const string EmbeddedWslConfig =
            "[wsl2]\n" +
            "memory=2GB\n" +
            "processors=4\n" +
            "swap=1GB\n" +
            "localhostForwarding=true\n\n" +
            "[experimental]\n" +
            "autoMemoryReclaim=gradual\n" +
            "sparseVhd=true\n";

        private const string EmbeddedSetupScript = @"#!/bin/sh
set -eu
apk update
apk add --no-cache bash bash-completion ca-certificates curl docker docker-cli-compose git nano openssh-client shadow tzdata

chsh -s /bin/bash root 2>/dev/null || sed -i 's|^root:.*:/bin/ash$|root:x:0:0:root:/root:/bin/bash|' /etc/passwd

cat > /etc/wsl.conf <<'EOF'
[boot]
command=""/usr/local/bin/liter-boot.sh""

[network]
hostname=liter

[interop]
enabled=true
appendWindowsPath=true
EOF

cat > /usr/local/bin/liter-boot.sh <<'EOF'
#!/bin/sh
export PATH=""/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin""
mkdir -p /var/log /run
WIN_GW=$(ip route 2>/dev/null | awk '/default/{print $3; exit}')
GW_FLAG=""""
[ -n ""$WIN_GW"" ] && GW_FLAG=""--host-gateway-ip=$WIN_GW""
if ! docker info >/dev/null 2>&1 && ! pgrep -f '/usr/bin/dockerd' >/dev/null 2>&1; then
    nohup /usr/bin/dockerd --userland-proxy-path=/usr/bin/docker-proxy $GW_FLAG >/var/log/dockerd.log 2>&1 </dev/null &
fi
EOF
chmod 755 /usr/local/bin/liter-boot.sh

cat > /usr/local/bin/liter-keepalive <<'EOF'
#!/bin/sh
export PATH=""/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin""
echo $$ > /var/run/liter-keepalive.pid
/usr/local/bin/liter-boot.sh
exec sleep infinity </dev/null >/dev/null 2>&1
EOF
chmod 755 /usr/local/bin/liter-keepalive

cat > /usr/local/bin/clip-get <<'EOF'
#!/bin/bash
powershell.exe -NoProfile -Command ""Get-Clipboard -Raw"" 2>/dev/null | tr -d '\r'
EOF
chmod 755 /usr/local/bin/clip-get

cat > /usr/local/bin/clip-set <<'EOF'
#!/bin/bash
clip.exe
EOF
chmod 755 /usr/local/bin/clip-set

cat > /usr/local/bin/liter-help <<'EOF'
#!/bin/bash
case ""$1"" in
  docker)
    cat <<'HELP'
LiTer Windows — Native Docker Engine (Alpine WSL2)
==================================================
  docker info                    Verify Docker Engine is running
  docker run --rm hello-world    Run a quick container test
  docker compose up -d           Start a docker-compose.yml stack
  docker system df               Check Docker disk usage
  docker system prune -af        Reclaim unused images/cache (auto-shrinks VHD)
  tail -f /var/log/dockerd.log   Inspect dockerd logs
HELP
    ;;
  disk)
    cat <<'HELP'
LiTer Windows — Disk & Memory Tips
==================================
  docker system prune -af        Clean unused containers, images, and build cache
  apk cache clean                Clean Alpine package cache
  df -h                          Check disk usage inside LiTer
  LiTer.exe stop (on Windows)    Shut down LiTer VM to free 100% of RAM
HELP
    ;;
  dev)
    cat <<'HELP'
LiTer Windows — Common Alpine Packages (apk)
============================================
  apk add vim htop tmux jq rsync tree unzip zip fastfetch
  apk add python3 py3-pip nodejs npm
  apk add build-base cmake go rust cargo
HELP
    ;;
  net)
    cat <<'HELP'
LiTer Windows — Networking & Remote
===================================
  ssh user@host                  Connect via SSH (openssh-client preinstalled)
  apk add mosh nmap bind-tools   Install Mosh, Nmap, and dig/nslookup
  ls /mnt/c /mnt/d               Access Windows C:\ and D:\ drives directly
HELP
    ;;
  *)
    cat <<'HELP'
LiTer — Linux Terminal for Windows (Alpine WSL2 + Docker)
=========================================================
  apk update / apk add <pkg>     Install Alpine packages
  liter-help docker              Docker Engine & Compose commands
  liter-help disk                Disk (sparseVhd) & RAM management
  liter-help dev                 Common dev tools (Python, Node, Go, Vim)
  liter-help net                 SSH, networking, and Windows drives
  clip-get / clip-set            Read/write Windows clipboard from CLI
HELP
    ;;
esac
EOF
chmod 755 /usr/local/bin/liter-help

mkdir -p /etc/profile.d
cat > /etc/profile.d/liter.sh <<'EOF'
export TERM=xterm-256color
export COLORTERM=truecolor
export PS1='\[\033[01;32m\]\u@liter\[\033[00m\]:\[\033[01;34m\]\w\[\033[00m\]\$ '
alias ls='ls --color=auto'
alias ll='ls -la --color=auto'
alias grep='grep --color=auto'

if [ -x /usr/local/bin/liter-boot.sh ] && ! pgrep -x dockerd >/dev/null 2>&1; then
    /usr/local/bin/liter-boot.sh
fi

command_not_found_handle() {
    local cmd=""$1""
    local pkg=""""
    case ""$cmd"" in
        vim|vi) pkg=""vim"" ;;
        nano) pkg=""nano"" ;;
        git) pkg=""git"" ;;
        curl) pkg=""curl"" ;;
        wget) pkg=""wget"" ;;
        ssh|scp|sftp) pkg=""openssh-client"" ;;
        sshd) pkg=""openssh-server"" ;;
        python|python3) pkg=""python3"" ;;
        pip|pip3) pkg=""py3-pip"" ;;
        node|npm|npx) pkg=""nodejs npm"" ;;
        gcc|g++|make) pkg=""build-base"" ;;
        cmake) pkg=""cmake"" ;;
        go) pkg=""go"" ;;
        rustc|cargo) pkg=""rust cargo"" ;;
        htop) pkg=""htop"" ;;
        btop) pkg=""btop"" ;;
        tmux) pkg=""tmux"" ;;
        jq) pkg=""jq"" ;;
        zip) pkg=""zip"" ;;
        unzip) pkg=""unzip"" ;;
        rsync) pkg=""rsync"" ;;
        tree) pkg=""tree"" ;;
        nmap) pkg=""nmap"" ;;
        dig|nslookup) pkg=""bind-tools"" ;;
        neofetch|fastfetch) pkg=""fastfetch"" ;;
        sqlite3) pkg=""sqlite"" ;;
        nginx) pkg=""nginx"" ;;
        redis-server|redis-cli) pkg=""redis"" ;;
    esac

    if [ -n ""$pkg"" ]; then
        if [ ""$cmd"" = ""neofetch"" ]; then
            printf ""\033[33mNote:\033[0m Recommending '\033[32mfastfetch\033[0m' instead of neofetch.\n"" >&2
        fi
        printf ""\033[33mCommand '%s' not found\033[0m (package: \033[32m%s\033[0m).\n"" ""$cmd"" ""$pkg"" >&2
        if [ -t 0 ] && [ -t 1 ]; then
            printf ""Install '%s' now? [y/N] "" ""$pkg"" >&2
            local ans=""""
            read -r ans
            case ""$ans"" in
                [yY]|[yY][eE][sS])
                    apk add --no-cache $pkg
                    return $?
                    ;;
            esac
        fi
        printf ""Install manually with: \033[36mapk add %s\033[0m\n"" ""$pkg"" >&2
    else
        printf ""\033[33mCommand '%s' not found.\033[0m\n"" ""$cmd"" >&2
        printf ""Search Alpine packages: \033[36mapk search %s\033[0m\n"" ""$cmd"" >&2
        printf ""Type \033[32mliter-help\033[0m for usage and Docker commands.\n"" >&2
    fi
    return 127
}
EOF
chmod 644 /etc/profile.d/liter.sh

cat > /root/.bashrc <<'EOF'
[ -f /etc/profile.d/liter.sh ] && . /etc/profile.d/liter.sh
EOF
cat > /root/.bash_profile <<'EOF'
[ -f /root/.bashrc ] && . /root/.bashrc
EOF
";
    }
}
