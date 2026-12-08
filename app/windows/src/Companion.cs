using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 多桌寵：額外那一隻的窗口。和主桌寵同一個進程、同一個 CoreWebView2Environment、同一套網頁（index.html，同源、同一份 localStorage），
    /// 頁面先 setRole('companion') 再 init：只顯示，不做只該做一次的事（那些在主桌寵頁面裡做）。
    /// 狀態、會話（按她的客戶端過濾）、額度都由 Pet 轉發，她自己不讀文件（見 Pet.Companions.cs）。
    /// 拖動、貼邊、能點到的區域各自管；位置記在 origin-&lt;key&gt;、貼邊記在 dock-&lt;key&gt;（key = &lt;角色&gt;@&lt;客戶端&gt;），主桌寵原來的鍵不動。
    /// 貼邊的計算和主桌寵共用 Pet.Dock.cs 裡的純函數；這裡只放她自己的狀態。和 macOS 的 Companion.swift 一一對應。
    /// 窗口是 DirectHost（系統直接合成網頁，開窗口不卡；見那個文件），鼠標由網頁交過來（pointer 消息）
    /// </summary>
    sealed class Companion : IBodyOwner
    {
        readonly Pet pet;
        public string Id { get; private set; }  // 窗口身份（頁面給的，集合來的收編客戶端後 key 變、id 不變）
        public string Character { get; private set; }   // 主桌寵換成她的角色時就地對調成主桌寵原來的角色（窗口、位置不變）
        public string Key { get; private set; }
        public string Client { get; private set; }
        /// <summary>"gather"（叫出來的）/ "work"（AI 工作帶出來的）；頁面給的</summary>
        public string Via { get; private set; }   // 集合來、還沒收編客戶端時是 null
        public bool Quota { get; private set; }      // 同一個角色只有一隻顯示額度
        public string Label { get; private set; }    // 「桌面」「終端」小字（同一個角色站了兩隻時）
        public DirectHost Host { get; }
        WebView2 web;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        IntPtr hwnd;
        bool ready, leaving, closed;
        bool parked;     // 屏幕外先備著（Pet.PrepareCompanions）：頁面藏著，Adopt 時才挪到位置、噗一下出來
        public bool Warm { get; private set; }   // 備好了：頁面加載完、第一下畫面也畫過了（那一下會卡住界面）
        int crashes;   // 網頁進程崩了幾次
        public (string pose, DateTime at)? LastPose;   // 她最近一次狀態（貼邊時判斷跑不跑出來）
        readonly List<DispatcherTimer> timers = new List<DispatcherTimer>();

        // 尺寸：畫布（網頁 CSS 尺寸）× 人物大小，和主桌寵一樣由網頁 setSizes 算
        double pageW, pageH, pageFoot, shownFootPx;
        /// <summary>拖動、貼邊、能點到的區域、右鍵選單開關（每隻桌寵共用，見 Body.cs）</summary>
        readonly Body body;
        string dock => body.Dock;
        bool concealedShown;   // 現在是不是跟著主桌寵藏著
        Forms.ContextMenuStrip openMenu => body.OpenMenu;

        string OriginKey => "origin-" + Key;
        string DockKey => "dock-" + Key;
        public bool IsOpen => !closed && hwnd != IntPtr.Zero;
        internal IntPtr Hwnd => hwnd;
        /// <summary>站在畫面上、頁面載好了（不是備著的、不是正要走的）</summary>
        internal bool IsReady => IsOpen && ready && !parked && !leaving;
        internal bool Leaving => leaving;
        internal bool Dragging => body.Dragging;

        /// <summary>info：主桌寵頁面 companions 列表裡的一項 { id, key, character, client, quota, label }（Pet.SyncCompanions 已檢查過 id 和角色）。
        /// parked：先在屏幕外開好、頁面藏著，等列表裡真有她了再 Adopt（見 Pet.PrepareCompanions）</summary>
        public Companion(Pet pet, CoreWebView2Environment env, IDictionary<string, object> info, bool parked = false)
        {
            var t0 = Hitch.Now;
            this.pet = pet;
            body = new Body(this);
            this.parked = parked;
            Id = Str(info, "id") ?? "";
            Key = Str(info, "key") ?? Id;
            Character = Str(info, "character") ?? "";
            Client = Str(info, "client");
            Quota = info.TryGetValue("quota", out var q) && q is bool qb && qb;
            Label = Str(info, "label") ?? "";
            pageW = pet.PageW; pageH = pet.PageH; pageFoot = pet.PageFoot;

            // 備著的整個窗口透明、鼠標穿過（網頁剛加載、還沒藏起來的那一下會漏出光圈，1.3.9-test.12 看到的）
            Host = new DirectHost(!parked) { Topmost = pet.Topmost, ForcePassThrough = parked };
            Hitch.Took("夥伴：建視窗", t0);
            web = Host.Web;
            Host.HandleCreated += (_, __) =>
            {
                hwnd = Host.Handle;
                Toss.Register(this);   // 丟出去、被撞（DeskPet-Lite，Toss.cs）
                var dpi = Host.DpiScale;   // 和主桌寵一樣大（共用人物大小、文字大小）
                Host.Size = new System.Drawing.Size((int)Math.Round(pageW * Pet.Scale * dpi), (int)Math.Round(pageH * Pet.Scale * dpi));
                if (this.parked) return;   // 備著的先不擺，Adopt 時再擺
                Native.GetWindowRect(hwnd, out var r);
                var (x, y) = pet.CompanionOrigin(Key, r.Right - r.Left, r.Bottom - r.Top);
                Native.MoveTo(hwnd, x, y);
                if (Toss.SavedOnFloor(OriginKey)) regroundUntil = DateTime.Now.AddSeconds(8);   // 上次站在地上：量好人物範圍後放回地上（Toss.Reground）
                SaveOrigin();   // 走了以後這個客戶端又幹活：回到這裡出現
                SyncWithMain();
            };
            Every(250, () =>
            {
                _ = UpdateHitRects();
                if (++measureTick % 4 == 0 && !Toss.IsMoving(this) && !Play.Holds(this)) _ = MeasureToss();   // 每秒量一次看得見的人物
                if (IsOpen && !parked && !leaving) body.WatchFloor();
                if (!body.Dragging && !body.Sliding && (!Modes.Gravity || DateTime.Now >= fallAfter)) { RegroundIfPending(); Toss.Settle(this); Toss.KeepAboveFloor(this); }   // 剛登場：出場動畫（噗＋招呼）演完才掉   // 有重力（活潑模式）：停在半空中的掉下來；陷到地面下的拉上來
                if (IsOpen && !concealedShown) Native.TuckUnderTaskbar(hwnd);   // 站到工作列那裡：放到工作列下面
                if (ready && !closed && !concealedShown) { var js = Pet.VisibleAreaJs(hwnd, tossInsets, pageW); if (js != null && js != lastVisibleJs) { lastVisibleJs = js; Js(js); } }   // 對話框縮進螢幕裡
            });
            Every(80, body.UpdateDockHover);
            mouseWatch = new Wander.MouseWatch(this);
            Every(80, () => mouseWatch.Tick(body.Dragging));   // 活潑模式：看滑鼠、在頭上來回摸＝摸頭
            Host.DpiChanged += (_, __) => ui.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { body.ForgetHitRects(); body.ForgetCuts(); ApplySizes(Pet.Anchor.Feet); }));
            Host.Load += async (_, __) => await InitWeb(env);
            var t1 = Hitch.Now;
            Host.Show();
            Hitch.Took("夥伴：顯示視窗", t1);
            Hitch.Took("夥伴：整個建立", t0);
        }

        static string Str(IDictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v as string : null;

        void Every(int ms, Action a)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (_, __) => { if (closed) return; try { a(); } catch (Exception e) { Store.Log("額外桌寵定時任務出錯: " + e.Message); } };
            t.Start();
            timers.Add(t);
        }

        // ---------------- 網頁 ----------------

        async Task InitWeb(CoreWebView2Environment env)
        {
            try
            {
                Hitch.Mark("夥伴：開瀏覽器元件 " + Character);
                await web.EnsureCoreWebView2Async(env);
                Hitch.Mark("夥伴：瀏覽器元件好了 " + Character);
                if (closed) return;
                var core = web.CoreWebView2;
                Pet.Map(core);
                core.NavigationStarting += (_, a) => { if (!a.Cancel) ready = false; };
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                web.ZoomFactor = Pet.Scale * pet.ZoomFix;
                core.ProcessFailed += (_, a) => ui.BeginInvoke(new Action(() => ProcessFailed(a.ProcessFailedKind)));
                core.NavigationCompleted += (_, a) =>
                {
                    ready = false;
                    if (closed) return;
                    if (!a.IsSuccess) { Store.Log("額外桌寵頁面加載失敗: " + a.WebErrorStatus); return; }
                    ready = true;
                    var tn = Hitch.Now;
                    Hitch.Mark("夥伴：頁面載好、送清單 " + Character);
                    // 一定先 setRole 再 init / setCharacter（同一段腳本里按順序跑）：不然頁面按主桌寵演登場招呼，會寫共用的 deskpet-lite-greeted
                    // setCharacter 不 quiet：「噗」一下出現，說一句登場招呼
                    // 備著的：init 按 roleInfo.parked 悄悄換上、整頁藏著（不發 setCharacter，不然會噗一下說話）
                    Js($"setPointerBridge(true); setRole('companion', {RoleInfoJson}); init({pet.ManifestJson}); {pet.CompanionLookJs}" + (parked ? "" : $"; setCharacter({Pet.Q(Character)})"));
                    ApplySizes(Pet.Anchor.Corner);
                    if (parked) { Pet.After(WarmMs, () => Warm = true); return; }
                    UpdatePageHidden();
                    pet.CompanionReloaded(this);   // 她是說話的那隻：頁面重載後重新告訴她
                    pet.FeedCompanion(this);
                    if (leaving) Js("leaveNow()");
                    Arrived();
                    Hitch.Took("夥伴：頁面載好後的設定", tn);
                };
                core.WebMessageReceived += (_, a) =>
                {
                    try { if (Store.Json.DeserializeObject(a.WebMessageAsJson) is Dictionary<string, object> m) HandleMessage(m); }
                    catch { }
                };
                core.Navigate(Store.PageUrl("index.html"));
            }
            catch (Exception e) { Store.Log("額外桌寵網頁初始化失敗: " + e.Message); Close(); }
        }

        /// <summary>網頁進程崩了：重新載入（NavigationCompleted 會重新 setRole、補狀態）；最多重載 3 次，一直崩就關掉
        /// （主桌寵頁面下次發列表時會重開一隻）。瀏覽器進程掛了：整個環境都廢了，主桌寵那邊會換新環境、關掉所有額外窗口再按列表重開</summary>
        void ProcessFailed(CoreWebView2ProcessFailedKind kind)
        {
            if (closed || kind == CoreWebView2ProcessFailedKind.GpuProcessExited) return;
            ready = false;
            if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited || ++crashes > 3) { Close(); return; }
            try { web.CoreWebView2?.Reload(); } catch { Close(); }
        }

        /// <summary>沒加載完的調用不排隊：加載完（NavigationCompleted）按緩存的狀態補一遍</summary>
        public void Js(string code)
        {
            if (!ready || closed) return;
            try { web?.CoreWebView2?.ExecuteScriptAsync(code); } catch (Exception e) { Store.Log("額外桌寵 JS 出錯: " + e.Message); }
        }
        internal async Task<string> Eval(string code)
        {
            try { return !ready || closed || web?.CoreWebView2 == null ? "null" : await web.CoreWebView2.ExecuteScriptAsync(code); }
            catch { return "null"; }
        }

        string RoleInfoJson => Store.Json.Serialize(new Dictionary<string, object> { ["id"] = Id, ["key"] = Key, ["character"] = Character, ["client"] = Client, ["label"] = Label, ["parked"] = parked });

        // 頁面加載完後網頁控件第一次畫畫面，界面線程要停 0.1–0.35 秒（1.3.9-test.11 實測，停頓在加載完 0.1–0.2 秒後開始）：多等一會兒再算備好
        const int WarmMs = 600;

        /// <summary>備著的那隻輪到登場了（列表裡有她）：換上列表給的身份，擺到該在的位置，頁面噗一下出來答到。
        /// 還沒加載完的：NavigationCompleted 會按不備著的走法來（parked 已經是 false）</summary>
        public void Adopt(IDictionary<string, object> info)
        {
            if (!parked || closed) return;
            parked = false;
            Id = Str(info, "id") ?? Id;
            Key = Str(info, "key") ?? Key;
            Client = Str(info, "client");
            Quota = info.TryGetValue("quota", out var q) && q is bool qb && qb;
            Label = Str(info, "label") ?? "";
            if (hwnd != IntPtr.Zero)
            {
                Native.GetWindowRect(hwnd, out var r);
                var (x, y) = pet.CompanionOrigin(Key, r.Right - r.Left, r.Bottom - r.Top);
                Native.MoveTo(hwnd, x, y);
                if (Toss.SavedOnFloor(OriginKey)) regroundUntil = DateTime.Now.AddSeconds(8);   // 上次站在地上：量好人物範圍後放回地上（Toss.Reground）
                SaveOrigin();
                // 備著時是「藏著」的樣子（透明、鼠標穿過）：按主桌寵現在藏沒藏重新對一遍
                concealedShown = true;
                SyncWithMain();
            }
            else { Host.SetVisible(true); Host.ForcePassThrough = false; }
            if (!ready) return;
            Js($"setRole('companion', {RoleInfoJson}); arriveNow()");
            UpdatePageHidden();
            pet.FeedCompanion(this);
            Arrived();
        }

        /// <summary>站到桌面上以後：上次貼著邊的接著貼</summary>
        DateTime fallAfter;
        void Arrived()
        {
            fallAfter = DateTime.Now.AddMilliseconds(900);   // 噗一下（0.33 秒）出來站穩了再開始掉
            if (Store.Settings.TryGetValue(DockKey, out var dk) && dk is string side && Pet.EdgeDockEnabled)
                Pet.After(1500, () => { if (!closed && dock == null) SetDock(side); });
        }

        /// <summary>她的頁面發來的消息：鼠標（pointer，見 index.html 的 setPointerBridge）；摸頭記給主桌寵頁面（友誼記賬只在那裡做）；道別演完了關窗口</summary>
        Wander.MouseWatch mouseWatch;
        void HandleMessage(Dictionary<string, object> m)
        {
            if (m.ContainsKey("wander")) { Wander.Handle(this, m); return; }   // 活潑模式走動（Wander.cs）
            if (m.TryGetValue("wheel", out var wh)) { var r = Toss.Wheel(this, Convert.ToInt32(wh) > 0 ? 1 : -1); if (r != null) Js($"wheeled('{r}')"); return; }   // 滾輪運球（Toss.cs）
            if (m.ContainsKey("longTask")) { Hitch.Page("夥伴 " + Character, m); return; }   // 卡頓記錄（Hitch.cs）
            if (m.ContainsKey("game")) { Games.Handle(this, m); return; }   // 小遊戲（Games.cs）
            if (m.ContainsKey("beingPet")) { Mood.Petted(this); Wallet.Reward("pat"); return; }   // 被摸了：別隻可能吃醋（Mood.cs）、一點 Token
            if (m.TryGetValue("aiWorking", out var aw) && aw is bool awb) { Wallet.SetWorking(this, m.TryGetValue("char", out var ac) ? ac as string : null, awb); return; }   // 演 AI 工作：Token 兩倍
            if (m.TryGetValue("pointer", out var pv) && pv is string pointer)
            {
                pet.CloseNotebook();   // 在她身上按下：小本子先收起
                pet.NoteFocus(this);   // 最近互動的是她（問候、提醒、沒對應角色的模型由她說/演，Pet.Away.cs FocusPet）
                // 拖窗口要進系統的移動循環（鬆手才返回）：排到網頁控件的回調返回之後
                if (pointer == "drag") { if (!RaceTrack.Locked(this)) ui.BeginInvoke(new Action(body.Drag)); }   // 賽跑中拖不動
                else if (pointer == "click")
                    Js($"handleClick('pat', {Pet.Num(Convert.ToDouble(m["x"]))}, {Pet.Num(Convert.ToDouble(m["y"]))})");
                else if (pointer == "menu") ui.BeginInvoke(new Action(ShowMenu));
                return;
            }
            // 彩蛋（Pet.Egg.cs）：摸頭時抽中了 / 她演完了
            if (m.TryGetValue("eggWanted", out var ew) && ew is string eggWhy) { pet.StartEgg(eggWhy); return; }
            if (m.ContainsKey("eggDone")) { pet.EggDone(this); return; }
            // 「新功能」卡片點了「去看看」（卡片在說話的那隻身上）：打開設置，書跟著她
            if (m.TryGetValue("openSettings", out var st) && st is string tab) { pet.OpenSettingsFor(this, tab); return; }
            if (m.TryGetValue("patted", out var p) && p is bool pb && pb) pet.Js($"notePat({Pet.Q(Character)})");
            // 戳一下、惹她生氣：記進小本子（同摸頭，只在主桌寵頁面記）
            if (m.TryGetValue("poked", out var pk) && pk is bool pkb && pkb) pet.Js($"notePoke({Pet.Q(Character)})");
            if (m.TryGetValue("angered", out var an) && an is bool anb && anb) pet.Js($"noteAngry({Pet.Q(Character)})");
            if (m.TryGetValue("slept", out var sl) && sl is bool slb && slb) pet.Js($"friendEvent({Pet.Q(Character)}, 'sleep')");   // 她睡著了：旁邊的朋友小聲說一句
            // 不能在這個網頁控件自己的消息回調裡同步 Dispose 它：排到回調返回之後再關（和 ProcessFailed 一樣）
            if (m.TryGetValue("gone", out var g) && g is bool gb && gb) ui.BeginInvoke(new Action(Close));
        }

        /// <summary>列表裡同一個 id 的新內容：收編了客戶端（key / client 變了）、小字變了、額度歸不歸她、對調成了別的角色</summary>
        public void Update(IDictionary<string, object> info)
        {
            var newKey = Str(info, "key") ?? Key;
            var newClient = Str(info, "client");
            var newQuota = info.TryGetValue("quota", out var q) && q is bool qb && qb;
            var newLabel = Str(info, "label") ?? "";
            var newCharacter = Str(info, "character") ?? Character;
            var characterChanged = newCharacter != Character;
            var roleChanged = newKey != Key || newClient != Client || newLabel != Label || characterChanged;
            var clientChanged = newClient != Client || characterChanged;
            Character = newCharacter;
            var quotaChanged = newQuota != Quota;
            if (newKey != Key)
            {
                Key = newKey;
                SaveOrigin();
                if (dock != null) { Store.Settings[DockKey] = dock; Store.SaveSettings(); }
            }
            Client = newClient; Quota = newQuota; Label = newLabel;
            Via = Str(info, "via") ?? Via;
            if (!ready) return;
            if (roleChanged) Js($"setRole('companion', {RoleInfoJson})");   // 頁面按新的 label 改小字
            if (characterChanged) Js($"setCharacter({Pet.Q(Character)})");   // 噗一下換成她、說登場招呼
            if (clientChanged) pet.FeedCompanion(this);
            else if (quotaChanged)
            {
                if (Quota) foreach (var code in pet.QuotaCodes(Character)) Js(code);
                else Js($"setQuota({Pet.Q(Character)}, null)");
            }
        }

        /// <summary>主桌寵頁面讓她走：說 bye、冒煙，頁面發 gone 後關；頁面沒回（還沒加載完、卡住）3 秒後也關</summary>
        public void Leave()
        {
            if (leaving || closed) return;
            leaving = true;
            Js("leaveNow()");
            Pet.After(3000, Close);
        }

        public void Close()
        {
            if (closed) return;
            closed = true;
            ready = false;
            Toss.Unregister(this);
            foreach (var t in timers) t.Stop();
            timers.Clear();
            body.StopSlide();
            openMenu?.Close();
            if (pet.NotebookOwner == Id) pet.CloseNotebook();   // 她的小本子跟著收起
            pet.CompanionClosed(this);
            // 關窗口可能是從網頁控件的回調裡來的（她自己的 gone、主桌寵頁面的 companions 消息 / 加載完、初始化失敗）：
            // 在回調裡同步 Dispose 網頁控件不安全，狀態先改好（上面），真正的 Dispose 和關窗口排到回調返回之後
            var w = web; web = null;
            Host.SetVisible(false); Host.ForcePassThrough = true;   // 先藏起來，排隊這一下也不會看見
            ui.BeginInvoke(new Action(() =>
            {
                try { w?.Dispose(); } catch { }
                try { Host.Close(); Host.Dispose(); } catch { }
            }));
        }

        /// <summary>她的狀態（按客戶端的那份；舊鉤子時是按角色的那份）。貼邊跑不跑出來按交給她的時間算，
        /// 和主桌寵一樣（Poll 裡 lastPose 記的是讀到的時間 DateTime.UtcNow，不是文件的寫入時間）</summary>
        public void ApplyState(string json, string pose)
        {
            if (pose != null) LastPose = (pose, DateTime.UtcNow);
            Js($"applyCharState({Pet.Q(Character)}, {json})");
        }
        /// <summary>她是 ai 的秘書（連線頁）：ai 的工作也交給她演，頁面裡按「代演」當成她自己的</summary>
        public void ApplyStandIn(string ai, string json, string pose)
        {
            if (pose != null) LastPose = (pose, DateTime.UtcNow);
            Js($"applyCharState({Pet.Q(ai)}, {json})");
        }

        /// <summary>自動記位置（物理像素，和主桌寵的 position 一樣）。
        /// 叫出來的（DeskPet-Lite 設計第 3 項「記住站在哪裡，重開後還在」）一律記在 &lt;角色&gt;@gather：
        /// 收編了客戶端（key 換成 &lt;角色&gt;@&lt;客戶端&gt;）也同時記一份，重開時她先以 @gather 回來，才找得到</summary>
        void SaveOrigin(bool force = false)
        {
            if (hwnd == IntPtr.Zero || closed) return;
            Native.GetWindowRect(hwnd, out var r);
            var floor = Regrounding || Toss.OnFloor(this);
            Store.Settings[OriginKey] = new Dictionary<string, object> { ["x"] = r.Left, ["y"] = r.Top, ["floor"] = floor };
            if (Via == "gather" && !Key.EndsWith("@gather"))
                Store.Settings["origin-" + Character + "@gather"] = new Dictionary<string, object> { ["x"] = r.Left, ["y"] = r.Top, ["floor"] = floor };
            Store.SaveSettings();
        }
        /// <summary>重開後還沒放回地上（最多等 8 秒）</summary>
        DateTime regroundUntil;
        bool Regrounding => DateTime.Now < regroundUntil;
        void RegroundIfPending() { if (Regrounding && Toss.Reground(this)) regroundUntil = default; }

        Task UpdateHitRects() => body.UpdateHitRects();

        int measureTick;

        /// <summary>右鍵選單：和主桌寵同一份（Pet.FillMenu）</summary>
        internal void OpenOwnNotebook() => pet.OpenNotebook(Character, Host.Bounds, Host.DpiScale, Id);   // 這隻的角色的

        void ShowMenu()
        {
            Hitch.Mark("開右鍵選單（夥伴）");
            // 和主桌寵同一份選單（DeskPet-Lite：所有在場角色的右鍵一致）；按著 Shift 右鍵多出開發者項目
            var shift = Forms.Control.ModifierKeys.HasFlag(Forms.Keys.Shift);
            body.ShowMenu(menu => pet.FillMenu(menu, shift, this));
        }

        // ---------------- 大小、藏起來、層級（跟著主桌寵） ----------------

        /// <summary>和主桌寵的 ApplySizes 一樣：網頁按人物大小、文字大小算畫布，窗口 = 畫布 × 人物大小；放在哪見 Pet.Anchor。
        /// 改人物大小時不做主桌寵那段 0.2 秒過渡，直接跳到新大小</summary>
        public async void ApplySizes(Pet.Anchor anchor)
        {
            if (!ready || closed || hwnd == IntPtr.Zero) return;
            var scale = Pet.Scale;
            try
            {
                var json = await Eval($"setSizes({Pet.Num(scale)}, {Pet.Num(Pet.TextScale)}, {(Pet.TextLinked ? "true" : "false")})");
                if (closed) return;
                if (Store.Json.DeserializeObject(Store.Json.Deserialize<string>(json)) is Dictionary<string, object> o)
                {
                    double w0 = Convert.ToDouble(o["w"]), h0 = Convert.ToDouble(o["h"]), foot = Convert.ToDouble(o["foot"]);
                    if (w0 != pageW || h0 != pageH || foot != pageFoot) body.ForgetCuts();
                    pageW = w0; pageH = h0; pageFoot = foot;
                }
            }
            catch (Exception e) { Store.Log("額外桌寵：算畫布失敗 " + e.Message); }
            if (closed) return;
            Native.GetWindowRect(hwnd, out var old);
            var dpi = Host.DpiScale;
            Host.Size = new System.Drawing.Size((int)Math.Round(pageW * scale * dpi), (int)Math.Round(pageH * scale * dpi));
            if (web != null) web.ZoomFactor = scale * pet.ZoomFix;   // 網頁控件自己按系統縮放畫：CSS 像素 × 人物大小 × 系統縮放 = 物理像素（ZoomFix 見 Pet.CheckZoom）
            Native.GetWindowRect(hwnd, out var now);
            int w = now.Right - now.Left, h = now.Bottom - now.Top;
            double footPx = pageFoot * w / pageW;
            var (x, y) = Pet.PlaceWindow(old, w, h, shownFootPx > 0 ? shownFootPx : footPx, footPx, anchor);
            shownFootPx = footPx;
            if (dock == null) (x, y) = Pet.ClampFigure(x, y, w, h, tossInsets);
            Native.MoveTo(hwnd, x, y);
            body.ForgetHitRects();
            if (dock != null) ApplyDock(); else SaveOrigin();
        }

        public void UpdatePageHidden() => Js($"setPageHidden({(pet.Concealed || pet.SessionLocked || pet.EggHides(this) ? "true" : "false")})");

        /// <summary>跑到螢幕外的拉回來（雙擊托盤）；貼著邊的不動</summary>
        public void Rescue() { if (IsOpen && body.Dock == null && !body.Dragging && !Toss.IsMoving(this)) body.SnapIntoScreen(); }
        /// <summary>選單「回到右下角」：放回主螢幕右下角，量好人物範圍後落地</summary>
        public void GoHome()
        {
            if (!IsOpen) return;
            body.StopSlide();
            body.Undock();
            Native.GetWindowRect(hwnd, out var r);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            var wa = Forms.Screen.PrimaryScreen.WorkingArea;
            var (x, y) = Pet.ClampFigure(wa.Right - w - 40, wa.Bottom - h - 100, w, h, tossInsets);
            Native.MoveTo(hwnd, x, y);
            body.ForgetHitRects();
            regroundUntil = DateTime.Now.AddSeconds(8);
            SaveOrigin(true);
            Raise();
        }

        /// <summary>重新放到最頂層（主桌寵 Raise 時一起）</summary>
        public void Raise() { if (!closed && !concealedShown && Host.Topmost && hwnd != IntPtr.Zero) Native.BringToTop(hwnd); }

        /// <summary>全屏隱藏、快捷鍵隱藏、顯示層級跟著主桌寵（Pet.SyncCompanionWindows 調）：藏起來用「隱身」（不透明度 0、鼠標穿透、取消置頂），
        /// 和主桌寵的 SetConcealed 一樣不 Hide / Show</summary>
        public void SyncWithMain()
        {
            if (closed || hwnd == IntPtr.Zero) return;
            var hidden = pet.Concealed || pet.EggHides(this);   // 彩蛋時別隻在演：暫時藏著（Pet.Egg.cs）
            if (hidden != concealedShown)
            {
                concealedShown = hidden;
                Host.ForcePassThrough = hidden;
                // 藏起來用真的隱藏（SW_HIDE），不取消置頂：藏著時不蓋在全屏遊戲上；出來時不用重新置頂。
                // 以前是透明＋取消置頂，出來時再置頂：全屏剛結束時，最後互動的那隻（網頁拿著鍵盤焦點）常常置頂不回去，
                // 一直躲在別的視窗後面（使用者 2026-12-08）
                if (hidden) { openMenu?.Close(); Host.SetVisible(false); Native.SetShown(hwnd, false); }
                else { Native.SetShown(hwnd, true); Host.SetVisible(true); Raise(); }
                UpdatePageHidden();
            }
            var top = pet.Topmost;
            if (Host.Topmost != top)
            {
                Host.Topmost = top;
                if (!top) Native.DropFromTop(hwnd); else Raise();
            }
            else if (top && !concealedShown && !Native.IsTopmost(hwnd)) RescueTop();   // 該置頂卻被擠出最上層了：放回去
        }
        DateTime topLoggedAt;
        /// <summary>該置頂卻不在最上層（全屏剛結束時被工作列帶下去）：放回去。每分鐘最多記一條，看得出有沒有放成</summary>
        void RescueTop()
        {
            Raise();
            if (DateTime.Now - topLoggedAt < TimeSpan.FromMinutes(1)) return;
            topLoggedAt = DateTime.Now;
            Store.Log($"夥伴 {Character} 掉出最上層，放回去：{(Native.IsTopmost(hwnd) ? "成功" : "失敗")}（前臺 {Native.ForegroundExe()}）");
        }

        // ---------------- 貼邊（規則同主桌寵，見 Pet.Dock.cs；跑不跑出來只看她自己的狀態） ----------------

        public void Undock() => body.Undock();
        void SetDock(string side) => body.SetDock(side);
        public void UpdateDock() => body.UpdateDock();
        void ApplyDock() => body.ApplyDock();

        IntPtr IBodyOwner.Hwnd => hwnd;
        bool IBodyOwner.Gone => closed;
        bool IBodyOwner.PageReady => ready;
        double IBodyOwner.PageW => pageW;
        Task<string> IBodyOwner.Eval(string code) => Eval(code);
        string IBodyOwner.DockKey => DockKey;
        string IBodyOwner.PlaceKey => OriginKey;
        string IBodyOwner.CutTag => "";
        IEnumerable<(string pose, DateTime at)> IBodyOwner.DockPoses => LastPose.HasValue ? new[] { LastPose.Value } : new (string, DateTime)[0];
        double[] IBodyOwner.SnapInsets => tossInsets;
        void IBodyOwner.SavePlace() => SaveOrigin(force: true);

        // ---------------- 丟出去（DeskPet-Lite）：物理和計時器在 Toss.cs ----------------
        IntPtr ITossBody.TossHandle => closed ? IntPtr.Zero : hwnd;
        double ITossBody.TossDpi => closed ? 1 : Host.DpiScale;
        bool ITossBody.TossReady => IsOpen && ready && !parked && !leaving && !concealedShown && dock == null;
        void ITossBody.TossJs(string code) => Js(code);
        void ITossBody.TossStopped() => SaveOrigin(force: true);
        void ITossBody.TossDock(string side) { if (!closed && Pet.EdgeDockEnabled) SetDock(side); }
        double[] tossInsets;
        string lastVisibleJs;
        double[] ITossBody.TossInsets => tossInsets;
        void ITossBody.TossMeasure() => _ = MeasureToss();
        async Task MeasureToss()
        {
            if (!ready || closed) return;
            var json = await Eval("tossBox()");
            if (!closed) tossInsets = Pet.TossInsetsFrom(json, pageW, pageH) ?? tossInsets;
        }

        /// <summary>窗口現在在哪（物理像素）；沒開好返回 null</summary>
        public CompanionPlace.Rect? Frame
        {
            get
            {
                if (!IsOpen || !Native.GetWindowRect(hwnd, out var r)) return null;
                return new CompanionPlace.Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            }
        }
    }
}
