using System;
using System.Collections.Generic;

namespace CrossPet
{
    /// <summary>
    /// 丟出去（DeskPet-Lite）的純計算：放手速度、摩擦力減速、撞牆、互撞。不碰視窗和介面，LogicTests 直接測。
    /// 設計見 docs/superpowers/specs/2026-12-07-toss-design.md。座標、速度都是實體像素（速度：像素/秒）；
    /// 手感常數用 DIP（100% 縮放的像素）寫，用的時候乘上螢幕縮放。
    /// </summary>
    static class TossPhysics
    {
        // ---- 手感常數（使用者試手感後調這裡） ----
        public const double SampleWindow = 0.12;   // 放手速度只看最後這麼多秒
        public const double MinThrow = 300;        // 低於這個速度（DIP/秒）不算丟，放手就停
        public const double MaxSpeed = 4000;       // 速度上限（DIP/秒）
        public const double HardThrow = 2800;      // 這麼快算用力丟：閒著時會暈
        public const double WallBounce = 0.6;      // 撞牆後保留的速度比例
        public const double BodyBounce = 0.7;      // 互撞的恢復係數（1 = 完全彈性）
        public const double MaxLean = 14;          // 最大傾斜角度（度）
        public const double MaxStep = 1 / 120.0;   // 每一小步最多推進幾秒（太大的一步拆開算，快速撞牆才不會穿過去）
        // ---- 重力（活潑模式預設開；設計見 docs/superpowers/specs/lite-modes-design.md） ----
        public const double Gravity = 3000;        // 重力加速度（DIP/秒²）：從螢幕中間掉到工作列約 0.5 秒
        public const double FloorBounce = 0.3;     // 落地反彈保留的垂直速度比例
        public const double SettleSpeed = 250;     // 落地後垂直速度低於這個（DIP/秒）就站穩，不再彈
        // ---- 站在視窗上面（活潑模式＋重力；設計第 6 項） ----
        public const double ClimbMin = 30;         // 自己跳上去：視窗頂邊至少比腳高這麼多（DIP）
        public const double ClimbMax = 420;        // 最多跳這麼高（DIP）
        public const double ClimbReach = 700;      // 左右最遠跳這麼遠（DIP）
        public const double ClimbClear = 50;       // 跳到比頂邊再高這麼多，落下來站上去（DIP）

        /// <summary>地面材質 → 減速度（DIP/秒²）。認不得的值當木地板</summary>
        public static double Friction(string floor)
        {
            switch (floor)
            {
                case "ice": return 900;
                case "carpet": return 6500;
                default: return 2800;   // wood
            }
        }

        public struct Rect
        {
            public double L, T, R, B;
            public Rect(double l, double t, double r, double b) { L = l; T = t; R = r; B = b; }
            public bool Contains(double x, double y) => x >= L && x < R && y >= T && y < B;
        }
        /// <summary>一塊螢幕：Bounds 判斷相鄰，Work（扣掉工作列）是她能待的範圍</summary>
        public struct Screen
        {
            public Rect Bounds, Work;
            public Screen(Rect bounds, Rect work) { Bounds = bounds; Work = work; }
        }

        /// <summary>視窗的頂邊（實體像素）：L～R 這一段、高度 Y 可以站。被別的視窗蓋住的部分已經扣掉（Platforms 算）</summary>
        public struct Ledge
        {
            public double L, R, Y;
            public Ledge(double l, double r, double y) { L = l; R = r; Y = y; }
        }

        /// <summary>一隻在滑的：視窗左上角、大小、速度。IL/IT/IR/IB：看得見的人物離視窗四邊多遠（佔視窗寬高的比例）；
        /// 視窗周圍有一圈透明（留給氣泡、名牌），撞牆、互撞都照看得見的那塊算，不然離螢幕邊還有一段就彈回來</summary>
        public struct Mover
        {
            public double X, Y, Vx, Vy, W, H, IL, IT, IR, IB;
            public double Speed => Math.Sqrt(Vx * Vx + Vy * Vy);
            public double Left => X + W * IL;
            public double Top => Y + H * IT;
            public double Right => X + W * (1 - IR);
            public double Bottom => Y + H * (1 - IB);
        }

