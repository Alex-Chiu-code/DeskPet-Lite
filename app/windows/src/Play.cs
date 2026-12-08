using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 玩器材（DeskPet-Lite 第 5 批）。她閒著時網頁發 { wander: 'play' }，這裡挑一樣沒人在玩的器材，走過去照劇本演；
    /// 你把她拖到器材上放手也會開始玩（DropOn）。一樣器材一次一隻。
    /// 劇本是一串「段落」：每段多久、這段時間裡腳在哪（實體像素）、開始時叫網頁演什麼（gearCue）。
    /// 玩的時候不受重力、不會被拉回地面（Toss.Settle / KeepAboveFloor 看 IsPlaying）；被抓起來、被丟、AI 開始工作就停（Cancel），
    /// 停在半空中的話有重力就掉下來。玩完發成就事件（Gears.Played，現在沒有東西接）。
    /// 蹺蹺板要兩隻：第一隻坐上去等（每秒問一下同一塊地上閒著的同伴要不要來），10 秒沒人來就下來；
    /// 有人來了兩隻一起上下幾輪再一起下來。其中一隻被抓走，另一隻也跳下來。
    /// </summary>
    static class Play
    {
        sealed class Seg
        {
            public double Dur;
            public Func<double, (double x, double y)> At;   // t：這段的 0～1
            public string Cue; public int Dir;
            public Func<string> CueF;                       // 到這段時才決定演什麼（看球進了沒）
            public Action<double> Also;                     // 這段每一格順便做的（彈跳床壓下去）
        }
        sealed class Job
        {
            public GearWindow Gear; public List<Seg> Segs; public int I = -1; public double Start;
            public BallWindow Ball; public bool Launched;   // 籃框、足球門：用哪顆球、丟出去了沒
        }
        // 蹺蹺板上的兩隻：A 先來（Side：A 坐哪一頭，-1 左、1 右），Wait 是 A 在等的那一段
        sealed class Saw
        {
            public ITossBody A, B; public int Side; public Seg Wait; public double NextInvite;
        }

        static readonly Dictionary<ITossBody, Job> jobs = new Dictionary<ITossBody, Job>();
        static readonly Dictionary<GearWindow, Saw> saws = new Dictionary<GearWindow, Saw>();
        static readonly Dictionary<ITossBody, (double deg, double at)> tilts = new Dictionary<ITossBody, (double, double)>();
        static DispatcherTimer timer;
        static readonly Random rnd = new Random();

        public static bool IsPlaying(ITossBody b) => jobs.ContainsKey(b);
        static readonly Dictionary<ITossBody, double> endedAt = new Dictionary<ITossBody, double>();
        /// <summary>在玩、或剛玩完（落地的蹦一下還沒跳完）：先別重量看得見的範圍。
        /// 網頁量的是畫面上的框，歪著、蹦起來時量到的腳會偏掉，拿去擺位置她會陷進地裡或浮起來</summary>
        public static bool Holds(ITossBody b) => jobs.ContainsKey(b) || (endedAt.TryGetValue(b, out var t) && Toss.Now - t < 0.8);
        public static bool IsBusy(GearWindow g) => jobs.Values.Any(j => j.Gear == g);
        /// <summary>蹺蹺板上有一隻在等伴</summary>
        static bool Joinable(GearWindow g) =>
            saws.TryGetValue(g, out var s) && s.B == null && jobs.TryGetValue(s.A, out var j) && j.I >= 0 && j.Segs[j.I] == s.Wait;

        /// <summary>網頁要去玩：挑最近的、沒人在玩、跟她站在同一塊地上的器材。回傳 false = 沒得玩</summary>
        public static bool Start(ITossBody b, bool ball = false)
        {
            if (!Modes.IsLively || jobs.ContainsKey(b) || Platforms.IsRiding(b) || !Toss.TryRead(b, out var m)) return false;
            var feetX = (m.Left + m.Right) / 2;
            var g = Gears.Visible.Where(x => !x.Flying && (!IsBusy(x) || Joinable(x)) && Math.Abs(m.Bottom - x.YB) < 8 * b.TossDpi
                    && (x.Spec.BallImage == null || BallReady(Balls.For(x), m, b.TossDpi)))
                .OrderBy(x => Joinable(x) ? 0 : 1).ThenBy(x => Math.Abs((x.XL + x.XR) / 2.0 - feetX)).FirstOrDefault();
            // 天上掉下來的散球：比最近的器材還近（或沒器材）就去踢它（有人在等蹺蹺板的話先陪她）
            var loose = Balls.Loose;
            if (loose != null && BallReady(loose, m, b.TossDpi)
                && (ball || g == null || (!Joinable(g) && Math.Abs(loose.X - feetX) < Math.Abs((g.XL + g.XR) / 2.0 - feetX))))
                return KickAround(b, loose, m);
            if (g == null) return false;
            if (g.Spec.Id == "seesaw") return Seesaw(b, g, m, walk: true);
            if (g.Spec.BallImage != null) return BallGame(b, g, m);
            var segs = Script(b, g, m, walk: true);
            if (segs == null) return false;
            Begin(b, g, segs);
            return true;
        }

        /// <summary>放手時腳在某樣器材上方（沒在玩）：直接玩起來。回傳 true = 接手了</summary>
        public static bool DropOn(ITossBody b)
        {
            if (!Modes.IsLively || jobs.ContainsKey(b) || !Toss.TryRead(b, out var m)) return false;
            var feetX = (m.Left + m.Right) / 2;
            var g = Gears.Visible.FirstOrDefault(x => !x.Flying && (!IsBusy(x) || Joinable(x)) && feetX >= x.XL && feetX <= x.XR && m.Bottom <= x.YB + 4);
            if (g == null) return false;
            if (g.Spec.BallImage != null) { PlayAfterLanding(b); return false; }   // 籃框、球門站不上去：先掉到地上
            if (g.Spec.Id == "seesaw")
            {
                if (!Seesaw(b, g, m, walk: false)) return false;
                b.TossJs("gearDropped()");   // 你放上去的：暫時不演 AI 工作（網頁 gearBreak），玩完回去
                return true;
            }
            var segs = Script(b, g, m, walk: false);
            if (segs == null) return false;
            b.TossJs("gearDropped()");   // 你放上去的：暫時不演 AI 工作（網頁 gearBreak），玩完回去
            Begin(b, g, segs);
            return true;
        }

        /// <summary>停下（被抓、被丟、AI 開始工作）：器材放開；在半空中的話交給重力</summary>
        public static void Cancel(ITossBody b, string why = "cancel")
        {
            if (InDuel(b)) EndDuel(null, b);   // 鬥牛中被抓走、AI 開始工作：整場結束（另一隻收場，她照下面停下）
            if (!jobs.TryGetValue(b, out var j)) return;
            jobs.Remove(b);
            tilts.Remove(b);
            endedAt[b] = Toss.Now;
            if (j.Ball != null && j.Ball.HeldBy == b) j.Ball.Launch(0, 0, null);   // 拿著球被抓走：球掉下去
            b.TossJs($"gearCue('stop'); wanderDone({Pet.Q(why)})");
            b.TossStopped();
            // 蹺蹺板上的另一隻也下來
            if (j.Gear == null) return;   // 散球
            if (saws.TryGetValue(j.Gear, out var s) && (s.A == b || s.B == b))
            {
                saws.Remove(j.Gear);
                var other = s.A == b ? s.B : s.A;
                if (other != null && jobs.ContainsKey(other)) Bail(other, j.Gear);
            }
            if (!IsBusy(j.Gear)) j.Gear.Release();
        }
        /// <summary>器材被拖、被收起：在上面玩的停下</summary>
        public static void CancelOn(GearWindow g) { foreach (var b in jobs.Where(kv => kv.Value.Gear == g).Select(kv => kv.Key).ToList()) Cancel(b); }

        static Job Begin(ITossBody b, GearWindow g, List<Seg> segs)
        {
            Motion.Take(b, Motion.By.Play);   // 走路、丟出去、站在視窗上的先放手（Motion.cs）
            var job = jobs[b] = new Job { Gear = g, Segs = segs };
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) };
                timer.Tick += (_, __) => Tick();
            }
            if (!timer.IsEnabled) timer.Start();
            return job;
        }

        static double lastTick;
        static void Tick()
        {
            var now = Toss.Now;
            if (lastTick > 0 && jobs.Count > 0) Hitch.Gap("器材動畫", (now - lastTick) * 1000);   // 卡頓記錄（Hitch.cs）
            lastTick = now;
            foreach (var b in jobs.Keys.ToList())
            {
                if (!jobs.TryGetValue(b, out var j)) continue;   // 這一輪裡被別隻帶著停掉了（蹺蹺板）
                if (!Modes.IsLively || !b.TossReady || !(j.Gear?.Visible ?? j.Ball?.Visible ?? false)) { Cancel(b); continue; }
                if (j.I < 0) { j.I = 0; j.Start = now; Cue(b, j.Segs[0]); }
                var seg = j.Segs[j.I];
                var t = seg.Dur <= 0 ? 1 : (now - j.Start) / seg.Dur;
                while (t >= 1 && j.I < j.Segs.Count - 1)
                {
                    seg.Also?.Invoke(1);
                    j.Start += seg.Dur; j.I++; seg = j.Segs[j.I];
                    Cue(b, seg);
                    t = seg.Dur <= 0 ? 1 : (now - j.Start) / seg.Dur;
                }
                t = Math.Min(1, t);
                var (x, y) = seg.At(t);
                seg.Also?.Invoke(t);
                Feet(b, x, y);
                if (t >= 1 && j.I == j.Segs.Count - 1) Done(b, j);
            }
            if (jobs.Count == 0) { timer.Stop(); lastTick = 0; }
        }

        static void Cue(ITossBody b, Seg s)
        {
            var c = s.CueF?.Invoke() ?? s.Cue;
            if (c != null) b.TossJs($"gearCue({Pet.Q(c)}, {s.Dir})");
        }

        static void Done(ITossBody b, Job j)
        {
            if (InDuel(b)) { jobs.Remove(b); tilts.Remove(b); DuelPartDone(b); return; }   // 鬥牛的一輪演完：原地等下一輪，不算玩完
            jobs.Remove(b);
            tilts.Remove(b);
            endedAt[b] = Toss.Now;
            if (j.Gear != null)
            {
                if (saws.TryGetValue(j.Gear, out var s) && !(s.A != null && jobs.ContainsKey(s.A)) && !(s.B != null && jobs.ContainsKey(s.B))) saws.Remove(j.Gear);
                if (!IsBusy(j.Gear)) j.Gear.Release();
            }
            if (j.Ball != null && j.Ball.HeldBy == b) j.Ball.Launch(0, 0, null);
            b.TossJs("gearCue('done')");
            b.TossStopped();
            if (j.Gear == null) Gears.Played("ball", b);
            else Gears.Played(j.Gear.Spec.Id, b, j.Ball != null ? ScoredBy(j, b) : (bool?)null);
        }

        /// <summary>把她的腳（看得見的人物底邊中間）放到 (x, y)</summary>
        static void Feet(ITossBody b, double x, double y)
        {
            if (!Toss.TryRead(b, out var m)) return;
            Native.MoveTo(b.TossHandle, (int)Math.Round(m.X + x - (m.Left + m.Right) / 2), (int)Math.Round(m.Y + y - m.Bottom));
        }

        /// <summary>人物跟著座位／板子歪（網頁 gearTilt；變得夠多、隔夠久才送，不每一格都叫網頁）</summary>
        /// <summary>翻跟斗：繞身體中間轉（gearSpin）；轉完一圈送 0 擺正</summary>
        static void Spin(ITossBody b, double deg)
        {
            var now = Toss.Now;
            var full = Math.Abs(deg) >= 359.9;
            if (tilts.TryGetValue(b, out var last) && !full && (Math.Abs(deg - last.deg) < 4 || now - last.at < 0.03)) return;
            if (full && tilts.TryGetValue(b, out last) && Math.Abs(last.deg) >= 359.9) return;
            tilts[b] = (deg, now);
            b.TossJs($"gearSpin({(full ? "0" : deg.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture))})");
            if (full) tilts[b] = (deg, now);
        }

        static void Tilt(ITossBody b, double deg)
        {
            var now = Toss.Now;
            if (tilts.TryGetValue(b, out var last) && (Math.Abs(deg - last.deg) < 0.6 || now - last.at < 0.04)) return;
            tilts[b] = (deg, now);
            b.TossJs($"gearTilt({deg.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)})");
        }

        // ---------------- 劇本 ----------------

        static Seg Walk((double x, double y) a, double toX, double speed, int dir) =>
            new Seg { Dur = Math.Abs(toX - a.x) / speed, At = t => (a.x + (toX - a.x) * t, a.y), Cue = "walk", Dir = dir };
        static Seg Line((double x, double y) a, (double x, double y) b, double dur, string cue, int dir = 0) =>
            new Seg { Dur = dur, At = t => (a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t), Cue = cue, Dir = dir };
        /// <summary>跳：從 a 到 b，中間比兩點中較高的那個再高 h</summary>
        static Seg Arc((double x, double y) a, (double x, double y) b, double h, double dur, string cue, int dir = 0) =>
            new Seg
            {
                Dur = dur, Cue = cue, Dir = dir,
                At = t =>
                {
                    var top = Math.Min(a.y, b.y) - h;
                    // 兩段拋物線接起來：前半從 a 升到 top，後半從 top 落到 b（時間平均分）
                    var y = t < 0.5 ? a.y + (top - a.y) * (1 - (1 - 2 * t) * (1 - 2 * t)) : top + (b.y - top) * ((2 * t - 1) * (2 * t - 1));
                    return (a.x + (b.x - a.x) * t, y);
                }
            };

        static List<Seg> Script(ITossBody b, GearWindow g, TossPhysics.Mover m, bool walk)
        {
            var dpi = b.TossDpi;
            var speed = Wander.SpeedOf(Modes.Get<string>(Modes.Lively, "walkSpeed") ?? "mid") * dpi;
            var feet = ((m.Left + m.Right) / 2, m.Bottom);
            var floorY = (double)g.YB;
            switch (g.Spec.Id)
            {
                case "slide": return Slide(g, feet, floorY, speed, dpi, walk);
                case "trampoline": return Trampoline(b, g, m, feet, floorY, speed, dpi, walk);
                case "swing": return Swing(b, g, feet, floorY, speed, dpi, walk);
                default: return null;
            }
        }

        static List<Seg> Slide(GearWindow g, (double x, double y) feet, double floorY, double speed, double dpi, bool walk)
        {
            var s = g.Spec;
            if (s.P("ladder") == null || s.P("top") == null || s.Path.Count < 2) return null;
            var M = s.Mirror;   // 翻過來的滑梯往左滑
            var segs = new List<Seg>();
            var ladder = g.At(s.P("ladder")); ladder.y = floorY;
            var top = g.At(s.P("top"));
            var path = s.Path.Select(g.At).ToList();
            (double x, double y) exit = s.P("exit") != null ? g.At(s.P("exit")) : (path[path.Count - 1].x + M * 40 * dpi, floorY);
            exit.y = floorY;
            if (walk)
            {
                segs.Add(Walk(feet, ladder.x, speed, ladder.x >= feet.x ? 1 : -1));
                segs.Add(Line(ladder, (ladder.x, top.y), (ladder.y - top.y) / (130 * dpi), "climb"));   // 爬梯子
                segs.Add(Line((ladder.x, top.y), top, 0.3, "walk", top.x >= ladder.x ? 1 : -1));       // 走到平台上
            }
            else segs.Add(Arc(feet, top, 30 * dpi, 0.45, "jump", top.x >= feet.x ? 1 : -1));                // 放手在滑梯上：跳到平台上
            segs.Add(Line(top, path[0], 0.35, "walk", M));
            segs.Add(new Seg { Dur = 0.25, At = t => path[0], Cue = "ready", Dir = M });
            // 滑下來：沿滑道等加速
            var len = new List<double> { 0 };
            for (int i = 1; i < path.Count; i++) len.Add(len[i - 1] + Math.Sqrt(Math.Pow(path[i].x - path[i - 1].x, 2) + Math.Pow(path[i].y - path[i - 1].y, 2)));
            var total = len[len.Count - 1];
            segs.Add(new Seg
            {
                Dur = 0.95, Cue = "slide", Dir = M,
                At = t =>
                {
                    var d = total * t * t;
                    int i = 1; while (i < len.Count - 1 && len[i] < d) i++;
                    var k = len[i] - len[i - 1] <= 0 ? 0 : (d - len[i - 1]) / (len[i] - len[i - 1]);
                    return (path[i - 1].x + (path[i].x - path[i - 1].x) * k, path[i - 1].y + (path[i].y - path[i - 1].y) * k);
                }
            });
            segs.Add(Arc(path[path.Count - 1], exit, 25 * dpi, 0.4, "land", M));
            segs.Add(new Seg { Dur = 0.6, At = t => exit, Cue = "cheer", Dir = M });
            return segs;
        }

        // 彈跳床（使用者 2026-12-08 照 AIC）：跳 9～13 下、一下比一下高（最高快碰到螢幕頂），每一下換表情（開心／嚇一跳輪流），
        // 跳很高時一半機會在空中前空翻或後空翻（繞身體中間轉一圈）；跳完跳下床
        static List<Seg> Trampoline(ITossBody b, GearWindow g, TossPhysics.Mover m, (double x, double y) feet, double floorY, double speed, double dpi, bool walk)
        {
            var s = g.Spec;
            if (s.P("bed") == null) return null;
            var segs = new List<Seg>();
            var bed = g.At(s.P("bed"));
            var dir = bed.x >= feet.x ? 1 : -1;
            var half = (g.XR - g.XL) / 2.0;
            if (walk)
            {
                var side = (bed.x - dir * (half + 20 * dpi), floorY);
                segs.Add(Walk(feet, side.Item1, speed, dir));
                segs.Add(Arc(side, bed, 40 * dpi, 0.45, "jump", dir));
            }
            else segs.Add(Arc(feet, bed, 20 * dpi, 0.35, "jump", dir));
            var g0 = TossPhysics.Gravity * dpi;
            var sink = 0.12 * (g.YB - g.YT);   // 床面壓下去多深（和 GearWindow.At 一致）
            var n = 9 + rnd.Next(5);
            var workTop = Forms.Screen.FromPoint(new System.Drawing.Point((int)bed.x, (int)bed.y)).WorkingArea.Top;
            var room = bed.y - workTop - (m.Bottom - m.Top) * 1.15;          // 頭不出螢幕
            var hmax = Math.Max(120 * dpi, Math.Min(520 * dpi, room));
            for (int i = 0; i < n; i++)
            {
                var h = 50 * dpi + (hmax - 50 * dpi) * (i + 1) / n;
                // 壓下去（床面跟著）、彈上去、落下來
                segs.Add(new Seg { Dur = 0.14, Cue = "crouch", At = t => (bed.x, bed.y + sink * Math.Sin(t * Math.PI)), Also = t => g.SetSquash(Math.Sin(t * Math.PI)) });
                var up = Arc(bed, bed, h, 2 * Math.Sqrt(2 * h / g0), i % 2 == 0 ? "bounce" : "bounce2");
                if (h > hmax * 0.7 && rnd.NextDouble() < 0.55)
                {
                    // 翻跟斗：前空翻往她面向的那邊轉、後空翻反過來；起跳後 15%～85% 轉完一圈，落下時已經站直
                    var front = rnd.NextDouble() < 0.5;
                    var sign = (front ? 1 : -1) * dir;
                    up.Cue = front ? "flipF" : "flipB";
                    up.Also = t => Spin(b, t < 0.15 ? 0 : t > 0.85 ? 360 * sign : 360 * sign * (t - 0.15) / 0.7);
                }
                segs.Add(up);
            }
            var off = (bed.x + dir * (half + 40 * dpi), floorY);
            segs.Add(new Seg { Dur = 0.12, Cue = "crouch", At = t => (bed.x, bed.y + sink * Math.Sin(t * Math.PI)), Also = t => g.SetSquash(Math.Sin(t * Math.PI)) });
            segs.Add(Arc(bed, off, 60 * dpi, 0.55, "jump", dir));
            segs.Add(new Seg { Dur = 0.3, At = t => off, Cue = "land", Dir = dir });
            return segs;
        }

        // 鞦韆：跳上座位，越盪越高（人跟著座位歪），大約 8 秒後在往前盪到最高時跳下來；座位自己再晃一陣
        const double SwingMax = 24, SwingPeriod = 1.8, SwingRamp = 3;
        static List<Seg> Swing(ITossBody who, GearWindow g, (double x, double y) feet, double floorY, double speed, double dpi, bool walk)
        {
            var s = g.Spec;
            var seatP = s.P("seat");
            if (seatP == null || s.Part("seat") == null) return null;
            var segs = new List<Seg>();
            var seat = g.AtPart(seatP, "seat", 0);
            var dir = seat.x >= feet.x ? 1 : -1;   // 面向前方
            if (walk)
            {
                var start = (seat.x - dir * 34 * dpi, floorY);
                segs.Add(Walk(feet, start.Item1, speed, dir));
                segs.Add(Arc(start, seat, 30 * dpi, 0.4, "jump", dir));
            }
            else segs.Add(Arc(feet, seat, 20 * dpi, 0.35, "jump", dir));
            // 往前（dir 那邊）的角度是 -dir（順時針為正，座位在支點下面：順時針是往左）；結束在第 5 次往前盪到最高
            var dur = SwingPeriod / 4 + 4 * SwingPeriod;
            Func<double, double> angle = sec =>
            {
                var k = Math.Min(1, sec / SwingRamp);
                return -dir * SwingMax * k * k * (3 - 2 * k) * Math.Sin(2 * Math.PI * sec / SwingPeriod);
            };
            segs.Add(new Seg
            {
                Dur = dur, Cue = "swing", Dir = dir,
                At = t => g.AtPart(seatP, "seat", angle(t * dur)),
                Also = t => { g.SetAngle("seat", angle(t * dur)); Tilt(who, angle(t * dur)); },
            });
            var peak = g.AtPart(seatP, "seat", angle(dur));
            var land = (peak.x + dir * 90 * dpi, floorY);
            segs.Add(Arc(peak, land, 35 * dpi, 0.6, "jump", dir));
            var let = false;   // 跳下去的那一刻放開座位，讓它自己晃
            segs[segs.Count - 1].Also = t => { if (!let) { let = true; g.Release(); } };
            segs.Add(new Seg { Dur = 0.3, At = t => land, Cue = "land", Dir = dir });
            segs.Add(new Seg { Dur = 0.5, At = t => land, Cue = "cheer", Dir = dir });
            return segs;
        }

        // 蹺蹺板
        const double SawMax = 14, SawHalf = 0.75;   // 最多歪幾度、上下一次多久（秒）
        const int SawHalves = 10;                   // 上下幾次（偶數：最後 A 那頭在下面）
        const double SawWait = 10;                  // 第一隻等多久

        static double[] EndP(GearWindow g, int side) => g.Spec.P(side < 0 ? "left" : "right");

        /// <summary>去玩蹺蹺板：有一隻在等就坐另一頭，不然自己先坐上去等</summary>
        static bool Seesaw(ITossBody b, GearWindow g, TossPhysics.Mover m, bool walk)
        {
            if (g.Spec.Part("plank") == null || EndP(g, -1) == null || EndP(g, 1) == null) return false;
            var dpi = b.TossDpi;
            var speed = Wander.SpeedOf(Modes.Get<string>(Modes.Lively, "walkSpeed") ?? "mid") * dpi;
            var feet = ((m.Left + m.Right) / 2, m.Bottom);
            double floorY = g.YB;
            if (Joinable(g)) return Join(b, g, saws[g], feet, floorY, speed, dpi, walk);
            if (IsBusy(g)) return false;
            // 第一隻：坐離她近的那頭，那頭壓下去
            var side = feet.Item1 < (g.XL + g.XR) / 2.0 ? -1 : 1;
            var end = EndP(g, side);
            var down = g.AtPart(end, "plank", side * SawMax);
            var segs = new List<Seg>();
            var from = feet;
            if (walk)
            {
                from = (g.AtPart(end, "plank", 0).x + side * 30 * dpi, floorY);
                segs.Add(Walk(feet, from.Item1, speed, from.Item1 >= feet.Item1 ? 1 : -1));
            }
            var hop = Arc(from, down, 25 * dpi, 0.4, "jump", -side);
            hop.Also = t => { g.SetAngle("plank", side * SawMax * t); Tilt(b, side * SawMax * t); };
            segs.Add(hop);
            var saw = new Saw { A = b, Side = side, NextInvite = Toss.Now + 1.5 };
            saw.Wait = new Seg { Dur = SawWait, At = t => down, Cue = "wait", Dir = -side, Also = t => { Tilt(b, side * SawMax); Invite(g, saw); } };
            segs.Add(saw.Wait);
            var off = (down.x + side * 60 * dpi, floorY);
            var leave = Arc(down, off, 30 * dpi, 0.45, "jump", side);
            leave.Also = t => g.SetAngle("plank", side * SawMax * (1 - t));   // 人已經跳起來了：不跟著歪（jump 會讓她擺正）
            segs.Add(leave);
            segs.Add(new Seg { Dur = 0.3, At = t => off, Cue = "land", Dir = side });
            saws[g] = saw;
            Begin(b, g, segs);
            return true;
        }

        /// <summary>A 在等：每秒（大約一半機會）問一隻同一塊地上閒著的同伴要不要來（網頁 gearInvite：她閒著才來）</summary>
        static void Invite(GearWindow g, Saw s)
        {
            var now = Toss.Now;
            if (s.B != null || now < s.NextInvite) return;
            s.NextInvite = now + 1;
            if (rnd.NextDouble() < 0.5) return;
            var free = Toss.Bodies.Where(x => x != s.A && Motion.Free(x)
                && Toss.TryRead(x, out var mm) && Math.Abs(mm.Bottom - g.YB) < 8 * x.TossDpi).ToList();
            if (free.Count > 0) free[rnd.Next(free.Count)].TossJs("gearInvite()");
        }

        /// <summary>第二隻：走到另一頭跳上去（那頭現在翹在上面），然後兩隻一起上下；A 的等待拉長到 B 坐好為止</summary>
        static bool Join(ITossBody b, GearWindow g, Saw s, (double x, double y) feet, double floorY, double speed, double dpi, bool walk)
        {
            var ja = jobs[s.A];
            var side = -s.Side;                       // B 坐的那頭
            var endA = EndP(g, s.Side); var endB = EndP(g, side);
            var up = g.AtPart(endB, "plank", s.Side * SawMax);
            var segsB = new List<Seg>();
            var from = feet;
            if (walk)
            {
                from = (g.AtPart(endB, "plank", 0).x + side * 30 * dpi, floorY);
                segsB.Add(Walk(feet, from.x, speed, from.x >= feet.x ? 1 : -1));
            }
            segsB.Add(Arc(from, up, 30 * dpi, 0.5, "jump", -side));
            var arrive = segsB.Sum(x => x.Dur);
            // A：等到 B 坐好，後面換成一起上下
            var now = Toss.Now;
            s.B = b;
            s.Wait.Dur = (now - ja.Start) + arrive;
            ja.Segs = ja.Segs.Take(ja.I + 1).ToList();
            ja.Segs.AddRange(Teeter(g, s, s.Side, endA, floorY, dpi, lead: true));
            segsB.AddRange(Teeter(g, s, side, endB, floorY, dpi, lead: false));
            Begin(b, g, segsB);
            var jb = jobs[b];
            jb.I = 0; jb.Start = now; Cue(b, segsB[0]);   // 跟 A 用同一個時間起算，上下才會對齊
            return true;
        }

        /// <summary>一起上下的那幾段（A、B 各一份，時間一樣長）。lead：只有 A 那份動板子，兩份算出來的角度一樣</summary>
        static IEnumerable<Seg> Teeter(GearWindow g, Saw s, int side, double[] end, double floorY, double dpi, bool lead)
        {
            for (int k = 0; k < SawHalves; k++)
            {
                var from = (k % 2 == 0 ? 1 : -1) * s.Side * SawMax;   // 偶數次：A 那頭在下面往上
                Func<double, double> a = t => from * Math.Cos(Math.PI * t);
                var bottom = Math.Sign(from) == side;                  // 這次她從下面開始（蹬地）
                yield return new Seg
                {
                    Dur = SawHalf, Cue = bottom ? "sawUp" : "sawDown", Dir = -side,   // 從下面蹬上去：開心；落下去：普通（照 AIC）
                    At = t => g.AtPart(end, "plank", a(t)),
                    Also = t => { if (lead) g.SetAngle("plank", a(t)); Tilt(lead ? s.A : s.B, a(t)); },
                };
            }
            // 擺平、各自往外跳下來
            var last = s.Side * SawMax;
            var level = g.AtPart(end, "plank", 0);
            yield return new Seg
            {
                Dur = 0.35, Dir = -side,
                At = t => g.AtPart(end, "plank", last * (1 - t)),
                Also = t => { if (lead) g.SetAngle("plank", last * (1 - t)); Tilt(lead ? s.A : s.B, last * (1 - t)); },
            };
            var off = (level.x + side * 60 * dpi, floorY);
            yield return Arc(level, off, 35 * dpi, 0.5, "jump", side);
            yield return new Seg { Dur = 0.3, At = t => off, Cue = "land", Dir = side };
            yield return new Seg { Dur = 0.5, At = t => off, Cue = "cheer", Dir = side };
        }

        /// <summary>同伴被抓走了：從現在的位置跳下來（還沒坐上去的就直接不玩了）</summary>
        static void Bail(ITossBody b, GearWindow g)
        {
            if (!Toss.TryRead(b, out var m)) { Cancel(b, "none"); return; }
            var dpi = b.TossDpi;
            var cur = ((m.Left + m.Right) / 2, m.Bottom);
            if (m.Bottom > g.YB - 3 * dpi) { Cancel(b, "none"); return; }
            var side = cur.Item1 < (g.XL + g.XR) / 2.0 ? -1 : 1;
            var off = (cur.Item1 + side * 60 * dpi, (double)g.YB);
            var a0 = g.Angle("plank");
            var j = jobs[b];
            var jump = Arc(cur, off, 30 * dpi, 0.45, "jump", side);
            jump.Also = t => g.SetAngle("plank", a0 * (1 - t));
            j.Segs = new List<Seg> { jump, new Seg { Dur = 0.3, At = t => off, Cue = "land", Dir = side } };
            j.I = -1;
            tilts.Remove(b);
            b.TossJs("gearTilt(0)");
        }

        // ---------------- 籃框、足球門（附球） ----------------

        /// <summary>這顆球能不能玩：在地上停著、沒人拿、跟她在同一塊地上</summary>
        static bool BallReady(BallWindow ball, TossPhysics.Mover m, double dpi)
        {
            if (ball == null || !ball.Free || ball.Ignored || jobs.Values.Any(j => j.Ball == ball)) return false;   // Ignored：剛判定卡住，先不追
            if (Math.Abs(ball.Y + ball.R - m.Bottom) > 14 * dpi) return false;
            var mine = Forms.Screen.FromPoint(new System.Drawing.Point((int)((m.Left + m.Right) / 2), (int)m.Bottom - 2));
            return Forms.Screen.FromPoint(new System.Drawing.Point((int)ball.X, (int)ball.Y)).DeviceName == mine.DeviceName;
        }

        /// <summary>這一次她丟／踢出去的有沒有進</summary>
        /// <summary>投完、踢完看結果：進了 "score"（旁邊閒著的一起歡呼，照 AIC）、沒進 "miss"</summary>
        static string Result(Job j, ITossBody b)
        {
            if (!ScoredBy(j, b))
            {
                foreach (var o in Toss.Bodies) if (o != b && o.TossReady && !IsPlaying(o)) o.TossJs("gearCheerUp()");   // 旁邊的安慰一句
                return "miss";
            }
            foreach (var o in Toss.Bodies) if (o != b && o.TossReady && !IsPlaying(o)) o.TossJs("gearCheer()");
            return "score";
        }
        static bool ScoredBy(Job j, ITossBody b) => j.Launched && j.Ball != null && j.Ball.Thrower == b && j.Ball.ScoredOn != null;

        /// <summary>球被你抓走、器材收起來：還沒丟出去的那隻不玩了（丟出去以後在看結果的不管）</summary>
        public static void CancelBall(BallWindow ball)
        {
            foreach (var b in jobs.Where(kv => kv.Value.Ball == ball && !kv.Value.Launched).Select(kv => kv.Key).ToList()) Cancel(b);
        }

        /// <summary>拖到籃框、球門上放手：先照常掉到地上，站穩了再去玩</summary>
        static void PlayAfterLanding(ITossBody b)
        {
            var until = Toss.Now + 4;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            t.Tick += (_, __) =>
            {
                if (Toss.Now > until || jobs.ContainsKey(b)) { t.Stop(); return; }
                if (Toss.IsMoving(b) || !b.TossReady) return;
                t.Stop();
                if (Start(b)) b.TossJs("gearDropped()");   // 你放上去的：暫時不演 AI 工作（網頁 gearBreak），玩完回去
            };
            t.Start();
        }

        static bool BallGame(ITossBody b, GearWindow g, TossPhysics.Mover m)
        {
            var ball = Balls.For(g);
            if (ball == null) return false;
            var dpi = b.TossDpi;
            var k = dpi * Pet.Scale;
            var speed = Wander.SpeedOf(Modes.Get<string>(Modes.Lively, "walkSpeed") ?? "mid") * dpi;
            var feet = ((m.Left + m.Right) / 2, m.Bottom);
            var work = Forms.Screen.FromPoint(new System.Drawing.Point((int)feet.Item1, (int)feet.Item2 - 2)).WorkingArea;
            var body = new Body { H = m.Bottom - m.Top, Half = (m.Right - m.Left) * 0.3 };
            Job job = null;
            var segs = g.Spec.Id == "goal"
                ? Kick(b, g, ball, () => job, feet, speed, k, dpi, work, body)
                : Shoot(b, g, ball, () => job, feet, speed, k, dpi, work, body);
            if (segs == null) return false;
            job = Begin(b, g, segs);
            job.Ball = ball;
            return true;
        }

        /// <summary>散球：走到球後面，隨便踢一腳（不射門），看它滾一下。往哪踢：離她遠的那邊；太靠螢幕邊就往裡踢</summary>
        static bool KickAround(ITossBody b, BallWindow ball, TossPhysics.Mover m)
        {
            var dpi = b.TossDpi;
            var k = dpi * Pet.Scale;
            var speed = Wander.SpeedOf(Modes.Get<string>(Modes.Lively, "walkSpeed") ?? "mid") * dpi;
            var feet = ((m.Left + m.Right) / 2, m.Bottom);
            var work = Forms.Screen.FromPoint(new System.Drawing.Point((int)ball.X, (int)ball.Y)).WorkingArea;
            var half = (m.Right - m.Left) * 0.3;
            var off = half + ball.R;
            var bx = ball.X;
            var dir = bx >= feet.Item1 ? 1 : -1;
            if (rnd.NextDouble() < 0.2) dir = -dir;                       // 偶爾繞過去往回踢
            var edge = 260 * k;
            if (bx - work.Left < edge) dir = 1; else if (work.Right - bx < edge) dir = -1;
            var from = bx - dir * off;
            from = Math.Max(work.Left + half, Math.Min(work.Right - half, from));
            var floorY = feet.Item2;
            var kickFrom = (from, floorY);
            Job job = null;
            var segs = new List<Seg>();
            segs.Add(Walk(feet, from, speed, from >= feet.Item1 ? 1 : -1));
            segs.Add(new Seg { Dur = 0.15, Cue = "crouch", Dir = dir, At = t => kickFrom });
            var kick = new Seg { Dur = 0.3, Cue = "kick", Dir = dir, At = t => (from + dir * 10 * k * Math.Sin(t * Math.PI), floorY) };
            kick.Also = t =>
            {
                if (job == null || job.Launched || t < 0.3) return;
                job.Launched = true;
                if (!ball.Free) return;   // 你剛好把球拿走了
                ball.Launch(dir * (300 + rnd.NextDouble() * 400) * k, -(150 + rnd.NextDouble() * 450) * k, b);
            };
            segs.Add(kick);
            segs.Add(new Seg { Dur = 0.8, Dir = dir, At = t => kickFrom });   // 看球滾
            job = Begin(b, null, segs);
            job.Ball = ball;
            return true;
        }

        sealed class Body { public double H, Half; }
        // 球在她身上哪裡：抱在身側、舉過頭
        static (double x, double y) Carry((double x, double y) f, int dir, Body o) => (f.x + dir * o.Half, f.y - o.H * 0.42);
        static (double x, double y) Overhead((double x, double y) f, int dir, Body o) => (f.x + dir * o.Half * 0.3, f.y - o.H * 0.95);

        /// <summary>投籃：走去撿球、走到籃框前面（開口那邊）一段距離、舉起來、跳起來投；看進了沒</summary>
        // d：鬥牛的這一輪（記下站哪投、幾秒後起跳，給防守的對時間；被蓋的話出手時球被拍開）
        static List<Seg> Shoot(ITossBody b, GearWindow g, BallWindow ball, Func<Job> job, (double x, double y) feet,
            double speed, double k, double dpi, System.Drawing.Rectangle work, Body o, Duel d = null)
        {
            var rimP = g.Spec.P("rim");
            var line = g.ScoreLine();
            if (rimP == null || line == null) return null;
            var rim = g.At(rimP);
            var l = line.Value;
            var rimHalf = Math.Abs(l.X2 - l.X1) / 2;
            var floorY = feet.y;
            var M = g.Spec.Mirror;   // 翻過來：籃框開口朝右，站右邊投
            var spotX = rim.x - M * (150 + rnd.NextDouble() * 200) * k;
            spotX = Math.Max(work.Left + o.Half * 2 + 10, Math.Min(work.Right - o.Half * 2 - 10, spotX));
            var segs = new List<Seg>();
            var bx = ball.X;
            var toBall = bx >= feet.x ? 1 : -1;
            segs.Add(Walk(feet, bx, speed, toBall));
            var at = (bx, floorY);
            segs.Add(new Seg { Dur = 0.25, Cue = "crouch", Dir = toBall, At = t => at, Also = t => { if (t >= 0.5) { var h = Carry(at, toBall, o); ball.Hold(b, h.x, h.y); } } });
            var toSpot = spotX >= bx ? 1 : -1;
            var walk = Walk(at, spotX, speed, toSpot);
            walk.Also = t => { var h = Carry(walk.At(t), toSpot, o); ball.Hold(b, h.x, h.y); };
            segs.Add(walk);
            var spot = (spotX, floorY);
            var face = rim.x >= spotX ? 1 : -1;
            segs.Add(new Seg { Dur = 0.35, Cue = "aim", Dir = face, At = t => spot, Also = t => { var h = Overhead(spot, face, o); ball.Hold(b, h.x, h.y); } });
            var sink = 8 * k;
            segs.Add(new Seg { Dur = 0.15, Cue = "crouch", Dir = face, At = t => spot, Also = t => { var h = Overhead(spot, face, o); ball.Hold(b, h.x, h.y + sink * Math.Sin(t * Math.PI)); } });
            if (d != null) { d.SpotX = spotX; d.Face = face; d.JumpAt = segs.Sum(s => s.Dur); d.Half = o.Half; }
            var jump = Arc(spot, spot, 45 * k, 0.55, "shoot", face);
            jump.Also = t =>
            {
                var j = job();
                if (j == null || j.Launched) return;
                var hand = Overhead(jump.At(t), face, o);
                ball.Hold(b, hand.x, hand.y);
                if (t < 0.4) return;
                j.Launched = true;
                // 鬥牛被蓋火鍋：球被拍回來，往後彈出去
                if (d != null && d.Blocked) { ball.Launch(-face * (250 + rnd.NextDouble() * 250) * k, -(200 + rnd.NextDouble() * 250) * k, null); return; }
                // 出手：瞄準籃框中間，左右有點誤差（差不多一半會進）
                var (tx, ty) = BallPhysics.HoopTarget(rim.x, rim.y, rimHalf, rnd.NextDouble());
                var T = BallPhysics.HoopFlight(tx - hand.x, k);
                var (vx, vy) = BallPhysics.Aim(hand.x, hand.y, tx, ty, T, dpi);
                ball.Launch(vx, vy, b);
            };
            segs.Add(jump);
            segs.Add(new Seg { Dur = 0.25, Cue = "land", Dir = face, At = t => spot });
            segs.Add(new Seg { Dur = 1.3, Dir = face, At = t => spot });   // 看球
            segs.Add(new Seg { Dur = d != null ? 1.0 : 0.6, Dir = face, At = t => spot, CueF = () => d != null ? DuelShot(d, b, job()) : Result(job(), b) });
            return segs;
        }

        /// <summary>射門：走到球後面、把球盤到門前一段距離（要從門口那邊踢，必要時跳過球換邊）、踢；看進了沒</summary>
        static List<Seg> Kick(ITossBody b, GearWindow g, BallWindow ball, Func<Job> job, (double x, double y) feet,
            double speed, double k, double dpi, System.Drawing.Rectangle work, Body o)
        {
            var mouthP = g.Spec.P("mouth");
            if (mouthP == null || g.ScoreLine() == null) return null;
            var mouth = g.At(mouthP);
            var floorY = feet.y;
            var r = ball.R;
            var ballY = ball.Y;
            var off = o.Half + r;   // 腳到球心
            var M = g.Spec.Mirror;   // 翻過來：門口朝右，從右邊往左踢
            var spotX = mouth.x - M * (130 + rnd.NextDouble() * 230) * k;   // 從這裡踢（球的位置）
            spotX = Math.Max(work.Left + off * 2 + 10, Math.Min(work.Right - off * 2 - 10, spotX));
            var segs = new List<Seg>();
            var bx = ball.X;
            var dir = spotX >= bx ? 1 : -1;   // 盤球往哪邊
            var behind = bx - dir * off;
            segs.Add(Walk(feet, behind, speed, behind >= feet.x ? 1 : -1));
            var drib = Walk((behind, floorY), spotX - dir * off, speed * 0.8, dir);
            drib.Also = t => { var p = drib.At(t); var x = p.x + dir * off; ball.Hold(b, x, ballY, x / r); };
            segs.Add(drib);
            var kickFrom = (spotX - M * off, floorY);   // 站在球離門遠的那一邊
            if (dir != M)   // 盤完球她站在門那一邊：跳過球換邊
                segs.Add(Arc((spotX + M * off, floorY), kickFrom, 40 * k, 0.45, "jump", -M));
            segs.Add(new Seg { Dur = 0.3, Cue = "aim", Dir = M, At = t => kickFrom });
            segs.Add(new Seg { Dur = 0.15, Cue = "crouch", Dir = M, At = t => kickFrom });
            var kick = new Seg { Dur = 0.3, Cue = "kick", Dir = M, At = t => (kickFrom.Item1 + M * 10 * k * Math.Sin(t * Math.PI), floorY) };
            kick.Also = t =>
            {
                var j = job();
                if (j == null || j.Launched) return;
                // 踢出去：瞄門裡面一點，高度隨機（太高會撞到橫桿、網子頂，就沒進）
                j.Launched = true;
                var (tx, ty) = BallPhysics.GoalTarget(mouth.x, g.PW, g.YT, g.PH, floorY, r, rnd.NextDouble(), M);
                var T = BallPhysics.GoalFlight(tx - ball.X, k);
                var (vx, vy) = BallPhysics.Aim(ball.X, ball.Y, tx, ty, T, dpi);
                ball.Launch(vx, vy, b);
            };
            segs.Add(kick);
            segs.Add(new Seg { Dur = 1.3, Dir = M, At = t => kickFrom });
            segs.Add(new Seg { Dur = 0.6, Dir = M, At = t => kickFrom, CueF = () => Result(job(), b) });
            return segs;
        }

        // ---------------- 鬥牛（右鍵「大家一起 ▸ 鬥牛」，使用者 2026-12-09 照 AIC 加的，和鬼抓人放一起）----------------
        // 兩隻在籃框前一對一：輪流投（照投籃的劇本 Shoot），另一隻站到投的人和籃框中間，對準時間跳起來蓋火鍋（大約四分之一蓋得到；
        // 走不過去就來不及蓋）。先進 3 球的贏，最多投 10 球（比分一樣就平手）。每輪投完網頁的投的人報比分。
        // 一輪演完兩隻原地等（Hold：還算在玩器材，不會被叫去散步、玩別的），等球停下再下一輪。
        // 你抓走其中一隻、器材收起來、AI 開始工作（網頁叫停）、離開活潑模式：整場結束。只在你叫的時候開始。
        // 台詞照抄 AIC（網頁 DUEL_LINES）。不給金幣、不動好感度、不記小本子
        const int DuelWin = 3, DuelMaxShots = 10;
        const double DuelBlock = 0.25;
        sealed class Duel
        {
            public ITossBody A, B, Shooter; public GearWindow Hoop; public BallWindow Ball;
            public int ScoreA, ScoreB, Shots; public bool Blocked;
            public double SpotX, JumpAt, Half; public int Face;   // 這一輪投的人站哪、面向哪、幾秒後起跳（Shoot 填）
            public readonly HashSet<ITossBody> Waiting = new HashSet<ITossBody>();
            public ITossBody Other(ITossBody b) => b == A ? B : A;
            public int ScoreOf(ITossBody b) => b == A ? ScoreA : ScoreB;
        }
        static Duel duel;
        public static bool DuelRunning => duel != null;
        public static bool InDuel(ITossBody b) => duel != null && (duel.A == b || duel.B == b);

        /// <summary>開始鬥牛：near 是你點的那隻，再找一隻腳在同一個籃框那塊地上的。
        /// 回傳 null = 開始了；不然是不能玩的原因（noHoop 沒擺籃框、alone 不到兩隻、noRoom 沒有兩隻站在籃框那塊地上），交給網頁說</summary>
        public static string StartDuel(IList<ITossBody> pets, ITossBody near)
        {
            if (duel != null || !Modes.IsLively) return null;
            var hoops = Gears.Visible.Where(g => g.Spec.Id == "hoop" && !g.Flying && Balls.For(g) != null).ToList();
            if (hoops.Count == 0) return "noHoop";
            var free = pets.Where(b => b.TossReady && !RaceTrack.Runs(b) && !TagGame.Plays(b) && !Games.Busy(b) && !Wallet.IsWorking(b) && Toss.TryRead(b, out _)).ToList();   // 在演 AI 工作的不找
            if (free.Count < 2) return "alone";
            double Cx(ITossBody b) => Toss.TryRead(b, out var m) ? (m.Left + m.Right) / 2 : 0;
            string Scr(double x, double y) => Forms.Screen.FromPoint(new System.Drawing.Point((int)x, (int)y)).DeviceName;
            foreach (var g in hoops.OrderBy(g => near != null ? Math.Abs((g.XL + g.XR) / 2.0 - Cx(near)) : 0))
            {
                var scr = Scr((g.XL + g.XR) / 2.0, g.YB - 2);
                var on = free.Where(b => Toss.TryRead(b, out var m) && !Platforms.IsRiding(b) && Math.Abs(m.Bottom - g.YB) < 8 * b.TossDpi && Scr(Cx(b), m.Bottom - 2) == scr).ToList();
                if (on.Count < 2) continue;
                var a = near != null && on.Contains(near) ? near : on[0];
                var b2 = on.Where(x => x != a).OrderBy(x => Math.Abs(Cx(x) - Cx(a))).First();
                var ball = Balls.For(g);
                CancelOn(g); CancelBall(ball); Cancel(a); Cancel(b2);   // 有人在玩這個籃框、這顆球：先停下
                duel = new Duel { A = a, B = b2, Hoop = g, Ball = ball, Shooter = rnd.Next(2) == 0 ? a : b2 };
                Hold(a); Hold(b2);
                a.TossJs("duelSay('start')");      // 下戰帖
                b2.TossJs("duelSay('accept')");    // 應戰
                AfterDuel(duel, 1.8, NextTurn);
                return null;
            }
            return "noRoom";
        }
        public static void StopDuel() { if (duel != null) EndDuel(null, null); }

        /// <summary>原地站著、面向籃框，等下一輪（一個很長的段落；下一輪開始時換掉）</summary>
        static void Hold(ITossBody b)
        {
            if (!Toss.TryRead(b, out var m)) return;
            var feet = ((m.Left + m.Right) / 2, m.Bottom);
            var rp = duel.Hoop.Spec.P("rim");
            var rim = rp != null ? duel.Hoop.At(rp).x : (duel.Hoop.XL + duel.Hoop.XR) / 2.0;
            Begin(b, duel.Hoop, new List<Seg> { new Seg { Dur = 3600, Cue = "wait", Dir = rim >= feet.Item1 ? 1 : -1, At = t => feet } });
        }

        static void AfterDuel(Duel d, double sec, Action then)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(sec) };
            t.Tick += (_, __) => { t.Stop(); if (duel == d) then(); };
            t.Start();
        }

        static int ballWaits;
        static void NextTurn()
        {
            var d = duel;
            if (!d.Ball.Visible || !d.Hoop.Visible) { EndDuel(null, null); return; }
            if (!d.Ball.Free) { if (++ballWaits > 30) EndDuel(null, null); else AfterDuel(d, 0.2, NextTurn); return; }   // 球還在滾、在你手上：等它停（最多 6 秒）
            ballWaits = 0;
            var s = d.Shooter; var df = d.Other(s);
            if (!Toss.TryRead(s, out var sm) || !Toss.TryRead(df, out var dm)) { EndDuel(null, null); return; }
            var dpi = s.TossDpi; var k = dpi * Pet.Scale;
            var speed = Wander.SpeedOf(Modes.Get<string>(Modes.Lively, "walkSpeed") ?? "mid") * dpi;
            var sFeet = ((sm.Left + sm.Right) / 2, sm.Bottom);
            var work = Forms.Screen.FromPoint(new System.Drawing.Point((int)sFeet.Item1, (int)sFeet.Item2 - 2)).WorkingArea;
            d.Blocked = rnd.NextDouble() < DuelBlock;
            Job sJob = null;
            var sSegs = Shoot(s, d.Hoop, d.Ball, () => sJob, sFeet, speed, k, dpi, work, new Body { H = sm.Bottom - sm.Top, Half = (sm.Right - sm.Left) * 0.3 }, d);
            if (sSegs == null) { EndDuel(null, null); return; }
            // 防守：站到投的人前面（籃框那邊），面向她；走得到就對準她起跳的時間一起跳
            var dFeet = ((dm.Left + dm.Right) / 2, dm.Bottom);
            var dHalf = (dm.Right - dm.Left) * 0.3;
            var defX = d.SpotX + d.Face * (d.Half + dHalf + 24 * k);
            defX = Math.Max(work.Left + dHalf + 10, Math.Min(work.Right - dHalf - 10, defX));
            var spot = (defX, dFeet.Item2);
            var faceS = -d.Face;
            var dSegs = new List<Seg> { Walk(dFeet, defX, speed * 1.3, defX >= dFeet.Item1 ? 1 : -1) };
            var wait = d.JumpAt - dSegs[0].Dur - 0.12;
            if (wait >= 0)
            {
                dSegs.Add(new Seg { Dur = wait, Cue = "guard", Dir = faceS, At = t => spot });
                dSegs.Add(new Seg { Dur = 0.12, Cue = "crouch", Dir = faceS, At = t => spot });
                var blocked = d.Blocked;
                dSegs.Add(Arc(spot, spot, 60 * k, 0.55, blocked ? "block" : "jump", faceS));
                dSegs.Add(new Seg { Dur = 0.25, Cue = "land", Dir = faceS, At = t => spot });
            }
            else d.Blocked = false;   // 走不過去：來不及蓋
            dSegs.Add(new Seg { Dur = 1.6, Dir = faceS, At = t => spot });
            sJob = Begin(s, d.Hoop, sSegs);
            sJob.Ball = d.Ball;
            Begin(df, d.Hoop, dSegs);
        }

        /// <summary>投的人看完結果（Shoot 最後一段）：記分，回傳給她演的 cue</summary>
        static string DuelShot(Duel d, ITossBody b, Job j)
        {
            if (duel != d) return null;
            d.Shots++;
            if (d.Blocked || j == null) return "blocked";
            var cue = Result(j, b);   // 旁邊閒著的照常歡呼、安慰
            if (cue == "score") { if (b == d.A) d.ScoreA++; else d.ScoreB++; }
            return cue;
        }

        /// <summary>一輪裡有一隻演完了：原地等；兩隻都演完，投的人報比分，再下一輪（或結束）</summary>
        static void DuelPartDone(ITossBody b)
        {
            var d = duel;
            d.Waiting.Add(b);
            Hold(b);
            if (d.Waiting.Count < 2) return;
            d.Waiting.Clear();
            var s = d.Shooter;
            s.TossJs($"duelScore({d.ScoreOf(s)}, {d.ScoreOf(d.Other(s))})");
            if (d.ScoreA >= DuelWin || d.ScoreB >= DuelWin || d.Shots >= DuelMaxShots) { AfterDuel(d, 1.6, () => EndDuel(d.ScoreA == d.ScoreB ? null : d.ScoreA > d.ScoreB ? d.A : d.B, null)); return; }
            d.Shooter = d.Other(s);
            AfterDuel(d, 1.2, NextTurn);
        }

        /// <summary>結束：winner 贏的（null 且比完 = 平手）；quit 是被抓走／不玩的那隻（她由 Cancel 照常停下，這裡只收另一隻）</summary>
        static void EndDuel(ITossBody winner, ITossBody quit)
        {
            var d = duel;
            if (d == null) return;
            duel = null;
            var finished = quit == null && (d.ScoreA >= DuelWin || d.ScoreB >= DuelWin || d.Shots >= DuelMaxShots);
            foreach (var x in new[] { d.A, d.B })
            {
                if (x == quit) continue;
                if (jobs.ContainsKey(x))
                {
                    jobs.Remove(x); tilts.Remove(x); endedAt[x] = Toss.Now;
                    if (d.Ball.HeldBy == x) d.Ball.Launch(0, 0, null);
                    x.TossJs("gearCue('done')");
                    x.TossStopped();
                }
                if (finished) x.TossJs($"duelSay({Pet.Q(winner == null ? "tie" : winner == x ? "win" : "lose")})");
            }
            if (!IsBusy(d.Hoop)) d.Hoop.Release();
        }
    }
}
