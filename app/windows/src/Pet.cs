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
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 桌寵本體。和 macOS 版（app/mac/）做的事一樣：一個透明、置頂、不搶焦點的小窗口裡放桌寵網頁（app/web/index.html），
    /// 讀 AI 寫來的狀態文件交給網頁演，跟著前臺程序換角色，右鍵菜單 / 托盤 / 接入 AI / 額度 / 檢查更新。
    /// 窗口是 DirectHost：網頁由系統直接合成，逐像素半透明（柔和邊緣、光暈），界面線程停一下她也照樣動（見那個文件）。
    /// </summary>
    sealed partial class Pet
    {
        const string Repo = "Alex-Chiu-code/DeskPet-Lite";
        // DeskPet-Lite：關閉自動更新（原版會下載 zip 並以 -ExecutionPolicy Bypass 執行裡面的 install.ps1，沒有簽章驗證）
        static readonly bool UpdatesEnabled = false;
        CoreWebView2Environment env;   // 瀏覽器進程崩潰後要換一個新的（見 RecoverWeb）
        public DirectHost Host { get; private set; }
        WebView2 web;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        IntPtr hwnd;
        /// <summary>主桌寵現在置不置頂（額外那幾只跟著）</summary>
        public bool Topmost => Host?.Topmost ?? false;
        bool ready;
        internal static Pet Main;   // 主桌寵（賽跑要請人來湊時用）
        static bool achHooked;   // 成就通知只接一次（頁面重載會再跑一次初始化）
        string current;
        bool paused;
        public bool Paused                     // 開發者控制檯測試時，先不把真實 AI 的狀態交給桌寵
        {
            get => paused;
            set { if (paused != value) ++followEventGeneration; paused = value; }
        }
        public string ManifestJson { get; private set; } = "{}";
        readonly Dictionary<string, string> stamps = new Dictionary<string, string>();
        (string tag, string url)? latestRelease;
        string updateZip;    // 新版本的 Windows 安裝包下載地址（只認本倉庫 Releases 裡的）
        bool updating;
        Forms.NotifyIcon tray;
        Native.ForegroundWatcher foreground;
        DispatcherTimer appSwitch;
        DevConsole dev;
        TokenWindow tokenWindow;   // Token 視窗（右鍵「Token…」）
        SettingsWindow settings, characterWindow;   // 設置窗口、換角色窗口（同一套狀態，見 PushSettings）
        const double BaseWidth = 260, BaseHeight = 362;
        // 文字大小：網頁按「人物大小、文字大小」算出的畫布（網頁 CSS 尺寸），窗口 = 畫布 × 人物大小（app/web/text-size.js）
        double pageW = BaseWidth, pageH = BaseHeight;
        double pageFoot = 62;      // 畫布底欄高（網頁像素）
        double shownFootPx;        // 窗口現在的底欄在屏幕上多高（物理像素）；0 = 還沒按畫布設過

        public Pet(CoreWebView2Environment env) { this.env = env; body = new Body(this); }
        /// <summary>拖動、貼邊、能點到的區域、右鍵選單開關（每隻桌寵共用，見 Body.cs）</summary>
        readonly Body body;

        // ---------------- 啟動 ----------------
        public void Start()
        {
            Store.SyncResources();
            current = Store.Settings.TryGetValue("character", out var c) && c is string s ? s : "claude";

            Host = new DirectHost(true) { Topmost = LayerMode != "normal" };
            web = Host.Web;
            Host.MessageHook = HotKeyHook;
            Host.HandleCreated += (_, __) =>
            {
                hwnd = Host.Handle;
                ResizeHost(Scale);
                RestorePosition();
                if (SavedAway) SetMainAway(true, save: false);   // 上次關掉時主桌寵在家：照樣不出來（Pet.Away.cs）
                RegisterHideHotKey();
                Toss.Register(this);   // 丟出去、被撞（DeskPet-Lite，Toss.cs）
            };
            // 拖動 / 單擊 / 右鍵：網頁收到鼠標後交給外殼（pointer 消息，見 HandlePointer），外殼照舊處理（和 macOS 版的 DragView 一樣）
            // 鼠標只在桌寵本體、氣泡、名牌、額度上才接（hitRects），窗口其餘地方穿過去，點擊直接落到後面的窗口
            Every(TimeSpan.FromMilliseconds(250), () => { _ = UpdateHitRects(); PushVisibleArea(); MeasureNow(); body.WatchFloor(); if (!concealed) Native.TuckUnderTaskbar(hwnd); if (!dragging && !body.Sliding) { RegroundIfPending(); Toss.Settle(this); Toss.KeepAboveFloor(this); } });   // PushVisibleArea：對話框縮進螢幕裡（DeskPet-Lite）
            Every(TimeSpan.FromMilliseconds(80), body.UpdateDockHover);
            mouseWatch = new Wander.MouseWatch(this);
            Every(TimeSpan.FromMilliseconds(80), () => mouseWatch.Tick(dragging));   // 活潑模式：看滑鼠、在頭上來回摸＝摸頭
            // 換了系統縮放（改了縮放、拖到縮放不同的另一塊屏幕）：窗口按新縮放重設物理像素大小，腳底不動
            Host.DpiChanged += (_, __) => ui.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                Store.Log($"系統縮放變了：現在 {Math.Round(Host.DpiScale * 100)}%");
                body.ForgetHitRects(); body.ForgetCuts();
                ApplyScale(shownScale > 0 ? shownScale : Scale, Anchor.Feet);
                if (dock != null) ApplyDock();
            }));
            Host.Load += async (_, __) => await InitWeb();
            Host.Show();

            tray = new Forms.NotifyIcon { Text = "DeskPet-Lite", Visible = true };
            try { tray.Icon = new System.Drawing.Icon(Path.Combine(Store.Install, "AppIcon.ico")); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
            var trayMenu = new Forms.ContextMenuStrip();
            trayMenu.Opening += (_, e) => { FillMenu(trayMenu, false); e.Cancel = false; };
            tray.ContextMenuStrip = trayMenu;
            tray.DoubleClick += (_, __) => Recenter();
            tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) CallMainBack(); };   // 主桌寵回家了：點托盤圖示叫她回來

            // 前臺程序一變：重新置頂（別的置頂窗口激活後會蓋過來），停留半秒再按對照表換角色（啟動時窗口會來回搶焦點）
            appSwitch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            appSwitch.Tick += (_, __) => { appSwitch.Stop(); FollowForeground(); };
            foreground = new Native.ForegroundWatcher(() =>
            {
                ++followEventGeneration;
                fullscreenOverride = false;   // 前臺窗口換了：雙擊托盤臨時叫出來的作廢，重新按全屏規則來
                if (hwnd != IntPtr.Zero) Raise();
                NotebookForegroundChanged();   // 小本子開著、點到了別的程序：收起
                appSwitch.Stop(); appSwitch.Start();
            });

            Every(TimeSpan.FromMilliseconds(300), Poll);
            Every(TimeSpan.FromSeconds(60), () => { RefreshQuota(); RefreshCodexQuota(CodexWhy.Tick); });
            Every(TimeSpan.FromSeconds(3), WatchClaudeConfig);
            Every(TimeSpan.FromSeconds(5), () => PushRunning());   // 多桌寵：在跑的 AI 程序（開關關著、沒在集合時直接返回）
            // 鎖屏時動畫全停（看不見還在畫，白白耗電）
            SystemEvents.SessionSwitch += (_, e) =>
            {
                if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.SessionUnlock)
                    ui.BeginInvoke(new Action(() =>
                    {
                        var locked = e.Reason == SessionSwitchReason.SessionLock;
                        var wasLocked = sessionLocked; sessionLocked = locked;
                        UpdatePageHidden();
                        if (wasLocked && !locked) RefreshCodexQuota(CodexWhy.Tick);   // 鎖屏時沒查：解鎖補一次（自帶間隔，不會多問）
                    }));
            };
            // 檢查更新：啟動後 20 秒、之後每 3 小時，電腦從睡眠中醒來時也查一次（很多人的電腦一直不關機，只是合蓋）
            if (UpdatesEnabled)
            {
                Every(TimeSpan.FromHours(3), () => _ = CheckForUpdate());
                Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
                {
                    if (e.Mode != Microsoft.Win32.PowerModes.Resume) return;
                    var wake = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };   // 等網絡連上
                    wake.Tick += (__, ___) => { wake.Stop(); _ = CheckForUpdate(); };
                    wake.Start();
                };
                var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
                first.Tick += (_, __) => { first.Stop(); _ = CheckForUpdate(); };
                first.Start();
            }
        }

        static void Every(TimeSpan t, Action a)
        {
            var timer = new DispatcherTimer { Interval = t };
            timer.Tick += (_, __) => { try { a(); } catch (Exception e) { Store.Log("定時任務出錯: " + e); } };
            timer.Start();
        }

        int imageErrors;
        async Task InitWeb()
        {
            try
            {
                await web.EnsureCoreWebView2Async(env);
                var core = web.CoreWebView2;
                Map(core);
                core.NavigationStarting += (_, a) => { if (!a.Cancel) { ++followEventGeneration; ready = false; pageGathering = false; } };   // 頁面重載：集合的記錄跟著丟了
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                web.ZoomFactor = Scale * zoomFix;
                // 網頁進程 / 瀏覽器進程崩潰（顯卡驅動、系統睡眠醒來、內存不夠時偶爾會）：不處理的話她就一直停住，
                // 之後每次調網頁都報「控件已失效」
                core.ProcessFailed += (_, a) => ui.BeginInvoke(new Action(() => _ = RecoverWeb(a.ProcessFailedKind)));
                core.NavigationCompleted += async (_, a) =>
                {
                    ready = false;
                    if (!a.IsSuccess) { Store.Log("桌寵頁面加載失敗: " + a.WebErrorStatus); return; }
                    LoadCharacters();
                    // 不再 setShellPrepares(true)：副桌寵換成 DirectHost 後一秒開一隻不卡，一起預開好幾只反而卡（試驗 C：同時開 6 只停 206ms，1.3.9-test.13 集合時主桌寵卡很久）
                    await core.ExecuteScriptAsync($"restoreFriendship({SavedFriendshipJson()}); restoreNotebook({SavedNotebookJson()}); init({ManifestJson}); {LinksJs}; {Modes.LivelyJs}; setCharacter({Q(current)}, true); setAuraMode({Q(AuraMode)}); setShowName({(ShowName ? "true" : "false")}); setShowMinis({(ShowMinis ? "true" : "false")}); setMinisFrom({Q(MinisFrom)}); setAgyQuotaMode({Q(AgyQuotaMode)}); setEggsEnabled({(EggsEnabled ? "true" : "false")}); setPowerSave({(PowerSave ? "true" : "false")}); setNeverSleep({(NoSleep ? "true" : "false")}); setQuotaAggregate({(QuotaAggregate ? "true" : "false")}); setCodexResets({(CodexResets ? "true" : "false")}); setPeakStyle({Q(PeakStyle)}); setQuotaStyle({Q(QuotaStyle)}); setBubbleStyle({Q(BubbleStyle)}); setPeakSkins({Store.Json.Serialize(PeakSkins)}); setPointerBridge(true); {BreakRemindersJs}; {StudyJs}");
                    if (Store.Settings.TryGetValue("dock", out var dk) && dk is string side && EdgeDockEnabled) After(1500, () => SetDock(side));   // 上次是貼著邊的
                    // 剛更新完（上次打開的是別的版本）：讓她說一聲
                    var last = Store.Settings.TryGetValue("lastVersion", out var lv) ? lv as string : null;
                    // 「新功能」頁看到哪一版了（設置裡的小紅點用）：沒記過時，老用戶按上次的版本算（有沒看過的就亮），新安裝按當前版本（不亮）。要在下面改掉 lastVersion 之前記
                    if (!(Store.Settings.TryGetValue("whatsNewSeen", out var wn) && wn is string)) { Store.Settings["whatsNewSeen"] = last ?? Store.Version; Store.SaveSettings(); }
                    if (last != Store.Version)
                    {
                        Store.Settings["lastVersion"] = Store.Version; Store.SaveSettings();
                        // 帶上上次的版本：這版（跳過的幾版合在一起）有新功能就彈「新功能」卡片（見 whats-new.js）
                        if (last != null && Newer(Store.Version, last)) Js($"justUpdated({Q("v" + Store.Version)}, {Q(last)})");
                    }
                    ready = true;
                    if (mainAway) { UpdatePageHidden(); Js("setMainAway(true)"); }
                    if (!achHooked) { achHooked = true; Wallet.Unlocked += t => Js($"achievementUnlocked({Q(t)})"); }   // 成就（Economy.cs）：她說恭喜
                    Main = this;
                    Wallet.Init();   // Token 錢包（Wallet.cs）：開始掛機
                    Foods.StartTreats();   // 活潑模式偶爾互相請客（Food.cs）
                    Hitch.Start(ui);   // 卡頓記錄（Hitch.cs）
                    Gears.Init(this);   // 遊樂器材：擺著的擺回去（活潑模式才出現）   // 主桌寵在家：頁面照常跑，但當成藏著（不演動畫）、不算在場
                    // 多桌寵：開關關著時頁面不會再發列表，額外的窗口直接關掉；開著時等頁面熱身完發完整列表再對齊（崩潰恢復、渲染出錯重啟後也一樣）
                    CompanionsMainReloaded();
                    PushMultiPets();
                    ApplyMainPet();   // 固定了主桌寵：換成她（頁面不換，外殼自己換）
                    if (RenderRecovery.Ready()) Js("justRecovered()");   // 渲染出錯重啟回來：她自己說一聲（托盤通知在 Windows 11 上常被收進通知中心）
                    ApplySizes(anchor: Anchor.Corner);   // 解鎖過文字大小的：按畫布重設窗口，左上角不動（鎖著的尺寸不變）
                    stamps.Clear();
                    Poll();
                    RefreshQuota();
                    RefreshCodexQuota(CodexWhy.Now);
                    RefreshPlugins(tellPet: true);   // 插件舊了：等她閒下來提醒一句
                    if (CompanionsForwarding) StartForwarding();
                    FollowForeground("startup");
                };
                // 立繪加載失敗時網頁發消息過來：記進日誌（每次啟動最多 5 條），反饋裡能看出是哪張圖、為什麼
                core.WebMessageReceived += (_, a) =>
                {
                    try
                    {
                        if (!(Store.Json.DeserializeObject(a.WebMessageAsJson) is Dictionary<string, object> m)) return;
                        if (HandlePointer(m)) return;
                        if (m.ContainsKey("wander")) { Wander.Handle(this, m); return; }
                        if (m.ContainsKey("longTask")) { Hitch.Page("主桌寵 " + current, m); return; }   // 卡頓記錄（Hitch.cs）
                        if (m.ContainsKey("game")) { Games.Handle(this, m); return; }   // 小遊戲（Games.cs）
                        if (m.ContainsKey("beingPet")) { Mood.Petted(this); Wallet.Reward("pat"); return; }   // 被摸了：別隻可能吃醋（Mood.cs）、一點 Token
                        if (m.TryGetValue("aiWorking", out var aw) && aw is bool awb) { Wallet.SetWorking(this, m.TryGetValue("char", out var ac) ? ac as string : null, awb); return; }   // 演 AI 工作：Token 兩倍
                        if (m.TryGetValue("mainAway", out var ma) && ma is bool mab) { SetMainAway(mab); return; }   // 主桌寵道別完了：藏起來（Pet.Away.cs）   // 活潑模式走動（Wander.cs）
                        HandleCompanionMessage(m);   // 多桌寵：companions / companionLeave / companionCall / eggAllowed / friendship
                        // 「新功能」卡片點了「去看看」：打開設置停在「新功能」頁
                        if (m.TryGetValue("openSettings", out var tab) && tab is string t) { if (t == "character") OpenCharacterWindow(); else OpenSettings(t); return; }
                        // 按時段換衣服（網頁層判斷好了時段）：只換這個角色已有的衣服，不切換當前角色（和 macOS 的 handlePet 一致）
                        if (m.TryGetValue("wear", out var wv) && wv is Dictionary<string, object> w && w.TryGetValue("id", out var wi) && wi is string wid
                            && w.TryGetValue("skin", out var ws) && ws is string wskin && Characters().Any(c => c.id == wid)
                            && (wskin == "" || (Store.SkinChoices.TryGetValue(wid, out var wl) && wl.Any(x => x.id == wskin))))
                        { Wear(wid, wskin); return; }
                        if (imageErrors >= 5 || !m.TryGetValue("imageError", out var src)) return;
                        imageErrors++;
                        Store.Log($"立繪加載失敗: {src}");
                    }
                    catch { }
                };
                core.Navigate(Store.PageUrl("index.html"));
            }
            catch (Exception e)
            {
                Store.Log("WebView2 初始化失敗: " + e);
                Lang.Box("桌寵畫面啟動失敗：\n" + e.Message + "\n\n日誌：" + Path.Combine(Store.Data, "windows.log"), "DeskPet-Lite");
            }
        }

        readonly List<DateTime> crashes = new List<DateTime>();
        /// <summary>WebView2 崩潰後恢復：網頁進程掛了就重新加載；瀏覽器進程掛了控件就廢了，換新的環境和控件重來。
        /// 顯卡進程掛了 WebView2 會自己重啟，不用管。10 分鐘內最多恢復 3 次，免得一直崩一直重來</summary>
        async Task RecoverWeb(CoreWebView2ProcessFailedKind kind)
        {
            Store.Log("WebView2 進程崩潰: " + kind);
            if (kind == CoreWebView2ProcessFailedKind.GpuProcessExited) return;
            CompanionsMainCrashed();   // 多桌寵：額外那幾只全部關掉，頁面重新載入完按重新算的完整列表再開，不留殘窗
            crashes.RemoveAll(t => (DateTime.UtcNow - t).TotalMinutes > 10);
            if (crashes.Count >= 3) { Store.Log("10 分鐘內崩潰太多次，不再自動恢復"); return; }
            crashes.Add(DateTime.UtcNow);
            ++followEventGeneration;
            ready = false;
            try
            {
                if (kind != CoreWebView2ProcessFailedKind.BrowserProcessExited && web?.CoreWebView2 != null)
                {
                    web.CoreWebView2.Reload();
                    return;
                }
                var old = Host.ReplaceWeb();
                web = Host.Web;
                try { old.Dispose(); } catch { }
                env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Store.Data, "webview2"));
                await InitWeb();
                Store.Log("WebView2 已恢復");
            }
            catch (Exception e) { Store.Log("WebView2 恢復失敗: " + e); }
        }

        /// <summary>兩個虛擬域名：程序自帶的網頁（安裝目錄\web，文件夾映射）、角色立繪（數據目錄\characters，程序自己讀文件，
        /// 不能用文件夾映射，原因見 SpriteResources）。只在網頁的域名裡導航，外部網頁一律不開</summary>
        public static void Map(CoreWebView2 core)
        {
            core.SetVirtualHostNameToFolderMapping(Store.AppHost, Path.Combine(Store.Install, "web"), CoreWebView2HostResourceAccessKind.Allow);
            SpriteResources.Attach(core);
            Lang.Attach(core);   // 介面語言：切換時通知、載完時對一次
            core.NavigationStarting += (_, a) => { if (!a.Uri.StartsWith($"https://{Store.AppHost}/")) a.Cancel = true; };
            core.NewWindowRequested += (_, a) => a.Handled = true;
        }

        List<(string id, string name)> characters = new List<(string id, string name)>();   // 可切換的角色（不含彩蛋）
        public void LoadCharacters()
        {
            ++followEventGeneration;
            Hitch.Mark("讀角色清單");
            var t0 = Hitch.Now;
            var m = Store.Manifest();
            Hitch.Took("讀角色清單（掃資料夾）", t0);
            t0 = Hitch.Now;
            ManifestJson = Store.Json.Serialize(m);
            Hitch.Took($"角色清單轉成文字（{ManifestJson.Length / 1024} KB）", t0);
            var chars = (Dictionary<string, object>)m["characters"];
            characters = chars.Where(kv => !IsEgg(kv.Value))
                              .Select(kv => (kv.Key, (kv.Value as Dictionary<string, object>)?["name"] as string ?? kv.Key)).ToList();
            if (!characters.Any(c => c.id == current)) current = characters.FirstOrDefault().id ?? "claude";
            CompanionsJs($"init({ManifestJson})");   // 多桌寵：額外那幾只也換上新的清單（換衣服、改名後）
        }
        static bool IsEgg(object info) => info is Dictionary<string, object> d && d.TryGetValue("egg", out var e) && e is bool b && b;
        List<(string id, string name)> Characters() => characters;

    }
}
