using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace CrossPet
{
    /// <summary>
    /// 小遊戲（DeskPet-Lite）：規則、賠率照 DeskPet HD 的 games.py，畫面和流程在網頁（app/web/games.js）。
    /// 這裡只管錢（網頁回報每局輸贏，從錢包加減、記統計）和賽跑（找選手、移動視窗）。
    /// 不碰好感度、小本子：玩了幾局、贏輸多少只記在錢包的統計（Counts：game、gameWon、gameLost）。
    /// </summary>
    static class Games
    {
        public const int MaxBB = 100;   // 桌上限：一局最多押 100 BB
        public static readonly (string id, string name)[] List =
        {
            ("rps", "猜拳"), ("candy", "猜糖果"), ("dice", "比大小"), ("sicbo", "骰寶"), ("hilo", "高低牌"), ("race", "寵物賽跑"),
        };
        static readonly HashSet<ITossBody> playing = new HashSet<ITossBody>();

        /// <summary>她正在玩小遊戲、或正在賽跑：別叫她去走路、玩器材</summary>
        public static bool Busy(ITossBody b) => playing.Contains(b) || RaceTrack.Runs(b);

        /// <summary>右鍵「玩 ▸ 小遊戲」</summary>
        public static void Start(ITossBody b, string kind)
        {
            if (Wallet.S == null || !b.TossReady || RaceTrack.Running || RaceTrack.Gathering || Pet.Main?.EggRunning == true) return;   // 彩蛋演著（Pet.Egg.cs）
            if (kind == "race")
            {
                // 選手到齊（臨時請來的也站好了）才開始下注
                RaceTrack.Gather(b, rs => Send(b, kind, "[" + string.Join(",", rs.Select(r => Pet.Q(Foods.CharOf(r) ?? ""))) + "]"));
                return;
            }
            Send(b, kind, "null");
        }
        static void Send(ITossBody b, string kind, string runners) =>
            b.TossJs($"gameStart({Pet.Q(kind)}, {Pet.Num(Wallet.S.Tokens)}, {Pet.Num(Wallet.S.BB)}, {MaxBB}, {runners})");

        /// <summary>網頁發來的 game 訊息</summary>
        public static void Handle(ITossBody b, Dictionary<string, object> m)
        {
            switch (m.TryGetValue("game", out var g) ? g as string : null)
            {
                case "on": playing.Add(b); break;
                case "off": playing.Remove(b); break;
                case "settle":
                    {
                        if (Wallet.S == null) return;
                        var delta = m.TryGetValue("delta", out var dv) && dv != null ? Convert.ToDouble(dv) : 0;
                        if (double.IsNaN(delta) || double.IsInfinity(delta)) delta = 0;
                        // 一局最多 100 BB；賠率最高骰寶的豹子 ×31，超過的不算（網頁算錯也不會憑空多出錢）
                        delta = Math.Max(-MaxBB * Wallet.S.BB, Math.Min(MaxBB * Wallet.S.BB * 31, delta));
                        Settle(delta, m.TryGetValue("round", out var rv) && rv is bool r && r);
                        b.TossJs($"gameWallet({Pet.Num(Wallet.S.Tokens)}, {Pet.Num(Wallet.S.BB)})");
                        break;
                    }
                case "race": RaceTrack.Go(b); break;
                case "raceSkip": RaceTrack.Skip(); break;
                case "raceEnd": RaceTrack.End(b); break;
            }
        }

        static void Settle(double delta, bool round)
        {
            var s = Wallet.S;
            if (delta < 0) { var paid = Math.Min(-delta, s.Tokens); s.Tokens -= paid; if (paid > 0) Wallet.Count("gameLost", paid); }
            else if (delta > 0) { s.Tokens += delta; Wallet.Count("gameWon", delta); }
            if (round) Wallet.Count("game");
            Wallet.Changed();
        }

        /// <summary>她走了（關掉、換掉）：遊戲狀態一起清掉</summary>
        public static void Forget(ITossBody b) { playing.Remove(b); RaceTrack.Forget(b); }
    }

    /// <summary>
    /// 寵物賽跑（照 HD）：固定 4 隻（先找場上閒著的，不夠就臨時請沒在場上的角色來湊，跑完請回去）。
    /// 跑的時候不受重力（Toss.Settle 跳過），用平常走路的動畫往右移。
    /// 下注後全體移到她那塊螢幕的左邊，排好跑道（她在最前面那條、貼著地面），往右跑。
    /// 跑完大家先待在終點；「再跑一場」用同一批；不玩了才放回原位。
    /// 每隻每段的速度先抽好（RacePlan），每隻贏的機率一樣。只在跑的時候開計時器。
    /// </summary>
    static class RaceTrack
    {
        public const int N = 4;
        static readonly string[] Overtake = { "超車！", "我領先啦～", "讓開讓開！", "嘿嘿，追上了" };
        static readonly string[] Won = { "我第一！", "贏啦～", "耶！冠軍！" };

        static ITossBody host;
        static List<ITossBody> runners = new List<ITossBody>();
        static readonly List<string> guests = new List<string>();   // 臨時請來的（角色 id）
        public static bool Gathering { get; private set; }
        static readonly Dictionary<ITossBody, (int x, int y)> home = new Dictionary<ITossBody, (int, int)>();   // 賽跑前的位置
        static double[] laneY, offL;
        static double x0, x1;
        static List<double>[] curves;
        static double[] warps, ends;
        static int winner, leader;
        static double t0, tEnd, nextCheer;
        static bool[] arrived;
        static DispatcherTimer timer;
        static readonly Random rnd = new Random();

        public static bool Running => timer != null && timer.IsEnabled;
        public static bool Runs(ITossBody b) => runners.Contains(b);
        static RaceSkipButton skipBtn;   // 終點的「跳過」（RaceSkip.cs）
        static int finishR, laneTop;     // 終點右邊、最上面那條跑道人物的頭頂（實體像素）
        static bool live;   // 排好跑道到跑完（使用者 2026-12-08：這段時間不能抓、不受別的事打斷）
        /// <summary>正在比（排好跑道到跑完）：拖不動</summary>
        public static bool Locked(ITossBody b) => live && runners.Contains(b);

        /// <summary>前面（下面）的跑道疊在上面：最下面那條最上層，往上一條一條墊在下面。
        /// 層級每 0.3 秒對一次（Pet.ApplyLayer），別的視窗浮上來時排回來；已經排好就不動</summary>
        public static void Restack()
        {
            if (!live) return;
            for (int i = runners.Count - 2; i >= 0; i--)
                if (runners[i].TossReady && runners[i + 1].TossReady) Native.KeepBelow(runners[i].TossHandle, runners[i + 1].TossHandle);
            if (skipBtn != null && !skipBtn.IsDisposed) Native.BringToTop(skipBtn.Handle);   // 按鈕在最上面
        }

        static void ShowSkip(double dpi)
        {
            HideSkip();
            skipBtn = new RaceSkipButton(dpi);
            skipBtn.Clicked += () => { Skip(); HideSkip(); };
            skipBtn.ShowAt(finishR - skipBtn.Width, laneTop - skipBtn.Height - (int)Math.Round(10 * dpi));
        }
        static void HideSkip()
        {
            var b = skipBtn;
            skipBtn = null;
            if (b != null && !b.IsDisposed) b.Close();
        }

        /// <summary>能被叫來跑（照 Full 版 gather）：在畫面上、沒被拖著、沒在別的遊戲或賽跑、不是正要走的（上一場請來的客人）。
        /// 走路、玩器材、丟到一半的也算（使用者 2026-12-08：桌上三隻，走著的那隻被漏掉）——Done 裡 Motion.Take 會先讓她停下</summary>
        static bool Free(ITossBody b) =>
            b.TossReady && !(b is Companion c && (c.Leaving || c.Dragging)) && !Games.Busy(b) && Motion.Of(b) != Motion.By.Race && Toss.TryRead(b, out _);

        /// <summary>找選手（照 HD 的 gather）：場上閒著的夥伴亂排取 3 隻；不夠就請沒在場上的角色來湊（最多等 10 秒），
        /// 她排最後（最前面那條跑道、貼著地面）。到齊了調 ready</summary>
        public static void Gather(ITossBody h, Action<List<ITossBody>> ready)
        {
            if (host != null) End(host);
            host = h;
            var rs = Toss.Bodies.Where(b => b != h && Free(b)).OrderBy(_ => rnd.Next()).Take(N - 1).ToList();
            var need = N - 1 - rs.Count;
            var main = Pet.Main;
            if (need <= 0 || main == null) { Done(h, rs, ready); return; }
            var onScreen = new HashSet<string>(Toss.Bodies.Select(Foods.CharOf).Where(c => c != null));
            var room = Math.Max(0, Pet.MaxPets - main.PetsOnScreen);   // 畫面上最多 6 隻（同 Full 版）
            var want = main.RaceCandidates(onScreen).Take(Math.Min(need, room)).ToList();
            if (want.Count == 0) { Done(h, rs, ready); return; }
            Gathering = true;
            h.TossJs("say('等等，我去叫人來一起跑～')");
            guests.AddRange(want);
            foreach (var id in want) main.RaceCall(id, h.TossHandle);   // 站到開賽那隻的螢幕上
            var until = Toss.Now + 10;
            void Wait()
            {
                if (h != host) { Gathering = false; return; }
                var came = Toss.Bodies.Where(b => b is Companion && want.Contains(Foods.CharOf(b)) && b.TossReady && b.TossInsets != null).ToList();
                if (came.Count < want.Count && Toss.Now < until) { Pet.After(300, Wait); return; }
                Pet.After(900, () =>   // 剛登場：等她噗一下站好
                {
                    Gathering = false;
                    if (h != host) return;
                    rs.AddRange(came.Where(b => !rs.Contains(b) && b.TossReady));
                    Done(h, rs, ready);
                });
            }
            Pet.After(600, Wait);
        }
        static void Done(ITossBody h, List<ITossBody> rs, Action<List<ITossBody>> ready)
        {
            foreach (var r in rs) Motion.Take(r, Motion.By.Race);   // 走到一半、丟到一半的：先停下
            rs.Add(h);
            runners = rs;
            ready(runners);
        }

        /// <summary>網頁說押好了：排跑道、開跑</summary>
        public static void Go(ITossBody h)
        {
            if (h != host || runners.Count < 2 || runners.Any(r => !r.TossReady) || !Toss.TryRead(h, out var hm)) { h.TossJs("raceResult(-1)"); return; }
            var n = runners.Count;
            var plan = RacePlan.Plan(n, rnd);
            curves = plan.curves; warps = plan.warps; ends = plan.ends;
            winner = Array.IndexOf(ends, ends.Min());
            tEnd = ends.Max();
            LineUp(hm);
            live = true;
            ShowSkip(h.TossDpi);
            Restack();
            foreach (var r in runners) r.TossJs("raceCue('line')");
            h.TossJs("raceStatus('預備……')");
            Pet.After(1200, () =>
            {
                if (h != host || runners.Count == 0) return;
                h.TossJs("raceStatus('開跑！')");
                foreach (var r in runners) r.TossJs("raceCue('run')");
                arrived = new bool[n];
                leader = -1;
                if (t0 < 0) t0 = Toss.Now - tEnd - 0.05; else t0 = Toss.Now;   // 還沒開跑就按了跳過
                nextCheer = Toss.Now + 1.5;
                if (timer == null) { timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) }; timer.Tick += (_, __) => Tick(); }
                timer.Start();
            });
            t0 = 0;
        }

        /// <summary>排跑道：她那塊螢幕的地面，一條條往上錯開（每隻的頭都看得到）</summary>
        static void LineUp(TossPhysics.Mover hm)
        {
            var n = runners.Count;
            var floor = Toss.FloorOf(hm);
            var ms = runners.Select(r => { Toss.TryRead(r, out var m); return m; }).ToArray();
            for (int i = 0; i < n; i++)
                if (!home.ContainsKey(runners[i])) home[runners[i]] = ((int)Math.Round(ms[i].X), (int)Math.Round(ms[i].Y));
            var gap = ms.Average(m => m.Bottom - m.Top) * 0.28;
            var widest = ms.Max(m => m.Right - m.Left);
            laneY = new double[n]; offL = new double[n];
            for (int i = 0; i < n; i++)
            {
                var bottom = floor.B - gap * (n - 1 - i);
                laneY[i] = bottom - (ms[i].Bottom - ms[i].Y);
                offL[i] = ms[i].Left - ms[i].X;
            }
            x0 = floor.L + 8;
            x1 = Math.Max(x0 + 100, floor.R - 8 - widest);
            finishR = (int)Math.Round(floor.R - 8);
            laneTop = (int)Math.Round(Enumerable.Range(0, n).Min(i => laneY[i] + (ms[i].Top - ms[i].Y)));
            for (int i = 0; i < n; i++)
            {
                Motion.Take(runners[i], Motion.By.Race);
                Native.MoveTo(runners[i].TossHandle, (int)Math.Round(x0 - offL[i]), (int)Math.Round(laneY[i]));
            }
        }

        public static void Skip()
        {
            if (Running) t0 = Toss.Now - tEnd - 0.05;
            else if (runners.Count > 0) t0 = -1;   // 還在「預備」：開跑時直接跳到終點
        }

        static void Tick()
        {
            if (runners.Count == 0 || runners.Any(r => !r.TossReady)) { Abort(); return; }
            var t = Toss.Now - t0;
            var pos = new double[runners.Count];
            for (int i = 0; i < runners.Count; i++)
            {
                var d = pos[i] = RacePlan.Pos(curves[i], warps[i], t);
                Native.MoveTo(runners[i].TossHandle, (int)Math.Round(x0 + d * (x1 - x0) - offL[i]), (int)Math.Round(laneY[i]));
                if (d >= 1 && !arrived[i]) { arrived[i] = true; runners[i].TossJs("raceCue('stop')"); }
            }
            if (t > 1 && Toss.Now >= nextCheer)
            {
                var best = Array.IndexOf(pos, pos.Max());
                if (leader >= 0 && best != leader && pos[best] < 0.97)
                {
                    runners[best].TossJs($"raceSay({Pet.Q(Overtake[rnd.Next(Overtake.Length)])})");
                    nextCheer = Toss.Now + 1.2;
                }
                leader = best;
            }
            if (t >= tEnd) Finish();
        }

        static void Finish()
        {
            timer.Stop();
            live = false;
            HideSkip();
            foreach (var r in runners) r.TossJs("raceCue('stop')");
            var w = runners[winner];
            if (w != host) w.TossJs($"raceSay({Pet.Q(Won[rnd.Next(Won.Length)])})");
            var h = host;
            Pet.After(600, () => h?.TossJs($"raceResult({winner})"));
        }

        static void Abort()
        {
            timer?.Stop();
            live = false;
            HideSkip();
            host?.TossJs("raceResult(-1)");
        }

        /// <summary>不玩了：每隻放回賽跑前的位置</summary>
        public static void End(ITossBody h)
        {
            if (h != host) return;
            timer?.Stop();
            live = false;
            HideSkip();
            foreach (var r in runners)
            {
                r.TossJs("raceCue('done')");
                if (r.TossReady && home.TryGetValue(r, out var p)) { Native.MoveTo(r.TossHandle, p.x, p.y); r.TossStopped(); }
            }
            runners = new List<ITossBody>();
            home.Clear();
            host = null;
            SendGuestsHome();
        }

        /// <summary>臨時請來的請回去</summary>
        static void SendGuestsHome()
        {
            if (guests.Count > 0) Pet.Main?.RaceSendHome(guests);
            guests.Clear();
            Gathering = false;
        }

        public static void Forget(ITossBody b)
        {
            if (b == host) { timer?.Stop(); live = false; HideSkip(); foreach (var r in runners.Where(r => r != b)) { r.TossJs("raceCue('done')"); if (home.TryGetValue(r, out var p)) Native.MoveTo(r.TossHandle, p.x, p.y); } runners = new List<ITossBody>(); home.Clear(); host = null; SendGuestsHome(); return; }
            if (runners.Contains(b) && Running) Abort();
        }
    }
}