        /// <summary>放手速度：samples 是拖曳中記下的 (秒, x, y)，只看 now 之前 SampleWindow 秒內的。
        /// 不到兩點（放手前停住了）就是 0。超過上限時等比例縮到上限（maxSpeed 是實體像素/秒）</summary>
        public static (double vx, double vy) ReleaseVelocity(IList<(double t, double x, double y)> samples, double now, double maxSpeed)
        {
            int first = -1;
            for (int i = 0; i < samples.Count; i++) if (now - samples[i].t <= SampleWindow) { first = i; break; }
            if (first < 0 || first == samples.Count - 1) return (0, 0);
            var a = samples[first]; var b = samples[samples.Count - 1];
            var dt = Math.Max(1 / 60.0, b.t - a.t);
            double vx = (b.x - a.x) / dt, vy = (b.y - a.y) / dt;
            var s = Math.Sqrt(vx * vx + vy * vy);
            if (s > maxSpeed) { vx *= maxSpeed / s; vy *= maxSpeed / s; }
            return (vx, vy);
        }

        /// <summary>傾斜角度（度）：照水平速度，往右丟向右倒</summary>
        public static double Lean(double vx, double dpi) => Math.Max(-MaxLean, Math.Min(MaxLean, vx / dpi / MaxSpeed * MaxLean * 1.6));

        /// <summary>照摩擦力從這個速度滑到停要幾秒</summary>
        public static double StopTime(double speed, double decel) => decel > 0 ? speed / decel : 0;

