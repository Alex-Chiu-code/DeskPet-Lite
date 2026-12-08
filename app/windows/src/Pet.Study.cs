using System;
using System.Linq;
using System.Windows.Threading;

namespace CrossPet
{
    /// <summary>
    /// 陪讀（DeskPet-Lite，lite-modes-design.md 的 C、F）：右鍵「玩 ▸ 陪讀 25／50 分鐘」，兩種模式都有。
    /// 外殼記結束時間、通知每一隻（setStudy）；網頁那邊閒著的樣子換成讀書／思考、不走動、不睡、名牌顯示剩幾分鐘。
    /// 時間到大家歡呼，一隻提醒你休息 5 分鐘；5 分鐘後問要不要再來一輪。不給 Token（使用者決定），次數記在統計 study。
    /// 不存檔：關掉程式就結束。
    /// </summary>
    sealed partial class Pet
    {
        static readonly Random studyRnd = new Random();
        DateTime studyUntil = DateTime.MinValue;
        int studyMinutes;
        DispatcherTimer studyTimer, breakTimer;

        internal bool Studying => DateTime.UtcNow < studyUntil;
        internal int StudyLeft => Studying ? (int)Math.Ceiling((studyUntil - DateTime.UtcNow).TotalMinutes) : 0;
        static double EpochMs(DateTime t) => (t - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        /// <summary>剛叫出來的同伴、頁面重載：照現在的陪讀狀態對一次（不打招呼）</summary>
        internal string StudyJs => Studying ? $"setStudy({Pet.Num(Math.Round(EpochMs(studyUntil)))}, null)" : "setStudy(0, null)";

        void StartStudy(int minutes)
        {
            studyMinutes = minutes;
            studyUntil = DateTime.UtcNow.AddMinutes(minutes);
            breakTimer?.Stop();
            if (studyTimer == null)
            {
                studyTimer = new DispatcherTimer(DispatcherPriority.Background);
                studyTimer.Tick += (_, __) => { studyTimer.Stop(); EndStudy(true); };
            }
            studyTimer.Interval = TimeSpan.FromMinutes(minutes);
            studyTimer.Stop(); studyTimer.Start();
            BroadcastStudy("start");
        }

        void EndStudy(bool finished)
        {
            if (studyUntil == DateTime.MinValue) return;
            studyUntil = DateTime.MinValue;
            studyTimer?.Stop();
            BroadcastStudy(finished ? "done" : "stop");
            if (!finished) return;
            Wallet.Count("study");
            if (breakTimer == null)
            {
                breakTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(5) };
                breakTimer.Tick += (_, __) => { breakTimer.Stop(); if (!Studying) Js("studyBreakOver()"); };
            }
            breakTimer.Stop(); breakTimer.Start();
        }

        /// <summary>告訴每一隻；開始、結束時隨機一隻說話（主桌寵在家就挑同伴）</summary>
        void BroadcastStudy(string ev)
        {
            var until = Studying ? Pet.Num(Math.Round(EpochMs(studyUntil))) : "0";
            var all = AllCompanions.ToList();
            var speakers = (mainAway ? 0 : 1) + all.Count;
            var who = speakers > 0 ? studyRnd.Next(speakers) : -1;
            var i = mainAway ? 0 : 1;
            if (!mainAway) Js($"setStudy({until}, {Q(ev)}, {(who == 0 ? "true" : "false")}, {studyMinutes})");
            foreach (var c in all) { c.Js($"setStudy({until}, {Q(ev)}, {(who == i ? "true" : "false")}, {studyMinutes})"); i++; }
        }
    }
}
