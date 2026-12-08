using System;
using System.Collections.Generic;

namespace CrossPet
{
    /// <summary>
    /// 球的物理（DeskPet-Lite 第 5 批：籃框、足球門附的球）。純計算，不碰視窗，單元測試在 LogicTests。
    /// 單位：實體像素、秒。重力和桌寵一樣（TossPhysics.Gravity × 螢幕縮放）。
    /// - 地面：反彈（保留 Bounce 比例的垂直速度），太小就停在地上，在地上滾會慢下來
    /// - 螢幕左右邊：彈回來；上面不擋（丟高了會掉回來）
    /// - 器材的「牆」（籃板、籃框、球門橫桿、網子）：線段，碰到就沿法線彈開，每段有自己的彈性（網子幾乎不彈）
    /// - 得分線：球心往指定方向穿過這條線段就算進（籃框：往下穿過籃框；球門：往裡穿過門口）
    /// 太快時一步拆成幾小步，才不會穿牆。
    /// </summary>
    static class BallPhysics
    {
        public const double RestSpeed = 12;     // 慢到這樣（DIP/秒）持續 RestTime 秒就停下來睡覺
        public const double RestTime = 0.35;
        public const double RollDrag = 1.6;     // 在地上滾：速度每秒乘 e^-RollDrag
        public const double MinBounce = 90;     // 落地垂直速度小於這個（DIP/秒）就不彈了

        public struct State
        {
            public double X, Y, Vx, Vy, R, Spin, Still;   // 球心、速度、半徑；Spin 轉了幾弧度；Still 慢了多久
        }

        /// <summary>牆：線段（長度 0 = 一個點，例如籃框前緣）＋彈性</summary>
        public struct Wall
        {
            public double X1, Y1, X2, Y2, E;
            public Wall(double x1, double y1, double x2, double y2, double e) { X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; E = e; }
        }

        /// <summary>得分線：線段＋方向（球的速度和 (Dx, Dy) 同向才算）</summary>
        public struct Line
        {
            public double X1, Y1, X2, Y2, Dx, Dy;
            public Line(double x1, double y1, double x2, double y2, double dx, double dy) { X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; Dx = dx; Dy = dy; }
        }

        /// <summary>場地：地面、左右邊界、牆、得分線</summary>
        public sealed class Field
        {
            public double Floor, Left, Right, Bounce = 0.7, Dpi = 1;
            public IList<Wall> Walls = new List<Wall>();
            public IList<Line> Lines = new List<Line>();
        }

        /// <summary>走 dt 秒。回傳這一步穿過的得分線（沒有 = -1）。asleep：停下來了（之後不用再算）</summary>
        public static int Step(ref State s, Field f, double dt, out bool asleep)
        {
            var scored = -1;
            var speed = Math.Sqrt(s.Vx * s.Vx + s.Vy * s.Vy);
            var n = Math.Max(1, (int)Math.Ceiling(speed * dt / Math.Max(1, s.R * 0.4)));
            n = Math.Min(n, 40);
            var h = dt / n;
            for (int i = 0; i < n; i++)
            {
                double x0 = s.X, y0 = s.Y;
                var gh = TossPhysics.Gravity * f.Dpi * h;
                s.X += s.Vx * h; s.Y += s.Vy * h + 0.5 * gh * h; s.Vy += gh;   // 重力下位置照公式算（不會累積誤差，瞄準才準）
                foreach (var w in f.Walls) Hit(ref s, w, f.Dpi);
                // 地面
                var onFloor = false;
                if (s.Y + s.R >= f.Floor)
                {
                    s.Y = f.Floor - s.R;
                    if (s.Vy > 0) s.Vy = s.Vy < MinBounce * f.Dpi ? 0 : -s.Vy * f.Bounce;
                    onFloor = s.Vy == 0;
                }
                if (onFloor) s.Vx *= Math.Exp(-RollDrag * h);
                // 左右邊
                if (s.X - s.R < f.Left) { s.X = f.Left + s.R; s.Vx = Math.Abs(s.Vx) * f.Bounce; }
                if (s.X + s.R > f.Right) { s.X = f.Right - s.R; s.Vx = -Math.Abs(s.Vx) * f.Bounce; }
                s.Spin += (s.X - x0) / s.R;
                if (scored < 0)
                    for (int k = 0; k < f.Lines.Count; k++)
                        if (Crosses(f.Lines[k], x0, y0, s.X, s.Y)) { scored = k; break; }
            }
            speed = Math.Sqrt(s.Vx * s.Vx + s.Vy * s.Vy);
            s.Still = speed < RestSpeed * f.Dpi ? s.Still + dt : 0;
            asleep = s.Still >= RestTime;
            if (asleep) { s.Vx = 0; s.Vy = 0; }
            return scored;
        }

