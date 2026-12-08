using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Web.WebView2.Core;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 音樂台（右鍵「工具 ▸ 音樂台…」，使用者 2026-12-09）：請一隻當 DJ，播你資料夾裡的音樂。
    /// 外觀照 AIChanDesk（MIT，jyunnnnnn）的「誰來播音樂」：播放器是 DJ 的顏色、黑膠唱片中間是她的頭、唱臂、立體歌單卡片。
    /// 兩種來源：本機資料夾，或 Windows「正在播放」的外部播放器（Smtc.cs：Spotify、YouTube……，只遙控、不抓音檔）。
    /// 平常只露播放器，滑鼠靠近「歌單」才往下展開歌單和資料夾（使用者 2026-12-09）；視窗可以拉大小。
    /// 分工：
    ///   這裡：資料夾、掃歌、記設定（順序、隨機、單曲重複、音量、歌單釘住）、開資料夾、換資料夾；DJ 是誰。
    ///   music.html：真正播放（&lt;audio&gt;，檔案走 https://music.deskpet-lite/ 虛擬域名）、畫面、歌單操作。
    ///   Pet.Music.cs：播放／換歌時告訴桌寵（DJ 報歌名、大家跟著跳）。
    /// 關掉視窗就停；縮到工作列照樣播。不連網、不上傳任何東西。
    /// </summary>
    static class Music
    {
        public const string Host = "music.deskpet-lite";
        static readonly string[] Exts = { ".mp3", ".m4a", ".aac", ".wav", ".flac", ".ogg", ".opus", ".mp4", ".webm" };   // Chromium 播得了的（wma 不行）
        public static string DefaultFolder => Path.Combine(Store.Data, "music");

        static ToolWindow window;
        static Pet pet;
        static CoreWebView2Environment env;
        public static string Dj { get; private set; }
        public static bool Playing { get; private set; }
        public static bool Open => window != null;

        public static string Folder
        {
            get
            {
                var f = Store.Settings.TryGetValue("musicDir", out var v) ? v as string : null;
                return string.IsNullOrEmpty(f) || !Directory.Exists(f) ? DefaultFolder : f;
            }
        }

        /// <summary>打開音樂台、由這個角色當 DJ（已經開著：換 DJ，音樂不斷）</summary>
        public static void Show(Pet owner, CoreWebView2Environment environment, string dj)
        {
            pet = owner; env = environment;
            Dj = dj;
            Store.Settings["musicDj"] = dj; Store.SaveSettings();
            if (window == null)
            {
                try { if (Folder == DefaultFolder) Directory.CreateDirectory(DefaultFolder); } catch { }
                // 平常只有播放器＋「歌單」那條（500）；滑鼠靠近歌單往下展開，頁面自己用 height 調。寬度可以拉（整個播放器一起縮放）
                window = new ToolWindow(env, "music", "music.html", "DeskPet-Lite 音樂台", 400, 500, 500, Handle,
                    onReady: Push, onCore: core => MapFolder(core), minWidth: 300, maxWidth: 760);
                window.Closed += () => { window = null; Smtc.Stop(); SetPlaying(false); };
                window.Topmost = true;   // 不會被別的程式蓋住；桌寵之後 Raise 回到它上面
            }
            else Push();
            if (External && !Smtc.Running) Smtc.Start(OnExternal);
            window.Show();
            pet.RaisePets();
        }

        public static void Close() => window?.Close();

        static CoreWebView2 core;
        static void MapFolder(CoreWebView2 c)
        {
            core = c;
            try { c.ClearVirtualHostNameToFolderMapping(Host); } catch { }
            c.SetVirtualHostNameToFolderMapping(Host, Folder, CoreWebView2HostResourceAccessKind.Allow);
        }

        static void Handle(Dictionary<string, object> m)
        {
            switch (m.TryGetValue("cmd", out var c) ? c as string : null)
            {
                case "get": case "rescan": Push(); return;
                case "save":
                    foreach (var k in new[] { "shuffle", "repeat", "volume", "pinned" })
                        if (m.TryGetValue(k, out var v)) Store.Settings["music" + char.ToUpper(k[0]) + k.Substring(1)] = v;
                    if (m.TryGetValue("order", out var o) && o is object[] arr) Store.Settings["musicOrder"] = arr.OfType<string>().ToArray();
                    Store.SaveSettings();
                    return;
                case "openFolder":
                    try { Process.Start("explorer.exe", "\"" + Folder + "\""); } catch (Exception e) { Store.Log("打開音樂資料夾失敗: " + e.Message); }
                    return;
                case "pickFolder":
                    using (var dlg = new Forms.FolderBrowserDialog { Description = Lang.T("選一個放音樂的資料夾（子資料夾裡的歌也會列出來）"), SelectedPath = Folder })
                        if (dlg.ShowDialog() == Forms.DialogResult.OK)
                        {
                            Store.Settings["musicDir"] = dlg.SelectedPath; Store.Settings.Remove("musicOrder"); Store.SaveSettings();
                            if (core != null) MapFolder(core);
                            window?.Run("folderChanged()");
                            Push();
                        }
                    return;
                case "playing": if (!External) SetPlaying(m.TryGetValue("on", out var on) && on is bool b && b); return;
                // 來源：本機資料夾（local）／外部播放器（external：Spotify、YouTube……，Smtc.cs）
                case "source":
                    var ext = m.TryGetValue("v", out var sv) && sv as string == "external";
                    Store.Settings["musicSource"] = ext ? "external" : "local"; Store.SaveSettings();
                    SetPlaying(false); extKey = null;
                    if (ext) Smtc.Start(OnExternal); else Smtc.Stop();
                    return;
                case "extToggle": Smtc.Toggle(); return;
                case "extNext": Smtc.Next(); return;
                case "extPrev": Smtc.Prev(); return;
                case "extShuffle": Smtc.SetShuffle(m.TryGetValue("on", out var sh) && sh is bool bs && bs); return;
                case "extRepeat": Smtc.SetRepeat(m.TryGetValue("on", out var rp) && rp is bool br && br); return;
                case "extVolume": if (m.TryGetValue("v", out var vv)) Smtc.SetVolume(Convert.ToDouble(vv)); return;
                case "extSeek": if (m.TryGetValue("s", out var sec)) Smtc.Seek(Convert.ToDouble(sec)); return;
                case "song": if (m.TryGetValue("title", out var t) && t is string title) pet?.MusicSong(Dj, title); return;
            }
        }

        static bool External => Store.Settings.TryGetValue("musicSource", out var v) && v as string == "external";

        /// <summary>外部播放器有變化：交給頁面；換歌時 DJ 報歌名，在播時大家跟著跳（和本機音樂一樣）</summary>
        static string extKey;
        static void OnExternal(Smtc.Info i)
        {
            if (window == null) return;
            window.Run($"setExternal({(i == null ? "null" : Store.Json.Serialize(i))})");
            SetPlaying(i != null && i.Playing);
            var key = i == null ? null : i.App + "|" + i.Title;
            if (key != extKey)
            {
                var announce = extKey != null && i != null && i.Playing && !string.IsNullOrEmpty(i.Title);   // 剛切過來那首不報
                extKey = key;
                if (announce) pet?.MusicSong(Dj, string.IsNullOrEmpty(i.Artist) ? i.Title : $"{i.Title} - {i.Artist}");
            }
        }

        static void SetPlaying(bool on)
        {
            if (Playing == on) return;
            Playing = on;
            pet?.MusicPlaying(on);
        }

        /// <summary>整份狀態推給頁面：DJ（名字、顏色、頭像）、資料夾、歌單、記住的設定</summary>
        static void Push()
        {
            if (window == null) return;
            var name = pet?.CharacterName(Dj) ?? Dj;
            var state = new Dictionary<string, object>
            {
                ["dj"] = new Dictionary<string, object> { ["id"] = Dj, ["name"] = name, ["accent"] = UiTheme.AccentOf(Dj) ?? "#e8763a",
                                                          ["avatar"] = $"https://{Store.DataHost}/characters/{Uri.EscapeDataString(Dj ?? "")}/avatar.webp" },
                ["folder"] = Folder,
                ["songs"] = Scan(),
                ["shuffle"] = Store.Flag("musicShuffle"),
                ["repeat"] = Store.Flag("musicRepeat"),
                ["volume"] = Store.Settings.TryGetValue("musicVolume", out var v) ? Convert.ToDouble(v) : 70,
                ["pinned"] = Store.Flag("musicPinned"),
                ["source"] = External ? "external" : "local",
            };
            window.Run($"setState({Store.Json.Serialize(state)})");
        }

        /// <summary>掃資料夾（含子資料夾）：照你排過的順序，新歌照檔名接在後面</summary>
        static List<Dictionary<string, object>> Scan()
        {
            var root = Folder;
            var found = new List<string>();
            try
            {
                foreach (var f in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
                    if (Exts.Contains(Path.GetExtension(f).ToLowerInvariant())) found.Add(f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/'));
            }
            catch (Exception e) { Store.Log("掃音樂資料夾失敗: " + e.Message); }
            var saved = Store.Settings.TryGetValue("musicOrder", out var o) && o is object[] arr ? arr.OfType<string>().ToList() : new List<string>();
            var set = new HashSet<string>(found, StringComparer.OrdinalIgnoreCase);
            var order = saved.Where(set.Contains).ToList();
            var seen = new HashSet<string>(order, StringComparer.OrdinalIgnoreCase);
            order.AddRange(found.Where(f => !seen.Contains(f)).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase));
            return order.Select(rel => new Dictionary<string, object>
            {
                ["rel"] = rel,
                ["name"] = Path.GetFileNameWithoutExtension(rel),
                ["sub"] = Path.GetDirectoryName(rel)?.Replace('\\', '/') ?? "",
                ["url"] = $"https://{Host}/" + string.Join("/", rel.Split('/').Select(Uri.EscapeDataString)),
            }).ToList();
        }
    }
}
