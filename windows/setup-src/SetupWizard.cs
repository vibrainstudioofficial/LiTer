// LiTer Setup — Windows Installer Wizard with System Requirement Checker, Auto WSL2 Setup & Resume
// Shares ModernUi.cs dark UI primitives. Compiled via build-exe.ps1 with embedded LiTer.exe.
// License: GNU GPLv3.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyVersion("1.0.4.0")]
[assembly: AssemblyFileVersion("1.0.4.0")]

namespace LiTerWindows
{
    internal static class SetupProgram
    {
        internal const string AppName = "LiTer";
        internal const string AppVersion = "1.0.4";
        internal const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LiTer";
        internal const string RunOnceRegPath = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
        internal const string RunOnceName = "LiTerSetupResume";

        internal static string PendingStatePath
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(Path.Combine(local, "LiTer"), "setup-pending.ini");
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            NativeUi.EnableHighDpi();
            ServicePointManager.SecurityProtocol =
                SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool isUninstall = false;
            bool isResume = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").Trim().ToLowerInvariant();
                if (a == "--uninstall" || a == "/uninstall" || a == "uninstall") isUninstall = true;
                if (a == "--resume" || a == "/resume") isResume = true;
            }

            if (isUninstall)
            {
                Application.Run(new UninstallForm());
                return 0;
            }

