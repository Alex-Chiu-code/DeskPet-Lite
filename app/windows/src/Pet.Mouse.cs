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
        // ---------------- 能點到的區域 ----------------
        string lastHitRects;
        async Task UpdateHitRects()
        {
            if (Host == null || !ready || (Forms.Control.MouseButtons & Forms.MouseButtons.Left) != 0) return;
            var json = await Eval("hitRects()");
            if (json == lastHitRects || json == "null") return;
            lastHitRects = json;
            if (!(Store.Json.DeserializeObject(Store.Json.Deserialize<string>(json)) is object[] list)) return;
            var zoom = (double)Host.Width / pageW;   // 網頁像素 → 窗口裡的物理像素（畫布可能因為文字大小比 260 寬）
            Host.SetHitRects(list.OfType<object[]>().Where(r => r.Length == 4).Select(r => new System.Drawing.Rectangle(
                (int)Math.Floor(Convert.ToDouble(r[0]) * zoom), (int)Math.Floor(Convert.ToDouble(r[1]) * zoom),
                (int)Math.Ceiling(Convert.ToDouble(r[2]) * zoom), (int)Math.Ceiling(Convert.ToDouble(r[3]) * zoom))));
        }

        // ---------------- 鼠標：單擊摸頭、拖動換位置、右鍵菜單（網頁交來，見 index.html 的 setPointerBridge） ----------------
        bool HandlePointer(Dictionary<string, object> m)
        {
            if (!(m.TryGetValue("pointer", out var pv) && pv is string pointer)) return false;
            CloseNotebook();   // 在她身上按下（拖、點、右鍵）：小本子先收起（同 macOS 點面板外面）
            // 拖窗口要進系統的移動循環（鬆手才返回）、菜單要等彈出：都排到網頁控件的回調返回之後
            if (pointer == "drag") { if (!RaceTrack.Locked(this)) ui.BeginInvoke(new Action(Drag)); }   // 賽跑中拖不動
            // 點的位置是網頁座標（CSS 像素）：網頁要知道是不是點在「新功能」卡片的按鈕上
            else if (pointer == "click") Js($"handleClick('pat', {Num(Convert.ToDouble(m["x"]))}, {Num(Convert.ToDouble(m["y"]))})");
            // 按住 Shift 右鍵才出現「開發者控制檯」（macOS 版是 ⌥）
            else if (pointer == "menu") { var shift = m.TryGetValue("shift", out var sv) && sv is bool b && b; ui.BeginInvoke(new Action(() => ShowMenu(shift))); }
            return true;
        }

        void Drag()
        {
            Toss.Stop(this);   // 還在滑的時候又被抓起來
            _ = MeasureToss();   // 放手時可能丟出去：先量看得見的範圍（拖的時候就量好了）
            Undock();
            // 甩：拖動時橫向來回反轉方向（記住這個方向上的最遠點，往回超過 18（按 100% 縮放算）算一次反轉），0.9 秒內兩次以上就算在甩（惹她生氣）
            var turn = 18 * Host.DpiScale;
            bool shook = false; double swingX = Host.Left, swingDir = 0; var swings = new List<DateTime>(); var lastShake = DateTime.MinValue;
            var trail = new List<(double t, double x, double y)>();   // 丟出去：記最近的移動，放手時算速度
            var grab = GrabOffset(hwnd);   // 位置按滑鼠算（系統放手時會推窗口，見 GrabOffset）
            EventHandler onMove = (_, __) =>
            {
                double x = Host.Left;
                var now = Toss.Now;
                var at = DraggedTo(grab);
                trail.Add((now, at.x, at.y));
                if (trail.Count > 64) trail.RemoveAll(p => now - p.t > TossPhysics.SampleWindow * 2);
                if (swingDir == 0) { if (Math.Abs(x - swingX) > turn) { swingDir = x > swingX ? 1 : -1; swingX = x; } }
                else if ((x - swingX) * swingDir > 0) swingX = x;
                else if ((swingX - x) * swingDir > turn)
                {
                    swingDir = -swingDir; swingX = x;
                    swings.Add(DateTime.UtcNow);
                    swings.RemoveAll(t => (DateTime.UtcNow - t).TotalSeconds > 0.9);
                    if (swings.Count >= 2 && (DateTime.UtcNow - lastShake).TotalSeconds > 0.3) { shook = true; lastShake = DateTime.UtcNow; Js("shaken()"); }
                }
            };
            Host.LocationChanged += onMove;
            dragging = true;
            try { Host.DragMove(); } catch { }
            dragging = false;
            Host.LocationChanged -= onMove;
            // 放手時夠快：丟出去（滑到停才存位置；丟出去不走「拖到邊貼邊」，撞到左右邊照「丟出去」的設定）
            UndoSystemNudge(hwnd, grab);
            var end = DraggedTo(grab);
            trail.Add((Toss.Now, end.x, end.y));
            var (vx, vy) = TossPhysics.ReleaseVelocity(trail, Toss.Now, TossPhysics.MaxSpeed * Host.DpiScale);
            if (Toss.Launch(this, vx, vy)) return;
            SavePosition();
            if (!shook) CheckDock();   // 甩她的時候鬆手不貼邊
            if (dock == null) SnapIntoScreen();   // 拖到螢幕外又沒貼邊：滑回來
        }

        void ShowMenu(bool shift)
        {
            Hitch.Mark("開右鍵選單");
            openMenu?.Close();
            var t0 = Hitch.Now;
            var menu = new Forms.ContextMenuStrip();
            FillMenu(menu, shift);
            Hitch.Took("做右鍵選單", t0);
            // 菜單靠「程序失去焦點」來關，可桌寵窗口從不拿焦點（WS_EX_NOACTIVATE），點別的程序它收不到，菜單一直掛著。
            // 開著時自己看：鼠標在菜單（含展開的子菜單）外面按下就關
            var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            watch.Tick += (_, ___) =>
            {
                if (Forms.Control.MouseButtons != Forms.MouseButtons.None && !MenuCovers(menu, Forms.Cursor.Position)) menu.Close();
            };
            menu.Opened += (_, ___) => watch.Start();
            Wander.Hold(this, true);   // 選單開著：她待在原地
            menu.Closed += (_, ___) =>
            {
                watch.Stop();
                Wander.Hold(this, false);
                if (openMenu == menu) openMenu = null;
                ui.BeginInvoke(new Action(menu.Dispose));
            };
            openMenu = menu;
            var t1 = Hitch.Now;
            menu.Show(Forms.Cursor.Position);
            Hitch.Took("顯示右鍵選單", t1);
        }

        /// <summary>開著的右鍵菜單：藏起來（全屏、快捷鍵）時一起關掉，不然桌寵藏了、菜單還單獨掛在屏幕上</summary>
        Forms.ContextMenuStrip openMenu;

        static bool MenuCovers(Forms.ToolStripDropDown d, System.Drawing.Point p) =>
            d.Visible && (d.Bounds.Contains(p) || d.Items.OfType<Forms.ToolStripDropDownItem>().Any(i => i.HasDropDownItems && MenuCovers(i.DropDown, p)));
    }
}
