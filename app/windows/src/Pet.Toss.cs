using System;
using System.Linq;
using System.Threading.Tasks;

namespace CrossPet
{
    // ---------------- 丟出去（DeskPet-Lite）：主桌寵這一隻。物理和計時器在 Toss.cs ----------------
    sealed partial class Pet : ITossBody
    {
        IntPtr ITossBody.TossHandle => hwnd;
        double ITossBody.TossDpi => Host?.DpiScale ?? 1;
        bool ITossBody.TossReady => Host != null && hwnd != IntPtr.Zero && !concealed && !sessionLocked && dock == null;
        void ITossBody.TossJs(string code) => Js(code);
        void ITossBody.TossStopped() => SavePosition();
        void ITossBody.TossDock(string side) => SetDock(side);
        double[] tossInsets;
        double[] ITossBody.TossInsets => tossInsets;
        void ITossBody.TossMeasure() => _ = MeasureToss();

        /// <summary>問網頁看得見的人物在畫布哪裡（tossBox），換成離視窗四邊的比例</summary>
        async Task MeasureToss()
        {
            if (!ready) return;
            tossInsets = TossInsetsFrom(await Eval("tossBox()"), pageW, pageH) ?? tossInsets;
        }

        /// <summary>tossBox() 回的 JSON（[左, 上, 右, 下]，畫布座標）→ 離四邊的比例；看不懂就 null。陪伴角色（Companion.cs）共用</summary>
        internal static double[] TossInsetsFrom(string json, double w, double h)
        {
            try
            {
                if (string.IsNullOrEmpty(json) || json == "null" || w <= 0 || h <= 0) return null;
                if (!(Store.Json.DeserializeObject(Store.Json.Deserialize<string>(json)) is object[] a) || a.Length != 4) return null;
                var v = a.Select(Convert.ToDouble).ToArray();
                double Clamp01(double x) => Math.Max(0, Math.Min(0.45, x));
                return new[] { Clamp01(v[0] / w), Clamp01(v[1] / h), Clamp01((w - v[2]) / w), Clamp01((h - v[3]) / h) };
            }
            catch { return null; }
        }
    }
}
