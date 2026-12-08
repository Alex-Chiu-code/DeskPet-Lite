using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Web.WebView2.WinForms;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 放桌寵網頁的窗口，網頁由系統（DWM）直接合成：普通窗口去掉重定向畫布（WS_EX_NOREDIRECTIONBITMAP）+ 普通 WebView2 子窗口，
    /// 透明的地方逐像素透出後面。以前用 WPF 透明窗口 + WebView2CompositionControl（把網頁畫面截下來貼進 WPF），
    /// 每開一個窗口初始化截圖通道時整個界面要停 0.3–0.45 秒（1.3.9-test.11、試驗 C 實測），集合時「卡一下出來一隻」。
    /// 試驗 C（tests/windows/HostSpike，11-03）：這樣開一隻不卡、一秒一隻開 6 只也不卡，透明、點擊、拖動都正常。
    /// 鼠標：分層窗口（WS_EX_LAYERED，整體不透明度 255）+ 按鼠標位置切 WS_EX_TRANSPARENT——鼠標在能點的那幾塊上才接，別處穿到後面的窗口。
    /// 網頁直接收鼠標，按 setPointerBridge(true) 把按下拖動、單擊、右鍵交給外殼（見 index.html），外殼照舊處理。
    /// 窗口位置、大小一律是物理像素
    /// </summary>
    sealed class DirectHost : Forms.Form
    {
        public WebView2 Web { get; private set; } = NewWeb();
        static WebView2 NewWeb() => new WebView2 { DefaultBackgroundColor = Color.Transparent, Dock = Forms.DockStyle.Fill };
        readonly DispatcherTimer passTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        List<Rectangle> hitRects = new List<Rectangle>();   // 能點的那幾塊，窗口內的物理像素
        byte alpha;

        /// <summary>置頂。不用 Form.TopMost：它調 SetWindowPos 時不帶 SWP_NOACTIVATE，會搶焦點</summary>
        public bool Topmost
        {
            get => topmost;
            set
            {
                topmost = value;
                if (IsHandleCreated) { if (value) Native.BringToTop(Handle); else Native.DropFromTop(Handle); }
            }
        }
        bool topmost;
        /// <summary>窗口收到的消息先給它看（主桌寵的全局快捷鍵 WM_HOTKEY）：返回 true = 處理掉了</summary>
        public Func<int, IntPtr, bool> MessageHook { get; set; }

        /// <summary>一直讓鼠標穿過（藏著、備著）：不管鼠標在哪都不接</summary>
        public bool ForcePassThrough { get; set; }
        /// <summary>鼠標現在在能點的那幾塊上（貼邊時判斷探不探出來）</summary>
        public bool MouseOverHit { get; private set; }

        public DirectHost(bool visible)
        {
            alpha = visible ? (byte)255 : (byte)0;
            Text = "DeskPet-Lite";
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = true;   // 不進工作列靠 WS_EX_TOOLWINDOW（見 CreateParams）；設 false 的話 WinForms 會掛一個隱形擁有者視窗
            StartPosition = Forms.FormStartPosition.Manual;
            AutoScaleMode = Forms.AutoScaleMode.None;   // 大小由外殼按畫布 × 人物大小 × 系統縮放算好，不讓 WinForms 再縮
            Bounds = new Rectangle(-10000, -10000, 260, 362);   // 先放屏幕外，拿到窗口句柄後按像素擺到該在的位置
            Controls.Add(Web);
            passTimer.Tick += (_, __) => UpdatePassThrough();
            passTimer.Start();
        }

        protected override bool ShowWithoutActivation => true;
        protected override Forms.CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                if (topmost) cp.ExStyle |= WS_EX_TOPMOST;
                // 不要 WinForms 的隱形擁有者視窗（ShowInTaskbar = false 時它自動掛一個）：有擁有者時，全屏前後她會被系統疊到擁有者下面，
                // 之後對她自己設置頂一律沒用，只能跟著擁有者，就一直躲在別的視窗後面（使用者 2026-12-08：最後互動的那隻全屏後不見）。
                // 所以 ShowInTaskbar 留 true，把它帶來的 WS_EX_APPWINDOW 拿掉，不進工作列、Alt+Tab 靠 WS_EX_TOOLWINDOW
                cp.ExStyle &= ~0x40000;   // WS_EX_APPWINDOW
                return cp;
            }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetLayeredWindowAttributes(Handle, 0, alpha, LWA_ALPHA);
        }
        protected override void OnPaintBackground(Forms.PaintEventArgs e) { }   // 沒有重定向畫布，畫了也看不見
        protected override void WndProc(ref Forms.Message m)
        {
            if (MessageHook != null && MessageHook(m.Msg, m.WParam)) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }

        /// <summary>瀏覽器進程掛了（網頁控件廢了）：換一個新的網頁控件，返回舊的（調用方 Dispose）</summary>
        public WebView2 ReplaceWeb()
        {
            var old = Web;
            Web = NewWeb();
            Controls.Remove(old);
            Controls.Add(Web);
            return old;
        }

        /// <summary>整個窗口的不透明度：藏起來、備著時 0（和以前 WPF 窗口的 Opacity 一樣用來「隱身」）</summary>
        public byte Alpha => alpha;
        public void SetVisible(bool on)
        {
            alpha = on ? (byte)255 : (byte)0;
            if (IsHandleCreated) SetLayeredWindowAttributes(Handle, 0, alpha, LWA_ALPHA);
        }

        public void SetHitRects(IEnumerable<Rectangle> rects) { hitRects = rects.ToList(); UpdatePassThrough(); }
        public void ClearHitRects() { hitRects = new List<Rectangle>(); MouseOverHit = false; }
        public int HitRectCount => hitRects.Count;

        /// <summary>按住左鍵時不改（拖動中，或在別的窗口上按著拖過來）</summary>
        void UpdatePassThrough()
        {
            if (!IsHandleCreated || IsDisposed) return;
            Native.GetWindowRect(Handle, out var wr);
            GetCursorPos(out var p);
            var local = new Point(p.X - wr.Left, p.Y - wr.Top);
            var over = !ForcePassThrough && hitRects.Any(r => r.Contains(local));
            MouseOverHit = over;
            if (!ForcePassThrough && (Forms.Control.MouseButtons & Forms.MouseButtons.Left) != 0) return;
            SetYield(YieldRule.Next(yielding, over, YieldRule.OnlyCtrl(vk => (GetAsyncKeyState(vk) & 0x8000) != 0)));
            if (yielding) over = false;   // 讓開著：鼠標穿過她
            var ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            var want = over ? ex & ~WS_EX_TRANSPARENT : ex | WS_EX_TRANSPARENT;
            if (want != ex) Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, want);
        }

        /// <summary>讓開著（見 YieldRule）：網頁變透明（setYield），窗口讓鼠標穿過</summary>
        bool yielding;
        void SetYield(bool on)
        {
            if (on == yielding) return;
            yielding = on;
            try { Web?.CoreWebView2?.ExecuteScriptAsync($"setYield({(on ? "true" : "false")})"); } catch { }
        }

        /// <summary>開始拖窗口（網頁報了 pointer: 'drag'）：交給系統的移動循環，鬆手才返回。拖動中 LocationChanged 照常來</summary>
        public void DragMove()
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
        }

        /// <summary>窗口所在屏幕的系統縮放（1 = 100%）</summary>
        public double DpiScale
        {
            get
            {
                if (!IsHandleCreated) return 1;
                try { var d = GetDpiForWindow(Handle); return d > 0 ? d / 96.0 : 1; } catch { return 1; }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) passTimer.Stop();
            base.Dispose(disposing);
        }

        const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
        const uint LWA_ALPHA = 2;
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    }
}
