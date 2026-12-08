using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 遊樂器材（DeskPet-Lite 第 5 批，設計第 7 項）。一樣器材一個很輕的透明視窗（只貼一張圖，不開網頁），站在地面上。
    /// 圖和「腳踩在哪」的點都在 web/gear/gear.json（座標是圖的 0～1 比例）：換成使用者畫的正式圖時只改圖和 json，程式不改。
    /// 右鍵「擺出器材」放出來、可以左右拖、右鍵收起；記在 settings 的 gear（{ 器材: { x, b } }，b = 地面那條線）。只在活潑模式出現。
    /// 怎麼玩在 Play.cs。
    /// </summary>
    sealed class GearSpec
    {
        public string Id, Name, Image;
        public double Height;                            // 人物大小 100% 時多高（DIP）
        public Dictionary<string, double[]> Points = new Dictionary<string, double[]>();   // 腳踩的點（圖的比例）
        public List<double[]> Path = new List<double[]>();                                 // 溜滑梯的滑道（圖的比例，從上到下）
        public List<GearPart> Parts = new List<GearPart>();                                // 會轉的零件（鞦韆的座位、蹺蹺板的板子）
        public List<double[]> Walls = new List<double[]>();                                // 球會撞到的牆 [x1, y1, x2, y2, 彈性]（籃板、籃框、網子）
        public double[] Front;                                                             // 蓋在球前面的那一塊 [x1, y1, x2, y2]（圖的比例）：籃框＋網子、整個球門（使用者 2026-12-08）
        public double[] Score;                                                             // 得分線 [x1, y1, x2, y2, dx, dy]：球往 (dx, dy) 穿過就算進
        public string BallImage; public double BallRadius, BallBounce = 0.7;               // 附的球（籃框、足球門）；半徑是人物大小 100% 時的 DIP
        public double[] P(string key) => Points.TryGetValue(key, out var v) ? v : null;
        public GearPart Part(string id) => Parts.FirstOrDefault(p => p.Id == id);
        /// <summary>1 = 原樣，-1 = 水平翻轉過（劇本裡寫死方向的地方乘上它：溜下來面向哪邊、從哪邊投籃射門）</summary>
        public int Mirror = 1;

        /// <summary>水平翻轉的版本：x 都換成 1 - x；left／right 兩個點對調（左邊還是左邊）；得分線的方向左右相反</summary>
        public GearSpec Mirrored()
        {
            double[] M(double[] p) => new[] { 1 - p[0], p[1] };
            var m = new GearSpec
            {
                Id = Id, Name = Name, Image = Image, Height = Height, BallImage = BallImage, BallRadius = BallRadius, BallBounce = BallBounce,
                Front = Front == null ? null : new[] { 1 - Front[2], Front[1], 1 - Front[0], Front[3] },
                Mirror = -Mirror,
                Score = Score == null ? null : new[] { 1 - Score[0], Score[1], 1 - Score[2], Score[3], -Score[4], Score[5] },
            };
            foreach (var kv in Points) m.Points[kv.Key == "left" ? "right" : kv.Key == "right" ? "left" : kv.Key] = M(kv.Value);
            m.Path.AddRange(Path.Select(M));
            m.Walls.AddRange(Walls.Select(w => new[] { 1 - w[0], w[1], 1 - w[2], w[3] }.Concat(w.Skip(4)).ToArray()));
            m.Parts.AddRange(Parts.Select(p => new GearPart { Id = p.Id, Image = p.Image, Pivot = M(p.Pivot), At = M(p.At), Width = p.Width }));
            return m;
        }
    }

    /// <summary>會轉的零件：另一張圖，繞著自己的 pivot（零件圖的比例）轉，pivot 釘在底圖的 at（底圖的比例）；width = 零件寬 / 底圖寬</summary>
    sealed class GearPart
    {
        public string Id, Image;
        public double[] Pivot, At;
        public double Width;
    }

    sealed class GearWindow : Forms.Form
    {
        readonly GearSpec baseSpec; GearSpec mirrorSpec;
        /// <summary>器材的設定；水平翻轉時是鏡像過的那一份（座標、牆、得分線都翻好了）</summary>
        public GearSpec Spec => Flipped ? (mirrorSpec ?? (mirrorSpec = baseSpec.Mirrored())) : baseSpec;
        public bool Flipped { get; private set; }
        readonly Image sourceBase; Image source;
        readonly Dictionary<string, Image> partBase; Dictionary<string, Image> partSrc;
        readonly Dictionary<string, double> angles = new Dictionary<string, double>();   // 零件現在轉幾度（順時針為正）
        Bitmap scaled, baseScaled; int scaledW, scaledH;
        readonly Dictionary<string, Bitmap> partScaled = new Dictionary<string, Bitmap>();
        DispatcherTimer coast; string coastId; double coastA, coastT, coastStart;   // 人下來以後座位自己晃、慢慢停
        double squash;                                   // 彈跳床被踩下去多少（0～1）
        // 拖、丟（使用者 2026-12-08：可以自由拖動；丟出去在空中翻滾，落地像不倒翁晃一晃站好）
        bool dragging; int grabX, grabY;
        readonly List<(double t, double x, double y)> trail = new List<(double, double, double)>();
        DispatcherTimer flyTimer; int flyPhase;              // 0 沒在飛、1 在空中、2 落地在晃
        double fx, fy, fvx, fvy, fAngle, fSpin, flyLast, wobbleStart, wobbleFrom, wobbleAmp;   // fx, fy：底邊中點（實體像素）
        Bitmap rotated; int rotatedD;
        /// <summary>正在被拖、在空中、在晃：不能玩</summary>
        public bool Flying => dragging || flyPhase != 0;
        // 現在的位置和大小（實體像素）。圖是用 UpdateLayeredWindow 直接貼的，Form 的 Left／Top／Width 不會跟著更新，一律看這幾個
        public int XL { get; private set; }
        public int YT { get; private set; }
        public int PW { get; private set; }
        public int PH { get; private set; }
        public int XR => XL + PW;
        public int YB => YT + PH;

        public GearWindow(GearSpec spec, Image img, Dictionary<string, Image> parts)
        {
            baseSpec = spec; sourceBase = source = img; partBase = partSrc = parts ?? new Dictionary<string, Image>();
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = Forms.FormStartPosition.Manual;
            TopMost = true;
            Text = spec.Name;
            MouseDown += (_, e) =>
            {
                if (e.Button != Forms.MouseButtons.Left) return;
                StopFlying();
                var c = Forms.Cursor.Position;
                dragging = true; grabX = c.X - XL; grabY = c.Y - YT; Capture = true;
                Play.CancelOn(this);
                trail.Clear(); trail.Add((Toss.Now, c.X, c.Y));
            };
            MouseMove += (_, __) =>
            {
                if (!dragging) return;
                var c = Forms.Cursor.Position;
                var s = Forms.Screen.FromPoint(c);
                var (w, h) = SizeOn(s);
                var work = s.WorkingArea;
                var x = Math.Max(work.Left, Math.Min(work.Right - w, c.X - grabX));
                var y = Math.Max(s.Bounds.Top - h / 2, Math.Min(FloorY(s) - h, c.Y - grabY));   // 往上隨便拖，不能拖到地面下
                trail.Add((Toss.Now, c.X, c.Y));
                if (trail.Count > 64) trail.RemoveAll(p => Toss.Now - p.t > TossPhysics.SampleWindow * 2);
                Render(x, y, w, h);
            };
            MouseUp += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left && dragging)
                {
                    dragging = false; Capture = false;
                    var s = Forms.Screen.FromPoint(new Point(XL + PW / 2, YB - 2));
                    var dpi = Native.MonitorScale(s.Bounds);
                    var (vx, vy) = TossPhysics.ReleaseVelocity(trail, Toss.Now, TossPhysics.MaxSpeed * dpi);
                    if (YB >= FloorY(s) - 1 && Math.Abs(vx) < 150 * dpi && Math.Abs(vy) < 150 * dpi) Gears.Save(this);   // 放在地上、沒丟：就放這裡
                    else Launch(vx, vy);
                }
                if (e.Button == Forms.MouseButtons.Right) Gears.ShowMenu(this);
            };
        }

        protected override Forms.CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000; return cp; }   // LAYERED、TOOLWINDOW、NOACTIVATE
        }
        protected override bool ShowWithoutActivation => true;
        protected override void WndProc(ref Forms.Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE → MA_NOACTIVATE：點她不搶焦點
            base.WndProc(ref m);
        }

        /// <summary>螢幕縮放 × 人物大小下的像素大小</summary>
        public (int w, int h) SizeOn(Forms.Screen s)
        {
            var h = Spec.Height * Pet.Scale * Native.MonitorScale(s.Bounds);
            return ((int)Math.Round(h * source.Width / source.Height), (int)Math.Round(h));
        }

        /// <summary>地面那條線（和桌寵的腳一樣：工作區底往上抬一點）</summary>
        public static int FloorY(Forms.Screen s) => Pet.Floor(s, null).Bottom;

        /// <summary>擺在 x（實體像素，左邊），站在 s 這塊螢幕的地上；左右夾在螢幕裡</summary>
        public void PlaceAt(int x, Forms.Screen s)
        {
            var (w, h) = SizeOn(s);
            var work = s.WorkingArea;
            x = Math.Max(work.Left, Math.Min(work.Right - w, x));
            Render(x, FloorY(s) - h, w, h);
        }

        /// <summary>彈跳床被踩：0 = 原樣，1 = 壓到最扁</summary>
        public void SetSquash(double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            if (Math.Abs(v - squash) < 0.01) return;
            squash = v;
            Render(XL, YT, PW, PH);
        }

        public double Angle(string id) => angles.TryGetValue(id, out var a) ? a : 0;

        /// <summary>零件轉到 deg 度（順時針為正）。玩的人在控制：停掉自己晃</summary>
        public void SetAngle(string id, double deg) { coast?.Stop(); Turn(id, deg); }

        void Turn(string id, double deg)
        {
            if (Math.Abs(deg - Angle(id)) < 0.15) return;
            angles[id] = deg;
            if (Visible) Render(XL, YT, PW, PH);
        }

        /// <summary>沒人了：鞦韆座位從現在的角度自己晃、越晃越小；其他的（蹺蹺板）擺回水平。彈跳床回原樣</summary>
        public void Release()
        {
            SetSquash(0);
            foreach (var p in Spec.Parts)
            {
                var a = Angle(p.Id);
                if (coast != null && coast.IsEnabled && coastId == p.Id) continue;   // 已經在自己晃了
                if (Spec.Id == "swing" && Math.Abs(a) > 0.5)
                {
                    coastId = p.Id; coastA = a; coastT = 1.8; coastStart = Toss.Now;
                    if (coast == null) { coast = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(30) }; coast.Tick += (_, __) => CoastTick(); }
                    coast.Start();
                }
                else SetAngle(p.Id, 0);
            }
        }

        void CoastTick()
        {
            var t = Toss.Now - coastStart;
            var amp = coastA * Math.Exp(-t / 2.2);
            if (Math.Abs(amp) < 0.4 || !Visible) { coast.Stop(); Turn(coastId, 0); return; }
            Turn(coastId, amp * Math.Cos(2 * Math.PI * t / coastT));
        }

        /// <summary>零件上的點（底圖的比例，零件沒轉時的位置）在零件轉 deg 度時，螢幕上的實體像素</summary>
        public (double x, double y) AtPart(double[] p, string id, double deg)
        {
            var part = Spec.Part(id);
            if (part == null) return At(p);
            double cx = XL + part.At[0] * PW, cy = YT + part.At[1] * PH;
            double dx = XL + p[0] * PW - cx, dy = YT + p[1] * PH - cy;
            var r = deg * Math.PI / 180;
            return (cx + dx * Math.Cos(r) - dy * Math.Sin(r), cy + dx * Math.Sin(r) + dy * Math.Cos(r));
        }

        /// <summary>球會撞到的牆（螢幕上的實體像素）</summary>
        public IEnumerable<BallPhysics.Wall> BallWalls() => Spec.Walls.Select(w =>
        {
            var a = At(new[] { w[0], w[1] }); var b = At(new[] { w[2], w[3] });
            return new BallPhysics.Wall(a.x, a.y, b.x, b.y, w.Length > 4 ? w[4] : 0.5);
        });
        /// <summary>得分線（螢幕上的實體像素）；沒有就 null</summary>
        public BallPhysics.Line? ScoreLine()
        {
            if (Spec.Score == null || Spec.Score.Length < 6) return null;
            var a = At(new[] { Spec.Score[0], Spec.Score[1] }); var b = At(new[] { Spec.Score[2], Spec.Score[3] });
            return new BallPhysics.Line(a.x, a.y, b.x, b.y, Spec.Score[4], Spec.Score[5]);
        }

        /// <summary>腳踩的點換成螢幕上的實體像素（squash：彈跳床壓下去時床面跟著低一點）</summary>
        public (double x, double y) At(double[] p) => (XL + p[0] * PW, YT + p[1] * PH + (Spec.Id == "trampoline" ? squash * PH * 0.12 : 0));

        /// <summary>水平翻轉（右鍵）：圖鏡像、座標換成鏡像的那一份</summary>
        public void SetFlip(bool on)
        {
            if (on == Flipped) return;
            Flipped = on;
            source = on ? FlipX(sourceBase) : sourceBase;
            partSrc = on ? partBase.ToDictionary(kv => kv.Key, kv => FlipX(kv.Value)) : partBase;
            scaled?.Dispose(); scaled = null; scaledW = scaledH = 0;   // 重新縮
            if (PW > 0) Render(XL, YT, PW, PH);
        }
        static Image FlipX(Image img) { var c = (Image)img.Clone(); c.RotateFlip(RotateFlipType.RotateNoneFlipX); return c; }

        // ---------------- 丟出去：空中翻滾，落地不倒翁 ----------------
        void Launch(double vx, double vy)
        {
            var dpi = Native.MonitorScale(Forms.Screen.FromPoint(new Point(XL + PW / 2, YB)).Bounds);
            fx = XL + PW / 2.0; fy = YB; fvx = vx; fvy = vy; fAngle = 0;
            fSpin = Math.Max(-720, Math.Min(720, vx / dpi * 0.35));   // 橫著丟得越快轉得越快（度／秒）
            if (Math.Abs(fSpin) < 60 && Math.Abs(vy) > 400 * dpi) fSpin = 120 * (vx >= 0 ? 1 : -1);   // 直直往上丟也轉一點
            flyPhase = 1; flyLast = Toss.Now;
            if (flyTimer == null) { flyTimer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) }; flyTimer.Tick += (_, __) => FlyTick(); }
            flyTimer.Start();
        }

        void StopFlying()
        {
            if (flyPhase == 0) return;
            flyTimer?.Stop();
            flyPhase = 0;
            Render((int)Math.Round(fx - PW / 2.0), (int)Math.Round(fy - PH), PW, PH);
        }

        void FlyTick()
        {
            var now = Toss.Now;
            var dt = Math.Min(0.05, now - flyLast); flyLast = now;
            var s = Forms.Screen.FromPoint(new Point((int)fx, (int)Math.Min(fy, Forms.Screen.FromPoint(new Point((int)fx, 0)).Bounds.Bottom - 1)));
            var dpi = Native.MonitorScale(s.Bounds);
            var work = s.WorkingArea;
            var floor = FloorY(s);
            if (flyPhase == 1)
            {
                fvy += TossPhysics.Gravity * dpi * dt;
                fx += fvx * dt; fy += fvy * dt;
                fAngle += fSpin * dt;
                var half = PW / 2.0;
                if (fx - half < work.Left) { fx = work.Left + half; fvx = Math.Abs(fvx) * 0.5; fSpin = -fSpin * 0.6; }
                if (fx + half > work.Right) { fx = work.Right - half; fvx = -Math.Abs(fvx) * 0.5; fSpin = -fSpin * 0.6; }
                if (fy >= floor)
                {
                    // 落地：角度換成 -180～180；不倒翁——先轉回到 ±35 度以內，再越晃越小
                    fy = floor;
                    var a = ((fAngle % 360) + 540) % 360 - 180;
                    wobbleFrom = a;
                    wobbleAmp = Math.Max(-35, Math.Min(35, a == 0 ? 20 * Math.Sign(fSpin) : a));
                    if (Math.Abs(wobbleAmp) < 12) wobbleAmp = 12 * (wobbleAmp >= 0 ? 1 : -1);
                    wobbleStart = now; flyPhase = 2;
                }
                RenderRotated(fx, fy - PH / 2.0, PW / 2.0, PH / 2.0, fAngle);   // 空中：繞中心轉
                return;
            }
            // 落地在晃：0.22 秒內從落地的角度轉回 wobbleAmp，之後衰減擺動
            var t = now - wobbleStart;
            const double Right = 0.22, Period = 0.55, Decay = 0.45, Total = 2.2;
            double ang;
            if (t < Right) ang = wobbleFrom + (wobbleAmp - wobbleFrom) * (1 - Math.Pow(1 - t / Right, 2));
            else ang = wobbleAmp * Math.Exp(-(t - Right) / Decay) * Math.Cos(2 * Math.PI * (t - Right) / Period);
            if (t > Total || (t > Right + Period && Math.Abs(ang) < 0.3))
            {
                flyTimer.Stop(); flyPhase = 0;
                Render((int)Math.Round(Math.Max(work.Left, Math.Min(work.Right - PW, fx - PW / 2.0))), floor - PH, PW, PH);
                Gears.Save(this);
                Gears.Restack();
                return;
            }
            RenderRotated(fx, fy, PW / 2.0, PH, ang);   // 地上：繞底邊中點晃
        }

        /// <summary>轉著畫：器材上的 (px, py)（未轉時離左上角多遠）釘在螢幕的 (sx, sy)，繞它轉 deg 度</summary>
        void RenderRotated(double sx, double sy, double px, double py, double deg)
        {
            var w = PW; var h = PH;
            XL = (int)Math.Round(sx - px); YT = (int)Math.Round(sy - py);   // 未轉時的框（別的地方看位置用）
            Compose(w, h);
            var r = Math.Sqrt(Math.Max(px * px, (w - px) * (w - px)) + Math.Max(py * py, (h - py) * (h - py)));
            front?.Hide();   // 轉著的時候不蓋（落地站好再蓋回去）
            var d = (int)Math.Ceiling(r * 2) + 4;
            if (rotated == null || rotatedD != d) { rotated?.Dispose(); rotated = new Bitmap(d, d, PixelFormat.Format32bppPArgb); rotatedD = d; }
            using (var g = Graphics.FromImage(rotated))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.TranslateTransform(d / 2f, d / 2f);
                g.RotateTransform((float)deg);
                g.DrawImageUnscaled(scaled, (int)Math.Round(-px), (int)Math.Round(-py));
            }
            Layered.Update(this, rotated, (int)Math.Round(sx - d / 2.0), (int)Math.Round(sy - d / 2.0));
        }

        void Render(int x, int y, int w, int h)
        {
            if (w <= 0 || h <= 0) return;
            XL = x; YT = y;
            Compose(w, h);
            Layered.Update(this, scaled, x, y);
            UpdateFront();
        }

        // ---------------- 蓋在球前面的那一塊（籃框＋網子、整個球門） ----------------
        // 器材本身在桌寵後面、球在桌寵前面；這一塊另外開一個點得穿的透明視窗，放在球的上面，球才會「進網子裡」
        FrontWindow front; Bitmap frontBmp;
        public IntPtr FrontHandle => front != null && front.Visible ? front.Handle : IntPtr.Zero;

        void UpdateFront()
        {
            var f = Spec.Front;
            if (f == null || !Visible || flyPhase != 0 || scaled == null) { front?.Hide(); return; }
            int x0 = (int)Math.Floor(f[0] * PW), y0 = (int)Math.Floor(f[1] * PH), x1 = (int)Math.Ceiling(f[2] * PW), y1 = (int)Math.Ceiling(f[3] * PH);
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(PW, x1); y1 = Math.Min(PH, y1);
            if (x1 <= x0 || y1 <= y0) { front?.Hide(); return; }
            if (frontBmp == null || frontBmp.Width != x1 - x0 || frontBmp.Height != y1 - y0) { frontBmp?.Dispose(); frontBmp = new Bitmap(x1 - x0, y1 - y0, PixelFormat.Format32bppPArgb); }
            using (var g = Graphics.FromImage(frontBmp))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(scaled, new Rectangle(0, 0, x1 - x0, y1 - y0), new Rectangle(x0, y0, x1 - x0, y1 - y0), GraphicsUnit.Pixel);
            }
            if (front == null) front = new FrontWindow(Spec.Name);
            var was = front.Visible;
            if (!was) front.Show();
            Layered.Update(front, frontBmp, XL + x0, YT + y0);
            if (!was) Gears.Restack();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) front?.Hide();
        }
        protected override void Dispose(bool disposing)
        {
            coast?.Stop(); flyTimer?.Stop();   // 收起來：晃、飛的計時器停掉（DispatcherTimer 不跟著視窗走）
            if (disposing) { front?.Dispose(); frontBmp?.Dispose(); }
            base.Dispose(disposing);
        }

        sealed class FrontWindow : Forms.Form
        {
            public FrontWindow(string name)
            {
                FormBorderStyle = Forms.FormBorderStyle.None; ShowInTaskbar = false;
                StartPosition = Forms.FormStartPosition.Manual; TopMost = true; Text = name;
            }
            protected override Forms.CreateParams CreateParams
            {
                get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x20; return cp; }   // LAYERED、TOOLWINDOW、NOACTIVATE、TRANSPARENT（點得穿：點到的是下面的器材、桌寵）
            }
            protected override bool ShowWithoutActivation => true;
        }

        /// <summary>把底圖和零件畫進 scaled（w×h）</summary>
        void Compose(int w, int h)
        {
            PW = w; PH = h;
            if (scaled == null || scaledW != w || scaledH != h)
            {
                // 大小變了：底圖和零件先縮好存著（動的時候每一格只貼現成的圖，不重新縮）
                scaled?.Dispose(); baseScaled?.Dispose();
                foreach (var b in partScaled.Values) b.Dispose();
                partScaled.Clear();
                scaled = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                baseScaled = Scale(source, w, h);
                foreach (var p in Spec.Parts)
                    if (partSrc.TryGetValue(p.Id, out var img))
                    {
                        var pw = Math.Max(1, (int)Math.Round(p.Width * w));
                        partScaled[p.Id] = Scale(img, pw, Math.Max(1, (int)Math.Round(pw * (double)img.Height / img.Width)));
                    }
                scaledW = w; scaledH = h;
            }
            using (var g = Graphics.FromImage(scaled))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (squash > 0)
                {
                    var sh = (int)Math.Round(h * (1 - squash * 0.12));   // 壓扁：底不動，往下壓
                    g.DrawImage(source, new Rectangle(0, h - sh, w, sh));
                }
                else g.DrawImageUnscaled(baseScaled, 0, 0);
                g.InterpolationMode = InterpolationMode.Bilinear;
                foreach (var p in Spec.Parts)
                {
                    if (!partScaled.TryGetValue(p.Id, out var bm)) continue;
                    var st = g.Save();
                    g.TranslateTransform((float)(p.At[0] * w), (float)(p.At[1] * h));
                    g.RotateTransform((float)Angle(p.Id));
                    g.DrawImage(bm, (float)(-p.Pivot[0] * bm.Width), (float)(-p.Pivot[1] * bm.Height), bm.Width, bm.Height);
                    g.Restore(st);
                }
            }
        }

        static Bitmap Scale(Image img, int w, int h)
        {
            var bm = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bm))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, new Rectangle(0, 0, w, h));
            }
            return bm;
        }
    }

    /// <summary>每像素透明的視窗（UpdateLayeredWindow）：透明的地方滑鼠會穿過去</summary>
    static class Layered
    {
        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, int key, ref BLEND blend, int flags);

        public static void Update(Forms.Form f, Bitmap bmp, int x, int y)
        {
            var screen = GetDC(IntPtr.Zero);
            var mem = CreateCompatibleDC(screen);
            var hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            var old = SelectObject(mem, hbmp);
            try
            {
                var pos = new PT { X = x, Y = y }; var size = new SZ { W = bmp.Width, H = bmp.Height }; var src = new PT();
                var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };   // AC_SRC_OVER、AC_SRC_ALPHA
                UpdateLayeredWindow(f.Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2);   // ULW_ALPHA
            }
            finally
            {
                SelectObject(mem, old); DeleteObject(hbmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }

    /// <summary>擺出來的器材：讀 gear.json、擺出／收起、記位置、跟著模式和主桌寵的隱藏、層級</summary>
    static class Gears
    {
        static Pet pet;
        static Dictionary<string, GearSpec> specs;
        static readonly Dictionary<string, GearWindow> placed = new Dictionary<string, GearWindow>();
        static bool shown;

        public static string Dir => Path.Combine(Store.Install, "web", "gear");

        public static void Init(Pet p) { pet = p; Load(); Sync(); }

        /// <summary>gear.json 裡的器材（照檔案裡的順序）</summary>
        public static IReadOnlyList<GearSpec> Specs { get { Load(); return specs.Values.ToList(); } }
        public static bool IsPlaced(string id) => placed.ContainsKey(id) || Saved().ContainsKey(id);
        public static IEnumerable<GearWindow> Visible => shown ? placed.Values.Where(g => g.Visible).ToList() : Enumerable.Empty<GearWindow>();

        static void Load()
        {
            if (specs != null) return;
            specs = new Dictionary<string, GearSpec>();
            try
            {
                if (!(Store.ReadJson(Path.Combine(Dir, "gear.json")) is Dictionary<string, object> all)) return;
                foreach (var kv in all)
                {
                    if (!(kv.Value is Dictionary<string, object> d)) continue;
                    var s = new GearSpec { Id = kv.Key, Name = d.TryGetValue("name", out var n) ? n as string ?? kv.Key : kv.Key, Image = d["image"] as string, Height = Convert.ToDouble(d["height"]) };
                    if (d.TryGetValue("points", out var ps) && ps is Dictionary<string, object> pd)
                        foreach (var p in pd) if (p.Value is object[] a && a.Length == 2) s.Points[p.Key] = new[] { Convert.ToDouble(a[0]), Convert.ToDouble(a[1]) };
                    if (d.TryGetValue("path", out var pa) && pa is object[] list)
                        foreach (var p in list) if (p is object[] a && a.Length == 2) s.Path.Add(new[] { Convert.ToDouble(a[0]), Convert.ToDouble(a[1]) });
                    if (d.TryGetValue("walls", out var wl) && wl is object[] walls)
                        foreach (var w in walls) if (w is object[] a && a.Length >= 4) s.Walls.Add(a.Select(Convert.ToDouble).ToArray());
                    if (d.TryGetValue("score", out var sc) && sc is object[] sa && sa.Length >= 6) s.Score = sa.Select(Convert.ToDouble).ToArray();
                    if (d.TryGetValue("front", out var fr) && fr is object[] fa && fa.Length == 4) s.Front = fa.Select(Convert.ToDouble).ToArray();
                    if (d.TryGetValue("ball", out var bl) && bl is Dictionary<string, object> bd)
                    {
                        s.BallImage = bd["image"] as string;
                        s.BallRadius = bd.TryGetValue("radius", out var rv) ? Convert.ToDouble(rv) : 16;
                        if (bd.TryGetValue("bounce", out var bv)) s.BallBounce = Convert.ToDouble(bv);
                    }
                    if (d.TryGetValue("parts", out var pt) && pt is object[] parts)
                        foreach (var p in parts)
                            if (p is Dictionary<string, object> q && q.TryGetValue("pivot", out var pv) && pv is object[] pva && q.TryGetValue("at", out var at) && at is object[] ata)
                                s.Parts.Add(new GearPart
                                {
                                    Id = q["id"] as string, Image = q["image"] as string,
                                    Pivot = new[] { Convert.ToDouble(pva[0]), Convert.ToDouble(pva[1]) },
                                    At = new[] { Convert.ToDouble(ata[0]), Convert.ToDouble(ata[1]) },
                                    Width = q.TryGetValue("width", out var wv) ? Convert.ToDouble(wv) : 1,
                                });
                    specs[s.Id] = s;
                }
            }
            catch (Exception e) { Store.Log("讀 gear.json 失敗: " + e.Message); }
        }

        static Dictionary<string, object> Saved()
        {
            if (Store.Settings.TryGetValue("gear", out var v) && v is Dictionary<string, object> d) return d;
            var n = new Dictionary<string, object>(); Store.Settings["gear"] = n; return n;
        }

        /// <summary>右鍵「擺出器材」點了某一樣：沒擺就擺出來（主桌寵附近的空地），擺了就收起</summary>
        public static void Toggle(string id)
        {
            Hitch.Mark("擺／收器材 " + id);
            if (IsPlaced(id)) { Remove(id); return; }
            Load();
            if (!specs.ContainsKey(id)) return;
            var s = Forms.Screen.FromHandle(pet.Handle);
            Saved()[id] = new Dictionary<string, object> { ["x"] = FreeSpot(id, s), ["b"] = GearWindow.FloorY(s) };
            Store.SaveSettings();
            Sync();
        }

        public static void Remove(string id)
        {
            if (placed.TryGetValue(id, out var g)) { Play.CancelOn(g); Balls.Remove(g); placed.Remove(id); g.Close(); g.Dispose(); }
            Saved().Remove(id);
            Store.SaveSettings();
        }
        public static void RemoveAll() { foreach (var id in Saved().Keys.ToList()) Remove(id); }

        /// <summary>新擺的放哪：螢幕中間往兩邊找，不跟已經擺著的疊在一起</summary>
        static int FreeSpot(string id, Forms.Screen s)
        {
            var spec = specs[id];
            var h = spec.Height * Pet.Scale * Native.MonitorScale(s.Bounds);
            int w;
            using (var img = Image.FromFile(Path.Combine(Dir, spec.Image))) w = (int)Math.Round(h * img.Width / img.Height);
            var work = s.WorkingArea;
            var taken = placed.Values.Where(g => Forms.Screen.FromHandle(g.Handle).DeviceName == s.DeviceName).Select(g => (g.XL - 20, g.XR + 20)).ToList();
            var step = Math.Max(40, w / 2);
            for (int k = 0; k < 40; k++)
            {
                var x = work.Left + work.Width / 2 - w / 2 + (k % 2 == 0 ? 1 : -1) * (k + 1) / 2 * step;
                if (x < work.Left || x + w > work.Right) continue;
                if (!taken.Any(t => x < t.Item2 && x + w > t.Item1)) return x;
            }
            return work.Left + work.Width / 2 - w / 2;
        }

        public static void Save(GearWindow g)
        {
            Saved()[g.Spec.Id] = new Dictionary<string, object> { ["x"] = g.XL, ["b"] = g.YB, ["flip"] = g.Flipped };
            Store.SaveSettings();
        }

        /// <summary>對一遍：活潑模式、主桌寵沒藏起來時把記著的都擺出來，不然都藏起來。模式、隱藏、人物大小變了時調</summary>
        public static void Sync()
        {
            if (pet == null) return;
            Balconies.Sync(pet);   // 陽台（Balcony.cs）：不分模式，跟著主桌寵藏
            Load();
            var want = Modes.IsLively && !pet.Concealed;
            if (!want)
            {
                if (shown) foreach (var g in placed.Values) { Play.CancelOn(g); g.Hide(); }
                Balls.HideAll();
                Foods.HideAll();
                shown = false;
                return;
            }
            foreach (var kv in Saved().ToList())
            {
                if (!specs.TryGetValue(kv.Key, out var spec)) continue;
                if (!placed.TryGetValue(kv.Key, out var g))
                {
                    Hitch.Mark("開器材視窗 " + kv.Key);
                    Image img;
                    var parts = new Dictionary<string, Image>();
                    try
                    {
                        img = Image.FromFile(Path.Combine(Dir, spec.Image));
                        foreach (var p in spec.Parts) parts[p.Id] = Image.FromFile(Path.Combine(Dir, p.Image));
                    }
                    catch (Exception e) { Store.Log("器材圖讀不到: " + e.Message); continue; }
                    g = new GearWindow(spec, img, parts);
                    placed[kv.Key] = g;
                }
                var d = kv.Value as Dictionary<string, object>;
                int x = d != null && d.TryGetValue("x", out var xv) ? Convert.ToInt32(xv) : 0;
                int b = d != null && d.TryGetValue("b", out var bv) ? Convert.ToInt32(bv) : 0;
                g.SetFlip(d != null && d.TryGetValue("flip", out var fv) && fv is bool fb && fb);
                var s = Forms.Screen.AllScreens.FirstOrDefault(sc => sc.Bounds.Contains(x + 10, b - 2)) ?? Forms.Screen.FromHandle(pet.Handle);
                if (!g.Visible) { g.Show(); }
                if (!Play.IsBusy(g) && !g.Flying) g.PlaceAt(x, s);
                if (spec.BallImage != null) Balls.Show(g);
            }
            Balls.ShowLoose();
            shown = true;
            Restack();
        }

        /// <summary>器材放在最下面那隻桌寵的正下面（桌寵站在它前面）；點心、球放在最上面那隻桌寵的正上面（永遠在角色前面）。層級（置頂／普通）跟著桌寵。主桌寵對層級時（每 0.3 秒）一起調</summary>
        public static void Restack()
        {
            if (!shown || (placed.Count == 0 && !Balls.HasLoose && !Foods.Any)) return;
            var pets = new HashSet<IntPtr>(Toss.Bodies.Where(b => b.TossHandle != IntPtr.Zero).Select(b => b.TossHandle));
            var low = Native.Lowest(pets);
            if (low == IntPtr.Zero) return;
            // 點心、球永遠在角色前面（使用者 2026-12-08 要的）：放在最上面那隻桌寵的正上面
            var high = Native.Highest(pets);
            foreach (var f in Foods.All) if (f.Visible) { Native.PlaceAbove(f.Handle, high); high = f.Handle; }
            foreach (var b in Balls.All) if (b.Visible) { Native.PlaceAbove(b.Handle, high); high = b.Handle; }
            // 籃框＋網子、球門：蓋在球前面（使用者 2026-12-08）
            foreach (var g in placed.Values) { var fh = g.FrontHandle; if (fh != IntPtr.Zero) { Native.PlaceAbove(fh, high); high = fh; } }
            // 器材在最下面那隻桌寵的後面
            foreach (var g in placed.Values) if (g.Visible) { Native.PlaceBelow(g.Handle, low); low = g.Handle; }
        }

        /// <summary>器材的右鍵：收起這一樣、全部收起</summary>
        public static void ShowMenu(GearWindow g)
        {
            var menu = new Forms.ContextMenuStrip();
            var one = new Forms.ToolStripMenuItem($"收起{g.Spec.Name}");
            one.Click += (_, __) => Remove(g.Spec.Id);
            var all = new Forms.ToolStripMenuItem("全部收起");
            all.Click += (_, __) => RemoveAll();
            var flip = new Forms.ToolStripMenuItem("水平翻轉") { Checked = g.Flipped };
            flip.Click += (_, __) => { Play.CancelOn(g); g.SetFlip(!g.Flipped); Save(g); if (g.Spec.BallImage != null) Balls.Show(g); };
            menu.Items.Add(flip); menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(one); menu.Items.Add(all);
            MenuStyle.Apply(menu, UiTheme.For(MainCharacter));
            Lang.Apply(menu.Items);
            menu.Closed += (_, __) => menu.BeginInvoke(new Action(menu.Dispose));
            menu.Show(Forms.Cursor.Position);
        }

        /// <summary>主桌寵的角色 id（給成就事件用；同伴用她自己的 Character）</summary>
        /// <summary>主桌寵現在是誰（器材、球的右鍵配色跟著她）</summary>
        public static string MainCharacter => pet?.FocusCharacter;   // 大家平級：選單樣式跟最近互動的那隻
        public static string CharacterOf(ITossBody b) => b is Companion c ? c.Character : pet?.FocusCharacter;
        /// <summary>玩完了：告訴主桌寵頁面（成就預留：頁面發 deskpet-gear 事件，現在沒有東西接）</summary>
        public static void Played(string gear, ITossBody b, bool? scored = null)
        {
            if (b != null) Wallet.Reward("play");   // 玩一次器材、踢一次球：一點 Token
            Wallet.Count("gear");   // 成就「玩器材」：她玩、你玩都算
            var who = b == null ? "" : CharacterOf(b);
            pet?.Js($"gearPlayed({{gear:{Pet.Q(gear)},character:{Pet.Q(who ?? "")},scored:{(scored == null ? "null" : scored.Value ? "true" : "false")},by:{Pet.Q(b == null ? "user" : "pet")}}})");
        }
        /// <summary>你丟進的：在場閒著的都開心一下（只有表情）</summary>
        public static void UserScored(string gear)
        {
            Played(gear, null, true);
            foreach (var b in Toss.Bodies) if (b.TossReady && !Play.IsPlaying(b)) b.TossJs("gearCheer()");
        }
    }
}
