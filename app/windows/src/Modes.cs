using System.Collections.Generic;

namespace CrossPet
{
    /// <summary>
    /// 陪伴模式／活潑模式（DeskPet-Lite，設計見 docs/superpowers/specs/lite-modes-design.md）。
    /// settings.json："mode" = "calm"（陪伴，預設）/ "lively"（活潑）；
    /// "modes" = { "calm": { "gravity": false }, "lively": { "gravity": true } }：每個模式一組設定，之後要加的開關都掛在這裡。
    /// 沒設過的用 Defaults。全部角色一起切。
    /// </summary>
    static class Modes
    {
        public const string Calm = "calm", Lively = "lively";
        public static readonly string[] All = { Calm, Lively };

        /// <summary>每個模式的預設值。加新開關：在這裡加一行預設，用 Get / Set 讀寫</summary>
        static readonly Dictionary<string, Dictionary<string, object>> Defaults = new Dictionary<string, Dictionary<string, object>>
        {
            [Calm] = new Dictionary<string, object> { ["gravity"] = false, ["chat"] = "some" },
            [Lively] = new Dictionary<string, object> { ["gravity"] = true, ["walkSpeed"] = "mid", ["activity"] = "some", ["chat"] = "often" },
        };

        public static bool Valid(string mode) => mode == Calm || mode == Lively;
        public static string Current => Store.Settings.TryGetValue("mode", out var v) && v is string s && Valid(s) ? s : Calm;
        public static bool IsLively => Current == Lively;

        public static void SetCurrent(string mode)
        {
            if (!Valid(mode)) return;
            Store.Settings["mode"] = mode;
            Store.SaveSettings();
        }

        static Dictionary<string, object> Own(string mode) =>
            Store.Settings.TryGetValue("modes", out var v) && v is Dictionary<string, object> all
            && all.TryGetValue(mode, out var m) && m is Dictionary<string, object> d ? d : null;

        public static T Get<T>(string mode, string key)
        {
            if (Own(mode) is Dictionary<string, object> d && d.TryGetValue(key, out var v) && v is T t) return t;
            return Defaults.TryGetValue(mode, out var def) && def.TryGetValue(key, out var dv) && dv is T dt ? dt : default;
        }

        public static void Set(string mode, string key, object value)
        {
            if (!Valid(mode)) return;
            if (!(Store.Settings.TryGetValue("modes", out var v) && v is Dictionary<string, object> all)) Store.Settings["modes"] = all = new Dictionary<string, object>();
            if (!(all.TryGetValue(mode, out var m) && m is Dictionary<string, object> d)) all[mode] = d = new Dictionary<string, object>();
            d[key] = value;
            Store.SaveSettings();
        }

        /// <summary>設定頁改的值合不合法：gravity 開關；walkSpeed 慢／中／快；activity 偶爾／常常；chat 她們自己互動多常（常常約 45 秒、偶爾約 3 分鐘、很少約 10 分鐘、不聊）</summary>
        public static bool ValidSetting(string key, object value)
        {
            switch (key)
            {
                case "gravity": return value is bool;
                case "walkSpeed": return value is string s && (s == "slow" || s == "mid" || s == "fast");
                case "activity": return value is string a && (a == "some" || a == "often");
                case "chat": return value is string c && (c == "often" || c == "some" || c == "rare" || c == "off");
                default: return false;
            }
        }

        /// <summary>網頁的 setLively(活潑?, 重力?, 走路速度, 多常動)</summary>
        public static string LivelyJs =>
            $"setLively({(IsLively ? "true" : "false")}, {(Gravity ? "true" : "false")}, {Pet.Q(Get<string>(Lively, "walkSpeed") ?? "mid")}, {Pet.Q(Get<string>(Lively, "activity") ?? "some")}); "
            + $"setChatPace({Pet.Q(Get<string>(Calm, "chat") ?? "some")}, {Pet.Q(Get<string>(Lively, "chat") ?? "often")})";   // 她們自己互動多常（總管頁 tryPairChat）

        /// <summary>現在的模式有沒有重力</summary>
        public static bool Gravity => Get<bool>(Current, "gravity");

        /// <summary>給設定頁：{ calm: { gravity }, lively: { gravity } }（含預設值）</summary>
        public static Dictionary<string, object> State()
        {
            var r = new Dictionary<string, object>();
            foreach (var mode in All)
            {
                var d = new Dictionary<string, object>();
                foreach (var kv in Defaults[mode]) d[kv.Key] = kv.Value;
                if (Own(mode) is Dictionary<string, object> own) foreach (var kv in own) d[kv.Key] = kv.Value;
                r[mode] = d;
            }
            return r;
        }
    }
}
