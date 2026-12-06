using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace CrossPet
{
    // WPF 合成線程已損壞後，只做文件/進程交接，不能 Close/Dispose WebView2。
    // 多桌寵：額外那幾只和主桌寵同一個進程，隨舊進程一起結束，不交接（也不記她們）；新進程裡主桌寵頁面加載完、
    // 按設置和重新算出的完整列表再開（開關關著時集合的記錄隨舊頁面丟了，回到單隻），見 Pet.Companions.cs 的 CompanionsMainReloaded。
    // net48 的 Environment.Exit 也會運行終結器（#28：HwndHost.Finalize 內的 COM 強轉崩潰）。
    static class RenderRecovery
    {
        static string Mark => Path.Combine(Store.Data, "render-restart.txt");
        static int restarting;
        static DispatcherTimer healthyTimer;
        static bool notice;

        static RenderRestartState ReadState() => File.Exists(Mark)
            ? RenderRestartState.Parse(File.ReadAllText(Mark), File.GetLastWriteTimeUtc(Mark)) : new RenderRestartState(0, DateTime.UtcNow);

        public static void Started()
        {
            try
            {
                var state = ReadState();
                notice = state.Attempts > 0 && state.Recent(DateTime.UtcNow);
                if (notice) Store.Log($"檢測到上次渲染失敗記錄：已嘗試重啟 {state.Attempts} 次，等待網頁穩定");
            }
            catch (Exception e) { Store.Log("讀取渲染恢復記錄失敗: " + e.Message); }
        }

        // 返回是否需要提示：每進程只提示一次。必須網頁就緒，且 UI 線程繼續工作兩分鐘才算恢復成功。
        public static bool Ready()
        {
            healthyTimer?.Stop();
            healthyTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
            healthyTimer.Tick += (_, __) =>
            {
                healthyTimer.Stop();
                if (Volatile.Read(ref restarting) != 0 || !File.Exists(Mark)) return;   // 沒出過故障就不寫這行（不然每次啟動都記一條，排查時誤導人）
                try { File.Delete(Mark); Store.Log("渲染恢復確認：網頁已穩定運行 2 分鐘，重試計數清零"); }
                catch (Exception e) { Store.Log("清除渲染恢復記錄失敗: " + e.Message); }
            };
            healthyTimer.Start();
            var show = notice; notice = false;
            return show;
        }

        public static void Restart()
        {
            if (Interlocked.Exchange(ref restarting, 1) != 0) return;
            healthyTimer?.Stop();
            try
            {
                var next = ReadState().Next(DateTime.UtcNow);
                if (next != null)
                {
                    // 先落盤再交接；若記錄不可寫就停止，不能在沒有預算保護的情況下無限重啟。
                    var temp = Mark + ".tmp";
                    File.WriteAllText(temp, next.Serialize());
                    if (File.Exists(Mark)) File.Replace(temp, Mark, null); else File.Move(temp, Mark);
                    Store.Log($"渲染線程掛了，自動重啟 DeskPet-Lite（第 {next.Attempts}/{RenderRestartState.MaxAttempts} 次）");
                }
                else Store.Log("渲染線程連續失敗，重試預算已耗盡，停止自動重啟並提示手動打開");
                var parent = Process.GetCurrentProcess();
                // 不經過 cmd/start（安裝路徑可能含空格、& 等）；子進程先等父進程真正退出，再搶單實例鎖。
                var args = $"--render-restart {parent.Id} {parent.StartTime.ToUniversalTime().Ticks} {(next == null ? "stop" : "retry")}";
                if (Process.Start(new ProcessStartInfo(Path.Combine(Store.Install, "DeskPet-Lite.exe"), args)
                    { UseShellExecute = false, WorkingDirectory = Store.Install }) == null)
                    throw new InvalidOperationException("未能創建接班進程");
            }
            catch (Exception e)
            {
                Store.Log("自動重啟失敗: " + e.Message);
                MessageBoxW(IntPtr.Zero, "DeskPet-Lite 的畫面出了問題，自動重啟沒有成功。請手動重新打開；若反覆發生，請提交反饋。", "DeskPet-Lite", 0x10);
            }
            // 只終止自身。讓內核回收已損壞的進程，跳過 CLR 終結器和 WebView2 COM 清理。
            // 設置在正常操作時已保存；此處不嘗試在壞掉的界面上再次保存/釋放控件。
            TerminateProcess(GetCurrentProcess(), 0);
            Environment.FailFast("終止損壞的渲染進程失敗"); // 極少數內核調用失敗時也不能回到託管清理路徑。
        }

        // 在 Main 進入單實例鎖、創建 Application/WebView2 之前執行。
        public static bool WaitForParent(string[] args)
        {
            if (args.Length == 0 || args[0] != "--render-restart") return true;
            if (args.Length != 4 || !int.TryParse(args[1], out var pid) || pid <= 0
                || !long.TryParse(args[2], out var ticks) || (args[3] != "retry" && args[3] != "stop")) return false;
            try
            {
                Process parent;
                try { parent = Process.GetProcessById(pid); } catch (ArgumentException) { parent = null; }
                using (parent)
                {
                    // PID 可能已被系統複用；只能等待原來那一個進程。
                    if (parent != null && parent.StartTime.ToUniversalTime().Ticks == ticks && !parent.WaitForExit(15000))
                    { Store.Log("渲染恢復接班超時：舊進程未退出，不啟動重複實例"); return false; }
                }
            }
            catch (InvalidOperationException) { /* 在讀取時間或等待前剛好退出，單實例鎖會在後面繼續防重。 */ }
            catch (Exception e) { Store.Log("渲染恢復接班失敗: " + e.Message); return false; }
            if (args[3] == "stop")
            {
                MessageBoxW(IntPtr.Zero, "DeskPet-Lite 的圖形組件連續出錯，已停止自動重啟以免循環。請手動重新打開，並通過托盤提交反饋。設置和角色文件已保留。", "DeskPet-Lite", 0x30);
                return false;
            }
            Store.Log("渲染恢復接班：舊進程已退出，開始重新打開");
            return true;
        }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateProcess(IntPtr process, uint code);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);
    }
}
