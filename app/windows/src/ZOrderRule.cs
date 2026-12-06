namespace CrossPet
{
    static class ZOrderRule
    {
        /// <summary>桌面、任務欄（全屏判斷也排除它們）</summary>
        public static bool IsShell(string cls) =>
            cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd";

        /// <summary>蓋住整塊屏幕的前臺窗口是不是隻是「最大化的普通窗口」。任務欄設成自動隱藏時，最大化的瀏覽器、資源管理器、QQ……
        /// 也蓋住整塊屏幕，以前被當成全屏、她一直藏著（1.3.8 用戶反饋：置頂了卻只有 Codex 和桌面上能看見）。
        /// 真全屏的窗口沒有標題欄和可拖邊框（Chromium/Electron 進全屏前會先取消最大化、去掉這兩樣；遊戲、播放器用無邊框彈出窗口），
        /// 所以「最大化 + 有標題欄或可拖邊框」就不算全屏。style 是 GWL_STYLE</summary>
        public static bool JustMaximized(bool zoomed, int style) =>
            zoomed && (style & (0x00C00000 | 0x00040000)) != 0;   // WS_CAPTION | WS_THICKFRAME

        /// <summary>取消置頂時要不要插到前臺窗口正下方（這樣不會蓋住你正在用的程序）。
        /// 只對普通程序窗口這麼做：前臺是桌面時插到它下面，桌寵就被壁紙整個蓋住、哪裡都找不到（1.3.7 用戶反饋：
        /// 「跟著 AI」層級下右鍵幾次、換個角色她就不見了，托盤和進程都還在）；前臺是 DeskPet-Lite 自己的右鍵菜單、設置窗口時也不插</summary>
        public static bool TuckBelow(string frontClass, bool frontIsOurs) =>
            !frontIsOurs && !string.IsNullOrEmpty(frontClass) && !IsShell(frontClass);

        /// <summary>該不該置頂。mode：always / ai / normal；aiActive：AI 程序在前臺，或剛乾完活、在等你回答。
        /// 「跟著 AI」時前臺是桌面、任務欄也置頂：你沒在用任何程序，她擋不著誰；不然按 Win+D 回到桌面時，
        /// 桌面會把不置頂的她和別的窗口一起蓋住，一直不出來（loki 實測：開 Chrome 再 Win+D 她就沒了）</summary>
        public static bool Top(string mode, bool aiActive, bool frontIsShell) =>
            mode == "always" || (mode == "ai" && (aiActive || frontIsShell));
    }
}
