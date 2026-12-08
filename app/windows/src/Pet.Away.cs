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
        internal Companion FocusPet => focus != null && focus.IsOpen ? focus : companions.Values.FirstOrDefault(c => c.IsOpen);
        internal string FocusCharacter => FocusPet?.Character ?? current;

        /// <summary>點托盤圖示：畫面上一隻都沒有時，把最後互動的那隻叫回來（沒互動過就是預設的角色）</summary>
        void CallMainBack()
        {
            if (companions.Values.Any(c => c.IsOpen)) return;
            CallCompanion(focus?.Character ?? current);
        }
    }
}
