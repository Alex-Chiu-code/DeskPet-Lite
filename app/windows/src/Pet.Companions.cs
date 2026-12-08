using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    sealed partial class Pet
    {
        // ---------------- 多桌寵（設置「幾個 AI 各顯示一隻」，默認關） ----------------
        // 誰站著、誰走全在主桌寵頁面判（app/web/companions.js）；外殼只做系統那一塊：
        //   - 按頁面交來的 companions 列表開 / 關額外桌寵的窗口（Companion.cs，同一個進程、同一個 WebView2 環境、同一套網頁）
        //   - 把 <角色>@<客戶端>-state.json、按客戶端過濾的會話、額度轉給對應的那隻，前臺程序、在跑的 AI 程序告訴主桌寵頁面
        // 開關關著、也沒在集合時：不讀 @ 狀態文件、不發前臺 / 在跑的程序，行為和以前一樣。
        // 頁面 ↔ 外殼的接口見 .superpowers/sdd/2026-10-31-multi-pets/shell-contract.md；和 macOS 的 App+Companions.swift 一一對應

        /// <summary>站著的額外桌寵，按頁面給的 id 管（集合來的收編客戶端後 key 變、id 不變）</summary>
        internal readonly Dictionary<string, Companion> companions = new Dictionary<string, Companion>();
        readonly List<Companion> leavingCompanions = new List<Companion>();   // 收到 companionLeave、正在說 bye 的
        readonly Dictionary<string, Companion> parkedCompanions = new Dictionary<string, Companion>();   // 屏幕外先開好、等著登場的（按角色），見 PrepareCompanions
        int companionExpected;
        int companionTarget;         // 這一輪頁面發來的列表裡一共幾隻額外桌寵：新開的那隻按這個數排格子（CompanionOrigin）
        bool pageGathering;          // 頁面說正集合著（companions 消息裡的 gathering）：菜單顯示「解散」，開關關著時也轉發
        bool eggAllowed = true;      // 有別的桌寵在場時頁面發 false：「召喚彩蛋」變灰
        object friendshipRows;       // 主桌寵頁面最後一次發來的友誼行，推給設置頁
        readonly Dictionary<string, (long seq, string code)> quotaCode = new Dictionary<string, (long seq, string code)>();   // 「角色|函數名」→ 最後一次額度調用和它的先後序號
        long quotaSeq;
        readonly Dictionary<string, (string json, string pose, DateTime at)> clientStates = new Dictionary<string, (string, string, DateTime)>();
        readonly Dictionary<string, (string json, string pose, DateTime at)> charStates = new Dictionary<string, (string, string, DateTime)>();
        readonly HashSet<string> clientStateSeen = new HashSet<string>();   // 讀到過按客戶端狀態的角色（之後不再把按角色的那份給額外那隻）
        readonly Dictionary<string, string> sessionsText = new Dictionary<string, string>();
        string sentRunning;
        bool runningInFlight;

        static bool MultiPetsOn => Store.Flag("multiPets");
        static string PetsRest => Store.Settings.TryGetValue("petsRest", out var v) && (v as string == "stay" || v as string == "open") ? (string)v : "auto";
        /// <summary>固定主桌寵：""= 跟著規則換；存的角色已經不在了也當沒固定</summary>
        string MainPet => Store.Settings.TryGetValue("mainPet", out var v) && v is string s && Characters().Any(c => c.id == s) ? s : "";
        /// <summary>要不要轉發：開關開著，或者正集合著（集合不受開關限制）</summary>
        bool CompanionsForwarding => MultiPetsOn || pageGathering;

        /// <summary>算「終端」的程序（設計第二節「什麼算在 AI 軟件裡」）：終端裡看不出跑的是誰，由頁面按最近有沒有命令行客戶端幹過活判斷</summary>
        static readonly HashSet<string> TerminalExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "windowsterminal.exe", "cmd.exe", "conhost.exe", "powershell.exe", "pwsh.exe", "wezterm-gui.exe", "alacritty.exe", "code.exe" };

        // ---- 給 Companion 用的（和主桌寵共用的尺寸、縮放、隱藏狀態） ----
        internal double PageW => pageW;
        internal double PageH => pageH;
        internal double PageFoot => pageFoot;
        internal double ZoomFix => zoomFix;
        internal bool Concealed => concealed;
        internal bool SessionLocked => sessionLocked;
        internal void OpenSettingsFromCompanion() => OpenSettings();
        IEnumerable<Companion> AllCompanions => companions.Values.Concat(leavingCompanions).ToList();

        // ---------------- 第一次出現放在哪 ----------------

        /// <summary>新開的那隻放哪（物理像素）：記過位置（origin-&lt;key&gt;，還在某塊屏幕上）就回到那裡，夾進那塊屏幕的工作區；
        /// 壓著站著的窗口（主桌寵或別的額外那隻），或者佔了後面幾隻要用的格子（剩下的不夠放），就不用它，改挑主桌寵旁邊第一個空著的格子（CompanionPlace.Slots）。
        /// 格子按這一輪一共要站幾隻（companionTarget）排：以前按已經站著幾隻排，前後兩套格子對不上就疊在一起了（11-02，同 Mac）</summary>
        internal (int x, int y) CompanionOrigin(string key, int w, int h)
        {
            var others = AllCompanions.Select(c => c.Frame).Where(f => f.HasValue).Select(f => f.Value).ToList();
            Native.GetWindowRect(hwnd, out var m);
            var main = new CompanionPlace.Rect(m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top);
            CompanionPlace.Rect Box(System.Drawing.Rectangle r) => new CompanionPlace.Rect(r.Left, r.Top, r.Width, r.Height);
            var wa = Box(Forms.Screen.FromHandle(hwnd).WorkingArea);
            var size = new CompanionPlace.Size(w, h);
            var total = Math.Max(companionTarget, others.Count + 1);
            var planned = CompanionPlace.Slots(main, total, size, wa);
            var slots = planned.Concat(CompanionPlace.Slots(main, 2 * others.Count + 1, size, wa)).ToArray();
            // 比的是去掉氣泡空白的那部分：排不下時格子本來就壓著上一排的氣泡空白
            bool Clear(CompanionPlace.Rect s, IEnumerable<CompanionPlace.Rect> taken) => !taken.Any(o => CompanionPlace.Core(s).Intersects(CompanionPlace.Core(o), 1));   // 左右也去掉兩邊的透明邊：格子排不下時左右壓著這截
            if (Store.Settings.TryGetValue("origin-" + key, out var pos) && pos is Dictionary<string, object> p && p.ContainsKey("x") && p.ContainsKey("y"))
            {
                var r = new CompanionPlace.Rect(Convert.ToDouble(p["x"]), Convert.ToDouble(p["y"]), w, h);
                var inner = new CompanionPlace.Rect(r.X + 40, r.Y + 40, Math.Max(1, w - 80), Math.Max(1, h - 80));
                var scr = Forms.Screen.AllScreens.FirstOrDefault(s => Box(s.WorkingArea).Intersects(inner));
                if (scr != null)
                {
                    r = CompanionPlace.Clamp(r, Box(scr.WorkingArea));
                    var left = CompanionPlace.FreeSlots(planned, others.Concat(new[] { r })).Count;
                    if (Clear(r, new[] { main }.Concat(others)) && left >= total - others.Count - 1) return ((int)r.X, (int)r.Y);
                }
            }
            var free = slots.Cast<CompanionPlace.Rect?>().FirstOrDefault(s => Clear(s.Value, others));
            var pick = free ?? (slots.Length > 0 ? slots[slots.Length - 1] : main);
            return ((int)Math.Round(pick.X), (int)Math.Round(pick.Y));
        }

        // ---------------- 主桌寵頁面發來的消息 ----------------

        /// <summary>主桌寵頁面 WebMessageReceived 裡調：companions / companionLeave / companionCall / eggAllowed / friendship。
        /// 不按開關擋：開關關掉時頁面要發一次 [] 讓外殼關窗口，關著時集合也要開窗口；頁面在關著、沒集合時本來就不發</summary>
        void HandleCompanionMessage(Dictionary<string, object> m)
        {
            if (m.TryGetValue("companionLeave", out var lv) && lv is string leaveId) CompanionLeave(leaveId);
            if (m.TryGetValue("companions", out var cv) && cv is object[] list)
            {
                // gathering：頁面說正集合著（菜單顯示「解散」；開關關著時也要轉發）
                var was = CompanionsForwarding;
                pageGathering = m.TryGetValue("gathering", out var g) && g is bool gb && gb;
                // 集合時最後一共幾隻（還沒登場的也算上）
                companionExpected = m.TryGetValue("expected", out var ex) ? Convert.ToInt32(ex) : 0;
                SyncCompanions(list);
                if (CompanionsForwarding && !was) StartForwarding();
            }
            if (m.TryGetValue("companionsPrepare", out var prep) && prep is Dictionary<string, object> pd) { Hitch.Mark("先備夥伴視窗"); PrepareCompanions(pd); }
            if (m.TryGetValue("companionCall", out var call) && call is Dictionary<string, object> cd) CompanionCall(cd);
            if (m.TryGetValue("eggAllowed", out var ea) && ea is bool ok) eggAllowed = ok;
            if (m.TryGetValue("friendship", out var fr) && fr is object[] rows) { friendshipRows = rows; PushSettings(); }
            if (m.TryGetValue("friendshipStore", out var fs) && fs is Dictionary<string, object> store) SaveFriendshipFile(store);
            HandleNotebookMessage(m);   // 小本子：notebookStore、notebookBackfill（Pet.Notebook.cs）
        }

        // ---- 友誼的備份（數據目錄裡的 friendship.json）----
        // 網頁的存儲在 webview2 文件夾裡：被清掉就沒了。頁面每次記賬都交一份來，載入完（NavigationCompleted，init 之前）
        // 交回去並進網頁的存儲（restoreFriendship，合併規則見 friendship.js 的 merge）。和 Mac 一樣
        static string FriendshipFile => Path.Combine(Store.Data, "friendship.json");
        static void SaveFriendshipFile(Dictionary<string, object> store)
        {
            try { Store.WriteJson(FriendshipFile, store); } catch (Exception e) { Store.Log("保存友誼備份失敗: " + e.Message); }
        }
        /// <summary>交給 restoreFriendship 的參數：文件裡的 JSON 對象，沒有 / 壞了就是 null</summary>
        static string SavedFriendshipJson() => Store.ReadJson(FriendshipFile) is Dictionary<string, object> d ? Store.Json.Serialize(d) : "null";

        /// <summary>按完整列表對齊窗口（按 id）：沒有窗口的開；已經不在列表裡、也沒收到過 companionLeave 的（開關關掉時的 []、頁面重載後的完整列表）
        /// 直接關掉，不留殘窗；收到過 companionLeave 的已經挪到 leavingCompanions，在說 bye</summary>
        void SyncCompanions(object[] list)
        {
            var seen = new HashSet<string>();
            companionTarget = Math.Max(list.Length, companionExpected);
            foreach (var item in list)
            {
                if (!(item is Dictionary<string, object> info) || !(info.TryGetValue("id", out var iv) && iv is string id) || id == "" || seen.Contains(id)
                    || !(info.TryGetValue("character", out var chv) && chv is string ch) || !Characters().Any(c => c.id == ch)) continue;
                seen.Add(id);
                if (companions.TryGetValue(id, out var c)) { c.Update(info); continue; }   // 同一個 id 換了角色（主桌寵換成她的角色，對調）：就地換
                Hitch.Mark("夥伴登場 " + ch);
                if (parkedCompanions.TryGetValue(ch, out var p))
                {
                    parkedCompanions.Remove(ch);
                    companions[id] = p;
                    p.Adopt(info);
                    continue;
                }
                try { companions[id] = new Companion(this, env, info); }
                catch (Exception e) { Store.Log("開額外桌寵窗口失敗: " + e.Message); }
            }
            foreach (var kv in companions.Where(kv => !seen.Contains(kv.Key)).ToList()) kv.Value.Close();
        }

        void CompanionLeave(string id)
        {
            if (!companions.TryGetValue(id, out var c)) return;
            companions.Remove(id);
            leavingCompanions.Add(c);
            c.Leave();
        }

        /// <summary>主桌寵頁面讓某隻額外的桌寵做的事：只認 CompanionCallRule 名單裡的（要和頁面 playGift 等處、macOS 的名單對齊）</summary>
        void CompanionCall(Dictionary<string, object> call)
        {
            if (!(call.TryGetValue("id", out var iv) && iv is string id) || !(call.TryGetValue("fn", out var fv) && fv is string fn && CompanionCallRule.Allows(fn))
                || !(call.TryGetValue("args", out var av) && av is object[] args) || !companions.TryGetValue(id, out var c)) return;
            c.Js($"{fn}.apply(null, {Store.Json.Serialize(args)})");
        }

        internal void CompanionClosed(Companion c)
        {
            if (companions.TryGetValue(c.Id, out var cur) && cur == c) companions.Remove(c.Id);
            if (parkedCompanions.TryGetValue(c.Character, out var pk) && pk == c) parkedCompanions.Remove(c.Character);
            leavingCompanions.Remove(c);
        }

        void CloseAllCompanions() { foreach (var c in AllCompanions.Concat(parkedCompanions.Values.ToList())) c.Close(); }

        /// <summary>頁面的 companionsPrepare { batch, characters }：要叫來的這幾隻先在屏幕外一起開好。每開一個新窗口，網頁控件第一次畫畫面時
        /// 整個界面要卡 0.3 秒左右（1.3.9-test.11 實測，WebView2CompositionControl 初始化截圖通道），一隻只現開就成了「卡一下出來一隻」。
        /// 一起開，卡頓就集中在主桌寵舉手答到那一下；都備好了（或等了 4 秒）告訴頁面 companionsPrepared(batch)，頁面再按節奏一隻只叫來，
        /// SyncCompanions 拿備好的直接挪過去（Adopt）。備著 20 秒沒被叫來的關掉（中途解散了、她成了主桌寵）</summary>
        void PrepareCompanions(Dictionary<string, object> req)
        {
            var batch = req.TryGetValue("batch", out var bv) ? Convert.ToInt32(bv) : 0;
            var wanted = (req.TryGetValue("characters", out var cv) && cv is object[] arr ? arr : new object[0]).OfType<string>().Distinct()
                .Where(ch => Characters().Any(c => c.id == ch) && !companions.Values.Any(c => c.Character == ch)).ToList();
            var waiting = new List<Companion>();
            foreach (var ch in wanted)
            {
                if (!parkedCompanions.TryGetValue(ch, out var c))
                {
                    var info = new Dictionary<string, object> { ["id"] = ch + "@gather", ["key"] = ch + "@gather", ["character"] = ch, ["label"] = "" };
                    try { c = new Companion(this, env, info, parked: true); }
                    catch (Exception e) { Store.Log("預開額外桌寵窗口失敗: " + e.Message); continue; }
                    parkedCompanions[ch] = c;
                    var mine = c;
                    After(20000, () => { if (parkedCompanions.TryGetValue(ch, out var p) && p == mine) mine.Close(); });
                }
                waiting.Add(c);
            }
            var start = DateTime.UtcNow;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            t.Tick += (_, __) =>
            {
                if (waiting.Any(c => !c.Warm && c.IsOpen && parkedCompanions.ContainsValue(c)) && (DateTime.UtcNow - start).TotalSeconds < 4) return;
                t.Stop();
                Js($"companionsPrepared({batch})");
            };
            t.Start();
        }

        /// <summary>主桌寵頁面重新載入完了：集合的記錄跟著丟了。開關開著時頁面熱身完會發完整列表，按它對齊；
        /// 開關關著時頁面不會再發，這裡直接把窗口都關掉（回到單隻）</summary>
        void CompanionsMainReloaded()
        {
            pageGathering = false;
            if (MultiPetsOn) return;
            CloseAllCompanions();
            // 關著開關集合過：頁面發過 eggAllowed:false，重新載入後的頁面在開關關著時不會再發 true，「召喚彩蛋」會一直灰著。
            // 窗口都關了、回到單隻，這裡自己放開（菜單每次打開時重新生成，下次打開就不灰了）
            eggAllowed = true;
        }

        /// <summary>主桌寵的網頁 / 瀏覽器進程崩了（RecoverWeb）：額外那幾只沒人管了（不會再收到列表、狀態；瀏覽器進程掛了的話
        /// 她們的網頁也一起廢了），全部關掉。主桌寵頁面重新載入完照常按頁面重新算的完整列表再開（用的是新環境）。
        /// 開關關著、也沒有額外窗口時和以前一樣什麼都不做</summary>
        void CompanionsMainCrashed()
        {
            if (!MultiPetsOn && companions.Count == 0 && leavingCompanions.Count == 0) return;
            Store.Log("桌寵頁面的網頁進程退出了，關掉額外的桌寵，等頁面重新載入後再按列表開");
            CloseAllCompanions();
            pageGathering = false;
            eggAllowed = true;   // 同 CompanionsMainReloaded：額外的都關了，別讓「召喚彩蛋」一直灰著（開關開著時頁面重新載入後會再發）
        }

        async void GatherCompanions()
        {
            if (!ready) return;
            if (await Eval("gather()") != "true") return;
            var was = CompanionsForwarding;
            pageGathering = true;
            if (!was) StartForwarding();
        }
        /// <summary>右鍵「叫她出來 ▸ 某個角色」：只叫她一個來陪著（頁面 callCompanion），和集合一樣開始轉發</summary>
        async void CallCompanion(string id)
        {
            if (!ready) return;
            if (await Eval($"callCompanion({Q(id)})") != "true") return;
            var was = CompanionsForwarding;
            pageGathering = true;
            if (!was) StartForwarding();
        }
        void DismissCompanions() { if (ready) Js("dismiss()"); }   // 解散完頁面發 gathering: false

        // ---------------- 設置 ----------------

        /// <summary>三個設置一起推給主桌寵頁面（頁面加載完、設置改變時）</summary>
        void PushMultiPets() =>
            Js($"setMultiPets({Store.Json.Serialize(new Dictionary<string, object> { ["on"] = MultiPetsOn, ["rest"] = PetsRest, ["mainPet"] = MainPet })})");

        /// <summary>設置頁 { cmd: 'set', key: multiPets / petsRest / mainPet }（HandleSettings 裡調）；返回 false = 不是這三個鍵</summary>
        bool SetCompanionSetting(string key, object value)
        {
            switch (key)
            {
                case "multiPets":
                    var was = CompanionsForwarding;
                    Store.Settings["multiPets"] = value is bool b && b; Store.SaveSettings();
                    PushMultiPets();
                    ApplyMainPet();
                    if (CompanionsForwarding && !was) StartForwarding();
                    return true;
                case "petsRest":
                    if (value is string r && (r == "auto" || r == "stay" || r == "open")) { Store.Settings["petsRest"] = r; Store.SaveSettings(); PushMultiPets(); }
                    return true;
                case "mainPet":
                    if (value is string s && (s == "" || Characters().Any(c => c.id == s))) { Store.Settings["mainPet"] = s; Store.SaveSettings(); PushMultiPets(); ApplyMainPet(); }
                    return true;
                default: return false;
            }
        }

        /// <summary>固定主桌寵由外殼自己生效（頁面只記著）：開關開著、固定了某個角色，就把主桌寵換成她</summary>
        void ApplyMainPet()
        {
            var id = MainPet;
            if (!MultiPetsOn || id == "" || id == current) return;
            SwitchTo(id, "manual", "mainPet");
        }

        /// <summary>共用的設置變了，額外那幾只跟著（HandleSettings 裡調）</summary>
        void CompanionsSettingChanged(string key)
        {
            if (companions.Count == 0) return;
            switch (key)
            {
                case "size": foreach (var c in companions.Values) c.ApplySizes(Anchor.Bottom); break;
                case "textSize": case "textLinked": foreach (var c in companions.Values) c.ApplySizes(Anchor.Feet); break;
                case "showName": case "showMinis": case "minisFrom": case "agyQuotaMode": case "aura": case "powerSave": case "noSleep": case "quotaStyle": case "peakStyle": case "bubbleStyle": case "links": CompanionsJs(CompanionLookJs); break;
                case "edgeDock": if (!EdgeDockEnabled) foreach (var c in companions.Values) c.Undock(); break;
            }
        }

        /// <summary>額外那隻的外觀設置（共用的那幾項）。合併額度表只在主桌寵身上，所以她的關著</summary>
        internal string CompanionLookJs =>
            $"setAuraMode({Q(AuraMode)}); setShowName({(ShowName ? "true" : "false")}); setShowMinis({(ShowMinis ? "true" : "false")}); setMinisFrom({Q(MinisFrom)}); setAgyQuotaMode({Q(AgyQuotaMode)}); setPowerSave({(PowerSave ? "true" : "false")}); setNeverSleep({(NoSleep ? "true" : "false")}); setQuotaAggregate(false); setPeakStyle({Q(PeakStyle)}); setQuotaStyle({Q(QuotaStyle)}); setBubbleStyle({Q(BubbleStyle)}); {LinksJs}; {Modes.LivelyJs}; {StudyJs}";

        void CompanionsJs(string code) { foreach (var c in AllCompanions) c.Js(code); }

        /// <summary>全屏隱藏、快捷鍵隱藏、顯示層級對所有窗口一起生效（ApplyLayer、SetConcealed 裡調）</summary>
        void SyncCompanionWindows() { foreach (var c in AllCompanions) c.SyncWithMain(); }

        // ---------------- 轉發 ----------------

        /// <summary>開始轉發（打開開關、開關關著時開始集合、主桌寵頁面重新載入完）：@ 狀態重新讀一遍，前臺 / 在跑的程序馬上交一次</summary>
        void StartForwarding()
        {
            foreach (var k in stamps.Keys.Where(k => k.Contains("@")).ToList()) stamps.Remove(k);
            PushForeground();
            PushRunning(force: true);
        }

        /// <summary>每次輪詢（Poll）：狀態目錄裡文件名帶 @ 的 -state.json，有變化就交給主桌寵頁面（applyClientState）和 key 對得上的那隻</summary>
        void PollClientStates()
        {
            if (!CompanionsForwarding) return;
            string[] files;
            try { files = Directory.GetFiles(Store.State, "*@*-state.json"); } catch { return; }
            foreach (var file in files)
            {
                var name = Path.GetFileName(file);
                if (!name.EndsWith("-state.json", StringComparison.Ordinal)) continue;
                var key = name.Substring(0, name.Length - "-state.json".Length);
                var at = key.IndexOf('@');
                if (at <= 0) continue;
                string character = key.Substring(0, at), client = key.Substring(at + 1);
                if (client == "" || !Characters().Any(c => c.id == character)) continue;
                FileInfo fi;
                try { fi = new FileInfo(file); if (!fi.Exists || fi.Length > 1_000_000) continue; } catch { continue; }
                var stamp = fi.LastWriteTimeUtc.Ticks + ":" + fi.Length;
                var skey = key + "-state";
                if (stamps.TryGetValue(skey, out var old) && old == stamp) continue;
                if ((DateTime.UtcNow - fi.LastWriteTimeUtc).TotalMinutes > 10) { stamps[skey] = stamp; continue; }   // 和按角色的一樣：只認 10 分鐘內的
                var value = Store.ReadJson(file);
                if (value == null) continue;   // 可能正被鉤子寫一半，下次再讀
                stamps[skey] = stamp;
                var json = Store.Json.Serialize(value);
                var pose = value.TryGetValue("pose", out var pv) ? pv as string : null;
                clientStateSeen.Add(character);
                clientStates[key] = (json, pose, fi.LastWriteTimeUtc);
                if (Paused) continue;
                Js($"applyClientState({Q(character)}, {Q(client)}, {json})");
                ForwardToPlayers(character, json, pose);
            }
        }

        /// <summary>按角色的狀態（Poll 讀到 &lt;角色&gt;-state.json 時調）：舊鉤子沒寫按客戶端的那份時，交給這個角色收編了客戶端的那隻</summary>
        void NoteCharState(string id, string json, string pose, DateTime at)
        {
            charStates[id] = (json, pose, at);
            if (!CompanionsForwarding || Paused || clientStateSeen.Contains(id)) return;
            ForwardToPlayers(id, json, pose);
        }

        /// <summary>大家平等（DeskPet-Lite）：站著的每一隻，是 ai 的秘書（連線頁；沒設過 = 連自己那家）就演這份工作，
        /// 幾隻都是就幾隻一起演；不是秘書的不演（她自己那家也一樣）。她的頁面按 setLinks 把別家的當成自己的（standsIn）</summary>
        void ForwardToPlayers(string ai, string json, string pose)
        {
            var links = Links;
            foreach (var c in companions.Values.Where(c => Plays(links, c.Character, ai)))
            {
                if (c.Character == ai) c.ApplyState(json, pose);
                else c.ApplyStandIn(ai, json, pose);
            }
        }

        /// <summary>會話表變了（Poll 讀到 &lt;角色&gt;-sessions.json 時調）：每隻拿她自己客戶端的那份</summary>
        void NoteSessions(string id, string json)
        {
            sessionsText[id] = json;
            if (!CompanionsForwarding || Paused) return;
            foreach (var c in companions.Values.Where(c => c.Character == id)) c.Js($"setSessions({Q(id)}, {SessionsFor(c)})");
        }

        /// <summary>只留她客戶端的會話；沒寫 client 的舊條目按角色名算客戶端（和 companions.js 的 clientsOf 一樣）。還沒收編客戶端的集合那隻：空的</summary>
        string SessionsFor(Companion c)
        {
            if (c.Client == null || !sessionsText.TryGetValue(c.Character, out var text)) return "{}";
            if (!(Store.Json.DeserializeObject(text) is Dictionary<string, object> map)) return "{}";
            string ClientOf(object entry) => entry is Dictionary<string, object> d && d.TryGetValue("client", out var cl) && cl is string s ? s : c.Character;
            var mine = map.Where(kv => ClientOf(kv.Value) == c.Client).ToDictionary(kv => kv.Key, kv => kv.Value);
            return Store.Json.Serialize(mine);
        }

        /// <summary>額度：主桌寵照舊拿，同時記下；這個角色 quota: true 的那隻也拿一份。
        /// 按「角色 + 函數名」記：GPT 的 setQuota（額度文件）和 setCodexQuota（問 Codex 服務）不互相蓋掉</summary>
        void QuotaJS(string character, string code)
        {
            Js(code);
            var paren = code.IndexOf('(');
            quotaCode[character + "|" + (paren < 0 ? code : code.Substring(0, paren))] = (++quotaSeq, code);
            foreach (var c in companions.Values.Where(c => c.Character == character && c.Quota)) c.Js(code);
        }
        /// <summary>這個角色記下的所有額度調用（新開的那隻、額度剛歸她時補一遍）：按主桌寵收到的先後補，不按函數名排</summary>
        internal IEnumerable<string> QuotaCodes(string character) =>
            quotaCode.Where(kv => kv.Key.StartsWith(character + "|", StringComparison.Ordinal)).OrderBy(kv => kv.Value.seq).Select(kv => kv.Value.code).ToList();

        /// <summary>新開的那隻頁面加載完（或換了客戶端）：會話、狀態、額度先補一遍</summary>
        internal void FeedCompanion(Companion c)
        {
            if (Paused) return;
            c.Js($"setSessions({Q(c.Character)}, {SessionsFor(c)})");
            // at 是狀態文件的寫入時間，只用來判斷新不新（和 Poll 一樣只認 10 分鐘內的）；她貼邊跑不跑出來按交給她的時間算（見 Companion.ApplyState）
            bool Fresh((string json, string pose, DateTime at) s) => (DateTime.UtcNow - s.at).TotalMinutes < 10;
            if (c.Client != null)
            {
                if (clientStates.TryGetValue(c.Key, out var cs) && Fresh(cs)) c.ApplyState(cs.json, cs.pose);
                else if (!clientStateSeen.Contains(c.Character) && charStates.TryGetValue(c.Character, out var ch) && Fresh(ch)) c.ApplyState(ch.json, ch.pose);
            }
            if (c.Quota) foreach (var code in QuotaCodes(c.Character)) c.Js(code);
            else c.Js($"setQuota({Q(c.Character)}, null)");
        }

        // ---------------- 前臺程序、在跑的 AI 程序 ----------------

        /// <summary>前臺程序是哪一類：ai（「跟隨前臺」認得的 AI 程序，Claude 桌面帶 client）、terminal、ours（DeskPet-Lite 自己的窗口）、other</summary>
        Dictionary<string, object> ForegroundInfo()
        {
            var exe = Native.ForegroundExe();
            if (exe == "") return new Dictionary<string, object> { ["kind"] = "other" };
            if (exe == "deskpet-lite.exe") return new Dictionary<string, object> { ["kind"] = "ours" };   // 設置、換角色、反饋窗口（桌寵窗口從不拿焦點）
            var match = ForegroundMatch(exe);
            if (!string.IsNullOrWhiteSpace(match))
            {
                var f = new Dictionary<string, object> { ["kind"] = "ai", ["character"] = HostCharacter(match) };
                if (exe == "claude.exe") f["client"] = "claude-desktop";
                return f;
            }
            return new Dictionary<string, object> { ["kind"] = TerminalExes.Contains(exe) ? "terminal" : "other" };
        }

        static string ForegroundMatch(string exe)
        {
            var map = Store.ReadJson(Store.AppMap);
            return exe == "" ? null : map?.FirstOrDefault(kv => string.Equals(kv.Key, exe, StringComparison.OrdinalIgnoreCase)).Value as string;
        }

        void PushForeground()
        {
            if (!ready || !CompanionsForwarding) return;
            Js($"setForeground({Store.Json.Serialize(ForegroundInfo())})");
        }

        /// <summary>在跑的 AI 程序的「角色@客戶端」（「一直留著」時，程序關掉她才走）。程序經 apps.json（windows-apps.json）換成客戶端名：
        /// 客戶端名見 RunningClient.Of（Codex 和 ChatGPT 桌面版都是 codex），其餘用它在對照表裡的名字
        /// （多模型宿主是宿主名，其餘是角色名，和鉤子寫的接入名一致）。同一個程序裡可能跑著好幾個模型的角色（Codex 接了 DeepSeek 接口就是
        /// deepseek@codex），所以每個客戶端都和所有角色配一遍。枚舉進程放到後臺</summary>
        static List<string> RunningKeys(Dictionary<string, object> map, List<string> characterIds)
        {
            var clients = new HashSet<string>();
            if (map == null) return new List<string>();
            var byExe = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in map) if (kv.Value is string v && !string.IsNullOrWhiteSpace(v)) byExe[kv.Key] = v;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    var exe = p.ProcessName + ".exe";
                    if (!byExe.TryGetValue(exe, out var mapped)) continue;
                    var name = exe.ToLowerInvariant();
                    var client = RunningClient.Of(name, mapped, name == "claude.exe" && p.MainWindowHandle != IntPtr.Zero);
                    if (client != null) clients.Add(client);
                }
                catch { }
                finally { p.Dispose(); }
            }
            return clients.SelectMany(cl => characterIds.Select(id => id + "@" + cl)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        }

        /// <summary>每 5 秒（Start 裡）和開始轉發時：變了才發</summary>
        async void PushRunning(bool force = false)
        {
            if (!ready || !CompanionsForwarding) { sentRunning = null; return; }
            if (runningInFlight) return;
            runningInFlight = true;
            try
            {
                var map = Store.ReadJson(Store.AppMap);
                var ids = Characters().Select(c => c.id).ToList();
                var keys = await Task.Run(() => RunningKeys(map, ids));
                if (!ready || !CompanionsForwarding) return;
                var json = Store.Json.Serialize(keys);
                if (!force && json == sentRunning) return;
                sentRunning = json;
                Js($"setRunning({json})");
            }
            catch (Exception e) { Store.Log("多桌寵：列在跑的程序失敗 " + e.Message); }
            finally { runningInFlight = false; }
        }

        /// <summary>這個角色已經有一隻夥伴站在畫面上（自動跟隨不換成她：換了會和那隻對調位置）</summary>
        bool Standing(string id) => companions.Values.Any(c => c.IsOpen && c.Character == id);
        /// <summary>「跟隨前臺」要換角色：開關開著時先問頁面（固定了主桌寵、要換成的已經有一隻站著：不換）；關著時照舊直接換。
        /// 答覆回來時前臺變了、手動換了人、頁面重載了（followEventGeneration 變了）就作廢</summary>
        void FollowTo(string id, string why, string exe)
        {
            if (Standing(id)) return;   // 不分主次（使用者 2026-12-08）：她已經站在畫面上，自動跟隨不換，免得兩隻對調位置
            if (!MultiPetsOn) { SwitchTo(id, why, exe); return; }
            _ = FollowToAsk(id, why, exe);
        }
        async Task FollowToAsk(string id, string why, string exe)
        {
            var generation = followEventGeneration;
            var standing = companions.Values.Select(c => c.Character).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var input = Store.Json.Serialize(new Dictionary<string, object> { ["foregroundId"] = id, ["current"] = current, ["mainPet"] = MainPet, ["standing"] = standing });
            var answer = await Eval($"FollowPolicy.foregroundTarget(Object.assign({input}, {{ mainClaimed: mainClaimed() }}))");   // 主桌寵的角色最近有會話就不換（誰先來誰當）
            string target;
            try { target = Store.Json.Deserialize<string>(answer); } catch { target = null; }
            if (target != id || id == current || generation != followEventGeneration || !ready || Paused || Native.ForegroundExe() != exe) return;
            SwitchTo(id, why, exe);
        }
        // ---------------- 寵物賽跑請人來湊（Games.cs 的 RaceTrack；照 HD：場上不夠 4 隻就臨時請沒在場上的角色，跑完請回去） ----------------
        /// <summary>沒在場上的角色（不含彩蛋），亂排</summary>
        internal List<string> RaceCandidates(ICollection<string> onScreen)
        {
            var rnd = new Random();
            return Characters().Select(c => c.id).Where(id => id != CurrentCharacter && !onScreen.Contains(id)).OrderBy(_ => rnd.Next()).ToList();
        }
        internal void RaceCall(string id) => CallCompanion(id);
        /// <summary>臨時來的請回去（頁面從集合名單拿掉，外殼照新名單關窗口）</summary>
        internal void RaceSendHome(IEnumerable<string> ids) { if (ready) Js($"raceSendHome({Store.Json.Serialize(ids.ToArray())})"); }
    }
}
