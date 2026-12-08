using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CrossPet
{
    /// <summary>用到的幾個 Windows 系統調用：窗口樣式、置頂、按像素擺位置、監聽前臺窗口切換。</summary>
    static class Native
    {
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
        /// <summary>這塊螢幕的縮放比例（100% = 1）；查不到就 1</summary>
        public static double MonitorScale(System.Drawing.Rectangle bounds)
        {
            try
            {
                var m = MonitorFromPoint(new POINT { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + bounds.Height / 2 }, 2);
                return GetDpiForMonitor(m, 0, out var x, out _) == 0 && x > 0 ? x / 96.0 : 1;
            }
            catch { return 1; }
        }
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x00000080;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        const uint EVENT_SYSTEM_FOREGROUND = 0x0003, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 0x2;
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);

        /// <summary>不搶焦點、不出現在 Alt+Tab 裡</summary>
        public static void MakeToolWindow(IntPtr hwnd) =>
            SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);

        /// <summary>重新放到最頂層（不搶焦點、不挪位置）。別的置頂窗口激活後會蓋過來，每次前臺切換都調一次</summary>
        [DllImport("imm32.dll")] static extern IntPtr ImmGetDefaultIMEWnd(IntPtr hWnd);
        /// <summary>這條執行緒的輸入法視窗掛在她名下（最後互動的那隻）時，先把它放到最上層。
        /// 全屏前後她有時怎麼置頂都上不去，當時正壓在她上面的就是這個不置頂的輸入法視窗（2026-12-08）</summary>
        public static void RaiseOwnedIme(IntPtr hwnd)
        {
            var ime = ImmGetDefaultIMEWnd(hwnd);
            if (ime != IntPtr.Zero && GetWindow(ime, 4) == hwnd && !IsTopmost(ime))   // GW_OWNER
                SetWindowPos(ime, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        public static void BringToTop(IntPtr hwnd)
        {
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            TuckUnderTaskbar(hwnd);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        /// <summary>和桌寵窗口重疊的工作列（主螢幕 Shell_TrayWnd、其他螢幕 Shell_SecondaryTrayWnd）；沒有回 Zero</summary>
        static IntPtr TaskbarOver(IntPtr hwnd)
        {
            if (!GetWindowRect(hwnd, out var me)) return IntPtr.Zero;
            foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
                for (var bar = FindWindowEx(IntPtr.Zero, IntPtr.Zero, cls, null); bar != IntPtr.Zero; bar = FindWindowEx(IntPtr.Zero, bar, cls, null))
                    if (IsWindowVisible(bar) && GetWindowRect(bar, out var r) && r.Left < me.Right && r.Right > me.Left && r.Top < me.Bottom && r.Bottom > me.Top) return bar;
            return IntPtr.Zero;
        }
        /// <summary>站到工作列那裡（腳下的名牌、額度伸進工作列）：置頂的桌寵放到工作列正下面一層，工作列蓋在她上面（DeskPet-Lite，使用者要的：
        /// 工作列永遠看得到，名牌被工作列自然蓋住，不是切成透明）。已經在工作列下面就不動（每 0.25 秒查一次，順著 Z 序往上找幾層，很便宜）</summary>
        public static void TuckUnderTaskbar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || (GetWindowLong(hwnd, GWL_EXSTYLE) & 0x8) == 0) return;   // WS_EX_TOPMOST：不置頂時工作列本來就在上面
            // 她這塊螢幕有全屏程式：工作列被系統壓到全屏程式下面了，跟著塞到工作列下面就看不見（使用者 2026-12-08：全屏不藏時要浮在全屏程式上）
            if (InFullscreen(hwnd)) return;
            var bar = TaskbarOver(hwnd);
            if (bar == IntPtr.Zero) return;
            // 工作列自己不在最上層（全屏剛結束、系統還沒把它放回去）：插到它下面會連置頂一起丟掉，之後就一直躲在別的視窗後面（使用者 2026-12-08）
            if (!IsTopmost(bar)) return;
            var n = 0;
            for (var above = GetWindow(hwnd, 3); above != IntPtr.Zero && n < 256; above = GetWindow(above, 3), n++)   // GW_HWNDPREV
                if (above == bar) return;
            SetWindowPos(hwnd, bar, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

        // ---- 站在視窗上面（DeskPet-Lite，Platforms.cs） ----
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetWindowRect(IntPtr hwnd, int attr, out RECT value, int size);
        public static bool Minimized(IntPtr h) => IsIconic(h);
        public static bool Maximized(IntPtr h) => IsZoomed(h);
        public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14, out int c, 4) == 0 && c != 0;   // DWMWA_CLOAKED：別的桌面、掛起的應用
        public static bool Mine(IntPtr h) { GetWindowThreadProcessId(h, out var pid); return pid == MyPid; }
        public static string ClassOf(IntPtr h) { var cls = new StringBuilder(64); GetClassName(h, cls, 64); return cls.ToString(); }
        public static bool HasOwner(IntPtr h) => GetWindow(h, 4) != IntPtr.Zero;   // GW_OWNER：對話框、彈出的小視窗
        public static bool HasTitle(IntPtr h) => GetWindowTextLength(h) > 0;
        /// <summary>這幾個視窗裡 Z 序最下面的那個（從最上面往下找）；都找不到回 IntPtr.Zero</summary>
        public static IntPtr Lowest(System.Collections.Generic.ICollection<IntPtr> windows)
        {
            var low = IntPtr.Zero;
            if (windows.Count == 0) return low;
            for (var w = GetTopWindow(IntPtr.Zero); w != IntPtr.Zero; w = GetWindow(w, 2))   // GW_HWNDNEXT
                if (windows.Contains(w)) low = w;
            return low;
        }
        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr parent);
        /// <summary>這幾個視窗裡 Z 序最上面的那個；都找不到回 IntPtr.Zero</summary>
        public static IntPtr Highest(System.Collections.Generic.ICollection<IntPtr> windows)
        {
            if (windows.Count == 0) return IntPtr.Zero;
            for (var w = GetTopWindow(IntPtr.Zero); w != IntPtr.Zero; w = GetWindow(w, 2))
                if (windows.Contains(w)) return w;
            return IntPtr.Zero;
        }
        public static bool IsTopmost(IntPtr h) => (GetWindowLong(h, GWL_EXSTYLE) & 0x8) != 0;   // WS_EX_TOPMOST
        /// <summary>把 w 放到 target 正上面，置頂與否跟著 target，不搶焦點。已經在正上面就不動</summary>
        public static void PlaceAbove(IntPtr w, IntPtr target)
        {
            var prev = GetWindow(target, 3);   // GW_HWNDPREV：Z 序裡在 target 正上面的
            if (prev == w) return;
            var top = IsTopmost(target);
            if (prev == IntPtr.Zero) SetWindowPos(w, top ? HWND_TOPMOST : IntPtr.Zero, 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010);   // target 已經在最上面
            else if (!top && IsTopmost(prev)) SetWindowPos(w, HWND_NOTOPMOST, 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010);   // target 是不置頂裡最上面的：w 放到不置頂的最上面
            else PlaceBelow(w, prev);
        }
        /// <summary>把 w 放到 after 正下面（after 置頂的話 w 也變置頂，不置頂的話 w 也不置頂），不搶焦點</summary>
        /// <summary>w 要在 after 正下面：不是的話才排（每 0.3 秒叫一次也不多動）</summary>
        public static void KeepBelow(IntPtr w, IntPtr after) { if (GetWindow(after, 2) != w) PlaceBelow(w, after); }   // GW_HWNDNEXT
        public static void PlaceBelow(IntPtr w, IntPtr after) => SetWindowPos(w, after, 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010);   // NOMOVE、NOSIZE、NOACTIVATE
        /// <summary>看得見的視窗框（DWMWA_EXTENDED_FRAME_BOUNDS，不含 Windows 10/11 四周看不見的拖曳邊）；取不到就用 GetWindowRect</summary>
        public static bool Frame(IntPtr h, out RECT r)
        {
            if (DwmGetWindowRect(h, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0 && r.Right > r.Left) return true;
            return GetWindowRect(h, out r);
        }

        /// <summary>桌寵中間那塊有沒有被它上面的窗口擋住（順著 Z 序往上看可見、沒最小化、沒被系統藏起來的窗口）</summary>
        public static bool Covered(IntPtr hwnd)
        {
            if (!GetWindowRect(hwnd, out var me)) return false;
            int w = me.Right - me.Left, h = me.Bottom - me.Top;
            int left = me.Left + w / 4, right = me.Right - w / 4, top = me.Top + h / 5, bottom = me.Bottom - h / 5;
            for (var other = GetWindow(hwnd, 3); other != IntPtr.Zero; other = GetWindow(other, 3))  // GW_HWNDPREV：Z 序裡在它上面的
            {
                if (!IsWindowVisible(other) || IsIconic(other)) continue;
                if (IsTaskbar(other)) continue;   // 工作列：站在工作列那裡時故意放在它下面（TuckUnderTaskbar），不算被擋住
                if (DwmGetWindowAttribute(other, 14, out var cloaked, 4) == 0 && cloaked != 0) continue;  // DWMWA_CLOAKED（別的桌面、掛起的應用）
                if (!GetWindowRect(other, out var r) || r.Right - r.Left <= 0 || r.Bottom - r.Top <= 0) continue;
                if (r.Left < right && r.Right > left && r.Top < bottom && r.Bottom > top) return true;
            }
            return false;
        }

        static bool IsTaskbar(IntPtr w)
        {
            var cls = new StringBuilder(32); GetClassName(w, cls, 32);
            var c = cls.ToString();
            return c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        static readonly uint MyPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        /// <summary>取消置頂（變成普通窗口，會被別的窗口擋住）</summary>
        /// 取消置頂後系統會把它放在所有普通窗口最前面，還是壓在你正在用的窗口上，要等那個窗口再激活一次才蓋過來：
        /// 所以再把它挪到當前前臺窗口的後面（就像你剛點了一下那個窗口）
        public static void DropFromTop(IntPtr hwnd)
        {
            SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            var front = GetForegroundWindow();
            if (front == IntPtr.Zero || front == hwnd) return;
            var root = GetAncestor(front, 2); if (root != IntPtr.Zero) front = root;   // GA_ROOT
            var cls = new StringBuilder(64); GetClassName(front, cls, 64);
            GetWindowThreadProcessId(front, out var pid);
            if (ZOrderRule.TuckBelow(cls.ToString(), pid == MyPid))   // 桌面、任務欄、自己的菜單下面不插（見 ZOrderRule）
                SetWindowPos(hwnd, front, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        // 桌寵所在的那塊屏幕上，是不是有全屏程序（全屏視頻 / 遊戲 / 演示）。
        // 以前只用系統的「勿擾」狀態（SHQueryUserNotificationState）：它是整臺電腦的，另一塊屏幕全屏、
        // 或者某些程序讓它一直掛著，副屏上的桌寵也被藏起來、怎麼都不出來。現在要求前臺窗口真的鋪滿桌寵這塊屏幕
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
        public static bool InFullscreen(IntPtr pet) => pet != IntPtr.Zero && FullscreenMonitor(pet) is IntPtr m && m == MonitorFromWindow(pet, 2);   // 全屏的是她在的那塊屏幕

        /// <summary>前臺窗口全屏蓋住的那塊螢幕的範圍（物理像素）；沒有全屏回 null（DeskPet-Lite：全屏時腳可以踩到螢幕底）</summary>
        public static System.Drawing.Rectangle? FullscreenBounds()
        {
            if (!(FullscreenMonitor(IntPtr.Zero) is IntPtr mon)) return null;
            var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(mon, ref info)) return null;
            var m = info.rcMonitor;
            return System.Drawing.Rectangle.FromLTRB(m.Left, m.Top, m.Right, m.Bottom);
        }

        /// <summary>前臺窗口全屏蓋住哪塊螢幕（monitor handle）；沒有回 null。ours：自己的窗口在前臺不算</summary>
        static IntPtr? FullscreenMonitor(IntPtr ours)
        {
            try
            {
                var front = GetForegroundWindow();
                if (front == IntPtr.Zero || front == ours) return null;
                front = GetAncestor(front, 2) is var root && root != IntPtr.Zero ? root : front;   // GA_ROOT
                if (front == ours) return null;
                var cls = new StringBuilder(64); GetClassName(front, cls, 64);
                var c = cls.ToString();
                if (ZOrderRule.IsShell(c)) return null;   // 桌面、任務欄
                var mon = MonitorFromWindow(front, 2);   // MONITOR_DEFAULTTONEAREST
                var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!GetMonitorInfo(mon, ref info) || !GetWindowRect(front, out var r)) return null;
                var m = info.rcMonitor;
                var covers = r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;   // 蓋住整塊屏幕（連任務欄）
                if (covers) return ZOrderRule.JustMaximized(IsZoomed(front), GetWindowLong(front, -16)) ? (IntPtr?)null : mon;   // GWL_STYLE；任務欄自動隱藏時最大化窗口也蓋滿屏幕
                // D3D 獨佔全屏 / 演示模式：系統狀態說了算，但也得是這塊屏幕上的前臺窗口
                return SHQueryUserNotificationState(out var s) == 0 && (s == 3 || s == 4) && r.Right - r.Left >= m.Right - m.Left - 2 ? mon : (IntPtr?)null;
            }
            catch { return null; }
        }

        public static void MoveTo(IntPtr hwnd, int x, int y) =>
            SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);

        /// <summary>前臺是不是桌面或任務欄（Win+D、點了桌面空白處）</summary>
        public static bool ForegroundIsShell()
        {
            var front = GetForegroundWindow();
            if (front == IntPtr.Zero) return false;
            var root = GetAncestor(front, 2); if (root != IntPtr.Zero) front = root;   // GA_ROOT
            var cls = new StringBuilder(64); GetClassName(front, cls, 64);
            return ZOrderRule.IsShell(cls.ToString());
        }

        /// <summary>前臺窗口所屬程序的文件名（小寫，如 codex.exe）；取不到返回空串。只看程序名，不讀窗口標題和內容</summary>
        public static string ForegroundExe()
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return "";
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return "";
            var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(1024); int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? Path.GetFileName(sb.ToString()).ToLowerInvariant() : "";
            }
            finally { CloseHandle(h); }
        }

        /// <summary>前臺窗口一變就回調（系統事件推送，不用輪詢）。返回值要一直留著，否則回調會被回收</summary>
        public sealed class ForegroundWatcher : IDisposable
        {
            readonly WinEventProc proc;
            readonly IntPtr hook;
            public ForegroundWatcher(Action changed)
            {
                proc = (h, e, w, o, c, t, time) => changed();
                hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, proc, 0, 0,
                    WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            }
            public void Dispose() { if (hook != IntPtr.Zero) UnhookWinEvent(hook); }
        }
    }
}
