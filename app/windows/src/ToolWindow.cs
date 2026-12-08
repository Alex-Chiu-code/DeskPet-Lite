using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CrossPet
{
    /// <summary>
    /// 「工具」類的小視窗（右鍵「工具 ▸」：音樂台、待辦……，使用者 2026-12-09）共用的外框：
    /// 沒有 Windows 標題列（頁面自己畫「－」「✕」，按住頁面上方拖著走），可以縮到工作列，記住位置。
    /// 頁面用 chrome.webview.postMessage 發 { cmd: 'drag' | 'resize', edge | 'min' | 'close' | 'height', h, min }，其他 cmd 交給 onMessage。
    /// 新的工具視窗：建一個 ToolWindow、給頁面名字和自己的 onMessage 就好，外框、拖動、記位置都不用重寫。
    /// </summary>
    sealed class ToolWindow
    {
        readonly Window window;
        readonly WebView2 web;
        readonly string key;   // 設定裡記位置用的名字（toolPos-<key>）
        bool ready;
        readonly List<string> pending = new List<string>();
        public event Action Closed;

        /// <param name="key">記位置用的名字，例如 music</param>
        /// <param name="page">app/web 底下的頁面，例如 music.html</param>
        /// <param name="width">頁面寬（CSS px，會乘上 UiZoom）</param>
        /// <param name="height">頁面高（CSS px）</param>
        /// <param name="onMessage">頁面發來、外框不認得的命令</param>
        /// <param name="onReady">頁面載好了（可以推第一份資料）</param>
        /// <param name="onCore">CoreWebView2 建好、還沒載頁面時（例如加自己的虛擬域名）</param>
        public ToolWindow(CoreWebView2Environment env, string key, string page, string title, double width, double height, double minHeight,
                          Action<Dictionary<string, object>> onMessage, Action onReady = null, Action<CoreWebView2> onCore = null,
                          double minWidth = 0, double maxWidth = 0)
        {
            // minWidth / maxWidth（CSS px）：給了就能拉寬拉窄（頁面自己縮放內容、用 height 告訴這裡要多高）；沒給就固定寬
            this.key = key;
            web = new WebView2 { ZoomFactor = WindowSize.UiZoom };
            window = new Window
            {
                Title = Lang.T(title), Content = web, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.CanResize, ShowInTaskbar = true,
                Width = width * WindowSize.UiZoom, Height = WindowSize.FitHeight(height * WindowSize.UiZoom),
                MinWidth = (minWidth > 0 ? minWidth : width) * WindowSize.UiZoom, MaxWidth = (maxWidth > 0 ? maxWidth : width) * WindowSize.UiZoom,
                MinHeight = minHeight * WindowSize.UiZoom,
            };
            // 沒有標題列、但邊緣還拉得動（只有高度會變，寬度固定）
            WindowChrome.SetWindowChrome(window, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
            RestorePosition();
            window.Closed += (_, __) => { SavePosition(); Closed?.Invoke(); };
            window.LocationChanged += (_, __) => { if (window.WindowState == WindowState.Normal) SavePositionSoon(); };
            window.Loaded += async (_, __) =>
            {
                await web.EnsureCoreWebView2Async(env);
                Pet.Map(web.CoreWebView2);
                onCore?.Invoke(web.CoreWebView2);
                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                web.CoreWebView2.NavigationCompleted += (_, e) =>
                {
                    ready = true;
                    foreach (var js in pending) _ = web.CoreWebView2.ExecuteScriptAsync(js);
                    pending.Clear();
                    onReady?.Invoke();
                };
                web.CoreWebView2.WebMessageReceived += (_, e) =>
                {
                    if (!(Store.Json.DeserializeObject(e.WebMessageAsJson) is Dictionary<string, object> m)) return;
                    try { if (!Frame(m)) onMessage?.Invoke(m); } catch (Exception ex) { Store.Log($"{key} 視窗出錯: " + ex); }
                };
                web.CoreWebView2.Navigate(Store.PageUrl(page));
            };
        }

        public bool Visible => window.IsVisible;
        public IntPtr Hwnd => new WindowInteropHelper(window).Handle;
        public void Show() { window.Show(); if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate(); }
        public void Close() => window.Close();
        public bool Topmost { get => window.Topmost; set => window.Topmost = value; }

        /// <summary>在頁面裡跑一段 JS（頁面還沒載好就先排著）</summary>
        public void Run(string js)
        {
            if (ready && web.CoreWebView2 != null) _ = web.CoreWebView2.ExecuteScriptAsync(js);
            else pending.Add(js);
        }

        /// <summary>外框自己處理的命令；返回 false = 交給工具自己</summary>
        bool Frame(Dictionary<string, object> m)
        {
            switch (m.TryGetValue("cmd", out var c) ? c as string : null)
            {
                case "drag":
                    // 和桌寵視窗一樣：放開滑鼠捕捉、假裝按在標題列上，讓 Windows 自己拖（不會跟丟）
                    ReleaseCapture();
                    SendMessage(Hwnd, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
                    return true;
                case "resize":
                    // 網頁蓋滿整個視窗，Windows 摸不到邊框：頁面上的拉把／左右邊按下時發 resize，這裡假裝按在那條邊上，讓 Windows 自己拉
                    if (window.MinWidth >= window.MaxWidth) return true;
                    var edge = m.TryGetValue("edge", out var ev) ? ev as string : "";
                    var ht = edge == "left" ? 10 : edge == "right" ? 11 : edge == "bottomleft" ? 16 : 17;   // HTLEFT / HTRIGHT / HTBOTTOMLEFT / HTBOTTOMRIGHT
                    ReleaseCapture();
                    SendMessage(Hwnd, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)ht, IntPtr.Zero);
                    return true;
                case "min": window.WindowState = WindowState.Minimized; return true;
                case "close": window.Close(); return true;
                case "height":
                    // 頁面切換大小（例如音樂台的小型／正常）：h 是 CSS px
                    if (m.TryGetValue("h", out var hv))
                    {
                        var h = Convert.ToDouble(hv) * WindowSize.UiZoom;
                        var min = m.TryGetValue("min", out var mv) ? Convert.ToDouble(mv) * WindowSize.UiZoom : h;
                        SetHeight(h, min);
                    }
                    return true;
            }
            return false;
        }

        // 往下長高時超出螢幕底：整個往上挪（記著挪了多少），縮回去時再挪回來
        double shifted;
        void SetHeight(double h, double min)
        {
            var wa = WorkArea();
            h = Math.Min(h, wa.Height);
            window.MinHeight = Math.Min(min, h);
            var top = window.Top;
            if (shifted > 0 && h < window.Height) { var back = Math.Min(shifted, window.Height - h); top += back; shifted -= back; }
            if (top + h > wa.Bottom) { var up = Math.Min(top + h - wa.Bottom, Math.Max(0, top - wa.Top)); top -= up; shifted += up; }
            if (Math.Abs(top - window.Top) > .5) window.Top = top;
            if (Math.Abs(h - window.Height) > .5) window.Height = h;
        }
        Rect WorkArea()
        {
            try
            {
                var wa = System.Windows.Forms.Screen.FromHandle(Hwnd).WorkingArea;
                var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
                return new Rect(wa.Left / dpi.DpiScaleX, wa.Top / dpi.DpiScaleY, wa.Width / dpi.DpiScaleX, wa.Height / dpi.DpiScaleY);
            }
            catch { return SystemParameters.WorkArea; }
        }

        // ---- 記位置（設定 toolPos-<key> = [left, top]）：下次打開在同一個地方，跑出螢幕外就放回中間 ----
        System.Windows.Threading.DispatcherTimer saveTimer;
        void SavePositionSoon()
        {
            if (saveTimer == null)
            {
                saveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                saveTimer.Tick += (_, __) => { saveTimer.Stop(); SavePosition(); };
            }
            saveTimer.Stop(); saveTimer.Start();
        }
        void SavePosition()
        {
            if (window.WindowState != WindowState.Normal || double.IsNaN(window.Left)) return;
            Store.Settings["toolPos-" + key] = new object[] { Math.Round(window.Left), Math.Round(window.Top + shifted), Math.Round(window.Width) };
            Store.SaveSettings();
        }
        void RestorePosition()
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (!(Store.Settings.TryGetValue("toolPos-" + key, out var v) && v is object[] a && a.Length >= 2)) return;
            try
            {
                double x = Convert.ToDouble(a[0]), y = Convert.ToDouble(a[1]);
                var virt = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                if (!virt.Contains(new Point(x + 40, y + 20))) return;   // 那塊螢幕拔掉了：放中間
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = x; window.Top = y;
                if (a.Length >= 3) window.Width = Math.Max(window.MinWidth, Math.Min(window.MaxWidth, Convert.ToDouble(a[2])));
            }
            catch { }
        }

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
