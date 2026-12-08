using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace CrossPet
{
    /// <summary>
    /// 待辦（右鍵「工具 ▸ 待辦…」，使用者 2026-12-09）：記下要做的事，到點由你挑的那隻角色提醒你。
    /// 時間用「星盤」挑（todo.html）；可以每天／平日／每週重複，也可以只記著不提醒。
    /// 分工：
    ///   這裡：存檔（資料夾裡的 todos.json，不放 settings.json，免得清單一長拖慢設定）、每 20 秒看有沒有到點、視窗的命令。
    ///   TodoRule.cs：重複的下一次、到點、勾完成怎麼算（純函數，有測試）。
    ///   Pet.Todo.cs：到點了誰來說（那隻在畫面上就她說，不在就最近互動的那隻代說；大家都藏著 → 系統匣跳通知）。
    ///   todo.html：畫面。
    /// 視窗關著也照樣提醒（計時器跟著程式跑，不跟著視窗）。
    /// 同一個視窗的第二個分頁「倒數計時」（使用者 2026-12-09）：滾輪調時間、開始／暫停／重設，時間到由那隻說。只記在記憶體裡（關掉程式就沒了）。
    /// </summary>
    static class Todo
    {
        static string File => Path.Combine(Store.Data, "todos.json");
        static readonly List<TodoItem> items = new List<TodoItem>();
        static Pet pet;
        static CoreWebView2Environment env;
        static ToolWindow window;
        static DispatcherTimer tick;
        static string owner;   // 打開視窗的那隻（視窗配色、新增時預設由她提醒）
        public static bool Open => window != null;
        static readonly TimeSpan Late = TimeSpan.FromMinutes(10);   // 晚了這麼久才提醒（程式剛開、電腦剛醒）就說「剛才」

        /// <summary>程式啟動時叫一次：讀存檔、開始計時（關著時錯過的，第一次看時補提醒）</summary>
        public static void Start(Pet owner)
        {
            pet = owner;
            Load();
            if (tick != null) return;
            tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            tick.Tick += (_, __) => Check();
            tick.Start();   // 第一次在 20 秒後：桌寵都站好了再補提醒
        }

        public static void Show(Pet p, CoreWebView2Environment environment, string by)
        {
            pet = p; env = environment; owner = by;
            if (window == null)
            {
                window = new ToolWindow(env, "todo", "todo.html", "DeskPet-Lite 待辦", 400, 560, 300, Handle, onReady: Push);
                window.Closed += () => window = null;
                window.Topmost = true;
            }
            else Push();
            window.Show();
            pet.RaisePets();
        }

        public static void Close() => window?.Close();

        static void Check()
        {
            var now = DateTime.Now;
            var was = items.ToDictionary(i => i, i => i.At);
            var due = TodoRule.Due(items, now);
            var pruned = TodoRule.Prune(items, now);
            if (due.Count == 0 && !pruned) return;
            Save(); Push();
            // 同一隻要提醒好幾件：一句話說完（「A、B」），不連珠炮
            foreach (var g in due.GroupBy(i => i.Who ?? ""))
            {
                var late = g.All(i => now - TodoRule.Local(was[i]) > Late);
                pet?.TodoDue(g.Key == "" ? null : g.Key, string.Join("、", g.Select(i => i.Text)), late);
            }
        }

        static void Handle(Dictionary<string, object> m)
        {
            string S(string k) => m.TryGetValue(k, out var v) ? v as string : null;
            var item = items.FirstOrDefault(i => i.Id == S("id"));
            switch (S("cmd"))
            {
                case "get": Push(); return;
                case "add":
                    var text = (S("text") ?? "").Trim();
                    if (text.Length == 0) return;
                    if (text.Length > 200) text = text.Substring(0, 200);
                    var repeat = TodoRule.Repeats.Contains(S("repeat")) ? S("repeat") : "none";
                    long at = 0;
                    if (m.TryGetValue("at", out var a) && a != null) try { at = Convert.ToInt64(a); } catch { }
                    if (at > 0) at = TodoRule.Ms(TodoRule.First(TodoRule.Local(at), repeat));
                    if (at == 0) repeat = "none";   // 不提醒的就不談重複
                    items.Add(new TodoItem { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Text = text, Who = S("who") ?? owner, Repeat = repeat, At = at });
                    break;
                case "done": if (item == null) return; TodoRule.Complete(item, DateTime.Now); break;
                case "undo": if (item == null) return; item.Done = false; item.DoneAt = 0; break;
                case "del": if (item == null) return; items.Remove(item); break;
                case "clearDone": items.RemoveAll(i => i.Done); break;
                // ---- 倒數計時 ----
                case "timerStart":
                    long ms = 0;
                    if (m.TryGetValue("ms", out var tm) && tm != null) try { ms = Convert.ToInt64(tm); } catch { }
                    if (ms <= 0) ms = timerLeft;   // 沒給 = 從暫停的地方繼續
                    if (ms <= 0) return;
                    ms = Math.Min(ms, 24L * 3600 * 1000);
                    if (timerLeft <= 0 || m.ContainsKey("ms")) { timerTotal = ms; timerLabel = (S("label") ?? "").Trim(); timerWho = S("who") ?? owner; }
                    timerEnd = DateTimeOffset.Now.ToUnixTimeMilliseconds() + ms; timerLeft = ms;
                    ArmTimer(ms);
                    Push(); return;
                case "timerPause":
                    if (timerEnd == 0) return;
                    timerLeft = Math.Max(1, timerEnd - DateTimeOffset.Now.ToUnixTimeMilliseconds()); timerEnd = 0; timerTick?.Stop();
                    Push(); return;
                case "timerReset": timerEnd = 0; timerLeft = 0; timerTick?.Stop(); Push(); return;
                default: return;
            }
            Save(); Push();
        }

        static void Push()
        {
            if (window == null || pet == null) return;
            var chars = pet.CharacterList().Select(c => Who(c.id, c.name)).ToList();
            var state = new Dictionary<string, object>
            {
                ["owner"] = Who(owner, pet.CharacterName(owner)),
                ["chars"] = chars,
                ["items"] = items.Select(Json).ToList(),
                ["timer"] = new Dictionary<string, object> { ["end"] = timerEnd, ["left"] = timerLeft, ["total"] = timerTotal, ["label"] = timerLabel ?? "", ["who"] = timerWho },
            };
            window.Run($"setState({Store.Json.Serialize(state)})");
        }

        /// <summary>一條待辦存檔／交給頁面時的樣子（兩邊一樣）</summary>
        static Dictionary<string, object> Json(TodoItem i) => new Dictionary<string, object>
        {
            ["id"] = i.Id, ["text"] = i.Text, ["who"] = i.Who, ["repeat"] = i.Repeat, ["at"] = i.At,
            ["fired"] = i.Fired, ["done"] = i.Done, ["doneAt"] = i.DoneAt,
        };

        static Dictionary<string, object> Who(string id, string name) => new Dictionary<string, object>
        {
            ["id"] = id, ["name"] = name, ["accent"] = UiTheme.AccentOf(id) ?? "#e8763a",
            ["avatar"] = $"https://{Store.DataHost}/characters/{Uri.EscapeDataString(id ?? "")}/avatar.webp",
        };

        // ---- 倒數計時：end ≠ 0 = 正在跑；end = 0、left > 0 = 暫停中；都 0 = 沒在計時 ----
        static long timerEnd, timerLeft, timerTotal;
        static string timerLabel, timerWho;
        static DispatcherTimer timerTick;
        static void ArmTimer(long ms)
        {
            if (timerTick == null)
            {
                timerTick = new DispatcherTimer();
                timerTick.Tick += (_, __) =>
                {
                    var left = timerEnd - DateTimeOffset.Now.ToUnixTimeMilliseconds();
                    if (timerEnd == 0) { timerTick.Stop(); return; }
                    if (left > 50) { timerTick.Interval = TimeSpan.FromMilliseconds(left); return; }   // 電腦睡過、計時器早醒：再等
                    timerTick.Stop(); timerEnd = 0; timerLeft = 0;
                    pet?.TimerDue(timerWho, timerLabel);
                    window?.Run("timerDone()");
                    Push();
                };
            }
            timerTick.Stop();
            timerTick.Interval = TimeSpan.FromMilliseconds(Math.Max(1, ms));
            timerTick.Start();
        }

        static void Load()
        {
            items.Clear();
            var d = Store.ReadJson(File);
            if (!(d != null && d.TryGetValue("items", out var v) && v is object[] arr)) return;
            foreach (var o in arr.OfType<Dictionary<string, object>>())
            {
                string S(string k) => o.TryGetValue(k, out var x) ? x as string : null;
                long L(string k) { try { return o.TryGetValue(k, out var x) && x != null ? Convert.ToInt64(x) : 0; } catch { return 0; } }
                bool B(string k) => o.TryGetValue(k, out var x) && x is bool b && b;
                if (string.IsNullOrEmpty(S("id")) || string.IsNullOrEmpty(S("text"))) continue;
                items.Add(new TodoItem { Id = S("id"), Text = S("text"), Who = S("who"), Repeat = TodoRule.Repeats.Contains(S("repeat")) ? S("repeat") : "none",
                                         At = L("at"), Fired = B("fired"), Done = B("done"), DoneAt = L("doneAt") });
            }
        }

        static void Save()
        {
            var data = new Dictionary<string, object>
            {
                ["items"] = items.Select(Json).ToList(),
            };
            try { Store.WriteJson(File, data); } catch (Exception e) { Store.Log("存待辦失敗: " + e.Message); }
        }
    }
}
