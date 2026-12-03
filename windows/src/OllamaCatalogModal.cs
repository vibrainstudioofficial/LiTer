// LiTer Windows — Live Ollama Model Browser & Tag Size Selector (Syncs from ollama.com)
// License: GNU GPLv3.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiTerWindows
{
    internal sealed class OllamaCatalogForm : Form
    {
        private TextBox txtSearch;
        private ComboBox cmbFilter;
        private CheckBox chkLocalOnly;
        private ModernButton btnSync;
        private Label lblSourceStatus;

        private DataGridView gridModels;
        private DataGridView gridTags;
        private TextBox txtDesc;
        private Label lblSelectedTag;
        private ModernButton btnPullSelected;

        private List<OllamaCatalogItem> catalog = new List<OllamaCatalogItem>();
        private HashSet<string> installedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool isLoadingTags;
        private string pendingModelSlug;

        public string SelectedModelTag { get; private set; }

        public OllamaCatalogForm()
        {
            Text = "Browse & Sync Model Ollama (Live Katalog)";
            Size = new Size(980, 650);
            MinimumSize = new Size(860, 560);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9.3f);
            DoubleBuffered = true;

            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            HandleCreated += (s, e) => NativeUi.ApplyDarkTitleBar(Handle);
            Shown += async (s, e) => await LoadCatalogAsync();
        }

        private void BuildUi()
        {
            // Top Search & Filter Bar
            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 86,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(18, 12, 18, 8)
            };
            topBar.Paint += (s, e) =>
            {
                using (var p = new Pen(Theme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };

            var row1 = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 36,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.BgSidebar
            };

            txtSearch = new TextBox
            {
                Width = 285,
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10f),
                Margin = new Padding(0, 2, 8, 0)
            };
            txtSearch.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await LoadCatalogAsync();
                }
            };

            cmbFilter = new ComboBox
            {
                Width = 175,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.3f),
                Margin = new Padding(0, 2, 8, 0)
            };
            cmbFilter.Items.AddRange(new object[] {
                "Populer (ollama.com)",
                "Terbaru (Newest)",
                "Coding (Coder)",
                "Tools Support",
                "Vision (Gambar)",
                "Thinking / Reasoning",
                "Embedding (RAG)"
            });
            cmbFilter.SelectedIndex = 0;
            cmbFilter.SelectedIndexChanged += async (s, e) => await LoadCatalogAsync();

            btnSync = new ModernButton
            {
                Text = "🔍 Cari / Sync",
                BaseColor = Theme.AccentGreenBg,
                HoverColor = Color.FromArgb(46, 160, 67),
                ForeColor = Color.White,
                BorderColor = Color.Transparent,
                Size = new Size(125, 30),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Margin = new Padding(0, 0, 10, 0)
            };
            btnSync.Click += async (s, e) => await LoadCatalogAsync();

            chkLocalOnly = new CheckBox
            {
                Text = "Sembunyikan Cloud (Lokal Saja)",
                UseMnemonic = false,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgSidebar,
                Checked = true,
                AutoSize = true,
                Margin = new Padding(4, 5, 0, 0),
                Cursor = Cursors.Hand
            };
            chkLocalOnly.CheckedChanged += async (s, e) => await LoadCatalogAsync();

            row1.Controls.AddRange(new Control[] { txtSearch, cmbFilter, btnSync, chkLocalOnly });

            lblSourceStatus = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                Text = "Menghubungkan ke katalog ollama.com...",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.5f),
                TextAlign = ContentAlignment.BottomLeft
            };

            topBar.Controls.Add(lblSourceStatus);
            topBar.Controls.Add(row1);

            // Bottom Action Bar
            var foot = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = Theme.BgSidebar,
                Padding = new Padding(18, 10, 18, 10)
            };
            foot.Paint += (s, e) =>
            {
                using (var p = new Pen(Theme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, 0, foot.Width, 0);
            };

            lblSelectedTag = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Pilih model di kiri, lalu pilih varian ukuran (GB) di kanan.",
                UseMnemonic = false,
                ForeColor = Theme.TextMuted,
                Font = new Font("Consolas", 9.3f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            var footBtns = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = Theme.BgSidebar
            };

            btnPullSelected = new ModernButton
            {
                Text = "⬇  Download Model Ini (Pull)",
                BaseColor = Theme.AccentGreenBg,
                HoverColor = Color.FromArgb(46, 160, 67),
                ForeColor = Color.White,
                BorderColor = Color.Transparent,
                Size = new Size(218, 34),
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                Enabled = false
            };
            btnPullSelected.Click += (s, e) => ConfirmSelection();

            var btnCancel = new ModernButton
            {
                Text = "Batal",
                BaseColor = Theme.BtnSurface,
                HoverColor = Theme.BgCardHover,
                ForeColor = Theme.TextMuted,
                BorderColor = Theme.BorderSubtle,
                Size = new Size(88, 34),
                Margin = new Padding(0, 0, 10, 0)
            };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            footBtns.Controls.AddRange(new Control[] { btnPullSelected, btnCancel });
            foot.Controls.Add(lblSelectedTag);
            foot.Controls.Add(footBtns);

            // Main Split 2-Column Area
            var mainHost = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.BgWindow,
                Padding = new Padding(16, 12, 16, 12)
            };
            mainHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
            mainHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));

            // Left Card: Models List + Description
            var leftCard = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Margin = new Padding(0, 0, 8, 0),
                Padding = new Padding(12, 10, 12, 10)
            };
            var lblL = new Label
            {
                Text = "1. PILIH MODEL (OLLAMA LIBRARY)",
                Dock = DockStyle.Top,
                Height = 22,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold)
            };

            txtDesc = new TextBox
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                Multiline = true,
                ReadOnly = true,
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextMuted,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 8.7f)
            };

            gridModels = MakeGrid();
            gridModels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "MODEL", FillWeight = 34 });
            gridModels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "UKURAN / PARAMS", FillWeight = 32 });
            gridModels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "FITUR", FillWeight = 20 });
            gridModels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PULLS", FillWeight = 18 });
            gridModels.SelectionChanged += async (s, e) => await OnModelSelectedAsync();

            leftCard.Controls.Add(gridModels);
            leftCard.Controls.Add(txtDesc);
            leftCard.Controls.Add(lblL);

            // Right Card: Tag Variants & File Sizes
            var rightCard = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                FillColor = Theme.BgCard,
                BorderColor = Theme.BorderSubtle,
                Margin = new Padding(8, 0, 0, 0),
                Padding = new Padding(12, 10, 12, 10)
            };
            var lblR = new Label
            {
                Text = "2. PILIH VARIAN TAG & UKURAN DOWNLOAD",
                Dock = DockStyle.Top,
                Height = 22,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold)
            };

            gridTags = MakeGrid();
            gridTags.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "TAG MODEL", FillWeight = 44 });
            gridTags.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SIZE", FillWeight = 20 });
            gridTags.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STATUS / HARDWARE", FillWeight = 36 });
            gridTags.SelectionChanged += (s, e) => UpdateSelectedTagLabel();
            gridTags.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) ConfirmSelection(); };

            rightCard.Controls.Add(gridTags);
            rightCard.Controls.Add(lblR);

            mainHost.Controls.Add(leftCard, 0, 0);
            mainHost.Controls.Add(rightCard, 1, 0);

            Controls.Add(mainHost);
            Controls.Add(foot);
            Controls.Add(topBar);
        }

        private DataGridView MakeGrid()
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
                RowTemplate = { Height = 32 }
            };
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(20, 22, 30),
                ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Padding = new Padding(6, 0, 6, 0)
            };
            g.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgInput,
                ForeColor = Theme.TextPrimary,
                Font = new Font("Consolas", 8.9f),
                SelectionBackColor = Color.FromArgb(36, 46, 66),
                SelectionForeColor = Color.White,
                Padding = new Padding(6, 0, 6, 0)
            };
            return g;
        }

        private string GetFilterKey()
        {
            switch (cmbFilter.SelectedIndex)
            {
                case 1: return "newest";
                case 2: return "coding";
                case 3: return "tools";
                case 4: return "vision";
                case 5: return "thinking";
                case 6: return "embedding";
                default: return "popular";
            }
        }

        private async Task LoadCatalogAsync()
        {
            btnSync.Enabled = false;
            lblSourceStatus.ForeColor = Theme.AccentAmber;
            lblSourceStatus.Text = "⏳ Sinkronisasi katalog dari ollama.com...";

            string q = txtSearch.Text;
            string fk = GetFilterKey();
            bool localOnly = chkLocalOnly.Checked;
            string srcInfo = "";

            try
            {
                installedNames = await Task.Run(() => OllamaEngine.GetInstalledModelNames());
                catalog = await Task.Run(() => OllamaEngine.FetchCatalog(q, fk, localOnly, out srcInfo));

                gridModels.Rows.Clear();
                foreach (var it in catalog)
                {
                    int idx = gridModels.Rows.Add(
                        it.Name,
                        string.IsNullOrEmpty(it.ParamsText) ? (it.IsCloud ? "cloud" : "default") : it.ParamsText,
                        string.IsNullOrEmpty(it.Capabilities) ? "—" : it.Capabilities,
                        string.IsNullOrEmpty(it.DownloadsText) ? it.UpdatedText : it.DownloadsText
                    );
                    gridModels.Rows[idx].Tag = it;
                    if (it.IsCloud)
                        gridModels.Rows[idx].Cells[1].Style.ForeColor = Theme.TextMuted;
                }

                lblSourceStatus.ForeColor = Theme.AccentGreen;
                lblSourceStatus.Text = "✓ " + srcInfo + " — Klik model di kiri untuk melihat pilihan tag & ukuran file.";
                if (gridModels.Rows.Count > 0)
                    gridModels.Rows[0].Selected = true;
                else
                {
                    gridTags.Rows.Clear();
                    txtDesc.Text = "Tidak ada model ditemukan untuk kata kunci tersebut.";
                }
            }
            catch (Exception ex)
            {
                lblSourceStatus.ForeColor = Theme.AccentRed;
                lblSourceStatus.Text = "⚠ Gagal sync katalog: " + ex.Message;
            }
            finally
            {
                btnSync.Enabled = true;
            }
        }

        private async Task OnModelSelectedAsync()
        {
            if (gridModels.SelectedRows.Count == 0) return;
            var it = gridModels.SelectedRows[0].Tag as OllamaCatalogItem;
            if (it == null) return;

            txtDesc.Text = string.IsNullOrEmpty(it.Description)
                ? it.Name + " (" + it.Capabilities + ")"
                : it.Description;

            pendingModelSlug = it.Name;
            if (isLoadingTags) return;

            isLoadingTags = true;
            try
            {
                while (!string.IsNullOrEmpty(pendingModelSlug))
                {
                    string slug = pendingModelSlug;
                    pendingModelSlug = null;

                    gridTags.Rows.Clear();
                    lblSelectedTag.ForeColor = Theme.AccentAmber;
                    lblSelectedTag.Text = "⏳ Mengambil daftar varian & ukuran '" + slug + "'...";
                    btnPullSelected.Enabled = false;

                    List<OllamaTagItem> tags;
                    try
                    {
                        tags = await Task.Run(() => OllamaEngine.FetchModelTags(slug, installedNames));
                    }
                    catch
                    {
                        tags = new List<OllamaTagItem>
                        {
                            new OllamaTagItem { FullName = slug + ":latest", SizeText = "—", IsInstalled = installedNames.Contains(slug + ":latest") }
                        };
                    }

                    // Skip rendering if user already clicked another model while awaiting
                    if (!string.IsNullOrEmpty(pendingModelSlug)) continue;

                    gridTags.Rows.Clear();
                    foreach (var t in tags)
                    {
                        string hwBadge;
                        Color badgeColor;
                        if (t.IsInstalled)
                        {
                            hwBadge = "✓ Sudah Terpasang";
                            badgeColor = Theme.AccentGreen;
                        }
                        else if (t.IsCloud)
                        {
                            hwBadge = "☁ Cloud / Remote";
                            badgeColor = Theme.TextMuted;
                        }
                        else if (t.SizeBytes > 0 && t.SizeBytes <= 4L * 1024 * 1024 * 1024)
                        {
                            hwBadge = "● Ringan (≤ 4 GB)";
                            badgeColor = Theme.AccentGreen;
                        }
                        else if (t.SizeBytes > 0 && t.SizeBytes <= 9L * 1024 * 1024 * 1024)
                        {
                            hwBadge = "◐ Sedang (4–9 GB)";
                            badgeColor = Theme.AccentBlue;
                        }
                        else if (t.SizeBytes > 9L * 1024 * 1024 * 1024)
                        {
                            hwBadge = "▲ Berat (> 9 GB)";
                            badgeColor = Theme.AccentAmber;
                        }
                        else
                        {
                            hwBadge = string.IsNullOrEmpty(t.ContextText) ? "Tersedia" : t.ContextText;
                            badgeColor = Theme.TextPrimary;
                        }

                        int r = gridTags.Rows.Add(t.FullName, t.SizeText, hwBadge);
                        gridTags.Rows[r].Tag = t;
                        gridTags.Rows[r].Cells[2].Style.ForeColor = badgeColor;
                    }

                    if (gridTags.Rows.Count > 0)
                        gridTags.Rows[0].Selected = true;
                    UpdateSelectedTagLabel();
                }
            }
            finally
            {
                isLoadingTags = false;
            }
        }

        private void UpdateSelectedTagLabel()
        {
            if (gridTags.SelectedRows.Count == 0)
            {
                btnPullSelected.Enabled = false;
                return;
            }
            var t = gridTags.SelectedRows[0].Tag as OllamaTagItem;
            if (t == null)
            {
                btnPullSelected.Enabled = false;
                return;
            }

            SelectedModelTag = t.FullName;
            lblSelectedTag.ForeColor = t.IsInstalled ? Theme.AccentGreen : Theme.TextPrimary;
            lblSelectedTag.Text = t.FullName + "  (" + t.SizeText + (string.IsNullOrEmpty(t.ContextText) ? "" : ", " + t.ContextText) + ")";
            btnPullSelected.Text = t.IsInstalled ? "↻  Update / Pull Ulang" : "⬇  Download Model Ini (Pull)";
            btnPullSelected.Enabled = true;
        }

        private void ConfirmSelection()
        {
            if (string.IsNullOrWhiteSpace(SelectedModelTag)) return;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
