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
        // ---------------- 顯示層級 ----------------
        // always：始終在最上層；ai：前臺是 AI 應用、AI 等你回答、剛乾完活時在最上層，其他時候是普通窗口（會被擋住）；
        // normal：普通窗口。另外全屏程序（視頻 / 遊戲 / 演示）在前臺時整個隱藏
        static string LayerMode => Store.Settings.TryGetValue("layer", out var v) && v is string s && (s == "ai" || s == "normal") ? s : "always";
        static bool HideFullscreen => !(Store.Settings.TryGetValue("hideFullscreen", out var v) && v is bool b && !b);
        readonly Dictionary<string, (string pose, DateTime at)> lastPose = new Dictionary<string, (string, DateTime)>();
        bool frontIsAI, frontIsShell, hiddenForFullscreen, fullscreenFront;

        bool AIActive()
        {
            if (frontIsAI) return true;
            var now = DateTime.UtcNow;
            // 等你回答：一直等到你回答（最長 10 分鐘）；剛乾完活：浮上來一會兒。
            // AI 在後臺幹活時不浮上來：選這個模式的人就是嫌擋路，幹活時往往正是你切去忙別的
            return lastPose.Values.Any(p => p.pose == "asking" ? (now - p.at).TotalMinutes < 10
                : (now - p.at).TotalSeconds < 8 && (p.pose == "happy" || p.pose == "proud"));
        }

        // ---- 藏起來 / 露出來 ----
        // 不 Hide() / Show()：以前的 WPF 透明窗口反覆藏和放有概率讓渲染線程掛掉（1.3.2 用戶反饋，0x88980406），
        // 一直用「隱身」：窗口一直開著，不透明度 0、鼠標穿透、取消置頂（不壓在全屏遊戲 / 視頻上面），網頁動畫暫停
        bool concealed;
        void SetConcealed(bool c)
        {
            if (Host == null || concealed == c) return;
            concealed = c;
            Host.ForcePassThrough = c;   // 藏著時鼠標穿過整個窗口
            if (c) { openMenu?.Close(); Host.SetVisible(false); if (hwnd != IntPtr.Zero) Native.DropFromTop(hwnd); }
            else Raise();   // 總管自己永遠看不見（Pet.Away.cs），出來的是夥伴們
            UpdatePageHidden();
            SyncCompanionWindows();   // 多桌寵：額外那幾只一起藏 / 一起出來
            Gears.Sync();             // 遊樂器材也一起
        }

        /// 置頂（層級要求置頂、又沒在隱身時）
        void Raise()
        {
            foreach (var c in AllCompanions) c.Raise();   // 多桌寵：額外那幾只也回到最上層
        }
        void UpdatePageHidden()
        {
            Js($"setPageHidden({(concealed || sessionLocked ? "true" : "false")})");   // 總管：大家藏起來時友誼、聊天先停
            foreach (var c in AllCompanions) c.UpdatePageHidden();
        }

        /// <summary>多桌寵：額外那幾只的層級、隱藏跟著主桌寵，每次對完層級（每 0.3 秒一次）同步一遍；沒有額外窗口時什麼都不做</summary>
        void ApplyLayer()
        {
            ApplyMainLayer();
            SyncCompanionWindows();
            Gears.Restack();   // 遊樂器材跟著桌寵的層級、站在她們後面
            Balconies.Restack();   // 陽台也在她們後面
            RaceTrack.Restack();   // 賽跑中：前面的跑道疊在上面
        }

        void ApplyMainLayer()
        {
            if (Host == null || hwnd == IntPtr.Zero) return;
            if (userHidden) return;   // 你用快捷鍵藏起來了：什麼都別把她翻出來
            // 全屏時隱藏；全屏的是 AI 程序（對照表裡有的，專心和 AI 幹活）照常顯示，和 macOS 一致
            var fullscreen = companions.Values.Any(c => c.IsOpen && Native.InFullscreen(c.Hwnd));
            var hide = HideFullscreen && !fullscreenOverride && !frontIsAI && fullscreen;   // 有一隻站在全屏的那塊螢幕上：大家一起藏（打遊戲時省資源）
            if (hide != hiddenForFullscreen)
            {
                hiddenForFullscreen = hide;
                Store.Log(hide ? $"全屏中，先藏起來（前臺 {Native.ForegroundExe()}）" : "退出全屏，出來了");
                SetConcealed(hide);
            }
            // 全屏開始、結束時沒藏（設定不藏、你叫她們出來、全屏的是 AI 程式）：重新置頂一次。
            // 開始時從工作列下面拿出來浮到全屏程式上，結束時再塞回工作列下面（Native.TuckUnderTaskbar）
            if (fullscreen != fullscreenFront) { fullscreenFront = fullscreen; if (!concealed && Host.Topmost) Raise(); }
            var top = ZOrderRule.Top(LayerMode, LayerMode == "ai" && AIActive(), frontIsShell);   // 「跟著 AI」時前臺是桌面也置頂（見 ZOrderRule.Top）
            if (Host.Topmost == top || surfacing) return;
            // 原本被別的窗口擋著、要浮上來：先藏起來，換完層級再淡入（沒被擋住就直接換，免得閃一下）
            if (top && !hiddenForFullscreen && companions.Values.Any(c => c.IsOpen && Native.Covered(c.Hwnd))) { _ = Surface(); return; }
            Host.Topmost = top;
            if (top) Raise();
        }

        bool surfacing;
        async Task Surface()
        {
            surfacing = true;
            try
            {
                var open = companions.Values.Where(c => c.IsOpen).ToList();
                await Task.WhenAll(open.Select(c => c.Eval("sink()")));   // 畫面上的她們先淡出
                await Task.Delay(50);
                Host.Topmost = true;
                SyncCompanionWindows();   // 她們跟著置頂
                Raise();
            }
            finally
            {
                surfacing = false;
                CompanionsJs("surface()");
            }
        }
    }
}
