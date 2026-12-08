using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>每隻桌寵窗口要交給 Body 的東西（Pet、Companion 都實作；DeskPet-Lite 不分主次）</summary>
    interface IBodyOwner : ITossBody
    {
        DirectHost Host { get; }
        IntPtr Hwnd { get; }
        /// <summary>窗口關掉了（夥伴走了）；主桌寵永遠 false</summary>
        bool Gone { get; }
        bool PageReady { get; }
        double PageW { get; }
        void Js(string code);
        Task<string> Eval(string code);
        /// <summary>貼邊記在設定的哪個鍵（主桌寵 dock、夥伴 dock-&lt;key&gt;）</summary>
        string DockKey { get; }
        /// <summary>位置記在設定的哪個鍵（主桌寵 position、夥伴 origin-&lt;key&gt;）</summary>
        string PlaceKey { get; }
        /// <summary>貼邊切口按什麼記（換了角色要重新量）</summary>
        string CutTag { get; }
        /// <summary>她最近的狀態（貼著邊時跑不跑出來看這個）</summary>
        IEnumerable<(string pose, DateTime at)> DockPoses { get; }
        /// <summary>夾回螢幕用的人物範圍（離窗口四邊的比例）</summary>
        double[] SnapInsets { get; }
        /// <summary>拖完放手：記下現在的位置</summary>
        void SavePlace();
    }

    /// <summary>
    /// 每隻桌寵窗口共用的行為：能點到的區域、拖動（甩、丟出去）、右鍵選單開關、貼邊（縮進去、探出來）、滑動、夾回螢幕。
    /// 以前主桌寵（Pet.Mouse / Pet.Dock / Pet.Toss）和夥伴（Companion）各有一份一樣的，DeskPet-Lite 不分主次，合成這一份
    /// </summary>
    sealed class Body
    {
        readonly IBodyOwner o;
        public Body(IBodyOwner owner) { o = owner; }

        IntPtr hwnd => o.Hwnd;
        DirectHost Host => o.Host;

        // ---------------- 能點到的區域 ----------------
        string lastHitRects;
        /// <summary>換了圖、換了大小：下次重新量</summary>
        public void ForgetHitRects() => lastHitRects = null;
        public async Task UpdateHitRects()
        {
            if (Host == null || !o.PageReady || o.Gone || (Forms.Control.MouseButtons & Forms.MouseButtons.Left) != 0) return;
            var json = await o.Eval("hitRects()");
            if (o.Gone || json == lastHitRects || json == "null") return;
            lastHitRects = json;
            if (!(Store.Json.DeserializeObject(Store.Json.Deserialize<string>(json)) is object[] list)) return;
            var zoom = (double)Host.Width / o.PageW;   // 網頁像素 → 窗口裡的物理像素（畫布可能因為文字大小比 260 寬）
            Host.SetHitRects(list.OfType<object[]>().Where(r => r.Length == 4).Select(r => new System.Drawing.Rectangle(
                (int)Math.Floor(Convert.ToDouble(r[0]) * zoom), (int)Math.Floor(Convert.ToDouble(r[1]) * zoom),
                (int)Math.Ceiling(Convert.ToDouble(r[2]) * zoom), (int)Math.Ceiling(Convert.ToDouble(r[3]) * zoom))));
        }

        // ---------------- 拖動：換位置、甩她會生氣、放手夠快就丟出去 ----------------
        public bool Dragging { get; private set; }
        public void Drag()
        {
            if (o.Gone) return;
            var caught = Toss.Airborne(o);   // 還在半空中就被你抓住 = 接住
            Toss.Stop(o);   // 還在滑的時候又被抓起來
            o.TossMeasure();   // 放手時可能丟出去：先量看得見的範圍（拖的時候就量好了）
            Undock();
            // 甩：拖動時橫向來回反轉方向（記住這個方向上的最遠點，往回超過 18（按 100% 縮放算）算一次反轉），0.9 秒內兩次以上就算在甩（惹她生氣）
            var turn = 18 * Host.DpiScale;
            bool shook = false; double swingX = Host.Left, swingDir = 0; var swings = new List<DateTime>(); var lastShake = DateTime.MinValue;
            var trail = new List<(double t, double x, double y)>();   // 丟出去：記最近的移動，放手時算速度
            var grab = Pet.GrabOffset(hwnd);   // 位置按滑鼠算（系統放手時會推窗口，見 GrabOffset）
            // 被拎著的反應（網頁 grabbed / dragAt / dropped，使用者 2026-12-09 照 AIC）：網頁照窗口的移動算鐘擺。位置換成 DIP，最多約 80 次/秒
            var dpi = Host.DpiScale; double sentAt = -1;
            o.Js($"grabbed({(caught ? "true" : "false")})");
            EventHandler onMove = (_, __) =>
            {
                double x = Host.Left;
                var now = Toss.Now;
                var at = Pet.DraggedTo(grab);
                if (now - sentAt >= 0.012) { sentAt = now; o.Js($"dragAt({Pet.Num(Math.Round(at.x / dpi, 1))}, {Pet.Num(Math.Round(at.y / dpi, 1))})"); }
                trail.Add((now, at.x, at.y));
                if (trail.Count > 64) trail.RemoveAll(p => now - p.t > TossPhysics.SampleWindow * 2);
                if (swingDir == 0) { if (Math.Abs(x - swingX) > turn) { swingDir = x > swingX ? 1 : -1; swingX = x; } }
                else if ((x - swingX) * swingDir > 0) swingX = x;
                else if ((swingX - x) * swingDir > turn)
                {
                    swingDir = -swingDir; swingX = x;
                    swings.Add(DateTime.UtcNow);
                    swings.RemoveAll(t => (DateTime.UtcNow - t).TotalSeconds > 0.9);
                    if (swings.Count >= 2 && (DateTime.UtcNow - lastShake).TotalSeconds > 0.3) { shook = true; lastShake = DateTime.UtcNow; o.Js("shaken()"); }
                }
            };
            Host.LocationChanged += onMove;
            Dragging = true;
            try { Host.DragMove(); } catch { }
            Dragging = false;
            Host.LocationChanged -= onMove;
            if (o.Gone) return;
            o.Js("dropped()");   // 先停鐘擺，丟出去的翻滾接著演
            // 放手時夠快：丟出去（滑到停才存位置；丟出去不走「拖到邊貼邊」，撞到左右邊照「丟出去」的設定）
            Pet.UndoSystemNudge(hwnd, grab);
            var end = Pet.DraggedTo(grab);
            trail.Add((Toss.Now, end.x, end.y));
            var (vx, vy) = TossPhysics.ReleaseVelocity(trail, Toss.Now, TossPhysics.MaxSpeed * Host.DpiScale);
            if (Toss.Launch(o, vx, vy)) return;
            o.SavePlace();
            if (!shook) CheckDock();   // 甩她的時候鬆手不貼邊
            if (Dock == null) SnapIntoScreen();   // 拖到螢幕外又沒貼邊：滑回來
        }

        // ---------------- 夾回螢幕 ----------------
        public void SnapIntoScreen()
        {
            Native.GetWindowRect(hwnd, out var r);
            var (x, y) = Pet.SnapTarget(hwnd, o.SnapInsets);
            if (x == r.Left && y == r.Top) return;
            Slide(x, y);
            Store.Settings[o.PlaceKey] = new Dictionary<string, object> { ["x"] = x, ["y"] = y };
            Store.SaveSettings();
        }
        bool floorFull;
        /// <summary>全屏結束（工作列回來了）：站在工作列位置上的她滑回工作列上面</summary>
        public void WatchFloor()
        {
            var full = Native.FullscreenBounds() != null;
            if (full == floorFull) return;
            floorFull = full;
            if (!full && Dock == null && !Dragging && !o.Gone && !Toss.IsMoving(o)) SnapIntoScreen();
        }

        // ---------------- 右鍵選單 ----------------
        /// <summary>開著的右鍵選單：藏起來（全屏、快捷鍵）時一起關掉，不然桌寵藏了、選單還單獨掛在屏幕上</summary>
        public Forms.ContextMenuStrip OpenMenu { get; private set; }
        public void ShowMenu(Action<Forms.ContextMenuStrip> fill)
        {
            OpenMenu?.Close();
            var t0 = Hitch.Now;
            var menu = new Forms.ContextMenuStrip();
            fill(menu);
            Hitch.Took("做右鍵選單", t0);
            // 選單靠「程序失去焦點」來關，可桌寵窗口從不拿焦點（WS_EX_NOACTIVATE），點別的程序它收不到，選單一直掛著。
            // 開著時自己看：鼠標在選單（含展開的子選單）外面按下就關
            var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            watch.Tick += (_, ___) =>
            {
                if (Forms.Control.MouseButtons != Forms.MouseButtons.None && !MenuCovers(menu, Forms.Cursor.Position)) menu.Close();
            };
            menu.Opened += (_, ___) => watch.Start();
            Wander.Hold(o, true);   // 選單開著：她待在原地
            menu.Closed += (_, ___) =>
            {
                watch.Stop();
                Wander.Hold(o, false);
                if (OpenMenu == menu) OpenMenu = null;
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(menu.Dispose));
            };
            OpenMenu = menu;
            var t1 = Hitch.Now;
            menu.Show(Forms.Cursor.Position);
            Hitch.Took("顯示右鍵選單", t1);
        }
        static bool MenuCovers(Forms.ToolStripDropDown d, System.Drawing.Point p) =>
            d.Visible && (d.Bounds.Contains(p) || d.Items.OfType<Forms.ToolStripDropDownItem>().Any(i => i.HasDropDownItems && MenuCovers(i.DropDown, p)));

        // ---------------- 貼邊（計算的純函數在 Pet.Dock.cs） ----------------
        /// <summary>貼在哪邊："left" / "right" / null</summary>
        public string Dock { get; private set; }
        /// <summary>貼著邊、但跑出來了（AI 在幹活）</summary>
        public bool DockOut { get; private set; }
        bool dockHover, dockTucked;   // dockTucked：現在是縮著的樣子（之後換探出來不用先挪窗口）
        DateTime? dockLeaveAt, dockEnterAt;
        DateTime dockedAt = DateTime.MinValue;   // 剛拖到邊上：之前就在進行的工作不算，先縮進去給個反應，AI 有新動作再跑出來
        readonly Dictionary<string, double> dockCut = new Dictionary<string, double>();   // 切口位置（網頁像素），按 邊 + 角色 記
        /// <summary>畫布變了、DPI 變了：貼邊切口要重新量</summary>
        public void ForgetCuts() => dockCut.Clear();

        public void Undock()
        {
            if (Dock == null) return;
            Dock = null; DockOut = dockHover = dockTucked = false;
            Store.Settings.Remove(o.DockKey); Store.SaveSettings();
            o.Js("setTucked(null)");
        }
        public void CheckDock()
        {
            if (!Pet.EdgeDockEnabled || hwnd == IntPtr.Zero) return;
            Native.GetWindowRect(hwnd, out var r);
            var side = Pet.DockSide(r, hwnd, o.TossInsets);
            if (side != null) SetDock(side);
        }
        public void SetDock(string side)
        {
            if (o.Gone) return;
            Dock = side;
            dockedAt = DateTime.UtcNow;
            Store.Settings[o.DockKey] = side; Store.SaveSettings();
            DockOut = DockBusy();
            ApplyDock();
        }
        /// <summary>AI 在幹活 / 等你回答 / 剛乾完（10 秒內）：跑出來</summary>
        bool DockBusy() => Pet.DockBusy(o.DockPoses, dockedAt, DateTime.UtcNow);
        public void UpdateDock()
        {
            if (Dock == null || o.Gone) return;
            var busy = DockBusy();
            if (busy != DockOut) { DockOut = busy; dockHover = false; ApplyDock(); }
        }
        public async void ApplyDock()
        {
            var side = Dock;
            if (side == null || hwnd == IntPtr.Zero || o.Gone) return;
            Host?.ClearHitRects(); lastHitRects = null;   // 換了樣子，可點區域重新量（舊的範圍會讓她誤以為鼠標在身上，來回閃）
            Pet.After(500, () => { lastHitRects = null; _ = UpdateHitRects(); });   // 新圖換好後再量一次
            Native.GetWindowRect(hwnd, out var r);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            var wa = Forms.Screen.FromHandle(hwnd).WorkingArea;
            int y = Pet.DockClampY(r.Top, h, wa);
            int edgeX = Pet.DockEdgeX(side, w, wa);
            if (DockOut) { dockTucked = false; o.Js("setTucked(null)"); Slide(edgeX, y); return; }
            // 窗口還沒到邊上（剛拖過來鬆手 / 剛乾完活）：先整個滑到屏幕邊緣，滑完再縮進去。一次只做一個動作，不然窗口在滑、人物也在窗口裡滑，看著亂
            if (!dockTucked && (Math.Abs(r.Left - edgeX) > 1 || Math.Abs(r.Top - y) > 1))
            {
                Slide(edgeX, y);
                await Task.Delay(370);
                if (Dock != side || DockOut || o.Gone) return;
            }
            dockTucked = true;
            // 鼠標移上來：換成探出來更多的那張（edge_*_peek），切口照樣對齊屏幕邊緣（不能光把窗口往外挪，切口會露在屏幕中間）
            var peek = dockHover;
            o.Js($"setTucked({Pet.Q(side)}, {(peek ? "true" : "false")})");
            var key = side + (peek ? "-peek" : "") + o.CutTag;
            if (!dockCut.TryGetValue(key, out var cut))
            {
                await Task.Delay(450);   // 換成貼邊立繪後再量切口（圖要先載入），量過的記下來
                if (Dock != side || DockOut || dockHover != peek || o.Gone) return;
                var res = await o.Eval($"dockCut({Pet.Q(side)})");
                if (!double.TryParse(res, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cut)) return;
                dockCut[key] = cut;
            }
            if (Dock != side || DockOut || dockHover != peek || o.Gone) return;
            int tx = Pet.TuckX(side, cut, (double)w / o.PageW, wa);   // 網頁像素 → 物理像素
            Native.GetWindowRect(hwnd, out var now);
            if (Math.Abs(now.Left - tx) > 1) Slide(tx, y);
        }
        /// <summary>縮著時鼠標在露出來的那截上停 0.15 秒：探出來；移開 0.3 秒後縮回去</summary>
        public void UpdateDockHover()
        {
            if (Dock == null || DockOut || hwnd == IntPtr.Zero || o.Gone) return;
            if (Host != null && Host.HitRectCount == 0) _ = UpdateHitRects();   // 剛換了圖：馬上量能點的範圍，探出來 / 縮回去才跟得上鼠標
            bool inside = Host != null && Host.MouseOverHit;   // 只算露出來的那截（能點的區域），窗口其餘是透明的
            if (inside)
            {
                dockLeaveAt = null;
                if (dockHover) return;
                if (dockEnterAt == null) dockEnterAt = DateTime.UtcNow;   // 停一小會兒才探出來，路過不算
                else if ((DateTime.UtcNow - dockEnterAt.Value).TotalSeconds > 0.15) { dockEnterAt = null; dockHover = true; ApplyDock(); }
                return;
            }
            dockEnterAt = null;
            if (dockHover)
            {
                if (dockLeaveAt == null) dockLeaveAt = DateTime.UtcNow;
                else if ((DateTime.UtcNow - dockLeaveAt.Value).TotalSeconds > 0.3) { dockHover = false; dockLeaveAt = null; ApplyDock(); }
            }
        }

        // ---------------- 滑到某處（貼邊、夾回螢幕） ----------------
        DispatcherTimer slideTimer;
        public bool Sliding => slideTimer?.IsEnabled == true;
        public void StopSlide() => slideTimer?.Stop();
        public void Slide(int x, int y)
        {
            Native.GetWindowRect(hwnd, out var r);
            int x0 = r.Left, y0 = r.Top;
            var start = DateTime.UtcNow;
            slideTimer?.Stop();
            slideTimer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) };   // 動畫計時器用最高優先，不排在頁面消息後面（Hitch.cs）
            slideTimer.Tick += (_, __) =>
            {
                if (o.Gone) { slideTimer.Stop(); return; }
                var k = Math.Min(1, (DateTime.UtcNow - start).TotalSeconds / 0.35);
                var e = k < 0.5 ? 2 * k * k : 1 - Math.Pow(-2 * k + 2, 2) / 2;
                Native.MoveTo(hwnd, (int)(x0 + (x - x0) * e), (int)(y0 + (y - y0) * e));
                if (k >= 1) slideTimer.Stop();
            };
            slideTimer.Start();
        }
    }
}
