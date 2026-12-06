using System;
using System.Diagnostics;

namespace CrossPet
{
    /// <summary>
    /// 收尾一個問完話的子進程：先請它自己退出，等不到才強殺。
    /// 為什麼不直接強殺（#48）：問額度起的 `codex app-server` 會在後臺起 git 刷新插件市場，
    /// 一問完就 `taskkill /T /F` 整棵樹，正好撞上 git 剛啟動，Windows 上會間歇彈 git.exe「0xc0000142」錯誤窗口。
    /// 關掉它的輸入，app-server 讀到輸入結束就自己收尾退出，派生出去的 git 也能正常走完。
    /// 不依賴界面，LogicTests 在 macOS 上也能跑
    /// </summary>
    static class ProcessStop
    {
        /// 返回 true：它自己退出了（或本來就退出了）；false：等了 graceMs 還在，調了 kill
        public static bool Stop(Process p, Action closeInput, int graceMs, Action<Process> kill)
        {
            try { if (p.HasExited) return true; } catch { }
            try { closeInput?.Invoke(); } catch { }
            try { if (p.WaitForExit(graceMs)) return true; } catch { }
            try { kill(p); } catch { }
            return false;
        }
    }
}
