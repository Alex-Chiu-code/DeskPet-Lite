using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;

namespace CrossPet
{
    /// <summary>
    /// 設定搬家：把設定、待辦、好感度、小本子、Token 錢包打包成一個 .deskpet 檔（MoveFile 加密，哪台電腦都打得開），到新電腦（或重灌後）匯入。
    /// 不帶：自訂角色和音樂（大，自己複製資料夾）、日誌、WebView2 快取、狀態檔。
    /// 匯入不在跑著的時候直接蓋檔：先存成 import-pending.deskpet → 重開 → 新進程等舊的退出後、讀設定之前才套用，
    /// 這樣舊進程退出時存檔不會把剛匯入的蓋掉。套用前把現在的檔案備份到 backups\before-import-時間\。
    /// 好感度、小本子套用後由網頁的 restoreFriendship / restoreNotebook 跟網頁存儲合併（各取多的），規則不變。
    /// 測試／進階：DeskPet-Lite.exe --export-data 檔案路徑 → 不開畫面直接匯出（Program.Main）。
    /// </summary>
    static class Migrate
    {
        const string Format = "deskpet-lite-move";
        const int FormatVersion = 1;
        const string Arg = "--after-import", Ext = ".deskpet";
        public const string ExportArg = "--export-data";
        static readonly string[] Files = { "settings.json", "todos.json", "friendship.json", "notebook.json", "windows-apps.json" };
        static string Pending => Path.Combine(Store.Data, "import-pending" + Ext);
        static string Filter => Lang.T("DeskPet-Lite 搬家檔") + $" (*{Ext})|*{Ext}";

        /// <summary>打包成加密後的位元組</summary>
        public static byte[] Build()
        {
            var files = new Dictionary<string, object>();
            foreach (var f in Files)
                if (Store.ReadJson(Path.Combine(Store.Data, f)) is Dictionary<string, object> d) files[f] = d;
            var pack = new Dictionary<string, object>
            {
                ["format"] = Format, ["version"] = FormatVersion, ["app"] = Store.Version,
                ["exportedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                ["files"] = files, ["wallet"] = Wallet.Export(),
            };
            return MoveFile.Seal(Store.Json.Serialize(pack));
        }

        public static void Export()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = Lang.T("匯出 DeskPet-Lite 資料"),
                FileName = $"DeskPet-Lite-{Lang.T("搬家")}-{DateTime.Now:yyyyMMdd}{Ext}",
                Filter = Filter, DefaultExt = Ext,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                Store.SaveSettings();
                Wallet.Save();
                File.WriteAllBytes(dlg.FileName, Build());
                Store.Log("設定搬家：匯出到 " + dlg.FileName);
                Lang.Box("匯出好了。\n\n把這個檔案帶到新電腦，在「設定 → 進階 → 設定搬家」按「匯入」。\n（自訂角色、音樂不在裡面，要的話另外複製資料夾。）", "DeskPet-Lite");
            }
            catch (Exception e)
            {
                Store.Log("設定搬家：匯出失敗 " + e);
                Lang.Box("匯出失敗：" + e.Message, "DeskPet-Lite");
            }
        }

        /// <summary>命令列匯出（不開畫面）：成功回傳 0</summary>
        public static int ExportTo(string path)
        {
            try { File.WriteAllBytes(path, Build()); Store.Log("設定搬家：命令列匯出到 " + path); return 0; }
            catch (Exception e) { Store.Log("設定搬家：命令列匯出失敗 " + e); return 1; }
        }

