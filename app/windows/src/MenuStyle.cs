using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 右鍵選單的樣子（DeskPet-Lite UI 改版 3）：圓角、跟著角色的顏色（UiTheme；設成「原本」時用原本的暖色）、
    /// 滑過時淡淡的主題色圓角底、打勾是主題色小圓點、正黑體、最上層的項目有小圖示（Windows 內建的 Segoe MDL2 圖示字型畫的，不用另外的圖檔）。
    /// 跟著 Windows 的淺色／深色（應用程式模式）。主桌寵、托盤、同伴、器材、球的選單都用這一份：顯示前呼叫 Apply。
    /// </summary>
    static class MenuStyle
    {
        const string ClassicAccent = "#c8792f";

        sealed class Palette
        {
            public Color Bg, Border, Hover, Ink, Muted, Accent, AccentInk, Sep;
            public Color Icon => Color.FromArgb((Ink.R * 2 + Accent.R) / 3, (Ink.G * 2 + Accent.G) / 3, (Ink.B * 2 + Accent.B) / 3);   // 圖示：字的顏色帶一點主題色
        }

        /// <summary>選單顯示之前呼叫（Lang.Apply 之前，圖示是照繁體字找的）。accent：#rrggbb，null = 原本的暖色</summary>
        public static void Apply(Forms.ToolStrip menu, string accent)
        {
            var p = PaletteFor(accent);
            var scale = Native.MonitorScale(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds);
            var icon = (int)Math.Round(16 * scale);
            Style(menu, p, scale, icon, top: true);
        }

        static void Style(Forms.ToolStrip strip, Palette p, double scale, int icon, bool top)
        {
            strip.Renderer = new Renderer(p);
            strip.Font = new Font(Lang.Simplified ? "Microsoft YaHei UI" : "Microsoft JhengHei UI", 9.75f);
            strip.ImageScalingSize = new Size(icon, icon);
            strip.Padding = new Forms.Padding(0, (int)(4 * scale), 0, (int)(4 * scale));
            if (strip is Forms.ToolStripDropDown dd)
            {
                dd.DropShadowEnabled = true;
                dd.Opened -= Rounded; dd.Opened += Rounded;
            }
            foreach (Forms.ToolStripItem it in strip.Items)
            {
                if (it is Forms.ToolStripSeparator) continue;
                it.Padding = new Forms.Padding((int)(2 * scale), (int)(3 * scale), (int)(2 * scale), (int)(3 * scale));
                if (top && it.Image == null && Glyph(it.Text) is char g) it.Image = GlyphImage(g, icon, p.Icon);
                if (it is Forms.ToolStripDropDownItem d && d.DropDownItems.Count > 0)
                {
                    d.DropDown.ImageScalingSize = new Size(icon, icon);
                    d.DropDownOpening -= Cascade; d.DropDownOpening += Cascade;
                    Style(d.DropDown, p, scale, icon, top: false);
                }
            }
        }

        /// <summary>
        /// 子選單往哪邊開（使用者 2026-12-09：第三層很難選）：上一層已經往左開了（右邊沒地方），這一層也往左開，
        /// 不然 Windows 會把它開回右邊、蓋在第一層上面，滑鼠移過去的路上碰到第一層，子選單就全收起來了。
        /// 左邊真的放不下才往右。最上層照 Windows 預設（右邊有地方就往右）
        /// </summary>
        static void Cascade(object sender, EventArgs e)
        {
            if (!(sender is Forms.ToolStripDropDownItem it) || !(it.Owner is Forms.ToolStripDropDown owner)) return;
            var parent = owner.OwnerItem?.Owner;
            if (parent == null) return;   // 第一層：Windows 預設
            var leftward = owner.Bounds.Left < parent.Bounds.Left;
            var screen = Forms.Screen.FromRectangle(owner.Bounds).WorkingArea;
            var w = it.DropDown.PreferredSize.Width;
            if (leftward && owner.Bounds.Left - w >= screen.Left) it.DropDownDirection = Forms.ToolStripDropDownDirection.Left;
            else if (!leftward && owner.Bounds.Right + w <= screen.Right) it.DropDownDirection = Forms.ToolStripDropDownDirection.Right;
            else it.DropDownDirection = leftward ? Forms.ToolStripDropDownDirection.Right : Forms.ToolStripDropDownDirection.Left;
        }

        // ---------------- 配色 ----------------

        static bool DarkApps()
        {
            try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0; }
            catch { return false; }
        }

        static Palette PaletteFor(string accent)
        {
            var dark = DarkApps();
            if (accent == null)
            {
                // 原本的暖色（和設置頁原本的配色一樣）
                return dark
                    ? new Palette { Bg = Hex("#2a2522"), Border = Hex("#3d3631"), Hover = Hex("#3a302a"), Ink = Hex("#efe6dd"), Muted = Hex("#a8998d"), Accent = Hex("#e09a52"), AccentInk = Hex("#1f1b18"), Sep = Hex("#3d3631") }
                    : new Palette { Bg = Hex("#fffdfa"), Border = Hex("#e7dfd5"), Hover = Hex("#f6ebdd"), Ink = Hex("#3b2a22"), Muted = Hex("#8a7a70"), Accent = Hex(ClassicAccent), AccentInk = Color.White, Sep = Hex("#ece5dc") };
            }
            var (h, s0, _) = ToHsl(Hex(accent));
            var s = Math.Max(28, Math.Min(70, s0));
            return dark
                ? new Palette { Bg = Hsl(h, 13, 15), Border = Hsl(h, 12, 26), Hover = Hsl(h, 22, 24), Ink = Hsl(h, 18, 91), Muted = Hsl(h, 10, 64), Accent = Hsl(h, s, 68), AccentInk = Hsl(h, 30, 12), Sep = Hsl(h, 12, 24) }
                : new Palette { Bg = Hsl(h, 40, 99), Border = Hsl(h, 24, 86), Hover = Hsl(h, 50, 94), Ink = Hsl(h, 25, 19), Muted = Hsl(h, 9, 48), Accent = Hsl(h, s, 44), AccentInk = Color.White, Sep = Hsl(h, 24, 90) };
        }

        static Color Hex(string s)
        {
            try { return ColorTranslator.FromHtml(s); } catch { return ColorTranslator.FromHtml(ClassicAccent); }
        }

        static (double h, double s, double l) ToHsl(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min, h = 0, s = 0;
            if (d > 0)
            {
                s = d / (1 - Math.Abs(2 * l - 1));
                h = max == r ? ((g - b) / d) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
                h = (h * 60 + 360) % 360;
            }
            return (h, s * 100, l * 100);
        }

        static Color Hsl(double h, double s, double l)
        {
            s /= 100; l /= 100;
            var c = (1 - Math.Abs(2 * l - 1)) * s;
            var x = c * (1 - Math.Abs((h / 60) % 2 - 1));
            var m = l - c / 2;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            int B(double v) => Math.Max(0, Math.Min(255, (int)Math.Round((v + m) * 255)));
            return Color.FromArgb(B(r), B(g), B(b));
        }

        // ---------------- 圖示（Segoe MDL2 Assets，Windows 10 起內建） ----------------

        static readonly Dictionary<string, char> Glyphs = new Dictionary<string, char>
        {
            ["我們的小本子"] = '',   // ReadingMode（書）
            ["Token…"] = '',        // PaymentCard
            ["互動"] = '',          // Heart
            ["大家一起"] = '',          // People
            ["跟她"] = '',        // Like
            ["音樂台…"] = '',     // Audio
            ["工具"] = '',        // Repair（工具箱）
            ["秘書模式（演 AI 工作）"] = '',   // Work
            ["玩"] = '',            // Game
            ["換角色"] = '',        // Contact
            ["換衣服"] = '\uE790',        // Color（調色盤）
            ["讓她先回去"] = '',    // Home
            ["叫她出來"] = '',      // AddFriend
            ["模式"] = '',          // Brightness
            ["顯示"] = '',          // RedEye（看）
            ["設置…"] = '',         // Setting
            ["開發者"] = '',        // Code
            ["收起"] = '',          // Cancel（器材、球的「收起…」）
            ["全部收起"] = '',      // Delete
            ["再丟一次"] = '',      // Refresh
        };

        static char? Glyph(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            if (Glyphs.TryGetValue(text, out var g)) return g;
            if (text.StartsWith("退出")) return '';   // PowerButton
            if (text.StartsWith("收起")) return Glyphs["收起"];
            if (text.StartsWith("⬆️")) return null;
            return null;
        }

        static readonly Dictionary<(char, int, int), Image> glyphCache = new Dictionary<(char, int, int), Image>();
        static Image GlyphImage(char g, int size, Color color)
        {
            var key = (g, size, color.ToArgb());
            if (glyphCache.TryGetValue(key, out var hit)) return hit;
            var bmp = new Bitmap(size, size);
            using (var gr = Graphics.FromImage(bmp))
            using (var f = new Font("Segoe MDL2 Assets", size * 0.82f, GraphicsUnit.Pixel))
            using (var br = new SolidBrush(color))
            {
                gr.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                gr.DrawString(g.ToString(), f, br, new RectangleF(0, 0, size, size), fmt);
            }
            return glyphCache[key] = bmp;
        }

        // ---------------- 圓角 ----------------

        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        static void Rounded(object sender, EventArgs e)
        {
            if (!(sender is Forms.ToolStripDropDown dd) || !dd.IsHandleCreated) return;
            // Windows 11：系統自己畫圓角（有陰影、反鋸齒）；Windows 10 沒有這個屬性，改用裁切區域
            var pref = 2;   // DWMWCP_ROUND
            var ok = false;
            try { ok = DwmSetWindowAttribute(dd.Handle, 33, ref pref, sizeof(int)) == 0; } catch { }
            if (ok && Environment.OSVersion.Version.Build >= 22000) return;
            var r = (int)Math.Round(10 * Native.MonitorScale(Forms.Screen.FromControl(dd).Bounds));
            dd.Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, dd.Width + 1, dd.Height + 1, r, r));
        }

        // ---------------- 畫 ----------------

        sealed class Renderer : Forms.ToolStripProfessionalRenderer
        {
            readonly Palette p;
            public Renderer(Palette palette) : base(new Colors(palette)) { p = palette; RoundedEdges = false; }

            static GraphicsPath Round(RectangleF r, float rad)
            {
                var path = new GraphicsPath();
                var d = rad * 2;
                path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }

            protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e)
            {
                using (var b = new SolidBrush(p.Bg)) e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new RectangleF(0.5f, 0.5f, e.ToolStrip.Width - 1.5f, e.ToolStrip.Height - 1.5f);
                using (var path = Round(r, 5 * e.ToolStrip.DeviceDpi / 96f)) using (var pen = new Pen(p.Border)) g.DrawPath(pen, path);
            }

            protected override void OnRenderImageMargin(Forms.ToolStripRenderEventArgs e) { }   // 不要左邊灰色那條

            protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var k = e.ToolStrip.DeviceDpi / 96f;
                var r = new RectangleF(4 * k, 1, e.Item.Width - 8 * k, e.Item.Height - 2);
                using (var path = Round(r, 5 * k)) using (var b = new SolidBrush(p.Hover)) g.FillPath(b, path);
            }

            protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? p.Ink : Color.FromArgb(150, p.Muted);
                // 右邊的開關狀態（例如秘書模式「開著／關著」）：開著用主題色、關著淡一點
                if (e.Item is Forms.ToolStripMenuItem mi && !string.IsNullOrEmpty(mi.ShortcutKeyDisplayString) && e.Text == mi.ShortcutKeyDisplayString)
                    e.TextColor = e.Text == "開著" || e.Text == "开着" ? p.Accent : p.Muted;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = e.Item != null && e.Item.Selected ? p.Accent : p.Muted;
                base.OnRenderArrow(e);
            }

            protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
            {
                // 打勾：主題色小圓點裡一個勾
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = e.ImageRectangle; var d = Math.Min(r.Width, r.Height) * 0.9f;
                var c = new RectangleF(r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d);
                using (var b = new SolidBrush(p.Accent)) g.FillEllipse(b, c);
                using (var pen = new Pen(p.AccentInk, Math.Max(1.5f, d / 9)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(c.X + d * .28f, c.Y + d * .52f), new PointF(c.X + d * .44f, c.Y + d * .68f), new PointF(c.X + d * .72f, c.Y + d * .36f) });
            }

            protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
            {
                var k = e.ToolStrip.DeviceDpi / 96f; var y = e.Item.Height / 2;
                using (var pen = new Pen(p.Sep)) e.Graphics.DrawLine(pen, 10 * k, y, e.Item.Width - 10 * k, y);
            }
        }

        sealed class Colors : Forms.ProfessionalColorTable
        {
            readonly Palette p;
            public Colors(Palette palette) { p = palette; UseSystemColors = false; }
            public override Color ToolStripDropDownBackground => p.Bg;
            public override Color ImageMarginGradientBegin => p.Bg;
            public override Color ImageMarginGradientMiddle => p.Bg;
            public override Color ImageMarginGradientEnd => p.Bg;
            public override Color MenuBorder => p.Border;
            public override Color MenuItemBorder => Color.Transparent;
            public override Color MenuItemSelected => p.Hover;
            public override Color SeparatorDark => p.Sep;
            public override Color SeparatorLight => p.Bg;
        }
    }
}
