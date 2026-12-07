using System;
using System.Linq;

namespace CrossPet
{
    /// <summary>
    /// 心情（DeskPet-Lite）：只有表情和小動作，不記小本子、不動好感度。
    /// - 吃醋：活潑模式下你摸某一隻（點頭、滑鼠在頭上來回蹭），旁邊閒著的另一隻大約四成機會嘟嘴看過去；15 秒內不會再吃醋
    /// - 撒嬌：網頁排程偶爾發 wander: cuddle，Wander.cs 走到滑鼠旁邊蹭蹭（這裡沒有）
    /// </summary>
    static class Mood
    {
        const double JealousChance = 0.4, JealousCool = 15;
        static double nextJealous;
        static readonly Random rnd = new Random();

        /// <summary>她被摸了（網頁 beingPet、外殼偵測到蹭頭）</summary>
        public static void Petted(ITossBody b)
        {
            if (!Modes.IsLively || Toss.Now < nextJealous || !Toss.TryRead(b, out var pm)) return;
            var pc = (pm.Left + pm.Right) / 2;
            var near = Toss.Bodies.Where(o => o != b && o.TossReady && !Play.IsPlaying(o) && !Wander.IsWalking(o) && !Toss.IsMoving(o)
                    && Toss.TryRead(o, out var om) && Math.Abs((om.Left + om.Right) / 2 - pc) < 900 * o.TossDpi
                    && Math.Abs(om.Bottom - pm.Bottom) < (om.Bottom - om.Top))   // 同一層、看得到
                .ToList();
            if (near.Count == 0) return;
            nextJealous = Toss.Now + JealousCool;   // 沒骰中也算一次，不然一直摸就一直骰
            if (rnd.NextDouble() >= JealousChance) return;
            var who = near[rnd.Next(near.Count)];
            Toss.TryRead(who, out var wm);
            var dir = pc >= (wm.Left + wm.Right) / 2 ? 1 : -1;
            who.TossJs($"jealous({dir})");
        }
    }
}
