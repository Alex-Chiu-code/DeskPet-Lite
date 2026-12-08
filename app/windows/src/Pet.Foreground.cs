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
        long followEventGeneration;

        /// <summary>why：記進換角色記錄的原因（front 切了前臺 / host 前臺程序換了模型 / startup 剛啟動），和 macOS 一致</summary>
        void FollowForeground(string why = "front")
        {
            var exe = Native.ForegroundExe();
            var map = Store.ReadJson(Store.AppMap);
            var match = exe == "" ? null : map?.FirstOrDefault(kv => string.Equals(kv.Key, exe, StringComparison.OrdinalIgnoreCase)).Value as string;
            frontIsAI = !string.IsNullOrWhiteSpace(match);
            frontIsShell = Native.ForegroundIsShell();
            ApplyLayer();
            PushForeground();   // 多桌寵：前臺是不是 AI 軟件 / 終端（開關關著、沒在集合時不發）
            if (!ready || Paused || !Store.Flag("followApps") || exe == "") return;
            if (string.IsNullOrWhiteSpace(match)) return;   // 對照表裡沒有，或者值留空：這個程序不跟隨
            match = HostCharacter(match);
            // 多桌寵開著時先問 FollowPolicy.foregroundTarget（固定了主桌寵、主桌寵的角色最近有會話：不換）；關著時照舊直接換
            if (match != current) FollowTo(match, why, exe);
        }

        async Task FollowEvent(string id)
        {
            // 即使新事件屬於當前角色，也必須退休還在等網頁答覆的舊選擇。
            var generation = ++followEventGeneration;
            if (!ready || Paused || !Store.Flag("followEvents") || id == current) return;
            var exe = Native.ForegroundExe();
            var front = ForegroundCharacter(exe);
            var currentAt = current;
            var apps = Store.Flag("followApps");
            var events = Store.Flag("followEvents");
            // 當前角色最近的姿態：她還在幹活（20 秒內）就不讓別的 AI 搶，判斷在 follow-policy.js
            var mine = currentAt != null && lastPose.TryGetValue(currentAt, out var lp) ? lp : ((string pose, DateTime at)?)null;
            var input = Store.Json.Serialize(new { eventId = id, foregroundId = front, followApps = apps, followEvents = events, characters = Characters().Select(c => c.id).ToArray(), multiPets = MultiPetsOn,
                                                   currentPose = mine?.pose, currentAge = mine.HasValue ? (DateTime.UtcNow - mine.Value.at).TotalSeconds : (double?)null });
            // 連線頁（DeskPet-Lite）：換成誰由秘書設定決定（followTargetFor：當前角色在演就不換；它自己的角色是秘書就換她；不然第一位連著它的秘書）
            var verdict = await Eval($"(FollowPolicy.eventSkip({input}) || 'ok') + '|' + (followTargetFor({Q(id)}) || '')");
            // 網頁答覆前可能切了窗口、手動換人或關了跟隨；舊請求不能覆蓋新選擇。
            if (generation != followEventGeneration || !ready || Paused || current != currentAt || Native.ForegroundExe() != exe
                || Store.Flag("followApps") != apps || Store.Flag("followEvents") != events || ForegroundCharacter(exe) != front) { NotePet(id, null, "skipped", "answer-stale"); return; }
            string answer;
            try { answer = Store.Json.Deserialize<string>(verdict) ?? ""; } catch { answer = ""; }
            var parts = answer.Split('|');
            if (parts[0] != "ok") { NotePet(id, null, "skipped", parts[0]); return; }
            var target = parts.Length > 1 ? parts[1] : "";
            if (target == "") { NotePet(id, null, "skipped", "secretary"); return; }
            if (target != current && Standing(target)) { NotePet(id, null, "skipped", "standing"); return; }
            if (target != current) SwitchTo(target, "event");
        }

        string ForegroundCharacter(string exe)
        {
            var map = Store.ReadJson(Store.AppMap);
            var host = exe == "" ? null : map?.FirstOrDefault(kv => string.Equals(kv.Key, exe, StringComparison.OrdinalIgnoreCase)).Value as string;
            return string.IsNullOrWhiteSpace(host) ? null : HostCharacter(host);
        }

        // 首次寫路由也算變化：Cursor 前臺時橋的第一條角色記錄不能等切窗口才生效。
        bool HostRoutesChanged()
        {
            var changed = false;
            foreach (var host in new[] { "deepseek", "workbuddy", "zcode", "claude", "gpt", "qwen", "kimi", "cursor", "opencode", "trae", "ccgui" })
            {
                try
                {
                    var key = host + "-host";
                    var fi = new FileInfo(Path.Combine(Store.State, host + "-host.json"));
                    if (!fi.Exists) { if (stamps.Remove(key)) changed = true; continue; }
                    var stamp = fi.LastWriteTimeUtc.Ticks + ":" + fi.Length;
                    if (stamps.TryGetValue(key, out var old) && old == stamp) continue;
                    stamps[key] = stamp;
                    changed = true;
                }
                catch { }
            }
            return changed;
        }

        /// <summary>
        /// 一個程序裡能用好幾家模型（比如 DeepSeek Harness）：它的接入插件把當前角色寫在 &lt;角色&gt;-host.json，
        /// 切到這個程序時換成那個角色。一天內寫的才算，角色不存在就還用對照表裡的
        /// </summary>
        static readonly Dictionary<string, string> HostDefaults = new Dictionary<string, string> { ["zcode"] = "glm", ["qwen"] = "qwen", ["trae"] = "doubao" };
        string HostCharacter(string id)
        {
            var file = Path.Combine(Store.State, id + "-host.json");
            try
            {
                // 還不知道它在用哪個模型（剛裝好、還沒對話過）：先按它默認的模型換，比如 ZCode 默認是 GLM
                if (!File.Exists(file) || (DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).TotalHours > 24)
                    return HostDefaults.TryGetValue(id, out var d) && Characters().Any(x => x.id == d) ? d : id;
            }
            catch { return id; }
            var host = Store.ReadJson(file);
            var c = host != null && host.TryGetValue("character", out var v) ? v as string : null;
            return c != null && Characters().Any(x => x.id == c) ? c : id;   // 認不出的模型（寫的 null）：不換人
        }
    }
}