            Application.Run(new SetupWizardForm(isResume));
            return 0;
        }
    }

    internal enum CheckStatus
    {
        Checking,
        Ok,
        Warn,
        Fail
    }

    internal sealed class RequirementItem
    {
        public string Key;
        public string Title;
        public CheckStatus Status;
        public string Detail;
    }

    internal sealed class SystemCheckResult
    {
        public List<RequirementItem> Items = new List<RequirementItem>();
        public bool OsSupported;
        public bool VirtualizationOk;
        public bool WslExePresent;
        public bool WslFeaturesEnabled;
        public bool Wsl2Ready;
        public bool NeedsRebootForWsl;
        public bool DistroAlreadyInstalled;
        public bool InternetOk;
        public bool LocalAlpineCacheFound;
        public string LocalAlpineCacheFile;
    }

    internal static class SystemChecker
    {
        public static SystemCheckResult RunAll(string targetDataDir)
        {
            var res = new SystemCheckResult();

            // 1. OS & Architecture Check
            int build = 0;
            string productName = "Windows";
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (key != null)
                    {
                        object pn = key.GetValue("ProductName");
                        if (pn != null) productName = pn.ToString();
                        object bn = key.GetValue("CurrentBuildNumber") ?? key.GetValue("CurrentBuild");
                        if (bn != null) int.TryParse(bn.ToString(), out build);
                    }
                }
            }
            catch { }

            bool is64 = Environment.Is64BitOperatingSystem;
            res.OsSupported = is64 && build >= 19041;
            var osItem = new RequirementItem { Key = "os", Title = "Sistem Operasi (Windows 10/11 x64)" };
            if (!is64)
            {
                osItem.Status = CheckStatus.Fail;
                osItem.Detail = productName + " (32-bit tidak mendukung WSL2)";
            }
            else if (build >= 19041)
            {
                osItem.Status = CheckStatus.Ok;
                osItem.Detail = productName + " Build " + build + " (64-bit, siap)";
            }
            else
            {
                osItem.Status = CheckStatus.Warn;
                osItem.Detail = productName + " Build " + build + " (disarankan Build 19041+)";
            }
            res.Items.Add(osItem);

            // 2. Hardware Virtualization Check (VT-x / AMD-V / Hypervisor)
            var virtItem = new RequirementItem { Key = "virt", Title = "Virtualisasi Hardware (VT-x / AMD-V)" };
            string virtOut = RunCapture("powershell.exe",
                "-NoProfile -Command \"try { $cs = Get-CimInstance Win32_ComputerSystem; $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1; Write-Output ('HV=' + $cs.HypervisorPresent + ';VFE=' + $cpu.VirtualizationFirmwareEnabled) } catch { Write-Output 'ERR' }\"");
            bool hvPresent = virtOut.IndexOf("HV=True", StringComparison.OrdinalIgnoreCase) >= 0;
            bool vfeTrue = virtOut.IndexOf("VFE=True", StringComparison.OrdinalIgnoreCase) >= 0;
            bool vfeFalse = virtOut.IndexOf("VFE=False", StringComparison.OrdinalIgnoreCase) >= 0;

            if (hvPresent || vfeTrue)
            {
                res.VirtualizationOk = true;
                virtItem.Status = CheckStatus.Ok;
                virtItem.Detail = hvPresent ? "Aktif (Hypervisor Windows terdeteksi)" : "Aktif di BIOS/UEFI";
            }
            else if (vfeFalse && !hvPresent)
            {
                res.VirtualizationOk = false;
                virtItem.Status = CheckStatus.Warn;
                virtItem.Detail = "Terlihat nonaktif — aktifkan Intel VT-x / AMD SVM di BIOS jika install WSL2 gagal";
            }
            else
            {
                res.VirtualizationOk = true;
                virtItem.Status = CheckStatus.Warn;
                virtItem.Detail = "Tidak dapat membaca status BIOS (akan dicoba saat setup)";
            }
            res.Items.Add(virtItem);

            // 3. WSL2 & Virtual Machine Platform Check (without requiring Admin)
            string wslPath = FindWslExe();
            res.WslExePresent = !string.IsNullOrEmpty(wslPath);
            bool hasLxss = RegistryKeyExists(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\LxssManager") ||
                           RegistryKeyExists(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\wslservice");
            bool hasVmCompute = RegistryKeyExists(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\vmcompute") ||
                                RegistryKeyExists(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\HvHost");
            bool cbsRebootPending = RegistryKeyExists(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");

            int wslRc = -1;
            string wslStatus = "";
            if (res.WslExePresent)
                wslStatus = RunWslStdout(wslPath, "--status", out wslRc);

            res.WslFeaturesEnabled = hasLxss && hasVmCompute;
            res.Wsl2Ready = res.WslExePresent && (wslRc == 0 || (res.WslFeaturesEnabled && !cbsRebootPending));

            if (res.WslExePresent && !res.Wsl2Ready && res.WslFeaturesEnabled && cbsRebootPending)
                res.NeedsRebootForWsl = true;

            var wslItem = new RequirementItem { Key = "wsl", Title = "WSL2 & Virtual Machine Platform" };
            if (res.Wsl2Ready)
            {
                wslItem.Status = CheckStatus.Ok;
                wslItem.Detail = "Siap — WSL2 aktif dan dapat menjalankan container Docker";
            }
            else if (res.NeedsRebootForWsl)
            {
                wslItem.Status = CheckStatus.Warn;
                wslItem.Detail = "Fitur WSL2 terpasang tetapi Windows menunggu Restart";
            }
            else
            {
                wslItem.Status = CheckStatus.Warn;
                wslItem.Detail = "Belum aktif — centang opsi install WSL2 otomatis di bawah (butuh Admin)";
            }
            res.Items.Add(wslItem);

            // Check if distro LiTer is already registered
            if (res.WslExePresent)
            {
                int listRc;
                string listOut = RunWslStdout(wslPath, "-l -q", out listRc);
                res.DistroAlreadyInstalled = ContainsLine(listOut, "LiTer");
            }

            // 4. Disk Space & Alpine Source / Internet Check
            var diskItem = new RequirementItem { Key = "disk", Title = "Ruang Disk & Sumber Paket Alpine/Docker" };
            long freeMb = 0;
            string rootDrive = "C:\\";
            try
            {
                string candidate = string.IsNullOrWhiteSpace(targetDataDir)
                    ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                    : targetDataDir;
                rootDrive = Path.GetPathRoot(candidate);
                if (!string.IsNullOrEmpty(rootDrive))
                {
                    var di = new DriveInfo(rootDrive);
                    if (di.IsReady) freeMb = di.AvailableFreeSpace / (1024 * 1024);
                }
            }
            catch { }

            string setupDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            res.LocalAlpineCacheFile = FindLocalAlpineTarGz(setupDir);
            res.LocalAlpineCacheFound = !string.IsNullOrEmpty(res.LocalAlpineCacheFile);
            res.InternetOk = CheckAlpineConnectivity();

            if (freeMb > 0 && freeMb < 500)
            {
                diskItem.Status = CheckStatus.Fail;
                diskItem.Detail = string.Format("Ruang kosong {0} hanya {1} MB (minimal 1 GB disarankan)", rootDrive, freeMb);
            }
            else if (!res.InternetOk)
            {
                diskItem.Status = CheckStatus.Warn;
                string cacheNote = res.LocalAlpineCacheFound ? "Cache Alpine lokal tersedia, " : "";
                diskItem.Detail = string.Format("Disk {0} {1:F1} GB bebas | {2}internet ke Alpine CDN belum terdeteksi",
                    rootDrive, freeMb / 1024.0, cacheNote);
            }
            else
            {
                diskItem.Status = CheckStatus.Ok;
                diskItem.Detail = string.Format("Disk {0} {1:F1} GB bebas | Koneksi Alpine & Docker repo aktif",
                    rootDrive, freeMb / 1024.0);
            }
            res.Items.Add(diskItem);

            return res;
        }

        private static string FindLocalAlpineTarGz(string dir)
        {
            try
            {
                string[] dirs = new[] { dir, Path.Combine(dir, "cache") };
                foreach (string d in dirs)
                {
                    if (!Directory.Exists(d)) continue;
                    string[] files = Directory.GetFiles(d, "alpine-minirootfs-*.tar.gz");
                    if (files.Length > 0 && new FileInfo(files[0]).Length > 1024 * 1024)
                        return files[0];
                }
            }
            catch { }
            return null;
        }

        private static bool CheckAlpineConnectivity()
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://dl-cdn.alpinelinux.org/alpine/latest-stable/releases/x86_64/latest-releases.yaml");
                req.Method = "HEAD";
                req.Timeout = 4500;
                req.UserAgent = "LiTer-Setup/1.0";
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    return (int)resp.StatusCode >= 200 && (int)resp.StatusCode < 400;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string FindWslExe()
        {
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string cand = Path.Combine(sys, "wsl.exe");
            if (File.Exists(cand)) return cand;
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string sysnative = Path.Combine(Path.Combine(win, "Sysnative"), "wsl.exe");
            if (File.Exists(sysnative)) return sysnative;
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string p = Path.Combine(dir.Trim(), "wsl.exe");
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        private static bool RegistryKeyExists(RegistryKey hive, string subKey)
        {
            try
            {
                using (var k = hive.OpenSubKey(subKey))
                {
                    return k != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool ContainsLine(string text, string expected)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (string raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (raw.Trim().Equals(expected, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static string RunWslStdout(string wslExe, string args, out int exitCode)
        {
            exitCode = -1;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = wslExe,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.Unicode
                };
                using (var p = Process.Start(psi))
                {
                    string outText = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    exitCode = p.ExitCode;
                    return (outText ?? "").Replace("\0", "").Trim();
                }
            }
            catch
            {
                return "";
            }
        }

        public static string RunCapture(string fileName, string args)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd() + "\n" + p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    return output.Trim();
                }
            }
            catch
            {
                return "";
            }
        }
    }

    internal sealed class SetupWizardForm : Form
    {
        private readonly bool resumeMode;
        private SystemCheckResult lastCheck;
        private bool isInstalling;
        private bool installSucceeded;

        // Panels for Step 1 (Config/Check), Step 2 (Progress), Step 3 (Done)
        private Panel step1Panel;
        private Panel step2Panel;
        private Panel step3Panel;

        // Step 1 controls
        private Panel reqListPanel;
        private Label lblCheckSummary;
        private ModernButton btnRecheck;

        private CheckBox chkInstallWsl;
        private CheckBox chkInstallDistro;
        private CheckBox chkCreateShortcuts;
        private CheckBox chkEnableAutostart;

        private TextBox txtAppDir;
        private TextBox txtDataDir;

        // Step 2 controls
        private Label lblProgressTitle;
        private Label lblProgressSub;
        private ProgressBar progressBar;
        private TextBox txtInstallLog;

        // Step 3 controls
        private Label lblDoneSummary;
        private CheckBox chkLaunchDashboard;

        // Footer buttons
        private ModernButton btnCancel;
        private ModernButton btnAction;

        public SetupWizardForm(bool isResume)
        {
            resumeMode = isResume;
            Text = "LiTer Setup v" + SetupProgram.AppVersion + " — Installer & Requirement Checker";
            Size = new Size(800, 720);
            MinimumSize = new Size(740, 650);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9.5f);
            DoubleBuffered = true;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            HandleCreated += (s, e) => NativeUi.ApplyDarkTitleBar(Handle);
            Shown += async (s, e) =>
            {
                NativeUi.ApplyDarkTitleBar(Handle);
                if (resumeMode)
                {
                    await ResumeAfterRebootAsync();
                }
                else
                {
                    await RunSystemCheckAsync();
                }
            };
        }

        private void BuildUi()
        {
            // Header
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 76,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(22, 14, 22, 12)
            };
            var lblTitle = new Label
            {
                Text = "LiTer untuk Windows — Setup Installer",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(22, 12)
            };
            var lblSub = new Label
            {
                Text = "Cek prasyarat otomatis, aktivasi WSL2, & pemasangan Docker Engine ringan (Alpine WSL2)",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9.2f),
                ForeColor = Theme.TextMuted,
                AutoSize = true,
                Location = new Point(24, 42)
            };
            header.Controls.AddRange(new Control[] { lblTitle, lblSub });

            // Footer
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(22, 12, 22, 12)
            };
            btnCancel = MakeBtn("Batal", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 110, 38);
            btnCancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCancel.Location = new Point(footer.Width - 310, 13);
            btnCancel.Click += (s, e) => Close();

            btnAction = MakeBtn("⬇  Install Sekarang", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 170, 38);
            btnAction.BorderColor = Color.Transparent;
            btnAction.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnAction.Location = new Point(footer.Width - 192, 13);
            btnAction.Click += async (s, e) => await OnActionButtonClickAsync();

            footer.Controls.AddRange(new Control[] { btnCancel, btnAction });

            // Body container
            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgWindow,
                Padding = new Padding(20, 14, 20, 14)
            };

            step1Panel = BuildStep1Panel();
            step2Panel = BuildStep2Panel();
            step3Panel = BuildStep3Panel();

            step2Panel.Visible = false;
            step3Panel.Visible = false;

            body.Controls.AddRange(new Control[] { step1Panel, step2Panel, step3Panel });

            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private Panel BuildStep1Panel()
        {
            var container = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgWindow,
                AutoScroll = true
            };

            // Card 1: System Requirements
            var cardReq = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 205,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentBlue,
                Padding = new Padding(16, 14, 16, 12)
            };

            var reqHeader = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = Theme.BgCard };
            var lblReqTitle = new Label
            {
                Text = "1. Pemeriksaan Requirement Sistem",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(0, 3)
            };
            lblCheckSummary = new Label
            {
                Text = "Memeriksa sistem...",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = Theme.AccentBlue,
                AutoSize = true,
                Location = new Point(255, 5)
            };
            btnRecheck = MakeBtn("🔄  Cek Ulang", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentBlue, 112, 28);
            btnRecheck.Dock = DockStyle.Right;
            btnRecheck.Click += async (s, e) => await RunSystemCheckAsync();
            reqHeader.Controls.AddRange(new Control[] { lblReqTitle, lblCheckSummary, btnRecheck });

            reqListPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgCard,
                Padding = new Padding(0, 6, 0, 0)
            };
            cardReq.Controls.Add(reqListPanel);
            cardReq.Controls.Add(reqHeader);

            var sp1 = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgWindow };

            // Card 2: Checkmarks to Install
            var cardOpts = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 166,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentGreen,
                Padding = new Padding(16, 12, 16, 12)
            };

            var lblOptsTitle = new Label
            {
                Text = "2. Komponen & Bantuan Setup Otomatis (Centang yang dibutuhkan)",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(16, 12)
            };

            chkInstallWsl = new CheckBox
            {
                Text = "Install & Aktifkan WSL2 secara otomatis (memerlukan izin Admin / UAC)",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                Location = new Point(18, 42),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };

            chkInstallDistro = new CheckBox
            {
                Text = "Pasang Distro LiTer (Alpine Linux + Docker Engine + Docker Compose)",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 9.2f),
                Location = new Point(18, 70),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };

            chkCreateShortcuts = new CheckBox
            {
                Text = "Buat Shortcut Start Menu & Desktop + daftarkan Uninstaller Windows",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 9.2f),
                Location = new Point(18, 98),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };

            chkEnableAutostart = new CheckBox
            {
                Text = "Aktifkan Autostart layanan LiTer & Docker Engine saat Windows dimulai",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 9.2f),
                Location = new Point(18, 126),
                AutoSize = true,
                Checked = false,
                Cursor = Cursors.Hand
            };

            cardOpts.Controls.AddRange(new Control[]
            {
                lblOptsTitle, chkInstallWsl, chkInstallDistro, chkCreateShortcuts, chkEnableAutostart
            });

            var sp2 = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgWindow };

            // Card 3: Paths
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string defaultAppDir = Path.Combine(Path.Combine(localApp, "Programs"), "LiTer");
            string defaultDataDir = Path.Combine(localApp, "LiTer");

            var cardPaths = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 148,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentPurple,
                Padding = new Padding(16, 12, 16, 12)
            };

            var lblPathTitle = new Label
            {
                Text = "3. Lokasi Instalasi Aplikasi & Data Docker/Containers",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(16, 12)
            };

            var lblApp = new Label
            {
                Text = "Folder Aplikasi :",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 9f),
                Location = new Point(18, 46),
                Size = new Size(125, 22)
            };
            txtAppDir = new TextBox
            {
                Text = defaultAppDir,
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9f),
                Location = new Point(146, 44),
                Size = new Size(460, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var btnBrowseApp = MakeBtn("Pilih...", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 78, 25);
            btnBrowseApp.Location = new Point(614, 43);
            btnBrowseApp.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowseApp.Click += (s, e) => BrowseFolder(txtAppDir, "Pilih folder instalasi aplikasi LiTer");

            var lblData = new Label
            {
                Text = "Folder Data WSL :",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 9f),
                Location = new Point(18, 82),
                Size = new Size(125, 22)
            };
            txtDataDir = new TextBox
            {
                Text = defaultDataDir,
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9f),
                Location = new Point(146, 80),
                Size = new Size(460, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var btnBrowseData = MakeBtn("Pilih...", Theme.BtnSurface, Theme.BgCardHover, Theme.TextPrimary, 78, 25);
            btnBrowseData.Location = new Point(614, 79);
            btnBrowseData.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowseData.Click += async (s, e) =>
            {
                if (BrowseFolder(txtDataDir, "Pilih folder penyimpanan WSL2 disk (ext4.vhdx) & containers"))
                    await RunSystemCheckAsync();
            };

            var lblDataHint = new Label
            {
                Text = "Tips: Jika drive C:\\ sempit, kamu bisa arahkan Folder Data WSL ke drive lain (mis. D:\\LiTerData).",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.5f),
                AutoSize = true,
                Location = new Point(18, 114)
            };

            cardPaths.Controls.AddRange(new Control[]
            {
                lblPathTitle, lblApp, txtAppDir, btnBrowseApp, lblData, txtDataDir, btnBrowseData, lblDataHint
            });

            // Dock Top order: bottom-most first
            container.Controls.Add(cardPaths);
            container.Controls.Add(sp2);
            container.Controls.Add(cardOpts);
            container.Controls.Add(sp1);
            container.Controls.Add(cardReq);

            return container;
        }

        private Panel BuildStep2Panel()
        {
            var panel = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentGreen,
                Padding = new Padding(20, 18, 20, 18)
            };

            lblProgressTitle = new Label
            {
                Text = "Memasang LiTer...",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(20, 18)
            };

            lblProgressSub = new Label
            {
                Text = "Mohon tunggu, proses sedang berjalan...",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9.2f),
                ForeColor = Theme.TextMuted,
                AutoSize = true,
                Location = new Point(20, 46)
            };

            progressBar = new ProgressBar
            {
                Location = new Point(20, 76),
                Size = new Size(panel.Width - 40, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Minimum = 0,
                Maximum = 100,
                Value = 5
            };

            txtInstallLog = new TextBox
            {
                Location = new Point(20, 108),
                Size = new Size(panel.Width - 40, panel.Height - 128),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.BgInput,
                ForeColor = Color.FromArgb(205, 224, 210),
                Font = new Font("Consolas", 9f),
                BorderStyle = BorderStyle.FixedSingle
            };

            panel.Controls.AddRange(new Control[] { lblProgressTitle, lblProgressSub, progressBar, txtInstallLog });
            return panel;
        }

        private Panel BuildStep3Panel()
        {
            var panel = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentGreen,
                Padding = new Padding(24, 24, 24, 24)
            };

            var lblDone = new Label
            {
                Text = "✓  Instalasi LiTer Selesai!",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = Theme.AccentGreen,
                AutoSize = true,
                Location = new Point(24, 28)
            };

            lblDoneSummary = new Label
            {
                Text = "LiTer telah terpasang dan siap dipakai.",
                UseMnemonic = false,
                Font = new Font("Consolas", 9.5f),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(24, 72)
            };

            chkLaunchDashboard = new CheckBox
            {
                Text = "Buka LiTer Dashboard sekarang setelah menekan Selesai",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Location = new Point(24, 180),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };

            panel.Controls.AddRange(new Control[] { lblDone, lblDoneSummary, chkLaunchDashboard });
            return panel;
        }

        private async Task RunSystemCheckAsync()
        {
            btnRecheck.Enabled = false;
            lblCheckSummary.Text = "Memeriksa...";
            lblCheckSummary.ForeColor = Theme.AccentBlue;
            RenderRequirementPlaceholder();

            string targetData = txtDataDir != null ? txtDataDir.Text.Trim() : "";
            var result = await Task.Run(() => SystemChecker.RunAll(targetData));
            lastCheck = result;

            RenderRequirementItems(result);

            if (result.Wsl2Ready)
            {
                chkInstallWsl.Checked = false;
                chkInstallWsl.Enabled = false;
                chkInstallWsl.Text = "WSL2 sudah aktif & siap (tidak perlu install ulang)";
                chkInstallWsl.ForeColor = Theme.AccentGreen;
            }
            else if (result.NeedsRebootForWsl)
            {
                chkInstallWsl.Checked = true;
                chkInstallWsl.Enabled = true;
                chkInstallWsl.Text = "Selesaikan aktivasi WSL2 (butuh Restart Windows lalu lanjut otomatis)";
                chkInstallWsl.ForeColor = Theme.AccentAmber;
            }
            else
            {
                chkInstallWsl.Checked = true;
                chkInstallWsl.Enabled = true;
                chkInstallWsl.Text = "Install & Aktifkan WSL2 secara otomatis (memerlukan izin Admin / UAC)";
                chkInstallWsl.ForeColor = Theme.TextPrimary;
            }

            if (result.DistroAlreadyInstalled)
            {
                chkInstallDistro.Checked = false;
                chkInstallDistro.Text = "Distro 'LiTer' sudah terpasang (centang jika ingin pasang/reinstall bersih)";
            }
            else
            {
                chkInstallDistro.Checked = true;
                chkInstallDistro.Text = "Pasang Distro LiTer (Alpine Linux + Docker Engine + Docker Compose)";
            }

            int fails = 0;
            foreach (var it in result.Items) if (it.Status == CheckStatus.Fail) fails++;

            if (fails > 0)
            {
                lblCheckSummary.Text = "Ada prasyarat yang tidak terpenuhi";
                lblCheckSummary.ForeColor = Theme.AccentRed;
            }
            else if (result.Wsl2Ready)
            {
                lblCheckSummary.Text = "Semua prasyarat siap";
                lblCheckSummary.ForeColor = Theme.AccentGreen;
            }
            else
            {
                lblCheckSummary.Text = "Siap — WSL2 akan dibantu install otomatis";
                lblCheckSummary.ForeColor = Theme.AccentAmber;
            }

            btnRecheck.Enabled = true;
        }

        private void RenderRequirementPlaceholder()
        {
            reqListPanel.Controls.Clear();
            var lbl = new Label
            {
                Text = "Sedang mengecek OS, Virtualisasi CPU, WSL2, ruang disk, dan koneksi...",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                AutoSize = true,
                Location = new Point(4, 14)
            };
            reqListPanel.Controls.Add(lbl);
        }

        private void RenderRequirementItems(SystemCheckResult res)
        {
            reqListPanel.Controls.Clear();
            int y = 4;
            foreach (var item in res.Items)
            {
                string badge = "✓";
                Color badgeColor = Theme.AccentGreen;
                if (item.Status == CheckStatus.Warn) { badge = "!"; badgeColor = Theme.AccentAmber; }
                else if (item.Status == CheckStatus.Fail) { badge = "✕"; badgeColor = Theme.AccentRed; }

                var lblIcon = new Label
                {
                    Text = badge,
                    UseMnemonic = false,
                    Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                    ForeColor = badgeColor,
                    Location = new Point(4, y + 1),
                    Size = new Size(22, 22),
                    TextAlign = ContentAlignment.MiddleCenter
                };
                var lblTitle = new Label
                {
                    Text = item.Title,
                    UseMnemonic = false,
                    Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                    ForeColor = Theme.TextPrimary,
                    Location = new Point(30, y),
                    Size = new Size(255, 22)
                };
                var lblDetail = new Label
                {
                    Text = item.Detail,
                    UseMnemonic = false,
                    Font = new Font("Segoe UI", 8.8f),
                    ForeColor = item.Status == CheckStatus.Ok ? Theme.TextMuted : badgeColor,
                    Location = new Point(290, y + 1),
                    Size = new Size(410, 28),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };

                reqListPanel.Controls.AddRange(new Control[] { lblIcon, lblTitle, lblDetail });
                y += 34;
            }
        }

        private async Task OnActionButtonClickAsync()
        {
            if (installSucceeded)
            {
                if (chkLaunchDashboard.Checked)
                {
                    string exe = Path.Combine(txtAppDir.Text.Trim(), "LiTer.exe");
                    if (File.Exists(exe))
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = exe,
                                WorkingDirectory = Path.GetDirectoryName(exe),
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    }
                }
                Close();
                return;
            }

            if (isInstalling) return;

            if (lastCheck != null && !lastCheck.OsSupported)
            {
                MessageBox.Show(
                    "Sistem operasi ini tidak memenuhi syarat minimum WSL2 (Windows 10 Build 19041+ / Windows 11 64-bit).",
                    "Requirement Tidak Terpenuhi",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            string appDir = txtAppDir.Text.Trim().TrimEnd('\\');
            string dataDir = txtDataDir.Text.Trim().TrimEnd('\\');
            if (string.IsNullOrWhiteSpace(appDir) || string.IsNullOrWhiteSpace(dataDir))
            {
                MessageBox.Show("Folder Aplikasi dan Folder Data WSL tidak boleh kosong.", "Validasi Path", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool wantWsl = chkInstallWsl.Checked;
            bool wantDistro = chkInstallDistro.Checked;
            bool wantShortcuts = chkCreateShortcuts.Checked;
            bool wantAutostart = chkEnableAutostart.Checked;
            bool forceDistro = lastCheck != null && lastCheck.DistroAlreadyInstalled && wantDistro;

            await ExecuteSetupAsync(appDir, dataDir, wantWsl, wantDistro, forceDistro, wantShortcuts, wantAutostart);
        }

        private async Task ResumeAfterRebootAsync()
        {
            if (!File.Exists(SetupProgram.PendingStatePath))
            {
                await RunSystemCheckAsync();
                return;
            }

            string appDir = "";
            string dataDir = "";
            bool wantDistro = true;
            bool wantShortcuts = true;
            bool wantAutostart = false;

            foreach (string raw in File.ReadAllLines(SetupProgram.PendingStatePath))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                if (k.Equals("AppDir", StringComparison.OrdinalIgnoreCase)) appDir = v;
                else if (k.Equals("DataDir", StringComparison.OrdinalIgnoreCase)) dataDir = v;
                else if (k.Equals("InstallDistro", StringComparison.OrdinalIgnoreCase)) wantDistro = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (k.Equals("CreateShortcuts", StringComparison.OrdinalIgnoreCase)) wantShortcuts = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (k.Equals("EnableAutostart", StringComparison.OrdinalIgnoreCase)) wantAutostart = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
            }

            if (string.IsNullOrWhiteSpace(appDir) || string.IsNullOrWhiteSpace(dataDir))
            {
                await RunSystemCheckAsync();
                return;
            }

            txtAppDir.Text = appDir;
            txtDataDir.Text = dataDir;
            await ExecuteSetupAsync(appDir, dataDir, false, wantDistro, false, wantShortcuts, wantAutostart);
        }

        private async Task ExecuteSetupAsync(
            string appDir,
            string dataDir,
            bool wantWsl,
            bool wantDistro,
            bool forceDistro,
            bool wantShortcuts,
            bool wantAutostart)
        {
            isInstalling = true;
            step1Panel.Visible = false;
            step2Panel.Visible = true;
            step3Panel.Visible = false;
            btnAction.Enabled = false;
            btnCancel.Enabled = false;

            try
            {
                AppendLog("[1/4] Menyiapkan direktori aplikasi & data...");
                SetProgress(10, "Menyiapkan file aplikasi LiTer...", appDir);

                await Task.Run(() =>
                {
                    Directory.CreateDirectory(appDir);
                    Directory.CreateDirectory(dataDir);
                    Directory.CreateDirectory(Path.Combine(dataDir, "containers"));

                    string targetExe = Path.Combine(appDir, "LiTer.exe");
                    ExtractEmbeddedLiTerExe(targetExe);

                    string uninstExe = Path.Combine(appDir, "LiTer-Uninstall.exe");
                    string selfExe = Application.ExecutablePath;
                    if (!selfExe.Equals(uninstExe, StringComparison.OrdinalIgnoreCase))
                        File.Copy(selfExe, uninstExe, true);

                    string cfgPath = Path.Combine(appDir, "liter-config.ini");
                    File.WriteAllText(cfgPath, "Mode=Setup\r\nDataDir=" + dataDir + "\r\n", Encoding.UTF8);

                    // Copy cached Alpine minirootfs beside setup if available
                    string setupDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                    string[] cacheDirs = new[] { setupDir, Path.Combine(setupDir, "cache") };
                    foreach (string cd in cacheDirs)
                    {
                        if (!Directory.Exists(cd)) continue;
                        foreach (string gz in Directory.GetFiles(cd, "alpine-minirootfs-*.tar.gz"))
                        {
                            string destCache = Path.Combine(dataDir, "cache");
                            Directory.CreateDirectory(destCache);
                            string destFile = Path.Combine(destCache, Path.GetFileName(gz));
                            if (!File.Exists(destFile)) File.Copy(gz, destFile, true);
                        }
                    }
                });
                AppendLog("    File LiTer.exe & konfigurasi Mode=Setup tersimpan.");

                // Step 2: Install WSL2 if requested & needed
                if (wantWsl)
                {
                    SetProgress(25, "Mengaktifkan WSL2 & Virtual Machine Platform...", "Meminta izin Administrator (UAC) jika diperlukan");
                    AppendLog("[2/4] Memeriksa & memasang fitur WSL2 (Administrator)...");

                    int wslInstallRc = await Task.Run(() => RunElevatedWslInstall(line => AppendLog("    " + line)));
                    if (wslInstallRc == 3010)
                    {
                        SavePendingResumeState(appDir, dataDir, wantDistro, wantShortcuts, wantAutostart);
                        string uninstExe = Path.Combine(appDir, "LiTer-Uninstall.exe");
                        RegisterRunOnceResume(uninstExe);

                        AppendLog("    WSL2 berhasil diaktifkan. Windows memerlukan 1x Restart agar kernel virtualisasi aktif.");
                        SetProgress(40, "Menunggu Restart Windows...", "Setup akan lanjut otomatis setelah login kembali.");

                        var rebootAns = MessageBox.Show(
                            "Fitur WSL2 berhasil diaktifkan!\n\n" +
                            "Windows perlu 1x Restart agar WSL2 siap dipakai.\n" +
                            "Setup sudah menyiapkan auto-resume, jadi setelah kamu login kembali ke Windows, pemasangan Alpine + Docker akan langsung dilanjutkan otomatis.\n\n" +
                            "Restart komputer sekarang?",
                            "Restart Diperlukan untuk WSL2",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Information);

                        if (rebootAns == DialogResult.Yes)
                        {
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = "shutdown.exe",
                                Arguments = "/r /t 3 /c \"LiTer Setup: Restart untuk mengaktifkan WSL2\"",
                                UseShellExecute = false,
                                CreateNoWindow = true
                            });
                        }
                        Close();
                        return;
                    }
                    else if (wslInstallRc != 0)
                    {
                        throw new InvalidOperationException(
                            "Aktivasi WSL2 gagal atau dibatalkan (kode " + wslInstallRc + "). Pastikan izin Administrator disetujui dan virtualisasi BIOS aktif.");
                    }
                }
                else
                {
                    AppendLog("[2/4] WSL2 dilewati (sudah siap / tidak dicentang).");
                }

                // Step 3: Shortcuts & Windows Apps & Features registration
                if (wantShortcuts)
                {
                    SetProgress(45, "Membuat shortcut & mendaftarkan Uninstaller...", appDir);
                    AppendLog("[3/4] Membuat shortcut Start Menu, Desktop, & entri Apps & Features...");
                    await Task.Run(() => RegisterShortcutsAndUninstall(appDir));
                    AppendLog("    Shortcut & entri Uninstall berhasil dibuat.");
                }
                else
                {
                    AppendLog("[3/4] Pembuatan shortcut dilewati.");
                }

                // Step 4: Provision Alpine + Docker Engine inside LiTer distro
                if (wantDistro)
                {
                    SetProgress(60, "Memasang Distro LiTer (Alpine + Docker Engine & Compose)...", "Proses pertama mengunduh ~3.7 MB + paket Docker");
                    AppendLog("[4/4] Menjalankan provisioning LiTer (Alpine WSL2 + Docker Engine)...");
                    string literExe = Path.Combine(appDir, "LiTer.exe");
                    string installArgs = forceDistro ? "install --force" : "install";
                    int provRc = await Task.Run(() => RunStreamingProcess(literExe, installArgs, line => AppendLog("    " + line)));
                    if (provRc != 0)
                    {
                        throw new InvalidOperationException(
                            "Provisioning distro LiTer gagal (kode " + provRc + "). Pastikan WSL2 aktif (jika baru saja mengaktifkan WSL2, coba Restart PC dulu).");
                    }
                }
                else
                {
                    AppendLog("[4/4] Pemasangan distro LiTer dilewati.");
                }

                if (wantAutostart)
                {
                    SetProgress(92, "Mengaktifkan Autostart Windows Login...", "");
                    AppendLog("Mengaktifkan Autostart task untuk layanan LiTer & Docker...");
                    string literExe = Path.Combine(appDir, "LiTer.exe");
                    await Task.Run(() => RunStreamingProcess(literExe, "autostart on", line => AppendLog("    " + line)));
                }

                ClearPendingResumeState();
                SetProgress(100, "Instalasi selesai!", "Semua komponen berhasil dipasang.");
                AppendLog("SELESAI! LiTer siap digunakan.");

                installSucceeded = true;
                lblDoneSummary.Text =
                    "Mode          : Installed (Setup)\n" +
                    "Folder App    : " + appDir + "\n" +
                    "Folder Data   : " + dataDir + "\n" +
                    "Containers    : " + Path.Combine(dataDir, "containers") + "\n" +
                    "WSL2 Disk     : " + Path.Combine(Path.Combine(dataDir, "wsl"), "ext4.vhdx");

                step2Panel.Visible = false;
                step3Panel.Visible = true;
                btnCancel.Visible = false;
                btnAction.Text = "Selesai";
                btnAction.Enabled = true;
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex.Message);
                MessageBox.Show(ex.Message, "Setup Gagal", MessageBoxButtons.OK, MessageBoxIcon.Error);
                step2Panel.Visible = false;
                step1Panel.Visible = true;
                btnCancel.Enabled = true;
                btnAction.Enabled = true;
            }
            finally
            {
                isInstalling = false;
            }
        }

        private void ExtractEmbeddedLiTerExe(string destPath)
        {
            var asm = Assembly.GetExecutingAssembly();
            Stream s = asm.GetManifestResourceStream("LiTer.exe");
            if (s == null)
            {
                foreach (string name in asm.GetManifestResourceNames())
                {
                    if (name.EndsWith("LiTer.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        s = asm.GetManifestResourceStream(name);
                        break;
                    }
                }
            }
            if (s == null)
                throw new InvalidOperationException("Resource internal LiTer.exe tidak ditemukan di dalam installer.");

            using (s)
            using (var fs = File.Create(destPath))
            {
                s.CopyTo(fs);
            }
        }

        private int RunElevatedWslInstall(Action<string> log)
        {
            string tempDir = Path.GetTempPath();
            string psPath = Path.Combine(tempDir, "liter-wsl-install.ps1");
            string logPath = Path.Combine(tempDir, "liter-wsl-install.log");
            if (File.Exists(logPath)) File.Delete(logPath);

            string script =
                "$ErrorActionPreference = 'Continue'\r\n" +
                "$needReboot = $false\r\n" +
                "function Write-Log([string]$m) { Add-Content -Path '" + logPath.Replace("'", "''") + "' -Value $m -Encoding UTF8 }\r\n" +
                "Write-Log 'Mengaktifkan Windows Subsystem for Linux...'\r\n" +
                "try { $r1 = Enable-WindowsOptionalFeature -Online -FeatureName Microsoft-Windows-Subsystem-Linux -All -NoRestart; if ($r1.RestartNeeded) { $needReboot = $true } } catch { Write-Log ('Warn WSL feature: ' + $_.Exception.Message) }\r\n" +
                "Write-Log 'Mengaktifkan Virtual Machine Platform...'\r\n" +
                "try { $r2 = Enable-WindowsOptionalFeature -Online -FeatureName VirtualMachinePlatform -All -NoRestart; if ($r2.RestartNeeded) { $needReboot = $true } } catch { Write-Log ('Warn VMP feature: ' + $_.Exception.Message) }\r\n" +
                "Write-Log 'Memasang/memperbarui kernel WSL2 (wsl --install --no-distribution)...'\r\n" +
                "$p = Start-Process -FilePath 'wsl.exe' -ArgumentList '--install --no-distribution' -Wait -PassThru -WindowStyle Hidden\r\n" +
                "if ($p.ExitCode -eq 3010) { $needReboot = $true }\r\n" +
                "wsl.exe --set-default-version 2 2>$null | Out-Null\r\n" +
                "$cbs = Test-Path 'HKLM:\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Component Based Servicing\\RebootPending'\r\n" +
                "if ($needReboot -or $cbs) { Write-Log 'Status: Memerlukan Restart Windows (3010).'; exit 3010 }\r\n" +
                "wsl.exe --status 2>$null | Out-Null\r\n" +
                "if ($LASTEXITCODE -ne 0) { Write-Log 'Status: WSL belum merespons, restart disarankan (3010).'; exit 3010 }\r\n" +
                "Write-Log 'WSL2 aktif & siap digunakan.'\r\n" +
                "exit 0\r\n";

            File.WriteAllText(psPath, script, Encoding.UTF8);

            try
            {
                var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + psPath + "\"",
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
                p.WaitForExit();
                if (File.Exists(logPath))
                {
                    foreach (string line in File.ReadAllLines(logPath))
                        if (!string.IsNullOrWhiteSpace(line)) log(line);
                }
                return p.ExitCode;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return 1223; // UAC cancelled
            }
            finally
            {
                try { if (File.Exists(psPath)) File.Delete(psPath); } catch { }
            }
        }

        private void RegisterShortcutsAndUninstall(string appDir)
        {
            string exePath = Path.Combine(appDir, "LiTer.exe");
            string uninstPath = Path.Combine(appDir, "LiTer-Uninstall.exe");
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string startPrograms = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string startDir = Path.Combine(startPrograms, "LiTer");
            Directory.CreateDirectory(startDir);

            string ps =
                "$sh = New-Object -ComObject WScript.Shell;" +
                "$s1 = $sh.CreateShortcut('" + Path.Combine(desktop, "LiTer.lnk").Replace("'", "''") + "');" +
                "$s1.TargetPath = '" + exePath.Replace("'", "''") + "';" +
                "$s1.WorkingDirectory = '" + appDir.Replace("'", "''") + "';" +
                "$s1.Description = 'LiTer — Linux Terminal & Docker Homelab';" +
                "$s1.Save();" +
                "$s2 = $sh.CreateShortcut('" + Path.Combine(startDir, "LiTer.lnk").Replace("'", "''") + "');" +
                "$s2.TargetPath = '" + exePath.Replace("'", "''") + "';" +
                "$s2.WorkingDirectory = '" + appDir.Replace("'", "''") + "';" +
                "$s2.Save();" +
                "$s3 = $sh.CreateShortcut('" + Path.Combine(startDir, "Uninstall LiTer.lnk").Replace("'", "''") + "');" +
                "$s3.TargetPath = '" + uninstPath.Replace("'", "''") + "';" +
                "$s3.Arguments = '--uninstall';" +
                "$s3.WorkingDirectory = '" + appDir.Replace("'", "''") + "';" +
                "$s3.Save();";

            SystemChecker.RunCapture("powershell.exe", "-NoProfile -Command \"" + ps.Replace("\"", "\\\"") + "\"");

            using (var key = Registry.CurrentUser.CreateSubKey(SetupProgram.UninstallRegPath))
            {
                if (key != null)
                {
                    key.SetValue("DisplayName", "LiTer — Linux Terminal & Docker");
                    key.SetValue("DisplayVersion", SetupProgram.AppVersion);
                    key.SetValue("Publisher", "LiTer Project");
                    key.SetValue("InstallLocation", appDir);
                    key.SetValue("DisplayIcon", exePath);
                    key.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall");
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }
        }

        private int RunStreamingProcess(string exePath, string args, Action<string> log)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(exePath),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var p = Process.Start(psi))
            {
                p.OutputDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log(e.Data); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        private void SavePendingResumeState(string appDir, string dataDir, bool wantDistro, bool wantShortcuts, bool wantAutostart)
        {
            string dir = Path.GetDirectoryName(SetupProgram.PendingStatePath);
            Directory.CreateDirectory(dir);
            string body =
                "AppDir=" + appDir + "\r\n" +
                "DataDir=" + dataDir + "\r\n" +
                "InstallDistro=" + (wantDistro ? "1" : "0") + "\r\n" +
                "CreateShortcuts=" + (wantShortcuts ? "1" : "0") + "\r\n" +
                "EnableAutostart=" + (wantAutostart ? "1" : "0") + "\r\n";
            File.WriteAllText(SetupProgram.PendingStatePath, body, Encoding.UTF8);
        }

        private void RegisterRunOnceResume(string exePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(SetupProgram.RunOnceRegPath))
                {
                    if (key != null)
                        key.SetValue(SetupProgram.RunOnceName, "\"" + exePath + "\" --resume");
                }
            }
            catch { }
        }

        private void ClearPendingResumeState()
        {
            try { if (File.Exists(SetupProgram.PendingStatePath)) File.Delete(SetupProgram.PendingStatePath); } catch { }
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(SetupProgram.RunOnceRegPath, true))
                {
                    if (key != null) key.DeleteValue(SetupProgram.RunOnceName, false);
                }
            }
            catch { }
        }

        private void SetProgress(int value, string title, string sub)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => SetProgress(value, title, sub)));
                return;
            }
            progressBar.Value = Math.Max(0, Math.Min(100, value));
            if (!string.IsNullOrEmpty(title)) lblProgressTitle.Text = title;
            if (sub != null) lblProgressSub.Text = sub;
        }

        private void AppendLog(string line)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => AppendLog(line)));
                return;
            }
            if (txtInstallLog.TextLength > 0) txtInstallLog.AppendText("\r\n");
            txtInstallLog.AppendText(line);
        }

        private bool BrowseFolder(TextBox target, string description)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = description;
                if (Directory.Exists(target.Text.Trim()))
                    dlg.SelectedPath = target.Text.Trim();
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    target.Text = dlg.SelectedPath;
                    return true;
                }
            }
            return false;
        }

        private static ModernButton MakeBtn(string text, Color bg, Color hover, Color fg, int w, int h)
        {
            return new ModernButton
            {
                Text = text,
                BaseColor = bg,
                HoverColor = hover,
                ForeColor = fg,
                Size = new Size(w, h),
                MinWidth = w
            };
        }
    }

    internal sealed class UninstallForm : Form
    {
        private CheckBox chkRemoveDistro;
        private ModernButton btnCancel;
        private ModernButton btnUninstall;
        private Label lblStatus;
        private string appDir;

        public UninstallForm()
        {
            appDir = ResolveInstalledAppDir();
            Text = "Uninstall LiTer";
            Size = new Size(520, 290);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9.5f);

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            HandleCreated += (s, e) => NativeUi.ApplyDarkTitleBar(Handle);
            Shown += (s, e) => NativeUi.ApplyDarkTitleBar(Handle);
        }

        private void BuildUi()
        {
            var card = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                TopAccentColor = Theme.AccentRed,
                Padding = new Padding(20, 18, 20, 18)
            };

            var lblTitle = new Label
            {
                Text = "Hapus Instalasi LiTer?",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                AutoSize = true,
                Location = new Point(22, 20)
            };

            var lblInfo = new Label
            {
                Text = "Folder Aplikasi : " + appDir + "\nShortcut Start Menu, Desktop, dan entri Apps & Features akan dihapus.",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9f),
                ForeColor = Theme.TextMuted,
                AutoSize = true,
                Location = new Point(22, 56)
            };

            chkRemoveDistro = new CheckBox
            {
                Text = "Hapus juga distro WSL2 'LiTer' & Autostart (folder containers\\ tetap aman)",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                Location = new Point(22, 108),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };

            lblStatus = new Label
            {
                Text = "",
                UseMnemonic = false,
                ForeColor = Theme.AccentAmber,
                Font = new Font("Segoe UI", 8.8f),
                AutoSize = true,
                Location = new Point(22, 146)
            };

            btnCancel = new ModernButton
            {
                Text = "Batal",
                BaseColor = Theme.BtnSurface,
                HoverColor = Theme.BgCardHover,
                ForeColor = Theme.TextPrimary,
                Size = new Size(100, 36),
                Location = new Point(256, 194)
            };
            btnCancel.Click += (s, e) => Close();

            btnUninstall = new ModernButton
            {
                Text = "🗑  Uninstall",
                BaseColor = Color.FromArgb(145, 36, 52),
                HoverColor = Color.FromArgb(175, 48, 66),
                BorderColor = Color.Transparent,
                ForeColor = Color.White,
                Size = new Size(124, 36),
                Location = new Point(366, 194)
            };
            btnUninstall.Click += async (s, e) => await RunUninstallAsync();

            card.Controls.AddRange(new Control[] { lblTitle, lblInfo, chkRemoveDistro, lblStatus, btnCancel, btnUninstall });
            Controls.Add(card);
        }

        private async Task RunUninstallAsync()
        {
            btnCancel.Enabled = false;
            btnUninstall.Enabled = false;
            lblStatus.Text = "Menghapus komponen LiTer...";

            bool removeDistro = chkRemoveDistro.Checked;
            await Task.Run(() =>
            {
                if (removeDistro)
                {
                    string exe = Path.Combine(appDir, "LiTer.exe");
                    if (File.Exists(exe))
                        SystemChecker.RunCapture(exe, "uninstall");
                }

                try
                {
                    string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "LiTer.lnk");
                    if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

                    string startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "LiTer");
                    if (Directory.Exists(startDir)) Directory.Delete(startDir, true);
                }
                catch { }

                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(SetupProgram.UninstallRegPath, false);
                }
                catch { }
            });

            // Clean up AppDir safely after exiting (in case this process runs inside AppDir)
            try
            {
                if (Directory.Exists(appDir))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + appDir + "\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                }
            }
            catch { }

            MessageBox.Show("LiTer berhasil di-uninstall. Folder containers\\ milikmu tetap aman.", "Uninstall Selesai", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }

        private static string ResolveInstalledAppDir()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(SetupProgram.UninstallRegPath))
                {
                    if (key != null)
                    {
                        object loc = key.GetValue("InstallLocation");
                        if (loc != null && !string.IsNullOrWhiteSpace(loc.ToString()))
                            return loc.ToString().TrimEnd('\\');
                    }
                }
            }
            catch { }
            return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        }
    }
}