        public static void Import(Pet pet)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Lang.T("匯入 DeskPet-Lite 資料"), Filter = Filter,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            };
            if (dlg.ShowDialog() != true) return;
            var pack = Read(dlg.FileName);
            if (pack == null) { Lang.Box("這不是 DeskPet-Lite 的搬家檔，或檔案壞掉了。", "DeskPet-Lite"); return; }
            var when = pack.TryGetValue("exportedAt", out var w) ? w as string : "?";
            if (Lang.Box($"要匯入 {when} 匯出的資料嗎？\n\n・設定、待辦、Token 錢包：換成檔案裡的\n・好感度、小本子：和現在的合併（各取多的）\n\n現在的資料會先備份在數據資料夾的 backups 裡。匯入後 DeskPet-Lite 會重新開啟。",
                "DeskPet-Lite", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                File.Copy(dlg.FileName, Pending, true);
                var me = Process.GetCurrentProcess();
                if (Process.Start(new ProcessStartInfo(Path.Combine(Store.Install, "DeskPet-Lite.exe"), $"{Arg} {me.Id} {me.StartTime.ToUniversalTime().Ticks}")
                    { UseShellExecute = false, WorkingDirectory = Store.Install }) == null)
                    throw new InvalidOperationException("開不了新的 DeskPet-Lite");
                Store.Log("設定搬家：準備匯入 " + dlg.FileName + "，重開");
                pet.Quit();
            }
            catch (Exception e)
            {
                try { File.Delete(Pending); } catch { }
                Store.Log("設定搬家：匯入失敗 " + e);
                Lang.Box("匯入失敗：" + e.Message, "DeskPet-Lite");
            }
        }

        static Dictionary<string, object> Read(string path)
        {
            string json;
            try { json = MoveFile.Open(File.ReadAllBytes(path)); } catch { return null; }
            if (json == null) return null;
            Dictionary<string, object> d;
            try { d = Store.Json.DeserializeObject(json) as Dictionary<string, object>; } catch { return null; }
            if (d == null || !(d.TryGetValue("format", out var f) && f as string == Format)) return null;
            if (!(d.TryGetValue("version", out var v) && v is int n && n <= FormatVersion)) return null;
            return d.TryGetValue("files", out var fs) && fs is Dictionary<string, object> ? d : null;
        }

        /// <summary>Main 裡、搶單實例鎖之前：是匯入後重開的，就等舊進程真的退出。</summary>
        public static bool WaitForParent(string[] args)
        {
            if (args.Length == 0 || args[0] != Arg) return true;
            if (args.Length != 3 || !int.TryParse(args[1], out var pid) || !long.TryParse(args[2], out var ticks)) return false;
            try
            {
                using (var parent = Process.GetProcessById(pid))
                    if (parent.StartTime.ToUniversalTime().Ticks == ticks && !parent.WaitForExit(15000))
                    { Store.Log("設定搬家：舊進程沒退出，不重開"); return false; }
            }
            catch (ArgumentException) { }            // 已經退出了
            catch (InvalidOperationException) { }
            return true;
        }

        /// <summary>啟動時、讀設定之前調。有等著套用的搬家檔就備份現在的、寫進去。</summary>
        public static void ApplyPending()
        {
            if (!File.Exists(Pending)) return;
            try
            {
                var pack = Read(Pending) ?? throw new InvalidDataException("搬家檔格式不對");
                var backup = Path.Combine(Store.Data, "backups", "before-import-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Directory.CreateDirectory(backup);
                foreach (var f in Files.Concat(new[] { "wallet.dat", "wallet.bak" }))
                {
                    var src = Path.Combine(Store.Data, f);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(backup, f), true);
                }
                var files = (Dictionary<string, object>)pack["files"];
                foreach (var f in Files)
                    if (files.TryGetValue(f, out var d) && d is Dictionary<string, object>) Store.WriteJson(Path.Combine(Store.Data, f), d);
                var walletOk = Wallet.Import(pack.TryGetValue("wallet", out var w) ? w as Dictionary<string, object> : null);
                File.Delete(Pending);
                Store.Log($"設定搬家：已匯入（{string.Join("、", files.Keys)}，錢包 {(walletOk ? "有" : "沒帶")}），舊的備份在 {backup}");
            }
            catch (Exception e)
            {
                Store.Log("設定搬家：套用失敗 " + e);
                try { File.Delete(Pending + ".failed"); File.Move(Pending, Pending + ".failed"); } catch { }
                Lang.Box("匯入沒有成功：" + e.Message + "\n\n萬一有檔案已經換掉，原本的在數據資料夾的 backups 裡。", "DeskPet-Lite");
            }
        }
    }
}
