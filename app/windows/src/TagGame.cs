using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace CrossPet
{
    /// <summary>
    /// 鬼抓人（右鍵「大家一起 ▸ 鬼抓人」，只在活潑模式；使用者 2026-12-09 選的 AIC 功能 8）。
    /// 畫面上挑最多三隻（同一塊螢幕），先下到地面，一隻當鬼：鬼追最近的那隻，其他的往反方向跑，碰到螢幕邊就折回來；
    /// 被碰到的換當鬼（剛被抓的愣 1.2 秒才能動，不會馬上抓回去）。玩 25 秒結束，大家累但開心。
    /// 跑的時候是 Motion.By.Tag 在帶她：你一抓、她被撞，她就不玩了（剩不到兩隻就結束）；AI 開始工作不打斷（最多 25 秒）。只在玩的時候開計時器。
    /// 不自己開始（AIC 會偶爾自己玩起來；我們只在你叫的時候玩）。不動好感度、不記小本子。
    /// </summary>
    static class TagGame
    {
        const int MaxPlayers = 3;
        const double Length = 25;                         // 玩幾秒
        const double ItSpeed = 230, RunSpeed = 195;       // DIP/秒（鬼快一點）
        const double DropSpeed = 500;                     // 下到地面多快
        const double Reach = 45;                          // 鬼的中心離對方多近算抓到（DIP）
        const double FleeFar = 420;                       // 離鬼這麼遠就照原方向跑，不必一直轉頭
        const double Margin = 70;                         // 離螢幕邊多近就折回來（DIP）
        const double StartPause = 1.5, CaughtPause = 1.2;
        // 被逼到螢幕邊（使用者 2026-12-09：以前在邊上左右來回抽搐）：愣住喊一聲「糟了、沒路了」，再從鬼旁邊衝過去
        const double CornerPause = 0.7, DashTime = 1.1, DashSpeed = 270;

        sealed class P { public double X, Y, Floor, Pause, Dash; public int Dir; public bool Cornered; }
        static readonly Dictionary<ITossBody, P> players = new Dictionary<ITossBody, P>();
        static ITossBody it;
        static TossPhysics.Rect field;
        static double until, last;
        static DispatcherTimer timer;
        static readonly Random rnd = new Random();

        public static bool Running => players.Count > 0;
        public static bool Plays(ITossBody b) => players.ContainsKey(b);

        /// <summary>quiet：她們自己玩起來的（總管頁擲骰，像 AIC），湊不到兩隻就算了，不說「沒人陪我玩」</summary>
        public static void Start(IList<ITossBody> pets, ITossBody near, bool quiet = false)
        {
            if (Running || !Modes.IsLively) return;
            var free = pets.Where(b => b.TossReady && !RaceTrack.Runs(b) && !Wallet.IsWorking(b) && Toss.TryRead(b, out _)).ToList();   // 在演 AI 工作的不找
            if (free.Count < 2) { if (free.Count == 1 && !quiet) free[0].TossJs("tagAlone()"); return; }
            var refB = near != null && free.Contains(near) ? near : free[0];
            Toss.TryRead(refB, out var rm);
            field = Toss.FloorOf(rm);
            // 同一塊螢幕的才玩；near 那隻一定在（點的是她）
            var same = free.Where(b => Toss.TryRead(b, out var m) && Toss.FloorOf(m).L == field.L && Toss.FloorOf(m).B == field.B).ToList();
            if (same.Count < 2) same = free;
            var chosen = same.OrderBy(b => b == refB ? 0 : 1).ThenBy(_ => rnd.Next()).Take(MaxPlayers).ToList();
            players.Clear();
            foreach (var b in chosen)
            {
                Motion.Take(b, Motion.By.Tag);
                Toss.TryRead(b, out var m);
                players[b] = new P { X = m.X, Y = m.Y, Floor = m.Y + (field.B - m.Bottom), Dir = rnd.Next(2) == 0 ? -1 : 1 };
                b.TossJs($"tagGo({players[b].Dir})");
            }
            it = chosen[rnd.Next(chosen.Count)];
            players[it].Pause = StartPause;
            it.TossJs("tagStart()");
            until = Toss.Now + Length;
            if (timer == null) { timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(16) }; timer.Tick += (_, __) => Tick(); }
            last = Toss.Now;
            timer.Start();
        }

        public static void Stop() { if (Running) End(); }

        /// <summary>她不玩了（被抓起來、被撞）：剩不到兩隻就整場結束</summary>
        public static void Cancel(ITossBody b)
        {
            if (!players.Remove(b)) return;
            b.TossJs("tagEnd(false)");
            b.TossStopped();
            if (players.Count < 2) End();
            else if (b == it) { it = players.Keys.First(); players[it].Pause = CaughtPause; it.TossJs("tagGot()"); }
        }

        static void End()
        {
            timer?.Stop();
            var all = players.Keys.ToList();
            players.Clear(); it = null;
            foreach (var b in all) { b.TossJs("tagEnd(true)"); b.TossStopped(); }
        }

        static double Center(ITossBody b, P p) => Toss.TryRead(b, out var m) ? p.X + (m.Left + m.Right) / 2 - m.X : p.X;

        static void Tick()
        {
            var now = Toss.Now;
            var dt = Math.Min(0.05, Math.Max(0, now - last)); last = now;
            if (now >= until || !Modes.IsLively) { End(); return; }
            foreach (var b in players.Keys.ToList()) if (!b.TossReady) Cancel(b);
            if (!Running || it == null) return;
            var itC = Center(it, players[it]);
            foreach (var kv in players.ToList())
            {
                var b = kv.Key; var p = kv.Value;
                var dpi = b.TossDpi;
                if (!Toss.TryRead(b, out var m)) continue;
                double halfW = (m.Right - m.Left) / 2, cx = Center(b, p);
                // 先下到地面（站在視窗上、陽台上的）
                if (Math.Abs(p.Y - p.Floor) > 0.5) p.Y += Math.Sign(p.Floor - p.Y) * Math.Min(Math.Abs(p.Floor - p.Y), DropSpeed * dpi * dt);
                if (p.Pause > 0) { p.Pause -= dt; Move(b, p); continue; }
                int want;
                if (b == it)
                {
                    var target = players.Where(o => o.Key != it).OrderBy(o => Math.Abs(Center(o.Key, o.Value) - cx)).First();
                    var tc = Center(target.Key, target.Value);
                    want = tc >= cx ? 1 : -1;
                    if (Math.Abs(tc - cx) < Reach * dpi && target.Value.Pause <= 0)
                    {
                        // 抓到了：換她當鬼
                        it.TossJs("tagCaught()");
                        it = target.Key;
                        target.Value.Pause = CaughtPause;
                        target.Value.Cornered = false; target.Value.Dash = 0;
                        it.TossJs("tagGot()");
                        p.Pause = 0.4;
                        Move(b, p);
                        return;
                    }
                }
                else if (p.Dash > 0) { p.Dash -= dt; want = p.Dir; }   // 正在從鬼旁邊衝過去：不回頭
                else
                {
                    want = itC > cx ? -1 : 1;
                    var near = Math.Abs(itC - cx) <= FleeFar * dpi;
                    if (!near) want = p.Dir;
                    var edge = Margin * dpi * 0.3;
                    var blocked = (want < 0 && cx - halfW < field.L + edge) || (want > 0 && cx + halfW > field.R - edge);
                    if (blocked && near)
                    {
                        if (!p.Cornered) { p.Cornered = true; p.Pause = CornerPause; b.TossJs($"tagCornered({-want})"); Move(b, p); continue; }   // 先愣一下（面向鬼）
                        p.Cornered = false; p.Dash = DashTime; p.Dir = -want;
                        b.TossJs($"tagDash({p.Dir})");
                        want = p.Dir;
                    }
                    else if (!blocked) p.Cornered = false;
                }
                // 碰到螢幕邊就折回來
                if (cx - halfW < field.L + Margin * dpi * 0.3 && want < 0) want = 1;
                if (cx + halfW > field.R - Margin * dpi * 0.3 && want > 0) want = -1;
                if (want != p.Dir) { p.Dir = want; b.TossJs($"wanderDir({want})"); }
                p.X += p.Dir * (b == it ? ItSpeed : p.Dash > 0 ? DashSpeed : RunSpeed) * dpi * dt;
                // 夾在螢幕裡
                if (cx - halfW < field.L) p.X += field.L - (cx - halfW);
                if (cx + halfW > field.R) p.X -= (cx + halfW) - field.R;
                Move(b, p);
            }
        }

        static void Move(ITossBody b, P p) => Native.MoveTo(b.TossHandle, (int)Math.Round(p.X), (int)Math.Round(p.Y));
    }
}
