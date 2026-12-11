using System;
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

        // ---- 她們自己的互動（總管頁 tryPairChat，活潑模式，像 AIC）----
        /// <summary>閒聊前走近：walker 走到 target 旁邊，到了（或走不了）回 meetReady(token) 讓總管頁開始說</summary>
        void MeetUp(Dictionary<string, object> d)
        {
            var token = d.TryGetValue("token", out var t) ? Convert.ToInt32(t) : 0;
            void Ready() => Js($"meetReady({token})");
            if (!(d.TryGetValue("walker", out var w) && w is string wid && companions.TryGetValue(wid, out var walker) && walker.IsReady)
                || !(d.TryGetValue("target", out var g) && g is string gid && companions.TryGetValue(gid, out var target) && target.IsReady)
                || EggRunning || RaceTrack.Running || RaceTrack.Gathering || TagGame.Running) { Ready(); return; }
            Wander.Meet(walker, target, d.TryGetValue("speed", out var s) ? s as string : null, Ready);
        }

        /// <summary>自己玩起鬼抓人（擲骰中了）：和選單同樣的條件，湊不到兩隻就算了</summary>
        void AutoTag()
        {
            if (!Modes.IsLively || TagGame.Running || EggRunning || RaceTrack.Running || RaceTrack.Gathering || OnScreen().Count < 2) return;
            TagGame.Start(OnScreen().Cast<ITossBody>().ToList(), null, quiet: true);
        }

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
