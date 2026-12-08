using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossPet
{
    /// <summary>寵物賽跑怎麼跑（照 HD 的 race_plan；純函數，LogicTests 測）</summary>
    static class RacePlan
    {
        public const double Secs = 9.0;     // 平均速度跑完全程大約幾秒
        public const double Spread = 2.0;   // 第一名到最後一名最多差幾秒
        public const double Tau = 0.3;      // 換段時速度大約幾秒內變過去（不要突然加速、煞車）
        public const double Dt = 1 / 60.0;

        /// <summary>照每一段的速度倍率模擬一次（含起跑加速、平順換段），回傳每 Dt 秒的位置（0～1）和到終點的時間</summary>
        public static (List<double> curve, double t) Curve(double[] speeds)
        {
            var k = speeds.Length;
            var bas = 1 / Secs;
            var a = 1 - Math.Exp(-Dt / Tau);
            double d = 0, v = 0;
            var output = new List<double> { 0 };
            while (output.Count < 100000)
            {
                var target = speeds[Math.Min(k - 1, (int)(d * k))] * bas;
                v += (target - v) * a;
                var prev = d;
                d += v * Dt;
                output.Add(Math.Min(d, 1));
                if (d >= 1) return (output, (output.Count - 2 + (1 - prev) / (d - prev)) * Dt);
            }
            return (output, output.Count * Dt);
        }

        public static double Pos(List<double> curve, double warp, double t)
        {
            var x = t / warp / Dt;
            if (x <= 0) return 0;
            var i = (int)x;
            if (i >= curve.Count - 1) return 1;
            return curve[i] + (curve[i + 1] - curve[i]) * (x - i);
        }

        /// <summary>產生一場比賽：每隻每段的速度先抽好；第一名到最後一名差距壓在 2 秒內（名次不變）；
        /// 領先者沒換過兩次就整組重抽（這個條件對每隻都一樣，所以每隻贏的機率還是相同）。第 i 隻在 t 秒的位置＝Pos(curve_i, warp_i, t)</summary>
        public static (List<double>[] curves, double[] warps, double[] ends) Plan(int n, Random rng)
        {
            (List<double>[], double[], double[]) last = default;
            for (int attempt = 0; attempt < 80; attempt++)
            {
                var k = rng.Next(5, 8);
                var sims = Enumerable.Range(0, n).Select(_ => Curve(Enumerable.Range(0, k).Select(__ => 0.7 + rng.NextDouble() * 0.6).ToArray())).ToArray();
                var T = sims.Select(s => s.t).ToArray();
                double lo = T.Min(), hi = T.Max();
                var spread = Math.Min(hi - lo, Spread);
                var T2 = T.Select(t => lo + (t - lo) * (hi > lo ? spread / (hi - lo) : 0)).ToArray();
                var w = T2.Zip(T, (a, b) => a / b).ToArray();
                var c = sims.Select(s => s.curve).ToArray();
                last = (c, w, T2);
                int changes = 0, lead = -1;
                for (double t = 1; t < lo; t += 0.1)
                {
                    int best = 0; double bp = -1;
                    for (int i = 0; i < n; i++) { var p = Pos(c[i], w[i], t); if (p > bp) { bp = p; best = i; } }
                    if (lead >= 0 && best != lead) changes++;
                    lead = best;
                }
                if (changes >= 2 || n < 2) break;
            }
            return last;
        }
    }
}
