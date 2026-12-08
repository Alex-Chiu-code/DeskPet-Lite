namespace CrossPet
{
    /// <summary>
    /// 誰在挪她的視窗、她現在有沒有空（架構整理，使用者 2026-12-08）。
    /// 以前每個系統各自挪視窗、各自判斷「有空」，條件不一樣，兩邊同時挪就會抖（例如被撞時器材也在帶她）。現在：
    /// - 同一時間只有一個在帶她：丟出去（Toss）、器材（Play）、走路（Wander）、賽跑（RaceTrack）。新的接手用 Take，舊的自動放手
    /// - 站在視窗頂、陽台上（Platforms）是「黏著」不是在帶：可以邊站邊走；別的接手時離開
    /// - 有沒有空一律問 Free
    /// </summary>
    static class Motion
    {
        public enum By { None, Toss, Play, Walk, Race, Line, Tag }   // Line：排排站（Lineup.cs）；Tag：鬼抓人（TagGame.cs）

        /// <summary>現在是誰在帶她</summary>
        public static By Of(ITossBody b) =>
            RaceTrack.Runs(b) ? By.Race : Lineup.IsMoving(b) ? By.Line : TagGame.Plays(b) ? By.Tag : Toss.IsMoving(b) ? By.Toss : Play.IsPlaying(b) ? By.Play : Wander.IsWalking(b) ? By.Walk : By.None;

        /// <summary>排排站、鬼抓人這種照劇本直接挪視窗的：重力、拉回地面、站到視窗上都先別管她</summary>
        public static bool Scripted(ITossBody b) => Lineup.IsMoving(b) || TagGame.Plays(b);

        /// <summary>有空：在場、沒人在帶她、沒在玩小遊戲或賽跑、右鍵選單沒開著。ridingOk：站在視窗頂、陽台上也算有空</summary>
        public static bool Free(ITossBody b, bool ridingOk = false) =>
            b.TossReady && Of(b) == By.None && !Games.Busy(b) && !Wander.IsHeld(b) && (ridingOk || !Platforms.IsRiding(b));

        /// <summary>換 by 來帶她：其他在帶的先放手（賽跑不放，只有 RaceTrack 自己會結束）。by = None：全部放手（被抓起來）。
        /// 除了走路（可以在視窗頂上走），接手時都離開站著的視窗頂、陽台。why：器材被打斷時告訴網頁的原因</summary>
        public static void Take(ITossBody b, By by, string why = "cancel")
        {
            if (by != By.Line) Lineup.Cancel(b);
            if (by != By.Tag) TagGame.Cancel(b);
            if (by != By.Walk) Wander.Cancel(b);
            if (by != By.Play) Play.Cancel(b, why);
            if (by != By.Toss) Toss.Halt(b);
            if (by != By.Walk) Platforms.Leave(b);
        }
    }
}
