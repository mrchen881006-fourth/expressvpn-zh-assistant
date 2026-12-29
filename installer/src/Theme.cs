using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace HanhuaInstaller
{
    /// <summary>Palette, fonts and small GDI+ helpers shared by the UI.</summary>
    internal static class Theme
    {
        public static readonly Color Accent = Color.FromArgb(190, 38, 45);
        public static readonly Color AccentDark = Color.FromArgb(150, 26, 32);
        public static readonly Color AccentSoft = Color.FromArgb(253, 240, 240);
        public static readonly Color PageBg = Color.FromArgb(244, 246, 249);
        public static readonly Color CardBorder = Color.FromArgb(226, 231, 238);
        public static readonly Color Text = Color.FromArgb(27, 34, 43);
        public static readonly Color Muted = Color.FromArgb(101, 112, 128);
        public static readonly Color Success = Color.FromArgb(22, 128, 72);
        public static readonly Color Warning = Color.FromArgb(163, 102, 8);
        public static readonly Color Danger = Color.FromArgb(190, 38, 45);
        public static readonly Color InputBg = Color.FromArgb(250, 251, 253);

        private static string _uiFamily;
        private static string _monoFamily;

        private static string UiFamily()
        {
            if (_uiFamily != null) return _uiFamily;
            string[] candidates = new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI" };
            foreach (string name in candidates)
            {
                try
                {
                    using (FontFamily ff = new FontFamily(name)) { _uiFamily = name; return name; }
                }
                catch { }
            }
            _uiFamily = SystemFonts.MessageBoxFont.FontFamily.Name;
            return _uiFamily;
        }

        public static Font UiFont(float size, FontStyle style)
        {
            // Sizes are specified like points at 96 DPI, but created as PIXEL fonts so the
            // pixel layout stays identical regardless of display scaling (125% / 150%):
            // otherwise fonts grow with DPI while the fixed layout does not, causing overlaps.
            return new Font(UiFamily(), size * 96f / 72f, style, GraphicsUnit.Pixel);
        }

        public static Font UiFont(float size)
        {
            return UiFont(size, FontStyle.Regular);
        }

        public static Font MonoFont(float size)
        {
            return MonoFont(size, FontStyle.Regular);
        }

        public static Font MonoFont(float size, FontStyle style)
        {
            if (_monoFamily == null)
            {
                string[] candidates = new string[] { "Consolas", "Cascadia Mono", "Courier New" };
                foreach (string name in candidates)
                {
                    try { using (FontFamily ff = new FontFamily(name)) { _monoFamily = name; break; } }
                    catch { }
                }
                if (_monoFamily == null) _monoFamily = UiFamily();
            }
            return new Font(_monoFamily, size * 96f / 72f, style, GraphicsUnit.Pixel);
        }

        public static GraphicsPath RoundedPath(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0f || rect.Width <= 0f || rect.Height <= 0f)
            {
                path.AddRectangle(rect);
                return path;
            }
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    internal enum ButtonKind { Primary, Secondary }

    /// <summary>Owner-drawn rounded button matching the helper's visual language.</summary>
    internal sealed class RoundedButton : Button
    {
        private ButtonKind _kind = ButtonKind.Secondary;
        private bool _hover;
        private bool _down;

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = Theme.UiFont(10.5f, FontStyle.Bold);
            TabStop = true;
            UseVisualStyleBackColor = false;
        }

        public ButtonKind Kind
        {
            get { return _kind; }
            set { _kind = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.PageBg);

            Color fill;
            Color border;
            Color text;
            if (_kind == ButtonKind.Primary)
            {
                if (!Enabled) fill = Color.FromArgb(212, 164, 168);
                else if (_down) fill = Theme.AccentDark;
                else if (_hover) fill = Color.FromArgb(166, 30, 37);
                else fill = Theme.Accent;
                border = Color.Empty;
                text = Color.White;
            }
            else
            {
                if (!Enabled) fill = Color.FromArgb(247, 248, 250);
                else if (_down) fill = Color.FromArgb(232, 236, 242);
                else if (_hover) fill = Color.FromArgb(243, 245, 248);
                else fill = Color.White;
                border = !Enabled ? Color.FromArgb(228, 232, 238) : Color.FromArgb(205, 213, 224);
                text = !Enabled ? Color.FromArgb(165, 173, 184) : Theme.Text;
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundedPath(rect, Math.Min(8f, Height / 2f)))
            {
                using (SolidBrush brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (border != Color.Empty)
                {
                    using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, path);
                }
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height - 1), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues)
            {
                ControlPaint.DrawFocusRectangle(g, new Rectangle(4, 4, Width - 9, Height - 9), text, fill);
            }
        }
    }

    /// <summary>Rounded white card on the light page background.</summary>
    internal sealed class CardPanel : Panel
    {
        public int CornerRadius = 10;
        public Color BorderColor = Theme.CardBorder;

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color bg = Parent != null ? Parent.BackColor : Theme.PageBg;
            using (SolidBrush brush = new SolidBrush(bg)) e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundedPath(rect, CornerRadius))
            using (SolidBrush brush = new SolidBrush(Color.White))
            using (Pen pen = new Pen(BorderColor, 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    /// <summary>TabControl that paints its strip with the page background (used with OwnerDrawFixed).</summary>
    internal sealed class FlatTabControl : TabControl
    {
        public FlatTabControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(BackColor)) e.Graphics.FillRectangle(brush, ClientRectangle);
        }
    }

    /// <summary>Red gradient header with logo, product name, tagline and version.</summary>
    internal sealed class BannerPanel : Panel
    {
        private Image _logo;

        public BannerPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Top;
            Height = 82;
            _logo = ResourceStore.LoadImage(ResourceStore.LogoResource);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Everything is painted in OnPaint.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = ClientRectangle;
            using (LinearGradientBrush brush = new LinearGradientBrush(rect, Color.FromArgb(150, 24, 31), Color.FromArgb(222, 67, 72), 18f))
            {
                g.FillRectangle(brush, rect);
            }
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
            {
                g.FillEllipse(soft, Width - 250, -110, 320, 320);
                g.FillEllipse(soft, Width - 400, 34, 150, 150);
            }
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(36, 0, 0, 0)))
            {
                g.FillRectangle(shade, 0, Height - 3, Width, 3);
            }
            if (_logo != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_logo, new Rectangle(24, (Height - 52) / 2, 52, 52));
            }
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (Font titleFont = Theme.UiFont(18.5f, FontStyle.Bold))
            using (Font subFont = Theme.UiFont(9.5f))
            using (Font smallFont = Theme.UiFont(8.5f))
            {
                TextRenderer.DrawText(g, AppInfo.ProductName, titleFont, new Point(90, 11), Color.White, TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, AppInfo.Tagline, subFont, new Point(92, 45), Color.FromArgb(255, 240, 240, 240), TextFormatFlags.NoPrefix);
                string right = "v" + AppInfo.Version + " · 非官方开源工具";
                Size size = TextRenderer.MeasureText(g, right, smallFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, right, smallFont, new Point(Width - 24 - size.Width, 32), Color.FromArgb(245, 255, 255, 255), TextFormatFlags.NoPrefix);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _logo != null)
            {
                _logo.Dispose();
                _logo = null;
            }
            base.Dispose(disposing);
        }
    }
}
