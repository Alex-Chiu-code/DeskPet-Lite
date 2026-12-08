using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace CrossPet
{
    /// <summary>
    /// Token 錢包（DeskPet-Lite）：數值在 Economy.cs，這裡管存檔、計時、誰在工作。
    /// - 存在數據目錄的 wallet.dat：JSON 先加 HMAC 簽章，再用 Windows DPAPI 加密（綁這個 Windows 帳號）。
    ///   改過或搬到別台電腦會解不開 → 改用上一份 wallet.bak；兩份都壞才重新開始（記一筆 log）。
    /// - 每 2 秒照經過的時間加產出（一次最多 5 秒）；有變動時每 30 秒存一次，花錢、退出時馬上存。
    /// - 和 DeskPet 的錢包分開，不共用；不碰好感度、小本子。
    /// </summary>
    static class Wallet
    {
        static readonly byte[] Secret = Encoding.UTF8.GetBytes("DeskPet-Lite/wallet/v1:踓岧ˑ");
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("DLW1");
        static string FilePath => Path.Combine(Store.Data, "wallet.dat");
        static string BakPath => Path.Combine(Store.Data, "wallet.bak");

        public static Economy.State S { get; private set; }
        static DispatcherTimer timer;
        static double last, lastSave;
        static bool dirty;
        static readonly Dictionary<string, double> cool = new Dictionary<string, double>();
        static readonly Dictionary<ITossBody, string> working = new Dictionary<ITossBody, string>();   // 正在演 AI 工作的秘書 → 角色 id

        /// <summary>主桌寵頁面載好時調（重載也會再調，只做一次）</summary>
        public static void Init()
        {
            if (S != null) return;
            S = Load();
            RefreshCollection();
            last = lastSave = Toss.Now;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, __) => Tick();
            timer.Start();
            if (Application.Current != null) Application.Current.Exit += (_, __) => Save();
            Pet.After(8000, () => { CheckAchievements(); Save(); });   // 之前就做到的（成就是後來才加的）：開好一陣子再一起發
        }

        static void Tick()
        {
            var now = Toss.Now;
            foreach (var b in working.Keys.ToList()) if (!Toss.Bodies.Contains(b)) working.Remove(b);   // 走掉的同伴
            Economy.Accrue(S, now - last, working.Values.Distinct().ToList());
            last = now;
            dirty = true;
            if (now - lastSave > 30) Save();
        }

        /// <summary>有秘書正在演 AI 工作（產出兩倍中）</summary>
        public static bool WorkingNow => working.Count > 0;
        /// <summary>這一隻正在演 AI 工作嗎（鬼抓人、鬥牛不找在工作的）</summary>
        public static bool IsWorking(ITossBody b) => working.ContainsKey(b);

        /// <summary>網頁回報：她開始／停止演 AI 工作（aiWorking）</summary>
        public static void SetWorking(ITossBody b, string character, bool on)
        {
            if (on && !string.IsNullOrEmpty(character)) working[b] = character; else working.Remove(b);
        }

        /// <summary>互動小獎勵（pat、play）；只在活潑模式</summary>
        public static void Reward(string kind)
        {
            if (S == null || !Modes.IsLively) return;
            if (Economy.Reward(S, kind, Toss.Now, cool) > 0) dirty = true;
        }

        /// <summary>統計（成就用）：某件事又發生了一次。不碰好感度、小本子</summary>
        public static void Count(string kind, double n = 1)
        {
            if (S == null) return;
            S.Counts.TryGetValue(kind, out var v); S.Counts[kind] = v + n;
            dirty = true;
            CheckAchievements();
        }

        /// <summary>花錢、抽卡之後：馬上存（換了顯卡、抽到新卡也可能達成成就）</summary>
        public static void Changed() { dirty = true; RefreshCollection(); CheckAchievements(); Save(); }

        /// <summary>圖鑑加成（Economy.CollectionOf）：卡片清單在 TokenWindow 讀一次就留著</summary>
        static void RefreshCollection()
        {
            try { S.Collection = Economy.CollectionOf(TokenWindow.Cards, S.Cards); } catch (Exception e) { Store.Log("圖鑑加成算不了: " + e.Message); }
        }

        /// <summary>達成成就時（獎勵已經入帳）：主桌寵說一句恭喜（Pet.cs 接）。參數是要說的話</summary>
        public static event Action<string> Unlocked;
        static void CheckAchievements()
        {
            var got = Economy.CheckAchievements(S);
            if (got.Count == 0) return;
            dirty = true;
            var total = got.Sum(g => g.reward);
            var (a, t, _) = got[got.Count - 1];
            var what = $"{a.Icon} {a.Name}・{Economy.AchTierNames[t]}";
            var text = (got.Count == 1 ? $"達成成就「{what}」！" : $"達成 {got.Count} 個成就（{what}…）！") + $"\n+{Economy.Fmt(total)} Token";
            Store.Log($"成就：{string.Join("、", got.Select(g => g.a.Id + (g.tier + 1)))} +{total:0}");
            Unlocked?.Invoke(text);
        }

        public static void Save()
        {
            if (S == null || !dirty) return;
            try
            {
                Write(S);
                dirty = false;
                lastSave = Toss.Now;
            }
            catch (Exception e) { Store.Log("錢包存不了: " + e.Message); }
        }

        static void Write(Economy.State s)
        {
            var js = Encoding.UTF8.GetBytes(Store.Json.Serialize(ToDict(s)));
            var body = js.Concat(new byte[] { (byte)'\n' }).Concat(Encoding.ASCII.GetBytes(Sign(js))).ToArray();
            var data = Magic.Concat(ProtectedData.Protect(body, Entropy, DataProtectionScope.CurrentUser)).ToArray();
            Directory.CreateDirectory(Store.Data);
            var tmp = FilePath + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, BakPath); else File.Move(tmp, FilePath);
        }

        // ---- 設定搬家（Migrate.cs）：wallet.dat 綁這個 Windows 帳號搬不走；搬家檔裡放內容本身（整個搬家檔由 MoveFile 加密），到新電腦重新存成 wallet.dat ----
        public static Dictionary<string, object> Export() => ToDict(S ?? Load());

        /// <summary>啟動時、Init 之前調</summary>
        public static bool Import(Dictionary<string, object> d)
        {
            if (S != null || d == null) return false;
            Write(FromDict(d));
            return true;
        }

        static Economy.State Load()
        {
            foreach (var p in new[] { FilePath, BakPath })
            {
                try { if (File.Exists(p)) return Read(p); } catch { }
            }
            if (File.Exists(FilePath)) Store.Log("錢包讀不了（被改過或換了電腦），重新開始");
            return new Economy.State();
        }

        static Economy.State Read(string path)
        {
            var raw = File.ReadAllBytes(path);
            if (raw.Length < 4 || !raw.Take(4).SequenceEqual(Magic)) throw new InvalidDataException("magic");
            var body = ProtectedData.Unprotect(raw.Skip(4).ToArray(), Entropy, DataProtectionScope.CurrentUser);
            var cut = Array.LastIndexOf(body, (byte)'\n');
            if (cut < 0) throw new InvalidDataException("format");
            var js = body.Take(cut).ToArray();
            var sig = Encoding.ASCII.GetString(body, cut + 1, body.Length - cut - 1);
            if (!FixedEquals(sig, Sign(js))) throw new InvalidDataException("signature");
            if (!(Store.Json.DeserializeObject(Encoding.UTF8.GetString(js)) is Dictionary<string, object> d)) throw new InvalidDataException("json");
            return FromDict(d);
        }

        static byte[] Entropy { get { using (var h = SHA256.Create()) return h.ComputeHash(Secret); } }
        static string Sign(byte[] js) { using (var h = new HMACSHA256(Secret)) return BitConverter.ToString(h.ComputeHash(js)).Replace("-", "").ToLowerInvariant(); }
        static bool FixedEquals(string a, string b)
        {
            if (a.Length != b.Length) return false;
            var diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        static Dictionary<string, object> ToDict(Economy.State s) => new Dictionary<string, object>
        {
            ["ver"] = 1, ["tokens"] = s.Tokens, ["tier"] = s.Tier, ["oc"] = s.Oc, ["pulls"] = s.Pulls, ["freePulls"] = s.FreePulls,
            ["earnedIdle"] = s.EarnedIdle, ["earnedWork"] = s.EarnedWork, ["earnedPlay"] = s.EarnedPlay,
            ["spentGpu"] = s.SpentGpu, ["spentPull"] = s.SpentPull, ["spentFood"] = s.SpentFood, ["refunded"] = s.Refunded,
            ["cards"] = s.Cards.OrderBy(x => x).ToArray(), ["workBy"] = s.WorkBy, ["counts"] = s.Counts,
        };

        static Economy.State FromDict(Dictionary<string, object> d)
        {
            double D(string k) => d.TryGetValue(k, out var v) && v != null ? Convert.ToDouble(v) : 0;
            var s = new Economy.State
            {
                Tokens = D("tokens"), Tier = (int)D("tier"), Oc = (int)D("oc"), Pulls = (int)D("pulls"), FreePulls = (int)D("freePulls"),
                EarnedIdle = D("earnedIdle"), EarnedWork = D("earnedWork"), EarnedPlay = D("earnedPlay"),
                SpentGpu = D("spentGpu"), SpentPull = D("spentPull"), SpentFood = D("spentFood"), Refunded = D("refunded"),
            };
            s.Tier = Math.Max(0, Math.Min(Economy.Gpus.Length - 1, s.Tier));
            s.Oc = Math.Max(0, Math.Min(Economy.OcMax, s.Oc));
            if (d.TryGetValue("cards", out var c) && c is System.Collections.IEnumerable list)
                foreach (var x in list) if (x is string id) s.Cards.Add(id);
            if (d.TryGetValue("workBy", out var w) && w is Dictionary<string, object> wd)
                foreach (var kv in wd) s.WorkBy[kv.Key] = Convert.ToDouble(kv.Value);
            if (d.TryGetValue("counts", out var cn) && cn is Dictionary<string, object> cd)
                foreach (var kv in cd) s.Counts[kv.Key] = Convert.ToDouble(kv.Value);
            return s;
        }
    }
}
