using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 活潑模式的走動（DeskPet-Lite，lite-modes-design.md 第 2、5 項）。什麼時候走、走哪種，由網頁決定（它知道她在不在忙）：
    /// 網頁發 { wander: "walk" | "friend" | "jump" | "stop", dir, dist, speed }，這裡負責移動視窗，走完叫網頁 wanderDone(原因)。
    /// 走路：沿著地面水平移動，到了、碰到螢幕邊、撞到別隻就停（撞到時兩隻輕輕彈開）。找朋友：走到最近那隻旁邊，到了兩隻都跳一下。
    /// 只在有人走的時候開計時器，打遊戲時不吃資源。
    /// </summary>
    /// <summary>
    /// 碰撞開關（使用者要求預留）：什麼時候會撞到別隻。之後的運動（器材、球、小遊戲……）要不要互撞，在這裡加旗標、在那段程式裡看。
    /// </summary>
    static class Collisions
    {
        /// <summary>走路時撞到別隻會彈開。使用者要的：走路直接穿過去（false）</summary>
        public static bool Walking = false;
        /// <summary>丟出去、被撞飛時互撞（Toss.cs）</summary>
        public static bool Tossed = true;
        /// <summary>停下來時和別隻重疊最多佔她身體寬的幾分之一（至少 2/3 的身體不重疊）</summary>
        public const double StopOverlapMax = 1.0 / 3;
    }

    static class Wander
    {
        /// <summary>走路速度（DIP/秒）：設定「走路速度」慢／中／快</summary>
        public static double SpeedOf(string s) => s == "slow" ? 60 : s == "fast" ? 180 : 110;
        const double BumpSpeed = 260;     // 走路撞到時彈開的速度（DIP/秒），照地面摩擦滑一小段
        const double FriendGap = 12;      // 走到朋友旁邊時留的空隙（DIP）
        const double JumpHeight = 70;     // 原地跳多高（DIP）

        sealed class Walk { public double TargetX, Speed, Until; public int Dir; public ITossBody Friend; public bool Clearing, Cuddle, Treat; public FoodWindow Food; public Action Meet; }
        const double MaxWalk = 15;        // 一趟最多走幾秒（兩隻互相找、目標一直動時也會停）
        static readonly Dictionary<ITossBody, Walk> walks = new Dictionary<ITossBody, Walk>();
        static DispatcherTimer timer;
        static double last;

        public static bool IsWalking(ITossBody b) => walks.ContainsKey(b);

        /// <summary>網頁發來的 wander 訊息</summary>
        public static void Handle(ITossBody b, Dictionary<string, object> m)
        {
            var kind = m.TryGetValue("wander", out var k) ? k as string : null;
            if (kind == "stop" && Play.IsPlaying(b)) { Play.Cancel(b, "stop"); return; }   // 玩器材時要停（AI 開始工作…）
            if (kind == "stop")
            {
                // 要停（AI 開始工作…）：正跟別隻疊在一起就先快步讓開，不然直接停
                if (walks.TryGetValue(b, out var cur) && Toss.TryRead(b, out var sm) && ClearSpot(b, sm, cur.Dir, out var cx, out var cd))
                { cur.TargetX = cx; cur.Dir = cd; cur.Friend = null; cur.Clearing = true; cur.Speed = Math.Max(cur.Speed, SpeedOf("fast") * b.TossDpi); cur.Until = Toss.Now + 3; }
                else Finish(b, "stop");
                return;
            }
            if (!Modes.IsLively || !Motion.Free(b, ridingOk: true) || Platforms.OnBalcony(b) || !Toss.TryRead(b, out var me)) { b.TossJs("wanderDone('busy')"); return; }
            if (kind == "play") { if (!Play.Start(b, m.ContainsKey("ball"))) b.TossJs("wanderDone('none')"); return; }   // 玩器材（Play.cs）；ball：被散球叫去的，先踢球
            var dpi = b.TossDpi;
            var speed = SpeedOf(m.TryGetValue("speed", out var sp) ? sp as string : null) * dpi;
            if (kind == "jump")
            {
                // 有重力才跳得回來（網頁那邊沒重力時自己原地蹦一下，不會發這個）
                var vy = -Math.Sqrt(2 * TossPhysics.Gravity * JumpHeight) * dpi;
                if (!Modes.Gravity || !Toss.Nudge(b, 0, vy)) { b.TossJs("wanderDone('busy')"); return; }
                b.TossJs("wanderDone('jumped')");
                return;
            }
            if (kind == "hopOff")
            {
                // 疊高高：站在最上面玩夠了，往旁邊跳下來（Platforms.cs）
                if (!Platforms.OnPet(b) || Platforms.Carrying(b)) { b.TossJs("wanderDone('busy')"); return; }
                var hdir = m.TryGetValue("dir", out var hd) && Convert.ToInt32(hd) < 0 ? -1 : 1;
                if (!Toss.Nudge(b, hdir * 330 * dpi, -Math.Sqrt(2 * TossPhysics.Gravity * 90) * dpi)) { b.TossJs("wanderDone('busy')"); return; }
                b.TossJs("wanderDone('jumped')");
                return;
            }
            if (kind == "tease")
            {
                // 逗貓棒（Teaser.cs）：往羽毛那邊撲
                if (!Teaser.Jump(b)) { b.TossJs("wanderDone('busy')"); return; }
                b.TossJs("wanderDone('jumped')");
                return;
            }
            if (kind == "climb")
            {
                // 自己跳上附近的視窗（設計第 6 項）：找不到夠得到的就算了
                Platforms.Scan(true);
                if (!Modes.Gravity || !TossPhysics.Climb(me, Platforms.ClimbLedges, dpi, out var cvx, out var cvy) || !Toss.Nudge(b, cvx, cvy)) { b.TossJs("wanderDone('none')"); return; }
                b.TossJs($"wanderDone('jumped')");
                return;
            }
            var floor = Toss.FloorOf(me);
            if (kind == "food")
            {
                // 餵食（Food.cs）：走到地上那份點心旁邊，到了就吃
                var f = Foods.PickFor(b, me);
                if (f == null) { b.TossJs("wanderDone('none')"); return; }
                var mcx = (me.Left + me.Right) / 2;
                var fdir = f.X >= mcx ? 1 : -1;
                var fhalf = (me.Right - me.Left) / 2;
                var ftarget = Math.Max(floor.L + fhalf, Math.Min(floor.R - fhalf, f.X - fdir * fhalf * 0.5));
                if (fdir * (ftarget - mcx) < 1) { Foods.Eat(b, f.Kind, f); b.TossJs("wanderDone('food')"); return; }   // 已經在旁邊了
                walks[b] = new Walk { Dir = fdir, Speed = speed, TargetX = ftarget, Until = Toss.Now + MaxWalk, Food = f };
                b.TossJs($"wanderDir({fdir})");
                Begin();
                return;
            }
            if (kind == "cuddle")
            {
                // 撒嬌：走到滑鼠底下那塊地旁邊蹭蹭。滑鼠要在同一塊螢幕、左右離她 80～1000（太近不用走、太遠算了）
                var c = Forms.Cursor.Position;
                var mc = (me.Left + me.Right) / 2;
                var dx = c.X - mc;
                var sameScreen = Forms.Screen.FromPoint(c).DeviceName == Forms.Screen.FromPoint(new System.Drawing.Point((int)mc, (int)me.Bottom - 2)).DeviceName;
                if (!sameScreen || Math.Abs(dx) < 80 * dpi || Math.Abs(dx) > 1000 * dpi) { b.TossJs("wanderDone('none')"); return; }
                var cdir = dx >= 0 ? 1 : -1;
                var half = (me.Right - me.Left) / 2;
                var target = Math.Max(floor.L + half, Math.Min(floor.R - half, c.X - cdir * half * 0.6));
                walks[b] = new Walk { Dir = cdir, Speed = speed, TargetX = target, Until = Toss.Now + MaxWalk, Cuddle = true };
                b.TossJs($"wanderDir({cdir})");
                Begin();
                return;
            }
            if (kind == "treat")
            {
                // 請客（Food.cs）：走到要送的那隻旁邊，到了把點心放下
                var t = Foods.TreatFor(b);
                if (t == null) { b.TossJs("wanderDone('none')"); return; }
                walks[b] = new Walk { Friend = t.Value.taker, Speed = speed, Until = Toss.Now + MaxWalk, Treat = true };
                if (!Retarget(b, me, walks[b])) { walks.Remove(b); b.TossJs("wanderDone('none')"); return; }
                b.TossJs($"wanderDir({walks[b].Dir})");
                Begin();
                return;
            }
            if (kind == "friend")
            {
                var friend = NearestFriend(b, me);
                if (friend == null) kind = "walk";   // 沒有別隻在場：隨便走走
                else
                {
                    walks[b] = new Walk { Friend = friend, Speed = speed, Until = Toss.Now + MaxWalk };
                    Retarget(b, me, walks[b]);
                    b.TossJs($"wanderDir({walks[b].Dir})");
                    Begin();
                    return;
                }
            }
            if (kind != "walk") { b.TossJs("wanderDone('busy')"); return; }
            var dir = m.TryGetValue("dir", out var d) && Convert.ToDouble(d) < 0 ? -1 : 1;
            var dist = Math.Max(30, Math.Min(600, m.TryGetValue("dist", out var ds) ? Convert.ToDouble(ds) : 150)) * dpi;
            // 那個方向沒地方走了：換個方向
            if (dir < 0 && me.Left - dist < floor.L) dir = 1;
            else if (dir > 0 && me.Right + dist > floor.R) dir = -1;
            var center = (me.Left + me.Right) / 2;
            walks[b] = new Walk { Dir = dir, Speed = speed, TargetX = center + dir * dist, Until = Toss.Now + MaxWalk };
            b.TossJs($"wanderDir({dir})");
            Begin();
        }

        /// <summary>被抓起來、被丟出去：不演完，直接停（網頁收到 wanderDone('cancel')）</summary>
        public static void Cancel(ITossBody b)
        {
            if (!walks.TryGetValue(b, out var w)) return;
            walks.Remove(b);
            b.TossJs("wanderDone('cancel')");
            w.Meet?.Invoke();
        }

        // 右鍵選單開著（使用者 2026-12-08）：她待在原地——正在走、正在玩器材的先停下，選單關掉前不接「去走走、去玩、去撿球、去吃」。
        // 賽跑中的不管（Games.cs 在帶）。選單裡選了動作（餵食…）時選單已經關了，照常會去
        static readonly HashSet<ITossBody> held = new HashSet<ITossBody>();
        public static bool IsHeld(ITossBody b) => held.Contains(b);
        public static void Hold(ITossBody b, bool on)
        {
            if (!on) { held.Remove(b); return; }
            if (RaceTrack.Runs(b)) return;
            held.Add(b);
            Finish(b, "stop");
            if (Play.IsPlaying(b)) Play.Cancel(b, "stop");
        }

        /// <summary>點心被拿走、被吃掉、收起來：正走過去的那隻停下</summary>
        public static void FoodGone(FoodWindow f)
        {
            foreach (var kv in walks.Where(kv => kv.Value.Food == f).ToList()) Finish(kv.Key, "stop");
        }

        /// <summary>這份點心已經有別隻（不是 b）在走過去了</summary>
        public static bool FoodTaken(FoodWindow f, ITossBody b) => walks.Any(kv => kv.Value.Food == f && kv.Key != b);

        static void Finish(ITossBody b, string why)
        {
            if (!walks.TryGetValue(b, out var w)) return;
            walks.Remove(b);
            b.TossJs($"wanderDone({Pet.Q(why)})");
            b.TossStopped();
            w.Meet?.Invoke();   // 閒聊前走近：不管走到了沒（被抓起來、AI 開始工作…）都開始聊
        }

        // ---- 閒聊前走近（活潑模式，像 AIC：太遠的先走過去再說；總管頁 tryPairChat → Pet.Together.cs MeetUp）----
        const double NearGap = 160;   // 兩隻之間空隙在這以內算站得近，直接聊（DIP；AIC 是中心距 320px 左右）
        const double MeetMax = 1400;  // 太遠（多半在別的螢幕那頭）就不走了，原地聊
        /// <summary>b 走到 target 旁邊；走到了、走不了、半路停下都調 done 一次</summary>
        public static void Meet(ITossBody b, ITossBody target, string speed, Action done)
        {
            if (!Modes.IsLively || walks.ContainsKey(b) || IsHeld(b) || Play.IsPlaying(b) || Toss.IsMoving(b) || !Motion.Free(b, ridingOk: true)
                || Platforms.OnBalcony(b) || !Toss.TryRead(b, out var me) || !target.TossReady || !Toss.TryRead(target, out var tm)) { done(); return; }
            if (Math.Abs((tm.Top + tm.Bottom) / 2 - (me.Top + me.Bottom) / 2) > (me.Bottom - me.Top)) { done(); return; }   // 不在同一層：原地聊
            var gap = Math.Abs((tm.Left + tm.Right) / 2 - (me.Left + me.Right) / 2) - (me.Right - me.Left) / 2 - (tm.Right - tm.Left) / 2;
            if (gap <= NearGap * b.TossDpi || gap > MeetMax * b.TossDpi) { done(); return; }
            var w = new Walk { Friend = target, Speed = SpeedOf(speed) * b.TossDpi, Until = Toss.Now + MaxWalk, Meet = done };
            if (!Retarget(b, me, w)) { done(); return; }
            walks[b] = w;
            b.TossJs($"meetWalk({w.Dir})");
            Begin();
        }

        static ITossBody NearestFriend(ITossBody b, TossPhysics.Mover me)
        {
            ITossBody best = null; double bd = double.MaxValue;
            var c = (me.Left + me.Right) / 2;
            foreach (var o in Toss.Bodies)
            {
                if (o == b || !o.TossReady || !Toss.TryRead(o, out var om)) continue;
                if (Math.Abs((om.Top + om.Bottom) / 2 - (me.Top + me.Bottom) / 2) > (me.Bottom - me.Top)) continue;   // 不在同一層（另一隻在高處、別的螢幕）
                var d = Math.Abs((om.Left + om.Right) / 2 - c);
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }

        /// <summary>找朋友：目標是她旁邊（靠我這一邊），留一點空隙</summary>
        static bool Retarget(ITossBody b, TossPhysics.Mover me, Walk w)
        {
            if (!w.Friend.TossReady || !Toss.TryRead(w.Friend, out var fm)) return false;
            double mc = (me.Left + me.Right) / 2, fc = (fm.Left + fm.Right) / 2;
            double half = (me.Right - me.Left) / 2 + (fm.Right - fm.Left) / 2 + FriendGap * b.TossDpi;
            w.TargetX = mc < fc ? fc - half : fc + half;
            w.Dir = w.TargetX >= mc ? 1 : -1;
            return true;
        }

        static void Begin()
        {
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) };
                timer.Tick += (_, __) => Tick();
            }
            if (!timer.IsEnabled) { last = Toss.Now; timer.Start(); }
        }

        static void Tick()
        {
            var now = Toss.Now;
            var dt = Math.Min(0.05, Math.Max(0, now - last));
            last = now;
            foreach (var b in walks.Keys.ToList())
            {
                if (!walks.TryGetValue(b, out var w)) continue;
                if (!Modes.IsLively || !b.TossReady || Toss.IsMoving(b) || !Toss.TryRead(b, out var m)) { Finish(b, "stop"); continue; }
                if (now > w.Until || (w.Friend != null && !Retarget(b, m, w))) { Finish(b, "stop"); continue; }
                var center = (m.Left + m.Right) / 2;
                var left = w.Dir * (w.TargetX - center);
                // 差不到 1 像素就算到了：視窗位置只能是整數，最後那零點幾像素走了也會被四捨五入吃掉，她會原地「走」到 15 秒上限
                if (left < 1) { Arrive(b, w); continue; }
                var step = Math.Min(left, w.Speed * dt);
                var floor = Toss.FloorOf(m);
                if ((w.Dir < 0 && m.Left - step < floor.L) || (w.Dir > 0 && m.Right + step > floor.R))
                {
                    // 走到螢幕邊：停的地方跟別隻疊太多就往回找空位
                    if (!w.Clearing && ClearSpot(b, m, -w.Dir, out var ex, out var ed)) { w.TargetX = ex; w.Dir = ed; w.Friend = null; w.Clearing = true; b.TossJs($"wanderDir({ed})"); continue; }
                    Finish(b, "edge"); continue;
                }
                m.X += w.Dir * step;
                // 撞到別隻（Collisions.Walking 開著才會；找朋友時，要找的那隻不算）：兩隻輕輕彈開
                var hit = !Collisions.Walking ? null : Toss.Bodies.FirstOrDefault(o => o != b && o != w.Friend && o.TossReady && Toss.TryRead(o, out var om)
                    && TossPhysics.Overlap(TossPhysics.BodyBox(m), TossPhysics.BodyBox(om))
                    && w.Dir * ((om.Left + om.Right) / 2 - (m.Left + m.Right) / 2) > 0);
                if (hit != null)
                {
                    Finish(b, "bump");
                    Toss.Nudge(b, -w.Dir * BumpSpeed * b.TossDpi, 0);
                    Toss.Nudge(hit, w.Dir * BumpSpeed * hit.TossDpi, 0);
                    hit.TossJs("greeted()");
                    continue;
                }
                Native.MoveTo(b.TossHandle, (int)Math.Round(m.X), (int)Math.Round(m.Y));
            }
            if (walks.Count == 0) timer.Stop();
        }

        static void Arrive(ITossBody b, Walk w)
        {
            if (w.Cuddle) { Finish(b, "cuddle"); return; }
            if (w.Treat) { Finish(b, "treat"); Foods.TreatArrived(b); return; }   // 請客：到了就放下，不用找空位
            if (w.Food != null)
            {
                var f = w.Food;
                Finish(b, "food");
                if (!f.Eaten && f.Resting && !Foods.IsFull(b)) Foods.Eat(b, f.Kind, f);
                return;
            }   // 撒嬌：到滑鼠旁邊就好，疊到別隻也沒關係（蹭完她自己會再走開）
            // 停的地方跟別隻疊太多（超過身體寬的 1/3）：繼續往前（前面沒地方就往回）走到空位再停
            if (Toss.TryRead(b, out var m) && ClearSpot(b, m, w.Dir, out var x, out var d))
            {
                w.TargetX = x; w.Clearing = true;
                if (d != w.Dir) { w.Dir = d; b.TossJs($"wanderDir({d})"); }
                if (w.Friend != null) { w.Friend.TossJs("greeted()"); w.Friend = null; }
                return;
            }
            if (w.Friend == null) { Finish(b, w.Clearing ? "stop" : "arrived"); return; }
            Finish(b, "met");
            w.Friend.TossJs("greeted()");   // 朋友也回應一下（跳一下）
        }

        /// <summary>她現在站的地方和別隻疊太多嗎？是的話找最近的空位（先往 dir 那邊找，沒有再往另一邊），
        /// 回傳 true 和要走到的中心 x、方向</summary>
        static bool ClearSpot(ITossBody b, TossPhysics.Mover m, int dir, out double targetX, out int targetDir)
        {
            targetX = 0; targetDir = dir;
            var others = new List<TossPhysics.Rect>();
            foreach (var o in Toss.Bodies)
                if (o != b && o.TossReady && !Platforms.Stacked(b, o) && Toss.TryRead(o, out var om)) others.Add(TossPhysics.VisibleBox(om));   // 疊在頭上的那隻不算擠
            double w = m.Right - m.Left, allowed = w * Collisions.StopOverlapMax;
            var top = m.Top; var bottom = m.Bottom;
            bool Crowded(double left) => others.Any(r => r.T < bottom && top < r.B && Math.Min(r.R, left + w) - Math.Max(r.L, left) > allowed);
            if (!Crowded(m.Left)) return false;
            var floor = Toss.FloorOf(m);
            double stepPx = 4 * b.TossDpi;
            foreach (var d in new[] { dir == 0 ? 1 : dir, dir == 0 ? -1 : -dir })
                for (double shift = stepPx; ; shift += stepPx)
                {
                    var left = m.Left + d * shift;
                    if (left < floor.L || left + w > floor.R) break;
                    if (!Crowded(left)) { targetX = left + w / 2 + d * stepPx; targetDir = d; return true; }
                }
            return false;   // 整個螢幕都擠滿了：就停這裡
        }

        // ---------------- 滑鼠（活潑模式）：她會看滑鼠那邊；滑鼠在頭上來回摸就是摸頭 ----------------

        /// <summary>每隻一份，80 毫秒看一次滑鼠</summary>
        public sealed class MouseWatch
        {
            readonly ITossBody b;
            double lookSent = double.NaN;
            int lastX = int.MinValue, lastDir;
            readonly List<double> turns = new List<double>();
            double rubCool;
            public MouseWatch(ITossBody body) { b = body; }

            public void Tick(bool dragging)
            {
                if (!Modes.IsLively || dragging || !b.TossReady || !Toss.TryRead(b, out var m)) { Look(0); lastX = int.MinValue; turns.Clear(); return; }
                var c = Forms.Cursor.Position;
                double w = m.Right - m.Left, h = m.Bottom - m.Top, cx = (m.Left + m.Right) / 2, cy = (m.Top + m.Bottom) / 2;
                // 看滑鼠：滑鼠在她左右一段距離內、高度差不多時，往那邊歪一點
                double reach = 420 * b.TossDpi, dx = c.X - cx;
                var look = Math.Abs(dx) < reach && Math.Abs(c.Y - cy) < h * 1.2 && Math.Abs(dx) > w * 0.3 ? Math.Max(-1, Math.Min(1, dx / (reach * 0.6))) : 0;
                Look(Math.Round(look * 4) / 4);
                // 摸頭：滑鼠在頭那一截（人物上面 35%）左右來回，1.5 秒內折返 4 次
                bool onHead = Forms.Control.MouseButtons == Forms.MouseButtons.None && c.X >= m.Left && c.X <= m.Right && c.Y >= m.Top && c.Y <= m.Top + h * 0.35;
                var now = Toss.Now;
                if (!onHead) { lastX = int.MinValue; turns.Clear(); return; }
                if (lastX != int.MinValue && Math.Abs(c.X - lastX) >= 4 * b.TossDpi)
                {
                    var dir = Math.Sign(c.X - lastX);
                    if (lastDir != 0 && dir != lastDir) turns.Add(now);
                    lastDir = dir;
                }
                lastX = c.X;
                turns.RemoveAll(t => now - t > 1.5);
                if (turns.Count >= 4 && now > rubCool)
                {
                    rubCool = now + 3;
                    turns.Clear();
                    b.TossJs("rubbed()");
                    Mood.Petted(b);
                    Wallet.Reward("pat");
                }
            }

            void Look(double v)
            {
                if (v == lookSent) return;
                lookSent = v;
                b.TossJs($"lookAt({Pet.Num(v)})");
            }
        }
    }
}
