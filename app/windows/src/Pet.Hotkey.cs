using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    sealed partial class Pet
    {
        // ---------------- 快捷鍵隱藏 ----------------
        // 全局快捷鍵（DeskPet-Lite 默認 Ctrl+Alt+L：L = Lite，也避開原版 CrossPet 的 Ctrl+Alt+P，兩個可以同時開）：按一下藏起來，再按一下出來；雙擊托盤圖標也能叫出來。藏著時 AI 幹活也不出來，重開恢復顯示
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        const int HotKeyId = 0x4350;
        static readonly (string id, string label, uint vk)[] HotkeyChoices = { ("l", "Ctrl+Alt+L", 0x4C), ("p", "Ctrl+Alt+P", 0x50), ("h", "Ctrl+Alt+H", 0x48) };
        static string HideHotkey => Store.Settings.TryGetValue("hideHotkey", out var v) && v is string s ? s : "l";
        static string HotkeyLabel => HotkeyChoices.FirstOrDefault(h => h.id == HideHotkey).label;
        bool userHidden, hotkeyFailed;
        void RegisterHideHotKey()
        {
            if (hwnd == IntPtr.Zero) return;
            UnregisterHotKey(hwnd, HotKeyId);
            hotkeyFailed = false;
            var choice = HotkeyChoices.FirstOrDefault(h => h.id == HideHotkey);
            if (choice.id == null) return;
            hotkeyFailed = !RegisterHotKey(hwnd, HotKeyId, 0x0001 | 0x0002 | 0x4000, choice.vk);   // Alt | Ctrl | 不連發
            if (hotkeyFailed) Store.Log($"快捷鍵 {choice.label} 註冊失敗（被別的程序佔用了）");
        }
        bool HotKeyHook(int msg, IntPtr wParam)
        {
            if (msg != 0x0312 || wParam.ToInt32() != HotKeyId) return false;   // WM_HOTKEY
            SetUserHidden(!userHidden);
            return true;
        }
        void SetUserHidden(bool hidden)
        {
            userHidden = hidden;
            if (hidden) CloseNotebook();
            if (!hidden) { fullscreenOverride = true; hiddenForFullscreen = false; }
            SetConcealed(hidden);
            if (!hidden) RefreshCodexQuota(CodexWhy.Tick);   // 藏著時沒查：叫回來補一次（自帶間隔，不會多問）
        }

        /// <summary>雙擊托盤、再開一次程式：大家都出來（藏著的露出來、跑到螢幕外的拉回來；一隻都沒有就叫最後互動的那隻）</summary>
        public void Recenter() => Recenter(null);
        /// <summary>who：選單「回到右下角」點的那隻，只把她放回主螢幕右下角</summary>
        internal void Recenter(Companion who)
        {
            if (userHidden) SetUserHidden(false);   // 快捷鍵藏起來的：一起恢復（包括動畫）
            fullscreenOverride = true; hiddenForFullscreen = false;   // 你主動叫她們：全屏時也出來，前臺窗口換了再按規則藏
            SetConcealed(false);
            if (who != null) { who.GoHome(); return; }
            CallMainBack();
            foreach (var c in companions.Values) c.Rescue();
        }
        bool fullscreenOverride;
    }
}
