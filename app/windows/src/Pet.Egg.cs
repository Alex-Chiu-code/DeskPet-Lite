using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossPet
{
    sealed partial class Pet
    {
        // ---------------- 彩蛋（大家平級，使用者 2026-12-08 決定；計畫 docs/superpowers/specs/2026-12-08-equal-pets-plan.md「彩蛋的新做法」） ----------------
        // 觸發（右鍵召喚、摸頭的小概率、總管每分鐘的隨機）→ 總管從畫面上的角色裡隨機挑一個有彩蛋的當主角（按她現在穿的衣服挑）→
        // 畫面上其他的冒煙暫時藏起來（和全螢幕一樣不關窗口：回來時位置、衣服、工作動作照舊）→
        // 主角在畫面上就在她身上演，不在就像賽跑那樣臨時請來 → 彩蛋演完（頁面 eggDone）大家冒煙回來，臨時請來的回去。
        // 演到一半你自己叫人、解散、送走誰：以你的為準，彩蛋直接收場，不送走主角。
        // 觸發機率、演法（index.html playEgg）都沒改；彩蛋不碰小本子和好感度

        string eggHost;          // 正在演的主角（角色 id）；null = 沒在演
        Companion eggActor;      // 演的那隻
        bool eggGuest;           // 主角是為了彩蛋臨時請來的：演完送回去
        int eggGen;              // 每次觸發 +1：舊的等待、超時作廢
        readonly HashSet<Companion> eggHidden = new HashSet<Companion>();

        internal bool EggRunning => eggHost != null;
        /// <summary>這隻因為彩蛋暫時藏著（Companion.SyncWithMain 看）</summary>
        internal bool EggHides(Companion c) => eggHidden.Contains(c);

        /// <summary>trigger：menu 右鍵召喚 / pat 摸頭時的小概率 / random 總管每分鐘的隨機（頁面已經看過沒有 AI 在幹活）</summary>
        internal async void StartEgg(string trigger)
        {
            if (!ready || eggHost != null || concealed || RaceTrack.Running || RaceTrack.Gathering) return;
            if (trigger == "random" && !EggsEnabled) return;
            // 只演畫面上的角色的彩蛋（使用者 2026-12-12）：主角只從現在站在畫面上的裡挑，不在場的不會被請來
            var present = OnScreen().Select(c => c.Character).Where(x => x != null).Distinct().ToList();
            if (present.Count == 0) return;
            string host;
            try { host = Store.Json.Deserialize<string>(await Eval($"eggPick({Store.Json.Serialize(present)})")); } catch { host = null; }
            if (host == null || eggHost != null || concealed) return;
            var gen = ++eggGen;
            eggHost = host;
            Store.Log($"彩蛋：{host}（{trigger}）");
            var actor = companions.Values.FirstOrDefault(c => c.IsReady && c.Character == host);
            // 其他的冒煙、藏起來（煙冒完再藏視窗）
            foreach (var c in companions.Values.Where(c => c.IsReady && c != actor)) { eggHidden.Add(c); c.Js("eggAway(true)"); }
            After(350, () => { if (gen == eggGen) SyncCompanionWindows(); });
            if (actor == null)
            {
                eggGuest = true;
                CallCompanion(host);   // 站到她記著的位置（沒記過就排在最近互動的那隻旁邊）
                var until = DateTime.Now.AddSeconds(10);
                while (gen == eggGen && DateTime.Now < until && (actor = companions.Values.FirstOrDefault(c => c.IsReady && c.Character == host)) == null)
                    await System.Threading.Tasks.Task.Delay(300);
                if (gen != eggGen) return;
                if (actor == null) { EndEgg(gen); return; }
                await System.Threading.Tasks.Task.Delay(1200);   // 剛登場：等她噗一下站好、說完登場招呼
                if (gen != eggGen) return;
            }
            eggActor = actor;
            if (await actor.Eval("eggShow()") != "true") { EndEgg(gen); return; }   // 她縮在邊上、正在換角色……演不了
            After(3 * 60 * 1000, () => EndEgg(gen));   // 兜底：頁面沒報演完（被關了、出錯）也要讓大家回來
        }

        /// <summary>主角的頁面說演完了（endEgg / quitEggNow）</summary>
        internal void EggDone(Companion c) { if (c == eggActor) EndEgg(eggGen); }

        /// <summary>收場：藏著的冒煙回來；sendHome：臨時請來的主角送回去（你自己改了陣容時不送）</summary>
        void EndEgg(int gen, bool sendHome = true)
        {
            if (gen != eggGen || eggHost == null) return;
            var host = eggHost;
            if (eggGuest && sendHome) RaceSendHome(new[] { host });
            var back = eggHidden.ToList();
            eggHidden.Clear();
            eggHost = null; eggActor = null; eggGuest = false;
            SyncCompanionWindows();
            foreach (var c in back) if (c.IsOpen) c.Js("eggAway(false)");
        }

        /// <summary>演到一半你自己改了陣容（叫人、集合、解散、送走誰）：以你的為準，彩蛋直接收場、大家回來，主角不送走</summary>
        void EggUserLineup()
        {
            if (eggHost == null) return;
            var gen = eggGen;
            eggActor?.Js("quitEggNow()");
            EndEgg(gen, sendHome: false);
        }
    }
}
