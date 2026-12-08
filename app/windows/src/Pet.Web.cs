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
        // ---------------- 和網頁打交道 ----------------
        public void Js(string code)
        {
            try { web?.CoreWebView2?.ExecuteScriptAsync(code); } catch (Exception e) { Store.Log("JS 出錯: " + e.Message); }
        }
        public async Task<string> Eval(string code)
        {
            try { return web?.CoreWebView2 == null ? "null" : await web.CoreWebView2.ExecuteScriptAsync(code); }
            catch { return "null"; }
        }
        public void Reload() { ++followEventGeneration; ready = false; web?.CoreWebView2?.Reload(); }
        public static string Q(string s) => Store.Json.Serialize(s);

        /// <summary>換衣服（皮膚）：記下來，重新載入立繪；正在顯示的就是她的話馬上換上</summary>
        /// <summary>line：按時段換的、畫面上有她（總管判的）：她換好後說這句換裝臺詞（peakStart / valleyStart）</summary>
        internal void Wear(string id, string skin, string line = null)
        {
            if (!(Store.Settings.TryGetValue("skins", out var sv) && sv is Dictionary<string, object> sd)) Store.Settings["skins"] = sd = new Dictionary<string, object>();
            if ((sd.TryGetValue(id, out var cur) ? cur as string ?? "" : "") == skin) return;
            if (skin == "") sd.Remove(id); else sd[id] = skin;
            Hitch.Mark("換衣服 " + id);
            Store.SaveSettings();
            LoadCharacters();
            Js($"init({ManifestJson}); refreshLook({Q(id)})");
            CompanionsJs(line == "peakStart" || line == "valleyStart" ? $"refreshLook({Q(id)}, {Q(line)})" : $"refreshLook({Q(id)})");   // 多桌寵：額外那只是這個角色也換上（清單在 LoadCharacters 裡給過了）
            PushSettings();   // 設置頁開著（角色頁的衣服卡）時高亮跟著變：按時段自動換衣服也走這裡
        }

        /// <summary>why：為什麼換（front 跟隨前臺 / event 跟隨事件 / manual 菜單或設置 / skin 換衣服），記進換角色記錄（反饋「角色換得不對」用）</summary>
        void SwitchTo(string id, string why, string via = "")
        {
            ++followEventGeneration;  // 同一個角色也算新的手動選擇，不能讓舊的異步跟隨請求蓋回來。
            if (!Characters().Any(c => c.id == id)) return;
            var skin = Store.Skins != null && Store.Skins.TryGetValue(id, out var w) ? w as string ?? "" : "";
            Ledger.Append(SwitchesFile, new Dictionary<string, object> { ["from"] = current ?? "", ["to"] = id, ["skin"] = skin, ["why"] = why, ["via"] = via });
            if (id != current) Store.Log($"換角色 {current} → {id}（{why}{(via == "" ? "" : " " + via)}）");
            if (id != current && NotebookOwner == "main") CloseNotebook();   // 她換成別人了：她的小本子收起
            current = id;
            if (dock != null && !dockOut) After(800, ApplyDock);   // 換了角色，切口位置跟著變
            Store.Settings["character"] = id; Store.SaveSettings();
            Js($"setCharacter({Q(id)})");
            PushSettings();
        }

        /// <summary>讀 AI 寫來的狀態 / 額度文件（state 目錄），有變化就交給網頁。和 macOS 版 pollStates 一樣</summary>
        void Poll()
        {
            if (!ready) return;
            // 前臺換成 / 離開桌面：Win+D「顯示桌面」不一定發前臺切換事件，這裡兜一下（見 ZOrderRule.Top）
            var shell = Native.ForegroundIsShell();
            if (shell != frontIsShell) { frontIsShell = shell; ApplyLayer(); }
            // 多模型宿主（DeepSeek Harness、WorkBuddy、ZCode，以及接了別家接口的 Claude Code、Codex）裡換了模型：
            // 它正在前臺的話馬上換成那個模型的角色
            if (HostRoutesChanged()) FollowForeground("host");
            var latestActive = (id: (string)null, ts: 0.0);
            // current：多模型宿主（WorkBuddy）裡沒有對應角色的模型，由當前角色來演；它只有狀態，沒有額度
            foreach (var id in Characters().Select(c => c.id).Concat(new[] { "current" }))
                foreach (var kind in new[] { "state", "quota", "sessions" })   // sessions：好幾個對話同時幹活時各自的狀態
                {
                    if (id == "current" && kind == "quota") continue;
                    if (id == "deepseek" && kind == "quota" && !DsQuotaEnabled) continue;
                    var file = Path.Combine(Store.State, $"{id}-{kind}.json");
                    FileInfo fi;
                    try { fi = new FileInfo(file); if (!fi.Exists || fi.Length > 1_000_000) continue; } catch { continue; }
                    var stamp = fi.LastWriteTimeUtc.Ticks + ":" + fi.Length;
                    var key = id + "-" + kind;
                    if (stamps.TryGetValue(key, out var old) && old == stamp) continue;
                    if (kind == "state" && (DateTime.UtcNow - fi.LastWriteTimeUtc).TotalMinutes > 10) { stamps[key] = stamp; NotePet(id, null, "skipped", "stale"); continue; }  // 只認 10 分鐘內的
                    var value = Store.ReadJson(file);
                    if (value == null) continue;   // 可能正被另一邊寫一半，下次再讀
                    stamps[key] = stamp;
                    var json = Store.Json.Serialize(value);
                    if (kind == "sessions")
                    {
                        if (!Paused) Js($"setSessions({Q(id)}, {json})");
                        NoteSessions(id, json);   // 多桌寵：額外那隻拿她客戶端的那份
                        continue;
                    }
                    dev?.Js($"logEvent({Q(id)}, {Q(kind)}, {json}, {(Paused ? "true" : "false")})");
                    if (Paused) { if (kind == "state") NotePet(id, value, "skipped", "paused"); continue; }
                    if (kind == "state")
                    {
                        NotePet(id, value, "played");   // 交給網頁了；網頁自己的判斷（不是當前角色、正在演彩蛋……）在 diagnoseDisplay 裡
                        // 在終端裡用 AI 時沒有對應的前臺程序：跟著最新一條工作事件換角色
                        var pose = value.TryGetValue("pose", out var p) ? p as string : null;
                        var ts = value.TryGetValue("ts", out var t) ? Convert.ToDouble(t) : 0;
                        lastPose[id] = (pose ?? "", DateTime.UtcNow);
                        if (id != "current" && pose != "idle" && pose != "sleeping" && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts < 30 && ts > latestActive.ts) latestActive = (id, ts);
                        Js($"applyCharState({Q(id)}, {json})");
                        if (id == "current") FocusPet?.ApplyState(json, pose);   // 大家平級：沒有對應角色的模型由最近互動的那隻當成自己的來演
                        if (id != "current") NoteCharState(id, json, pose, fi.LastWriteTimeUtc);   // 多桌寵：舊鉤子沒有按客戶端的狀態時給額外那隻
                        // Codex 回完一輪：額度記錄剛寫進會話，馬上讀一次（不然要等每分鐘一次的定時刷新）
                        if (id == "gpt")
                        {
                            if (value.TryGetValue("event", out var ev) && ev as string == "Stop") { codexBusyAt = null; After(1500, () => RefreshCodexQuota(CodexWhy.TurnEnd)); }
                            else codexBusyAt = DateTime.UtcNow;   // 在幹活：定時查額度改成 1 分鐘一次（CodexTickDue）
                        }
                    }
                    else QuotaJS(id, $"setQuota({Q(id)}, {json})");   // 額外那只是這個角色、顯示額度：也拿一份
                }
            if (latestActive.id != null) _ = FollowEvent(latestActive.id);
            PollClientStates();   // 多桌寵：按客戶端的狀態（開關關著、沒在集合時直接返回，不讀 @ 文件）
            UpdateSpeaker();   // 說話的那隻（最近互動的那隻）換了沒有
            PushIfLineupChanged();   // 畫面上誰在變了：開著的設置頁「畫面上的角色」跟著
            ApplyLayer();
            UpdateDock();
            foreach (var c in companions.Values) c.UpdateDock();
        }
    }
}
