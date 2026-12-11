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
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    sealed partial class Pet
    {
        // ---------------- 接入被別的工具沖掉時接回去 ----------------
        // CC Switch 3.x 切換服務商會整個重寫 .claude\settings.json，DeskPet-Lite 的 mod / 鉤子跟著沒了。每 3 秒看一眼這個文件，
        // 有改動就等 2 秒（等對方寫完）跑一次 integrate.py heal：只補 DeskPet-Lite 自己的那一項，在 DeskPet-Lite 裡撤銷過的不管。
        // 啟動時也看一次。一小時最多接 6 次，免得和別的工具來回打架。和 macOS 版一樣
        DateTime? claudeConfigStamp;
        readonly List<DateTime> healTimes = new List<DateTime>();
        DispatcherTimer healPending;
        static string ClaudeSettings => Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is string d && d != "" ? d
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"), "settings.json");
        // ---------------- 心跳：各個 AI 最近一次發來消息的時間（和 macOS 版一樣） ----------------
        static readonly Dictionary<string, string> SeenKeys = new Dictionary<string, string>
        {
            ["claude-hooks"] = "claude", ["claude-mod"] = "claude-mod", ["codex"] = "gpt", ["deepseek"] = "deepseek", ["gemini"] = "gemini",
            ["antigravity"] = "antigravity", ["workbuddy"] = "workbuddy", ["zcode"] = "zcode", ["hermes"] = "hermes",
            ["qwen"] = "qwen", ["kimi"] = "kimi", ["cursor"] = "cursor", ["grok"] = "grok", ["opencode"] = "opencode", ["trae"] = "trae", ["ccgui"] = "ccgui",
        };
        static Dictionary<string, object> LastSeen => Store.Settings.TryGetValue("seen", out var v) && v is Dictionary<string, object> d ? d : new Dictionary<string, object>();
        static double? SeenAt(string key) => LastSeen.TryGetValue(key, out var v) ? Convert.ToDouble(v) : (double?)null;
        void RefreshSeen()
        {
            var seen = new Dictionary<string, object>(LastSeen); var changed = false;
            foreach (var key in SeenKeys.Values.Distinct())
            {
                try
                {
                    var f = Path.Combine(Store.State, "seen-" + key);   // 舊增強版 mod 寫成了帶引號的字符串（#44）：去掉引號也認
                    if (!File.Exists(f) || !double.TryParse(File.ReadAllText(f).Trim().Trim('"'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ts)) continue;
                    if (seen.TryGetValue(key, out var old) && Convert.ToDouble(old) >= ts) continue;
                    seen[key] = ts; changed = true;
                }
                catch { }
            }
            if (changed) { Store.Settings["seen"] = seen; Store.SaveSettings(); PushSettings(); }
        }
        static double Now => (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
        static string AgoText(double? ts)
        {
            if (ts == null) return "從沒收到";
            var d = Now - ts.Value;
            return d >= 86400 ? $"{(int)(d / 86400)} 天前" : d >= 3600 ? $"{(int)(d / 3600)} 小時前" : d >= 60 ? $"{(int)(d / 60)} 分鐘前" : "剛剛";
        }

        void WatchClaudeConfig()
        {
            RefreshSeen();
            if (!ready) return;
            DateTime stamp;
            try { var fi = new FileInfo(ClaudeSettings); if (!fi.Exists) return; stamp = fi.LastWriteTimeUtc; } catch { return; }
            if (stamp == claudeConfigStamp) return;
            claudeConfigStamp = stamp;
            healPending?.Stop();
            healPending = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            healPending.Tick += (_, __) => { healPending.Stop(); HealIntegrations(); };
            healPending.Start();
        }
        void HealIntegrations()
        {
            healTimes.RemoveAll(t => (DateTime.UtcNow - t).TotalHours >= 1);
            if (healTimes.Count >= 6 || !File.Exists(Store.Python)) return;
            Task.Run(() =>
            {
                var (output, code) = RunIntegrate("heal");
                if (code != 0) return;
                List<string> healed = null;
                try { healed = (Store.Json.DeserializeObject(output.Trim().Split('\n').Last()) as object[])?.OfType<string>().ToList(); } catch { }
                if (healed == null || healed.Count == 0) return;
                Store.Log("接回被沖掉的接入: " + string.Join(", ", healed));
                ui.Invoke(() => { healTimes.Add(DateTime.UtcNow); Js("configHealed()"); RefreshIntegrated(); });
            });
        }

        public void RefreshIntegrated(Action done = null)
        {
            Task.Run(() =>
            {
                var r = RunIntegrate("installed").output;
                List<string> list = null;
                try { list = (Store.Json.DeserializeObject(r.Trim().Split('\n').Last()) as object[])?.OfType<string>().ToList(); } catch { }
                ui.Invoke(() => { integrated = list ?? new List<string>(); PushSettings(); done?.Invoke(); });
            });
            RefreshPlugins();
        }

        string pluginStatus = "[]";   // 插件版本（接入工具的只讀檢查 integrate.py plugins，JSON 數組），桌寵和設置頁據此提醒更新
        /// <summary>插件版本（只讀檢查，不改任何配置）：有新版本 / 更新了還沒重開時，設置頁那一行掛提醒；tellPet：桌寵剛啟動，讓她閒下來時說一句。
        /// 只提醒、不自動更新——改別家配置一律讓用戶自己點「更新」。和 macOS 版 refreshPlugins 一致</summary>
        void RefreshPlugins(bool tellPet = false)
        {
            Task.Run(() =>
            {
                var (output, code) = RunIntegrate("plugins");
                var last = (output ?? "").Trim().Split('\n').Last().Trim();
                try { if (code != 0 || !(Store.Json.DeserializeObject(last) is object[])) return; } catch { return; }
                ui.Invoke(() => { pluginStatus = last; if (tellPet) SpeakerJs($"setPluginUpdates({last})"); PushSettings(); });
            });
        }

        static readonly (string id, string label, string note)[] IntegrationTargets =
        {
            ("claude-hooks", "Claude Code（標準鉤子）", "所有版本可用，不顯示額度"),
            ("claude-mod", "Claude Code 增強版 mod", "能顯示額度；終端裡要 2.1.287 以上，桌面 App 2.1.286 以上"),
            ("codex", "Codex", "接入後要在 Codex 裡用 /hooks 信任一次"),
            ("deepseek", "DeepSeek Harness", "工作狀態 + 餘額"),
            ("antigravity", "Antigravity", "桌面版和命令行都有效"),
            ("gemini", "Gemini CLI", null),
            ("workbuddy", "WorkBuddy", "按當前模型換角色，沒有對應角色的模型由當前角色來演"),
            ("zcode", "ZCode（智譜）", "按會話的模型換角色，GLM 角色沒裝時由當前角色來演"),
            ("hermes", "Hermes Agent", "按當前模型換角色，沒有對應角色的模型由當前角色來演；新開的會話生效"),
            ("cursor", "Cursor", "按當前模型換角色，認不出的模型由當前角色來演；新開的對話生效"),
            ("ccgui", "CC GUI", "一次接入所有 CLI；按當前模型換角色；完全退出再打開 CC GUI 生效"),
            ("qwen", "Qwen Code（阿里）", "按當前模型換角色，沒有對應角色的模型由當前角色來演；新開的會話生效"),
            ("kimi", "Kimi Code（月之暗面）", "按會話的模型換角色，沒有對應角色的模型由當前角色來演；新開的會話生效。Kimi 客戶端沒有接口"),
            ("grok", "Grok Build（xAI）", "新開的會話生效；新文件夾第一次用要在 Grok 裡 /hooks-trust 信任一次"),
            ("opencode", "OpenCode V2", "按當前模型換角色，沒有對應角色的模型由當前角色來演"),
            ("trae", "TRAE（字節）", "默認由豆包來演；還要在 TRAE 設置 → Hooks 裡打開「已配置的 Hooks」"),
        };

        public Dictionary<string, object> SettingsState()
        {
            var state = new Dictionary<string, object>
            {
                ["version"] = Store.Version + " Windows", ["platform"] = "windows",
                ["size"] = Scale, ["textSize"] = TextScale, ["textLinked"] = TextLinked, ["showName"] = ShowName, ["showMinis"] = ShowMinis, ["minisFrom"] = MinisFrom, ["eggs"] = EggsEnabled, ["hideFullscreen"] = HideFullscreen, ["aura"] = AuraMode,
                ["followApps"] = Store.Flag("followApps"), ["followEvents"] = Store.Flag("followEvents"),
                ["gptQuota"] = Store.Flag("gptQuota"), ["agyQuota"] = Store.Flag("agyQuota"), ["agyQuotaMode"] = AgyQuotaMode, ["gptQuotaNote"] = codexNote,
                ["login"] = LoginEnabled, ["edgeDock"] = EdgeDockEnabled, ["dsQuota"] = DsQuotaEnabled, ["quotaAggregate"] = QuotaAggregate, ["codexResets"] = CodexResets, ["peakStyle"] = PeakStyle, ["quotaStyle"] = QuotaStyle, ["lang"] = Lang.Code, ["toss"] = Toss.Enabled, ["tossFloor"] = Toss.Floor, ["tossEdge"] = Toss.Edge, ["tossSpin"] = Toss.Spin, ["mode"] = Modes.Current, ["modes"] = Modes.State(), ["bubbleStyle"] = BubbleStyle, ["voice"] = VoiceLevel, ["voiced"] = Store.HasVoice, ["uiTheme"] = UiTheme.Code, ["dockReach"] = DockReach, ["links"] = Links, ["peakSkins"] = PeakSkins, ["appVersion"] = Store.Version, ["whatsNewSeen"] = Store.Settings.TryGetValue("whatsNewSeen", out var wns) && wns is string ws ? ws : Store.Version, ["powerSave"] = PowerSave, ["noSleep"] = NoSleep, ["treats"] = Foods.TreatsOn,
                ["sitRemind"] = Store.Flag("sitRemind"), ["sitEvery"] = BreakEvery("sitEvery", 45), ["waterRemind"] = Store.Flag("waterRemind"), ["waterEvery"] = BreakEvery("waterEvery", 60),
                ["mealRemind"] = Store.Flag("mealRemind"), ["sleepRemind"] = Store.Flag("sleepRemind"), ["sleepAt"] = SleepAt,
                ["hideHotkey"] = HideHotkey, ["hotkeyFailed"] = hotkeyFailed,
                // 多桌寵（設置頁「角色」頁）：開關、她們什麼時候去休息、固定主桌寵、友誼（主桌寵頁面最後一次發來的）
                ["multiPets"] = MultiPetsOn, ["petsRest"] = PetsRest, ["friendship"] = friendshipRows ?? new object[0],
                ["hotkeys"] = new[] { new Dictionary<string, object> { ["id"] = "off", ["label"] = "不用快捷鍵" } }.Concat(HotkeyChoices.Select(h => new Dictionary<string, object> { ["id"] = h.id, ["label"] = h.label })).ToList(), ["aiAutostart"] = AIAutostart, ["character"] = UiCharacter, ["uiCharacter"] = UiCharacter,
                ["onScreen"] = companions.Values.Where(c => c.IsOpen && !c.Leaving).Select(c => c.Character).Distinct().ToList(), ["recommendedPets"] = RecommendedCompanions, ["updating"] = updating,
                ["characters"] = Characters().Select(c =>
                {
                    var info = Store.ReadJson(Path.Combine(Store.Characters, c.id, "character.json"));
                    var d = new Dictionary<string, object>
                    {
                        ["id"] = c.id, ["name"] = c.name,
                        ["defaultName"] = info?["name"] as string ?? c.id,
                        ["accent"] = info?["accent"] as string,
                        ["images"] = CardImages.Of(Store.Characters, c.id, Store.DataHost),   // 角色頁卡片圖（原版）
                        ["custom"] = Store.Names.TryGetValue(c.id, out var n) ? n as string ?? "" : "",
                        ["reactTo"] = info != null && info.TryGetValue("reactTo", out var rt) ? rt : null,   // 連線頁：沒設過時她預設還連哪幾家
                    };
                    if (Store.SkinChoices.TryGetValue(c.id, out var skins) && skins.Count > 0)   // 有別的衣服：原版排第一
                    {
                        var list = new List<object> { new Dictionary<string, object> { ["id"] = "", ["name"] = Store.BaseOutfit.TryGetValue(c.id, out var bo) && bo != null ? bo : "原版", ["images"] = d["images"] } };
                        list.AddRange(skins.Select(k => (object)new Dictionary<string, object> { ["id"] = k.id, ["name"] = k.name, ["images"] = CardImages.Of(Store.Characters, k.id, Store.DataHost) }));
                        d["skins"] = list;
                        d["skin"] = Store.Skins != null && Store.Skins.TryGetValue(c.id, out var cur) ? cur as string ?? "" : "";
                    }
                    return d;
                }).ToList(),
                ["plugins"] = Store.Json.DeserializeObject(pluginStatus),
                ["integrations"] = integrated == null ? null : IntegrationTargets.Select(t => new Dictionary<string, object>
                    { ["id"] = t.id, ["label"] = t.label, ["note"] = t.note, ["installed"] = integrated.Contains(t.id),
                      ["lastSeen"] = SeenAt(SeenKeys.TryGetValue(t.id, out var sk) ? sk : "") is double ts ? (object)(Now - ts) : null }).ToList(),
            };
            if (latestRelease is var (tag, _) && updateZip != null) state["update"] = tag;
            return state;
        }

        public void HandleSettings(Dictionary<string, object> msg)
        {
            var cmd = msg.TryGetValue("cmd", out var c) ? c as string : null;
            switch (cmd)
            {
                case "get":
                    if (integrated == null) RefreshIntegrated();
                    break;
                case "set":
                    var key = msg.TryGetValue("key", out var k) ? k as string : null;
                    msg.TryGetValue("value", out var value);
                    var on = value is bool b && b;
                    if (SetCompanionSetting(key, value)) break;   // 多桌寵的三個鍵（Pet.Companions.cs）
                    switch (key)
                    {
                        case "size":
                            var v = Math.Min(1.6, Math.Max(0.6, Math.Round(Convert.ToDouble(value) * 100) / 100));
                            Store.Settings["size"] = v; Store.SaveSettings(); ApplySizes(v);
                            break;
                        case "textSize":   // 單獨調文字：同時記為解鎖
                            Store.Settings["textSize"] = Math.Min(1.6, Math.Max(0.6, Math.Round(Convert.ToDouble(value) * 100) / 100));
                            Store.Settings["textLinked"] = false; Store.SaveSettings(); ApplySizes();
                            break;
                        case "textLinked": Store.Settings["textLinked"] = !(value is bool lb) || lb; Store.SaveSettings(); ApplySizes(); break;
                        case "showMinis": Store.Settings["showMinis"] = on; Store.SaveSettings(); Js($"setShowMinis({(on ? "true" : "false")})"); break;
                        case "agyQuotaMode":
                            if (value is string am && (am == "week" || am == "cg")) { Store.Settings["agyQuotaMode"] = am; Store.SaveSettings(); Js($"setAgyQuotaMode({Q(am)})"); }
                            break;
                        case "minisFrom":
                            if (value is string mf && (mf == "own" || mf == "all")) { Store.Settings["minisFrom"] = mf; Store.SaveSettings(); Js($"setMinisFrom({Q(mf)})"); }
                            break;
                        case "showName": Store.Settings["showName"] = on; Store.SaveSettings(); Js($"setShowName({(on ? "true" : "false")})"); break;
                        case "hideFullscreen": Store.Settings["hideFullscreen"] = on; Store.SaveSettings(); ApplyLayer(); break;
                        case "hideHotkey": if (value is string hk) { Store.Settings["hideHotkey"] = hk; Store.SaveSettings(); RegisterHideHotKey(); } break;
                        case "quotaAggregate": Store.Settings["quotaAggregate"] = on; Store.SaveSettings(); Js($"setQuotaAggregate({(on ? "true" : "false")})"); break;
                        case "whatsNewSeen": if (value is string seen) { Store.Settings["whatsNewSeen"] = seen; Store.SaveSettings(); } break;   // 打開了「新功能」頁：小紅點消失
                        case "codexResets": Store.Settings["codexResets"] = on; Store.SaveSettings(); Js($"setCodexResets({(on ? "true" : "false")})"); break;
                        case "peakSkins": Store.Settings["peakSkins"] = CleanPeakSkins(value); Store.SaveSettings(); Js($"setPeakSkins({Store.Json.Serialize(PeakSkins)})"); break;
                        case "lang": Lang.Set(value as string); break;   // 介面語言：繁體／简体
                        case "quotaStyle":
                            if (value is string qs && (qs == "text" || qs == "bars")) { Store.Settings["quotaStyle"] = qs; Store.SaveSettings(); Js($"setQuotaStyle({Q(qs)})"); }
                            break;
                        case "peakStyle":
                            if (value is string ps && (ps == "bar" || ps == "text" || ps == "off")) { Store.Settings["peakStyle"] = ps; Store.SaveSettings(); Js($"setPeakStyle({Q(ps)})"); }
                            break;
                        case "powerSave": Store.Settings["powerSave"] = on; Store.SaveSettings(); Js($"setPowerSave({(on ? "true" : "false")})"); break;
                        case "noSleep": Store.Settings["noSleep"] = on; Store.SaveSettings(); Js($"setNeverSleep({(on ? "true" : "false")})"); break;
                        case "sitRemind": case "waterRemind": case "mealRemind": case "sleepRemind": Store.Settings[key] = on; Store.SaveSettings(); Js(BreakRemindersJs); CompanionsJs(BreakRemindersJs); break;
                        case "sleepAt":
                            if (value is string sa && Array.IndexOf(SleepChoices, sa) >= 0) { Store.Settings["sleepAt"] = sa; Store.SaveSettings(); Js(BreakRemindersJs); CompanionsJs(BreakRemindersJs); }
                            break;
                        case "sitEvery": case "waterEvery":
                            if (BreakMinutes(value) is int every) { Store.Settings[key] = every; Store.SaveSettings(); Js(BreakRemindersJs); CompanionsJs(BreakRemindersJs); }
                            break;
                        case "treats": Store.Settings["treats"] = on; Store.SaveSettings(); break;   // 活潑模式互相請客（Food.cs）
                        case "eggs": Store.Settings["eggs"] = on; Store.SaveSettings(); Js($"setEggsEnabled({(on ? "true" : "false")})"); break;
                        case "aura":
                            if (value is string m && (m == "auto" || m == "on" || m == "off")) { Store.Settings["auraMode"] = m; Store.SaveSettings(); Js($"setAuraMode({Q(m)})"); }
                            break;
                        case "followApps": case "followEvents": Store.Settings[key] = on; Store.SaveSettings(); break;
                        case "gptQuota":
                            Store.Settings[key] = on; Store.SaveSettings();
                            if (on) RefreshCodexQuota(CodexWhy.Now); else QuotaJS("gpt", "setCodexQuota(null)");
                            break;
                        case "agyQuota":
                            Store.Settings[key] = on; Store.SaveSettings();
                            if (on) _ = RefreshGeminiQuota(); else { agyLast = null; QuotaJS("gemini", "setQuota('gemini', null)"); }
                            break;
                        case "aiAutostart": SetAIAutostart(on); break;
                        case "dsQuota":
                            Store.Settings["dsQuota"] = on; Store.SaveSettings();
                            stamps.Remove("deepseek-quota");   // 重新打開時馬上讀一次
                            if (!on) QuotaJS("deepseek", "setQuota('deepseek', null)");
                            break;
                        case "edgeDock": Store.Settings["edgeDock"] = on; Store.SaveSettings(); if (!on) Undock(); break;
                        // 丟出去（DeskPet-Lite，Toss.cs）：開關、地面材質、丟到左右邊時反彈或貼邊
                        case "toss": Store.Settings["toss"] = on; Store.SaveSettings(); break;
                        case "tossFloor": if (value is string tf && (tf == "ice" || tf == "wood" || tf == "carpet")) { Store.Settings["tossFloor"] = tf; Store.SaveSettings(); } break;
                        case "dockReach":   // 拖到邊要拉多外面才貼（DeskPet-Lite）
                            if (value is string dr && (dr == "near" || dr == "touch" || dr == "quarter" || dr == "half")) { Store.Settings["dockReach"] = dr; Store.SaveSettings(); }
                            break;
                        case "links":   // 連線與秘書模式（DeskPet-Lite）
                            Store.Settings["links"] = CleanLinks(value); Store.SaveSettings(); Js(LinksJs);
                            foreach (var pet in companions.Values) pet.Js(LinksJs);   // 畫面上的每一隻都要知道：工作到一半拿掉連線，她手上的活馬上收掉
                            break;
                        case "uiTheme":   // 視窗配色（DeskPet-Lite UI 改版）：跟著角色／原本的暖色
                            if (value is string ut && (ut == "character" || ut == "classic")) { Store.Settings["uiTheme"] = ut; Store.SaveSettings(); }
                            break;
                        case "voice":   // 角色語音的音量（有配音的角色）；畫面上每一隻都要知道
                            if (value is string vv && (vv == "off" || vv == "soft" || vv == "normal" || vv == "loud"))
                            {
                                Store.Settings["voice"] = vv; Store.SaveSettings(); Js($"setVoice({Q(vv)})");
                                foreach (var pet in companions.Values) pet.Js($"setVoice({Q(vv)})");
                            }
                            break;
                        case "bubbleStyle":   // 對話框樣式（DeskPet-Lite）
                            if (value is string bs && (bs == "dpa" || bs == "crosspet")) { Store.Settings["bubbleStyle"] = bs; Store.SaveSettings(); Js($"setBubbleStyle({Q(bs)})"); }
                            break;
                        // 陪伴／活潑模式（DeskPet-Lite，Modes.cs）：mode = "calm" / "lively"；modeGravity = { mode, on }（每個模式各自的重力）
                        case "mode": if (value is string md) SetMode(md); break;
                        case "modeSet":   // { mode, key, value }：某個模式的一項設定（重力、走路速度、多常動）
                            if (value is Dictionary<string, object> mg && mg.TryGetValue("mode", out var mgm) && mgm is string mgs && Modes.Valid(mgs)
                                && mg.TryGetValue("key", out var mgk) && mgk is string mks && mg.TryGetValue("value", out var mgv) && Modes.ValidSetting(mks, mgv))
                            { Modes.Set(mgs, mks, mgv); BroadcastLively(); PushSettings(); }
                            break;
                        case "tossSpin": if (value is string tsp && (tsp == "tumble" || tsp == "lean")) { Store.Settings["tossSpin"] = tsp; Store.SaveSettings(); } break;
                        case "tossEdge": if (value is string te && (te == "bounce" || te == "dock")) { Store.Settings["tossEdge"] = te; Store.SaveSettings(); } break;
                        case "login": if (on != LoginEnabled) ToggleLogin(); break;
                        case "character": if (value is string id) ShowCharacterFromWindow(id); break;
                    }
                    CompanionsSettingChanged(key);   // 共用的設置額外那幾只跟著
                    break;
                case "skin":   // 換衣服：記下來，重新載入立繪；她不在畫面上就把打開視窗的那隻換成她
                    if (msg.TryGetValue("id", out var kid) && kid is string skinId && Characters().Any(x => x.id == skinId) && msg.TryGetValue("skin", out var kv) && kv is string skinName)
                    { Wear(skinId, skinName); ShowCharacterFromWindow(skinId); }
                    break;
                case "onScreen":   // 設置「畫面上的角色」：勾了叫她出來，取消讓她回去
                    if (msg.TryGetValue("id", out var oid) && oid is string onId && Characters().Any(x => x.id == onId) && msg.TryGetValue("on", out var ov) && ov is bool onWant)
                    {
                        EggUserLineup();
                        if (onWant) CallCompanion(onId, FocusPet?.Hwnd ?? IntPtr.Zero);
                        else foreach (var pc in companions.Values.Where(x => x.IsOpen && !x.Leaving && x.Character == onId).ToList()) Js($"sendHome({Q(pc.Id)})");
                    }
                    break;
                case "rename":
                    if (msg.TryGetValue("id", out var rid) && rid is string cid && Characters().Any(x => x.id == cid))
                    {
                        var name = (msg.TryGetValue("name", out var nm) ? nm as string ?? "" : "").Trim();
                        if (name == "") Store.Names.Remove(cid); else Store.Names[cid] = name;
                        Store.SaveSettings();
                        LoadCharacters();
                        Js($"setName({Q(cid)}, {Q(Characters().First(x => x.id == cid).name)})");
                        CompanionsJs($"setName({Q(cid)}, {Q(Characters().First(x => x.id == cid).name)})");   // 多桌寵：額外那只是她也改
                        dev?.Boot();
                    }
                    break;
                case "integrate":
                    if (msg.TryGetValue("target", out var t) && t is string target && msg.TryGetValue("action", out var a) && a is string action &&
                        IntegrationTargets.Any(x => x.id == target) && (action == "install" || action == "uninstall"))
                        Integrate(action, target, IntegrationTargets.First(x => x.id == target).label);
                    break;
                case "action":
                    switch (msg.TryGetValue("name", out var an) ? an as string : null)
                    {
                        case "update": _ = SelfUpdate(); break;
                        case "checkUpdate": _ = CheckForUpdate(true); break;
                        case "openCharacters": Open(Store.Characters); break;
                        case "openData": Open(Store.Data); break;
                        case "exportData": Migrate.Export(); break;   // 設定搬家（Migrate.cs）
                        case "importData": Migrate.Import(this); break;
                        case "openReleases": Open($"https://github.com/{Repo}/releases"); break;
                        case "devConsole": OpenDev(); break;
                        case "characterWindow": OpenCharacterWindow(); break;
                    }
                    break;
            }
            PushSettings();
        }

        /// <summary>背景光暈：auto（跟著系統深淺色，深色模式下關）/ on / off</summary>
        static string AuraMode => Store.Settings.TryGetValue("auraMode", out var v) && v is string s && (s == "on" || s == "off") ? s : "auto";

        static void Toggle(string key) { Store.Settings[key] = !Store.Flag(key); Store.SaveSettings(); }
        static void Open(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Exception e) { Store.Log("打開失敗: " + e.Message); } }

        // ---------------- 接入 AI：用隨包 Python 跑和 macOS 共用的 tools/integrate.py ----------------
        void Integrate(string action, string target, string label)
        {
            if (!File.Exists(Store.Python)) { Lang.Box("沒找到隨包的 Python，請用完整的安裝包重新安裝。", "DeskPet-Lite AI 接入"); return; }
            Task.Run(() =>
            {
                var (output, code) = RunIntegrate($"{action} {target}");
                Store.Log($"接入 {action} {target} → {code}\n{output}");
                ui.Invoke(() =>
                {
                    // 沒找到 AI 的配置目錄時腳本正常退出但什麼都沒改，不能顯示成「已更新」
                    var missing = output.Contains("沒找到");
                    var title = code != 0 ? "沒有完成" : missing ? "沒有接入：沒找到這個 AI 的配置" : action == "install" ? "已接入" : "已撤銷";
                    Lang.Box($"{label}：{title}\n\n{output.Trim()}", "DeskPet-Lite AI 接入", MessageBoxButton.OK,
                        code != 0 ? MessageBoxImage.Error : missing ? MessageBoxImage.Warning : MessageBoxImage.Information);
                    RefreshIntegrated();
                });
            });
        }

        /// <summary>用隨包 Python 跑一次 tools/integrate.py，返回輸出和退出碼</summary>
        (string output, int code) RunIntegrate(string args)
        {
            var psi = new ProcessStartInfo(Store.Python, $"\"{Path.Combine(Store.Install, "tools", "integrate.py")}\" {args}")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Store.Install,
            };
            psi.EnvironmentVariables["PYTHONUTF8"] = "1";
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            psi.EnvironmentVariables["DESKPET_LITE_DATA_DIR"] = Store.Data;
            psi.EnvironmentVariables["DESKPET_LITE_STATE_DIR"] = Store.State;
            string output; int code;
            try
            {
                using (var p = Process.Start(psi))
                {
                    var err = p.StandardError.ReadToEndAsync();
                    output = p.StandardOutput.ReadToEnd() + err.Result;
                    if (!p.WaitForExit(30000)) { p.Kill(); output += "\n（超時）"; }
                    code = p.ExitCode;
                }
            }
            catch (Exception e) { output = e.Message; code = -1; }
            return (output, code);
        }
    }
}
