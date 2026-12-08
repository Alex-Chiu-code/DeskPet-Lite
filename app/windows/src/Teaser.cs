using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 逗貓棒（右鍵「互動 ▸ 玩 ▸ 拿出逗貓棒」，使用者 2026-12-09 選的 AIC 功能 4）。
    /// AIC 是「滑鼠在她頭上晃就算逗她」；我們改成拿出來才算（平常滑鼠經過她頭上不會誤觸）：
    ///   滑鼠上多一根小棒子，前面用線吊著一串羽毛（跟著滑鼠晃，鐘擺物理）。
    ///   在她頭上、身邊晃羽毛 → 她撲上來抓：活潑模式有重力就往羽毛跳（Wander 的 tease → Jump），不然原地蹦一下；表情、偶爾說一句在網頁（teased）。
    ///   按任何一個滑鼠鍵就收起來（視窗點不到：滑鼠照常用，不會擋到別的東西）；兩分鐘沒晃、桌寵藏起來（全螢幕遊戲）也自己收起來。
    /// 只在拿出來時開計時器。不賺金幣、不動好感度、不記小本子（那些要另外討論）。
    /// 圖是程式畫的（棒子、線、羽毛），沒有蝴蝶結、緞帶。
    /// </summary>
    static class Teaser
    {
        static TeaserWindow win;
        static DispatcherTimer timer;
        static Pet pet;
        static double last, still;
        // 鐘擺：羽毛 P 用線吊在棒子尖端 T 下面（實體像素）
        static double px, py, ppx, ppy, tx, ty;
        static readonly Dictionary<ITossBody, double> tease = new Dictionary<ITossBody, double>();
        static readonly Dictionary<ITossBody, double> cool = new Dictionary<ITossBody, double>();
        public static bool Out => win != null;

        const double Stick = 105, StickAngle = -0.95;   // 棒子長（DIP）、往左上斜（弧度，從右往左量）
        const double Line = 62;                         // 線長（DIP）
        const double Idle = 120;                        // 這麼多秒沒晃就自己收起來
        const double Trigger = 0.55, Cooldown = 1.4;    // 晃夠多少算逗到她、逗完隔多久才能再逗

        public static void Toggle(Pet owner) { if (Out) Hide(); else Show(owner); }

        public static void Show(Pet owner)
        {
            pet = owner;
            if (win != null) return;
            win = new TeaserWindow();
            var c = Forms.Cursor.Position;
            var dpi = Native.MonitorScale(new Rectangle(c.X, c.Y, 1, 1));
            Tip(c, dpi);
            px = ppx = tx; py = ppy = ty + Line * dpi;
            tease.Clear(); cool.Clear(); still = 0;
            win.Show();
            last = Toss.Now;
            if (timer == null) { timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) }; timer.Tick += (_, __) => Step(); }
            // 拿出來的那一下按著的鍵（點選單）放開前不算「按鍵收起」
            downAtStart = Forms.Control.MouseButtons != Forms.MouseButtons.None;
            timer.Start();
            Step();
        }
        static bool downAtStart;

        public static void Hide()
        {
            timer?.Stop();
            win?.Close(); win?.Dispose(); win = null;
            tease.Clear(); cool.Clear();
        }

        static void Tip(Point c, double dpi)
        {
            tx = c.X - Math.Cos(StickAngle) * Stick * dpi;
            ty = c.Y + Math.Sin(StickAngle) * Stick * dpi;
        }

        static void Step()
        {
            if (win == null) return;
            var buttons = Forms.Control.MouseButtons;
            if (downAtStart) { if (buttons == Forms.MouseButtons.None) downAtStart = false; }
            else if (buttons != Forms.MouseButtons.None) { Hide(); return; }
            if (pet == null || pet.Concealed) { Hide(); return; }

            var now = Toss.Now;
            var dt = Math.Max(0.001, Math.Min(0.05, now - last)); last = now;
            var c = Forms.Cursor.Position;
            var dpi = Native.MonitorScale(new Rectangle(c.X, c.Y, 1, 1));
            var otx = tx; var oty = ty;
            Tip(c, dpi);
            // 鐘擺（Verlet）：慣性 + 重力，再把線拉回固定長度
            double g = 2600 * dpi, damp = 0.985;
            double nx = px + (px - ppx) * damp, ny = py + (py - ppy) * damp + g * dt * dt;
            ppx = px; ppy = py;
            var dx = nx - tx; var dy = ny - ty; var d = Math.Sqrt(dx * dx + dy * dy); var L = Line * dpi;
            if (d > 0.01) { nx = tx + dx / d * L; ny = ty + dy / d * L; }
            px = nx; py = ny;
            var speed = Math.Sqrt((px - ppx) * (px - ppx) + (py - ppy) * (py - ppy)) / dt / dpi;   // 羽毛的速度（DIP/秒）
            var handMoved = Math.Abs(tx - otx) + Math.Abs(ty - oty) > 0.5;
            still = handMoved ? 0 : still + dt;
            if (still > Idle) { Hide(); return; }
            win.Draw(c, (tx, ty), (px, py), dpi);
            Check(speed, dt, dpi, now);
        }

        /// <summary>羽毛在誰的頭上、身邊晃得夠快：累積起來，夠了就逗到她（Companion 的網頁 teased 決定她怎麼反應）</summary>
        static void Check(double speed, double dt, double dpi, double now)
        {
            foreach (var b in Toss.Bodies)
            {
                if (!b.TossReady || !Toss.TryRead(b, out var m)) continue;
                var h = m.Bottom - m.Top;
                var near = px > m.Left - 50 * dpi && px < m.Right + 50 * dpi && py > m.Top - 230 * dpi && py < m.Top + h * 0.55;
                tease.TryGetValue(b, out var v);
                v = near && speed > 220 ? v + dt * Math.Min(2.2, speed / 500) : Math.Max(0, v - dt * 0.7);
                if (v >= Trigger && (!cool.TryGetValue(b, out var until) || now >= until))
                {
                    v = 0; cool[b] = now + Cooldown;
                    var dir = px < (m.Left + m.Right) / 2 ? -1 : 1;
                    b.TossJs($"teased({dir})");
                }
                tease[b] = v;
            }
        }

        /// <summary>網頁說「撲上去」（Wander 的 tease）：往羽毛那邊跳，高度大概到羽毛（夠不到就盡量）。回傳 false = 跳不了</summary>
        public static bool Jump(ITossBody b)
        {
            if (!Out || !Modes.Gravity || !Toss.TryRead(b, out var m)) return false;
            var dpi = b.TossDpi;
            var g = TossPhysics.Gravity * dpi;
            var rise = Math.Max(40 * dpi, Math.Min(230 * dpi, m.Top - py + 50 * dpi));
            var vy = -Math.Sqrt(2 * g * rise);
            var up = -vy / g;
            var vx = Math.Max(-520 * dpi, Math.Min(520 * dpi, (px - (m.Left + m.Right) / 2) / up));
            return Toss.Nudge(b, vx, vy);
        }
    }

    /// <summary>逗貓棒的小視窗：透明、點不到（滑鼠穿過去）、永遠在最上面，每一幀重畫</summary>
    sealed class TeaserWindow : Forms.Form
    {
        Bitmap frame; int size;
        public TeaserWindow()
        {
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = Forms.FormStartPosition.Manual;
            TopMost = true;
            Text = "逗貓棒";
        }
        protected override Forms.CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x20; return cp; }   // LAYERED、TOOLWINDOW、NOACTIVATE、TRANSPARENT（點不到）
        }
        protected override bool ShowWithoutActivation => true;
        protected override void Dispose(bool disposing) { if (disposing) frame?.Dispose(); base.Dispose(disposing); }

        static readonly Color[] Feathers = { Color.FromArgb(255, 236, 120, 160), Color.FromArgb(255, 160, 120, 230), Color.FromArgb(255, 250, 200, 90), Color.FromArgb(255, 110, 190, 220) };

        /// <summary>c：滑鼠（手握的地方）；t：棒子尖端；p：羽毛（都是螢幕實體像素）</summary>
        public void Draw(Point c, (double x, double y) t, (double x, double y) p, double dpi)
        {
            var s = (int)Math.Ceiling(300 * dpi);
            if (frame == null || size != s) { frame?.Dispose(); frame = new Bitmap(s, s, PixelFormat.Format32bppPArgb); size = s; }
            // 視窗放在羽毛能晃到的範圍：滑鼠在右下那一帶
            int ox = c.X - (int)(s * 0.72), oy = c.Y - (int)(s * 0.62);
            PointF P(double x, double y) => new PointF((float)(x - ox), (float)(y - oy));
            float k = (float)dpi;
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var hand = P(c.X, c.Y); var tip = P(t.x, t.y); var fe = P(p.x, p.y);
                // 棒子：木頭色、握把深一點
                using (var pen = new Pen(Color.FromArgb(255, 150, 105, 60), 4.2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, hand, tip);
                var grip = new PointF(hand.X + (tip.X - hand.X) * 0.28f, hand.Y + (tip.Y - hand.Y) * 0.28f);
                using (var pen = new Pen(Color.FromArgb(255, 95, 62, 38), 5.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, hand, grip);
                // 線：微微彎（中間往下垂一點）
                using (var pen = new Pen(Color.FromArgb(220, 90, 80, 80), 1.3f * k))
                {
                    var mid = new PointF((tip.X + fe.X) / 2, (tip.Y + fe.Y) / 2 + 5 * k);
                    g.DrawBezier(pen, tip, mid, mid, fe);
                }
                // 羽毛：沿著線的方向往外散開幾根，前面一顆小珠子
                var ang = (float)(Math.Atan2(fe.Y - tip.Y, fe.X - tip.X) * 180 / Math.PI);
                var st = g.Save();
                g.TranslateTransform(fe.X, fe.Y);
                g.RotateTransform(ang);
                float[] spread = { -26, -9, 9, 26 };
                for (int i = 0; i < spread.Length; i++)
                {
                    var s2 = g.Save();
                    g.RotateTransform(spread[i]);
                    var len = (i == 1 || i == 2 ? 30 : 24) * k; var wid = 9 * k;
                    using (var path = new GraphicsPath())
                    {
                        path.AddBezier(0, 0, len * 0.35f, -wid, len * 0.8f, -wid * 0.7f, len, 0);
                        path.AddBezier(len, 0, len * 0.8f, wid * 0.7f, len * 0.35f, wid, 0, 0);
                        using (var br = new LinearGradientBrush(new PointF(0, 0), new PointF(len, 0), Feathers[i], Color.FromArgb(255, Math.Min(255, Feathers[i].R + 50), Math.Min(255, Feathers[i].G + 50), Math.Min(255, Feathers[i].B + 50))))
                            g.FillPath(br, path);
                        using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 0.9f * k)) g.DrawLine(pen, 2 * k, 0, len * 0.85f, 0);
                    }
                    g.Restore(s2);
                }
                g.Restore(st);
                using (var br = new SolidBrush(Color.FromArgb(255, 240, 200, 80))) g.FillEllipse(br, fe.X - 3.5f * k, fe.Y - 3.5f * k, 7 * k, 7 * k);
            }
            if (IsHandleCreated) Layered.Update(this, frame, ox, oy);
        }
    }
}
