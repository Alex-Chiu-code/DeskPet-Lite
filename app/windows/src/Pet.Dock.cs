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
        // ---------------- 貼邊 ----------------
        // 拖到屏幕左 / 右邊緣鬆手：她縮到屏幕外，只露半個身子扒著邊緣（額度、名牌、氣泡都藏起來）。
        // AI 幹活時（或在等你回答）自己跑出來，幹完過約 10 秒縮回去；鼠標移到露出來的那截上她會探出來一點。
        // 拖離邊緣就不貼了。另一塊屏幕接在這邊時不算邊緣。座標都是物理像素
        string dock;                 // "left" / "right"
        bool dockOut, dockHover, dockTucked;   // dockTucked：現在是縮著的樣子（之後換探出來不用先挪窗口）
        DateTime? dockLeaveAt, dockEnterAt;
        DateTime dockedAt = DateTime.MinValue;   // 剛拖到邊上：之前就在進行的工作不算，先縮進去給個反應，AI 有新動作再跑出來
        readonly Dictionary<string, double> dockCut = new Dictionary<string, double>();   // 切口位置（網頁像素），按 邊 + 角色 記
        /// <summary>DeepSeek 餘額（默認開）：用別家訂閱（OpenCode Go……）跑 DeepSeek 模型時官方賬戶沒錢，她會一直沒精神，可以關掉</summary>
        /// <summary>省電模式（默認關）：特效每秒 15 幀、閒著 10 秒就停（平時 30 幀、30 秒）</summary>
        static bool PowerSave => Store.Settings.TryGetValue("powerSave", out var v) && v is bool b && b;
        /// <summary>不睡覺（默認關）：閒太久、AI 會話結束都不睡，判斷在網頁（setNeverSleep）</summary>
        static bool NoSleep => Store.Settings.TryGetValue("noSleep", out var v) && v is bool b && b;
        /// <summary>久坐、喝水提醒（默認關）：間隔只認設置頁的幾個選項，別的值退回默認；計時和判斷在網頁（break-reminders.js）</summary>
        static readonly int[] BreakChoices = { 30, 45, 60, 90, 120 };
        static int? BreakMinutes(object v) { try { var n = Convert.ToInt32(v); return Array.IndexOf(BreakChoices, n) >= 0 ? n : (int?)null; } catch { return null; } }
        static int BreakEvery(string key, int fallback) => Store.Settings.TryGetValue(key, out var v) ? BreakMinutes(v) ?? fallback : fallback;
        static string BreakRemindersJs =>
            $"setBreakReminders({{ sit: {(Store.Flag("sitRemind") ? "true" : "false")}, sitEvery: {BreakEvery("sitEvery", 45)}, water: {(Store.Flag("waterRemind") ? "true" : "false")}, waterEvery: {BreakEvery("waterEvery", 60)} }})";
        /// <summary>額度合併顯示（默認關）：小窗把各家 AI 的額度排成幾行，而不是隻顯示當前角色的。怎麼排在網頁裡（quota-aggregate.js）</summary>
        static bool QuotaAggregate => Store.Flag("quotaAggregate");
        static string QuotaStyle => Store.Settings.TryGetValue("quotaStyle", out var v) && v is string s && s == "bars" ? "bars" : "text";   // 額度怎麼顯示：text 文字（默認）/ bars 額度條（網頁層 quota-bars.js）
        static string PeakStyle => Store.Settings.TryGetValue("peakStyle", out var v) && v is string s && (s == "text" || s == "off") ? s : "bar";   // 額度欄怎麼顯示峰谷時段：bar 時間條（默認）/ text 一行文字 / off（規則在網頁層 peak-hours.js）
        /// <summary>對話框樣式（DeskPet-Lite）：dpa 照 DeskPet 動畫版的角色風格對話框（預設）/ crosspet 原版</summary>
        /// <summary>連線與秘書模式（DeskPet-Lite，設定 →「連線」）：{ 角色: { to: [AI 的角色 id…], sec: 是不是秘書 } }。
        /// 沒寫的角色 = 連自己的 AI、是秘書（和以前一樣）。規則在網頁 stand-in.js（playsOf / creditTo / followTarget）</summary>
        internal static Dictionary<string, object> CleanLinks(object v)
        {
            var output = new Dictionary<string, object>();
            if (!(v is Dictionary<string, object> all)) return output;
            foreach (var kv in all)
            {
                if (string.IsNullOrEmpty(kv.Key) || !(kv.Value is Dictionary<string, object> d)) continue;
                var to = d.TryGetValue("to", out var t) && t is object[] arr ? arr.OfType<string>().Where(x => x.Length > 0 && x.Length < 64).Distinct().ToArray() : new string[0];
                output[kv.Key] = new Dictionary<string, object> { ["to"] = to, ["sec"] = !(d.TryGetValue("sec", out var s) && s is bool b && !b) };
            }
            return output;
        }
        internal static Dictionary<string, object> Links => CleanLinks(Store.Settings.TryGetValue("links", out var v) ? v : null);
        /// <summary>ch 演不演 ai 的工作（和 stand-in.js 的 playsOf 同一套規則）：設過的看 to 和秘書開關；沒設過 = 她自己那家加上 character.json 的 reactTo</summary>
        internal static bool Plays(Dictionary<string, object> links, string ch, string ai)
        {
            if (links.TryGetValue(ch, out var v) && v is Dictionary<string, object> d)
                return d["sec"] is bool sec && sec && d["to"] is string[] to && to.Contains(ai);
            if (ch == ai) return true;
            var info = Store.ReadJson(Path.Combine(Store.Characters, ch, "character.json"));
            if (info == null || !info.TryGetValue("reactTo", out var rt)) return false;
            return rt as string == "*" || rt as string == ai || (rt is object[] list && list.OfType<string>().Contains(ai));
        }
        internal static string LinksJs => $"setLinks({Store.Json.Serialize(Links)})";
        /// <summary>ch 開著秘書模式嗎（沒設過 = 開著）</summary>
        internal static bool IsSecretary(string ch) => !(Links.TryGetValue(ch ?? "", out var v) && v is Dictionary<string, object> d && d["sec"] is bool b && !b);
        /// <summary>右鍵「秘書模式」：只切換她的秘書開關，連著哪幾家照舊（和設定 →「連線」頁的開關是同一個）。
        /// 沒設過的角色先照預設寫下連線（她自己那家加上 character.json 的 reactTo，和 settings.html 的 linkOf 一樣）</summary>
        internal void ToggleSecretary(string ch)
        {
            if (string.IsNullOrEmpty(ch)) return;
            var links = Links;
            string[] to;
            bool sec = true;
            if (links.TryGetValue(ch, out var v) && v is Dictionary<string, object> d) { to = (d["to"] as object[] ?? new object[0]).OfType<string>().ToArray(); sec = d["sec"] is bool b && b; }
            else
            {
                var list = new List<string> { ch };
                var info = Store.ReadJson(Path.Combine(Store.Characters, ch, "character.json"));
                if (info != null && info.TryGetValue("reactTo", out var rt))
                {
                    if (rt as string == "*") list.AddRange(Characters().Select(c => c.id));
                    else if (rt is string one && one.Length > 0) list.Add(one);
                    else if (rt is object[] many) list.AddRange(many.OfType<string>());
                }
                to = list.Distinct().ToArray();
            }
            links[ch] = new Dictionary<string, object> { ["to"] = to, ["sec"] = !sec };
            Store.Settings["links"] = CleanLinks(links);
            Store.SaveSettings();
            Js(LinksJs);
            foreach (var c in companions.Values) c.Js(LinksJs);
            PushSettings();
        }
        internal static string BubbleStyle => Store.Settings.TryGetValue("bubbleStyle", out var v) && v as string == "crosspet" ? "crosspet" : "dpa";
        static bool CodexResets => false;   // DeskPet-Lite：Codex 重置提醒關閉（原版會連第三方網站 codex-resets.com）
        /// <summary>按時段換衣服：{ 角色: { peak: 皮膚, valley: 皮膚 } }（"" = 原版，沒寫 = 不換）。判斷在網頁層（peak-hours.js），這裡只存（和 macOS 的 cleanPeakSkins 一致）</summary>
        static Dictionary<string, object> CleanPeakSkins(object v)
        {
            var output = new Dictionary<string, object>();
            if (!(v is Dictionary<string, object> all)) return output;
            foreach (var kv in all)
            {
                if (!(kv.Value is Dictionary<string, object> d)) continue;
                var e = new Dictionary<string, object>();
                foreach (var k in new[] { "peak", "valley" }) if (d.TryGetValue(k, out var s) && s is string str) e[k] = str;
                if (e.Count > 0) output[kv.Key] = e;
            }
            return output;
        }
        static Dictionary<string, object> PeakSkins => CleanPeakSkins(Store.Settings.TryGetValue("peakSkins", out var v) ? v : null);
        static bool DsQuotaEnabled => !(Store.Settings.TryGetValue("dsQuota", out var v) && v is bool b && !b);
        internal static bool EdgeDockEnabled => !(Store.Settings.TryGetValue("edgeDock", out var v) && v is bool b && !b);
        internal static void After(int ms, Action a)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (_, __) => { t.Stop(); a(); };
            t.Start();
        }

        void Undock()
        {
            if (dock == null) return;
            dock = null; dockOut = dockHover = dockTucked = false;
            Store.Settings.Remove("dock"); Store.SaveSettings();
            Js("setTucked(null)");
        }
        void CheckDock()
        {
            if (!EdgeDockEnabled || hwnd == IntPtr.Zero) return;
            Native.GetWindowRect(hwnd, out var r);
            var side = DockSide(r, hwnd, tossInsets);
            if (side != null) SetDock(side);
        }

        // ---- 貼邊的計算（純函數）：主桌寵和多桌寵的額外那幾只（Companion.cs）共用，和 macOS 的 App+Dock.swift 一一對應 ----

        /// <summary>拖到邊放手要拉多外面才貼（設定 dockReach，DeskPet-Lite）：near 靠近就貼 / touch 碰到邊（預設）/ quarter 超出 1/4 / half 超出一半</summary>
        internal static string DockReach => Store.Settings.TryGetValue("dockReach", out var v) && v is string s && (s == "near" || s == "quarter" || s == "half") ? s : "touch";
        /// <summary>檔位 → 看得見的人物中心離工作區邊緣幾個身寬以內才貼（0.5 = 人物邊緣剛好碰到螢幕邊）</summary>
        internal static double DockReachK(string reach) => reach == "near" ? 0.75 : reach == "quarter" ? 0.25 : reach == "half" ? 0.0 : 0.5;

        /// <summary>鬆手時貼不貼邊、貼哪邊（null = 不貼）。r：窗口（物理像素）；insets：看得見的人物離窗口四邊的比例（Toss 量的），
        /// 按看得見的那塊算（透明的邊不算）；k：DockReachK。另一塊屏幕接在這邊時不算邊緣</summary>
        internal static string DockSide(Native.RECT r, double[] insets, System.Drawing.Rectangle wa, System.Drawing.Rectangle screen, IEnumerable<System.Drawing.Rectangle> otherScreens, double k)
        {
            int w = r.Right - r.Left;
            double fl = r.Left + w * insets[0], fr = r.Right - w * insets[2], mid = (fl + fr) / 2, reach = (fr - fl) * k;
            bool Neighbor(bool left) => otherScreens.Any(o => o.Top < r.Bottom && o.Bottom > r.Top &&
                (left ? Math.Abs(o.Right - screen.Left) < 2 : Math.Abs(o.Left - screen.Right) < 2));
            if (mid - wa.Left < reach && !Neighbor(true)) return "left";
            if (wa.Right - mid < reach && !Neighbor(false)) return "right";
            return null;
        }
        /// <summary>窗口所在屏幕上貼不貼邊（取屏幕信息的那一層）</summary>
        internal static string DockSide(Native.RECT r, IntPtr window, double[] insets)
        {
            var scr = Forms.Screen.FromHandle(window);
            return DockSide(r, insets ?? Toss.DefaultInsets, scr.WorkingArea, scr.Bounds, Forms.Screen.AllScreens.Where(o => !o.Equals(scr)).Select(o => o.Bounds), DockReachK(DockReach));
        }
        /// <summary>貼著邊時 AI 在幹活 / 等你回答 / 剛乾完（10 秒內）：跑出來。since 之前的狀態不算（剛拖到邊上先縮進去給個反應）</summary>
        internal static bool DockBusy(IEnumerable<(string pose, DateTime at)> poses, DateTime since, DateTime now) => poses.Any(p =>
        {
            if (p.at <= since) return false;
            var age = (now - p.at).TotalSeconds;
            switch (p.pose)
            {
                case "asking": return age < 600;
                case "happy": case "proud": case "oops": case "surprised": return age < 10;
                case "idle": case "sleeping": case "tired": return false;
                default: return age < 180;
            }
        });
        /// <summary>貼邊時窗口的上邊：夾在工作區裡，底下至少露出 85%</summary>
        internal static int DockClampY(int top, int h, System.Drawing.Rectangle wa) => Math.Max(wa.Top, Math.Min(top, wa.Bottom - (int)(h * 0.85)));
        /// <summary>整個窗口貼到屏幕邊緣時的左邊</summary>
        internal static int DockEdgeX(string side, int w, System.Drawing.Rectangle wa) => side == "left" ? wa.Left : wa.Right - w;
        /// <summary>縮進去時窗口的左邊：切口（網頁像素 × zoom）對齊屏幕邊緣</summary>
        internal static int TuckX(string side, double cut, double zoom, System.Drawing.Rectangle wa) =>
            side == "left" ? wa.Left - (int)(cut * zoom) : wa.Right - (int)(cut * zoom);
        void SetDock(string side)
        {
            dock = side;
            dockedAt = DateTime.UtcNow;
            Store.Settings["dock"] = side; Store.SaveSettings();
            dockOut = DockBusy();
            ApplyDock();
        }
        /// <summary>AI 在幹活 / 等你回答 / 剛乾完（10 秒內）：跑出來</summary>
        bool DockBusy() => DockBusy(lastPose.Values, dockedAt, DateTime.UtcNow);
        void UpdateDock()
        {
            if (dock == null) return;
            var busy = DockBusy();
            if (busy != dockOut) { dockOut = busy; dockHover = false; ApplyDock(); }
        }
        async void ApplyDock()
        {
            var side = dock;
            if (side == null || hwnd == IntPtr.Zero) return;
            Host?.ClearHitRects(); lastHitRects = null;   // 換了樣子，可點區域重新量（舊的範圍會讓她誤以為鼠標在身上，來回閃）
            After(500, () => { lastHitRects = null; _ = UpdateHitRects(); });   // 新圖換好後再量一次
            Native.GetWindowRect(hwnd, out var r);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            var wa = Forms.Screen.FromHandle(hwnd).WorkingArea;
            int y = DockClampY(r.Top, h, wa);
            int edgeX = DockEdgeX(side, w, wa);
            if (dockOut) { dockTucked = false; Js("setTucked(null)"); Slide(edgeX, y); return; }
            // 窗口還沒到邊上（剛拖過來鬆手 / 剛乾完活）：先整個滑到屏幕邊緣，滑完再縮進去。一次只做一個動作，不然窗口在滑、人物也在窗口裡滑，看著亂
            if (!dockTucked && (Math.Abs(r.Left - edgeX) > 1 || Math.Abs(r.Top - y) > 1))
            {
                Slide(edgeX, y);
                await Task.Delay(370);
                if (dock != side || dockOut) return;
            }
            dockTucked = true;
            // 鼠標移上來：換成探出來更多的那張（edge_*_peek），切口照樣對齊屏幕邊緣（不能光把窗口往外挪，切口會露在屏幕中間）
            var peek = dockHover;
            Js($"setTucked({Q(side)}, {(peek ? "true" : "false")})");
            var key = side + (peek ? "-peek" : "") + current;
            if (!dockCut.TryGetValue(key, out var cut))
            {
                await Task.Delay(450);   // 換成貼邊立繪後再量切口（圖要先載入），量過的記下來
                if (dock != side || dockOut || dockHover != peek) return;
                var res = await Eval($"dockCut({Q(side)})");
                if (!double.TryParse(res, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cut)) return;
                dockCut[key] = cut;
            }
            if (dock != side || dockOut || dockHover != peek) return;
            double zoom = (double)w / pageW;   // 網頁像素 → 物理像素
            int tx = TuckX(side, cut, zoom, wa);
            Native.GetWindowRect(hwnd, out var now);
            if (Math.Abs(now.Left - tx) > 1) Slide(tx, y);
        }
        DispatcherTimer slideTimer;
        void Slide(int x, int y)
        {
            Native.GetWindowRect(hwnd, out var r);
            int x0 = r.Left, y0 = r.Top;
            var start = DateTime.UtcNow;
            slideTimer?.Stop();
            slideTimer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) };   // 動畫計時器用最高優先，不排在頁面消息後面（Hitch.cs）
            slideTimer.Tick += (_, __) =>
            {
                var k = Math.Min(1, (DateTime.UtcNow - start).TotalSeconds / 0.35);
                var e = k < 0.5 ? 2 * k * k : 1 - Math.Pow(-2 * k + 2, 2) / 2;
                Native.MoveTo(hwnd, (int)(x0 + (x - x0) * e), (int)(y0 + (y - y0) * e));
                if (k >= 1) slideTimer.Stop();
            };
            slideTimer.Start();
        }
        /// <summary>縮著時鼠標在露出來的那截上停 0.15 秒：探出來；移開 0.3 秒後縮回去</summary>
        void UpdateDockHover()
        {
            if (dock == null || dockOut || hwnd == IntPtr.Zero) return;
            if (Host != null && Host.HitRectCount == 0) _ = UpdateHitRects();   // 剛換了圖：馬上量能點的範圍，探出來 / 縮回去才跟得上鼠標
            bool inside = Host != null && Host.MouseOverHit;   // 只算露出來的那截（能點的區域），窗口其餘是透明的
            if (inside)
            {
                dockLeaveAt = null;
                if (dockHover) return;
                if (dockEnterAt == null) dockEnterAt = DateTime.UtcNow;   // 停一小會兒才探出來，路過不算
                else if ((DateTime.UtcNow - dockEnterAt.Value).TotalSeconds > 0.15) { dockEnterAt = null; dockHover = true; ApplyDock(); }
                return;
            }
            dockEnterAt = null;
            if (dockHover)
            {
                if (dockLeaveAt == null) dockLeaveAt = DateTime.UtcNow;
                else if ((DateTime.UtcNow - dockLeaveAt.Value).TotalSeconds > 0.3) { dockHover = false; dockLeaveAt = null; ApplyDock(); }
            }
        }
    }
}
