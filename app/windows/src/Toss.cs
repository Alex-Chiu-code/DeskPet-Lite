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
            bodies.Remove(b); moving.Remove(b); bumpedAt.Remove(b);
            overlapping.RemoveWhere(p => p.Item1 == b || p.Item2 == b);
        }
        public static bool IsMoving(ITossBody b) => moving.ContainsKey(b);

        /// <summary>放手：速度（實體像素/秒）夠快就丟出去，回傳 true（停下時才存位置）；不夠快回傳 false，照原本放手處理</summary>
        public static bool Launch(ITossBody b, double vx, double vy)
        {
            if (!Enabled || !b.TossReady) return false;
            var dpi = b.TossDpi;
            var speed = Math.Sqrt(vx * vx + vy * vy);
            if (speed / dpi < TossPhysics.MinThrow) return false;
            if (!Read(b, out var m)) return false;
            m.Vx = vx; m.Vy = vy;
            RefreshScreens();
            moving[b] = m;
            foreach (var o in bodies)
                if (o != b && o.TossReady && Read(o, out var om) && TossPhysics.Overlap(TossPhysics.BodyBox(m), TossPhysics.BodyBox(om))) overlapping.Add(Pair(b, o));
            var decel = TossPhysics.Friction(Floor) * dpi;
            var hard = speed / dpi >= TossPhysics.HardThrow;
            b.TossJs($"tossed({Pet.Num(Math.Round(TossPhysics.Lean(vx, dpi), 2))}, {Pet.Num(Math.Round(TossPhysics.StopTime(speed, decel), 2))}, {(hard ? "true" : "false")})");
            Start();
            return true;
        }

        /// <summary>又被抓起來（開始拖）：停下，不存位置（拖完會存）</summary>
        public static void Stop(ITossBody b)
        {
            if (!moving.Remove(b)) return;
            b.TossJs("tossEnd()");
        }

        static void Start()
        {
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(10) };
                timer.Tick += (_, __) => Tick();
            }
            if (!timer.IsEnabled) { last = Now; timer.Start(); }
        }

        static void RefreshScreens() =>
            screens = Forms.Screen.AllScreens.Select(s => new TossPhysics.Screen(R(s.Bounds), R(s.WorkingArea))).ToList();
        static TossPhysics.Rect R(System.Drawing.Rectangle r) => new TossPhysics.Rect(r.Left, r.Top, r.Right, r.Bottom);

        static bool Read(ITossBody b, out TossPhysics.Mover m)
        {
            m = default;
            var h = b.TossHandle;
            if (h == IntPtr.Zero || !Native.GetWindowRect(h, out var r)) return false;
            m.X = r.Left; m.Y = r.Top; m.W = r.Right - r.Left; m.H = r.Bottom - r.Top;
            return true;
        }
        static (ITossBody, ITossBody) Pair(ITossBody a, ITossBody b) => bodies.IndexOf(a) < bodies.IndexOf(b) ? (a, b) : (b, a);

        static void Tick()
        {
            var now = Now;
            var dt = Math.Min(0.05, Math.Max(0, now - last));   // 卡了一下（例如系統忙）也不一次跳太遠
            last = now;
            var dockSides = DockSides;
            var floor = TossPhysics.Friction(Floor);
            var stopped = new List<(ITossBody b, string side)>();

            foreach (var b in moving.Keys.ToList())
            {
                if (!b.TossReady) { stopped.Add((b, null)); continue; }
                var m = moving[b];
                // 視窗被別的程式碼挪了或改了大小（滑到縮放不同的螢幕、換人物大小）：照實際的接著算
                if (Read(b, out var cur))
                {
                    m.W = cur.W; m.H = cur.H;
                    if (Math.Abs(cur.X - Math.Round(m.X)) > 2 || Math.Abs(cur.Y - Math.Round(m.Y)) > 2) { m.X = cur.X; m.Y = cur.Y; }
                }
                var side = TossPhysics.Advance(ref m, dt, floor * b.TossDpi, screens, dockSides);
                moving[b] = m;
                Native.MoveTo(b.TossHandle, (int)Math.Round(m.X), (int)Math.Round(m.Y));
                if (side != null) stopped.Add((b, side));
            }

            // 互撞：每隻在滑的和其他每一隻（停著的也算）
            foreach (var a in moving.Keys.ToList())
            {
                if (stopped.Any(s => s.b == a)) continue;
                foreach (var o in bodies.ToList())
                {
                    if (o == a || !o.TossReady || stopped.Any(s => s.b == o)) continue;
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
                    moving[a] = ma; moving[o] = mo;
                    Native.MoveTo(a.TossHandle, (int)Math.Round(ma.X), (int)Math.Round(ma.Y));
                    Native.MoveTo(o.TossHandle, (int)Math.Round(mo.X), (int)Math.Round(mo.Y));
                    if (!bumpedAt.TryGetValue(o, out var at) || now - at > 0.4)
                    {
                        bumpedAt[o] = now;
                        var od = o.TossDpi;
                        o.TossJs($"bumped({Pet.Num(Math.Round(TossPhysics.Lean(mo.Vx, od), 2))}, {Pet.Num(Math.Round(TossPhysics.StopTime(mo.Speed, floor * od), 2))})");
                    }
                }
            }

            foreach (var kv in moving.ToList()) if (kv.Value.Speed <= 0 && !stopped.Any(s => s.b == kv.Key)) stopped.Add((kv.Key, null));
            foreach (var (b, side) in stopped)
            {
                if (!moving.Remove(b)) continue;
                overlapping.RemoveWhere(p => p.Item1 == b || p.Item2 == b);
                b.TossJs("tossEnd()");
                b.TossStopped();
                if (side != null) b.TossDock(side);
            }
            if (moving.Count == 0) timer.Stop();
        }
    }
}
