using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace CrossPet
{
    /// <summary>
    /// 排排站（右鍵「大家一起 ▸ 排排站・開派對・一起睡 ▸ 排排站」，使用者 2026-12-09 選的 AIC 功能 7）。
    /// 畫面上的每一隻走到那塊螢幕的右下角排成一排（照她們現在從左到右的順序，不會互相穿過），到齊了一隻一隻答「到！」。
    /// 兩種模式都一樣：直接走過去（站在視窗頂上、陽台上、疊在頭上的也下來），不受重力影響；走的時候是 Motion.By.Line 在帶她，
    /// 你一抓她、她被撞、AI 叫她去做別的，就不排了（Motion.Take 會叫 Cancel）。
    /// 只在有人在走時開計時器。
    /// </summary>
    static class Lineup
    {
        const double Speed = 300;   // 走多快（DIP/秒）
        const double Gap = 12;      // 兩隻之間留的空（DIP，看得見的人物之間）
        const double RightMargin = 40;

        sealed class Go { public double X, Y, TX, TY; }
        static readonly Dictionary<ITossBody, Go> goes = new Dictionary<ITossBody, Go>();
        static readonly List<ITossBody> line = new List<ITossBody>();   // 這一次排的（到齊了照順序點名）
        static DispatcherTimer timer;
        static double last;

        public static bool IsMoving(ITossBody b) => goes.ContainsKey(b);

        /// <summary>排在 near 那隻站的螢幕上（沒有就第一隻的）</summary>
        public static void Start(IList<ITossBody> pets, ITossBody near)
        {
            var list = new List<(ITossBody b, TossPhysics.Mover m)>();
            foreach (var b in pets)
                if (b.TossReady && !RaceTrack.Runs(b) && Toss.TryRead(b, out var m)) list.Add((b, m));
            if (list.Count < 2) return;
            var refM = near != null && Toss.TryRead(near, out var nm) ? nm : list[0].m;
            var floor = Toss.FloorOf(refM);
            var dpi = (near ?? list[0].b).TossDpi;
            list.Sort((a, c) => ((a.m.Left + a.m.Right) / 2).CompareTo((c.m.Left + c.m.Right) / 2));
            // 從右往左排；太多隻排不下就靠緊一點（可以稍微重疊）
            var widths = list.Select(x => x.m.Right - x.m.Left).ToList();
            var room = floor.R - floor.L - 2 * RightMargin * dpi;
            var gap = Gap * dpi;
            if (widths.Sum() + gap * (list.Count - 1) > room) gap = (room - widths.Sum()) / Math.Max(1, list.Count - 1);
            var right = floor.R - RightMargin * dpi;
            goes.Clear(); line.Clear();
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var (b, m) = list[i];
                var left = right - widths[i];
                Motion.Take(b, Motion.By.Line);
                goes[b] = new Go { X = m.X, Y = m.Y, TX = m.X + (left - m.Left), TY = m.Y + (floor.B - m.Bottom) };
                right = left - gap;
                line.Insert(0, b);
                b.TossJs($"lineupGo({(goes[b].TX >= m.X ? 1 : -1)})");
            }
            if (timer == null) { timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(16) }; timer.Tick += (_, __) => Tick(); }
            last = Toss.Now;
            timer.Start();
        }

        /// <summary>不排了（被抓、被撞、AI 叫她…）：停在原地</summary>
        public static void Cancel(ITossBody b)
        {
            if (!goes.Remove(b)) return;
            line.Remove(b);
            b.TossJs("lineupDone(true)");
            b.TossStopped();
        }

        static void Tick()
        {
            var now = Toss.Now;
            var dt = Math.Min(0.05, Math.Max(0, now - last)); last = now;
            foreach (var b in goes.Keys.ToList())
            {
                var g = goes[b];
                if (!b.TossReady) { Cancel(b); continue; }
                double dx = g.TX - g.X, dy = g.TY - g.Y, d = Math.Sqrt(dx * dx + dy * dy), step = Speed * b.TossDpi * dt;
                if (d <= step) { g.X = g.TX; g.Y = g.TY; }
                else { g.X += dx / d * step; g.Y += dy / d * step; }
                Native.MoveTo(b.TossHandle, (int)Math.Round(g.X), (int)Math.Round(g.Y));
                if (d <= step)
                {
                    goes.Remove(b);
                    b.TossJs("lineupDone(false)");
                    b.TossStopped();
                }
            }
            if (goes.Count > 0) return;
            timer.Stop();
            // 到齊了：從左到右一隻一隻答「到！」
            var called = line.ToList(); line.Clear();
            for (int i = 0; i < called.Count; i++)
            {
                var b = called[i];
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300 + i * 650) };
                t.Tick += (_, __) => { t.Stop(); if (b.TossReady && Motion.Of(b) == Motion.By.None) b.TossJs("lineupCall()"); };
                t.Start();
            }
        }
    }
}
