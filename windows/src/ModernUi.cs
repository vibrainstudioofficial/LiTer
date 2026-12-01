// LiTer Windows — Modern Dark UI Primitives (DWM Dark Titlebar, Rounded Cards, Modern Buttons)
// License: GNU GPLv3

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiTerWindows
{
    internal static class Theme
    {
        public static readonly Color BgWindow     = Color.FromArgb(14, 15, 20);    // #0E0F14
        public static readonly Color BgSidebar    = Color.FromArgb(20, 22, 29);    // #14161D
        public static readonly Color BgCard       = Color.FromArgb(24, 26, 34);    // #181A22
        public static readonly Color BgCardHover  = Color.FromArgb(31, 34, 45);    // #1F222D
        public static readonly Color BgInput      = Color.FromArgb(13, 14, 19);    // #0D0E13
        public static readonly Color BorderSubtle = Color.FromArgb(40, 44, 58);    // #282C3A
        public static readonly Color TextPrimary  = Color.FromArgb(234, 237, 245); // #EAEDF5
        public static readonly Color TextMuted    = Color.FromArgb(138, 146, 168); // #8A92A8
        public static readonly Color AccentGreen  = Color.FromArgb(80, 250, 123);  // #50FA7B
        public static readonly Color AccentGreenBg= Color.FromArgb(34, 134, 58);   // #22863A
        public static readonly Color AccentBlue   = Color.FromArgb(122, 162, 247); // #7AA2F7
        public static readonly Color AccentPurple = Color.FromArgb(187, 154, 247); // #BB9AF7
        public static readonly Color AccentAmber  = Color.FromArgb(224, 175, 104); // #E0AF68
        public static readonly Color AccentRed    = Color.FromArgb(247, 118, 142); // #F7768E
        public static readonly Color BtnSurface   = Color.FromArgb(34, 37, 49);    // #222531
    }

    internal static class NativeUi
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        public static void EnableHighDpi()
        {
            try { SetProcessDPIAware(); } catch { }
        }

        public static void ApplyDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int useDark = 1;
                // Windows 11 & Windows 10 20H1+ (DWMWA_USE_IMMERSIVE_DARK_MODE = 20)
                if (DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int)) != 0)
                {
                    // Fallback for older Windows 10 1903/1909
                    DwmSetWindowAttribute(hwnd, 19, ref useDark, sizeof(int));
                }
            }
            catch { }
        }

        public static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class RoundedPanel : Panel
    {
        public int CornerRadius { get; set; }
        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }
        public Color TopAccentColor { get; set; }

        public RoundedPanel()
        {
            CornerRadius = 10;
            FillColor = Theme.BgCard;
            BorderColor = Theme.BorderSubtle;
            TopAccentColor = Color.Transparent;
            BackColor = Color.Transparent;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = NativeUi.CreateRoundedRect(rect, CornerRadius))
            using (var fill = new SolidBrush(FillColor))
            using (var pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(fill, path);

                if (TopAccentColor != Color.Transparent)
                {
                    e.Graphics.SetClip(path);
                    using (var accent = new SolidBrush(TopAccentColor))
                    {
                        e.Graphics.FillRectangle(accent, 0, 0, Width, 3);
                    }
                    e.Graphics.ResetClip();
                }

                e.Graphics.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    internal sealed class ModernButton : Control
    {
        private bool hovering;
        private bool pressing;

        public int CornerRadius { get; set; }
        public Color BaseColor { get; set; }
        public Color HoverColor { get; set; }
        public Color BorderColor { get; set; }
        public bool IsNavActive { get; set; }
        public ContentAlignment TextAlign { get; set; }
        public int MinWidth { get; set; }

        public ModernButton()
        {
            CornerRadius = 8;
            BaseColor = Theme.BtnSurface;
            HoverColor = Theme.BgCardHover;
            BorderColor = Theme.BorderSubtle;
            ForeColor = Theme.TextPrimary;
            TextAlign = ContentAlignment.MiddleCenter;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void FitText(int horizontalPadding = 24)
        {
            Size sz = TextRenderer.MeasureText(Text ?? "", Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPrefix);
            int targetW = sz.Width + horizontalPadding;
            if (targetW < MinWidth) targetW = MinWidth;
            if (targetW > Width) Width = targetW;
        }

        protected override void OnMouseEnter(EventArgs e) { hovering = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovering = false; pressing = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressing = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressing = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);

            Color bg = !Enabled
                ? Color.FromArgb(26, 28, 36)
                : (IsNavActive ? Theme.BgCardHover : (pressing ? Blend(HoverColor, Color.Black, 0.12f) : (hovering ? HoverColor : BaseColor)));

            Color fg = !Enabled ? Color.FromArgb(88, 94, 112) : ForeColor;

            using (var path = NativeUi.CreateRoundedRect(rect, CornerRadius))
            using (var fill = new SolidBrush(bg))
            using (var pen = new Pen(IsNavActive ? Theme.AccentGreen : BorderColor, 1f))
            {
                e.Graphics.FillPath(fill, path);
                if (BorderColor != Color.Transparent || IsNavActive)
                    e.Graphics.DrawPath(pen, path);

                if (IsNavActive)
                {
                    e.Graphics.SetClip(path);
                    using (var bar = new SolidBrush(Theme.AccentGreen))
                        e.Graphics.FillRectangle(bar, 0, 5, 3, Height - 10);
                    e.Graphics.ResetClip();
                }
            }

            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (TextAlign == ContentAlignment.MiddleLeft)
                flags |= TextFormatFlags.Left;
            else
                flags |= TextFormatFlags.HorizontalCenter;

            var textRect = TextAlign == ContentAlignment.MiddleLeft
                ? new Rectangle(14, 0, Width - 20, Height)
                : new Rectangle(6, 0, Width - 12, Height);

            TextRenderer.DrawText(e.Graphics, Text, Font, textRect, fg, flags);
        }

        private static Color Blend(Color a, Color b, float amount)
        {
            int r = (int)(a.R + (b.R - a.R) * amount);
            int g = (int)(a.G + (b.G - a.G) * amount);
            int bl = (int)(a.B + (b.B - a.B) * amount);
            return Color.FromArgb(r, g, bl);
        }
    }
}
