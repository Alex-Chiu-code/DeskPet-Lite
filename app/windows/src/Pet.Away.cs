using System;

namespace CrossPet
{
    sealed partial class Pet
    {
        // ---------------- 主桌寵回家（DeskPet-Lite，大家平等） ----------------
        // 主桌寵也能「讓她先回去」：視窗藏起來、滑鼠穿過，但頁面照常跑（同伴、AI 狀態、連線都還在主桌寵頁面裡算）。
        // 和「暫時隱藏」不同：同伴留在桌面上。記在 settings 的 mainAway，重開時照上次的樣子（同伴本來就會叫回來）。
        // 叫回來：點托盤圖示、右鍵「夥伴 ▸ 叫她出來」選她、雙擊托盤（回到右下角）

        // 遊樂器材（Gear.cs）要用的
        internal IntPtr Handle => hwnd;
        internal string CurrentCharacter => current;
        internal void RaisePets() => Raise();

        bool mainAway;
        internal bool MainAway => mainAway;
        static bool SavedAway => Store.Settings.TryGetValue("mainAway", out var v) && v is bool b && b;

        /// <summary>away：回家（true）或回來（false）。頁面道別完發 mainAway 才真的藏起來（goHome → toShell({ mainAway: true })）</summary>
        void SetMainAway(bool away, bool save = true)
        {
            if (save) { Store.Settings["mainAway"] = away; Store.SaveSettings(); }
            if (mainAway == away || Host == null) return;
            mainAway = away;
            if (away)
            {
                openMenu?.Close();
                CloseNotebook();
                Toss.Stop(this);
                Wander.Cancel(this);
                Host.ForcePassThrough = true;
                Host.SetVisible(false);
                if (hwnd != IntPtr.Zero) Native.DropFromTop(hwnd);
            }
            else
            {
                if (!concealed) { Host.ForcePassThrough = false; Host.SetVisible(true); Raise(); }
                Js("comeBack()");
            }
            UpdatePageHidden();
            Js($"setMainAway({(away ? "true" : "false")})");   // 在家不算在場（小本子、好感度）
        }

        /// <summary>右鍵「讓她先回去」（主桌寵／托盤）：先在頁面上道別，道別完頁面發 mainAway 再藏</summary>
        void SendMainHome() { if (!mainAway && ready) Js("goHome()"); }
        /// <summary>叫主桌寵回來（點托盤、叫她出來、回到右下角）</summary>
        void CallMainBack() { if (mainAway) SetMainAway(false); }
    }
}
