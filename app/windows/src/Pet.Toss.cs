using System;
using System.Linq;
using System.Threading.Tasks;

namespace CrossPet
{
    // ---------------- 丟出去（DeskPet-Lite）：主桌寵這一隻。物理和計時器在 Toss.cs ----------------
    sealed partial class Pet : ITossBody
    {
        IntPtr ITossBody.TossHandle => hwnd;
        double ITossBody.TossDpi => Host?.DpiScale ?? 1;
        bool ITossBody.TossReady => Host != null && hwnd != IntPtr.Zero && !concealed && !mainAway && !sessionLocked && dock == null;
        void ITossBody.TossJs(string code) => Js(code);
        void ITossBody.TossStopped() => SavePosition();
        void ITossBody.TossDock(string side) => SetDock(side);
        double[] tossInsets;
        double[] ITossBody.TossInsets => tossInsets;
        void ITossBody.TossMeasure() => _ = MeasureToss();

        /// <summary>問網頁看得見的人物在畫布哪裡（tossBox），換成離視窗四邊的比例</summary>
        async Task MeasureToss()
        {
            if (!ready) return;
            tossInsets = TossInsetsFrom(await Eval("tossBox()"), pageW, pageH) ?? tossInsets;
            if (tossInsets != null) Store.Settings["figureInsets"] = tossInsets.Cast<object>().ToArray();   // 下次啟動夾位置時用（跟著下一次存設定寫進去）
        }
        /// <summary>看得見的人物離窗口四邊的比例：量過的 → 上次存的 → 預設</summary>
        double[] FigureInsets
        {
            get
            {
                if (tossInsets != null) return tossInsets;
                try
                {
                    if (Store.Settings.TryGetValue("figureInsets", out var v) && v is object[] a && a.Length == 4)
                        return a.Select(Convert.ToDouble).Select(x => Math.Max(0, Math.Min(0.45, x))).ToArray();
                }
                catch { }
                return Toss.DefaultInsets;
            }
        }

        /// <summary>夾回螢幕（DeskPet-Lite）：看得見的人物整個留在中心所在那塊螢幕的工作區裡，透明的邊可以超出去，
        /// 才能把她擺到螢幕的邊邊角角（原本整個窗口都要在螢幕裡，離邊總有一段）。主桌寵、陪伴角色共用</summary>
        /// <summary>她能站的範圍：平時是工作區（腳踩在工作列上）；這塊螢幕有程式全屏（遊戲、影片，工作列不見了）就是整塊螢幕，腳可以踩到螢幕底。
        /// fullscreen：Native.FullscreenBounds() 的結果（呼叫的地方量一次傳進來）</summary>
        internal static System.Drawing.Rectangle Floor(System.Windows.Forms.Screen s, System.Drawing.Rectangle? fullscreen)
        {
            var r = fullscreen is System.Drawing.Rectangle f && f == s.Bounds ? s.Bounds : s.WorkingArea;
            // 腳底離地面（工作列頂）留一點空（DeskPet-Lite）：走路晃、歪頭、動作動畫轉一點點角度時，腳尖不會晃進工作列底下
            r.Height -= (int)Math.Round(FloorLift * Native.MonitorScale(s.Bounds));
            return r;
        }
        /// <summary>腳底離地面多高（DIP）</summary>
        internal const double FloorLift = 10;
        static System.Drawing.Rectangle FloorAt(System.Drawing.Point p, System.Windows.Forms.Screen fallback)
        {
            var fs = Native.FullscreenBounds();
            return Floor(System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => Floor(s, fs).Contains(p)) ?? fallback, fs);
        }

        internal static (int, int) ClampFigure(int x, int y, int w, int h, double[] ins)
        {
            ins = ins ?? Toss.DefaultInsets;
            var center = new System.Drawing.Point((int)(x + w * (ins[0] + (1 - ins[0] - ins[2]) / 2)), (int)(y + h * (ins[1] + (1 - ins[1] - ins[3]) / 2)));
            var wa = FloorAt(center, System.Windows.Forms.Screen.PrimaryScreen);
            double minX = wa.Left - w * ins[0], maxX = wa.Right - w + w * ins[2], minY = wa.Top - h * ins[1], maxY = wa.Bottom - h + h * ins[3];
            return ((int)Math.Round(Math.Max(minX, Math.Min(x, maxX))), (int)Math.Round(Math.Max(minY, Math.Min(y, maxY))));
        }

