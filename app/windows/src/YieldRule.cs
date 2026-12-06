namespace CrossPet
{
    /// <summary>讓開：鼠標在她身上（能點的那幾塊）時按一下 Ctrl，她變透明、鼠標穿過她點到後面的東西；鬆開 Ctrl 也保持，鼠標離開她才回來。
    /// 鬆開鍵再點，後面的程序收到的是普通點擊（按著 Ctrl 點瀏覽器會在新標籤頁打開）。不用 Alt：單按一下 Alt 很多程序的菜單欄會拿到焦點。
    /// 規則同 macOS（App+ClickThrough.swift 的 yieldNext，那邊用 ⌥）</summary>
    static class YieldRule
    {
        /// <summary>沒讓開：鼠標在她身上 + 只按著 Ctrl → 讓開；讓開著：鼠標還在她身上就一直讓開</summary>
        public static bool Next(bool yielding, bool over, bool key) => yielding ? over : over && key;

        /// <summary>只按著 Ctrl（沒有 Shift / Alt / Win，免得撞上 Ctrl+Shift 之類的快捷鍵）。按鍵狀態：VK → 按著沒有</summary>
        public static bool OnlyCtrl(System.Func<int, bool> down) =>
            down(0x11) && !down(0x10) && !down(0x12) && !down(0x5B) && !down(0x5C);
    }
}
