using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 陽台（使用者 2026-12-08；照 HD 的 balcony.py）：螢幕上任何地方都能擺的石頭陽台，桌寵可以站在上面。
    /// - 一個陽台一個很輕的透明視窗（只貼圖，沒有計時器）。拖中間搬整個陽台（站在上面的跟著動，Platforms 帶），拖左右兩端改寬度
    /// - 右鍵：加寬、縮窄、收起這個、全部收起。最多 3 個，記在 settings 的 balconies（[{ x, y, w }]，y = 站的那條線，w = DIP 寬）
    /// - 站上去：有重力時丟過去、放上去會落在上面；沒重力時放在陽台上附近也會站上去。主選單「玩 ▸ 陽台 ▸ 站到陽台上」直接送上去
    /// - 站在陽台上的不亂走、不去玩器材（只演原地的動作），要你拖下來
    /// - 層級：在所有桌寵後面（欄杆在她身後）
    /// 圖：web/balcony/balcony.json 有的話用三段圖（左端、可以重複的中段、右端，同一個高度），沒有就用程式畫的暫代圖。
    /// </summary>
    static class Balconies
    {
        public const int Max = 3;
        static Pet pet;
        static readonly List<BalconyWindow> list = new List<BalconyWindow>();
        static bool loaded, shown;

        public static string Dir => Path.Combine(Store.Install, "web", "balcony");
        public static IReadOnlyList<BalconyWindow> All => list;
        public static int Count { get { Load(); return list.Count; } }
        public static bool Is(IntPtr h) => list.Any(b => b.IsHandleCreated && b.Handle == h);

        /// <summary>能站的線（實體像素）：給 Platforms</summary>
        public static IEnumerable<(IntPtr hwnd, TossPhysics.Ledge ledge)> Plates() =>
            shown ? list.Where(b => b.Visible).Select(b => (b.Handle, b.Ledge)).ToList() : Enumerable.Empty<(IntPtr, TossPhysics.Ledge)>();

        static List<object> Saved()
        {
            Store.Settings.TryGetValue("balconies", out var v);
            if (v is List<object> l) return l;
            var n = v is object[] a ? a.ToList() : new List<object>();
            Store.Settings["balconies"] = n; return n;
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            foreach (var o in Saved())
                if (o is Dictionary<string, object> d)
                    try { list.Add(new BalconyWindow(Convert.ToInt32(d["x"]), Convert.ToInt32(d["y"]), Convert.ToDouble(d["w"]))); }
                    catch (Exception e) { Store.Log("陽台位置讀不到: " + e.Message); }
        }

        public static void Save()
        {
            var l = Saved(); l.Clear();
            foreach (var b in list) l.Add(new Dictionary<string, object> { ["x"] = b.XL, ["y"] = b.Ledge.Y, ["w"] = Math.Round(b.WidthDip) });
            Store.SaveSettings();
        }

        /// <summary>主桌寵藏起來時陽台也藏；其他時候都在（安靜模式也在，只是她們不會自己走上去）</summary>
        public static void Sync(Pet p)
        {
            pet = p;
            Load();
            var want = !p.Concealed;
            foreach (var b in list)
            {
                if (want && !b.Visible) { b.Show(); b.Place(); }
                else if (!want && b.Visible) b.Hide();
                else if (want) b.Place();   // 人物大小、螢幕縮放變了：重畫
            }
            shown = want;
            Restack();
        }

        /// <summary>在所有桌寵後面（主桌寵對層級時一起調）</summary>
        public static void Restack()
        {
            if (!shown || list.Count == 0) return;
            var pets = new HashSet<IntPtr>(Toss.Bodies.Where(b => b.TossHandle != IntPtr.Zero).Select(b => b.TossHandle));
            var low = Native.Lowest(pets);
            if (low == IntPtr.Zero) return;
            foreach (var g in Gears.Visible) if (g.Handle != IntPtr.Zero) low = g.Handle;   // 器材也在桌寵後面：陽台再後面一點也沒關係，一起排
            foreach (var b in list) if (b.Visible) { Native.PlaceBelow(b.Handle, low); low = b.Handle; }
        }

        /// <summary>擺一個新的：主桌寵頭上一點、畫面中間</summary>
        public static void Add()
        {
            Load();
            if (list.Count >= Max || pet == null) return;
            var s = Forms.Screen.FromHandle(pet.Handle);
            var k = Pet.Scale * Native.MonitorScale(s.Bounds);
            var w = BalconyWindow.DefaultW;
            var work = s.WorkingArea;
            var x = work.Left + work.Width / 2 - (int)(w * k / 2) + list.Count * (int)(60 * k);
            var y = work.Top + (int)(work.Height * 0.45) + list.Count * (int)(40 * k);
            var b = new BalconyWindow(x, y, w);
            list.Add(b);
            if (shown) { b.Show(); b.Place(); }
            Save();
            Restack();
        }

        public static void Remove(BalconyWindow b)
        {
            if (!list.Remove(b)) return;
            b.Hide();
            Platforms.Scan(true);   // 站在上面的：下一格 Platforms 發現視窗藏了就讓她掉下來
            b.Dispose();
            Save();
        }

        public static void RemoveAll() { foreach (var b in list.ToList()) Remove(b); }

        /// <summary>把她送到陽台上（站最少隻的那個，排在已經站著的旁邊）</summary>
        public static bool PutOn(ITossBody body)
        {
            Load();
            if (!shown || list.Count == 0 || !body.TossReady) return false;
            Toss.Stop(body);
            if (!Toss.TryRead(body, out var m)) return false;
            var w = m.Right - m.Left;
            BalconyWindow best = null; double bestX = 0; int fewest = int.MaxValue;
            foreach (var b in list.Where(x => x.Visible))
            {
                var on = Toss.Bodies.Where(o => o != body && Platforms.RidingOn(o) == b.Handle).ToList();
                var l = b.Ledge;
                if (l.R - l.L < w) continue;
                // 從中間往兩邊找一個沒人站的位置
                double spot = (l.L + l.R) / 2;
                var taken = on.Select(o => Toss.TryRead(o, out var om) ? (om.Left + om.Right) / 2 : double.NaN).Where(x => !double.IsNaN(x)).ToList();
                for (int i = 0; i < 12; i++)
                {
                    var c = (l.L + l.R) / 2 + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * w * 0.8;
                    if (c - w / 2 < l.L || c + w / 2 > l.R) continue;
                    if (taken.All(t => Math.Abs(t - c) > w * 0.6)) { spot = c; break; }
                }
                if (on.Count < fewest) { fewest = on.Count; best = b; bestX = spot; }
            }
            if (best == null) return false;
            var cx = (m.Left + m.Right) / 2;
            Native.MoveTo(body.TossHandle, (int)Math.Round(m.X + bestX - cx), (int)Math.Round(m.Y + best.Ledge.Y - m.Bottom));
            Platforms.TryRide(body);
            body.TossStopped();
            return true;
        }

        /// <summary>陽台的右鍵</summary>
        public static void ShowMenu(BalconyWindow b)
        {
            var menu = new Forms.ContextMenuStrip();
            var wider = new Forms.ToolStripMenuItem("加寬") { Enabled = b.WidthDip < BalconyWindow.MaxW };
            wider.Click += (_, __) => b.SetWidth(b.WidthDip + 80, keepLeft: false);
            var narrower = new Forms.ToolStripMenuItem("縮窄") { Enabled = b.WidthDip > BalconyWindow.MinW };
            narrower.Click += (_, __) => b.SetWidth(b.WidthDip - 80, keepLeft: false);
            var one = new Forms.ToolStripMenuItem("收起這個陽台");
            one.Click += (_, __) => Remove(b);
            var all = new Forms.ToolStripMenuItem("全部收起");
            all.Click += (_, __) => RemoveAll();
            menu.Items.Add(wider); menu.Items.Add(narrower); menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(one); if (list.Count > 1) menu.Items.Add(all);
            MenuStyle.Apply(menu, UiTheme.For(Gears.MainCharacter));
            Lang.Apply(menu.Items);
            menu.Closed += (_, __) => menu.BeginInvoke(new Action(menu.Dispose));
            menu.Show(Forms.Cursor.Position);
        }
    }

    /// <summary>三段圖（web/balcony/balcony.json）：{ "height": DIP 高, "floor": 站的那條線在高度的比例, "left": 圖, "mid": 圖, "right": 圖 }</summary>
    sealed class BalconyArt
    {
        public double Height = 72, Floor = 0.62;
        public Image Left, Mid, Right;
        static BalconyArt cached; static bool tried;
        public static BalconyArt Get()
        {
            if (tried) return cached;
            tried = true;
            try
            {
                var f = Path.Combine(Balconies.Dir, "balcony.json");
                if (!File.Exists(f) || !(Store.ReadJson(f) is Dictionary<string, object> d)) return null;
                Image I(string key) => Image.FromFile(Path.Combine(Balconies.Dir, (string)d[key]));
                cached = new BalconyArt { Height = Convert.ToDouble(d["height"]), Floor = Convert.ToDouble(d["floor"]), Left = I("left"), Mid = I("mid"), Right = I("right") };
            }
            catch (Exception e) { Store.Log("陽台圖讀不到，用暫代圖: " + e.Message); cached = null; }
            return cached;
        }
    }

    sealed class BalconyWindow : Forms.Form
    {
        public const double DefaultW = 300, MinW = 140, MaxW = 900;   // DIP
        const double PlaceholderH = 72, PlaceholderFloor = 0.62;     // 暫代圖：高 72 DIP，腳踩在 62% 的地方（上面是身後的欄杆、下面是石板正面）
        const double EndGrab = 14;                                   // 兩端這麼寬（DIP）拖了是改寬度

        public double WidthDip { get; private set; }
        public int XL { get; private set; }
        public int YT { get; private set; }
        public int PW { get; private set; }
        public int PH { get; private set; }
        int floorY;   // 站的那條線（實體像素，螢幕座標）
        public TossPhysics.Ledge Ledge
        {
            get { var pad = Math.Min(PW * 0.06, 12 * K); return new TossPhysics.Ledge(XL + pad, XL + PW - pad, floorY); }
        }
        double K => Pet.Scale * Native.MonitorScale(Forms.Screen.FromPoint(new Point(XL + Math.Max(1, PW) / 2, floorY)).Bounds);

        Bitmap bmp;
        int mode;           // 0 沒在拖、1 搬、2 拖左端、3 拖右端
        int grabX, grabY, startXL, startXR;

        public BalconyWindow(int x, int ledgeY, double w)
        {
            XL = x; floorY = ledgeY; WidthDip = Math.Max(MinW, Math.Min(MaxW, w));
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = Forms.FormStartPosition.Manual;
            TopMost = true;
            Text = "陽台";
            MouseDown += (_, e) =>
            {
                if (e.Button != Forms.MouseButtons.Left) return;
                var c = Forms.Cursor.Position;
                var edge = EndGrab * K;
                mode = c.X - XL < edge ? 2 : XL + PW - c.X < edge ? 3 : 1;
                grabX = c.X - XL; grabY = c.Y - floorY; startXL = XL; startXR = XL + PW;
                Capture = true;
            };
            MouseMove += (_, __) =>
            {
                var c = Forms.Cursor.Position;
                if (mode == 0)
                {
                    var edge = EndGrab * K;
                    Cursor = c.X - XL < edge || XL + PW - c.X < edge ? Forms.Cursors.SizeWE : Forms.Cursors.SizeAll;
                    return;
                }
                var k = K;
                if (mode == 1) { MoveTo(c.X - grabX, c.Y - grabY); return; }
                if (mode == 2) { var l = Math.Min(c.X, startXR - (int)(MinW * k)); WidthDip = Math.Max(MinW, Math.Min(MaxW, (startXR - l) / k)); XL = startXR - (int)Math.Round(WidthDip * k); Place(); }
                if (mode == 3) { var r = Math.Max(c.X, startXL + (int)(MinW * k)); WidthDip = Math.Max(MinW, Math.Min(MaxW, (r - startXL) / k)); XL = startXL; Place(); }
            };
            MouseUp += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left && mode != 0) { mode = 0; Capture = false; Balconies.Save(); }
                if (e.Button == Forms.MouseButtons.Right) Balconies.ShowMenu(this);
            };
        }

        protected override Forms.CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000; return cp; }   // LAYERED、TOOLWINDOW、NOACTIVATE
        }
        protected override bool ShowWithoutActivation => true;
        protected override void WndProc(ref Forms.Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE → MA_NOACTIVATE
            base.WndProc(ref m);
        }

        /// <summary>搬到 (x 左邊, y 站的線)；夾在那塊螢幕的工作區裡</summary>
        void MoveTo(int x, int y)
        {
            var s = Forms.Screen.FromPoint(new Point(x + PW / 2, y));
            var work = s.WorkingArea;
            XL = Math.Max(work.Left, Math.Min(work.Right - PW, x));
            var art = BalconyArt.Get();
            var floor = art?.Floor ?? PlaceholderFloor;
            floorY = Math.Max(work.Top + (int)(PH * floor) + (int)(80 * K), Math.Min(work.Bottom - (int)(PH * (1 - floor)), y));   // 上面留位置給站著的頭
            Layered.Update(this, bmp, XL, floorY - (int)Math.Round(PH * floor));
            YT = floorY - (int)Math.Round(PH * floor);
        }

        /// <summary>改寬度（右鍵加寬、縮窄：中間不動）</summary>
        public void SetWidth(double w, bool keepLeft)
        {
            var k = K;
            var cx = XL + PW / 2.0;
            WidthDip = Math.Max(MinW, Math.Min(MaxW, w));
            if (!keepLeft) XL = (int)Math.Round(cx - WidthDip * k / 2);
            Place();
            Balconies.Save();
        }

        /// <summary>照現在的寬度、人物大小、螢幕縮放重畫，擺在 XL、floorY</summary>
        public void Place()
        {
            var k = K;
            var art = BalconyArt.Get();
            var h = (int)Math.Round((art?.Height ?? PlaceholderH) * k);
            var w = (int)Math.Round(WidthDip * k);
            if (w <= 0 || h <= 0) return;
            if (bmp == null || bmp.Width != w || bmp.Height != h)
            {
                bmp?.Dispose();
                bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    if (art != null) DrawArt(g, art, w, h); else DrawPlaceholder(g, w, h, k);
                }
            }
            PW = w; PH = h;
            MoveTo(XL, floorY);
        }

        /// <summary>三段圖：左端、中段重複鋪、右端</summary>
        static void DrawArt(Graphics g, BalconyArt a, int w, int h)
        {
            int Wd(Image i) => (int)Math.Round(h * (double)i.Width / i.Height);
            int lw = Wd(a.Left), rw = Wd(a.Right), mw = Math.Max(1, Wd(a.Mid));
            g.DrawImage(a.Left, 0, 0, lw, h);
            g.DrawImage(a.Right, w - rw, 0, rw, h);
            var st = g.Save();
            g.SetClip(new Rectangle(lw, 0, Math.Max(0, w - lw - rw), h));
            for (int x = lw; x < w - rw; x += mw) g.DrawImage(a.Mid, x, 0, mw + 1, h);   // +1：接縫不露白
            g.Restore(st);
        }

        /// <summary>暫代圖：象牙白石頭欄杆（瓶形欄杆柱）＋石板，金色細邊、藏青陰影（之後換成 Gemini 畫的三段圖）</summary>
        static void DrawPlaceholder(Graphics g, int w, int h, double k)
        {
            float K = (float)k;
            float floor = (float)(h * PlaceholderFloor);
            var ivory = Color.FromArgb(246, 240, 228);
            var stone = Color.FromArgb(226, 215, 196);
            var shade = Color.FromArgb(150, 138, 124);
            var navy = Color.FromArgb(70, 40, 52, 92);
            var gold = Color.FromArgb(201, 168, 92);
            float postW = 16 * K, railT = 4 * K, railH = 6 * K, baseT = floor - 9 * K;
            // 欄杆柱（瓶形）
            using (var bal = new SolidBrush(stone))
            using (var balShade = new SolidBrush(Color.FromArgb(60, shade)))
            {
                var step = 13 * K;
                var inner = w - postW * 2;
                var n = Math.Max(1, (int)(inner / step));
                var gap = inner / n;
                for (int i = 0; i < n; i++)
                {
                    var cx = postW + gap * (i + 0.5f);
                    float top = railT + railH, bot = baseT, mid = (top + bot) / 2;
                    using (var p = new GraphicsPath())
                    {
                        p.AddBezier(cx - 2 * K, top, cx - 1.5f * K, mid - 4 * K, cx - 5 * K, mid + 2 * K, cx - 3.5f * K, bot);
                        p.AddLine(cx - 3.5f * K, bot, cx + 3.5f * K, bot);
                        p.AddBezier(cx + 3.5f * K, bot, cx + 5 * K, mid + 2 * K, cx + 1.5f * K, mid - 4 * K, cx + 2 * K, top);
                        p.CloseFigure();
                        g.FillPath(bal, p);
                        g.FillRectangle(balShade, cx + 1 * K, top, 2.5f * K, bot - top);
                    }
                }
            }
            // 扶手、欄杆下面的底座
            using (var rail = new LinearGradientBrush(new RectangleF(0, railT, w, railH), ivory, stone, 90f))
                FillRound(g, rail, new RectangleF(postW * 0.4f, railT, w - postW * 0.8f, railH), 2.5f * K);
            using (var goldPen = new Pen(gold, Math.Max(1f, 1.1f * K)))
                g.DrawLine(goldPen, postW * 0.6f, railT + railH - 0.8f * K, w - postW * 0.6f, railT + railH - 0.8f * K);
            using (var plinth = new SolidBrush(stone)) g.FillRectangle(plinth, postW, baseT - 2 * K, w - postW * 2, 4 * K);
            // 兩端的方柱＋金色小圓頂
            foreach (var x0 in new[] { 0f, w - postW })
            {
                using (var post = new LinearGradientBrush(new RectangleF(x0, 0, postW, floor), ivory, stone, 0f))
                    g.FillRectangle(post, x0 + 1.5f * K, railT, postW - 3 * K, floor - railT);
                using (var cap = new SolidBrush(ivory)) FillRound(g, cap, new RectangleF(x0, railT - 1 * K, postW, 4 * K), 1.5f * K);
                using (var knob = new SolidBrush(gold)) g.FillEllipse(knob, x0 + postW / 2 - 3 * K, railT - 5 * K, 6 * K, 5 * K);
                using (var pn = new Pen(Color.FromArgb(90, shade), Math.Max(1f, K))) g.DrawRectangle(pn, x0 + 4 * K, railT + 8 * K, postW - 8 * K, floor - railT - 16 * K);
            }
            // 石板：頂面（站的地方）、正面、金邊、底下的托架
            float slabTop = floor - 4 * K, slabFront = floor + 4 * K, slabBot = h - 10 * K;
            using (var top = new SolidBrush(ivory)) g.FillRectangle(top, 0, slabTop, w, slabFront - slabTop);
            using (var front = new LinearGradientBrush(new RectangleF(0, slabFront, w, slabBot - slabFront), stone, shade, 90f))
                g.FillRectangle(front, 0, slabFront, w, slabBot - slabFront);
            using (var goldPen = new Pen(gold, Math.Max(1f, 1.4f * K))) g.DrawLine(goldPen, 0, slabFront, w, slabFront);
            using (var navyB = new SolidBrush(navy)) g.FillRectangle(navyB, 0, slabBot - 2 * K, w, 2 * K);
            using (var corbel = new SolidBrush(stone))
            using (var corbelShade = new SolidBrush(Color.FromArgb(80, shade)))
            {
                var nC = Math.Max(2, (int)(w / (70 * K)));
                for (int i = 0; i < nC; i++)
                {
                    var cx = w * (i + 0.5f) / nC;
                    using (var p = new GraphicsPath())
                    {
                        p.AddLine(cx - 7 * K, slabBot, cx + 7 * K, slabBot);
                        p.AddBezier(cx + 7 * K, slabBot, cx + 5 * K, slabBot + 6 * K, cx + 2 * K, h - 2 * K, cx, h - 1 * K);
                        p.AddBezier(cx, h - 1 * K, cx - 2 * K, h - 2 * K, cx - 5 * K, slabBot + 6 * K, cx - 7 * K, slabBot);
                        g.FillPath(corbel, p);
                    }
                    g.FillRectangle(corbelShade, cx + 1 * K, slabBot, 4 * K, 4 * K);
                }
            }
        }

        static void FillRound(Graphics g, Brush b, RectangleF r, float rad)
        {
            using (var p = new GraphicsPath())
            {
                var d = rad * 2;
                p.AddArc(r.Left, r.Top, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                g.FillPath(b, p);
            }
        }
    }
}
