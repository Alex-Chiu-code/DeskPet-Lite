using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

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
            public Action<double> Also;                     // 這段每一格順便做的（彈跳床壓下去）
        }
        sealed class Job
        {
            public GearWindow Gear; public List<Seg> Segs; public int I = -1; public double Start;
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
        public static bool Start(ITossBody b)
        {
            if (!Modes.IsLively || jobs.ContainsKey(b) || Platforms.IsRiding(b) || !Toss.TryRead(b, out var m)) return false;
            var feetX = (m.Left + m.Right) / 2;
            var g = Gears.Visible.Where(x => (!IsBusy(x) || Joinable(x)) && Math.Abs(m.Bottom - x.YB) < 8 * b.TossDpi)
                .OrderBy(x => Joinable(x) ? 0 : 1).ThenBy(x => Math.Abs((x.XL + x.XR) / 2.0 - feetX)).FirstOrDefault();
            if (g == null) return false;
            if (g.Spec.Id == "seesaw") return Seesaw(b, g, m, walk: true);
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
            var g = Gears.Visible.FirstOrDefault(x => (!IsBusy(x) || Joinable(x)) && feetX >= x.XL && feetX <= x.XR && m.Bottom <= x.YB + 4);
            if (g == null) return false;
            if (g.Spec.Id == "seesaw")
            {
                if (!Seesaw(b, g, m, walk: false)) return false;
                b.TossJs("wandering = 'play'");
                return true;
            }
            var segs = Script(b, g, m, walk: false);
            if (segs == null) return false;
            b.TossJs("wandering = 'play'");
            Begin(b, g, segs);
            return true;
        }

        /// <summary>停下（被抓、被丟、AI 開始工作）：器材放開；在半空中的話交給重力</summary>
        public static void Cancel(ITossBody b, string why = "cancel")
        {
            if (!jobs.TryGetValue(b, out var j)) return;
            jobs.Remove(b);
            tilts.Remove(b);
            endedAt[b] = Toss.Now;
            b.TossJs($"gearCue('stop'); wanderDone({Pet.Q(why)})");
            b.TossStopped();
            // 蹺蹺板上的另一隻也下來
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

        static void Begin(ITossBody b, GearWindow g, List<Seg> segs)
        {
            Wander.Cancel(b);
            Platforms.Leave(b);
            jobs[b] = new Job { Gear = g, Segs = segs };
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
                timer.Tick += (_, __) => Tick();
            }
            if (!timer.IsEnabled) timer.Start();
        }

        static void Tick()
        {
            var now = Toss.Now;
            foreach (var b in jobs.Keys.ToList())
            {
                if (!jobs.TryGetValue(b, out var j)) continue;   // 這一輪裡被別隻帶著停掉了（蹺蹺板）
                if (!Modes.IsLively || !b.TossReady || !j.Gear.Visible) { Cancel(b); continue; }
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
            if (jobs.Count == 0) timer.Stop();
        }

        static void Cue(ITossBody b, Seg s) { if (s.Cue != null) b.TossJs($"gearCue({Pet.Q(s.Cue)}, {s.Dir})"); }

        static void Done(ITossBody b, Job j)
        {
            jobs.Remove(b);
            tilts.Remove(b);
            endedAt[b] = Toss.Now;
            if (saws.TryGetValue(j.Gear, out var s) && !(s.A != null && jobs.ContainsKey(s.A)) && !(s.B != null && jobs.ContainsKey(s.B))) saws.Remove(j.Gear);
            if (!IsBusy(j.Gear)) j.Gear.Release();
            b.TossJs("gearCue('done')");
            b.TossStopped();
            Gears.Played(j.Gear.Spec.Id, b);
        }

        /// <summary>把她的腳（看得見的人物底邊中間）放到 (x, y)</summary>
        static void Feet(ITossBody b, double x, double y)
        {
            if (!Toss.TryRead(b, out var m)) return;
            Native.MoveTo(b.TossHandle, (int)Math.Round(m.X + x - (m.Left + m.Right) / 2), (int)Math.Round(m.Y + y - m.Bottom));
        }

        /// <summary>人物跟著座位／板子歪（網頁 gearTilt；變得夠多、隔夠久才送，不每一格都叫網頁）</summary>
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
                case "trampoline": return Trampoline(g, feet, floorY, speed, dpi, walk);
                case "swing": return Swing(b, g, feet, floorY, speed, dpi, walk);
                default: return null;
            }
        }

        static List<Seg> Slide(GearWindow g, (double x, double y) feet, double floorY, double speed, double dpi, bool walk)
        {
            var s = g.Spec;
            if (s.P("ladder") == null || s.P("top") == null || s.Path.Count < 2) return null;
            var segs = new List<Seg>();
            var ladder = g.At(s.P("ladder")); ladder.y = floorY;
            var top = g.At(s.P("top"));
            var path = s.Path.Select(g.At).ToList();
            (double x, double y) exit = s.P("exit") != null ? g.At(s.P("exit")) : (path[path.Count - 1].x + 40 * dpi, floorY);
            exit.y = floorY;
            if (walk)
            {
                segs.Add(Walk(feet, ladder.x, speed, ladder.x >= feet.x ? 1 : -1));
                segs.Add(Line(ladder, (ladder.x, top.y), (ladder.y - top.y) / (130 * dpi), "climb"));   // 爬梯子
                segs.Add(Line((ladder.x, top.y), top, 0.3, "walk", 1));                                  // 走到平台上
            }
            else segs.Add(Arc(feet, top, 30 * dpi, 0.45, "jump", 1));                                     // 放手在滑梯上：跳到平台上
            segs.Add(Line(top, path[0], 0.35, "walk", 1));
            segs.Add(new Seg { Dur = 0.25, At = t => path[0], Cue = "ready", Dir = 1 });
            // 滑下來：沿滑道等加速
            var len = new List<double> { 0 };
            for (int i = 1; i < path.Count; i++) len.Add(len[i - 1] + Math.Sqrt(Math.Pow(path[i].x - path[i - 1].x, 2) + Math.Pow(path[i].y - path[i - 1].y, 2)));
            var total = len[len.Count - 1];
            segs.Add(new Seg
            {
                Dur = 0.95, Cue = "slide", Dir = 1,
                At = t =>
                {
                    var d = total * t * t;
                    int i = 1; while (i < len.Count - 1 && len[i] < d) i++;
                    var k = len[i] - len[i - 1] <= 0 ? 0 : (d - len[i - 1]) / (len[i] - len[i - 1]);
                    return (path[i - 1].x + (path[i].x - path[i - 1].x) * k, path[i - 1].y + (path[i].y - path[i - 1].y) * k);
                }
            });
            segs.Add(Arc(path[path.Count - 1], exit, 25 * dpi, 0.4, "land", 1));
            segs.Add(new Seg { Dur = 0.6, At = t => exit, Cue = "cheer", Dir = 1 });
            return segs;
        }

        static List<Seg> Trampoline(GearWindow g, (double x, double y) feet, double floorY, double speed, double dpi, bool walk)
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
            var n = 3 + rnd.Next(3);
            for (int i = 0; i < n; i++)
            {
                var h = (70 + 45 * i) * dpi;
                // 壓下去（床面跟著）、彈上去、落下來
                segs.Add(new Seg { Dur = 0.14, Cue = "crouch", At = t => (bed.x, bed.y + sink * Math.Sin(t * Math.PI)), Also = t => g.SetSquash(Math.Sin(t * Math.PI)) });
                segs.Add(Arc(bed, bed, h, 2 * Math.Sqrt(2 * h / g0), i == n - 1 ? "cheer" : "jump"));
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
            var free = Toss.Bodies.Where(x => x != s.A && !jobs.ContainsKey(x) && x.TossReady && !Platforms.IsRiding(x)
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
                    Dur = SawHalf, Cue = bottom ? "crouch" : "cheer", Dir = -side,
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
    }
}
