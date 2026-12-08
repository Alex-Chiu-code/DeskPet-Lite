using System.Collections.Generic;
using System.Linq;

namespace CrossPet
{
    /// <summary>音樂台（Music.cs）和桌寵之間：誰當 DJ、DJ 報歌名、放音樂時大家跟著跳（活潑模式）或頭上冒 ♪（陪伴模式）</summary>
    sealed partial class Pet
    {
        internal string CharacterName(string id) => Characters().FirstOrDefault(c => c.id == id).name ?? id;
        internal IReadOnlyList<(string id, string name)> CharacterList() => Characters();

        /// <summary>畫面上演這個角色的那隻（同一個角色有好幾隻時挑最近互動的）；不在畫面上、大家藏著 = null</summary>
        internal Companion PetOf(string character)
        {
            if (character == null || Concealed) return null;
            var f = FocusPet;
            if (f != null && f.Character == character) return f;
            return companions.Values.FirstOrDefault(c => c.IsReady && c.Character == character);
        }

        /// <summary>右鍵「工具 ▸ 音樂台…」：點的那隻當 DJ（托盤：最近互動的那隻）</summary>
        void OpenMusic(Companion who)
        {
            var dj = who?.Character ?? FocusCharacter;
            if (dj == null) return;
            var changed = dj != Music.Dj || !Music.Open;
            Music.Show(this, env, dj);
            if (changed) DjPet(dj)?.Js("musicDjStart()");
        }

        /// <summary>畫面上當 DJ 的那隻；不在畫面上、大家藏著 = null（音樂照放，只是沒人報歌名）</summary>
        Companion DjPet(string dj) => PetOf(dj);

        internal void MusicPlaying(bool on) => CompanionsJs(MusicJs);
        internal void MusicSong(string dj, string title) => DjPet(dj)?.Js($"musicSong({Q(title)})");

        /// <summary>新叫出來的也要知道正在放音樂（併進 CompanionLookJs）</summary>
        string MusicJs => $"setMusic({(Music.Playing ? "true" : "false")})";
    }
}
