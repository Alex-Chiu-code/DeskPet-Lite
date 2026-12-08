namespace CrossPet
{
    /// <summary>待辦（Todo.cs）和桌寵之間：誰打開視窗、到點了誰來說</summary>
    sealed partial class Pet
    {
        /// <summary>右鍵「工具 ▸ 待辦…」：點的那隻打開（托盤：最近互動的那隻）</summary>
        void OpenTodo(Companion who)
        {
            var by = who?.Character ?? FocusCharacter;
            if (by != null) Todo.Show(this, env, by);
        }

        /// <summary>
        /// 到點了：託付的那隻在畫面上就她說；不在就最近互動的那隻代說（「Gemini 要我提醒你……」）；
        /// 大家都藏著（全螢幕遊戲、快捷鍵藏起來）→ 系統匣跳一則通知，不把她叫出來打擾你。late：程式關著時錯過、現在才補說
        /// </summary>
        internal void TodoDue(string who, string text, bool late)
        {
            var by = PetOf(who) ?? (Concealed ? null : FocusPet);
            if (by == null)
            {
                try { tray?.ShowBalloonTip(10000, Lang.T("待辦"), (late ? Lang.T("剛才該：") : "") + text, System.Windows.Forms.ToolTipIcon.None); } catch { }
                return;
            }
            var asker = who != null && by.Character != who ? CharacterName(who) : null;
            by.Js($"remindTodo({Q(text)}, {Q(asker)}, {(late ? "true" : "false")})");
        }
    }
}
