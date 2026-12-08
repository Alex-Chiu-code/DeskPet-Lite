using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossPet
{
    sealed partial class Pet
    {
        // ---------------- 總管（DeskPet-Lite 大家平級，2026-12-08；計畫 docs/superpowers/specs/2026-12-08-equal-pets-plan.md） ----------------
        // 以前的「主桌寵」視窗現在是總管：頁面照常跑（AI 狀態、誰出來、小本子、友誼、額度……），但視窗永遠看不見、滑鼠穿過、不是身體。
        // 用「隱身」（不透明度 0）不用 Hide：真的藏起來的網頁會被瀏覽器降速，總管的計時器就不準了。
        // 畫面上的每一隻都是夥伴（Companion.cs），規則都一樣。需要「挑一隻」時挑最近互動的那隻（FocusPet）。

        // 遊樂器材（Gear.cs）、陽台要用的
        internal IntPtr Handle => hwnd;
        internal string CurrentCharacter => current;
        internal void RaisePets() => Raise();

        void HideDirector()
        {
            Host.ForcePassThrough = true;
            Host.SetVisible(false);
            if (hwnd != IntPtr.Zero) Native.DropFromTop(hwnd);
        }

        /// <summary>第一次大家平級：原本主桌寵的位置、貼邊搬給「叫出來的她」（origin-/dock-&lt;角色&gt;@gather），她開機時就站在原地。
        /// 頁面那邊同時把她排進叫出來的名單（index.html restoreGathered）。只做一次（equalPets）</summary>
        void MigrateToEqual()
        {
            if (Store.Settings.TryGetValue("equalPets", out var done) && done is bool d && d) return;
            // 她以前當夥伴時也記過位置（@gather、收編了客戶端的 @客戶端）：都換成主桌寵的位置，不然收編客戶端那一下會跳回舊位置
            var keys = Store.Settings.Keys.Where(k => k.StartsWith("origin-" + current + "@") || k.StartsWith("dock-" + current + "@")).ToList();
            foreach (var k in keys) Store.Settings.Remove(k);
            var key = current + "@gather";
            var pos = Store.Settings.TryGetValue("position", out var pv) && pv is Dictionary<string, object> p && p.ContainsKey("x") ? p : null;
            var side = Store.Settings.TryGetValue("dock", out var dk) ? dk as string : null;
            foreach (var k in keys.Select(k => k.Substring(k.IndexOf('-') + 1)).Append(key).Distinct())
            {
                if (pos != null) Store.Settings["origin-" + k] = new Dictionary<string, object>(pos);
                if (side != null) Store.Settings["dock-" + k] = side;
            }
            Store.Settings.Remove("dock");
            Store.Settings.Remove("mainAway");
            Store.Settings["equalPets"] = true;
            Store.SaveSettings();
            Store.Log($"大家平級：原本的主桌寵 {current} 改成叫出來的那一隻");
        }

        // ---------------- 最近互動的那隻 ----------------
        Companion focus;
        /// <summary>摸、拖、開右鍵選單時記下（Companion 調）</summary>
        internal void NoteFocus(Companion c) { if (c != null && c.IsOpen) focus = c; }
        /// <summary>最近互動的那隻；她走了就挑畫面上最早出來的那隻；一隻都沒有 = null</summary>
        internal Companion FocusPet => focus != null && focus.IsReady ? focus : companions.Values.FirstOrDefault(c => c.IsReady);

        // ---------------- 說話的那隻（第 3 批） ----------------
        // 只該說一次的話（時段 / 節日招呼、久坐喝水提醒、更新後的開心和新功能卡片、插件提醒、渲染出錯重啟）由最近互動的那隻說（使用者決定 2a）。
        // 頁面那邊 setSpeaker(true) 的那隻才說；外殼要她說的話（SpeakerJs）畫面上還沒有人時先排著，有人了再交
        Companion speaker;
        readonly List<string> speakerQueue = new List<string>();
        void SpeakerJs(string code) { speakerQueue.Add(code); UpdateSpeaker(); }
        /// <summary>Poll 每 0.3 秒對一次：換了人就告訴前後兩隻；排著的話交給她</summary>
        void UpdateSpeaker()
        {
            var now = FocusPet;
            if (now != speaker)
            {
                if (speaker != null && speaker.IsOpen) speaker.Js("setSpeaker(false)");
                speaker = now;
                speaker?.Js("setSpeaker(true)");
            }
            if (speaker == null || speakerQueue.Count == 0) return;
            foreach (var code in speakerQueue) speaker.Js(code);
            speakerQueue.Clear();
        }
        /// <summary>換角色視窗選了角色（或某個角色的衣服）：她在畫面上就讓視窗改看她；不在就把打開視窗的那隻原地換成她；畫面上沒人就叫她出來</summary>
        void ShowCharacterFromWindow(string id)
        {
            if (!companions.Values.Any(c => c.IsReady && c.Character == id))
            {
                var target = companions.Values.FirstOrDefault(c => c.IsReady && c.Character == UiCharacter);
                if (target != null) Js($"recastCompanion({Q(target.Id)}, {Q(id)})");
                else CallCompanion(id);
            }
            uiFor = id;
            PushSettings();
        }
        string lineupSeen = "";
        void PushIfLineupChanged()
        {
            if (settings == null && characterWindow == null) return;
            var now = string.Join(",", companions.Values.Where(c => c.IsOpen && !c.Leaving).Select(c => c.Character).OrderBy(x => x, StringComparer.Ordinal));
            if (now == lineupSeen) return;
            lineupSeen = now;
            PushSettings();
        }
        /// <summary>夥伴頁面重載完（Companion 調）：她是說話的那隻就重新告訴她</summary>
        internal void CompanionReloaded(Companion c) { if (c == speaker) speaker = null; }
        /// <summary>夥伴頁面要開設置（新功能卡片「去看看」）：書跟著她</summary>
        internal void OpenSettingsFor(Companion c, string tab)
        {
            uiFor = c.Character;
            if (tab == "character") OpenCharacterWindow(); else { OpenSettings(tab); PushSettings(); }
        }
        internal string FocusCharacter => FocusPet?.Character ?? current;

        /// <summary>點托盤圖示：畫面上一隻都沒有時，把最後互動的那隻叫回來（沒互動過就是預設的角色）</summary>
        void CallMainBack()
        {
            if (companions.Values.Any(c => c.IsOpen)) return;
            CallCompanion(focus?.Character ?? current);
        }
    }
}
