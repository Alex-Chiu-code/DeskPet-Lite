using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CrossPet
{
    /// <summary>
    /// Token 視窗（右鍵「Token…」，DeskPet-Lite 第 7 批）：載入 app/web/tokens.html，分頁：錢包＋顯卡、抽卡、圖鑑、成就與統計。
    /// 頁面發 {cmd: get / upgrade / oc / pull(n)}；這裡改 Wallet 後用 setState 推回去。開著時每秒推一次餘額，關了就不算（不吃資源）。
    /// 圖鑑是獨立頁面，不放進小本子；不碰好感度。
    /// </summary>
    sealed class TokenWindow
    {
        readonly Window window;
        readonly WebView2 web;
        readonly DispatcherTimer tick;
        static readonly Random rnd = new Random();
        static List<Economy.Card> cards;
        static Dictionary<string, (string name, string accent, string url)> info;   // 卡 id → 顯示用的名字、顏色、圖
        public event Action Closed;

        readonly Func<string> character;   // 主桌寵現在是誰（配色跟著她）

        public TokenWindow(CoreWebView2Environment env, Func<string> character)
        {
            this.character = character;
            web = new WebView2();
            web.ZoomFactor = WindowSize.UiZoom;   // 整頁放大（字、卡片一起），窗口跟著放大
            window = new Window { Title = Lang.T("DeskPet-Lite Token"), Width = 620 * WindowSize.UiZoom, Height = WindowSize.FitHeight(720 * 1.08), MinWidth = 460 * WindowSize.UiZoom, Content = web, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            tick.Tick += (_, __) => Push(false);
            window.Closed += (_, __) => { tick.Stop(); Closed?.Invoke(); };
            window.Loaded += async (_, __) =>
            {
                await web.EnsureCoreWebView2Async(env);
                Pet.Map(web.CoreWebView2);
                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                web.CoreWebView2.WebMessageReceived += (_, e) =>
                {
                    if (Store.Json.DeserializeObject(e.WebMessageAsJson) is Dictionary<string, object> msg)
                        try { Handle(msg); } catch (Exception ex) { Store.Log("Token 視窗出錯: " + ex); }
                };
                web.CoreWebView2.Navigate(Store.PageUrl("tokens.html"));
                tick.Start();
            };
        }

        public void Show() { window.Show(); window.Activate(); }

        void Handle(Dictionary<string, object> m)
        {
            var cmd = m.TryGetValue("cmd", out var c) ? c as string : null;
            var s = Wallet.S;
            if (s == null) return;
            switch (cmd)
            {
                case "get": Push(true); return;
                case "upgrade": if (Economy.Upgrade(s)) Wallet.Changed(); Push(false); return;
                case "oc": if (Economy.Overclock(s)) Wallet.Changed(); Push(false); return;
                case "pull":
                {
                    var n = m.TryGetValue("n", out var nv) ? Math.Max(1, Math.Min(10, Convert.ToInt32(nv))) : 1;
                    var got = new List<object>();
                    for (int i = 0; i < n; i++)
                    {
                        var r = Economy.Pull(s, Cards, rnd);   // 抽完 Wallet.Changed 會重算圖鑑加成
                        if (r == null) break;
                        var (card, isNew, refund) = r.Value;
                        got.Add(CardJs(card, isNew, refund));
                    }
                    if (got.Count > 0) Wallet.Changed();
                    Run($"pulled({Store.Json.Serialize(got)})");
                    Push(false);
                    return;
                }
            }
        }

        /// <summary>主桌寵現在是誰；穿著別的衣服就是那件衣服的 id</summary>
        string Worn()
        {
            var who = character?.Invoke();
            return who != null && Store.Skins != null && Store.Skins.TryGetValue(who, out var sk) && sk is string s && s != "" ? s : who;
        }
        string figureOf, figureUrl;
        /// <summary>她的待機立繪網址（換了人才重新找）</summary>
        string Figure(string id)
        {
            if (id != figureOf) { figureOf = id; figureUrl = id == null ? null : CardImages.Of(Store.Characters, id, Store.DataHost).TryGetValue("idle", out var f) ? f as string : null; }
            return figureUrl;
        }

        /// <summary>推狀態；full = 連圖鑑全部卡片一起（剛開、第一次）</summary>
        void Push(bool full)
        {
            var s = Wallet.S;
            if (s == null) return;
            var st = new Dictionary<string, object>
            {
                ["accent"] = UiTheme.For(character?.Invoke()),
                ["character"] = Worn(), ["figure"] = Figure(Worn()),   // 紋理、立繪跟著她（穿著的衣服）
                ["tokens"] = s.Tokens, ["tokensText"] = Economy.Fmt(Math.Floor(s.Tokens)),
                ["prod"] = s.Earning, ["prodText"] = Economy.Fmt(s.Earning), ["collection"] = s.Collection,   // 每秒：已含圖鑑加成 ["working"] = Wallet.WorkingNow,
                ["gpu"] = Economy.Gpus[s.Tier], ["gpuKind"] = Economy.GpuKind(s.Tier), ["tier"] = s.Tier, ["tiers"] = Economy.Gpus.Length, ["oc"] = s.Oc, ["ocMax"] = Economy.OcMax,
                ["next"] = s.Tier + 1 < Economy.Gpus.Length ? Economy.Gpus[s.Tier + 1] : null,
                ["nextCost"] = s.NextCost, ["nextCostText"] = s.NextCost is double nc ? Economy.Fmt(nc) : null,
                ["nextProdText"] = s.Tier + 1 < Economy.Gpus.Length ? Economy.Fmt(Economy.Prod(s.Tier + 1)) : null,
                ["ocCost"] = s.OcCost, ["ocCostText"] = s.OcCost is double oc ? Economy.Fmt(oc) : null,
                ["pullCost"] = Economy.PullCost(s.Pulls), ["pullCostText"] = Economy.Fmt(Economy.PullCost(s.Pulls)),
                ["pull10Text"] = Economy.Fmt(Enumerable.Range(s.Pulls, 10).Sum(i => Economy.PullCost(i))),
                ["pulls"] = s.Pulls, ["free"] = s.FreePulls, ["owned"] = s.Cards.Count, ["total"] = Cards.Count,
                ["stats"] = new Dictionary<string, object>
                {
                    ["idle"] = Economy.Fmt(s.EarnedIdle), ["work"] = Economy.Fmt(s.EarnedWork), ["play"] = Economy.Fmt(s.EarnedPlay),
                    ["gpu"] = Economy.Fmt(s.SpentGpu), ["pull"] = Economy.Fmt(s.SpentPull), ["food"] = Economy.Fmt(s.SpentFood), ["refund"] = Economy.Fmt(s.Refunded),
                },
                // 成就與統計（Economy.Achievements）：每種三級，領到第幾級、下一級要多少
                ["ach"] = Economy.Achievements.Select(a => new Dictionary<string, object>
                {
                    ["name"] = a.Name, ["icon"] = a.Icon, ["unit"] = a.Unit, ["value"] = a.Value(s), ["goals"] = a.Goals,
                    ["claimed"] = Economy.AchClaimed(s, a),
                }).ToArray(),
                ["achRewards"] = Economy.AchRewardBB.Select(bb => Economy.Fmt(bb * s.BB)).ToArray(),
                ["counts"] = new Dictionary<string, object>
                {
                    ["feed"] = Cnt(s, "feed"), ["treat"] = Cnt(s, "treat"), ["study"] = Cnt(s, "study"), ["gear"] = Cnt(s, "gear"), ["game"] = Cnt(s, "game"),
                    ["gameWon"] = Economy.Fmt(Cnt(s, "gameWon")), ["gameLost"] = Economy.Fmt(Cnt(s, "gameLost")), ["achReward"] = Economy.Fmt(Cnt(s, "achReward")),
                },
                ["workBy"] = s.WorkBy.OrderByDescending(kv => kv.Value).Select(kv => new Dictionary<string, object> { ["name"] = NameOf(kv.Key), ["text"] = Economy.Fmt(kv.Value) }).ToArray(),
            };
            if (full)
            {
                st["art"] = Art();   // web/token/ 裡有哪些圖（美術還沒做好的就照原本的樣子）
                st["cards"] = Cards.Select(x => CardJs(x, false, 0)).ToArray();
                st["mine"] = s.Cards.ToArray();
            }
            Run($"setState({Store.Json.Serialize(st)})");
        }

        /// <summary>Token 視窗的美術（art/token 畫好、處理過放進 app/web/token/）：有哪幾張</summary>
        static string[] Art()
        {
            try
            {
                var dir = Path.Combine(Store.Install, "web", "token");
                return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.png").Select(Path.GetFileName).ToArray() : new string[0];
            }
            catch { return new string[0]; }
        }

        static double Cnt(Economy.State s, string k) => s.Counts.TryGetValue(k, out var v) ? v : 0;

        void Run(string code) { try { web.CoreWebView2?.ExecuteScriptAsync(code); } catch { } }

        static Dictionary<string, object> CardJs(Economy.Card c, bool isNew, double refund)
        {
            var i = Info(c);
            return new Dictionary<string, object>
            {
                ["id"] = c.Id, ["character"] = c.Character, ["pose"] = c.Pose, ["rarity"] = c.Rarity.ToString(),
                ["name"] = i.name, ["accent"] = i.accent, ["url"] = i.url, ["isNew"] = isNew, ["refundText"] = refund > 0 ? Economy.Fmt(refund) : null,
            };
        }

        /// <summary>圖鑑：數據目錄 characters 裡每個角色（含衣服）的姿態圖，彩蛋角色、貼邊、眨眼、頭像不算（Economy.CardOf）。開視窗時讀一次</summary>
        internal static List<Economy.Card> Cards
        {
            get
            {
                if (cards != null) return cards;
                cards = new List<Economy.Card>();
                info = new Dictionary<string, (string, string, string)>();
                try
                {
                    foreach (var dir in Directory.GetDirectories(Store.Characters).OrderBy(x => x, StringComparer.Ordinal))
                    {
                        var id = Path.GetFileName(dir);
                        var meta = Store.ReadJson(Path.Combine(dir, "character.json"));
                        if (meta == null) continue;
                        var name = meta.TryGetValue("name", out var n) ? n as string ?? id : id;
                        if (meta.TryGetValue("skinName", out var sk) && sk is string skin) name += "・" + skin;
                        var accent = meta.TryGetValue("accent", out var a) ? a as string : null;
                        if (accent == null && meta.TryGetValue("skinOf", out var so) && so is string baseId)
                        {
                            var bm = Store.ReadJson(Path.Combine(Store.Characters, baseId, "character.json"));
                            if (bm != null && bm.TryGetValue("accent", out var ba)) accent = ba as string;
                        }
                        foreach (var f in Directory.GetFiles(dir).OrderBy(x => x, StringComparer.Ordinal))
                        {
                            var card = Economy.CardOf(id, Path.GetFileName(f));
                            if (card == null) continue;
                            cards.Add(card);
                            info[card.Id] = (name, accent ?? "#e0b48a", $"https://{Store.DataHost}/characters/{Uri.EscapeDataString(id)}/{Uri.EscapeDataString(Path.GetFileName(f))}");
                        }
                    }
                }
                catch (Exception e) { Store.Log("圖鑑讀不到: " + e.Message); }
                return cards;
            }
        }

        static (string name, string accent, string url) Info(Economy.Card c) =>
            info != null && info.TryGetValue(c.Id, out var i) ? i : (c.Character, "#e0b48a", "");

        static string NameOf(string character)
        {
            var meta = Store.ReadJson(Path.Combine(Store.Characters, character, "character.json"));
            return meta != null && meta.TryGetValue("name", out var n) && n is string s ? s : character;
        }
    }
}
