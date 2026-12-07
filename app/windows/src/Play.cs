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

        static readonly Dictionary<ITossBody, Job> jobs = new Dictionary<ITossBody, Job>();
        static DispatcherTimer timer;
        static readonly Random rnd = new Random();

        public static bool IsPlaying(ITossBody b) => jobs.ContainsKey(b);
        public static bool IsBusy(GearWindow g) => jobs.Values.Any(j => j.Gear == g);

        /// <summary>網頁要去玩：挑最近的、沒人在玩、跟她站在同一塊地上的器材。回傳 false = 沒得玩</summary>
        public static bool Start(ITossBody b)
        {
            if (!Modes.IsLively || jobs.ContainsKey(b) || Platforms.IsRiding(b) || !Toss.TryRead(b, out var m)) return false;
            var feetX = (m.Left + m.Right) / 2;
            var g = Gears.Visible.Where(x => !IsBusy(x) && Math.Abs(m.Bottom - x.YB) < 8 * b.TossDpi)
                .OrderBy(x => Math.Abs((x.XL + x.XR) / 2.0 - feetX)).FirstOrDefault();
            if (g == null) return false;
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
            var g = Gears.Visible.FirstOrDefault(x => !IsBusy(x) && feetX >= x.XL && feetX <= x.XR && m.Bottom <= x.YB + 4);
            if (g == null) return false;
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
            j.Gear.SetSquash(0);
            b.TossJs($"gearCue('stop'); wanderDone({Pet.Q(why)})");
            b.TossStopped();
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
                var j = jobs[b];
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
            j.Gear.SetSquash(0);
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
    }
}
