// LiTer Windows — Startup System & WSL2 Detection Modal
// Detects other running LiTer instances, orphaned/other LiTer WSL distros (Delete or Acquire), and Docker Desktop.
// License: GNU GPLv3

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiTerWindows
{
    internal sealed class WslDistroEntry
    {
        public string Name;
        public string BasePath;
        public string InstanceId;
        public string Mode;
        public bool IsLiTerManaged;
        public bool IsCurrentFolder;
        public bool IsRunning;
        public bool VhdxExists;
        public string VhdxSizeText = "—";
    }

    internal sealed class OtherLiTerProcess
    {
        public int Pid;
        public string ExePath;
    }

    internal sealed class SystemWslScanResult
    {
        public List<OtherLiTerProcess> OtherProcesses = new List<OtherLiTerProcess>();
        public List<WslDistroEntry> OtherLiTerDistros = new List<WslDistroEntry>();
        public bool DockerDesktopRunning;

        public bool HasFindings
        {
            get { return OtherProcesses.Count > 0 || OtherLiTerDistros.Count > 0 || DockerDesktopRunning; }
        }
    }

    internal sealed class WslDetectionModalForm : Form
    {
        private readonly Action<string> logCallback;
        private SystemWslScanResult scan;

        private RoundedPanel pnlAlerts;
        private Label lblAlertText;
        private ModernButton btnStopOtherProc;
        private ModernButton btnStopDockerDesktop;

        private DataGridView gridDistros;
        private ModernButton btnAcquire;
        private ModernButton btnDeleteWsl;
        private ModernButton btnCleanAllJunk;
        private Label lblStatus;
        private ModernButton btnContinue;
        private bool busy;

        public bool ChangedAny { get; private set; }

        public WslDetectionModalForm(SystemWslScanResult initialScan, Action<string> log)
        {
            scan = initialScan ?? new SystemWslScanResult();
            logCallback = log;

            Text = "Deteksi Lingkungan WSL2 & LiTer";
            Size = new Size(820, 520);
            MinimumSize = new Size(720, 440);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9.3f);
            DoubleBuffered = true;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            RenderScan();
            HandleCreated += (s, e) => NativeUi.ApplyDarkTitleBar(Handle);
        }

        private void BuildUi()
        {
            var head = new Panel
            {
                Dock = DockStyle.Top,
                Height = 66,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(20, 12, 20, 10)
            };
            head.Paint += (s, e) =>
            {
                using (var p = new Pen(Theme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, head.Height - 1, head.Width, head.Height - 1);
            };
            var lblH = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Text = "🔍  Terdeteksi Instalasi LiTer / WSL2 Lain di Sistem",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                ForeColor = Theme.AccentAmber
            };
            var lblSub = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Folder project/containers milikmu selalu aman dan tidak pernah dihapus saat membersihkan atau mengakuisisi WSL.",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8.6f),
                ForeColor = Theme.TextMuted
            };
            head.Controls.Add(lblSub);
            head.Controls.Add(lblH);

            var foot = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(20, 10, 20, 10)
            };
            foot.Paint += (s, e) =>
            {
                using (var p = new Pen(Theme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, 0, foot.Width, 0);
            };
            lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Pilih aksi pada daftar di atas atau lanjutkan ke Dashboard.",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.7f),
                TextAlign = ContentAlignment.MiddleLeft
            };
            btnContinue = MakeBtn("✓  Lanjutkan ke Dashboard", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 210, 34);
            btnContinue.Dock = DockStyle.Right;
            btnContinue.Font = new Font("Segoe UI", 9.2f, FontStyle.Bold);
            btnContinue.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            foot.Controls.Add(lblStatus);
            foot.Controls.Add(btnContinue);

            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgWindow,
                Padding = new Padding(20, 12, 20, 12)
            };

            // Optional alert panel for other running LiTer process or Docker Desktop
            pnlAlerts = new RoundedPanel
            {
                Dock = DockStyle.Top,
                Height = 86,
                FillColor = Color.FromArgb(36, 30, 22),
                BorderColor = Theme.AccentAmber,
                Padding = new Padding(14, 10, 14, 10),
                Visible = false
            };
            lblAlertText = new Label
            {
                Dock = DockStyle.Fill,
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Segoe UI", 8.8f)
            };
            var alertBtnFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 32,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.FromArgb(36, 30, 22)
            };
            btnStopOtherProc = MakeBtn("⏹ Tutup LiTer Lain", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentAmber, 155, 28);
            btnStopOtherProc.Margin = new Padding(0, 2, 8, 0);
            btnStopOtherProc.Visible = false;
            btnStopOtherProc.Click += async (s, e) => await OnKillOtherProcessesAsync();

            btnStopDockerDesktop = MakeBtn("⏹ Stop Docker Desktop", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentAmber, 175, 28);
            btnStopDockerDesktop.Margin = new Padding(0, 2, 8, 0);
            btnStopDockerDesktop.Visible = false;
            btnStopDockerDesktop.Click += async (s, e) => await OnStopDockerDesktopAsync();

            alertBtnFlow.Controls.AddRange(new Control[] { btnStopOtherProc, btnStopDockerDesktop });
            pnlAlerts.Controls.Add(lblAlertText);
            pnlAlerts.Controls.Add(alertBtnFlow);

            var spacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Theme.BgWindow };

            var cardDistros = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Padding = new Padding(14, 10, 14, 12)
            };

            var lblListTitle = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                Text = "DISTRO WSL2 MILIK LITER LAIN / REGISTRASI SAMPAH (JUNK)",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold)
            };

            var actionBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgCard,
                Padding = new Padding(0, 6, 0, 0)
            };

            btnAcquire = MakeBtn("🔄 Akuisisi ke Folder Ini", Theme.AccentGreenBg, Color.FromArgb(46, 160, 67), Color.White, 185, 32);
            btnAcquire.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            btnAcquire.Margin = new Padding(0, 0, 8, 0);
            btnAcquire.Click += async (s, e) => await OnAcquireSelectedAsync();

            btnDeleteWsl = MakeBtn("🗑 Hapus WSL Terpilih", Color.FromArgb(58, 26, 34), Color.FromArgb(84, 34, 46), Theme.AccentRed, 168, 32);
            btnDeleteWsl.Margin = new Padding(0, 0, 8, 0);
            btnDeleteWsl.Click += async (s, e) => await OnDeleteSelectedAsync();

            btnCleanAllJunk = MakeBtn("🧹 Bersihkan Semua Junk", Theme.BtnSurface, Theme.BgCardHover, Theme.AccentAmber, 178, 32);
            btnCleanAllJunk.Click += async (s, e) => await OnCleanAllJunkAsync();

            actionBar.Controls.AddRange(new Control[] { btnAcquire, btnDeleteWsl, btnCleanAllJunk });

            gridDistros = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Theme.BgInput,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(30, 33, 44),
                EnableHeadersVisualStyles = false,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                ColumnHeadersHeight = 30,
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
            gridDistros.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(20, 22, 30),
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Padding = new Padding(6, 0, 6, 0)
            };
            gridDistros.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Consolas", 8.7f),
                SelectionBackColor = Color.FromArgb(36, 46, 66),
                SelectionForeColor = Color.White,
                Padding = new Padding(6, 0, 6, 0)
            };
            gridDistros.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DISTRO", FillWeight = 20 });
            gridDistros.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "LOKASI FOLDER LAMA", FillWeight = 44 });
            gridDistros.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STATUS", FillWeight = 24 });
            gridDistros.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "VHDX", FillWeight = 12 });
            gridDistros.SelectionChanged += (s, e) => UpdateButtons();

            cardDistros.Controls.Add(gridDistros);
            cardDistros.Controls.Add(actionBar);
            cardDistros.Controls.Add(lblListTitle);

            body.Controls.Add(cardDistros);
            body.Controls.Add(spacer);
            body.Controls.Add(pnlAlerts);

            Controls.Add(body);
            Controls.Add(foot);
            Controls.Add(head);
        }

        private void RenderScan()
        {
            var alerts = new List<string>();
            if (scan.OtherProcesses.Count > 0)
            {
                alerts.Add("• Terdeteksi " + scan.OtherProcesses.Count + " proses LiTer lain sedang aktif/minimize: " + scan.OtherProcesses[0].ExePath);
            }
            if (scan.DockerDesktopRunning)
            {
                alerts.Add("• Terdeteksi Docker Desktop sedang aktif (bisa memakan RAM dobel & bentrok port dengan LiTer).");
            }
            pnlAlerts.Visible = alerts.Count > 0;
            lblAlertText.Text = string.Join(Environment.NewLine, alerts.ToArray());
            btnStopOtherProc.Visible = scan.OtherProcesses.Count > 0;
            btnStopDockerDesktop.Visible = scan.DockerDesktopRunning;

            gridDistros.Rows.Clear();
            int junkCount = 0;
            foreach (var d in scan.OtherLiTerDistros)
            {
                string st;
                Color c;
                if (!d.VhdxExists)
                {
                    st = "⚠ Junk (Folder hilang)";
                    c = Theme.AccentRed;
                    junkCount++;
                }
                else if (d.IsRunning)
                {
                    st = "● Aktif (Running)";
                    c = Theme.AccentGreen;
                }
                else
                {
                    st = "○ Standby (Stopped)";
                    c = Theme.AccentAmber;
                }

                int idx = gridDistros.Rows.Add(d.Name, string.IsNullOrEmpty(d.BasePath) ? "(tidak diketahui)" : d.BasePath, st, d.VhdxSizeText);
                gridDistros.Rows[idx].Tag = d;
                gridDistros.Rows[idx].Cells[2].Style.ForeColor = c;
            }
            btnCleanAllJunk.Visible = junkCount > 0;
            if (gridDistros.Rows.Count > 0) gridDistros.Rows[0].Selected = true;
            UpdateButtons();
        }

        private WslDistroEntry GetSelectedDistro()
        {
            if (gridDistros.SelectedRows.Count == 0) return null;
            return gridDistros.SelectedRows[0].Tag as WslDistroEntry;
        }

        private void UpdateButtons()
        {
            var d = GetSelectedDistro();
            btnAcquire.Enabled = !busy && d != null && d.VhdxExists;
            btnDeleteWsl.Enabled = !busy && d != null;
            btnCleanAllJunk.Enabled = !busy;
            btnStopOtherProc.Enabled = !busy;
            btnStopDockerDesktop.Enabled = !busy;
            btnContinue.Enabled = !busy;
        }

        private void SetBusy(bool state, string message)
        {
            busy = state;
            if (!string.IsNullOrEmpty(message)) lblStatus.Text = message;
            UpdateButtons();
            Cursor = state ? Cursors.WaitCursor : Cursors.Default;
        }

        private async Task RescanAsync(string doneMsg)
        {
            scan = await Task.Run(() => LiTerEngine.ScanSystemWslState());
            RenderScan();
            lblStatus.ForeColor = Theme.AccentGreen;
            lblStatus.Text = doneMsg;
        }

        private async Task OnKillOtherProcessesAsync()
        {
            SetBusy(true, "Menutup proses LiTer lain...");
            try
            {
                await Task.Run(() =>
                {
                    foreach (var p in scan.OtherProcesses)
                    {
                        try
                        {
                            using (var proc = Process.GetProcessById(p.Pid))
                                proc.Kill();
                        }
                        catch { }
                    }
                });
                ChangedAny = true;
                await RescanAsync("✓ Proses LiTer lain telah ditutup.");
            }
            finally { SetBusy(false, null); }
        }

        private async Task OnStopDockerDesktopAsync()
        {
            SetBusy(true, "Menghentikan Docker Desktop...");
            try
            {
                await Task.Run(() => LiTerEngine.StopDockerDesktop(logCallback));
                ChangedAny = true;
                await RescanAsync("✓ Docker Desktop telah dihentikan.");
            }
            finally { SetBusy(false, null); }
        }

        private async Task OnAcquireSelectedAsync()
        {
            var d = GetSelectedDistro();
            if (d == null || !d.VhdxExists) return;

            var ans = MessageBox.Show(
                "Akuisisi distro WSL '" + d.Name + "' dari:\n" + d.BasePath + "\n\n" +
                "File ext4.vhdx akan dipindahkan ke folder LiTer ini (" + Program.WslDir + ") sehingga seluruh image & volume Docker lama ikut terbawa.\n" +
                "Folder containers\\ lama tetap aman dan tidak dihapus. Lanjutkan?",
                "Konfirmasi Akuisisi WSL",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (ans != DialogResult.Yes) return;

            SetBusy(true, "⏳ Mengakuisisi '" + d.Name + "' ke " + Program.WslDir + " ...");
            try
            {
                string err = await Task.Run(() => LiTerEngine.AcquireOtherDistro(d, logCallback));
                if (!string.IsNullOrEmpty(err))
                {
                    lblStatus.ForeColor = Theme.AccentRed;
                    lblStatus.Text = "⚠ " + err;
                    MessageBox.Show(err, "Akuisisi Gagal", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    ChangedAny = true;
                    await RescanAsync("✓ Distro '" + d.Name + "' berhasil diakuisisi ke folder LiTer ini!");
                }
            }
            finally { SetBusy(false, null); }
        }

        private async Task OnDeleteSelectedAsync()
        {
            var d = GetSelectedDistro();
            if (d == null) return;

            string msg = d.VhdxExists
                ? "Hapus (unregister) distro WSL2 '" + d.Name + "' (" + d.VhdxSizeText + ") di:\n" + d.BasePath + " ?\n\nFolder project/containers\\ milikmu TIDAK akan dihapus."
                : "Bersihkan registrasi sampah WSL2 '" + d.Name + "' (path lama: " + d.BasePath + ")?";
            if (MessageBox.Show(msg, "Hapus WSL LiTer Lama", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            SetBusy(true, "Menghapus distro WSL '" + d.Name + "'...");
            try
            {
                await Task.Run(() => LiTerEngine.RemoveOtherDistro(d, logCallback));
                ChangedAny = true;
                await RescanAsync("✓ Distro WSL '" + d.Name + "' telah dibersihkan.");
            }
            finally { SetBusy(false, null); }
        }

        private async Task OnCleanAllJunkAsync()
        {
            SetBusy(true, "Membersihkan semua registrasi WSL sampah...");
            try
            {
                await Task.Run(() =>
                {
                    foreach (var d in scan.OtherLiTerDistros)
                    {
                        if (!d.VhdxExists) LiTerEngine.RemoveOtherDistro(d, logCallback);
                    }
                });
                ChangedAny = true;
                await RescanAsync("✓ Semua registrasi WSL sampah telah dibersihkan.");
            }
            finally { SetBusy(false, null); }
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
            b.FitText(24);
            return b;
        }
    }
}
