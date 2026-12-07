using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
        public double[] P(string key) => Points.TryGetValue(key, out var v) ? v : null;
    }

    sealed class GearWindow : Forms.Form
    {
        public readonly GearSpec Spec;
        readonly Image source;
        Bitmap scaled; int scaledW, scaledH;
        double squash;                                   // 彈跳床被踩下去多少（0～1）
        int dragOffset = int.MinValue;
        // 現在的位置和大小（實體像素）。圖是用 UpdateLayeredWindow 直接貼的，Form 的 Left／Top／Width 不會跟著更新，一律看這幾個
        public int XL { get; private set; }
        public int YT { get; private set; }
        public int PW { get; private set; }
        public int PH { get; private set; }
        public int XR => XL + PW;
        public int YB => YT + PH;

        public GearWindow(GearSpec spec, Image img)
        {
            Spec = spec; source = img;
            FormBorderStyle = Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = Forms.FormStartPosition.Manual;
            TopMost = true;
            Text = spec.Name;
            MouseDown += (_, e) => { if (e.Button == Forms.MouseButtons.Left) { dragOffset = Forms.Cursor.Position.X - XL; Capture = true; Play.CancelOn(this); } };
            MouseMove += (_, __) => { if (dragOffset != int.MinValue) PlaceAt(Forms.Cursor.Position.X - dragOffset, Forms.Screen.FromPoint(Forms.Cursor.Position)); };
            MouseUp += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left && dragOffset != int.MinValue) { dragOffset = int.MinValue; Capture = false; Gears.Save(this); }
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

        /// <summary>腳踩的點換成螢幕上的實體像素（squash：彈跳床壓下去時床面跟著低一點）</summary>
        public (double x, double y) At(double[] p) => (XL + p[0] * PW, YT + p[1] * PH + (Spec.Id == "trampoline" ? squash * PH * 0.12 : 0));

        void Render(int x, int y, int w, int h)
        {
            if (w <= 0 || h <= 0) return;
            XL = x; YT = y; PW = w; PH = h;
            if (scaled == null || scaledW != w || scaledH != h)
            {
                scaled?.Dispose();
                scaled = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                scaledW = w; scaledH = h;
            }
            using (var g = Graphics.FromImage(scaled))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var sh = (int)Math.Round(h * (1 - squash * 0.12));   // 壓扁：底不動，往下壓
                g.DrawImage(source, new Rectangle(0, h - sh, w, sh));
            }
            Layered.Update(this, scaled, x, y);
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
            if (placed.TryGetValue(id, out var g)) { Play.CancelOn(g); placed.Remove(id); g.Close(); g.Dispose(); }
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
            Saved()[g.Spec.Id] = new Dictionary<string, object> { ["x"] = g.XL, ["b"] = g.YB };
            Store.SaveSettings();
        }

        /// <summary>對一遍：活潑模式、主桌寵沒藏起來時把記著的都擺出來，不然都藏起來。模式、隱藏、人物大小變了時調</summary>
        public static void Sync()
        {
            if (pet == null) return;
            Load();
            var want = Modes.IsLively && !pet.Concealed;
            if (!want)
            {
                if (shown) foreach (var g in placed.Values) { Play.CancelOn(g); g.Hide(); }
                shown = false;
                return;
            }
            foreach (var kv in Saved().ToList())
            {
                if (!specs.TryGetValue(kv.Key, out var spec)) continue;
                if (!placed.TryGetValue(kv.Key, out var g))
                {
                    Image img;
                    try { img = Image.FromFile(Path.Combine(Dir, spec.Image)); } catch (Exception e) { Store.Log("器材圖讀不到: " + e.Message); continue; }
                    g = new GearWindow(spec, img);
                    placed[kv.Key] = g;
                }
                var d = kv.Value as Dictionary<string, object>;
                int x = d != null && d.TryGetValue("x", out var xv) ? Convert.ToInt32(xv) : 0;
                int b = d != null && d.TryGetValue("b", out var bv) ? Convert.ToInt32(bv) : 0;
                var s = Forms.Screen.AllScreens.FirstOrDefault(sc => sc.Bounds.Contains(x + 10, b - 2)) ?? Forms.Screen.FromHandle(pet.Handle);
                if (!g.Visible) { g.Show(); }
                if (!(Play.IsBusy(g))) g.PlaceAt(x, s);
            }
            shown = true;
            Restack();
        }

        /// <summary>器材放在最下面那隻桌寵的正下面：桌寵一定站在器材前面，層級（置頂／普通）也跟著桌寵。主桌寵對層級時（每 0.3 秒）一起調</summary>
        public static void Restack()
        {
            if (!shown || placed.Count == 0) return;
            var pets = new HashSet<IntPtr>(Toss.Bodies.Where(b => b.TossHandle != IntPtr.Zero).Select(b => b.TossHandle));
            var low = Native.Lowest(pets);
            if (low == IntPtr.Zero) return;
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
            menu.Items.Add(one); menu.Items.Add(all);
            Lang.Apply(menu.Items);
            menu.Closed += (_, __) => menu.BeginInvoke(new Action(menu.Dispose));
            menu.Show(Forms.Cursor.Position);
        }

        /// <summary>主桌寵的角色 id（給成就事件用；同伴用她自己的 Character）</summary>
        public static string CharacterOf(ITossBody b) => b is Companion c ? c.Character : pet?.CurrentCharacter;
        /// <summary>玩完了：告訴主桌寵頁面（成就預留：頁面發 deskpet-gear 事件，現在沒有東西接）</summary>
        public static void Played(string gear, ITossBody b, bool? scored = null)
        {
            var who = CharacterOf(b);
            pet?.Js($"gearPlayed({{gear:{Pet.Q(gear)},character:{Pet.Q(who ?? "")},scored:{(scored == null ? "null" : scored.Value ? "true" : "false")}}})");
        }
    }
}
