using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using CrossPet;

static class Program
{
    static int fails;
    static void Check(string name, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; }

    static int Main()
    {
        var root = Path.Combine(Path.GetTempPath(), "deskpet-lite-sprite-test", "characters");
        string file, mime;

        Check("普通立繪", SpritePath.TryResolve(root, "/characters/claude/idle.webp", out file, out mime)
            && file == Path.GetFullPath(Path.Combine(root, "claude", "idle.webp")) && mime == "image/webp");
        Check("png", SpritePath.TryResolve(root, "/characters/gpt/edge_left.png", out file, out mime) && mime == "image/png");
        Check("擴展名大寫", SpritePath.TryResolve(root, "/characters/gpt/IDLE.WEBP", out file, out mime) && mime == "image/webp");
        Check("中文角色名（網址編碼）", SpritePath.TryResolve(root, "/characters/%E5%8F%AF%E8%90%9D/idle.webp", out file, out mime)
            && file == Path.GetFullPath(Path.Combine(root, "可萝", "idle.webp")));
        Check("文件名裡有空格（%20）", SpritePath.TryResolve(root, "/characters/my%20pet/idle%201.webp", out file, out mime));

        Check("角色目錄是 ..", !SpritePath.TryResolve(root, "/characters/%2E%2E/settings.webp", out file, out mime));
        Check("文件名裡編碼的斜槓", !SpritePath.TryResolve(root, "/characters/claude/..%2F..%2Fsettings.webp", out file, out mime));
        Check("文件名裡編碼的反斜槓", !SpritePath.TryResolve(root, "/characters/claude/..%5C..%5Cx.webp", out file, out mime));
        Check("盤符冒號", !SpritePath.TryResolve(root, "/characters/claude/C%3Ax.webp", out file, out mime));
        Check("character.json 不給", !SpritePath.TryResolve(root, "/characters/gpt/character.json", out file, out mime));
        Check("數據目錄裡別的文件不給", !SpritePath.TryResolve(root, "/settings.json", out file, out mime));
        Check("多一層目錄不給", !SpritePath.TryResolve(root, "/characters/a/b/c.webp", out file, out mime));
        Check("配音", SpritePath.TryResolve(root, "/characters/lilith/voice/g1.ogg", out file, out mime)
            && file == Path.GetFullPath(Path.Combine(root, "lilith", "voice", "g1.ogg")) && mime == "audio/ogg");
        Check("配音資料夾只給 .ogg", !SpritePath.TryResolve(root, "/characters/lilith/voice/voice.json", out file, out mime));
        Check("配音資料夾不給圖", !SpritePath.TryResolve(root, "/characters/lilith/voice/a.webp", out file, out mime));
        Check("別的資料夾不給 .ogg", !SpritePath.TryResolve(root, "/characters/lilith/raw/a.ogg", out file, out mime));
        Check("角色目錄直接放 .ogg 不給", !SpritePath.TryResolve(root, "/characters/lilith/a.ogg", out file, out mime));
        Check("配音檔名是 ..", !SpritePath.TryResolve(root, "/characters/lilith/voice/%2E%2E", out file, out mime));
        Check("空的文件名", !SpritePath.TryResolve(root, "/characters/claude/", out file, out mime));
        Check("結尾是點", !SpritePath.TryResolve(root, "/characters/claude./idle.webp", out file, out mime));
        Check("控制字符", !SpritePath.TryResolve(root, "/characters/claude/a%00.webp", out file, out mime));

        // 藏起來時鼠標穿透（WS_EX_TRANSPARENT = 0x20）：只動這一位，別的樣式原樣保留
        const int layered = 0x80000, noActivate = 0x08000000, toolWindow = 0x80, transparent = 0x20;
        int ex = layered | noActivate | toolWindow;
        Check("藏起來：加上鼠標穿透", ConcealStyle.ClickThrough(ex, true) == (ex | transparent));
        Check("叫回來：去掉鼠標穿透", ConcealStyle.ClickThrough(ex | transparent, false) == ex);
        Check("重複藏不會出錯", ConcealStyle.ClickThrough(ConcealStyle.ClickThrough(ex, true), true) == (ex | transparent));
        Check("沒藏時叫回來不變", ConcealStyle.ClickThrough(ex, false) == ex);

        // Gemini（Antigravity）額度排版，樣本和 macOS 的 tests/antigravity_quota_probe.sh 共用
        string Agy(string name)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "../../../../../fixtures/antigravity", name + ".json");
            var q = AntigravityQuota.Parse(Js(JsonDocument.Parse(File.ReadAllText(path)).RootElement));
            return q == null ? "null" : q["text"] + " | low=" + q["low"];
        }
        string AgyBars(string name)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "../../../../../fixtures/antigravity", name + ".json");
            var q = AntigravityQuota.Parse(Js(JsonDocument.Parse(File.ReadAllText(path)).RootElement));
            return q == null || !q.ContainsKey("bars") ? "null" : JsonSerializer.Serialize(q["bars"], new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        }
        var a1 = Agy("ultra-only-model");
        Check("Gemini：不可用的模型不算進額度（" + a1 + "）", a1.StartsWith("Gemini 剩餘 100%") && a1.Contains(" ｜ Claude/GPT 剩餘 100% |") && a1.EndsWith("low=False"));
        var a2 = Agy("gemini-used-up");
        Check("Gemini：真用完了還是 0%（" + a2 + "）", a2.StartsWith("Gemini 剩餘 0%") && a2.Contains(" ｜ Claude/GPT 剩餘 100% |") && a2.EndsWith("low=True"));
        var a3 = Agy("two-pools-with-unavailable");
        Check("Gemini：兩個池 + 不可用模型（" + a3 + "）", a3.StartsWith("Gemini 剩餘 52%") && a3.Contains(" ｜ Claude/GPT 剩餘 99% |") && !a3.Contains(" 0%") && a3.EndsWith("low=False"));

        var s1 = Agy("summary-live");
        Check("Gemini 彙總：兩組各一行，98%（" + s1 + "）", s1.StartsWith("Gemini 剩餘 100%") && s1.Contains(" ｜ Claude/GPT 剩餘 98% · ") && s1.EndsWith("low=False"));
        var s2 = Agy("summary-gemini-used-up");
        Check("Gemini 彙總：比例被省略算 0%（" + s2 + "）", s2.StartsWith("Gemini 剩餘 0%") && s2.EndsWith("low=True"));
        var s3 = Agy("summary-two-windows");
        Check("Gemini 彙總：一組兩個窗口只留剩餘最少的（" + s3 + "）", s3.StartsWith("Gemini 今日 剩餘 40%") && !s3.Contains("本週") && s3.Contains(" ｜ Claude/GPT 剩餘 98% · "));
        var s4 = Agy("summary-multi-pool");
        Check("Gemini 彙總：獨立額度池保留名字，每組一行（" + s4 + "）", s4.StartsWith("Gemini 本週 剩餘 99% · ") && s4.Contains(" ｜ Gemini 4 Argon 剩餘 46%") && s4.Split('｜').Length == 3 && !s4.Contains("Five Hour"));
        var s5 = Agy("summary-5h-tightest");
        Check("Gemini 彙總：5h 最緊時寫成「5小時」（" + s5 + "）", s5.StartsWith("Gemini 5小時 剩餘 30%") && !s5.Contains("本週") && s5.Contains(" ｜ Claude/GPT 剩餘 100% · "));
        var s6 = Agy("summary-tie-5h-first"); var s7 = Agy("summary-tie-weekly-first");
        Check("Gemini 彙總：兩窗口一樣緊，顯示 5小時 和重置時間，不看接口順序（" + s6 + "）", s6.StartsWith("Gemini 5小時 剩餘 50% · ") && s7.StartsWith("Gemini 5小時 剩餘 50% · "));
        var s8 = Agy("summary-weekly-low");
        Check("Gemini 彙總：周額度 ≤10% 不被 5h 蓋住（" + s8 + "）", s8.StartsWith("Gemini 本週 剩餘 5% · ") && s8.EndsWith("low=True"));
        var s9 = Agy("summary-all-50");
        Check("Gemini 彙總：每一行都帶重置時間（" + s9 + "）", s9.Split(new[] { " ｜ " }, StringSplitOptions.None).Length == 3 && s9.Split(new[] { " ｜ " }, StringSplitOptions.None).All(seg => seg.Contains(" 重置")));
        var g1 = AgyBars("summary-multi-pool");
        Check("Gemini bars：每個窗口一項，池名 + 窗口名，同一個池挨著排（" + g1 + "）",
            g1.IndexOf("\"label\":\"Gemini 5小時\"") < g1.IndexOf("\"label\":\"Gemini 本週\"") && g1.IndexOf("\"label\":\"Gemini 本週\"") < g1.IndexOf("\"label\":\"Argon 本週\"")
            && g1.IndexOf("\"label\":\"Argon 本週\"") < g1.IndexOf("\"label\":\"Claude/GPT 5小時\"") && g1.Contains("\"group\":\"Argon\"") && g1.Split(new[] { "\"label\"" }, StringSplitOptions.None).Length == 6 && g1.Contains("\"reset\":17"));
        var g2 = AgyBars("summary-no-reset");
        Check("Gemini bars：沒有重置時間就不寫 reset（" + g2 + "）", g2 == "[{\"label\":\"Gemini 本週\",\"left\":0.7,\"group\":\"Gemini\"}]");
        Check("Gemini bars：舊接口（用戶狀態）沒有 bars", AgyBars("two-pools-with-unavailable") == "null");
        Check("Gemini 彙總：空的不顯示", Agy("summary-empty") == "null");

        // 網頁大小核對（只記日誌不修正）：量兩次、兩次一致且和畫布差 2% 以上才算對不上——拖滑塊時網頁還沒排完，量到的是半路的數
        Check("網頁大小：對得上不記", !ZoomCheck.Off(260, 362, 260, 362, 260, 362));
        Check("網頁大小：差 1% 以內不記（取整誤差）", !ZoomCheck.Off(260, 362, 258.5, 360, 258.5, 360));
        Check("網頁大小：兩次都偏小且一致才記", ZoomCheck.Off(260, 362, 208, 289.6, 208, 289.6));
        Check("網頁大小：兩次量的不一樣（還在變）不記", !ZoomCheck.Off(488, 477, 594, 531, 415, 408));
        Check("網頁大小：量到的數不對勁（0 或負）不記", !ZoomCheck.Off(260, 362, 0, 0, 0, 0));
        // 系統縮放被算了兩遍（反饋：125%、WebView2 155，網頁 224×298 應為 280×372）：按偏差把網頁縮放調回來；別的偏差不動
        bool Near(double? v, double want) => v.HasValue && Math.Abs(v.Value - want) < 0.005;
        Check("縮放修正：偏差正好是系統縮放 → 修正 0.8", Near(ZoomCheck.Fix(280, 372, 224, 298, 1.25, 1), 0.8));
        Check("縮放修正：150% 時偏差 1/1.5 → 修正 0.667", Near(ZoomCheck.Fix(280, 372, 186.7, 248, 1.5, 1), 0.667));
        Check("縮放修正：對得上不修", ZoomCheck.Fix(280, 372, 280, 372, 1.25, 1) == null);
        Check("縮放修正：寬高偏得不一樣（拖滑塊半路）不修", ZoomCheck.Fix(488, 477, 594, 531, 1.25, 1) == null);
        Check("縮放修正：100% 時偏小 0.8 不像算兩遍，不修", ZoomCheck.Fix(280, 372, 224, 298, 1.0, 1) == null);
        Check("縮放修正：修過以後又好了（偏大回去）→ 撤銷成 1", Near(ZoomCheck.Fix(280, 372, 350, 465, 1.25, 0.8), 1));
        Check("縮放修正：量到的數不對勁不修", ZoomCheck.Fix(280, 372, 0, 0, 1.25, 1) == null);
        // 10-29 反饋：系統縮放 100%，網頁始終是應有的 2/3——WebView2 把 Windows「文本大小 150%」也算進了縮放
        Check("文本大小：100% 縮放、文本 150%、網頁 2/3 → 修正 0.667", Near(ZoomCheck.Fix(260, 362, 174, 242, 1.0, 1, 1.5), 0.667));
        Check("文本大小：人物 160% 時也一樣（173×241）", Near(ZoomCheck.Fix(260, 362, 173, 241, 1.0, 1, 1.5), 0.667));
        Check("文本大小：讀不到（100%）時照舊不修", ZoomCheck.Fix(260, 362, 174, 242, 1.0, 1) == null);
        Check("文本大小：文本 125% 對不上 2/3 不修", ZoomCheck.Fix(260, 362, 174, 242, 1.0, 1, 1.25) == null);
        Check("文本大小：125% 縮放 × 文本 120% → 修正 1/1.5", Near(ZoomCheck.Fix(300, 300, 200, 200, 1.25, 1, 1.2), 0.667));
        Check("文本大小：修過以後對上了不再改", ZoomCheck.Fix(260, 362, 260, 362, 1.0, 0.667, 1.5) == null);
        // #28：換縮放後網頁區域還停在舊縮放的像素上（虛擬顯示器 + 混合顯卡）：偏差正好是「舊縮放 ÷ 新縮放」
        Check("舊縮放：150%→200% 網頁 195×271（應為 260×362）認得出", ZoomCheck.StuckAtOldDpi(260, 362, 195, 271, 1.5, 2.0));
        Check("舊縮放：200%→150% 網頁 346×483 認得出", ZoomCheck.StuckAtOldDpi(260, 362, 346, 483, 2.0, 1.5));
        Check("舊縮放：對齊好了不算", !ZoomCheck.StuckAtOldDpi(260, 362, 260, 362, 1.5, 2.0));
        Check("舊縮放：偏差不是這個比例不算", !ZoomCheck.StuckAtOldDpi(260, 362, 208, 289.6, 1.5, 2.0));
        Check("舊縮放：寬高偏得不一樣不算", !ZoomCheck.StuckAtOldDpi(260, 362, 195, 300, 1.5, 2.0));
        Check("舊縮放：縮放沒變不算", !ZoomCheck.StuckAtOldDpi(260, 362, 260, 362, 1.5, 1.5));
        Check("舊縮放：這兩個比例老的「算兩遍」修正認不出（1.3.8-beta.1 實測沒觸發）", ZoomCheck.Fix(260, 362, 195, 271, 2.0, 1) == null && ZoomCheck.Fix(260, 362, 346, 483, 1.5, 1) == null);

        // 主線程必須是 STA：WPF 和 WebView2 都要求。1.3.7-test 裡 [STAThread] 被新加的 InstallComplete 隔開、落到了它頭上，
        // Main 變成 MTA，WebView2 一初始化就報 RPC_E_CHANGED_MODE（「無法在設置線程模式後對其加以更改」），桌寵打不開
        string FindUp(string rel) { for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) { var f = Path.Combine(d.FullName, rel); if (File.Exists(f)) return f; } return null; }
        var programCs = FindUp(Path.Combine("app", "windows", "src", "Program.cs"));
        Check("啟動：找得到 Program.cs", programCs != null);
        if (programCs != null)
            Check("啟動：[STAThread] 緊挨著 static void Main", System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(programCs), @"\[STAThread\]\s*static\s+void\s+Main\s*\("));

        // 安裝是否完整（#24：一鍵更新刪到一半，characters、integrations 沒了，之後每次啟動都崩）
        var icRoot = Path.Combine(Path.GetTempPath(), "deskpet-lite-installcheck-" + Guid.NewGuid().ToString("N"));
        string Make(string dir, params string[] parts) { Directory.CreateDirectory(dir); foreach (var x in parts) Directory.CreateDirectory(Path.Combine(dir, x)); return dir; }
        var full = Make(Path.Combine(icRoot, "full"), "characters", "web", "integrations", "tools", "python");
        Check("安裝檢查：齊全的不缺", InstallCheck.Missing(full).Count == 0);
        var half = Make(Path.Combine(icRoot, "half"), "web", "tools", "python");
        Check("安裝檢查：刪到一半的列出缺了哪些", string.Join(",", InstallCheck.Missing(half)) == "characters,integrations");
        Check("安裝檢查：目錄不存在時全缺", InstallCheck.Missing(Path.Combine(icRoot, "nope")).Count == 5);
        var cache = Path.Combine(icRoot, "DeskPet-Lite-update");
        Check("修復包：沒有緩存時找不到", InstallCheck.RepairPackage(cache) == null);
        var oldPkg = Make(Path.Combine(cache, "v1.3.3", "DeskPet-Lite"), "characters", "web", "integrations", "tools", "python");
        File.WriteAllText(Path.Combine(oldPkg, "install.ps1"), "");
        var badPkg = Make(Path.Combine(cache, "v1.3.6", "DeskPet-Lite"), "web");   // 下載 / 解壓沒完成的
        File.WriteAllText(Path.Combine(badPkg, "install.ps1"), "");
        var newPkg = Make(Path.Combine(cache, "v1.3.4", "DeskPet-Lite"), "characters", "web", "integrations", "tools", "python");
        File.WriteAllText(Path.Combine(newPkg, "install.ps1"), "");
        Check("修復包：挑版本最新的完整安裝包（不完整的跳過）", InstallCheck.RepairPackage(cache) == newPkg);
        // 從哪兒打開的（#28）：解壓出來的安裝包問要不要安裝；還在壓縮包裡說先解壓；開發時的編譯目錄照常啟動
        var pkgDir = Make(Path.Combine(icRoot, "Downloads", "DeskPet-Lite"), "characters", "web", "integrations", "tools", "python");
        File.WriteAllText(Path.Combine(pkgDir, "install.ps1"), "");
        Check("打開位置：就在安裝目錄", InstallCheck.Locate(full, full + "\\") == InstallCheck.Place.Installed);
        Check("打開位置：解壓出來的完整安裝包", InstallCheck.Locate(pkgDir, full) == InstallCheck.Place.Package);
        Check("打開位置：壓縮包裡直接雙擊", InstallCheck.Locate(Path.Combine(icRoot, "Temp1_DeskPet-Lite-Windows.zip", "DeskPet-Lite"), full) == InstallCheck.Place.InsideZip);
        Check("打開位置：編譯目錄（沒有 install.ps1）照常啟動", InstallCheck.Locate(half, full) == InstallCheck.Place.Other);
        // 寧可漏問也不誤判：裝好的那份路徑和算出來的安裝目錄對不上時（AppData 重定向、目錄鏈接……），只要叫 …\Programs\DeskPet-Lite 就算裝好了
        var redirected = Make(Path.Combine(icRoot, "OneDrive", "AppData", "Programs", "DeskPet-Lite"), "characters", "web", "integrations", "tools", "python");
        File.WriteAllText(Path.Combine(redirected, "install.ps1"), "");
        Check("打開位置：安裝目錄對不上，但本身是 Programs\\DeskPet-Lite → 當作裝好了", InstallCheck.Locate(redirected, full) == InstallCheck.Place.Installed);
        Check("打開位置：大小寫不同也算", InstallCheck.Locate(Path.Combine(icRoot, "x", "programs", "deskpet-lite"), full) == InstallCheck.Place.Installed);
        try { Directory.Delete(icRoot, true); } catch { }

        // 「跟著 AI」取消置頂時插到誰下面（1.3.7 用戶反饋：右鍵幾次 / 換角色後她不見了——前臺是桌面時被插到了壁紙下面）
        Check("全屏：任務欄自動隱藏時最大化的普通窗口（有標題欄）不算全屏", ZOrderRule.JustMaximized(true, 0x16CF0000));
        Check("全屏：最大化的無邊框程序（只有可拖邊框，如 Electron）不算全屏", ZOrderRule.JustMaximized(true, unchecked((int)0x96040000)));
        Check("全屏：瀏覽器 F11 / 視頻全屏（去掉了標題欄和邊框）算全屏", !ZOrderRule.JustMaximized(false, unchecked((int)0x96000000)));
        Check("全屏：最大化的無邊框彈出窗口（部分遊戲、播放器）算全屏", !ZOrderRule.JustMaximized(true, unchecked((int)0x91000000)));
        Check("層級：前臺是普通程序，插到它下面", ZOrderRule.TuckBelow("Chrome_WidgetWin_1", false));
        Check("層級：前臺是桌面（Progman），不插", !ZOrderRule.TuckBelow("Progman", false));
        Check("層級：前臺是桌面（WorkerW），不插", !ZOrderRule.TuckBelow("WorkerW", false));
        Check("層級：前臺是任務欄，不插", !ZOrderRule.TuckBelow("Shell_TrayWnd", false) && !ZOrderRule.TuckBelow("Shell_SecondaryTrayWnd", false));
        Check("層級：前臺是 DeskPet-Lite 自己（右鍵菜單、設置窗口），不插", !ZOrderRule.TuckBelow("WindowsForms10.Window.808.app.0.1", true));
        Check("層級：取不到類名，不插", !ZOrderRule.TuckBelow("", false) && !ZOrderRule.TuckBelow(null, false));
        // 記錄文件（反饋用）：一行一個 JSON，超過 240 行截回 200 行（docs/架構.md「記錄」）
        var line = Ledger.Line(new Dictionary<string, object> { ["char"] = "gpt", ["ev"] = "Pre\"Tool\nUse", ["ok"] = true, ["n"] = 3 });
        var parsed = JsonDocument.Parse(line).RootElement;
        Check("記錄：一行能被解析、字段齊（含 t）", parsed.GetProperty("char").GetString() == "gpt" && parsed.GetProperty("ev").GetString() == "Pre\"Tool\nUse"
            && parsed.GetProperty("ok").GetBoolean() && parsed.GetProperty("n").GetInt32() == 3 && parsed.GetProperty("t").GetDouble() > 1_700_000_000);
        var ledgerFile = Path.Combine(Path.GetTempPath(), "deskpet-lite-ledger-" + Guid.NewGuid().ToString("N"), "pet.jsonl");
        for (int i = 0; i < 245; i++) Ledger.Append(ledgerFile, new Dictionary<string, object> { ["i"] = i });
        var rows = File.ReadAllLines(ledgerFile).Where(l => l.Trim() != "").ToList();
        Check("記錄：245 次後在 200–240 行、最後一行是最後寫的", rows.Count >= 200 && rows.Count <= 240 && JsonDocument.Parse(rows.Last()).RootElement.GetProperty("i").GetInt32() == 244);
        Check("記錄：讀最後 n 行", Ledger.Tail(ledgerFile, 3).Split('\n').Length == 3 && Ledger.Tail(Path.Combine(Path.GetTempPath(), "nope.jsonl"), 3) == "");
        // 「跟著 AI」時要不要置頂（loki 實測：開 Chrome 再按 Win+D，桌面把不置頂的她一起蓋住了，一直不出來）
        Check("置頂：始終在最上層", ZOrderRule.Top("always", false, false));
        Check("置頂：普通窗口模式從不置頂", !ZOrderRule.Top("normal", true, true));
        Check("置頂：跟著 AI，AI 在前臺或剛乾完活", ZOrderRule.Top("ai", true, false));
        Check("置頂：跟著 AI，普通程序在前臺時不置頂（不擋你）", !ZOrderRule.Top("ai", false, false));
        Check("置頂：跟著 AI，前臺是桌面 / 任務欄時置頂（沒在用程序，擋不著誰）", ZOrderRule.Top("ai", false, true));
        var rn = new DateTime(2026, 10, 21, 4, 0, 0, DateTimeKind.Utc);
        var r1 = new RenderRestartState(0, rn).Next(rn);
        Check("渲染恢復：首次失敗允許第 1 次重啟", r1?.Attempts == 1);
        var r2 = r1.Next(rn.AddSeconds(10));
        Check("渲染恢復：十秒後又失敗允許第 2 次，不留凍住實例", r2?.Attempts == 2);
        var r3 = r2?.Next(rn.AddSeconds(20));
        Check("渲染恢復：第三次連續失敗仍允許重啟", r3?.Attempts == 3);
        Check("渲染恢復：第 4 次失敗停止自動重啟", r3 != null && r3.Next(rn.AddSeconds(30)) == null);
        var capped = new RenderRestartState(3, rn);
        Check("渲染恢復：十分鐘內預算仍耗盡", capped.Next(rn.AddMinutes(10).AddTicks(-1)) == null);
        Check("渲染恢復：十分鐘邊界允許新一輪", capped.Next(rn.AddMinutes(10))?.Attempts == 1);
        Check("渲染恢復：時鐘倒退不繞過預算", capped.Next(rn.AddSeconds(-1)) == null);
        Check("渲染恢復：舊時間戳文件遷移為一次失敗", RenderRestartState.Parse("2026-10-21T12:00:00", rn).Next(rn.AddSeconds(5))?.Attempts == 2);
        Check("渲染恢復：新版記錄往返保持 UTC 和次數", RenderRestartState.Parse(capped.Serialize(), rn.AddDays(1)).Serialize() == capped.Serialize());
        Check("渲染恢復：損壞記錄按一次失敗接續", RenderRestartState.Parse("bad", rn).Next(rn)?.Attempts == 2);
        Check("渲染恢復：無歷史次數時不繼承失敗預算", new RenderRestartState(0, rn).Next(rn.AddMinutes(2))?.Attempts == 1);
        // 角色頁卡片圖：portrait 不算姿態；卡片圖只給存在的文件（設置頁據此退回待機圖 / 色塊）
        Check("卡片圖：portrait、portrait-card、avatar 不算姿態", !CardImages.IsSprite("portrait") && !CardImages.IsSprite("portrait-card") && !CardImages.IsSprite("avatar") && CardImages.IsSprite("idle") && CardImages.IsSprite("happy-2"));
        var cardRoot = Path.Combine(Path.GetTempPath(), "deskpet-lite-cards-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(cardRoot, "deepseek"));
        foreach (var f in new[] { "idle.webp", "idle-blink.webp", "portrait.webp", "avatar.png", "happy.webp" }) File.WriteAllText(Path.Combine(cardRoot, "deepseek", f), "");
        Directory.CreateDirectory(Path.Combine(cardRoot, "mine"));
        File.WriteAllText(Path.Combine(cardRoot, "mine", "default.png"), "");
        var ci = CardImages.Of(cardRoot, "deepseek", "deskpet-lite.data");
        Check("卡片圖：有展示圖、頭像和待機圖", ci.Count == 3 && (string)ci["avatar"] == "https://deskpet-lite.data/characters/deepseek/avatar.png" && (string)ci["portrait"] == "https://deskpet-lite.data/characters/deepseek/portrait.webp" && (string)ci["idle"] == "https://deskpet-lite.data/characters/deepseek/idle.webp");
        Check("卡片圖：只有 default 的自定義角色什麼都不給", CardImages.Of(cardRoot, "mine", "deskpet-lite.data").Count == 0);
        Check("卡片圖：文件夾不存在也不出錯", CardImages.Of(cardRoot, "nobody", "deskpet-lite.data").Count == 0);
        Directory.Delete(cardRoot, true);
        Check("縮放：#28 的 200% 下 195×271 是 0.75 倍，不冒充重複 DPI 的 0.5 倍", ZoomCheck.Off(260, 362, 195, 271, 195, 271)
            && ZoomCheck.Fix(260, 362, 195, 271, 2, 1) == null);

        // 多桌寵：額外那幾只第一次出現放在哪（CompanionPlace.Slots，物理像素、y 向下；規則同 macOS 的 companionSlots，
        // 那邊測試 tests/companion_place_probe.sh）。都要整個在可見區裡、兩兩不重疊、不壓著主桌寵
        // bodies：只比去掉頂上氣泡空白的那部分（屏幕放不下整窗口時允許壓著氣泡空白）
        // cores：再去掉左右兩邊的透明邊（排不下時左右相鄰壓著這截，見 CompanionPlace.SideShare）
        string Layout(CompanionPlace.Rect main, int n, CompanionPlace.Size size, CompanionPlace.Rect vis, bool bodies = false, bool cores = false)
        {
            var s = CompanionPlace.Slots(main, n, size, vis);
            CompanionPlace.Rect B(CompanionPlace.Rect r) => cores ? CompanionPlace.Core(r) : bodies ? CompanionPlace.Body(r) : r;
            if (s.Length != n) return $"只有 {s.Length} 只（要 {n} 只）";
            bool Over(CompanionPlace.Rect a, CompanionPlace.Rect b) => a.X < b.X + b.W - 0.01 && b.X < a.X + a.W - 0.01 && a.Y < b.Y + b.H - 0.01 && b.Y < a.Y + a.H - 0.01;
            for (int i = 0; i < n; i++)
            {
                var r = s[i];
                if (r.X < vis.X - 0.01 || r.Y < vis.Y - 0.01 || r.X + r.W > vis.X + vis.W + 0.01 || r.Y + r.H > vis.Y + vis.H + 0.01) return $"第 {i + 1} 只出了可見區：{r.X} {r.Y}";
                if (Over(B(r), B(main))) return $"第 {i + 1} 只壓著主桌寵";
                for (int j = 0; j < i; j++) if (Over(B(r), B(s[j]))) return $"第 {j + 1} 和第 {i + 1} 只重疊";
            }
            return "ok";
        }
        CompanionPlace.Rect R(double x, double y, double w, double h) => new CompanionPlace.Rect(x, y, w, h);
        var pet1 = new CompanionPlace.Size(260, 362);
        // 1920×1080、任務欄 40：主桌寵在默認位置（右邊留 40、底下留 100），叫出 12 只
        var vis1080 = R(0, 0, 1920, 1040);
        var mainBR = R(1920 - 260 - 40, 1040 - 362 - 100, 260, 362);
        var l12 = Layout(mainBR, 12, pet1, vis1080);
        Check("多桌寵位置：12 只都在可見區裡、兩兩不重疊（" + l12 + "）", l12 == "ok");
        var first = CompanionPlace.Slots(mainBR, 1, pet1, vis1080);
        Check("多桌寵位置：第一隻緊挨在主桌寵左邊、底邊對齊", first.Length == 1 && first[0].X == 1620 - 260 && first[0].Y == 578);
        var seven = CompanionPlace.Slots(mainBR, 7, pet1, vis1080);
        Check("多桌寵位置：左邊排滿 6 只後第 7 只往上一排、在主桌寵正上方", seven.Length == 7 && seven[6].X == 1620 && seven[6].Y == 578 - 362);
        var leftEdge = CompanionPlace.Slots(R(40, 578, 260, 362), 1, pet1, vis1080);
        Check("多桌寵位置：主桌寵在最左邊時放右邊", leftEdge.Length == 1 && leftEdge[0].X == 300 && leftEdge[0].Y == 578);
        // 1280×720 的小屏（任務欄 40）：人物最小（0.6 倍，156×217）時 12 只也都放得下、不重疊
        var vis720 = R(0, 0, 1280, 680);
        var small = new CompanionPlace.Size(156, 217);
        var l720 = Layout(R(1280 - 156 - 40, 680 - 217 - 100, 156, 217), 12, small, vis720);
        Check("多桌寵位置：1280×720 屏幕上 12 只都在可見區裡、兩兩不重疊（" + l720 + "）", l720 == "ok");
        // 副屏在左邊（負座標）、主桌寵貼邊縮出屏幕一半：照樣都在可見區裡
        var lSecond = Layout(R(-1920 - 130, 300, 260, 362), 6, pet1, R(-1920, 0, 1920, 1040));
        Check("多桌寵位置：副屏 + 主桌寵縮出屏幕（" + lSecond + "）", lSecond == "ok");
        // 文字放大後畫布比人物寬：主桌寵比額外那隻寬 / 窄都不重疊
        var lWide = Layout(R(1500, 600, 348, 341), 8, pet1, vis1080);
        var lNarrow = Layout(mainBR, 8, new CompanionPlace.Size(348, 341), vis1080);
        Check("多桌寵位置：主桌寵和額外那隻寬窄不同（" + lWide + " / " + lNarrow + "）", lWide == "ok" && lNarrow == "ok");
        // 筆記本屏幕（可見區高 859，兩排整窗口要 862）、主桌寵在右上：整窗口只排得下一排 3 格；
        // 6 只要壓著氣泡空白排成兩排，人物不重疊（以前後 3 只疊在前 3 只上）
        var lLaptop = Layout(R(1164, 38, 310, 431), 6, new CompanionPlace.Size(310, 431), R(0, 38, 1512, 859), bodies: true);
        var lLaptop3 = Layout(R(1164, 38, 310, 431), 3, new CompanionPlace.Size(310, 431), R(0, 38, 1512, 859));
        Check("多桌寵位置：筆記本屏幕上 6 只壓著氣泡空白排兩排（" + lLaptop + " / " + lLaptop3 + "）", lLaptop == "ok" && lLaptop3 == "ok");
        // 主桌寵在屏幕中間（11-02 截圖）：和她底邊對齊往上、往下都差一點排不下第二排，以前後 3 只錯開疊在前 3 只上
        var lMid = string.Join(" / ", new[] { 151, 251, 351 }.Select(y => Layout(R(1164, y, 310, 431), 6, new CompanionPlace.Size(310, 431), R(0, 38, 1512, 859), bodies: true)));
        Check("多桌寵位置：主桌寵在屏幕中間也排得下兩排（" + lMid + "）", lMid == "ok / ok / ok");
        // 主桌寵在屏幕正中間（11-03 截圖）：左邊放兩列整窗口差 2 點，以前只排得下 4 格，第 5、6 只錯開疊在前面那隻上；
        // 現在左右相鄰壓著兩邊的透明邊排（人物、名牌、額度條不壓）
        var lCenter = Layout(R(618, 213, 310, 431), 6, new CompanionPlace.Size(310, 431), R(0, 25, 1512, 871), cores: true);
        Check("多桌寵位置：主桌寵在正中間時 6 只左右壓著透明邊排（" + lCenter + "）", lCenter == "ok");
        // 默認大小在 1280×720 上放不下 12 只：躲不開重疊，但每隻都夾在可見區裡
        var crowded = CompanionPlace.Slots(R(1280 - 260 - 40, 680 - 362 - 100, 260, 362), 12, pet1, vis720);
        Check("多桌寵位置：放不下時 12 只照樣都在可見區裡", crowded.Length == 12
            && crowded.All(r => r.X >= -0.01 && r.Y >= -0.01 && r.X + r.W <= 1280.01 && r.Y + r.H <= 680.01));
        // 疊放時要錯開：不能有兩隻左上角完全重合（完全蓋住就只看得見一隻）
        Check("多桌寵位置：放不下時 12 只左上角兩兩不重合", crowded.Select(r => (r.X, r.Y)).Distinct().Count() == 12);
        Check("多桌寵位置：0 只、空尺寸不出錯", CompanionPlace.Slots(mainBR, 0, pet1, vis1080).Length == 0
            && CompanionPlace.Slots(mainBR, 3, new CompanionPlace.Size(0, 0), vis1080).Length == 0);
        // 在跑的程序算哪個客戶端：要和鉤子寫的 client 一致。ChatGPT 桌面版裡跑的是 Codex，算 codex（不然 ChatGPT 開著時多一隻 gpt@gpt）
        Check("在跑的程序：ChatGPT 桌面版算 codex", RunningClient.Of("chatgpt.exe", "gpt", false) == "codex");
        Check("在跑的程序：Codex 算 codex", RunningClient.Of("codex.exe", "gpt", true) == "codex");
        Check("在跑的程序：有窗口的 Claude 是桌面，沒窗口的不算", RunningClient.Of("claude.exe", "claude", true) == "claude-desktop" && RunningClient.Of("claude.exe", "claude", false) == null);
        Check("在跑的程序：Antigravity、其餘按對照表", RunningClient.Of("antigravity.exe", "gemini", true) == "antigravity" && RunningClient.Of("workbuddy.exe", "workbuddy", true) == "workbuddy");
        // 讓開：鼠標在她身上按一下 Ctrl 讓開，鬆開鍵也保持，鼠標離開才回來；不在她身上按 Ctrl 不算
        Check("讓開：在她身上按 Ctrl → 讓開", YieldRule.Next(false, true, true));
        Check("讓開：不在她身上按 Ctrl → 不讓開", !YieldRule.Next(false, false, true));
        Check("讓開：讓開後鬆開 Ctrl、鼠標還在她身上 → 保持", YieldRule.Next(true, true, false));
        Check("讓開：鼠標離開她 → 回來", !YieldRule.Next(true, false, false) && !YieldRule.Next(true, false, true));
        Check("讓開：只認單按 Ctrl，Ctrl+Shift / Ctrl+Alt 不算", YieldRule.OnlyCtrl(vk => vk == 0x11) && !YieldRule.OnlyCtrl(vk => vk == 0x11 || vk == 0x10)
            && !YieldRule.OnlyCtrl(vk => vk == 0x11 || vk == 0x12) && !YieldRule.OnlyCtrl(vk => false));

        // 收尾子進程（#48）：先關輸入請它自己退出，等不到才強殺。用真進程測（Windows 上沒有 cat / sleep 就跳過）
        if (File.Exists("/bin/cat") && File.Exists("/bin/sleep"))
        {
            System.Diagnostics.Process Start(string f, string a) => System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(f, a) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true });

            using (var p = Start("/bin/cat", ""))
            {
                var killed = false;
                var ok = ProcessStop.Stop(p, () => p.StandardInput.Close(), 3000, _ => killed = true);
                Check("收尾：讀到輸入結束就退出的 → 自己退出、不強殺", ok && !killed && p.HasExited);
            }
            using (var p = Start("/bin/sleep", "30"))
            {
                var killed = false;
                var ok = ProcessStop.Stop(p, () => p.StandardInput.Close(), 300, x => { killed = true; x.Kill(); });
                p.WaitForExit(3000);
                Check("收尾：關了輸入還不退的 → 超時後強殺", !ok && killed && p.HasExited);
            }
            using (var p = Start("/bin/cat", ""))
            {
                p.StandardInput.Close(); p.WaitForExit(3000);
                bool closed = false, killed = false;
                var ok = ProcessStop.Stop(p, () => closed = true, 300, _ => killed = true);
                Check("收尾：已經退出的 → 什麼都不做", ok && !closed && !killed);
            }
            using (var p = Start("/bin/sleep", "30"))
            {
                var killed = false;
                ProcessStop.Stop(p, () => throw new IOException("管道已斷"), 200, x => { killed = true; x.Kill(); });
                p.WaitForExit(3000);
                Check("收尾：關輸入出錯 → 照樣超時強殺", killed && p.HasExited);
            }
        }

        // 小本子補算：和 Mac 共用夾具 tests/fixtures/notebook（規則見 app/mac/NotebookScan.swift），輸出要和 expected.json 一模一樣
        var nbHome = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../fixtures/notebook/home"));
        var nbGot = JsonSerializer.Serialize(NotebookScan.ScanAll(nbHome, s => Js(JsonDocument.Parse(s).RootElement), new Dictionary<string, string>()));
        var nbWant = File.ReadAllText(Path.Combine(nbHome, "../expected.json"));
        Check("小本子補算：夾具結果和 expected.json 一致（" + nbGot + "）", SameJson(JsonDocument.Parse(nbGot).RootElement, JsonDocument.Parse(nbWant).RootElement));
        Check("小本子補算：文件夾不存在就是空的", JsonSerializer.Serialize(NotebookScan.ScanAll(Path.Combine(nbHome, "nope"), s => Js(JsonDocument.Parse(s).RootElement), new Dictionary<string, string>()))
            == "[{\"source\":\"claude-code\",\"events\":[]},{\"source\":\"codex\",\"events\":[]}]");
        // 小本子放哪（物理像素、y 向下）：她右邊、上沿對齊她的上沿，右邊放不下放左邊，再夾進工作區
        var nbWork = new CompanionPlace.Rect(0, 0, 1920, 1040);
        var nbSize = new CompanionPlace.Size(408, 600);
        var nbRight = NotebookPlace.Place(new CompanionPlace.Rect(800, 300, 260, 362), nbSize, nbWork, 12);
        Check("小本子位置：右邊放得下放右邊，壓著她 12", nbRight.X == 800 + 260 - 12 && nbRight.Y == 300 && nbRight.W == 408 && nbRight.H == 600);
        var nbLeft = NotebookPlace.Place(new CompanionPlace.Rect(1600, 300, 260, 362), nbSize, nbWork, 12);
        Check("小本子位置：右邊放不下放左邊", nbLeft.X == 1600 - 408 + 12 && nbLeft.Y == 300);
        var nbLow = NotebookPlace.Place(new CompanionPlace.Rect(800, 700, 260, 362), nbSize, nbWork, 12);
        Check("小本子位置：太靠下往上挪，底邊貼著工作區", nbLow.Y == 1040 - 600);
        var nbHigh = NotebookPlace.Place(new CompanionPlace.Rect(800, -100, 260, 362), nbSize, nbWork, 12);
        Check("小本子位置：她探出屏幕上邊時頂邊貼著工作區", nbHigh.Y == 0);
        var nbSecond = NotebookPlace.Place(new CompanionPlace.Rect(2000, 300, 260, 362), nbSize, new CompanionPlace.Rect(1920, 0, 1920, 1040), 12);
        Check("小本子位置：第二塊屏幕上照樣在她右邊", nbSecond.X == 2000 + 260 - 12);
        var nbTiny = NotebookPlace.Place(new CompanionPlace.Rect(100, 100, 260, 362), nbSize, new CompanionPlace.Rect(0, 0, 300, 500), 12);
        Check("小本子位置：屏幕比本子還小時貼左上角", nbTiny.X == 0 && nbTiny.Y == 0);
        // 主桌寵頁面交給外殼轉的事（companionCall 的 fn）：外殼只認名單裡的；頁面新加了一種、名單忘了加，額外那隻就收不到（送禮那一幕曾經這樣）
        Check("轉話名單：認 celebrate / chat / answerRoll / miniGift", new[] { "celebrate", "chat", "answerRoll", "miniGift" }.All(CompanionCallRule.Allows));
        Check("轉話名單：別的不認", !CompanionCallRule.Allows("eval") && !CompanionCallRule.Allows(null) && !CompanionCallRule.Allows(""));
        var indexHtml = FindUp(Path.Combine("app", "web", "index.html"));
        Check("轉話名單：找得到 index.html", indexHtml != null);
        if (indexHtml != null)
        {
            var fns = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(indexHtml), @"companionCall:\s*\{[^}]*?fn:\s*'(\w+)'")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            Check("轉話名單：頁面裡交出去的 fn 都在名單裡（" + string.Join("、", fns) + "）", fns.Count >= 4 && fns.All(CompanionCallRule.Allows));
        }

        // Antigravity 2.34 起令牌寫在 daemon\hub_<端口>.json（不在啟動參數裡了），挑法和 macOS 的 tests/antigravity_quota_probe.sh 一樣
        {
            object H(string json) => Js(JsonDocument.Parse(json).RootElement);
            Func<int, bool> alive = pid => pid != 999;
            var now = new DateTime(2026, 11, 22, 12, 0, 0);
            var h1 = AntigravityQuota.PickHub(new[] { (H("{\"pid\":10,\"httpsPort\":51880,\"httpPort\":51881,\"lsVersion\":\"2.34.0\",\"csrfToken\":\"tok\"}"), now) }, alive);
            Check("hub：取 pid、https 端口、令牌", h1 != null && h1.Value.pid == 10 && h1.Value.token == "tok" && h1.Value.port == 51880);
            Check("hub：沒有文件 = null（退回查啟動參數）", AntigravityQuota.PickHub(new (object, DateTime)[0], alive) == null);
            var h2 = AntigravityQuota.PickHub(new[] {
                (H("{\"pid\":10,\"httpsPort\":1,\"csrfToken\":\"old\"}"), now.AddHours(-1)),
                (H("{\"pid\":999,\"httpsPort\":2,\"csrfToken\":\"dead\"}"), now.AddHours(1)),
                (H("{\"pid\":11,\"httpsPort\":3,\"csrfToken\":\"new\"}"), now),
                (H("{\"pid\":12,\"httpsPort\":4,\"csrfToken\":\"\"}"), now.AddHours(2)),
                ("not json", now.AddHours(3)),
            }, alive);
            Check("hub：進程沒了的、令牌空的、壞文件都不認，活著的裡取最新", h2 != null && h2.Value.token == "new" && h2.Value.port == 3);
            var h3 = AntigravityQuota.PickHub(new[] { (H("{\"pid\":10,\"csrfToken\":\"tok\"}"), now) }, alive);
            Check("hub：沒寫端口 = port 為 null（回頭查監聽端口）", h3 != null && h3.Value.port == null);
        }

        TossTests();
        BallTests();
        EconomyTests();
        TodoTests();
        MoveFileTests();
        GameChecks();
        Console.WriteLine(fails == 0 ? "全部通過" : $"{fails} 項失敗");
        return fails == 0 ? 0 : 1;
    }

    // 兩段 JSON 一樣（對象不看鍵的順序，數字按值比）
    static bool SameJson(JsonElement a, JsonElement b)
    {
        if (a.ValueKind != b.ValueKind) return false;
        switch (a.ValueKind)
        {
            case JsonValueKind.Object:
                var pa = a.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                var pb = b.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                return pa.Count == pb.Count && pa.All(kv => pb.TryGetValue(kv.Key, out var v) && SameJson(kv.Value, v));
            case JsonValueKind.Array:
                var la = a.EnumerateArray().ToList(); var lb = b.EnumerateArray().ToList();
                return la.Count == lb.Count && la.Zip(lb, SameJson).All(x => x);
            case JsonValueKind.Number: return a.GetDecimal() == b.GetDecimal();
            case JsonValueKind.String: return a.GetString() == b.GetString();
            default: return true;
        }
    }

    // 把 JSON 轉成和 Windows 上 JavaScriptSerializer 一樣的形狀：對象 → Dictionary，數組 → object[]，整數 → int，小數 → decimal
    static object Js(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().ToDictionary(p => p.Name, p => Js(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().Select(Js).ToArray(),
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.TryGetInt32(out var i) ? (object)i : e.GetDecimal(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    // ---- 丟出去（DeskPet-Lite，TossPhysics.cs） ----
    static void TossTests()
    {
        var one = new List<TossPhysics.Screen> { new TossPhysics.Screen(new TossPhysics.Rect(0, 0, 1920, 1080), new TossPhysics.Rect(0, 0, 1920, 1040)) };
        TossPhysics.Mover M(double x, double y, double vx, double vy) => new TossPhysics.Mover { X = x, Y = y, W = 260, H = 362, Vx = vx, Vy = vy };
        double Run(ref TossPhysics.Mover m, double decel, IList<TossPhysics.Screen> sc, out string side, double maxT = 20)
        {
            double t = 0; side = null;
            while (m.Speed > 0 && t < maxT) { side = TossPhysics.Advance(ref m, 1 / 60.0, decel, sc, false); t += 1 / 60.0; if (side != null) break; }
            return t;
        }

        // 放手速度
        var trail = new List<(double, double, double)> { (0.0, 0, 0), (0.9, 100, 0), (0.95, 150, 0), (1.0, 200, 0) };
        var (vx, vy) = TossPhysics.ReleaseVelocity(trail, 1.0, 4000);
        Check("放手速度只看最後 0.12 秒", Math.Abs(vx - 1000) < 1 && vy == 0);
        (vx, vy) = TossPhysics.ReleaseVelocity(new List<(double, double, double)> { (0.0, 0, 0), (0.5, 300, 0), (1.0, 300, 0) }, 1.0, 4000);
        Check("放手前停住：速度 0", vx == 0 && vy == 0);
        (vx, vy) = TossPhysics.ReleaseVelocity(new List<(double, double, double)> { (0.95, 0, 0), (1.0, 3000, 4000) }, 1.0, 4000);
        Check("速度上限等比例縮", Math.Abs(Math.Sqrt(vx * vx + vy * vy) - 4000) < 1 && Math.Abs(vx / vy - 0.75) < 1e-6);

        // 摩擦力：停下時間 = v / a，距離 = v² / 2a（和幀率無關）
        var m1 = M(200, 300, 1400, 0);
        var t1 = Run(ref m1, 2800, one, out _);
        Check("木地板 1400 px/s 約 0.5 秒停", Math.Abs(t1 - 0.5) < 0.03);
        Check("滑行距離 = v²/2a", Math.Abs((m1.X - 200) - 1400.0 * 1400 / 2 / 2800) < 2);
        var m2 = M(200, 300, 700, 0);
        var t2 = Run(ref m2, 2800, one, out _);
        Check("越大力滑越久", t1 > t2 * 1.9);
        var a60 = M(200, 300, 1000, 0); var a144 = M(200, 300, 1000, 0);
        while (a60.Speed > 0) TossPhysics.Advance(ref a60, 1 / 60.0, 2800, one, false);
        while (a144.Speed > 0) TossPhysics.Advance(ref a144, 1 / 144.0, 2800, one, false);
        Check("60 和 144 FPS 滑一樣遠", Math.Abs(a60.X - a144.X) < 1);
        Check("冰面比木地板滑", TossPhysics.Friction("ice") < TossPhysics.Friction("wood") && TossPhysics.Friction("wood") < TossPhysics.Friction("carpet") && TossPhysics.Friction("???") == TossPhysics.Friction("wood"));

        // 撞牆
        var w = M(1500, 300, 3000, 0);
        string side;
        Run(ref w, 2800, one, out side);
        Check("撞右牆反彈回來、留在螢幕裡", side == null && w.X + w.W <= 1920 && w.X < 1660);
        var d = M(1500, 300, 3000, 0);
        side = null;
        for (int i = 0; i < 120 && side == null; i++) side = TossPhysics.Advance(ref d, 1 / 60.0, 2800, one, true);
        Check("貼邊模式：撞右牆回傳 right、停住", side == "right" && d.Speed == 0 && Math.Abs(d.X + d.W - 1920) < 0.01);
        var down = M(800, 600, 0, 3000);
        Run(ref down, 2800, one, out _);
        Check("往下撞到工作列上緣反彈", down.Y + down.H <= 1040 && down.Y < 678);
        var up = M(800, 100, 0, -3000);
        Run(ref up, 2800, one, out side);
        Check("往上撞到頂、貼邊模式也只反彈", side == null && up.Y >= 0);

        // 看得見的範圍：視窗周圍透明的邊可以超出螢幕，人物本身碰到邊才反彈
        var vis = M(1500, 300, 3000, 0); vis.IL = 0.1; vis.IR = 0.1;
        double maxRight = 0;
        for (int i = 0; i < 120; i++) { TossPhysics.Advance(ref vis, 1 / 60.0, 2800, one, false); maxRight = Math.Max(maxRight, vis.Right); }
        Check("人物右緣碰到螢幕邊才反彈（視窗可以超出透明的那截）", Math.Abs(maxRight - 1920) < 0.01);
        var visDown = M(800, 600, 0, 3000); visDown.IB = 0.05;
        double maxBottom = 0;
        for (int i = 0; i < 120; i++) { TossPhysics.Advance(ref visDown, 1 / 60.0, 2800, one, false); maxBottom = Math.Max(maxBottom, visDown.Bottom); }
        Check("往下：看得見的底邊貼到工作列上緣", Math.Abs(maxBottom - 1040) < 0.01);

        // 雙螢幕：右邊接著一塊（比較矮）。可以滑過去；滑到矮螢幕下面的空洞會被夾回
        var two = new List<TossPhysics.Screen> {
            new TossPhysics.Screen(new TossPhysics.Rect(0, 0, 1920, 1080), new TossPhysics.Rect(0, 0, 1920, 1040)),
            new TossPhysics.Screen(new TossPhysics.Rect(1920, 0, 3200, 720), new TossPhysics.Rect(1920, 0, 3200, 720)) };
        var cross = M(1500, 200, 3000, 0);
        Run(ref cross, 2800, two, out _);
        Check("滑到相鄰的螢幕", cross.X > 1920);
        var hole = M(1500, 650, 3000, 0);   // 中心 y = 831，右邊螢幕只到 720：右邊是牆
        Run(ref hole, 2800, two, out _);
        Check("右邊螢幕比較矮：下半段撞牆反彈", hole.X + hole.W <= 1920);
        var left = new List<TossPhysics.Screen> {
            new TossPhysics.Screen(new TossPhysics.Rect(-1280, 0, 0, 1024), new TossPhysics.Rect(-1280, 0, 0, 984)),
            new TossPhysics.Screen(new TossPhysics.Rect(0, 0, 1920, 1080), new TossPhysics.Rect(0, 0, 1920, 1040)) };
        var neg = M(300, 300, -3000, 0);
        Run(ref neg, 2800, left, out _);
        Check("左邊螢幕座標是負的也能滑過去", neg.X < 0 && neg.X >= -1280);

        // 互撞
        var a = M(0, 0, 2000, 0); var b = M(30, 0, 0, 0);
        Check("撞到：交換速度", TossPhysics.Collide(ref a, ref b) && b.Vx > 1500 && a.Vx < 400 && a.Vx >= 0);
        Check("撞完推開不再重疊", !TossPhysics.Overlap(TossPhysics.BodyBox(a), TossPhysics.BodyBox(b)));
        var c = M(0, 0, -500, 0); var e = M(30, 0, 0, 0);
        Check("正在分開不算撞", !TossPhysics.Collide(ref c, ref e) && e.Vx == 0);
        var f = M(0, 0, 2000, 0); var g = M(600, 0, 0, 0);
        Check("離很遠不算撞", !TossPhysics.Collide(ref f, ref g));
        var near1 = M(0, 0, 2000, 0); var near2 = M(150, 0, 0, 0);
        Check("看得見的範圍疊到、身體還沒碰到：不算撞",
            TossPhysics.Overlap(TossPhysics.VisibleBox(near1), TossPhysics.VisibleBox(near2)) && !TossPhysics.Collide(ref near1, ref near2));
        Check("傾斜方向跟著水平速度、有上限", TossPhysics.Lean(2000, 1) > 0 && TossPhysics.Lean(-2000, 1) < 0 && TossPhysics.Lean(99999, 1) == TossPhysics.MaxLean);

        // 重力（活潑模式）：放手掉下來、落地彈一下站穩、地上才有摩擦
        int Fall(ref TossPhysics.Mover m, IList<TossPhysics.Screen> sc, int max = 600)
        {
            int n = 0;
            while (n < max && !TossPhysics.AtRest(m, sc)) { TossPhysics.Advance(ref m, 1 / 60.0, 2800, sc, false, TossPhysics.Gravity, TossPhysics.SettleSpeed); n++; }
            return n;
        }
        var drop = M(800, 100, 0, 0);
        Check("空中靜止不算停", !TossPhysics.AtRest(drop, one) && !TossPhysics.Grounded(drop, one));
        var frames = Fall(ref drop, one);
        Check("放手掉到工作列上站好", TossPhysics.Grounded(drop, one) && Math.Abs(drop.Bottom - 1040) < 1 && drop.X == 800);
        Check("掉下來不到 2 秒就站穩", frames < 120);
        var standing = M(800, 1040 - 362, 0, 0);
        Check("站在地上不動就是停了", TossPhysics.AtRest(standing, one));
        var arc = M(200, 600, 1500, -1500);
        double top = arc.Y;
        for (int i = 0; i < 600 && !TossPhysics.AtRest(arc, one); i++) { TossPhysics.Advance(ref arc, 1 / 60.0, 2800, one, false, TossPhysics.Gravity, TossPhysics.SettleSpeed); top = Math.Min(top, arc.Y); }
        Check("往上丟：先往上飛再落地停下", top < 600 - 100 && TossPhysics.AtRest(arc, one) && arc.X > 200);
        // 空中沒有摩擦：同樣水平速度，從高處丟比在地上推滑得遠
        var air = M(100, 100, 1200, 0); var ground = M(100, 1040 - 362, 1200, 0);
        Fall(ref air, one); Fall(ref ground, one);
        Check("空中不減速，落地後才滑", air.X > ground.X + 100);
        // 雙螢幕：右邊比較矮，從右邊螢幕掉下來落在它自己的工作區底
        var hi = M(2200, 100, 0, 0);
        Fall(ref hi, two);
        Check("矮螢幕上掉到它自己的底", Math.Abs(hi.Bottom - 720) < 1);
        Check("沒重力時照舊：速度零就不動", TossPhysics.Advance(ref standing, 1 / 60.0, 2800, one, false) == null && standing.Y == 1040 - 362);

        // 站在視窗上面（設計第 6 項）：往下掉時落在頂邊上，往上飛時穿過去；中線不在那一段上就掉到地上
        int FallL(ref TossPhysics.Mover m, IList<TossPhysics.Ledge> ls, int max = 600)
        {
            int n = 0;
            while (n < max && !TossPhysics.AtRest(m, one, ls)) { TossPhysics.Advance(ref m, 1 / 60.0, 2800, one, false, TossPhysics.Gravity, TossPhysics.SettleSpeed, ls); n++; }
            return n;
        }
        var shelf = new List<TossPhysics.Ledge> { new TossPhysics.Ledge(600, 1200, 600) };   // 中線 930 在 600～1200 上
        var onto = M(800, 100, 0, 0);
        FallL(ref onto, shelf);
        Check("掉下來落在視窗頂上", Math.Abs(onto.Bottom - 600) < 1 && TossPhysics.OnLedge(onto, shelf) == 0 && TossPhysics.AtRest(onto, one, shelf));
        var beside = M(1300, 100, 0, 0);   // 中線 1430 不在那一段上
        FallL(ref beside, shelf);
        Check("不在頂邊上方：照樣掉到工作列", Math.Abs(beside.Bottom - 1040) < 1);
        var below = M(800, 500, 0, 0);     // 腳已經在頂邊下面：不會被拉上去
        FallL(ref below, shelf);
        Check("腳在頂邊下面放手：掉到地上，不會被吸上去", Math.Abs(below.Bottom - 1040) < 1);
        var slide = onto; slide.Vx = 1500;
        FallL(ref slide, shelf);
        Check("在視窗頂上滑出邊：掉下去", Math.Abs(slide.Bottom - 1040) < 1 && slide.X > 1200 - 130);
        Check("沒有 ledges 時和以前一樣", TossPhysics.OnLedge(onto, null) == -1 && !TossPhysics.Standing(onto, one, null));
        // 頂邊被蓋住的部分扣掉
        var segs = TossPhysics.VisibleSegments(0, 1000, new[] { (200.0, 300.0), (250.0, 500.0), (900.0, 1200.0) });
        Check("頂邊扣掉被蓋住的：剩 0-200、500-900", segs.Count == 2 && segs[0] == (0, 200) && segs[1] == (500, 900));
        Check("整段被蓋住：沒有能站的", TossPhysics.VisibleSegments(100, 200, new[] { (0.0, 300.0) }).Count == 0);
        // 自己跳上去：算出來的速度真的落在那個頂邊上
        var floorPet = M(300, 1040 - 362, 0, 0);
        var desk = new List<TossPhysics.Ledge> { new TossPhysics.Ledge(700, 1300, 800) };
        Check("跳得到：找到頂邊", TossPhysics.Climb(floorPet, desk, 1, out var cvx, out var cvy) && cvy < 0 && cvx > 0);
        floorPet.Vx = cvx; floorPet.Vy = cvy;
        FallL(ref floorPet, desk);
        Check("照算出來的速度跳：站在頂邊上", TossPhysics.OnLedge(floorPet, desk) == 0);
        Check("太高跳不上去", !TossPhysics.Climb(M(300, 1040 - 362, 0, 0), new List<TossPhysics.Ledge> { new TossPhysics.Ledge(700, 1300, 300) }, 1, out _, out _));
        Check("太遠跳不過去", !TossPhysics.Climb(M(0, 1040 - 362, 0, 0), new List<TossPhysics.Ledge> { new TossPhysics.Ledge(1500, 1900, 800) }, 1, out _, out _));
        Check("太窄站不下", !TossPhysics.Climb(M(300, 1040 - 362, 0, 0), new List<TossPhysics.Ledge> { new TossPhysics.Ledge(700, 750, 800) }, 1, out _, out _));
    }

    static BallPhysics.State Ball(double x, double y, double vx, double vy) => new BallPhysics.State { X = x, Y = y, Vx = vx, Vy = vy, R = 16 };
    /// <summary>跑 secs 秒（每步 1/60）；回傳第一次得分的線（沒有 = -1）和停下來沒</summary>
    static (int scored, bool asleep) Run(ref BallPhysics.State s, BallPhysics.Field f, double secs)
    {
        int scored = -1; bool asleep = false;
        for (double t = 0; t < secs - 1e-9 && !asleep; t += 1 / 60.0)
        {
            var k = BallPhysics.Step(ref s, f, 1 / 60.0, out asleep);
            if (scored < 0) scored = k;
        }
        return (scored, asleep);
    }

    static void TodoTests()
    {
        var mon = new DateTime(2026, 12, 7, 8, 0, 0);   // 星期一 8:00
        Check("待辦：每天，過了兩天多 → 下一個 8 點", TodoRule.Next(mon, "daily", new DateTime(2026, 12, 9, 9, 0, 0)) == new DateTime(2026, 12, 10, 8, 0, 0));
        Check("待辦：每天，還沒到今天 8 點 → 今天 8 點", TodoRule.Next(mon, "daily", new DateTime(2026, 12, 9, 7, 0, 0)) == new DateTime(2026, 12, 9, 8, 0, 0));
        Check("待辦：平日，週五過了 → 下週一", TodoRule.Next(new DateTime(2026, 12, 11, 8, 0, 0), "weekdays", new DateTime(2026, 12, 11, 9, 0, 0)) == new DateTime(2026, 12, 14, 8, 0, 0));
        Check("待辦：平日，新增在週六 → 挪到週一", TodoRule.First(new DateTime(2026, 12, 12, 8, 0, 0), "weekdays") == new DateTime(2026, 12, 14, 8, 0, 0));
        Check("待辦：每週，過了三週 → 第四週", TodoRule.Next(mon, "weekly", new DateTime(2026, 12, 28, 9, 0, 0)) == new DateTime(2027, 1, 4, 8, 0, 0));
        Check("待辦：不重複就原樣", TodoRule.Next(mon, "none", new DateTime(2026, 12, 9, 9, 0, 0)) == mon);

        var now = new DateTime(2026, 12, 9, 15, 30, 0);
        var once = new TodoItem { Id = "a", Text = "交報告", At = TodoRule.Ms(now.AddMinutes(-1)) };
        var daily = new TodoItem { Id = "b", Text = "喝藥", Repeat = "daily", At = TodoRule.Ms(now.AddMinutes(-5)) };
        var later = new TodoItem { Id = "c", Text = "倒垃圾", At = TodoRule.Ms(now.AddHours(1)) };
        var noTime = new TodoItem { Id = "d", Text = "買牛奶" };
        var list = new List<TodoItem> { once, daily, later, noTime };
        var due = TodoRule.Due(list, now);
        Check("待辦：到點的照先後提醒、沒到的和沒時間的不提", due.Count == 2 && due[0] == daily && due[1] == once);
        Check("待辦：不重複的提醒過就記著，不再提", once.Fired && TodoRule.Due(list, now.AddMinutes(1)).Count == 0);
        Check("待辦：每天的排到明天同一時間", TodoRule.Local(daily.At) == now.AddMinutes(-5).AddDays(1));
        TodoRule.Complete(once, now);
        Check("待辦：勾完成", once.Done && once.DoneAt == TodoRule.Ms(now));
        TodoRule.Complete(daily, now);
        Check("待辦：重複的勾完成 = 跳過下一次（還沒到點先做完）", !daily.Done && TodoRule.Local(daily.At) == now.AddMinutes(-5).AddDays(2));
        Check("待辦：完成的三天內留著", !TodoRule.Prune(list, now.AddDays(2)) && list.Contains(once));
        Check("待辦：完成超過三天清掉", TodoRule.Prune(list, now.AddDays(4)) && !list.Contains(once));
    }

    static void MoveFileTests()
    {
        var js = "{\"format\":\"deskpet-lite-move\",\"名字\":\"小克\",\"tokens\":12345}";
        var a = MoveFile.Seal(js); var b = MoveFile.Seal(js);
        Check("搬家檔：加密後解得回來（含中文）", MoveFile.Open(a) == js);
        Check("搬家檔：看不到明文、每次加密不一樣", !System.Text.Encoding.UTF8.GetString(a).Contains("tokens") && !a.SequenceEqual(b));
        Check("搬家檔：不是搬家檔回傳 null", MoveFile.Open(System.Text.Encoding.UTF8.GetBytes("{\"a\":1}")) == null && MoveFile.Open(new byte[0]) == null);
        var bad = (byte[])a.Clone(); bad[bad.Length - 1] ^= 0x55;
        Check("搬家檔：壞掉的不會當掉", MoveFile.Open(bad) == null || MoveFile.Open(bad) != js);
    }

    static void EconomyTests()
    {
        // 曲線
        Check("Token：第一張顯卡每秒 1、超頻 10 級 +150%", Math.Abs(Economy.Prod(0) - 1) < 1e-9 && Math.Abs(Economy.Prod(0, 10) - 2.5) < 1e-9);
        Check("Token：第二張顯卡 1500、之後每張 ×3.85", Economy.Price(1) == 1500 && Math.Abs(Economy.Price(3) / Economy.Price(2) - 3.85) < 1e-9);
        var s = new Economy.State();
        Check("Token：新錢包 1000、BB = 10 秒產出", s.Tokens == 1000 && s.BB == 10);

        // 掛機：一次最多算 5 秒；秘書工作兩倍，多的記在她名下
        var got = Economy.Accrue(s, 60, null);
        Check("Token：睡眠回來一次最多算 5 秒", Math.Abs(got - 5) < 1e-9 && Math.Abs(s.Tokens - 1005) < 1e-9);
        got = Economy.Accrue(s, 2, new[] { "claude", "gemini" });
        Check("Token：秘書工作時兩倍、多的平分", Math.Abs(got - 4) < 1e-9 && Math.Abs(s.WorkBy["claude"] - 1) < 1e-9 && Math.Abs(s.EarnedWork - 2) < 1e-9);

        // 互動獎勵有冷卻
        var cool = new Dictionary<string, double>();
        var a = Economy.Reward(s, "pat", 100, cool); var b = Economy.Reward(s, "pat", 101, cool); var c = Economy.Reward(s, "pat", 103.1, cool);
        Check("Token：摸頭 2 秒產出、3 秒冷卻", a == 2 && b == 0 && c == 2);
        Check("Token：不認得的獎勵不給", Economy.Reward(s, "hug", 200, cool) == 0);

        // 圖鑑加成：每張卡的份量 = 1 / 稀有度機率；收齊兩倍
        Economy.Card K(string id, Economy.Rarity r) => new Economy.Card { Id = id, Rarity = r };
        var deck = new List<Economy.Card>();
        for (int i = 0; i < 17; i++) deck.Add(K("n" + i, Economy.Rarity.N));
        for (int i = 0; i < 2; i++) deck.Add(K("sr" + i, Economy.Rarity.SR));
        deck.Add(K("ssr0", Economy.Rarity.SSR));
        // N 每張 1/0.85、SR 10、SSR 20：總共 17/0.85 + 20 + 20 = 60
        Check("圖鑑加成：沒卡 0、收齊 1", Economy.CollectionOf(deck, new HashSet<string>()) == 0 && Math.Abs(Economy.CollectionOf(deck, new HashSet<string>(deck.Select(x => x.Id))) - 1) < 1e-9);
        Check("圖鑑加成：一張 SSR 佔 1/3", Math.Abs(Economy.CollectionOf(deck, new HashSet<string> { "ssr0" }) - 20.0 / 60) < 1e-9);
        deck.Add(K("ssr1", Economy.Rarity.SSR));   // 張數多少不影響每張的份量
        var ssr = Economy.CollectionOf(deck, new HashSet<string> { "ssr1" }); var n0 = Economy.CollectionOf(deck, new HashSet<string> { "n0" });
        var sr = Economy.CollectionOf(deck, new HashSet<string> { "sr0" });
        Check("圖鑑加成：SSR : SR : N = 17 : 8.5 : 1", Math.Abs(ssr / n0 - 17) < 1e-9 && Math.Abs(sr / n0 - 8.5) < 1e-9);
        var full = new Economy.State { Collection = 1 }; var half = new Economy.State { Collection = 0.5 };
        Check("圖鑑加成：收齊掛機兩倍、一半 1.5 倍", Math.Abs(Economy.Accrue(full, 1, null) - 2) < 1e-9 && Math.Abs(Economy.Accrue(half, 1, null) - 1.5) < 1e-9);
        Check("圖鑑加成：互動獎勵也吃", Economy.Reward(full, "play", 0, new Dictionary<string, double>()) == 10);

        // 升級、超頻、餵食
        var w = new Economy.State { Tokens = 1600 };
        Check("Token：買得起才升級", Economy.Upgrade(w) && w.Tier == 1 && Math.Abs(w.Tokens - 100) < 1e-9 && !Economy.Upgrade(w));
        w.Tokens = 1000;
        Check("Token：超頻花一分鐘產出", Economy.Overclock(w) && w.Oc == 1 && Math.Abs(w.Tokens - (1000 - 180)) < 1e-9);
        Check("Token：升級後超頻歸零", Economy.Upgrade(new Economy.State { Tier = 1, Oc = 5, Tokens = 1e9 }));
        var f = new Economy.State { Tokens = 59 };
        Check("Token：餵食固定 60、不夠就不能餵", !Economy.Feed(f) && f.Tokens == 59);
        var last = new Economy.State { Tier = Economy.Gpus.Length - 1, Tokens = 1e30 };
        Check("Token：最後一張不能再升", last.NextCost == null && !Economy.Upgrade(last));

        // 標準進度：到最後一張約 300 小時
        var hourly = Economy.Reference();
        Console.WriteLine($"  最後一張顯卡約 {hourly.Count} 小時；第 1 抽 {Economy.PullCost(0)}，第 1500 抽 {Economy.Fmt(Economy.PullCost(1500))}");
        Check("Token：標準進度到最後一張 280～330 小時", hourly.Count >= 280 && hourly.Count <= 330);
        Check("Token：抽卡越抽越貴", Economy.PullCost(0) <= Economy.PullCost(150) && Economy.PullCost(150) < Economy.PullCost(1500));

        // 照標準進度、兩成收入拿去抽：每小時大約 15 抽
        {
            double bal = Economy.StartTokens, budget = 0, secs = 0; int t = 0, oc = 0, pulls = 0, at50 = 0, at200 = 0;
            while (secs < 200 * 3600)
            {
                var p = Economy.Prod(t, oc);
                bal += p * 10 * 0.8; budget += p * 10 * 0.2; secs += 10;
                while (budget >= Economy.PullCost(pulls)) { budget -= Economy.PullCost(pulls); pulls++; }
                while (true)
                {
                    double uc = Economy.Price(t + 1), ug = Economy.Prod(t + 1) - p, best = uc / ug; var up = true; var cost = uc;
                    if (oc < Economy.OcMax) { double occ = Economy.OcPrice(t, oc), og = Economy.Prod(t, oc + 1) - p; if (occ / og < best) { up = false; cost = occ; } }
                    if (bal < cost || t >= Economy.Gpus.Length - 1) break;
                    bal -= cost; if (up) { t++; oc = 0; } else oc++; p = Economy.Prod(t, oc);
                }
                if (secs == 50 * 3600) at50 = pulls;
            }
            at200 = pulls;
            var rate = (at200 - at50) / 150.0;
            Console.WriteLine($"  標準進度每小時 {rate:0.0} 抽");
            Check("Token：標準進度每小時 13～17 抽", rate >= 13 && rate <= 17);
        }

        // 卡片
        Check("卡片：彩蛋角色、貼邊、眨眼、頭像不算", Economy.CardOf("egg-claude", "happy.webp") == null && Economy.CardOf("claude", "edge_left.webp") == null
            && Economy.CardOf("claude", "idle-blink.webp") == null && Economy.CardOf("claude", "avatar.webp") == null && Economy.CardOf("claude", "idle.webp") == null);
        Check("卡片：節日 SSR、問候 SR、其他 N", Economy.CardOf("claude", "fest_xmas.webp").Rarity == Economy.Rarity.SSR
            && Economy.CardOf("claude", "greet_morning.webp").Rarity == Economy.Rarity.SR && Economy.CardOf("claude", "happy.webp").Rarity == Economy.Rarity.N);
        var root = System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../../../characters");
        var all = new List<Economy.Card>();
        foreach (var dir in System.IO.Directory.GetDirectories(root))
            foreach (var file in System.IO.Directory.GetFiles(dir))
            { var card = Economy.CardOf(System.IO.Path.GetFileName(dir), System.IO.Path.GetFileName(file)); if (card != null) all.Add(card); }
        Console.WriteLine($"  圖鑑 {all.Count} 張（N {all.Count(x => x.Rarity == Economy.Rarity.N)}、SR {all.Count(x => x.Rarity == Economy.Rarity.SR)}、SSR {all.Count(x => x.Rarity == Economy.Rarity.SSR)}）");
        Check("卡片：圖鑑讀得到（800 張上下）", all.Count > 700 && all.Count < 950);

        // 抽卡：錢不夠不能抽；重複的退 1/3
        var rnd = new Random(7);
        var poor = new Economy.State { Tokens = 1 };
        Check("抽卡：錢不夠不能抽", Economy.Pull(poor, all, rnd) == null && poor.Pulls == 0 && poor.Tokens == 1);
        var one = new List<Economy.Card> { all[0] };
        var rich = new Economy.State { Tokens = 1e12 };
        var p1 = Economy.Pull(rich, one, rnd).Value; var before = rich.Tokens; var p2 = Economy.Pull(rich, one, rnd).Value;
        Check("抽卡：第一次是新卡、重複的退 1/3", p1.isNew && !p2.isNew && p2.refund == Math.Floor(Economy.PullCost(1) / 3)
            && Math.Abs(before - rich.Tokens - (Economy.PullCost(1) - p2.refund)) < 1e-6);

        // 全圖鑑的期望抽數 ≈ 2223（≈ 148 小時）
        var runs = new List<int>();
        for (int i = 0; i < 60; i++)
        {
            var owned = new HashSet<string>(); int n = 0;
            while (owned.Count < all.Count) { n++; owned.Add(Economy.Draw(all, owned, rnd).Id); }
            runs.Add(n);
        }
        var mean = runs.Average();
        Console.WriteLine($"  全圖鑑平均 {mean:0} 抽 ≈ {mean / Economy.PullsPerHour:0} 小時");
        Check("抽卡：全圖鑑平均 120～180 小時", mean / Economy.PullsPerHour >= 120 && mean / Economy.PullsPerHour <= 180);
        Check("數字顯示：萬、億", Economy.Fmt(12345) == "1.23萬" && Economy.Fmt(3.2e9) == "32.0億" && Economy.Fmt(950) == "950");
    }

    static void BallTests()
    {
        BallPhysics.Field F() => new BallPhysics.Field { Floor = 1000, Left = 0, Right = 1920, Bounce = 0.7 };
        var s = Ball(500, 300, 0, 0);
        var r = Run(ref s, F(), 6);
        Check("球：掉下來彈幾下停在地上", r.asleep && Math.Abs(s.Y - 984) < 0.5);
        s = Ball(1800, 984, 1500, 0);
        Run(ref s, F(), 0.2);
        Check("球：撞螢幕右邊彈回來", s.Vx < 0 && s.X + s.R <= 1920 + 1e-6);
        s = Ball(300, 984, 600, 0);
        Run(ref s, F(), 8);
        Check("球：在地上滾會慢下來停住", s.Vx == 0 && s.X > 300 && s.X < 1904);
        // 瞄準：不撞東西時 flight 秒後經過目標
        var (vx, vy) = BallPhysics.Aim(100, 700, 600, 400, 0.8, 1);
        s = Ball(100, 700, vx, vy);
        var hi = new BallPhysics.Field { Floor = 5000, Left = -5000, Right = 5000 };
        for (int i = 0; i < 48; i++) BallPhysics.Step(ref s, hi, 1 / 60.0, out _);
        Check("球：瞄準算出來的速度會經過目標", Math.Abs(s.X - 600) < 2 && Math.Abs(s.Y - 400) < 6);
        // 籃框：往下穿過才算
        BallPhysics.Field Hoop()
        {
            var f = F();
            f.Lines.Add(new BallPhysics.Line(800, 600, 870, 600, 0, 1));
            f.Walls.Add(new BallPhysics.Wall(880, 450, 880, 620, 0.6));   // 籃板
            f.Walls.Add(new BallPhysics.Wall(790, 600, 790, 600, 0.5));   // 籃框前緣
            f.Walls.Add(new BallPhysics.Wall(875, 600, 875, 600, 0.5));   // 籃框後緣
            return f;
        }
        (vx, vy) = BallPhysics.Aim(500, 700, 835, 596, 0.9, 1);
        s = Ball(500, 700, vx, vy);
        Check("球：投進籃框算得分", Run(ref s, Hoop(), 2).scored == 0);
        (vx, vy) = BallPhysics.Aim(500, 700, 700, 596, 0.9, 1);
        s = Ball(500, 700, vx, vy);
        Check("球：沒投到不算", Run(ref s, Hoop(), 2).scored == -1);
        s = Ball(835, 700, 0, -1400);
        var up = Hoop(); up.Walls.Clear();
        var crossedUp = false;
        for (int i = 0; i < 12; i++) if (BallPhysics.Step(ref s, up, 1 / 60.0, out _) >= 0) crossedUp = true;
        Check("球：從下面往上穿過籃框不算", !crossedUp && s.Y < 600);
        s = Ball(784, 500, 0, 0);
        Run(ref s, Hoop(), 0.6);
        Check("球：掉在籃框外緣會往外彈開", s.X < 774);
        s = Ball(400, 950, 2000, 0);
        var net = F(); net.Walls.Add(new BallPhysics.Wall(600, 800, 600, 1000, 0.1));
        Run(ref s, net, 0.2);
        Check("球：撞到網子幾乎不彈", s.Vx <= 0 && s.Vx > -300 && s.X < 600);
        s = Ball(400, 950, 3500, 0);
        var thin = F(); thin.Walls.Add(new BallPhysics.Wall(600, 0, 600, 1000, 0.5));
        Run(ref s, thin, 0.3);
        Check("球：很快也不會穿牆", s.X < 600);
        s = Ball(300, 600, 0, 0);
        var slope = F(); slope.Walls.Add(new BallPhysics.Wall(200, 600, 600, 700, 0.3));
        Run(ref s, slope, 3);
        Check("球：放在斜的網頂上會滾下去", s.X > 600);
        // 照 gear.json 的尺寸（人物大小 100%、螢幕 100%）模擬桌寵投籃、射門，進球率要在合理範圍
        if (Environment.GetEnvironmentVariable("BALL_TUNE") is string tune)
            foreach (var v in tune.Split(';'))
            {
                var a = v.Split(',').Select(double.Parse).ToArray();
                BallPhysics.HoopSpread = a[0]; BallPhysics.GoalLow = a[1]; BallPhysics.GoalHigh = a[2]; if (a.Length > 3) { BallPhysics.GoalT0 = a[3]; BallPhysics.GoalTk = a[4]; }
                Console.WriteLine($"  TUNE {v}: 投籃 {ShotRate(true):P0} 射門 {ShotRate(false):P0}");
            }
        var rate = ShotRate(hoop: true); Console.WriteLine($"  投籃進球率 {rate:P0}");
        Check("球：桌寵投籃大約一半會進", rate > 0.3 && rate < 0.75);
        var drop = HoopDropRate(); Console.WriteLine($"  球從上面掉在籃板和柱子之間：落地 {drop:P0}");
        Check("球：掉在籃板和柱子之間不會卡住（都滾到地上）", drop > 0.99);
        rate = ShotRate(hoop: false); Console.WriteLine($"  射門進球率 {rate:P0}");
        Check("球：桌寵射門多半會進", rate > 0.5 && rate < 0.92);
        // 器材水平翻轉（使用者 2026-12-08）：鏡像後從另一邊投、踢，進球率一樣
        var mh = ShotRate(true, -1); var mg = ShotRate(false, -1);
        Console.WriteLine($"  翻轉後：投籃 {mh:P0} 射門 {mg:P0}");
        Check("球：器材翻過來投籃、射門一樣會進", Math.Abs(mh - ShotRate(true)) < 0.08 && Math.Abs(mg - rate) < 0.08);
    }

    /// <summary>小遊戲（Games.cs、games.js；規則照 HD）：賽跑每隻贏的機率一樣、差距不超過 2 秒；各遊戲的莊家優勢</summary>
    static void GameChecks()
    {
        var rng = new Random(7);
        var wins = new int[4];
        bool spreadOk = true, monotonic = true;
        for (int k = 0; k < 600; k++)
        {
            var (c, w, T) = RacePlan.Plan(4, rng);
            wins[Array.IndexOf(T, T.Min())]++;
            if (T.Max() - T.Min() > RacePlan.Spread + 1e-6) spreadOk = false;
            for (double t = 0; t < T.Max() + .1; t += .25) if (RacePlan.Pos(c[0], w[0], t + .25) < RacePlan.Pos(c[0], w[0], t)) monotonic = false;
        }
        Console.WriteLine($"  賽跑 600 場，各道第一名次數 {string.Join("/", wins)}");
        Check("賽跑：每隻贏的機率差不多（各 15%～35%）", wins.All(x => x > 90 && x < 210));
        Check("賽跑：第一到最後差距不超過 2 秒", spreadOk);
        Check("賽跑：位置只往前", monotonic);
        var (_, tt) = RacePlan.Curve(new[] { 1.0, 1.0, 1.0, 1.0, 1.0 });
        Check("賽跑：平均速度大約 9 秒跑完", tt > 9 && tt < 10);
        // 骰寶（窮舉 216 種）：大／小、押點數、豹子都是莊家略佔優勢（期望拿回 < 1）
        double big = 0, one = 0, triple = 0;
        for (int a = 1; a <= 6; a++) for (int b = 1; b <= 6; b++) for (int d = 1; d <= 6; d++)
        {
            bool tri = a == b && b == d; int s = a + b + d, n = (a == 1 ? 1 : 0) + (b == 1 ? 1 : 0) + (d == 1 ? 1 : 0);
            big += s >= 11 && !tri ? 2 : 0; one += n > 0 ? 1 + n : 0; triple += tri ? 31 : 0;
        }
        big /= 216; one /= 216; triple /= 216;
        Console.WriteLine($"  骰寶期望拿回：大 {big:F3}、押點數 {one:F3}、豹子 {triple:F3}");
        Check("骰寶：每種押法期望拿回都略小於 1", new[] { big, one, triple }.All(x => x < 1 && x > 0.85));
        // 高低牌：每一步期望拿回＝0.95（平手不算）
        double hilo = 0; int cnt = 0;
        for (int r = 1; r <= 13; r++) foreach (var k in new[] { 13 - r, r - 1 }) { var m = k > 0 ? 0.95 * 12 / k : 0; if (m >= 1.1) { hilo += m * k / 12.0; cnt++; } }
        Check("高低牌：猜一次期望拿回 0.95", Math.Abs(hilo / cnt - 0.95) < 1e-9);
        // 成就：達成就發 20／100／500 BB，同一級只發一次；一次跨好幾級每級都發
        var st = new Economy.State();
        var bb = st.BB;
        Check("成就：剛開始什麼都沒有", Economy.CheckAchievements(st).Count == 0);
        st.Counts["feed"] = 10;
        var before = st.Tokens;
        var got = Economy.CheckAchievements(st);
        Check("成就：餵 10 次拿到銅、+20 BB", got.Count == 1 && got[0].tier == 0 && Math.Abs(st.Tokens - before - 20 * bb) < 1e-6);
        Check("成就：同一級不會再發", Economy.CheckAchievements(st).Count == 0);
        st.Counts["feed"] = 500;
        got = Economy.CheckAchievements(st);
        Check("成就：一次跨兩級，銀、金都發", got.Count == 2 && Economy.AchClaimed(st, Economy.Achievements[0]) == 3);
        Check("成就：獎勵總數記在 achReward", Math.Abs(st.Counts["achReward"] - 620 * bb) < 1e-6);
        // 升級顯卡送十抽（使用者 2026-12-08）：不花錢、不算進漲價次數，用完才開始付錢
        var wal = new Economy.State { Tokens = 1e12 };
        var cards = Enumerable.Range(0, 30).Select(i => new Economy.Card { Id = "c/" + i, Character = "c", Pose = "p" + i, Rarity = Economy.Rarity.N }).ToList();
        Economy.Upgrade(wal);
        var t0 = wal.Tokens; var rr = new Random(3);
        for (int i = 0; i < 10; i++) Economy.Pull(wal, cards, rr);
        Check("顯卡升級送十抽：不花錢、抽數不變", wal.FreePulls == 0 && wal.Pulls == 0 && wal.Tokens == t0 && wal.Cards.Count > 0);
        Economy.Pull(wal, cards, rr);
        Check("顯卡升級送十抽：用完後照原價付錢", wal.Pulls == 1 && Math.Abs(t0 - wal.Tokens - (Economy.PullCost(0) - wal.Refunded)) < 1e-6);
    }

    /// <summary>照 Play.cs 的瞄準方式、gear.json 的器材尺寸，模擬 400 次，回傳進球率</summary>
    /// <summary>籃框：球從上面掉在籃板和柱子之間（使用者 2026-12-08 回報卡在那裡），要滾到地上。回傳落地的比例</summary>
    static double HoopDropRate()
    {
        var rnd = new Random(11);
        var dir = Path.Combine(AppContext.BaseDirectory, "../../../../../../app/web/gear");
        var json = (Dictionary<string, object>)Js(JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "gear.json"))).RootElement);
        var spec = (Dictionary<string, object>)json["hoop"];
        var png = File.ReadAllBytes(Path.Combine(dir, (string)spec["image"]));
        int Be(int o) => png[o] << 24 | png[o + 1] << 16 | png[o + 2] << 8 | png[o + 3];
        double H = Convert.ToDouble(spec["height"]), W = H * Be(16) / Be(20), XL = 500, YT = 1030 - H;
        (double x, double y) At(object[] p, int i = 0) => (XL + Convert.ToDouble(p[i]) * W, YT + Convert.ToDouble(p[i + 1]) * H);
        var f = new BallPhysics.Field { Floor = 1030, Left = 0, Right = 1920, Bounce = Convert.ToDouble(((Dictionary<string, object>)spec["ball"])["bounce"]) };
        foreach (object[] w in (object[])spec["walls"]) { var a = At(w); var b = At(w, 2); f.Walls.Add(new BallPhysics.Wall(a.x, a.y, b.x, b.y, Convert.ToDouble(w[4]))); }
        var r = Convert.ToDouble(((Dictionary<string, object>)spec["ball"])["radius"]);
        int ok = 0, n = 200;
        for (int i = 0; i < n; i++)
        {
            var s = new BallPhysics.State { X = XL + (0.42 + rnd.NextDouble() * 0.36) * W, Y = YT - 40 - rnd.NextDouble() * 200, Vx = (rnd.NextDouble() - 0.5) * 300, R = r };
            Run(ref s, f, 12);
            if (Math.Abs(s.Y + r - 1030) < 4) ok++;
        }
        return ok / (double)n;
    }

    static double ShotRate(bool hoop, int m = 1)
    {
        var rnd = new Random(7);
        var dir = Path.Combine(AppContext.BaseDirectory, "../../../../../../app/web/gear");
        var json = (Dictionary<string, object>)Js(JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "gear.json"))).RootElement);
        var spec = (Dictionary<string, object>)json[hoop ? "hoop" : "goal"];
        // 寬度照圖的長寬比（PNG 檔頭的 IHDR：第 16～23 位元組是寬、高）
        var png = File.ReadAllBytes(Path.Combine(dir, (string)spec["image"]));
        int Be(int o) => png[o] << 24 | png[o + 1] << 16 | png[o + 2] << 8 | png[o + 3];
        double H = Convert.ToDouble(spec["height"]), W = H * Be(16) / Be(20), XL = 500, YT = 1030 - H;
        (double x, double y) At(object[] p, int i = 0) { var u = Convert.ToDouble(p[i]); return (XL + (m > 0 ? u : 1 - u) * W, YT + Convert.ToDouble(p[i + 1]) * H); }   // 同 GearSpec.Mirrored
        var f = new BallPhysics.Field { Floor = 1030, Left = 0, Right = 1920, Bounce = Convert.ToDouble(((Dictionary<string, object>)spec["ball"])["bounce"]) };
        foreach (object[] w in (object[])spec["walls"]) { var a = At(w); var b = At(w, 2); f.Walls.Add(new BallPhysics.Wall(a.x, a.y, b.x, b.y, Convert.ToDouble(w[4]))); }
        var sc = (object[])spec["score"]; var l0 = At(sc); var l1 = At(sc, 2);
        f.Lines.Add(new BallPhysics.Line(l0.x, l0.y, l1.x, l1.y, m * Convert.ToDouble(sc[4]), Convert.ToDouble(sc[5])));
        var r = Convert.ToDouble(((Dictionary<string, object>)spec["ball"])["radius"]);
        var pts = (Dictionary<string, object>)spec["points"];
        int ok = 0, n = 400;
        for (int i = 0; i < n; i++)
        {
            BallPhysics.State s;
            double tx, ty, T;
            if (hoop)
            {
                var rim = At((object[])pts["rim"]);
                var half = Math.Abs(l1.x - l0.x) / 2;
                double hx = rim.x - m * (150 + rnd.NextDouble() * 200) + m * 20, hy = 1030 - 0.95 * 200 - 43;
                (tx, ty) = BallPhysics.HoopTarget(rim.x, rim.y, half, rnd.NextDouble());
                T = BallPhysics.HoopFlight(tx - hx, 1);
                s = new BallPhysics.State { X = hx, Y = hy, R = r };
            }
            else
            {
                var mouth = At((object[])pts["mouth"]);
                double bx = mouth.x - m * (130 + rnd.NextDouble() * 230);
                (tx, ty) = BallPhysics.GoalTarget(mouth.x, W, YT, H, 1030, r, rnd.NextDouble(), m);
                T = BallPhysics.GoalFlight(tx - bx, 1);
                s = new BallPhysics.State { X = bx, Y = 1030 - r, R = r };
            }
            var (vx, vy) = BallPhysics.Aim(s.X, s.Y, tx, ty, T, 1);
            s.Vx = vx; s.Vy = vy;
            if (Run(ref s, f, 4).scored == 0) ok++;
        }
        return ok / (double)n;
    }
}
