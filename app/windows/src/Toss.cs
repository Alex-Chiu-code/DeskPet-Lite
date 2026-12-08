using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>能被丟、能被撞的桌寵視窗：主桌寵（Pet.Toss.cs）和陪伴角色（Companion.cs）</summary>
    interface ITossBody
    {
        IntPtr TossHandle { get; }
        double TossDpi { get; }
        /// <summary>現在能動：視窗開著、沒藏起來、沒貼邊、沒在離開</summary>
        bool TossReady { get; }
        void TossJs(string code);
        /// <summary>停下來了：存位置</summary>
        void TossStopped();
        /// <summary>丟到左右邊、設定是貼邊：貼過去</summary>
        void TossDock(string side);
        /// <summary>看得見的人物離視窗四邊多遠（左、上、右、下，佔視窗寬高的比例）；還沒量過是 null</summary>
        double[] TossInsets { get; }
        /// <summary>請網頁重新量一次看得見的範圍（非同步，量好存進 TossInsets）</summary>
        void TossMeasure();
    }

    /// <summary>
    /// 丟出去（DeskPet-Lite）：放手後照摩擦力滑到停，撞牆反彈或貼邊，撞到別隻會把她撞開。
    /// 計算在 TossPhysics（純函數），這裡管計時器和視窗。只有在滑的時候才開計時器，全部停下就關掉（打遊戲時不吃資源）。
    /// 物理放外殼而不是網頁層：每一幀都要移動視窗，走網頁訊息會延遲。網頁只在開始、被撞、停下時各收一次（傾斜、表情）。
    /// </summary>
    static class Toss
    {
        // ---- 設定 ----
        public static bool Enabled => !(Store.Settings.TryGetValue("toss", out var v) && v is bool b && !b);
        public static string Floor => Store.Settings.TryGetValue("tossFloor", out var v) && v is string s && (s == "ice" || s == "carpet") ? s : "wood";
        public static string Edge => Store.Settings.TryGetValue("tossEdge", out var v) && v as string == "dock" ? "dock" : "bounce";
        /// <summary>飛出去時的樣子：tumble 東倒西歪（跟著速度翻轉，慢下來晃幾下回正，預設）/ lean 微微傾斜</summary>
        public static string Spin => Store.Settings.TryGetValue("tossSpin", out var v) && v as string == "lean" ? "lean" : "tumble";
        static string TumbleJs => Spin == "tumble" ? "true" : "false";
        // 還沒量過看得見的範圍時先用這個（一般立繪大約的透明邊）
        internal static readonly double[] DefaultInsets = { 0.1, 0.15, 0.1, 0.02 };
        static bool DockSides => Edge == "dock" && Pet.EdgeDockEnabled;

        static readonly Stopwatch clock = Stopwatch.StartNew();
        public static double Now => clock.Elapsed.TotalSeconds;

        static readonly List<ITossBody> bodies = new List<ITossBody>();
        static readonly Dictionary<ITossBody, TossPhysics.Mover> moving = new Dictionary<ITossBody, TossPhysics.Mover>();
        static readonly Dictionary<ITossBody, double> bumpedAt = new Dictionary<ITossBody, double>();
        static readonly HashSet<(ITossBody, ITossBody)> overlapping = new HashSet<(ITossBody, ITossBody)>();   // 丟出去時已經疊著的：分開前不算撞
        static List<TossPhysics.Screen> screens = new List<TossPhysics.Screen>();
        static DispatcherTimer timer;
        static double last;

        public static void Register(ITossBody b) { if (!bodies.Contains(b)) bodies.Add(b); }
        public static void Unregister(ITossBody b)
        {
            bodies.Remove(b); moving.Remove(b); bumpedAt.Remove(b); wheelFly.Remove(b); slamming.Remove(b);
            Games.Forget(b);
            overlapping.RemoveWhere(p => p.Item1 == b || p.Item2 == b);
        }
        public static bool IsMoving(ITossBody b) => moving.ContainsKey(b);
        /// <summary>登記過的每一隻（活潑模式找朋友、走路撞到用）</summary>
        public static IReadOnlyList<ITossBody> Bodies => bodies;
        public static bool TryRead(ITossBody b, out TossPhysics.Mover m) => Read(b, out m);
        /// <summary>這一隻站的那塊螢幕的地面範圍（實體像素）</summary>
        public static TossPhysics.Rect FloorOf(TossPhysics.Mover m)
        {
            RefreshScreensSoon();
            return TossPhysics.Nearest(screens, (m.Left + m.Right) / 2, (m.Top + m.Bottom) / 2).Work;
        }

        /// <summary>腳陷到地面以下（換角色那一下量到的範圍不準、落地時站低了；換了圖腳的位置不同）：拉回地面上。
        /// 每 0.25 秒問一次，兩種模式都管；在動、在走、在拖、貼邊、藏起來的不管。底下接著別的螢幕時不算陷下去</summary>
        public static void KeepAboveFloor(ITossBody b)
        {
            if (!b.TossReady || moving.ContainsKey(b) || Wander.IsWalking(b) || Play.IsPlaying(b) || RaceTrack.Runs(b) || Motion.Scripted(b) || !Read(b, out var m)) return;
            if (Gravity && b.TossInsets == null) return;   // 活潑模式：剛出來還沒量到人物範圍，照預設範圍拉會一下跳到地上（使用者 2026-12-08）；陪伴模式照舊
            RefreshScreensSoon();
            var floor = TossPhysics.Nearest(screens, (m.Left + m.Right) / 2, (m.Top + m.Bottom) / 2).Work;
            if (!TossPhysics.Grounded(m, screens) || m.Bottom <= floor.B + 1) return;
            Native.MoveTo(b.TossHandle, (int)Math.Round(m.X), (int)Math.Round(m.Y - (m.Bottom - floor.B)));
            b.TossStopped();
        }

        /// <summary>存位置時一起記：她是不是站在地上（重開時放回地上用，見 Reground）</summary>
        public static bool OnFloor(ITossBody b)
        {
            if (!Read(b, out var m)) return false;
            RefreshScreensSoon();
            return TossPhysics.Grounded(m, screens);
        }
        /// <summary>存著的位置（settings 裡的 {x, y, floor}）記的是不是站在地上</summary>
        public static bool SavedOnFloor(string key) =>
            Store.Settings.TryGetValue(key, out var v) && v is Dictionary<string, object> d && d.TryGetValue("floor", out var f) && f is bool fb && fb;
        /// <summary>重開後：上次站在地上的放回地上。窗口剛開時尺寸、量到的人物範圍都還不是最後的，按那時夾的位置會浮在半空；
        /// 量到人物範圍（insets）才做。回傳 true = 做完了（不用再叫）</summary>
        public static bool Reground(ITossBody b)
        {
            if (b.TossInsets == null) return false;
            if (!b.TossReady || moving.ContainsKey(b) || Wander.IsWalking(b) || Motion.Scripted(b) || !Read(b, out var m)) return false;
            var floor = FloorOf(m);
            var dy = floor.B - m.Bottom;
            if (Gravity && dy > 0) return true;   // 活潑模式：在地面上方的不瞬移，讓 Settle 自由落體掉下去（使用者 2026-12-08）；陷到地下的照樣拉上來
            if (Math.Abs(dy) >= 1) Native.MoveTo(b.TossHandle, (int)Math.Round(m.X), (int)Math.Round(m.Y + dy));
            b.TossStopped();
            return true;
        }

        /// <summary>輕輕推一下（活潑模式走路撞到、跳）：不演「被丟出去」，照物理滑或飛，停下時照常存位置</summary>
        public static bool Nudge(ITossBody b, double vx, double vy)
        {
            if (!b.TossReady || moving.ContainsKey(b) || RaceTrack.Runs(b) || !Read(b, out var m)) return false;
            Motion.Take(b, Motion.By.Toss, "bumped");   // 在玩器材時被推：先下來（Motion.cs）
            m.Vx = vx; m.Vy = vy;
            RefreshScreens();
            moving[b] = m;
            Start();
            return true;
        }
        // ---- 滾輪運球（使用者 2026-12-09 選的 AIC 功能 3）：在她身上滾滾輪 ----
        // 往上滾：直直往上飛；在空中再往上滾，再推一把（越滾越高，有上限）。在空中往下滾：直直被壓下去，落地摔得頭暈。
        // 上下滾來滾去就像拍籃球。只在活潑模式、有重力時；陪伴模式什麼都不做。不動好感度、不記小本子
        const double WheelLaunch = 1250, WheelBoost = 450, WheelMaxUp = 2400, WheelSlam = 1800;   // DIP/秒（重力 3000：起飛約 260 DIP 高）
        static readonly HashSet<ITossBody> wheelFly = new HashSet<ITossBody>(), slamming = new HashSet<ITossBody>();
        /// <summary>dir：+1 往上滾、-1 往下滾。回傳她怎麼了：fly 起飛／boost 再推一把／slam 被壓下去／null 沒反應</summary>
        public static string Wheel(ITossBody b, int dir)
        {
            if (!Gravity || !Modes.IsLively || !b.TossReady || RaceTrack.Runs(b)) return null;
            var dpi = b.TossDpi;
            if (moving.TryGetValue(b, out var m))
            {
                if (dir > 0)
                {
                    if (!wheelFly.Contains(b) || slamming.Contains(b)) return null;   // 被丟出去、被撞飛的不算；壓下去的路上不能再拉起來
                    m.Vy = Math.Max(-WheelMaxUp * dpi, Math.Min(m.Vy, 0) - WheelBoost * dpi);
                    moving[b] = m;
                    return "boost";
                }
                if (slamming.Contains(b)) return null;
                m.Vx = 0; m.Vy = Math.Max(m.Vy, 0) + WheelSlam * dpi;
                moving[b] = m;
                wheelFly.Remove(b); slamming.Add(b);
                return "slam";
            }
            if (dir < 0 || !Motion.Free(b, ridingOk: true) || Platforms.OnBalcony(b)) return null;
            if (!Nudge(b, 0, -WheelLaunch * dpi)) return null;
            wheelFly.Add(b);
            return "fly";
        }

        /// <summary>現在的模式有重力（活潑模式預設有，Modes.cs）</summary>
        static bool Gravity => Modes.Gravity;
        static double G(ITossBody b) => Gravity ? TossPhysics.Gravity * b.TossDpi : 0;
        static double SettleOf(ITossBody b) => TossPhysics.SettleSpeed * b.TossDpi;

        /// <summary>有重力時：停在半空中（剛放手、剛切到活潑模式、剛出場）的掉下來。呼叫的地方每 0.25 秒問一次；
        /// 已經在動、在拖、在滑回螢幕的不管。回傳 true = 開始掉了</summary>
        public static bool Settle(ITossBody b)
        {
            if (!Gravity || !b.TossReady || moving.ContainsKey(b) || Platforms.IsRiding(b) || Play.IsPlaying(b) || RaceTrack.Runs(b) || Motion.Scripted(b) || !Read(b, out var m)) return false;   // 賽跑中：跑道錯開懸在半空，不掉
            if (b.TossInsets == null) return false;   // 剛出來還沒量到人物範圍：先別掉（照預設範圍算會掉錯高度，量好後又一下跳到地上）
            RefreshScreensSoon();
            if (TossPhysics.Grounded(m, screens)) return false;
            if (TossPhysics.OnLedge(m, Platforms.Ledges) >= 0) { Platforms.TryRide(b); return false; }   // 站在視窗頂上（例如重開後）：跟著那個視窗
            moving[b] = m;
            Start();
            return true;
        }

        /// <summary>放手：速度（實體像素/秒）夠快就丟出去，回傳 true（停下時才存位置）；不夠快回傳 false，照原本放手處理</summary>
        public static bool Launch(ITossBody b, double vx, double vy)
        {
            if (!b.TossReady) return false;
            Motion.Take(b, Motion.By.Toss);
            var dpi = b.TossDpi;
            var speed = Math.Sqrt(vx * vx + vy * vy);
            // 有重力：沒丟（太慢或關了丟出去）就是放手掉下來；本來就站在地上才照原本放手處理。放在器材上方：玩起來（Play.DropOn）
            if (!Enabled || speed / dpi < TossPhysics.MinThrow)
            {
                if (Play.DropOn(b)) return true;
                if (!Gravity) { Platforms.TryRide(b); return false; }   // 沒重力：放在陽台上就站上去（Balcony.cs）
                var fell = Settle(b);
                if (fell) Released(b, false);   // 從高處放手掉下去：落地太重也會暈
                return fell;
            }
            if (!Read(b, out var m)) return false;
            m.Vx = vx; m.Vy = vy;
            RefreshScreens();
            foreach (var o in bodies) if (o != b && o.TossReady && !Play.Holds(o)) o.TossMeasure();   // 等一下可能被撞到：先量好她們看得見的範圍
            moving[b] = m;
            foreach (var o in bodies)
                if (o != b && o.TossReady && Read(o, out var om) && TossPhysics.Overlap(TossPhysics.BodyBox(m), TossPhysics.BodyBox(om))) overlapping.Add(Pair(b, o));
            var decel = TossPhysics.Friction(Floor) * dpi;
            var hard = speed / dpi >= TossPhysics.HardThrow;
            var up = Gravity && -vy / dpi >= FlyUp;
            Released(b, up);
            var rise = up ? -vy / G(b) : 0;   // 往上飛到最高點要幾秒（網頁照這個轉一圈）
            b.TossJs($"tossed({Pet.Num(Math.Round(TossPhysics.Lean(vx, dpi), 2))}, {Pet.Num(Math.Round(TossPhysics.StopTime(speed, decel), 2))}, {(hard ? "true" : "false")}, {Pet.Num(Math.Round(vx / dpi))}, {TumbleJs}, {Pet.Num(Math.Round(rise, 2))})");
            Start();
            return true;
        }

        /// <summary>又被抓起來（開始拖）：停下，不存位置（拖完會存）</summary>
        public static void Stop(ITossBody b) => Motion.Take(b, Motion.By.None);
        /// <summary>只停丟出去這一段（Motion.Take 用）</summary>
        internal static void Halt(ITossBody b) { Forget(b); if (moving.Remove(b)) b.TossJs("tossEnd()"); }

        // ---- 被你放手之後（使用者 2026-12-09 照 AIC 加的反應；只在活潑模式有重力時）----
        // 往上甩夠快 = 飛高高：網頁演開心、轉一圈，到最高點（flyTop）、落地（landed）各說一句。
        // 從高處掉下來、丟出去落地太重：landed 帶著落地的速度，網頁決定要不要暈。還在空中被抓住 = 接住（Airborne，Body.Drag 問）。
        // 只演表情和台詞，不動好感度、不記小本子
        const double FlyUp = 1200;   // 往上的速度（DIP/秒）超過這個算飛高高（重力 3000：飛約 240 DIP 高）
        static readonly HashSet<ITossBody> released = new HashSet<ITossBody>(), flyUp = new HashSet<ITossBody>();
        static readonly Dictionary<ITossBody, double> impact = new Dictionary<ITossBody, double>();   // 這一趟落地（撞到地、視窗頂）最重的那下，DIP/秒
        static void Released(ITossBody b, bool up)
        {
            released.Add(b); impact[b] = 0;
            if (up) flyUp.Add(b); else flyUp.Remove(b);
        }
        static void Forget(ITossBody b) { released.Remove(b); flyUp.Remove(b); impact.Remove(b); }
        /// <summary>被你丟出去、滾輪拍起來，現在還在半空中（沒站在地上、視窗頂上）</summary>
        public static bool Airborne(ITossBody b) =>
            Gravity && moving.TryGetValue(b, out var m) && (released.Contains(b) || wheelFly.Contains(b)) && !TossPhysics.Standing(m, screens, Platforms.Ledges);

        static void Start()
        {
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(10) };
                timer.Tick += (_, __) => Tick();
            }
            if (!timer.IsEnabled) { last = Now; timer.Start(); }
        }

        /// <summary>每 0.5 秒最多重算一次螢幕範圍（走路、0.25 秒一次的掉落檢查用；丟出去時照舊每次重算）</summary>
        static double screensAt = -1;
        static void RefreshScreensSoon() { if (Now - screensAt > 0.5) RefreshScreens(); }
        static void RefreshScreens()
        {
            screensAt = Now;
            var fs = Native.FullscreenBounds();   // 全屏的那塊螢幕：地板是螢幕底（Pet.Floor）
            screens = Forms.Screen.AllScreens.Select(s => new TossPhysics.Screen(R(s.Bounds), R(Pet.Floor(s, fs)))).ToList();
        }
        static TossPhysics.Rect R(System.Drawing.Rectangle r) => new TossPhysics.Rect(r.Left, r.Top, r.Right, r.Bottom);

        static bool Read(ITossBody b, out TossPhysics.Mover m)
        {
            m = default;
            var h = b.TossHandle;
            if (h == IntPtr.Zero || !Native.GetWindowRect(h, out var r)) return false;
            m.X = r.Left; m.Y = r.Top; m.W = r.Right - r.Left; m.H = r.Bottom - r.Top;
            var ins = b.TossInsets ?? DefaultInsets;
            m.IL = ins[0]; m.IT = ins[1]; m.IR = ins[2]; m.IB = ins[3];
            return true;
        }
        static (ITossBody, ITossBody) Pair(ITossBody a, ITossBody b) => bodies.IndexOf(a) < bodies.IndexOf(b) ? (a, b) : (b, a);

        /// <summary>速度變了（撞牆、撞人）：告訴網頁新的水平速度和還要滑多久，東倒西歪的轉法跟著變</summary>
        static void Kick(ITossBody b, TossPhysics.Mover m)
        {
            var d = b.TossDpi;
            b.TossJs($"tossVel({Pet.Num(Math.Round(m.Vx / d))}, {Pet.Num(Math.Round(TossPhysics.StopTime(m.Speed, TossPhysics.Friction(Floor) * d), 2))})");
        }

        static void Tick()
        {
            var now = Now;
            var dt = Math.Min(0.05, Math.Max(0, now - last));   // 卡了一下（例如系統忙）也不一次跳太遠
            last = now;
            var dockSides = DockSides;
            var floor = TossPhysics.Friction(Floor);
            var stopped = new List<(ITossBody b, string side)>();
            var ledges = Gravity ? Platforms.Ledges : null;   // 視窗頂邊（0.25 秒找一次）

            foreach (var b in moving.Keys.ToList())
            {
                if (!b.TossReady) { stopped.Add((b, null)); continue; }
                var m = moving[b];
                // 視窗被別的程式碼挪了或改了大小（滑到縮放不同的螢幕、換人物大小）：照實際的接著算
                if (Read(b, out var cur))
                {
                    m.W = cur.W; m.H = cur.H; m.IL = cur.IL; m.IT = cur.IT; m.IR = cur.IR; m.IB = cur.IB;
                    if (Math.Abs(cur.X - Math.Round(m.X)) > 2 || Math.Abs(cur.Y - Math.Round(m.Y)) > 2) { m.X = cur.X; m.Y = cur.Y; }
                }
                var vx0 = m.Vx; var vy0 = m.Vy;
                var side = TossPhysics.Advance(ref m, dt, floor * b.TossDpi, screens, dockSides, G(b), SettleOf(b), ledges);
                moving[b] = m;
                if (released.Contains(b))
                {
                    if (vy0 > 0 && m.Vy <= 0) impact[b] = Math.Max(impact.TryGetValue(b, out var im) ? im : 0, vy0 / b.TossDpi);   // 往下掉時被地面、視窗頂擋住
                    if (vy0 < 0 && m.Vy >= 0 && flyUp.Remove(b)) b.TossJs("flyTop()");   // 飛到最高點
                }
                if (side == null && Math.Sign(m.Vx) == -Math.Sign(vx0) && vx0 != 0) Kick(b, m);   // 撞左右牆反彈：網頁跟著反方向轉
                Native.MoveTo(b.TossHandle, (int)Math.Round(m.X), (int)Math.Round(m.Y));
                if (side != null) stopped.Add((b, side));
            }

            // 互撞：每隻在滑的和其他每一隻（停著的也算）。Collisions.Tossed 關著就互相穿過
            foreach (var a in moving.Keys.ToList())
            {
                if (!Collisions.Tossed) break;
                if (stopped.Any(s => s.b == a)) continue;
                foreach (var o in bodies.ToList())
                {
                    if (o == a || !o.TossReady || stopped.Any(s => s.b == o) || RaceTrack.Runs(o)) continue;   // 賽跑中的不撞（跑道由 Games 帶著）
                    var ma = moving[a];
                    var oMoving = moving.TryGetValue(o, out var mo);
                    if (!oMoving && !Read(o, out mo)) continue;
                    var key = Pair(a, o);
                    if (overlapping.Contains(key))
                    {
                        if (!TossPhysics.Overlap(TossPhysics.BodyBox(ma), TossPhysics.BodyBox(mo))) overlapping.Remove(key);
                        continue;
                    }
                    if (!TossPhysics.Collide(ref ma, ref mo)) continue;
                    // 被撞的優先：在玩器材、在走路、站在視窗上的先停下（使用者 2026-12-08：不然器材和撞飛兩邊搶著挪視窗，一直抖）
                    if (!oMoving) Motion.Take(o, Motion.By.Toss, "bumped");
                    moving[a] = ma; moving[o] = mo;
                    Kick(a, ma);
                    Native.MoveTo(a.TossHandle, (int)Math.Round(ma.X), (int)Math.Round(ma.Y));
                    Native.MoveTo(o.TossHandle, (int)Math.Round(mo.X), (int)Math.Round(mo.Y));
                    if (!bumpedAt.TryGetValue(o, out var at) || now - at > 0.4)
                    {
                        bumpedAt[o] = now;
                        var od = o.TossDpi;
                        o.TossJs($"bumped({Pet.Num(Math.Round(TossPhysics.Lean(mo.Vx, od), 2))}, {Pet.Num(Math.Round(TossPhysics.StopTime(mo.Speed, floor * od), 2))}, {Pet.Num(Math.Round(mo.Vx / od))}, {TumbleJs})");
                    }
                    else Kick(o, mo);
                }
            }

            // 停了：沒重力時速度歸零；有重力時還要站在地上（拋到最高點那一下速度也可能剛好是零）
            foreach (var kv in moving.ToList())
                if (kv.Value.Speed <= 0 && (!Gravity || TossPhysics.Standing(kv.Value, screens, ledges)) && !stopped.Any(s => s.b == kv.Key)) stopped.Add((kv.Key, null));
            foreach (var (b, side) in stopped)
            {
                if (!moving.Remove(b)) continue;
                overlapping.RemoveWhere(p => p.Item1 == b || p.Item2 == b);
                b.TossJs("tossEnd()");
                if (released.Contains(b)) { var hit = impact.TryGetValue(b, out var im) ? im : 0; Forget(b); b.TossJs($"landed({Pet.Num(Math.Round(hit))})"); }
                wheelFly.Remove(b);
                if (slamming.Remove(b)) b.TossJs("slammed()");   // 被滾輪壓下去、落地了：頭暈
                Platforms.TryRide(b);   // 落在視窗頂上、陽台上：之後跟著它動（沒重力時只看陽台）
                b.TossStopped();
                if (side != null) b.TossDock(side);
            }
            if (moving.Count == 0) timer.Stop();
        }
    }
}
