using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CrossPet
{
    /// <summary>
    /// Token 經濟（DeskPet-Lite，設計見 docs/superpowers/specs/lite-modes-design.md 的 B-1、B-2）。純計算，不碰檔案和視窗，單元測試在 LogicTests。
    /// 存檔在 Wallet.cs（加密）。和好感度、小本子完全分開：這裡不讀也不寫它們。
    /// - 顯卡掛機：每換一張產出 ×3、價格 ×3.85；每張可超頻 10 級（每級 +15%）。兩種模式都會產出，程式開著才算，一次最多算 5 秒。
    /// - 秘書在演 AI 工作時產出兩倍（多的那份記在她名下，只是統計）。
    /// - BB＝目前顯卡 10 秒的產出（報酬用 BB 算，升級後跟著變大）。
    /// - 抽卡價格不跟 BB 走：第 n 抽＝「標準進度玩家」在第 n/15 小時時 48 秒的產出（Reference 算一次價目表）。
    /// - 重複卡退回那一抽價格的 1/3。餵食固定 60。
    /// 數值和 tools/economy-sim.py 一致，改這裡要一起改。
    /// </summary>
    static class Economy
    {
        public const double StartTokens = 1000, FeedCost = 60;
        public const int OcMax = 10;
        public const double OcStep = 0.15, ProdBase = 1, ProdGrowth = 3, PriceFirst = 1500, PriceGrowth = 3.85;
        public const double BbSeconds = 10, MaxTick = 5, WorkBoost = 2;
        public const double PullShare = 0.20, PullsPerHour = 15, NewBias = 0.5, DupRefund = 1.0 / 3;

        /// <summary>顯卡（名字沿用 DeskPet HD，使用者自己的專案）</summary>
        public static readonly string[] Gpus =
        {
            "Gefork 256", "Gefork2 GTS", "Gefork3 Ti 500", "Gefork4 Ti 4600", "Gefork FX 5950 Ultra",
            "Gefork 6800 Ultra", "Gefork 7800 GX", "Gefork 8800 GX", "Gefork 9800 GX", "Gefork GX 280",
            "Gefork GX 480", "Gefork GX 580", "Gefork GX 680", "Gefork GX 780 Ti", "Gefork GX 980 Ti",
            "Gefork GX 1080 Ti", "TYTAN V", "Gefork RX 2080 Ti", "Gefork RX 3090", "Gefork RX 4090",
            "Gefork RX 5090", "Hoppa 100", "Hoppa 200", "Blakwel 200", "Blakwel 300",
        };

        /// <summary>顯卡長什麼樣（Token 視窗的圖 web/token/gpu-&lt;樣子&gt;.png；和 DeskPet HD 同一套分法）</summary>
        public static string GpuKind(int tier) =>
            tier <= 6 ? "retro" : tier <= 15 ? "blower" : tier == 16 ? "titan" : tier == 17 || tier == 20 ? "dual" : tier <= 19 ? "triple" : "dc";

        /// <summary>互動的小獎勵：(幾秒的產出, 冷卻秒數)。只在活潑模式給（呼叫的地方管）</summary>
        public static readonly Dictionary<string, (double secs, double cool)> Rewards = new Dictionary<string, (double, double)>
        {
            ["pat"] = (2, 3),     // 摸頭、蹭頭
            ["play"] = (5, 0),    // 玩一次器材、踢一次球
        };

        public static double Prod(int tier, int oc = 0) => ProdBase * Math.Pow(ProdGrowth, tier) * (1 + OcStep * oc);
        public static double Price(int tier) => tier <= 0 ? 0 : PriceFirst * Math.Pow(PriceGrowth, tier - 1);
        /// <summary>超頻到下一級：約這張卡一分鐘的產出，每級 ×1.32</summary>
        public static double OcPrice(int tier, int oc) => Prod(tier) * 60 * Math.Pow(1.32, oc);

        /// <summary>錢包（Wallet.cs 存讀）</summary>
        public sealed class State
        {
            public double Tokens = StartTokens;
            public int Tier, Oc, Pulls;
            public int FreePulls;   // 升級顯卡送的免費抽（使用者 2026-12-08：每升一次送十抽，不算進漲價的次數）
            public double EarnedIdle, EarnedWork, EarnedPlay, SpentGpu, SpentPull, SpentFood, Refunded;
            public HashSet<string> Cards = new HashSet<string>();
            public Dictionary<string, double> WorkBy = new Dictionary<string, double>();   // 秘書工作多賺的，記在誰名下（統計）
            public Dictionary<string, double> Counts = new Dictionary<string, double>();   // 各種事做了幾次（成就與統計：feed、treat、study…）

            public double Production => Prod(Tier, Oc);
            /// <summary>圖鑑收集度 0~1（照稀有度加權，見 CollectionOf）。不存檔：Wallet 開始時、抽卡後重算</summary>
            public double Collection;
            /// <summary>實際每秒賺多少：產出 ×（1 + 收集度），圖鑑全滿兩倍。掛機、秘書工作、互動獎勵都吃這個</summary>
            public double Earning => Production * (1 + Collection);
            public double BB => Math.Max(1, Math.Floor(Production * BbSeconds));
            public double? NextCost => Tier + 1 >= Gpus.Length ? (double?)null : Price(Tier + 1);
            public double? OcCost => Oc >= OcMax ? (double?)null : OcPrice(Tier, Oc);
        }

        /// <summary>照經過的時間加產出（一次最多 5 秒：睡眠、改時間不會多拿）。working：正在演工作的秘書（多一份算她的）</summary>
        public static double Accrue(State s, double dt, IList<string> working)
        {
            dt = Math.Max(0, Math.Min(MaxTick, dt));
            var basic = s.Earning * dt;
            s.Tokens += basic; s.EarnedIdle += basic;
            var n = basic;
            if (working != null && working.Count > 0)
            {
                // 兩倍：多的那份平分給在工作的秘書（一隻在工作就是全部給她）
                var extra = basic * (WorkBoost - 1);
                s.Tokens += extra; s.EarnedWork += extra; n += extra;
                foreach (var who in working) { s.WorkBy.TryGetValue(who, out var w); s.WorkBy[who] = w + extra / working.Count; }
            }
            return n;
        }

        /// <summary>互動獎勵；cool 是各種獎勵下次能拿的時間（呼叫的地方保存）。回傳拿了多少（冷卻中 0）</summary>
        public static double Reward(State s, string kind, double now, Dictionary<string, double> cool)
        {
            if (!Rewards.TryGetValue(kind, out var r)) return 0;
            if (cool.TryGetValue(kind, out var next) && now < next) return 0;
            cool[kind] = now + r.cool;
            var n = Math.Max(1, s.Earning * r.secs);
            s.Tokens += n; s.EarnedPlay += n;
            return n;
        }

        public static bool Pay(State s, double n)
        {
            if (n <= 0) return true;
            if (s.Tokens < n) return false;
            s.Tokens -= n;
            return true;
        }

        public static bool Upgrade(State s)
        {
            var c = s.NextCost;
            if (c == null || !Pay(s, c.Value)) return false;
            s.SpentGpu += c.Value; s.Tier++; s.Oc = 0;
            s.FreePulls += FreeOnUpgrade;
            return true;
        }

        public const int FreeOnUpgrade = 10;

        public static bool Overclock(State s)
        {
            var c = s.OcCost;
            if (c == null || !Pay(s, c.Value)) return false;
            s.SpentGpu += c.Value; s.Oc++;
            return true;
        }

        public static bool Feed(State s)
        {
            if (!Pay(s, FeedCost)) return false;
            s.SpentFood += FeedCost;
            return true;
        }

        // ---------------- 成就（2026-12-08 使用者確認的草案） ----------------
        // 每種三級（銅、銀、金），達成就直接給 Token：20／100／500 BB（BB 跟著顯卡變大，後期也有意義）。
        // 領到第幾級記在 Counts["ach.<id>"]（0～3）；拿了多少記在 Counts["achReward"]。不碰好感度、小本子。
        public sealed class Achievement
        {
            public string Id, Name, Icon, Unit;
            public double[] Goals;
            public Func<State, double> Value;
        }
        public static readonly string[] AchTierNames = { "銅", "銀", "金" };
        public static readonly double[] AchRewardBB = { 20, 100, 500 };
        static double Cnt(State s, string k) => s.Counts.TryGetValue(k, out var v) ? v : 0;
        public static readonly Achievement[] Achievements =
        {
            new Achievement { Id = "feed", Name = "餵食", Icon = "🍙", Unit = "次", Goals = new double[] { 10, 50, 200 }, Value = s => Cnt(s, "feed") },
            new Achievement { Id = "treat", Name = "請客", Icon = "🎁", Unit = "次", Goals = new double[] { 5, 30, 100 }, Value = s => Cnt(s, "treat") },
            new Achievement { Id = "study", Name = "陪讀", Icon = "📖", Unit = "次", Goals = new double[] { 5, 25, 100 }, Value = s => Cnt(s, "study") },
            new Achievement { Id = "game", Name = "小遊戲", Icon = "🎲", Unit = "局", Goals = new double[] { 20, 100, 500 }, Value = s => Cnt(s, "game") },
            new Achievement { Id = "gear", Name = "玩器材", Icon = "⚽", Unit = "次", Goals = new double[] { 20, 100, 500 }, Value = s => Cnt(s, "gear") },
            new Achievement { Id = "gpu", Name = "顯卡", Icon = "💻", Unit = "張", Goals = new double[] { 5, 10, 15 }, Value = s => s.Tier + 1 },
            new Achievement { Id = "cards", Name = "卡片收集", Icon = "🃏", Unit = "張", Goals = new double[] { 10, 30, 60 }, Value = s => s.Cards.Count },
        };
        public static int AchClaimed(State s, Achievement a) => (int)Math.Max(0, Math.Min(3, Cnt(s, "ach." + a.Id)));
        public static int AchReached(State s, Achievement a) => a.Goals.Count(g => a.Value(s) >= g);

        /// <summary>檢查成就：新達成的每一級都發獎勵、記下來。回傳 (成就, 第幾級 0～2, 給了多少)</summary>
        public static List<(Achievement a, int tier, double reward)> CheckAchievements(State s)
        {
            var got = new List<(Achievement, int, double)>();
            foreach (var a in Achievements)
            {
                var reached = AchReached(s, a);
                for (int t = AchClaimed(s, a); t < reached; t++)
                {
                    var n = s.BB * AchRewardBB[t];
                    s.Tokens += n;
                    s.Counts["achReward"] = Cnt(s, "achReward") + n;
                    s.Counts["ach." + a.Id] = t + 1;
                    got.Add((a, t, n));
                }
            }
            return got;
        }

        // ---------------- 抽卡價目表 ----------------

        /// <summary>標準進度：收入的兩成拿去抽卡，其餘貪心買回本最快的（升級或超頻）。回傳每小時整點時的產出（到最後一張顯卡為止）</summary>
        public static List<double> Reference(double dt = 10)
        {
            double bal = StartTokens, secs = 0; int t = 0, oc = 0;
            var hourly = new List<double>();
            while (t < Gpus.Length - 1)
            {
                var p = Prod(t, oc);
                bal += p * dt * (1 - PullShare);
                secs += dt;
                if (secs % 3600 == 0) hourly.Add(p);
                while (true)
                {
                    // 回本最快：價格 / 多出來的產出 最小
                    double upCost = Price(t + 1), upGain = Prod(t + 1) - p;
                    var best = (up: true, cost: upCost, ratio: upGain > 0 ? upCost / upGain : double.MaxValue);
                    if (oc < OcMax)
                    {
                        double ocCost = OcPrice(t, oc), ocGain = Prod(t, oc + 1) - p;
                        var r = ocGain > 0 ? ocCost / ocGain : double.MaxValue;
                        if (r < best.ratio) best = (false, ocCost, r);
                    }
                    if (bal < best.cost) break;
                    bal -= best.cost;
                    if (best.up) { t++; oc = 0; } else oc++;
                    p = Prod(t, oc);
                }
            }
            return hourly;
        }

        static List<double> table;
        public static IReadOnlyList<double> Table => table ?? (table = Reference());

        /// <summary>第 n 抽（從 0 起）的價格</summary>
        public static double PullCost(int n)
        {
            var h = Table;
            if (h.Count == 0) return PriceFirst;
            var i = Math.Min((int)(n / PullsPerHour), h.Count - 1);
            return Math.Round(PullShare * h[i] * 3600 / PullsPerHour);
        }

        // ---------------- 卡片 ----------------

        public enum Rarity { N, SR, SSR }
        public static readonly (Rarity r, double p)[] RarityOdds = { (Rarity.N, 0.85), (Rarity.SR, 0.10), (Rarity.SSR, 0.05) };

        /// <summary>一張卡：角色資料夾名 + 姿態</summary>
        public sealed class Card
        {
            public string Id, Character, Pose; public Rarity Rarity;
        }

        static readonly Regex NotCard = new Regex(@"^(edge_|idle-blink|idle$|avatar|portrait|mini|clawd)", RegexOptions.Compiled);

        /// <summary>這張圖算不算卡：彩蛋角色（egg-）、貼邊、眨眼、頭像不算。回傳 null = 不算</summary>
        public static Card CardOf(string character, string file)
        {
            if (character.StartsWith("egg-") || !file.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) return null;
            var pose = file.Substring(0, file.Length - 5);
            if (NotCard.IsMatch(pose)) return null;
            var r = pose.StartsWith("fest_") ? Rarity.SSR : pose.StartsWith("greet_") ? Rarity.SR : Rarity.N;
            return new Card { Id = character + "/" + pose, Character = character, Pose = pose, Rarity = r };
        }

        /// <summary>
        /// 圖鑑收集度（0~1）：每張卡的份量 = 抽到它有多難（1 / 單張機率 = 這個稀有度的張數 / 這個稀有度的機率），
        /// 所以一張 SSR 比一張 N 重得多；全部收齊 = 1（產出兩倍）
        /// </summary>
        public static double CollectionOf(IList<Card> all, ICollection<string> owned)
        {
            if (all == null || all.Count == 0) return 0;
            double have = 0, total = 0;
            foreach (var g in all.GroupBy(c => c.Rarity))
            {
                var p = RarityOdds.First(x => x.r == g.Key).p;
                var w = g.Count() / p;
                foreach (var c in g) { total += w; if (owned.Contains(c.Id)) have += w; }
            }
            return total > 0 ? Math.Min(1, have / total) : 0;
        }

        /// <summary>抽一張：先抽稀有度，再 50% 保證是這個稀有度裡還沒有的，否則隨機</summary>
        public static Card Draw(IList<Card> all, ICollection<string> owned, Random rnd)
        {
            if (all.Count == 0) return null;
            var u = rnd.NextDouble(); var rarity = RarityOdds[RarityOdds.Length - 1].r;
            foreach (var (r, p) in RarityOdds) { if (u < p) { rarity = r; break; } u -= p; }
            var pool = all.Where(c => c.Rarity == rarity).ToList();
            if (pool.Count == 0) pool = all.ToList();
            if (rnd.NextDouble() < NewBias)
            {
                var fresh = pool.Where(c => !owned.Contains(c.Id)).ToList();
                if (fresh.Count > 0) return fresh[rnd.Next(fresh.Count)];
            }
            return pool[rnd.Next(pool.Count)];
        }

        /// <summary>抽卡：付這一抽的錢、抽、記下來；重複的退 1/3。回傳 (卡, 是不是新的, 退了多少)；錢不夠回傳 null</summary>
        public static (Card card, bool isNew, double refund)? Pull(State s, IList<Card> all, Random rnd)
        {
            if (all.Count == 0) return null;
            double cost;
            if (s.FreePulls > 0) { s.FreePulls--; cost = 0; }   // 免費的先用：不花錢、不算進漲價的次數、重複的也沒得退
            else
            {
                cost = PullCost(s.Pulls);
                if (!Pay(s, cost)) return null;
                s.SpentPull += cost; s.Pulls++;
            }
            var c = Draw(all, s.Cards, rnd);
            var isNew = s.Cards.Add(c.Id);
            double refund = 0;
            if (!isNew) { refund = Math.Floor(cost * DupRefund); s.Tokens += refund; s.Refunded += refund; }
            return (c, isNew, refund);
        }

        // ---------------- 顯示 ----------------

        static readonly (double v, string u)[] Units = { (1e20, "垓"), (1e16, "京"), (1e12, "兆"), (1e8, "億"), (1e4, "萬") };
        /// <summary>數字：萬、億、兆…</summary>
        public static string Fmt(double n)
        {
            foreach (var (v, u) in Units)
                if (Math.Abs(n) >= v) { var x = n / v; return (x < 10 ? x.ToString("0.00") : x < 100 ? x.ToString("0.0") : x.ToString("0")) + u; }
            return Math.Abs(n) >= 100 ? n.ToString("#,0") : n.ToString("0.#");
        }
    }
}
