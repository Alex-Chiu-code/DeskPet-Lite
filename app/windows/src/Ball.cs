using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 籃框、足球門附的球（DeskPet-Lite 第 5 批）。一顆球一個很小的透明視窗，跟著器材擺出來、收起來。
    /// - 你可以抓起來丟（放手的速度和甩桌寵一樣算），桌寵會去撿球投籃、盤球射門（劇本在 Play.cs）
    /// - 物理在 BallPhysics（純計算）；這裡只在球在動時開計時器，停下來就關（打遊戲時不吃資源）
    /// - 進了：你丟的 → 成就事件（by: user）＋閒著的桌寵開心一下；桌寵丟的 → 她開心一下，玩完時成就事件帶 scored
    /// 位置不存檔：每次擺出來放在器材旁邊（gear.json 的 points.ball）。
    /// </summary>
    sealed class BallWindow : Forms.Form
    {
        public readonly GearWindow Home;
        readonly Image source;
        Bitmap scaled, frame; int scaledD;
        public BallPhysics.State S;
        // 外面讀位置用這幾個（S 是 struct：從視窗類別外面直接碰它的欄位，編譯器會警告）
        public double X => S.X;
        public double Y => S.Y;
        public double R { get => S.R; set => S.R = value; }
        public bool Moving { get; private set; }
        public bool Dragging { get; private set; }
        public ITossBody HeldBy { get; private set; }   // 桌寵拿著、腳下盤著
        public ITossBody Thrower { get; private set; }  // 這一次是誰丟／踢的（你丟的 = null）
        public bool ByUser { get; private set; }
        public GearWindow ScoredOn { get; set; }        // 這一次丟出去以後進了哪一樣（還沒進 = null）
        public bool Free => !Moving && !Dragging && HeldBy == null;
        readonly List<(double t, double x, double y)> trail = new List<(double, double, double)>();
        double grabDx, grabDy;
        int nudges;   // 停在半空中（橫桿上…）時推了幾次

        public BallWindow(GearWindow home, Image img)
        {
            Home = home; source = img;
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = Forms.FormStartPosition.Manual;
            TopMost = true;
            Text = home.Spec.Name + "的球";
            MouseDown += (_, e) =>
            {
                if (e.Button != Forms.MouseButtons.Left) return;
                Play.CancelBall(this);   // 有桌寵正要去撿／拿著：她不玩了
                HeldBy = null; Moving = false; Dragging = true; Capture = true;
                var c = Forms.Cursor.Position;
                grabDx = c.X - S.X; grabDy = c.Y - S.Y;
                trail.Clear(); trail.Add((Toss.Now, c.X, c.Y));
            };
            MouseMove += (_, __) =>
            {
                if (!Dragging) return;
                var c = Forms.Cursor.Position;
                var now = Toss.Now;
                trail.Add((now, c.X, c.Y));
                if (trail.Count > 64) trail.RemoveAll(p => now - p.t > TossPhysics.SampleWindow * 2);
                S.X = c.X - grabDx; S.Y = c.Y - grabDy;
                Render();
            };
            MouseUp += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Right) { Gears.ShowMenu(Home); return; }
                if (!Dragging) return;
                Dragging = false; Capture = false;
                var dpi = Native.MonitorScale(new Rectangle((int)S.X, (int)S.Y, 1, 1));
                var (vx, vy) = TossPhysics.ReleaseVelocity(trail, Toss.Now, TossPhysics.MaxSpeed * dpi);
                Launch(vx, vy, null, byUser: true);
            };
        }

        protected override Forms.CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000; return cp; }   // LAYERED、TOOLWINDOW、NOACTIVATE
        }
        protected override bool ShowWithoutActivation => true;
        protected override void WndProc(ref Forms.Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }   // MA_NOACTIVATE
            base.WndProc(ref m);
        }


        /// <summary>丟出去／踢出去／放開（速度 0 = 掉下去）</summary>
        public void Launch(double vx, double vy, ITossBody thrower, bool byUser = false)
        {
            HeldBy = null; Thrower = thrower; ByUser = byUser; ScoredOn = null; nudges = 0;
            S.Vx = vx; S.Vy = vy; S.Still = 0;
            Moving = true;
            Balls.Wake();
        }

        /// <summary>桌寵拿著／盤著：放在 (x, y)（球心）；spin 給盤球時用（跟著滾）</summary>
        public void Hold(ITossBody b, double x, double y, double? spin = null)
        {
            HeldBy = b; Moving = false;
            S.X = x; S.Y = y; S.Vx = S.Vy = 0;
            if (spin != null) S.Spin = spin.Value;
            Render();
        }

        /// <summary>球停在某處（擺出來、收回來時）</summary>
        public void Rest(double x, double y) { Moving = false; HeldBy = null; S.X = x; S.Y = y; S.Vx = S.Vy = 0; Render(); }

        /// <summary>物理走一步（Balls 的計時器調）。回傳 true = 還在動</summary>
        public bool Step(BallPhysics.Field f, IList<GearWindow> owners, double dt)
        {
            if (!Moving) return false;
            var k = BallPhysics.Step(ref S, f, dt, out var asleep);
            if (k >= 0 && ScoredOn == null) { ScoredOn = owners[k]; Balls.OnScored(this); }
            if (asleep && S.Y + S.R < f.Floor - 2 * f.Dpi && nudges < 4)
            {
                // 停在器材上面（橫桿頂、網頂）：往器材外側推一下讓它滾下來，桌寵才撿得到；推幾次還下不來就算了
                nudges++;
                S.Vx = 90 * f.Dpi * (S.X >= Home.XL + Home.PW / 2.0 ? 1 : -1);
                S.Still = 0;
                asleep = false;
            }
            if (asleep) Moving = false;
            Render();
            return Moving;
        }

        public void Render()
        {
            var d = Math.Max(4, (int)Math.Ceiling(S.R * 2) + 2);
            if (scaled == null || scaledD != d)
            {
                scaled?.Dispose(); frame?.Dispose();
                scaled = new Bitmap(d, d, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(1, 1, d - 2, d - 2));
                }
                frame = new Bitmap(d, d, PixelFormat.Format32bppPArgb);
                scaledD = d;
            }
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.TranslateTransform(d / 2f, d / 2f);
                g.RotateTransform((float)(S.Spin * 180 / Math.PI));
                g.DrawImageUnscaled(scaled, -d / 2, -d / 2);
            }
            if (IsHandleCreated) Layered.Update(this, frame, (int)Math.Round(S.X - d / 2.0), (int)Math.Round(S.Y - d / 2.0));
        }
    }

    /// <summary>所有的球：跟著器材擺出來／收起來、物理計時器（只有球在動時開）、進球</summary>
    static class Balls
    {
        static readonly Dictionary<GearWindow, BallWindow> balls = new Dictionary<GearWindow, BallWindow>();
        static DispatcherTimer timer;
        static double last;

        public static IEnumerable<BallWindow> All => balls.Values.ToList();
        public static BallWindow For(GearWindow g) => balls.TryGetValue(g, out var b) && b.Visible ? b : null;

        static double Radius(GearWindow g, Forms.Screen s) => g.Spec.BallRadius * Pet.Scale * Native.MonitorScale(s.Bounds);

        /// <summary>器材擺出來時：沒有球就做一顆放在器材旁邊；藏起來過的就從原來的地方出來</summary>
        public static void Show(GearWindow g)
        {
            var s = Forms.Screen.FromRectangle(new Rectangle(g.XL, g.YT, Math.Max(1, g.PW), Math.Max(1, g.PH)));
            var r = Radius(g, s);
            if (!balls.TryGetValue(g, out var b))
            {
                Image img;
                try { img = Image.FromFile(Path.Combine(Gears.Dir, g.Spec.BallImage)); } catch (Exception e) { Store.Log("球的圖讀不到: " + e.Message); return; }
                b = new BallWindow(g, img);
                balls[g] = b;
                b.R = r;
                b.Show();
                Spawn(b, s);
                return;
            }
            if (!b.Visible) { b.Show(); }
            if (Math.Abs(b.R - r) > 0.5) { b.R = r; Spawn(b, s); } else b.Render();
        }

        /// <summary>放回器材旁邊的地上</summary>
        static void Spawn(BallWindow b, Forms.Screen s)
        {
            var g = b.Home;
            var p = g.Spec.P("ball") ?? new[] { -0.3, 1.0 };
            var x = g.At(p).x;
            var work = s.WorkingArea;
            x = Math.Max(work.Left + b.R + 2, Math.Min(work.Right - b.R - 2, x));
            b.Rest(x, GearWindow.FloorY(s) - b.R);
        }

        public static void Remove(GearWindow g)
        {
            if (!balls.TryGetValue(g, out var b)) return;
            Play.CancelBall(b);
            balls.Remove(g);
            b.Close(); b.Dispose();
        }

        public static void HideAll()
        {
            foreach (var b in balls.Values) { Play.CancelBall(b); b.Rest(b.X, b.Y); b.Hide(); }
            timer?.Stop();
        }

        /// <summary>有球開始動：開計時器</summary>
        public static void Wake()
        {
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
                timer.Tick += (_, __) => Tick();
            }
            if (!timer.IsEnabled) { last = Toss.Now; timer.Start(); }
        }

        static void Tick()
        {
            var now = Toss.Now;
            var dt = Math.Max(0.001, Math.Min(0.05, now - last));
            last = now;
            var any = false;
            foreach (var b in balls.Values.ToList())
            {
                if (!b.Moving || !b.Visible) continue;
                var (f, owners) = FieldAt(b);
                if (b.Step(f, owners, dt)) any = true;
            }
            if (!any) timer.Stop();
        }

        /// <summary>球所在那塊螢幕的場地：地面、左右邊、那塊螢幕上擺著的器材的牆和得分線</summary>
        static (BallPhysics.Field, IList<GearWindow>) FieldAt(BallWindow b)
        {
            var s = Forms.Screen.FromPoint(new Point((int)b.X, (int)Math.Min(b.Y, int.MaxValue / 2)));
            var work = s.WorkingArea;
            var f = new BallPhysics.Field
            {
                Floor = GearWindow.FloorY(s), Left = work.Left, Right = work.Right,
                Bounce = b.Home.Spec.BallBounce, Dpi = Native.MonitorScale(s.Bounds),
                Walls = new List<BallPhysics.Wall>(), Lines = new List<BallPhysics.Line>(),
            };
            var owners = new List<GearWindow>();
            foreach (var g in Gears.Visible)
            {
                if (Forms.Screen.FromRectangle(new Rectangle(g.XL, g.YT, Math.Max(1, g.PW), Math.Max(1, g.PH))).DeviceName != s.DeviceName) continue;
                foreach (var w in g.BallWalls()) f.Walls.Add(w);
                if (g.ScoreLine() is BallPhysics.Line l) { f.Lines.Add(l); owners.Add(g); }
            }
            return (f, owners);
        }

        /// <summary>進球了</summary>
        public static void OnScored(BallWindow b)
        {
            if (b.ByUser) Gears.UserScored(b.ScoredOn.Spec.Id);
            else if (b.Thrower != null) b.Thrower.TossJs("gearScored()");
        }
    }
}
