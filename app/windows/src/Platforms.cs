using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 站在視窗上面（DeskPet-Lite，設計第 6 項；只在活潑模式、有重力時）。
    /// - 哪些視窗能站：一般的程式視窗。最大化、全螢幕、很小的、彈出的（對話框、工具視窗、沒標題的）、自己的、系統殼（桌面、工作列）不算
    /// - 頂邊被別的視窗蓋住的那幾段不能站（往下掉時才不會落在看不見的視窗上）；已經站上去之後被蓋住，她留在原地
    /// - 站上去以後：視窗移動她跟著動；視窗關掉、縮小、最大化、藏起來，或她走出頂邊，就掉下來
    /// 找視窗（Scan）最多 0.25 秒一次、只有活潑＋重力時才做；跟著視窗動的計時器只有在有人站在視窗上時才開（打遊戲時不吃資源）。
    /// 物理（落在頂邊、自己跳上去）在 TossPhysics，這裡只管視窗。
    /// 疊高高（使用者 2026-12-09 選的 AIC 功能 5）：別隻的頭頂也算一塊能站的「頂邊」。把她丟到別隻頭上就站上去，可以一直往上疊
    /// （只能站在最上面那隻頭上）；下面那隻走動、被拖、被丟，上面的跟著動（跟站在視窗上一樣）。
    /// 誰在最上面、誰被踩著（SyncStacks）告訴網頁 setStack：最上面的開心、過一陣自己跳下來；被踩的苦著臉、只有最底下的會慢慢走。
    /// 自己跳上去（ClimbLedges）不算頭頂：只有你丟上去、或剛好掉在頭上才會疊。
    /// </summary>
    static class Platforms
    {
        const double MinW = 300, MinH = 200;   // 視窗至少這麼大才能站（DIP）
        const double MinLedge = 60;            // 頂邊露出來的一段至少這麼寬（DIP）
        const double TopMargin = 40;           // 頂邊離螢幕工作區頂端至少這麼遠（DIP），太高站上去頭會出螢幕

        struct Plate { public IntPtr Hwnd; public TossPhysics.Ledge Ledge; }
        static List<Plate> plates = new List<Plate>();
        static List<TossPhysics.Ledge> ledges = new List<TossPhysics.Ledge>();
        static double scannedAt = -1;
        static readonly HashSet<IntPtr> heads = new HashSet<IntPtr>();   // 這一輪找到的頭頂是哪幾隻的（視窗）
        const double HeadInset = 0.24, HeadSink = 0.07;   // 頭頂能站的那段：左右各扣身體寬的幾成；腳往下踩進頭髮幾成身高（看起來是站在頭上，不是浮著）

        /// <summary>現在能站的頂邊（實體像素）：有重力時是視窗頂邊＋陽台；沒重力時只有陽台</summary>
        public static IList<TossPhysics.Ledge> Ledges { get { Scan(); return ledges; } }

        /// <summary>重新找一次能站的視窗（0.25 秒內找過就用上次的；force 不管）</summary>
        public static void Scan(bool force = false)
        {
            var now = Toss.Now;
            if (!force && scannedAt >= 0 && now - scannedAt < 0.25) return;
            scannedAt = now;
            var found = new List<Plate>();
            if (Modes.Gravity)
            {
                try { found = Find(Native.FullscreenBounds()); } catch (Exception e) { Store.Log("找視窗失敗: " + e.Message); }
            }
            foreach (var (h, l) in Balconies.Plates()) found.Add(new Plate { Hwnd = h, Ledge = l });   // 陽台（Balcony.cs）：自己的視窗，但能站
            heads.Clear();
            if (Modes.Gravity)
                foreach (var b in Toss.Bodies)
                {
                    // 疊高高：頭頂（中間那段，腳踩下去一點點）。在動的、頭上已經有人的、還沒量到人物範圍的不算
                    if (!b.TossReady || Toss.IsMoving(b) || b.TossInsets == null || Carrying(b) || !Toss.TryRead(b, out var m)) continue;
                    double w = m.Right - m.Left, hgt = m.Bottom - m.Top;
                    if (w <= 0 || hgt <= 0) continue;
                    found.Add(new Plate { Hwnd = b.TossHandle, Ledge = new TossPhysics.Ledge(m.Left + w * HeadInset, m.Right - w * HeadInset, m.Top + hgt * HeadSink) });
                    heads.Add(b.TossHandle);
                }
            plates = found;
            ledges = found.Select(p => p.Ledge).ToList();
        }

        /// <summary>fullscreen：有程式全螢幕（遊戲、影片）的那塊螢幕，上面的視窗都不能站（另一塊螢幕照常）</summary>
        static List<Plate> Find(System.Drawing.Rectangle? fullscreen)
        {
            var result = new List<Plate>();
            var above = new List<Native.RECT>();   // Z 序在它上面、看得見的視窗（扣掉被蓋住的頂邊用）
            var works = Forms.Screen.AllScreens.Select(s => s.WorkingArea).ToList();
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.Minimized(h) || Native.Cloaked(h) || Native.Mine(h)) return true;
                if (!Native.Frame(h, out var f) || f.Right - f.Left <= 0 || f.Bottom - f.Top <= 0) return true;
                if (Standable(h, f) && !(fullscreen is System.Drawing.Rectangle fs && fs.Contains((f.Left + f.Right) / 2, (f.Top + f.Bottom) / 2)))
                {
                    var y = f.Top;
                    var dpi = Native.MonitorScale(System.Drawing.Rectangle.FromLTRB(f.Left, f.Top, f.Right, f.Bottom));
                    var work = works.FirstOrDefault(w => w.Contains((f.Left + f.Right) / 2, y));
                    if (!work.IsEmpty && y >= work.Top + TopMargin * dpi)
                    {
                        var covers = above.Where(r => r.Top <= y && r.Bottom > y).Select(r => ((double)r.Left, (double)r.Right));
                        foreach (var (l, r) in TossPhysics.VisibleSegments(Math.Max(f.Left, work.Left), Math.Min(f.Right, work.Right), covers))
                            if (r - l >= MinLedge * dpi) result.Add(new Plate { Hwnd = h, Ledge = new TossPhysics.Ledge(l, r, y) });
                    }
                }
                if (Covers(h)) above.Add(f);
                return true;
            }, IntPtr.Zero);
            return result;
        }

        /// <summary>一般的程式視窗：沒有擁有者（不是對話框、彈出的）、不是工具視窗、有標題、有標題列或可拖的邊框、
        /// 沒最大化、夠大、沒蓋滿整塊螢幕、不是桌面和工作列</summary>
        static bool Standable(IntPtr h, Native.RECT f)
        {
            if (Native.Maximized(h) || Native.HasOwner(h) || !Native.HasTitle(h)) return false;
            var ex = Native.GetWindowLong(h, -20);      // GWL_EXSTYLE
            if ((ex & 0x80) != 0 || (ex & 0x08000000) != 0) return false;   // WS_EX_TOOLWINDOW、WS_EX_NOACTIVATE
            var style = Native.GetWindowLong(h, -16);   // GWL_STYLE
            if ((style & 0x00C00000) != 0x00C00000 && (style & 0x00040000) == 0) return false;   // 沒有 WS_CAPTION 也沒有 WS_THICKFRAME：彈出的
            if (ZOrderRule.IsShell(Native.ClassOf(h))) return false;
            var bounds = System.Drawing.Rectangle.FromLTRB(f.Left, f.Top, f.Right, f.Bottom);
            var dpi = Native.MonitorScale(bounds);
            if (f.Right - f.Left < MinW * dpi || f.Bottom - f.Top < MinH * dpi) return false;
            var screen = Forms.Screen.FromRectangle(bounds).Bounds;
            return !(f.Left <= screen.Left && f.Top <= screen.Top && f.Right >= screen.Right && f.Bottom >= screen.Bottom);   // 全螢幕
        }

        /// <summary>這個視窗算不算蓋住下面的頂邊：透明的疊加層（顯示卡、錄影軟體蓋滿整個螢幕的那種）、工具視窗、桌面和工作列不算</summary>
        static bool Covers(IntPtr h)
        {
            var ex = Native.GetWindowLong(h, -20);
            if ((ex & 0x20) != 0 || (ex & 0x80) != 0 || (ex & 0x08000000) != 0) return false;   // WS_EX_TRANSPARENT、TOOLWINDOW、NOACTIVATE
            return !ZOrderRule.IsShell(Native.ClassOf(h));
        }

        // ---------------- 站在上面 ----------------

        // 站在哪個視窗上、那個視窗上次的位置、她的視窗頂比那個視窗頂高多少（看得見的人物範圍每秒重量一次會差幾個像素，所以比視窗位置不比腳底）
        static readonly Dictionary<ITossBody, (IntPtr hwnd, Native.RECT frame, double offY)> rides = new Dictionary<ITossBody, (IntPtr, Native.RECT, double)>();
        static readonly HashSet<ITossBody> unsaved = new HashSet<ITossBody>();   // 跟著視窗動過、還沒存位置的（視窗停了才存，不是每一格都寫設定檔）
        static DispatcherTimer timer;

        public static bool IsRiding(ITossBody b) => rides.ContainsKey(b);
        /// <summary>站在陽台上（不亂走、不去玩）</summary>
        public static bool OnBalcony(ITossBody b) => rides.TryGetValue(b, out var r) && Balconies.Is(r.hwnd);
        /// <summary>站在哪個視窗上（沒有 = Zero）</summary>
        public static IntPtr RidingOn(ITossBody b) => rides.TryGetValue(b, out var r) ? r.hwnd : IntPtr.Zero;
        /// <summary>自己跳上去用的頂邊：不含陽台（陽台要你放她上去，她自己上去就下不來了）</summary>
        public static IList<TossPhysics.Ledge> ClimbLedges { get { Scan(); return plates.Where(p => !Balconies.Is(p.Hwnd) && !heads.Contains(p.Hwnd)).Select(p => p.Ledge).ToList(); } }
        /// <summary>被抓起來、被丟、被推、跳起來：先下來（落地時物理會再判一次站在哪）</summary>
        public static void Leave(ITossBody b) { if (rides.Remove(b)) SyncStacks(); }

        // ---------------- 疊高高 ----------------
        static ITossBody BodyOf(IntPtr h) => Toss.Bodies.FirstOrDefault(x => x.TossHandle == h);
        /// <summary>有人站在她頭上</summary>
        public static bool Carrying(ITossBody b) => rides.Values.Any(r => r.hwnd == b.TossHandle);
        /// <summary>a 站在 b 頭上、或 b 站在 a 頭上（疊在一起的上下兩隻：走路讓位時不算擠）</summary>
        public static bool Stacked(ITossBody a, ITossBody b) =>
            (rides.TryGetValue(a, out var ra) && ra.hwnd == b.TossHandle) || (rides.TryGetValue(b, out var rb) && rb.hwnd == a.TossHandle);
        /// <summary>她站在別隻頭上</summary>
        public static bool OnPet(ITossBody b) => rides.TryGetValue(b, out var r) && BodyOf(r.hwnd) != null;
        static readonly Dictionary<ITossBody, string> roles = new Dictionary<ITossBody, string>();
        static readonly Dictionary<ITossBody, double> rideAt = new Dictionary<ITossBody, double>();   // 上一格的時間（算下面那隻移動多快）
        const double ToppleSpeed = 1500;   // 下面那隻移動超過這麼快（DIP/秒）上面的就散掉；慢慢拖、走路、普通的跳都不會
        static readonly Random rnd = new Random();
        /// <summary>下面那隻這一格動了 (dx, dy)：太快就讓 b 照那個速度的一部分飛出去。回傳 true = 散掉了</summary>
        static bool Topple(ITossBody b, ITossBody carrier, int dx, int dy)
        {
            var now = Toss.Now;
            var had = rideAt.TryGetValue(b, out var t0);
            rideAt[b] = now;
            var dt = now - t0;
            if (!had || dt <= 0.005 || dt > 0.2 || (dx == 0 && dy == 0)) return false;
            var dpi = carrier.TossDpi;
            double vx = dx / dt, vy = dy / dt;
            if (Math.Sqrt(vx * vx + vy * vy) < ToppleSpeed * dpi) return false;
            rides.Remove(b); rideAt.Remove(b); unsaved.Remove(b);
            var fx = Math.Max(-1400 * dpi, Math.Min(1400 * dpi, vx * 0.7 + (rnd.NextDouble() * 2 - 1) * 200 * dpi));
            var fy = Math.Min(-300 * dpi, vy * 0.5 - (240 + rnd.NextDouble() * 300) * dpi);
            if (Toss.Nudge(b, fx, fy)) b.TossJs("toppled()");
            else Toss.Settle(b);
            return true;
        }
        /// <summary>重新算每一隻在疊高高裡的位置，變了的告訴網頁：top 最上面／mid 中間被踩著／bottom 最底下被踩著／null 沒在疊</summary>
        static void SyncStacks()
        {
            foreach (var b in Toss.Bodies.ToList())
            {
                bool up = OnPet(b), under = Carrying(b);
                var role = under ? (up ? "mid" : "bottom") : up ? "top" : null;
                roles.TryGetValue(b, out var was);
                if (role == was) continue;
                if (role == null) roles.Remove(b); else roles[b] = role;
                b.TossJs($"setStack({(role == null ? "null" : "'" + role + "'")})");
            }
            foreach (var gone in roles.Keys.Where(k => !Toss.Bodies.Contains(k)).ToList()) roles.Remove(gone);
        }

        /// <summary>停下來了：腳下是哪個視窗的頂邊就站上去，之後跟著它動。回傳 true = 站在視窗上</summary>
        public static bool TryRide(ITossBody b)
        {
            if (!Toss.TryRead(b, out var m)) { rides.Remove(b); return false; }
            Scan(true);
            var i = TossPhysics.OnLedge(m, ledges);
            if (i < 0 && !Modes.Gravity)
            {
                // 沒重力：放在陽台附近（腳在站的線上下一點、身體中線在陽台上）就站上去
                var cx = (m.Left + m.Right) / 2;
                var dpi = b.TossDpi;
                for (int j = 0; j < plates.Count && i < 0; j++)
                {
                    var l = plates[j].Ledge;
                    if (cx >= l.L && cx <= l.R && m.Bottom > l.Y - 40 * dpi && m.Bottom < l.Y + 30 * dpi)
                    {
                        Native.MoveTo(b.TossHandle, (int)Math.Round(m.X), (int)Math.Round(m.Y + l.Y - m.Bottom));
                        if (Toss.TryRead(b, out m)) i = j;
                    }
                }
            }
            if (i < 0 || (!Modes.Gravity && !Balconies.Is(plates[i].Hwnd))) { rides.Remove(b); return false; }
            var h = plates[i].Hwnd;
            if (!Native.Frame(h, out var f)) { rides.Remove(b); return false; }
            rides[b] = (h, f, m.Y - f.Top); rideAt.Remove(b);
            if (BodyOf(h) != null) { Native.PlaceBelow(h, b.TossHandle); SyncStacks(); }   // 疊上去了：站在上面的畫在前面（腳踩在頭前面）
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(20) };
                timer.Tick += (_, __) => Tick();
            }
            if (!timer.IsEnabled) timer.Start();
            return true;
        }

        static void Tick()
        {
            foreach (var b in rides.Keys.ToList())
            {
                var (h, old, offY) = rides[b];
                if ((!Modes.Gravity && !Balconies.Is(h)) || !b.TossReady || Toss.IsMoving(b)) { rides.Remove(b); continue; }
                // 視窗關掉、縮小、最大化、藏起來：掉下來
                if (!Native.IsWindow(h) || !Native.IsWindowVisible(h) || Native.Minimized(h) || Native.Maximized(h) || Native.Cloaked(h)
                    || !Native.Frame(h, out var f)) { Drop(b); continue; }
                // 疊在別隻頭上：下面那隻不見了、藏起來、貼邊了，就掉下來
                var carrier = BodyOf(h);
                if (carrier != null && !carrier.TossReady) { Drop(b); continue; }
                if (!Toss.TryRead(b, out var m)) { rides.Remove(b); continue; }
                // 她被別的東西挪走了（拖、回到右下角）：不算站在上面了，有重力的話 Settle 會讓她掉
                if (Math.Abs(m.Y - old.Top - offY) > 3) { rides.Remove(b); continue; }
                int dx = f.Left - old.Left, dy = f.Top - old.Top;
                // 疊高高：下面那隻被甩、被丟、被滾輪打飛得太快（使用者 2026-12-09：甩太大力會散掉）→ 從頭上飛出去
                if (carrier != null && Topple(b, carrier, dx, dy)) continue;
                if (dx != 0 || dy != 0)
                {
                    // 跟著動會跑出螢幕（視窗拖到頂、拖出邊）：不跟了，她留在原地，之後照重力掉下來（使用者 2026-12-08）
                    var moved = m; moved.X += dx; moved.Y += dy;
                    if (!OnScreen(moved)) { rides.Remove(b); unsaved.Remove(b); continue; }
                    m.X += dx; m.Y += dy;
                    Native.MoveTo(b.TossHandle, (int)Math.Round(m.X), (int)Math.Round(m.Y));
                }
                rides[b] = (h, f, offY);
                // 走出頂邊（中線離開視窗）：掉下來
                var cx = (m.Left + m.Right) / 2;
                if (cx < f.Left || cx > f.Right) { Drop(b); continue; }
                if (dx != 0 || dy != 0) unsaved.Add(b);
                else if (unsaved.Remove(b)) b.TossStopped();   // 視窗停了：存位置
            }
            foreach (var b in unsaved.Where(x => !rides.ContainsKey(x)).ToList()) unsaved.Remove(b);
            SyncStacks();
            if (rides.Count == 0) timer.Stop();
        }

        /// <summary>看得見的人物整隻在某一塊螢幕的工作區裡</summary>
        static bool OnScreen(TossPhysics.Mover m) =>
            Forms.Screen.AllScreens.Any(sc => { var w = sc.WorkingArea; return m.Left >= w.Left - 1 && m.Right <= w.Right + 1 && m.Top >= w.Top - 1 && m.Bottom <= w.Bottom + 1; });

        static void Drop(ITossBody b)
        {
            rides.Remove(b);
            Wander.Cancel(b);
            Scan(true);   // 那個視窗已經不能站了：重新找，Settle 才不會以為她還站著
            Toss.Settle(b);
        }
    }
}