        /// <summary>碰到牆：推出去、法線方向的速度反過來（乘彈性），沿著牆的速度留一點摩擦</summary>
        static void Hit(ref State s, Wall w, double dpi)
        {
            double dx = w.X2 - w.X1, dy = w.Y2 - w.Y1, len2 = dx * dx + dy * dy;
            var t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((s.X - w.X1) * dx + (s.Y - w.Y1) * dy) / len2));
            double cx = w.X1 + dx * t, cy = w.Y1 + dy * t;
            double nx = s.X - cx, ny = s.Y - cy, d = Math.Sqrt(nx * nx + ny * ny);
            if (d >= s.R) return;
            if (d < 1e-6)
            {
                // 球心剛好在牆上：用牆的法線，往速度反方向那邊推
                var l = Math.Sqrt(len2); if (l <= 0) return;
                nx = -dy / l; ny = dx / l;
                if (nx * s.Vx + ny * s.Vy > 0) { nx = -nx; ny = -ny; }
            }
            else { nx /= d; ny /= d; }
            s.X = cx + nx * s.R; s.Y = cy + ny * s.R;
            var vn = s.Vx * nx + s.Vy * ny;
            if (vn >= 0) return;
            double tx = s.Vx - vn * nx, ty = s.Vy - vn * ny;
            var hard = -vn > MinBounce * dpi;   // 真的撞上才有摩擦；靠在斜面上的要能滾下去
            vn = hard ? -vn * w.E : 0;
            var keep = hard ? 0.92 : 1;
            s.Vx = vn * nx + tx * keep; s.Vy = vn * ny + ty * keep;
        }

        /// <summary>球心從 (x0,y0) 走到 (x1,y1) 時有沒有往指定方向穿過得分線</summary>
        public static bool Crosses(Line l, double x0, double y0, double x1, double y1)
        {
            double mx = x1 - x0, my = y1 - y0;
            if (mx * l.Dx + my * l.Dy <= 0) return false;
            double ex = l.X2 - l.X1, ey = l.Y2 - l.Y1;
            var den = mx * ey - my * ex;
            if (Math.Abs(den) < 1e-9) return false;
            var t = ((l.X1 - x0) * ey - (l.Y1 - y0) * ex) / den;   // 在球的這一步上
            var u = ((l.X1 - x0) * my - (l.Y1 - y0) * mx) / den;   // 在得分線上
            return t > 0 && t <= 1 && u >= 0 && u <= 1;
        }

        // 桌寵瞄哪裡（u：0～1 的亂數）。誤差的大小決定進球率，LogicTests 照 gear.json 的尺寸模擬過
        public static double HoopSpread = 2.6;                 // 籃框：左右偏籃框半寬的幾倍
        public static double GoalLow = -0.25, GoalHigh = 0.95; // 球門：瞄的高度（器材高度的比例，負的 = 比器材還高）
        public static (double x, double y) HoopTarget(double rimX, double rimY, double rimHalf, double u) =>
            (rimX + (u * 2 - 1) * rimHalf * HoopSpread, rimY - 2);
        public static (double x, double y) GoalTarget(double mouthX, double gearW, double top, double gearH, double floor, double r, double u, int mirror = 1) =>
            (mouthX + mirror * 0.25 * gearW, Math.Min(floor - r, top + gearH * (GoalLow + u * (GoalHigh - GoalLow))));
        /// <summary>飛多久：投籃慢一點（拋高），射門快一點</summary>
        public static double HoopFlight(double dx, double k) => 0.6 + Math.Abs(dx) / (900 * k);
        public static double GoalT0 = 0.18, GoalTk = 2200;
        public static double GoalFlight(double dx, double k) => GoalT0 + Math.Abs(dx) / (GoalTk * k);

        /// <summary>從 (x0,y0) 丟出去，flight 秒後經過 (x1,y1) 要多快（不算牆）</summary>
        public static (double vx, double vy) Aim(double x0, double y0, double x1, double y1, double flight, double dpi)
        {
            var g = TossPhysics.Gravity * dpi;
            return ((x1 - x0) / flight, (y1 - y0 - 0.5 * g * flight * flight) / flight);
        }
    }
}
