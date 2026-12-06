using System;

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
    }
}