        /// <summary>
        /// 往前推 dt 秒（內部拆成小步）。decel：減速度（實體像素/秒²）。dockSides：左右外牆是貼邊而不是反彈。
        /// 回傳 "left" / "right"：撞到要貼邊的那一側（已經停住、位置夾在牆邊）；否則 null。
        /// </summary>
        public static string Advance(ref Mover m, double dt, double decel, IList<Screen> screens, bool dockSides, double gravity = 0, double settle = 0, IList<Ledge> ledges = null)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(dt / MaxStep));
            double h = dt / steps;
            if (gravity > 0)
            {
                for (int i = 0; i < steps; i++)
                {
                    if (AtRest(m, screens, ledges)) { m.Vx = m.Vy = 0; return null; }
                    // 站在地上（或視窗頂上）時才有摩擦（只減水平速度）；空中只受重力
                    if (Standing(m, screens, ledges) && m.Vy >= 0)
                    {
                        var ax = Math.Abs(m.Vx);
                        var nx = Math.Max(0, ax - decel * h);
                        m.X += Math.Sign(m.Vx) * (ax + nx) / 2 * h;
                        m.Vx = Math.Sign(m.Vx) * nx;
                    }
                    else m.X += m.Vx * h;
                    m.Vy += gravity * h;
                    var bottom0 = m.Bottom;
                    m.Y += m.Vy * h;
                    var vy0 = m.Vy;
                    var side = Walls(ref m, screens, dockSides);
                    if (side != null) return side;
                    // 落地：Walls 用撞牆的反彈比例，換成落地的；太慢就站穩
                    if (vy0 > 0 && m.Vy < 0 && Grounded(m, screens))
                    {
                        m.Vy = -vy0 * FloorBounce;
                        if (-m.Vy < settle) m.Vy = 0;
                    }
                    // 往下掉的時候腳穿過視窗頂邊：落在上面（往上飛時穿過去不算）
                    else if (vy0 > 0 && Crossed(bottom0, m, ledges) is Ledge l)
                    {
                        m.Y -= m.Bottom - l.Y;
                        m.Vy = -vy0 * FloorBounce;
                        if (-m.Vy < settle) m.Vy = 0;
                    }
                }
                return null;
            }
            for (int i = 0; i < steps; i++)
            {
                var s0 = m.Speed;
                if (s0 <= 0) { m.Vx = m.Vy = 0; return null; }
                var s1 = Math.Max(0, s0 - decel * h);
                // 這一小步裡速度從 s0 線性降到 s1：位移用平均速度（摩擦力是固定減速，這樣算是精確的）
                double avg = (s0 + s1) / 2 / s0;
                m.X += m.Vx * avg * h; m.Y += m.Vy * avg * h;
                m.Vx *= s1 / s0; m.Vy *= s1 / s0;
                var side = Walls(ref m, screens, dockSides);
                if (side != null) return side;
            }
            return null;
        }

        /// <summary>撞牆：夾回範圍、反彈或貼邊。範圍是中心所在螢幕的工作區；和別的螢幕相鄰的那一邊放行（可以滑過去）；
        /// 中心在空洞（不屬於任何螢幕）時用最近的那一塊</summary>
        public static string Walls(ref Mover m, IList<Screen> screens, bool dockSides)
        {
            if (screens == null || screens.Count == 0) return null;
            double cx = (m.Left + m.Right) / 2, cy = (m.Top + m.Bottom) / 2;
            var s = Nearest(screens, cx, cy);
            var lim = s.Work;
            bool openL = Neighbor(screens, s, cx, cy, 0), openR = Neighbor(screens, s, cx, cy, 1),
                 openT = Neighbor(screens, s, cx, cy, 2), openB = Neighbor(screens, s, cx, cy, 3);
            if (!openL && m.Left < lim.L)
            {
                m.X += lim.L - m.Left;
                if (m.Vx < 0) { if (dockSides) { m.Vx = m.Vy = 0; return "left"; } m.Vx = -m.Vx * WallBounce; }
            }
            if (!openR && m.Right > lim.R)
            {
                m.X -= m.Right - lim.R;
                if (m.Vx > 0) { if (dockSides) { m.Vx = m.Vy = 0; return "right"; } m.Vx = -m.Vx * WallBounce; }
            }
            if (!openT && m.Top < lim.T) { m.Y += lim.T - m.Top; if (m.Vy < 0) m.Vy = -m.Vy * WallBounce; }
            if (!openB && m.Bottom > lim.B) { m.Y -= m.Bottom - lim.B; if (m.Vy > 0) m.Vy = -m.Vy * WallBounce; }
            return null;
        }

        /// <summary>腳踩在地上：底下沒有接著別的螢幕，看得見的人物底邊在工作區底（差半個像素內）</summary>
        public static bool Grounded(Mover m, IList<Screen> screens)
        {
            if (screens == null || screens.Count == 0) return true;
            double cx = (m.Left + m.Right) / 2, cy = (m.Top + m.Bottom) / 2;
            var s = Nearest(screens, cx, cy);
            return !Neighbor(screens, s, cx, cy, 3) && m.Bottom >= s.Work.B - 0.5;
        }
        /// <summary>有重力時算停了：站在地上（或視窗頂上）、不動</summary>
        public static bool AtRest(Mover m, IList<Screen> screens, IList<Ledge> ledges = null) => m.Vx == 0 && m.Vy == 0 && Standing(m, screens, ledges);
        /// <summary>腳下有東西：地面或某個視窗的頂邊</summary>
        public static bool Standing(Mover m, IList<Screen> screens, IList<Ledge> ledges) => Grounded(m, screens) || OnLedge(m, ledges) >= 0;
        /// <summary>站在哪個頂邊上（腳底和頂邊差 1 個像素內、身體中線在那一段上）；沒有回 -1</summary>
        public static int OnLedge(Mover m, IList<Ledge> ledges)
        {
            if (ledges == null) return -1;
            var cx = (m.Left + m.Right) / 2;
            for (int i = 0; i < ledges.Count; i++)
                if (cx >= ledges[i].L && cx <= ledges[i].R && Math.Abs(m.Bottom - ledges[i].Y) <= 1) return i;
            return -1;
        }
        /// <summary>這一小步腳底從 bottom0 往下穿過了哪個頂邊（身體中線在那一段上）；好幾個時取最高的</summary>
        static Ledge? Crossed(double bottom0, Mover m, IList<Ledge> ledges)
        {
            if (ledges == null) return null;
            var cx = (m.Left + m.Right) / 2;
            Ledge? best = null;
            foreach (var l in ledges)
                if (cx >= l.L && cx <= l.R && bottom0 <= l.Y + 0.5 && m.Bottom >= l.Y && (best == null || l.Y < best.Value.Y)) best = l;
            return best;
        }

        /// <summary>從 [l, r] 扣掉蓋在上面的幾段，剩下看得見的幾段（由左到右）。用來算視窗頂邊哪些地方能站</summary>
        public static List<(double L, double R)> VisibleSegments(double l, double r, IEnumerable<(double L, double R)> covers)
        {
            var segs = new List<(double L, double R)> { (l, r) };
            foreach (var c in covers)
            {
                var next = new List<(double L, double R)>();
                foreach (var s in segs)
                {
                    if (c.R <= s.L || c.L >= s.R) { next.Add(s); continue; }
                    if (c.L > s.L) next.Add((s.L, c.L));
                    if (c.R < s.R) next.Add((c.R, s.R));
                }
                segs = next;
            }
            return segs;
        }

        /// <summary>自己跳上視窗：找夠得到的頂邊（比腳高 ClimbMin～ClimbMax、左右 ClimbReach 內、寬到站得下），
        /// 算出起跳速度（實體像素/秒），跳到比頂邊高 ClimbClear 再落下來剛好站在上面。找不到回 false</summary>
        public static bool Climb(Mover m, IList<Ledge> ledges, double dpi, out double vx, out double vy)
        {
            vx = vy = 0;
            if (ledges == null) return false;
            double cx = (m.Left + m.Right) / 2, w = m.Right - m.Left, g = Gravity * dpi;
            double best = double.MaxValue, tx = 0, rise = 0;
            foreach (var l in ledges)
            {
                var up = m.Bottom - l.Y;
                if (up < ClimbMin * dpi || up > ClimbMax * dpi || l.R - l.L < w * 0.6) continue;
                double lo = l.L + w / 2, hi = l.R - w / 2;
                var x = lo <= hi ? Math.Max(lo, Math.Min(cx, hi)) : (l.L + l.R) / 2;   // 站得進去的話整隻站在上面
                var d = Math.Abs(x - cx);
                if (d > ClimbReach * dpi) continue;
                var score = d + up * 0.5;
                if (score < best) { best = score; tx = x; rise = up; }
            }
            if (best == double.MaxValue) return false;
            var clear = ClimbClear * dpi;
            vy = -Math.Sqrt(2 * g * (rise + clear));
            var t = -vy / g + Math.Sqrt(2 * clear / g);
            vx = (tx - cx) / t;
            return true;
        }

        /// <summary>點在哪塊螢幕；都不在（空洞）就找離得最近的那塊</summary>
        public static Screen Nearest(IList<Screen> screens, double x, double y)
        {
            Screen best = screens[0]; double bd = double.MaxValue;
            foreach (var s in screens)
            {
                if (s.Bounds.Contains(x, y)) return s;
                double dx = Math.Max(0, Math.Max(s.Bounds.L - x, x - s.Bounds.R)), dy = Math.Max(0, Math.Max(s.Bounds.T - y, y - s.Bounds.B));
                var d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        /// <summary>這一邊（0 左、1 右、2 上、3 下）在中心這個高度／水平位置有沒有接著另一塊螢幕</summary>
        static bool Neighbor(IList<Screen> screens, Screen s, double cx, double cy, int side)
        {
            foreach (var o in screens)
            {
                if (o.Bounds.L == s.Bounds.L && o.Bounds.T == s.Bounds.T && o.Bounds.R == s.Bounds.R && o.Bounds.B == s.Bounds.B) continue;
                switch (side)
                {
                    case 0: if (Math.Abs(o.Bounds.R - s.Bounds.L) < 2 && cy >= o.Bounds.T && cy < o.Bounds.B) return true; break;
                    case 1: if (Math.Abs(o.Bounds.L - s.Bounds.R) < 2 && cy >= o.Bounds.T && cy < o.Bounds.B) return true; break;
                    case 2: if (Math.Abs(o.Bounds.B - s.Bounds.T) < 2 && cx >= o.Bounds.L && cx < o.Bounds.R) return true; break;
                    case 3: if (Math.Abs(o.Bounds.T - s.Bounds.B) < 2 && cx >= o.Bounds.L && cx < o.Bounds.R) return true; break;
                }
            }
            return false;
        }

        // 碰撞用的身體核心（比例是看得見的人物高度）。和 DeskPet HD 一樣：中心左右差不到身高的 22%、上下差不到 60% 才算碰到；
        // 翅膀、頭髮、尾巴、腳下名牌都不算，不然還沒碰到就彈開
        public const double CoreHalfWidth = 0.11;
        public const double CoreTop = 0.4;

        /// <summary>碰撞範圍：身體核心（被丟出去撞、走路撞到都用這個）</summary>
        public static Rect BodyBox(Mover m)
        {
            var h = m.Bottom - m.Top;
            var cx = (m.Left + m.Right) / 2;
            var hw = Math.Min((m.Right - m.Left) / 2, h * CoreHalfWidth);
            return new Rect(cx - hw, m.Top + h * CoreTop, cx + hw, m.Bottom);
        }
        /// <summary>看得見的整塊人物（找空位站時用：站著不要疊太多）</summary>
        public static Rect VisibleBox(Mover m) => new Rect(m.Left, m.Top, m.Right, m.Bottom);

        public static bool Overlap(Rect a, Rect b) => a.L < b.R && b.L < a.R && a.T < b.B && b.T < a.B;

        /// <summary>
        /// 互撞：兩塊身體重疊、而且正在靠近時，沿中心連線用等質量、恢復係數 BodyBounce 的碰撞交換速度，再把兩隻推開。
        /// 回傳 true = 撞了（b 被撞）。a、b 誰在動都可以（b 原本停著也行）
        /// </summary>
        public static bool Collide(ref Mover a, ref Mover b)
        {
            Rect ra = BodyBox(a), rb = BodyBox(b);
            if (!Overlap(ra, rb)) return false;
            double nx = (rb.L + rb.R - ra.L - ra.R) / 2, ny = (rb.T + rb.B - ra.T - ra.B) / 2;
            var len = Math.Sqrt(nx * nx + ny * ny);
            if (len < 1e-6) { nx = 1; ny = 0; } else { nx /= len; ny /= len; }
            var vrel = (a.Vx - b.Vx) * nx + (a.Vy - b.Vy) * ny;
            if (vrel <= 0) return false;   // 已經在分開
            var j = (1 + BodyBounce) / 2 * vrel;
            a.Vx -= j * nx; a.Vy -= j * ny;
            b.Vx += j * nx; b.Vy += j * ny;
            // 推開：沿重疊比較少的那一軸，各退一半
            double ox = Math.Min(ra.R, rb.R) - Math.Max(ra.L, rb.L), oy = Math.Min(ra.B, rb.B) - Math.Max(ra.T, rb.T);
            if (ox < oy) { var d = ox / 2 * Math.Sign(nx == 0 ? 1 : nx); a.X -= d; b.X += d; }
            else { var d = oy / 2 * Math.Sign(ny == 0 ? 1 : ny); a.Y -= d; b.Y += d; }
            return true;
        }
    }
}
