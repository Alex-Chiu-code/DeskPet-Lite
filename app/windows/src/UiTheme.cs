using System.Collections.Generic;
using System.IO;

namespace CrossPet
{
    /// <summary>
    /// 視窗配色（DeskPet-Lite UI 改版）：設置、換角色、Token 視窗和右鍵選單用目前角色的主題色（character.json 的 accent；
    /// 衣服沒寫就用本來那個角色的）。settings 的 uiTheme："character"（預設）／"classic"（原本的暖色）。
    /// 網頁那邊的換色在 web/theme.js。
    /// </summary>
    static class UiTheme
    {
        public static bool FollowCharacter => !(Store.Settings.TryGetValue("uiTheme", out var v) && v as string == "classic");
        public static string Code => FollowCharacter ? "character" : "classic";

        static readonly Dictionary<string, string> cache = new Dictionary<string, string>();

        /// <summary>角色（或衣服）的主題色，#rrggbb；沒有 = null</summary>
        public static string AccentOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (cache.TryGetValue(id, out var hit)) return hit;
            string accent = null;
            var meta = Store.ReadJson(Path.Combine(Store.Characters, id, "character.json"));
            if (meta != null)
            {
                accent = meta.TryGetValue("accent", out var a) ? a as string : null;
                if (accent == null && meta.TryGetValue("skinOf", out var so) && so is string baseId && baseId != id) accent = AccentOf(baseId);
            }
            return cache[id] = accent;
        }

        /// <summary>視窗該用的主題色：跟著角色時是她的顏色，原本的暖色時 null</summary>
        public static string For(string id) => FollowCharacter ? AccentOf(id) : null;
    }
}
