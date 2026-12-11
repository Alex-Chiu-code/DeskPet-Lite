using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace CrossPet
{
    static class Program
    {
        const string WebView2Download = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

        /// WPF 渲染線程掛了（0x88980406 UCEERR_RENDERTHREADFAILURE）：這之後窗口不會再重畫，當作沒事繼續跑就是畫面凍住
        static bool IsRenderThreadFailure(Exception e)
        {
            for (var x = e; x != null; x = x.InnerException)
                if ((uint)x.HResult == 0x88980406 || (x.Message ?? "").Contains("UCEERR_RENDERTHREADFAILURE")) return true;
            return false;
        }

        // 只從開發者菜單觸發；通過 Dispatcher 拋出同一 HRESULT，走真實異常處理與重啟交接。
        internal static void InjectRenderFailure() => Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            throw new System.Runtime.InteropServices.COMException("開發測試：UCEERR_RENDERTHREADFAILURE", unchecked((int)0x88980406))));

        /// <summary>安裝目錄缺東西（#24：上次一鍵更新刪到一半）時不往下走——不然每次啟動都崩、用戶只看到「打不開」。
        /// 找得到下載好的完整安裝包就問要不要用它修復，找不到就指去發佈頁重新下載</summary>
        static bool InstallComplete()
        {
            var missing = InstallCheck.Missing(Store.Install);
            if (missing.Count == 0) return true;
            Store.Log("安裝不完整，缺少：" + string.Join("、", missing));
            var pkg = InstallCheck.RepairPackage(Path.Combine(Path.GetTempPath(), "DeskPet-Lite-update"));
            var what = $"DeskPet-Lite 的安裝不完整（缺少 {string.Join("、", missing)}），多半是上次更新沒裝完。";
            if (pkg != null)
            {
                var ver = Path.GetFileName(Path.GetDirectoryName(pkg));
                if (Lang.Box($"{what}\n\n找到了已經下載好的安裝包（{ver}），要現在用它修復嗎？設置、角色和 AI 接入都會保留。",
                        "DeskPet-Lite", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    Store.Log("用下載好的安裝包修復：" + pkg);
                    Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(pkg, "install.ps1")}\"") { UseShellExecute = false });
                }
                return false;
            }
            if (Lang.Box($"{what}\n\n請重新下載安裝（設置、角色和 AI 接入都會保留）。要現在打開下載頁嗎？",
                    "DeskPet-Lite", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("https://github.com/Alex-Chiu-code/DeskPet-Lite/releases/latest") { UseShellExecute = true });
            return false;
        }

        /// <summary>「雙擊 exe 就安裝」先關著：它每次啟動都要判斷，判斷錯了已裝好的也會被當成安裝包（每次問要不要安裝，等於打不開）。
        /// 1.3.8 正式版不帶，下一個測試版打開它單獨測。
        /// 要打開它得先改 Locate：一鍵更新現在會在解壓出來的文件夾裡原地換新版（install.ps1 -Destination），那裡有 install.ps1、文件夾也齊全，
        /// 會被當成安裝包</summary>
        const bool SelfInstall = false;

        /// <summary>不是從安裝目錄打開的（#28）：解壓出來的安裝包就問要不要現在安裝（和一鍵更新一樣在後臺跑 install.ps1，裝好自己打開），
        /// 還在壓縮包裡就說先解壓。返回 false = 這個進程不往下走</summary>
        static bool FromInstallDir()
        {
            // 和 install.ps1 一樣用 %LOCALAPPDATA%（兩邊拿法不同，個別電腦上可能對不上）
            var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrEmpty(local)) local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var destination = Path.Combine(local, "Programs", "DeskPet-Lite");
            switch (InstallCheck.Locate(Store.Install, destination))
            {
                case InstallCheck.Place.InsideZip:
                    Lang.Box("DeskPet-Lite 還在壓縮包裡，沒法直接運行。\n\n請先把壓縮包整個解壓（右鍵 →「全部解壓縮」），再雙擊解壓出來的 DeskPet-Lite.exe。",
                        "DeskPet-Lite", MessageBoxButton.OK, MessageBoxImage.Information);
                    return false;
                case InstallCheck.Place.Package:
                    if (Lang.Box($"要把 DeskPet-Lite 安裝到這臺電腦嗎？\n\n會裝到 {destination}，在開始菜單建快捷方式，裝好後自動打開，不需要管理員權限。" +
                            "已經裝過的話就是更新，設置、角色和 AI 接入都保留。\n\n安裝要十幾秒，裝好後桌寵會自己出現。",
                            "安裝 DeskPet-Lite", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                    {
                        Store.Log("從安裝包安裝：" + Store.Install);
                        Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{Path.Combine(Store.Install, "install.ps1")}\" -Update")
                            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Store.Install });
                    }
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>另外指定數據資料夾時，「只開一個」的名字加上資料夾的雜湊；沒指定就是空字串（和以前一樣）</summary>
        static string InstanceTag(string dataDir)
        {
            if (string.IsNullOrEmpty(dataDir)) return "";
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(dataDir).TrimEnd('\\').ToLowerInvariant()));
                return "-" + BitConverter.ToString(h, 0, 6).Replace("-", "");
            }
        }

        // 角色配音要能自己出聲：Chromium 預設沒點過網頁就不准放聲音。兩處建環境（啟動、WebView2 掛掉重建）用同一組設定，
        // 同一個資料夾的環境設定不一樣會建失敗
        internal static CoreWebView2EnvironmentOptions WebOptions() =>
            new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");

        // [STAThread] 必須緊挨著 Main：WPF 和 WebView2 都要求主線程是 STA（中間插了別的函數，Main 就成了 MTA，啟動報 RPC_E_CHANGED_MODE）
        [STAThread]
        static void Main(string[] args)
        {
            if (!RenderRecovery.WaitForParent(args)) return;
            if (!Migrate.WaitForParent(args)) return;   // 設定搬家：匯入後重開
            if (args.Length == 2 && args[0] == Migrate.ExportArg) { Environment.ExitCode = Migrate.ExportTo(args[1]); return; }   // 命令列匯出（測試／進階）
            if (SelfInstall && args.Length == 0 && !FromInstallDir()) return;   // 放在「只開一個」前面：已裝的舊版開著時，雙擊新版的安裝包也要能裝
            // 只開一個：再次打開時讓已經在跑的那個回到右下角
            // 用 DESKPET_LITE_DATA_DIR 指定另一個數據資料夾（測試用）時算另一份：不會把正在用的那隻叫回右下角
            var who = Environment.UserName + InstanceTag(Environment.GetEnvironmentVariable("DESKPET_LITE_DATA_DIR"));
            using (var mutex = new Mutex(true, @"Local\DeskPet-Lite-" + who, out var first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DeskPet-Lite-Show-" + who))
            {
                if (!first) { show.Set(); return; }

                Directory.CreateDirectory(Store.Data);
                RenderRecovery.Started();
                try { File.Delete(Pet.UserQuitFlag); } catch { }   // 自己打開了：恢復跟著 AI 出現
                try { Directory.CreateDirectory(Store.State); File.WriteAllText(Path.Combine(Store.State, "pet.pid"), Process.GetCurrentProcess().Id.ToString()); } catch { }   // DSH 插件看它判斷桌寵在不在跑
                AppDomain.CurrentDomain.UnhandledException += (_, e) => Store.Log("崩潰: " + e.ExceptionObject);
                Store.Log($"啟動 {Store.Version}，{Environment.OSVersion}，64 位進程 = {Environment.Is64BitProcess}");
                if (!InstallComplete()) return;
                System.Windows.Forms.Application.EnableVisualStyles();

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (_, e) =>
                {
                    Store.Log("界面異常: " + e.Exception);
                    e.Handled = true;
                    if (IsRenderThreadFailure(e.Exception)) RenderRecovery.Restart();
                };

                // WebView2 運行時：Windows 11 自帶；老的 Windows 10 可能沒有，指引去微軟官網裝
                string version;
                try { version = CoreWebView2Environment.GetAvailableBrowserVersionString(); }
                catch { version = null; }
                if (string.IsNullOrEmpty(version))
                {
                    if (Lang.Box("DeskPet-Lite 需要系統組件「Microsoft Edge WebView2 運行時」（Windows 11 自帶）。\n\n要現在打開微軟官網下載嗎？",
                        "DeskPet-Lite", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                        Process.Start(new ProcessStartInfo(WebView2Download) { UseShellExecute = true });
                    return;
                }
                Store.Log("WebView2 運行時 " + version);
                Migrate.ApplyPending();   // 設定搬家：等著套用的匯入檔（要在讀設定之前）
                Store.LoadSettings();
                // 不能做「軟件渲染」兼容模式（#28 提過）：網頁畫面是 WebView2CompositionControl 用 D3DImage 貼進透明窗口的，
                // RenderOptions.ProcessRenderMode = SoftwareOnly 時 D3DImage 不出畫面，桌寵整個空白（1.3.8 test.10 實測）

                app.Startup += async (_, __) =>
                {
                    try
                    {
                        var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Store.Data, "webview2"), WebOptions());
                        var pet = new Pet(env);
                        pet.Start();
                        new Thread(() =>
                        {
                            while (show.WaitOne()) app.Dispatcher.BeginInvoke(new Action(pet.Recenter));
                        }) { IsBackground = true }.Start();
                    }
                    catch (Exception e)
                    {
                        Store.Log("啟動失敗: " + e);
                        Lang.Box("DeskPet-Lite 啟動失敗：\n" + e.Message, "DeskPet-Lite");
                        app.Shutdown();
                    }
                };
                app.Run();
                try { File.Delete(Path.Combine(Store.State, "pet.pid")); } catch { }
            }
        }
    }
}
