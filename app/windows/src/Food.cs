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
    /// 餵食（DeskPet-Lite，lite-modes-design.md 的 B-2、F）：右鍵「互動 ▸ 餵她吃點心 ▸」選一樣，固定 60 Token。
    /// - 活潑模式、她站在地上：點心從她頭上掉下來，落地後她走過去吃（走路在 Wander.cs 的 food）。
    ///   你也可以用滑鼠把點心拿起來，放到誰身上就是餵誰；丟出去會掉在地上，附近閒著的會去撿來吃。
    /// - 其他時候（陪伴模式、她在視窗上、沒重力飄著）：直接交給她吃。
    /// - 吃太飽（短時間吃太多）她會說吃不下，不扣 Token。DeepSeek 20 秒內吃第三份：大吃特吃（feast）。
    /// - 生氣、賭氣時餵她能消氣（網頁 eatFood）。不碰好感度、小本子；次數記在錢包的統計（成就用）。
    /// 圖示：web/food/（AIC 的圖示，見那裡的 LICENSE.md）。點心不存檔，90 秒沒人吃就收掉。
    /// </summary>
    static class Foods
    {
        public sealed class Kind { public string Id, Name; public bool Drink; }
        /// <summary>選單的順序</summary>
        public static readonly Kind[] Menu =
        {
            new Kind { Id = "onigiri", Name = "飯糰" }, new Kind { Id = "rice", Name = "白飯" }, new Kind { Id = "bento", Name = "便當" },
            new Kind { Id = "cake", Name = "蛋糕" }, new Kind { Id = "dango", Name = "糰子" }, new Kind { Id = "donut", Name = "甜甜圈" },
            new Kind { Id = "candy", Name = "糖果" }, new Kind { Id = "strawberry", Name = "草莓" }, new Kind { Id = "banana", Name = "香蕉" },
            new Kind { Id = "boba", Name = "珍珠奶茶", Drink = true }, new Kind { Id = "tea", Name = "熱茶", Drink = true },
        };
        public static Kind Of(string id) => Menu.FirstOrDefault(k => k.Id == id);
        public static string Dir => Path.Combine(Store.Install, "web", "food");
        public static string Url(Kind k) => Store.PageUrl("food/" + k.Id + ".png");

        static readonly Dictionary<string, Image> icons = new Dictionary<string, Image>();
        /// <summary>選單上的小圖（讀一次留著）；讀不到回 null</summary>
        public static Image Icon(string id)
        {
            if (icons.TryGetValue(id, out var i)) return i;
            try { using (var src = Image.FromFile(Path.Combine(Dir, id + ".png"))) i = new Bitmap(src, 32, 32); } catch { i = null; }
            return icons[id] = i;
        }

        const double Size = 40;            // 點心多大（DIP，人物 100% 時）
        const double Life = 90;            // 落地後幾秒沒人吃就收掉
        const int MaxItems = 10;           // 畫面上最多幾份（到了就不丟、不扣錢）
        const double BellyFull = 3;        // 肚子到這裡算飽
        const double BellyDigest = 120;    // 每幾秒消化掉一份
        const double FeastWindow = 20;     // DeepSeek：幾秒內吃第三份算大吃特吃
        const double ClaimSecs = 15;       // 掉給誰的，幾秒內只有她會來吃
        const double InviteGap = 4;        // 同一隻多久叫一次

        static readonly List<FoodWindow> items = new List<FoodWindow>();
        static readonly Dictionary<ITossBody, (double belly, double at)> bellies = new Dictionary<ITossBody, (double, double)>();
        static readonly Dictionary<ITossBody, List<double>> recent = new Dictionary<ITossBody, List<double>>();
        static readonly Dictionary<ITossBody, double> invited = new Dictionary<ITossBody, double>();
        static readonly Random rnd = new Random();
        static DispatcherTimer timer, inviteTimer;
        static double last;

        public static IEnumerable<FoodWindow> All => items.ToList();
        public static bool Any => items.Count > 0;

        static double Belly(ITossBody b)
        {
            if (!bellies.TryGetValue(b, out var v)) return 0;
            return Math.Max(0, v.belly - (Toss.Now - v.at) / BellyDigest);
        }
        public static bool IsFull(ITossBody b) => Belly(b) >= BellyFull - 1e-9;

        /// <summary>右鍵餵她：錢夠、沒吃飽就付 60，活潑模式站在地上時從頭上掉下來，不然直接吃</summary>
        public static void Give(ITossBody b, string id)
        {
            var k = Of(id);
            if (k == null || b == null || !b.TossReady || Wallet.S == null) return;
            if (IsFull(b)) { b.TossJs("foodFull()"); return; }
            var drop = Modes.IsLively && Toss.TryRead(b, out var m) && OnFloor(m, b.TossDpi);
            if (drop && items.Count(i => !i.Eaten) >= MaxItems) { b.TossJs("foodTooMany()"); return; }
            if (!Economy.Feed(Wallet.S)) { b.TossJs($"foodBroke({Pet.Num(Economy.FeedCost)}, {Pet.Q(Economy.Fmt(Math.Floor(Wallet.S.Tokens)))})"); return; }
            Wallet.Changed();
            if (!drop) { Eat(b, k, null); return; }
            Toss.TryRead(b, out var me);
            var dpi = b.TossDpi;
            var w = me.Right - me.Left;
            var cx = (me.Left + me.Right) / 2 + (rnd.Next(2) == 0 ? -1 : 1) * w * (0.45 + rnd.NextDouble() * 0.3);
            var f = Spawn(k, cx, me.Top - 60 * dpi, Forms.Screen.FromPoint(new Point((int)cx, (int)me.Bottom - 2)));
            if (f == null) { Eat(b, k, null); return; }
            f.ClaimedBy = b; f.ClaimUntil = Toss.Now + ClaimSecs;
            b.TossJs("foodComing()");
        }

        static bool OnFloor(TossPhysics.Mover m, double dpi) =>
            Math.Abs(m.Bottom - GearWindow.FloorY(Forms.Screen.FromPoint(new Point((int)((m.Left + m.Right) / 2), (int)m.Bottom - 2)))) < 14 * dpi;

        static FoodWindow Spawn(Kind k, double x, double y, Forms.Screen s, bool toss = true)
        {
            Image img;
            try { img = Image.FromFile(Path.Combine(Dir, k.Id + ".png")); } catch (Exception e) { Store.Log("點心的圖讀不到: " + e.Message); return null; }
            var dpi = Native.MonitorScale(s.Bounds);
            var f = new FoodWindow(k, img) { R = Size / 2 * Pet.Scale * dpi };
            var work = s.WorkingArea;
            f.X = Math.Max(work.Left + f.R + 2, Math.Min(work.Right - f.R - 2, x));
            f.Y = Math.Max(work.Top + f.R + 2, y);
            items.Add(f);
            f.Show();
            f.Render();
            f.Launch(toss ? (rnd.NextDouble() * 2 - 1) * 60 * dpi : 0, toss ? -120 * dpi : 0);
            Gears.Restack();
            if (inviteTimer == null)
            {
                inviteTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
                inviteTimer.Tick += (_, __) => Invite();
            }
            inviteTimer.Start();
            return f;
        }

        /// <summary>她吃掉了（item：地上那份；null = 直接交給她的）</summary>
        public static void Eat(ITossBody b, Kind k, FoodWindow item)
        {
            if (item != null) Remove(item);
            var now = Toss.Now;
            bellies[b] = (Belly(b) + 1, now);
            if (!recent.TryGetValue(b, out var r)) recent[b] = r = new List<double>();
            r.RemoveAll(t => now - t > FeastWindow);
            r.Add(now);
            var giver = item?.TreatBy;
            Wallet.Count(giver != null ? "treat" : "feed");
            var from = giver != null ? CharOf(giver) : null;
            b.TossJs($"eatFood({Pet.Q(k.Name)}, {Pet.Q(k.Drink ? "drink" : "food")}, {Pet.Q(Url(k))}, {(r.Count >= 3 && !k.Drink ? "true" : "false")}, {Pet.Q(from ?? "")})");
            if (giver != null && giver.TossReady) giver.TossJs("treatThanked()");
        }

        public static void Remove(FoodWindow f)
        {
            if (!items.Remove(f)) return;
            f.Eaten = true;
            Wander.FoodGone(f);
            f.Close(); f.Dispose();
            if (items.Count == 0) inviteTimer?.Stop();
        }

        public static void RemoveAll() { foreach (var f in items.ToList()) Remove(f); }

        /// <summary>切到陪伴模式、主桌寵回家：點心先收起來（不存檔）</summary>
        public static void HideAll() => RemoveAll();

        /// <summary>點心的右鍵：收起來</summary>
        public static void ShowMenu(FoodWindow f)
        {
            var menu = new Forms.ContextMenuStrip();
            var one = new Forms.ToolStripMenuItem($"收起{f.Kind.Name}");
            one.Click += (_, __) => Remove(f);
            menu.Items.Add(one);
            if (items.Count > 1) { var all = new Forms.ToolStripMenuItem("全部收起"); all.Click += (_, __) => RemoveAll(); menu.Items.Add(all); }
            MenuStyle.Apply(menu, UiTheme.For(Gears.MainCharacter));
            Lang.Apply(menu.Items);
            menu.Closed += (_, __) => menu.BeginInvoke(new Action(menu.Dispose));
            menu.Show(Forms.Cursor.Position);
        }

        /// <summary>放手時在誰身上：餵她（沒吃飽的話；吃飽了就照常掉下去）</summary>
        public static bool DroppedOn(FoodWindow f, Point c)
        {
            foreach (var b in Toss.Bodies)
            {
                if (!b.TossReady || !Toss.TryRead(b, out var m)) continue;
                var v = TossPhysics.VisibleBox(m);
                if (c.X < v.L || c.X > v.R || c.Y < v.T || c.Y > v.B) continue;
                if (IsFull(b)) { b.TossJs("foodFull()"); return false; }
                Eat(b, f.Kind, f);
                return true;
            }
            return false;
        }

        /// <summary>走過去吃：這隻要吃哪一份（掉給她的優先，不然同一層地面上最近、沒被別隻佔著的）。回傳 null = 沒有</summary>
        public static FoodWindow PickFor(ITossBody b, TossPhysics.Mover me)
        {
            if (IsFull(b)) return null;
            var now = Toss.Now;
            var mc = (me.Left + me.Right) / 2;
            FoodWindow best = null; var bd = double.MaxValue;
            foreach (var f in items)
            {
                if (f.Eaten || !f.Resting || Math.Abs(f.Y + f.R - me.Bottom) > 16 * b.TossDpi) continue;
                if (f.ClaimedBy != null && f.ClaimedBy != b && now < f.ClaimUntil) continue;
                if (Wander.FoodTaken(f, b)) continue;
                var d = Math.Abs(f.X - mc) - (f.ClaimedBy == b ? 1e6 : 0);
                if (d < bd) { bd = d; best = f; }
            }
            return best;
        }

        /// <summary>每 2 秒：地上有點心時叫閒著、沒吃飽、同一層的桌寵過去（掉給誰的先叫她）</summary>
        static void Invite()
        {
            if (items.Count == 0) { inviteTimer.Stop(); return; }
            var now = Toss.Now;
            foreach (var f in items.ToList())
                if (f.Resting && now - f.RestSince > Life && !Wander.FoodTaken(f, null)) Remove(f);
            if (!Modes.IsLively) return;
            foreach (var b in Toss.Bodies)
            {
                if (!b.TossReady || IsFull(b) || Play.IsPlaying(b) || Wander.IsWalking(b) || Toss.IsMoving(b)) continue;
                if (invited.TryGetValue(b, out var t) && now - t < InviteGap) continue;
                if (!Toss.TryRead(b, out var m) || PickFor(b, m) == null) continue;
                invited[b] = now;
                b.TossJs("foodInvite()");
            }
        }

        // ---------------- 請客（AIC）：活潑模式偶爾一隻帶點心走去送朋友，放在朋友旁邊，朋友走過來吃。不花 Token ----------------

        const double TreatMin = 360, TreatMax = 600;   // 隔多久一次（秒），隨機
        static DispatcherTimer treatTimer;
        static double nextTreat;
        static readonly Dictionary<ITossBody, (ITossBody taker, Kind kind, double until)> treats = new Dictionary<ITossBody, (ITossBody, Kind, double)>();
        /// <summary>各角色愛吃的（請客時六成帶對方愛吃的，不然帶自己愛吃的）</summary>
        static readonly Dictionary<string, string[]> Likes = new Dictionary<string, string[]>
        {
            ["claude"] = new[] { "tea", "cake", "strawberry" }, ["deepseek"] = new[] { "rice", "onigiri", "dango" },
            ["gemini"] = new[] { "banana", "strawberry", "dango" }, ["glm"] = new[] { "cake", "donut", "boba" },
            ["gpt"] = new[] { "strawberry", "cake", "tea" }, ["qwen"] = new[] { "boba", "dango", "donut" },
            ["kimi"] = new[] { "candy", "strawberry", "tea" }, ["grok"] = new[] { "donut", "boba", "cake" },
            ["doubao"] = new[] { "bento", "onigiri", "boba" },
        };

        public static string CharOf(ITossBody b) => b is Pet p ? p.CurrentCharacter : b is Companion c ? c.Character : null;
        static string BaseOf(ITossBody b) => (CharOf(b) ?? "").Replace("egg-", "").Split('-')[0];
        public static bool TreatsOn => !(Store.Settings.TryGetValue("treats", out var v) && v is bool on && !on);

        /// <summary>主桌寵起來時開一次（之後自己排）</summary>
        public static void StartTreats()
        {
            if (treatTimer != null) return;
            nextTreat = Toss.Now + TreatMin / 3 + rnd.NextDouble() * (TreatMax - TreatMin) / 3;   // 第一次早一點（2～3 分鐘），看得到
            treatTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) };
            treatTimer.Tick += (_, __) => TreatTick();
            treatTimer.Start();
        }

        static void TreatTick()
        {
            var now = Toss.Now;
            foreach (var g in treats.Keys.ToList()) if (now > treats[g].until) treats.Remove(g);
            if (now < nextTreat || !Modes.IsLively || !TreatsOn) return;
            var free = Toss.Bodies.Where(b => b.TossReady && !Play.IsPlaying(b) && !Wander.IsWalking(b) && !Toss.IsMoving(b)
                && Toss.TryRead(b, out var m) && OnFloor(m, b.TossDpi)).ToList();
            if (free.Count < 2) return;
            nextTreat = now + TreatMin + rnd.NextDouble() * (TreatMax - TreatMin);
            var giver = free[rnd.Next(free.Count)];
            Toss.TryRead(giver, out var gm);
            var floor = GearWindow.FloorY(Forms.Screen.FromPoint(new Point((int)((gm.Left + gm.Right) / 2), (int)gm.Bottom - 2)));
            var taker = free.Where(b => b != giver && !IsFull(b) && Toss.TryRead(b, out var tm) && Math.Abs(tm.Bottom - floor) < 14 * b.TossDpi)
                .OrderBy(b => { Toss.TryRead(b, out var tm); return Math.Abs((tm.Left + tm.Right) / 2 - (gm.Left + gm.Right) / 2); }).FirstOrDefault();
            if (taker == null) return;
            var pool = rnd.NextDouble() < 0.6 && Likes.TryGetValue(BaseOf(taker), out var tl) ? tl : Likes.TryGetValue(BaseOf(giver), out var gl) ? gl : null;
            var kind = pool != null ? Of(pool[rnd.Next(pool.Length)]) : Menu[rnd.Next(Menu.Length)];
            treats[giver] = (taker, kind, now + 30);
            giver.TossJs($"treatGo({Pet.Q(kind.Name)}, {Pet.Q(Url(kind))})");   // 她閒著就發 wander:'treat' 回來
        }

        /// <summary>Wander 的 treat：她要送給誰、送什麼（沒有就 null）</summary>
        public static (ITossBody taker, Kind kind)? TreatFor(ITossBody giver)
        {
            if (!treats.TryGetValue(giver, out var t) || !t.taker.TossReady) return null;
            return (t.taker, t.kind);
        }

        /// <summary>走到朋友旁邊了：點心放在兩隻中間的地上（只給她），叫她來吃</summary>
        public static void TreatArrived(ITossBody giver)
        {
            if (!treats.TryGetValue(giver, out var t)) return;
            treats.Remove(giver);
            if (!t.taker.TossReady || !Toss.TryRead(giver, out var gm) || !Toss.TryRead(t.taker, out var tm) || IsFull(t.taker)) { giver.TossJs("treatMissed()"); return; }
            var x = ((gm.Left + gm.Right) / 2 + (tm.Left + tm.Right) / 2) / 2;
            var f = Spawn(t.kind, x, gm.Top + (gm.Bottom - gm.Top) * 0.5, Forms.Screen.FromPoint(new Point((int)x, (int)gm.Bottom - 2)), false);
            if (f == null) return;
            f.ClaimedBy = t.taker; f.ClaimUntil = Toss.Now + ClaimSecs; f.TreatBy = giver;
            invited.Remove(t.taker);
            giver.TossJs("treatGive()");
        }

        // ---------------- 掉落（很簡單的重力：落在那塊螢幕的地面，彈一下就停） ----------------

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
            foreach (var f in items.ToList()) if (f.Step(dt)) any = true;
            if (!any) timer.Stop();
        }
    }

    sealed class FoodWindow : Forms.Form
    {
        public readonly Foods.Kind Kind;
        readonly Image source;
        Bitmap scaled; int scaledD;
        public double X, Y, Vx, Vy, R;
        public bool Moving { get; private set; }
        public bool Dragging { get; private set; }
        public bool Resting => !Moving && !Dragging && !Eaten;
        public bool Eaten;
        public double RestSince;
        public ITossBody ClaimedBy; public double ClaimUntil;
        public ITossBody TreatBy;   // 請客：誰送的
        readonly List<(double t, double x, double y)> trail = new List<(double, double, double)>();
        double grabDx, grabDy;

        public FoodWindow(Foods.Kind kind, Image img)
        {
            Kind = kind; source = img;
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = Forms.FormStartPosition.Manual;
            TopMost = true;
            Text = kind.Name;
            MouseDown += (_, e) =>
            {
                if (e.Button != Forms.MouseButtons.Left) return;
                Wander.FoodGone(this);   // 有桌寵正走過來：她不吃了
                Moving = false; Dragging = true; Capture = true;
                var c = Forms.Cursor.Position;
                grabDx = c.X - X; grabDy = c.Y - Y;
                trail.Clear(); trail.Add((Toss.Now, c.X, c.Y));
            };
            MouseMove += (_, __) =>
            {
                if (!Dragging) return;
                var c = Forms.Cursor.Position;
                var now = Toss.Now;
                trail.Add((now, c.X, c.Y));
                if (trail.Count > 64) trail.RemoveAll(p => now - p.t > TossPhysics.SampleWindow * 2);
                X = c.X - grabDx; Y = c.Y - grabDy;
                Render();
            };
            MouseUp += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Right) { Foods.ShowMenu(this); return; }
                if (!Dragging) return;
                Dragging = false; Capture = false;
                ClaimedBy = null;
                if (Foods.DroppedOn(this, Forms.Cursor.Position)) return;
                var dpi = Native.MonitorScale(new Rectangle((int)X, (int)Y, 1, 1));
                var (vx, vy) = TossPhysics.ReleaseVelocity(trail, Toss.Now, TossPhysics.MaxSpeed * dpi);
                Launch(vx, vy);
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

        public void Launch(double vx, double vy) { Vx = vx; Vy = vy; Moving = true; Foods.Wake(); }

        /// <summary>掉一步；回傳 true = 還在動</summary>
        public bool Step(double dt)
        {
            if (!Moving || Eaten) return false;
            var s = Forms.Screen.FromPoint(new Point((int)X, (int)Math.Min(Y, int.MaxValue / 2)));
            var dpi = Native.MonitorScale(s.Bounds);
            var work = s.WorkingArea;
            var floor = GearWindow.FloorY(s);
            Vy += TossPhysics.Gravity * dpi * dt;
            X += Vx * dt; Y += Vy * dt;
            if (X - R < work.Left) { X = work.Left + R; Vx = Math.Abs(Vx) * 0.4; }
            if (X + R > work.Right) { X = work.Right - R; Vx = -Math.Abs(Vx) * 0.4; }
            if (Y + R >= floor)
            {
                Y = floor - R;
                Vx *= 0.6;
                Vy = Vy > 120 * dpi ? -Vy * 0.25 : 0;   // 彈一下就停
                if (Vy == 0) { Vx = 0; Moving = false; RestSince = Toss.Now; }
            }
            Render();
            return Moving;
        }

        public void Render()
        {
            var d = Math.Max(4, (int)Math.Ceiling(R * 2));
            if (scaled == null || scaledD != d)
            {
                scaled?.Dispose();
                scaled = new Bitmap(d, d, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, d, d));
                }
                scaledD = d;
            }
            if (IsHandleCreated) Layered.Update(this, scaled, (int)Math.Round(X - d / 2.0), (int)Math.Round(Y - d / 2.0));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { scaled?.Dispose(); source?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
