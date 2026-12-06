using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossPet
{
    /// <summary>多桌寵：額外那幾只第一次出現放在哪。純計算（tests/windows/LogicTests 測），物理像素、y 向下。
    /// 規則和 macOS 的 App.companionSlots 一樣（那邊 y 向上，測試 tests/companion_place_probe.sh）：
    /// 先排主桌寵左邊（由近到遠），左邊放不下放右邊，再放不下往上一排（上面的排裡主桌寵正上方先放），還不夠往下一排；
    /// 每個格子都整個在 visible 裡、兩兩不重疊、不壓著主桌寵。
    /// 整窗口排不下（比如筆記本屏幕只放得下一排）：上下兩排改成壓著下面那排頂上的氣泡空白排，人物照樣不重疊；
    /// 主桌寵在屏幕中間、和她對齊排不下第二排時，改從屏幕底邊（再不行頂邊）開始排；
    /// 還不夠，左右相鄰的再壓著兩邊的透明邊排（11-03：筆記本上主桌寵在中間時左邊放兩列差一點，第 5、6 只疊到了前面那隻上），再不夠才疊著放。
    /// 格子不夠（屏幕太小）時剩下的錯開疊在已有的格子上，照樣夾在 visible 裡。
    /// 自己定義 Rect / Size：LogicTests 跑在 macOS 的 .NET 8 上，沒有 WPF 的 System.Windows.Rect</summary>
    static class CompanionPlace
    {
        public struct Rect
        {
            public double X, Y, W, H;
            public Rect(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
            public double Right => X + W;
            public double Bottom => Y + H;
            /// <summary>兩塊有沒有重疊；inset：這塊先往裡縮多少再判斷（貼著邊不算重疊）</summary>
            public bool Intersects(Rect o, double inset = 0) =>
                X + inset < o.Right && o.X < Right - inset && Y + inset < o.Bottom && o.Y < Bottom - inset;
        }
        public struct Size
        {
            public double W, H;
            public Size(double w, double h) { W = w; H = h; }
        }

        /// <summary>窗口最上面這一截是給氣泡留的空白（畫布 362 裡的 59；字放大時這一截佔得只會更多），人物不在裡面</summary>
        public const double BubbleShare = 59.0 / 362.0;
        /// <summary>窗口去掉頂上氣泡那截：人物和名牌、額度所在的部分（y 向下，去掉的是上邊）</summary>
        public static Rect Body(Rect r, double? tuck = null)
        {
            var t = tuck ?? r.H * BubbleShare;
            return new Rect(r.X, r.Y + t, r.W, r.H - t);
        }
        /// <summary>窗口左右兩邊各有一截透明邊（畫布比人物、名牌、額度條都寬）：排不下時左右相鄰的窗口可以壓著這截排。
        /// 量過（11-03）：人物左右各空 15%–19%，最寬的 Grok（斧頭）一邊只空 4.5%；兩隻相對的兩邊加起來都夠 13%</summary>
        public const double SideShare = 0.065;
        /// <summary>比重疊用的部分：去掉氣泡空白、再去掉左右兩截透明邊</summary>
        public static Rect Core(Rect r)
        {
            var b = Body(r); var d = r.W * SideShare;
            return new Rect(b.X + d, b.Y, b.W - 2 * d, b.H);
        }

        /// <summary>還空著的格子（互相之間也不重疊，後面一隻一隻放進去不會疊）</summary>
        public static List<Rect> FreeSlots(IEnumerable<Rect> slots, IEnumerable<Rect> taken)
        {
            var used = taken.ToList(); var o = new List<Rect>();
            foreach (var s in slots) if (!used.Any(t => Core(s).Intersects(Core(t), 1))) { o.Add(s); used.Add(s); }
            return o;
        }

        public static Rect[] Slots(Rect main, int count, Size size, Rect visible)
        {
            if (count <= 0 || size.W <= 0 || size.H <= 0) return new Rect[0];
            double w = size.W, h = size.H, vx = visible.X, vy = visible.Y, vr = visible.Right, vb = visible.Bottom;
            bool Fits(Rect r) => r.X >= vx - 0.01 && r.Right <= vr + 0.01 && r.Y >= vy - 0.01 && r.Bottom <= vb + 0.01;
            // 第一排和主桌寵底邊對齊（主桌寵藏出屏幕時夾回來）
            double top0 = Math.Min(Math.Max(main.Bottom - h, vy), Math.Max(vy, vb - h));
            // 每排的格子：同一排裡左右相鄰不重疊（右邊從主桌寵和格子裡較寬的那個之後開始）；
            // tuck：上下排可以壓著的那截（0 = 整窗口不重疊）。往上一排壓著第一排和主桌寵的氣泡空白，主桌寵正上方那格才不壓著她
            // side：左右相鄰壓著的那截（0 = 不壓）
            double side = 0;
            List<Rect> Row(double y, bool center)
            {
                var o = new List<Rect>();
                if (center) o.Add(new Rect(main.X, y, w, h));
                for (var x = main.X - w + side; x >= vx - 0.01; x -= w - side) o.Add(new Rect(x, y, w, h));
                for (var x = main.X + Math.Max(w, main.W) - side; x + w <= vr + 0.01; x += w - side) o.Add(new Rect(x, y, w, h));
                return o;
            }
            Rect Narrow(Rect r) => new Rect(r.X + side / 2, r.Y, r.W - side, r.H);
            List<Rect> Keep(List<Rect> c, double tuck)
            {
                var mainBody = Narrow(Body(main, tuck > 0 ? main.H * BubbleShare : 0));
                return c.Where(r => Fits(r) && !Narrow(Body(r, tuck)).Intersects(mainBody, 0.5)).ToList();
            }
            // 第一排和主桌寵底邊對齊，往上、往下各排幾排
            List<Rect> Layout(double tuck)
            {
                double mainTuck = tuck > 0 ? main.H * BubbleShare : 0, pitch = h - tuck;
                var c = Row(top0, false);
                for (var y = Math.Min(top0 + tuck, main.Y + mainTuck) - h; y >= vy - 0.01; y -= pitch) c.AddRange(Row(y, true));
                for (var y = top0 + pitch; y + h <= vb + 0.01; y += pitch) c.AddRange(Row(y, true));
                return Keep(c, tuck);
            }
            // 主桌寵在屏幕中間時，和她對齊往上、往下都差一點排不下第二排：改成從屏幕底邊（或頂邊）開始一排一排排，
            // 壓著主桌寵的格子去掉（11-02：以前這時後幾隻錯開疊在前幾隻上）
            List<Rect> Grid(double tuck, bool fromTop)
            {
                double pitch = h - tuck;
                var c = new List<Rect>();
                for (var y = fromTop ? vy : vb - h; y >= vy - 0.01 && y + h <= vb + 0.01; y += fromTop ? pitch : -pitch) c.AddRange(Row(y, true));
                return Keep(c, tuck);
            }
            var tight = h * BubbleShare;
            var cands = Layout(0);
            foreach (var s in new[] { 0, w * 2 * SideShare })
            {
                side = s;
                foreach (var next in new Func<List<Rect>>[] { () => Layout(0), () => Layout(tight), () => Grid(0, false), () => Grid(tight, false), () => Grid(0, true), () => Grid(tight, true) })
                {
                    if (cands.Count >= count) break;
                    var more = next();
                    if (more.Count > cands.Count) cands = more;
                }
            }
            var output = cands.Take(count).ToList();
            // 放不下了：在已有的格子上錯開一點疊著放（躲不開重疊），夾在可見區裡
            Rect Clamp(Rect r) => new Rect(Math.Min(Math.Max(r.X, vx), Math.Max(vx, vr - w)), Math.Min(Math.Max(r.Y, vy), Math.Max(vy, vb - h)), w, h);
            for (int i = 0; output.Count < count; i++)
            {
                var b = cands.Count == 0 ? new Rect(main.X - w, top0, w, h) : cands[i % cands.Count];
                var step = (i / Math.Max(cands.Count, 1) + 1) * 24.0;
                output.Add(Clamp(new Rect(b.X - step, b.Y - step, w, h)));
            }
            return output.ToArray();
        }

        /// <summary>把一塊夾進可見區（記下的位置所在的屏幕變小了、換了分辨率）</summary>
        public static Rect Clamp(Rect r, Rect visible) =>
            new Rect(Math.Min(Math.Max(r.X, visible.X), Math.Max(visible.X, visible.Right - r.W)),
                     Math.Min(Math.Max(r.Y, visible.Y), Math.Max(visible.Y, visible.Bottom - r.H)), r.W, r.H);
    }
}