        /// <summary>拖完放手（沒丟出去、沒貼邊）人物有一截在螢幕外：滑回來，整個人看得到（DeskPet-Lite）。
        /// 拖的時候系統讓窗口隨便放，以前往下拖可以整隻拖不見。回傳要停的位置（滑動是動畫，存位置要用這個）</summary>
        internal static (int x, int y) SnapTarget(IntPtr window, double[] ins)
        {
            Native.GetWindowRect(window, out var r);
            return ClampFigure(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, ins);
        }
        void SnapIntoScreen()
        {
            Native.GetWindowRect(hwnd, out var r);
            var (x, y) = SnapTarget(hwnd, FigureInsets);
            if (x == r.Left && y == r.Top) return;
            Slide(x, y);
            Store.Settings["position"] = new System.Collections.Generic.Dictionary<string, object> { ["x"] = x, ["y"] = y };
            Store.SaveSettings();
        }
        /// <summary>拖的時候按滑鼠算窗口在哪（DeskPet-Lite）：拖動走的是系統的移窗口，放手時系統會把頂邊超出螢幕的窗口推回來
        /// （窗口上面有一大截留給對話框，頭頂頂到上緣，放手就被推下來一截）。按下時記下滑鼠在窗口裡的哪裡，之後位置 = 滑鼠 − 這個偏移</summary>
        internal static (int dx, int dy) GrabOffset(IntPtr window)
        {
            Native.GetWindowRect(window, out var r);
            var c = System.Windows.Forms.Cursor.Position;
            return (c.X - r.Left, c.Y - r.Top);
        }
        internal static (int x, int y) DraggedTo((int dx, int dy) grab)
        {
            var c = System.Windows.Forms.Cursor.Position;
            return (c.X - grab.dx, c.Y - grab.dy);
        }
        /// <summary>放手後系統挪過窗口：挪回拖到的地方</summary>
        internal static void UndoSystemNudge(IntPtr window, (int dx, int dy) grab)
        {
            var (x, y) = DraggedTo(grab);
            Native.GetWindowRect(window, out var r);
            if (x != r.Left || y != r.Top) Native.MoveTo(window, x, y);
        }
        int measureTick;
        bool dragging, floorFull;
        Wander.MouseWatch mouseWatch;
        /// <summary>全屏結束（工作列回來了）：站在工作列位置上的她滑回工作列上面</summary>
        void WatchFloor()
        {
            var full = Native.FullscreenBounds() != null;
            if (full == floorFull) return;
            floorFull = full;
            if (!full && dock == null && !dragging && !Toss.IsMoving(this)) SnapIntoScreen();
        }
        /// <summary>每秒量一次看得見的人物（換了圖、名牌開關、立繪剛量好）：夾位置、對話框、撞牆都用最新的</summary>
        void MeasureNow() { if (++measureTick % 4 == 0 && !Toss.IsMoving(this) && !Play.Holds(this)) _ = MeasureToss(); }

        /// <summary>網頁要知道窗口哪一塊在螢幕上看得到（畫布座標），對話框才能縮進來，不被螢幕邊切掉（和 DPA 一樣）。
        /// 用看得見的人物中心所在那塊螢幕的工作區；沒變就回 null（不用再呼叫網頁）</summary>
        internal static string VisibleAreaJs(IntPtr window, double[] ins, double pageW)
        {
            if (window == IntPtr.Zero || pageW <= 0 || !Native.GetWindowRect(window, out var r)) return null;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0) return null;
            ins = ins ?? Toss.DefaultInsets;
            var c = new System.Drawing.Point((int)(r.Left + w * (ins[0] + (1 - ins[0] - ins[2]) / 2)), (int)(r.Top + h * (ins[1] + (1 - ins[1] - ins[3]) / 2)));
            var wa = FloorAt(c, System.Windows.Forms.Screen.FromHandle(window));
            double z = w / pageW;   // 畫布像素 → 實體像素
            string N(double v) => Num(Math.Round(v, 1));
            return $"setVisibleArea({N((wa.Left - r.Left) / z)}, {N((wa.Top - r.Top) / z)}, {N((wa.Right - r.Left) / z)}, {N((wa.Bottom - r.Top) / z)})";
        }
        string lastVisibleJs;
        void PushVisibleArea()
        {
            if (!ready || concealed) return;
            var js = VisibleAreaJs(hwnd, FigureInsets, pageW);
            if (js == null || js == lastVisibleJs) return;
            lastVisibleJs = js;
            Js(js);
        }

        /// <summary>tossBox() 回的 JSON（[左, 上, 右, 下]，畫布座標）→ 離四邊的比例；看不懂就 null。陪伴角色（Companion.cs）共用</summary>
        internal static double[] TossInsetsFrom(string json, double w, double h)
        {
            try
            {
                if (string.IsNullOrEmpty(json) || json == "null" || w <= 0 || h <= 0) return null;
                if (!(Store.Json.DeserializeObject(Store.Json.Deserialize<string>(json)) is object[] a) || a.Length != 4) return null;
                var v = a.Select(Convert.ToDouble).ToArray();
                double Clamp01(double x) => Math.Max(0, Math.Min(0.45, x));
                return new[] { Clamp01(v[0] / w), Clamp01(v[1] / h), Clamp01((w - v[2]) / w), Clamp01((h - v[3]) / h) };
            }
            catch { return null; }
        }
    }
}
