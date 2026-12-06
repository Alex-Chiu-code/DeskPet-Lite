using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>小本子的小窗：無邊框、置頂、透明背景（網頁由系統直接合成，同 DirectHost），整個窗口都接鼠標，
    /// 能成為前臺（收 Esc、點別處時 Deactivate 收起）。不進任務欄、不進 Alt+Tab</summary>
    sealed class NotebookHost : Forms.Form
    {
        public WebView2 Web { get; } = new WebView2 { DefaultBackgroundColor = Color.Transparent, Dock = Forms.DockStyle.Fill };

        public NotebookHost()
        {
            Text = "DeskPet-Lite 小本子";
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = Forms.FormStartPosition.Manual;
            AutoScaleMode = Forms.AutoScaleMode.None;
            Bounds = new Rectangle(-10000, -10000, 408, 720);   // 先放屏幕外加載，頁面量好尺寸再擺過來
            Controls.Add(Web);
        }

        protected override bool ShowWithoutActivation => true;   // 擺好位置以後再 Activate
        protected override Forms.CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
                return cp;
            }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetLayeredWindowAttributes(Handle, 0, 255, LWA_ALPHA);
        }
        protected override void OnPaintBackground(Forms.PaintEventArgs e) { }

        const int WS_EX_TOPMOST = 0x8, WS_EX_LAYERED = 0x80000, WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
        const uint LWA_ALPHA = 2;
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    }

    /// <summary>她的小本子（相處記錄）：右鍵「我們的小本子」在她旁邊彈出 web/notebook.html。
    /// 數據由主桌寵頁面算好（notebookFor），這裡只開關窗口、擺位置、存備份 notebook.json、在後臺補算一次。和 macOS 的 App+Notebook.swift 一樣。
    /// 消息約定見 notebook.html；設計 docs/superpowers/specs/2026-11-08-notebook-design.md</summary>
    sealed partial class Pet
    {
        NotebookHost notebook;
        string notebookCharacter;
        /// <summary>誰的右鍵打開的（"main" 或額外那隻的 id）：她走了就收起</summary>
        public string NotebookOwner { get; private set; }
        Rectangle notebookNear;      // 打開時她的窗口（物理像素）
        double notebookDpi = 1;
        bool notebookClosing, notebookBackfilling;

        // ---------------- 備份（數據目錄裡的 notebook.json，規則同 friendship.json）----------------
        static string NotebookFile => Path.Combine(Store.Data, "notebook.json");
        static void SaveNotebookFile(Dictionary<string, object> store)
        {
            try { Store.WriteJson(NotebookFile, store); } catch (Exception e) { Store.Log("保存小本子備份失敗: " + e.Message); }
        }
        /// <summary>交給 restoreNotebook 的參數：文件裡的 JSON 對象，沒有 / 壞了就是 null</summary>
        static string SavedNotebookJson() => Store.ReadJson(NotebookFile) is Dictionary<string, object> d ? Store.Json.Serialize(d) : "null";

        /// <summary>主桌寵頁面的 notebookStore（備份）、notebookBackfill（第一次 init 完、還沒補算過）</summary>
        void HandleNotebookMessage(Dictionary<string, object> m)
        {
            if (m.TryGetValue("notebookStore", out var ns) && ns is Dictionary<string, object> store) SaveNotebookFile(store);
            if (m.TryGetValue("notebookBackfill", out var nb) && nb is bool b && b) RunNotebookBackfill();
        }

        // ---------------- 補算：在後臺掃一次本機記錄 ----------------
        void RunNotebookBackfill()
        {
            if (notebookBackfilling) return;
            notebookBackfilling = true;
            // 裝 DeskPet-Lite 那天 = 數據目錄建立的時間
            long installedAt;
            try { installedAt = new DateTimeOffset(Directory.GetCreationTimeUtc(Store.Data), TimeSpan.Zero).ToUnixTimeMilliseconds(); }
            catch { installedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Task.Run(() =>
            {
                var t0 = DateTime.UtcNow;
                string json = "null"; int count = 0;
                try
                {
                    var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };   // 不和界面線程共用 Store.Json
                    var files = NotebookScan.ScanAll(home, s => js.DeserializeObject(s));
                    count = files.Sum(f => f["events"] is List<Dictionary<string, object>> l ? l.Count : 0);
                    json = js.Serialize(new Dictionary<string, object> { ["installedAt"] = installedAt, ["files"] = files });
                }
                catch (Exception e) { Store.Log("小本子補算出錯: " + e.Message); }
                var took = (DateTime.UtcNow - t0).TotalSeconds;
                ui.BeginInvoke(new Action(() =>
                {
                    notebookBackfilling = false;
                    Store.Log($"小本子補算：{count} 個事件，用時 {took:0.0}s");
                    if (json != "null") Js($"applyNotebookBackfill({json})");
                }));
            });
        }

        // ---------------- 窗口 ----------------
        void OpenOwnNotebook() => OpenNotebook(current, Host.Bounds, Host.DpiScale, "main");

        /// <summary>near：她的窗口（物理像素）；dpi：她那塊屏幕的系統縮放</summary>
        public void OpenNotebook(string character, Rectangle near, double dpi, string owner)
        {
            CloseNotebook(false);
            if (!ready || character == null) return;
            var h = new NotebookHost();
            notebook = h;
            notebookCharacter = character;
            NotebookOwner = owner;
            notebookNear = near;
            notebookDpi = dpi > 0 ? dpi : 1;
            h.Deactivate += (_, __) => { if (h == notebook) CloseNotebook(); };   // 點了別處（別的程序、桌面）
            h.Load += async (_, __) =>
            {
                try
                {
                    await h.Web.EnsureCoreWebView2Async(env);
                    if (h != notebook) return;
                    var core = h.Web.CoreWebView2;
                    Map(core);
                    core.Settings.AreDefaultContextMenusEnabled = false;
                    core.Settings.AreDevToolsEnabled = false;
                    core.Settings.IsZoomControlEnabled = false;
                    core.Settings.IsStatusBarEnabled = false;
                    core.WebMessageReceived += (_, a) =>
                    {
                        try { if (Store.Json.DeserializeObject(a.WebMessageAsJson) is Dictionary<string, object> m) HandleNotebook(h, m); }
                        catch { }
                    };
                    core.Navigate(Store.PageUrl("notebook.html"));
                }
                catch (Exception e) { Store.Log("小本子打開失敗: " + e.Message); if (h == notebook) CloseNotebook(false); }
            };
            h.Show();
        }

        /// <summary>notebook.html 發來的：ready → 取數據畫出來；size → 擺好、顯示、翻開；closed → 關窗口</summary>
        async void HandleNotebook(NotebookHost h, Dictionary<string, object> m)
        {
            if (h != notebook) return;
            if (m.TryGetValue("ready", out var rv) && rv is bool r && r)
            {
                string json = null;
                try { json = Store.Json.Deserialize<string>(await web.CoreWebView2.ExecuteScriptAsync($"JSON.stringify(notebookFor({Q(notebookCharacter)}))")); }
                catch { }
                if (h != notebook) return;
                if (string.IsNullOrEmpty(json) || json == "null") { CloseNotebook(false); return; }
                try { await h.Web.CoreWebView2.ExecuteScriptAsync($"render({json})"); } catch { }
            }
            if (m.TryGetValue("size", out var sv) && sv is Dictionary<string, object> s && s.TryGetValue("w", out var wv) && s.TryGetValue("h", out var hv))
            {
                // 網頁量的是 CSS 像素：× 系統縮放 × Windows 文本大小（WebView2 把它算進網頁縮放）= 物理像素
                var k = notebookDpi * WindowsTextScale();
                var size = new CompanionPlace.Size(Math.Ceiling(Convert.ToDouble(wv) * k), Math.Ceiling(Convert.ToDouble(hv) * k));
                var work = Forms.Screen.FromRectangle(notebookNear).WorkingArea;
                var p = NotebookPlace.Place(new CompanionPlace.Rect(notebookNear.X, notebookNear.Y, notebookNear.Width, notebookNear.Height), size,
                    new CompanionPlace.Rect(work.X, work.Y, work.Width, work.Height), Math.Round(12 * notebookDpi));
                var wasShown = h.Left > -5000;
                h.Bounds = new Rectangle((int)Math.Round(p.X), (int)Math.Round(p.Y), (int)p.W, (int)p.H);
                if (wasShown) return;
                h.Activate();
                h.Web.Focus();
                After(50, () => { if (h == notebook) try { _ = h.Web.CoreWebView2?.ExecuteScriptAsync("openBook()"); } catch { } });
            }
            if (m.TryGetValue("closed", out var cv) && cv is bool c && c) CloseNotebook(false);
        }

        /// <summary>前臺窗口換了（Pet.Start 的 ForegroundWatcher）：不是小本子自己就收起（沒能成為前臺時 Deactivate 不會來）</summary>
        void NotebookForegroundChanged()
        {
            if (notebook == null || notebookClosing || notebook.Left <= -5000) return;
            if (GetForegroundWindow() != notebook.Handle) CloseNotebook();
        }

        /// <summary>animated：先讓頁面翻回去（closeBook，翻完發 closed），頁面沒回 1 秒後也關</summary>
        public void CloseNotebook(bool animated = true)
        {
            var h = notebook;
            if (h == null) return;
            if (animated && h.Left > -5000 && !notebookClosing && h.Web.CoreWebView2 != null)
            {
                notebookClosing = true;
                try { _ = h.Web.CoreWebView2.ExecuteScriptAsync("closeBook()"); } catch { }
                After(1000, () => { if (h == notebook) CloseNotebook(false); });
                return;
            }
            notebook = null;
            notebookCharacter = null;
            NotebookOwner = null;
            notebookClosing = false;
            try { h.Hide(); } catch { }
            // 可能是從它自己網頁控件的回調裡來的（closed 消息）：Dispose 排到回調返回之後（同 Companion.Close）
            ui.BeginInvoke(new Action(() => { try { h.Close(); h.Dispose(); } catch { } }));
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    }
}
