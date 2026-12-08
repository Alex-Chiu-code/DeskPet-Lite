using System.Collections.Generic;
using System.Linq;

namespace CrossPet
{
    /// <summary>
    /// 大家一起玩（右鍵「大家一起 ▸ 排排站・開派對・一起睡 ▸」，使用者 2026-12-09 選的 AIC 功能 7）：對畫面上每一隻一起下指令。
    /// - 排排站：走到右下角排一排、點名（Lineup.cs）
    /// - 開派對：大家輪流哼歌、開心、冒音符和彩帶十秒左右（網頁 party）
    /// - 一起睡／叫醒大家：網頁 sleepNow / wakeNow。一起睡不算進小本子、友誼的「睡著」（那些要另外討論）
    /// 在幫 AI 工作的那隻不參加派對、不睡（網頁自己看）。
    /// </summary>
    sealed partial class Pet
    {
        List<Companion> OnScreen() => companions.Values.Where(c => c.IsReady).ToList();

        void LineUpAll(Companion near) => Lineup.Start(OnScreen().Cast<ITossBody>().ToList(), near);

        void PartyAll()
        {
            var all = OnScreen();
            for (int i = 0; i < all.Count; i++) all[i].Js($"party({i})");
        }

        void SleepAll() { foreach (var c in OnScreen()) c.Js("sleepNow()"); }
        void WakeAll() { foreach (var c in OnScreen()) c.Js("wakeNow()"); }
    }
}
