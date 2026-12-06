namespace CrossPet
{
    /// <summary>主桌寵頁面讓某隻額外的桌寵做的事（companionCall 的 fn）：額度慶祝（celebrate）、每對臺詞裡她那句（chat）、
    /// 集合時答到（answerRoll）、送禮那一幕（miniGift）；別的不認。
    /// 要和頁面（app/web/index.html 裡 toShell({ companionCall: … }) 的那幾處，送禮在 playGift）、macOS（App+Companions.swift 的 companionCall）對齊：頁面新加一種，這裡和 macOS 都要加</summary>
    static class CompanionCallRule
    {
        static readonly string[] Fns = { "celebrate", "chat", "answerRoll", "miniGift" };

        public static bool Allows(string fn) => fn != null && System.Array.IndexOf(Fns, fn) >= 0;
    }
}
