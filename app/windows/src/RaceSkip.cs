using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 賽跑的「跳過」按鈕（使用者 2026-12-08）：開跑後她頭上不放遊戲卡片，跳過改成終點那裡的一顆小按鈕。
    /// 不搶焦點、不進工作列；按了就跳到終點、按鈕收起來。位置、大小用實體像素（跟跑道一樣）
    /// </summary>
    sealed class RaceSkipButton : Forms.Form
    {
        static readonly Color Bg = Color.FromArgb(43, 47, 74), BgHover = Color.FromArgb(62, 67, 104);
        static readonly Color Gold = Color.FromArgb(241, 213, 138);
        const string Label = "跳過 »";
        readonly float dpi;
        bool hover;
        public event Action Clicked;

        public RaceSkipButton(double dpi)
        {
            this.dpi = (float)dpi;
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = Forms.FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Bg;
            Cursor = Forms.Cursors.Hand;
            Font = new Font("Microsoft JhengHei UI", 13 * this.dpi, FontStyle.Bold, GraphicsUnit.Pixel);
            Size = new Size((int)Math.Round(78 * dpi), (int)Math.Round(30 * dpi));
            var path = Round(new RectangleF(0, 0, Width, Height), 10 * this.dpi);
            Region = new Region(path);
            path.Dispose();
            MouseEnter += (_, __) => { hover = true; Invalidate(); };
            MouseLeave += (_, __) => { hover = false; Invalidate(); };
            MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Clicked?.Invoke(); };
        }

        protected override bool ShowWithoutActivation => true;
        protected override Forms.CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x8;   // WS_EX_NOACTIVATE、WS_EX_TOOLWINDOW、WS_EX_TOPMOST
                return cp;
            }
        }

        protected override void OnPaint(Forms.PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(hover ? BgHover : Bg);
            var w = 1.5f * dpi;
            using (var pen = new Pen(Gold, w))
            using (var path = Round(new RectangleF(w / 2, w / 2, Width - w - 1, Height - w - 1), 9 * dpi))
                g.DrawPath(pen, path);
            Forms.TextRenderer.DrawText(g, Label, Font, ClientRectangle, Gold,
                Forms.TextFormatFlags.HorizontalCenter | Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.NoPadding);
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            var d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>放到螢幕上（實體像素）並顯示</summary>
        public void ShowAt(int x, int y)
        {
            Show();
            Native.MoveTo(Handle, x, y);
            Native.BringToTop(Handle);
        }
    }
}
