using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;

namespace CrossPet
{
    /// <summary>
    /// 卡頓記錄（使用者 2026-12-08：換衣服、叫夥伴、擺器材時，別隻在彈跳床上會停一下）：
    /// 器材、丟出去、賽跑的動作都是畫面執行緒每 15 毫秒挪一次視窗，畫面執行緒被別的事佔住，大家就一起停。
    /// 背景執行緒每 0.1 秒敲一下畫面執行緒，超過 150 毫秒沒回應就記進 windows.log，附上最近做了什麼（Mark）。
    /// 只是量，不改行為；背景執行緒大部分時間在睡，不吃資源。
    /// </summary>
    static class Hitch
    {
        const int Threshold = 100;   // 毫秒（診斷完改回 0.1 秒：只記明顯的；右鍵選單那 0.07 秒不記）
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static string note = "";
        static long noteAt = -10000;

        /// <summary>記一下現在在做什麼（卡住時一起寫進記錄）</summary>
        public static void Mark(string what) { note = what; noteAt = clock.ElapsedMilliseconds; }
        /// <summary>量一段在畫面執行緒上跑的程式：var t = Hitch.Now; …; Hitch.Took("做什麼", t)。超過 50 毫秒才記</summary>
        public static long Now => clock.ElapsedMilliseconds;
        public static void Took(string what, long since)
        {
            var ms = clock.ElapsedMilliseconds - since;
            if (ms >= 50) Store.Log($"  步驟：{what} 花了 {ms} 毫秒");
        }
        /// <summary>最近 3 秒內在做什麼（沒有回「不知道」）</summary>
        public static string Recent
        {
            get { var age = clock.ElapsedMilliseconds - noteAt; return age < 3000 ? $"{note}（{age / 1000.0:0.0} 秒前）" : "不知道"; }
        }
        /// <summary>器材動畫兩格之間隔太久（Play.Tick 量的；計時器排在普通工作後面，被塞住時這裡才量得到）</summary>
        public static void Gap(string what, double ms)
        {
            if (ms < Threshold) return;
            Store.Log($"{what}停了 {ms:0} 毫秒，最近在做：{Recent}");
        }
        /// <summary>頁面自己卡了（網頁的 longtask，index.html 的 watchLongTasks）</summary>
        public static void Page(string who, Dictionary<string, object> m)
        {
            var ms = m.TryGetValue("longTask", out var v) ? Convert.ToDouble(v) : 0;
            var what = m.TryGetValue("doing", out var d) ? d as string : "";
            Store.Log($"頁面卡了 {ms:0} 毫秒（{who}）{(string.IsNullOrEmpty(what) ? "" : "，最近在做：" + what)}");
        }

        static bool started;
        public static void Start(Dispatcher ui)
        {
            if (started) return;
            started = true;
            var t = new Thread(() =>
            {
                using (var done = new AutoResetEvent(false))
                    while (true)
                    {
                        var sent = clock.ElapsedMilliseconds;
                        ui.BeginInvoke(DispatcherPriority.Send, new Action(() => done.Set()));
                        done.WaitOne();
                        var ms = clock.ElapsedMilliseconds - sent;
                        if (ms >= Threshold)
                        {
                            var age = clock.ElapsedMilliseconds - noteAt;
                            var what = age < 3000 + ms ? $"{note}（{(sent - noteAt) / 1000.0:0.0} 秒前開始）" : "不知道";
                            ui.BeginInvoke(new Action(() => Store.Log($"畫面卡了 {ms} 毫秒，最近在做：{what}")));
                        }
                        Thread.Sleep(100);
                    }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Hitch" };
            t.Start();
        }
    }
}
