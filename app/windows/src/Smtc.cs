using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace CrossPet
{
    /// <summary>
    /// 音樂台的「外部播放器」來源（使用者 2026-12-09 選的做法 A）：跟 Windows 的「正在播放」（SMTC，音量鍵跳出來的那個媒體卡）連動。
    /// Spotify App、瀏覽器裡的 YouTube、KKBOX、Apple Music……誰在播就顯示誰的歌名、歌手、封面，按鈕遙控它（播放／暫停、上下首、拉時間）。
    /// 聲音還是從那個 App 出來；不登入、不用金鑰、不連網。自己的音樂台（WebView2）也會出現在清單裡，要排除。
    /// 只在音樂台開著、而且切到「外部播放器」時才開始聽（Start / Stop），不吃資源。
    /// </summary>
    static class Smtc
    {
        public sealed class Info
        {
            public string App, Title, Artist, Cover;   // Cover：data:image/...;base64（沒有 = null）
            public bool Playing;
            public double Position, Duration;          // 秒
            public bool CanPrev, CanNext, CanSeek;
            public bool Shuffle, Repeat, CanShuffle, CanRepeat;   // Repeat = 單曲重複；App 沒開放就 Can* = false（按鈕變灰）
            public double? Volume;                                 // 那個程式自己的音量 0～100（音量混合器那條）；找不到它的聲音 = null
        }

        static GlobalSystemMediaTransportControlsSessionManager manager;
        static GlobalSystemMediaTransportControlsSession session;
        static Dispatcher ui;
        static DispatcherTimer tick;
        static Action<Info> onChange;
        static string lastKey;
        static string cover, coverKey;
        public static bool Running => onChange != null;

        /// <summary>開始聽：有變化（換歌、播放／暫停、每秒的時間）就在 UI 執行緒叫 changed（沒有在播 = null）</summary>
        public static async void Start(Action<Info> changed)
        {
            ui = Dispatcher.CurrentDispatcher;
            onChange = changed;
            try
            {
                if (manager == null)
                {
                    manager = await Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                    manager.SessionsChanged += (_, __) => ui.BeginInvoke(new Action(Pick));
                    manager.CurrentSessionChanged += (_, __) => ui.BeginInvoke(new Action(Pick));
                }
            }
            catch (Exception e) { Store.Log("讀不到 Windows 的「正在播放」: " + e.Message); changed(null); return; }
            if (onChange == null) return;   // 等的時候已經 Stop 了
            Pick();
            if (tick == null) { tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tick.Tick += (_, __) => Report(); }
            tick.Start();
        }

        public static void Stop() { onChange = null; tick?.Stop(); }

        /// <summary>挑一個：Windows 認定的「目前」那個；是我們自己（音樂台的網頁）就改挑別的</summary>
        static void Pick()
        {
            if (manager == null || onChange == null) return;
            GlobalSystemMediaTransportControlsSession best = null;
            try
            {
                var cur = manager.GetCurrentSession();
                if (cur != null && !Ours(cur)) best = cur;
                else
                    foreach (var s in manager.GetSessions())
                    {
                        if (Ours(s)) continue;
                        if (best == null || s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) best = s;
                    }
            }
            catch (Exception e) { Store.Log("挑「正在播放」失敗: " + e.Message); }
            if (best != session)
            {
                session = best;
                if (session != null)
                {
                    session.MediaPropertiesChanged += (s, __) => { if (s == session) ui.BeginInvoke(new Action(Report)); };
                    session.PlaybackInfoChanged += (s, __) => { if (s == session) ui.BeginInvoke(new Action(Report)); };
                }
            }
            Report();
        }

        static bool Ours(GlobalSystemMediaTransportControlsSession s)
        {
            var id = s?.SourceAppUserModelId ?? "";
            return id.IndexOf("DeskPet-Lite", StringComparison.OrdinalIgnoreCase) >= 0 || id.IndexOf("msedgewebview2", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static async void Report()
        {
            var cb = onChange;
            if (cb == null) return;
            var s = session;
            if (s == null) { cb(null); return; }
            try
            {
                var props = await Wait(s.TryGetMediaPropertiesAsync());
                var pb = s.GetPlaybackInfo();
                var tl = s.GetTimelineProperties();
                var info = new Info
                {
                    App = AppName(s.SourceAppUserModelId),
                    Title = props?.Title ?? "",
                    Artist = props?.Artist ?? props?.AlbumArtist ?? "",
                    Playing = pb?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                    Duration = tl != null ? (tl.EndTime - tl.StartTime).TotalSeconds : 0,
                    CanPrev = pb?.Controls?.IsPreviousEnabled ?? false,
                    CanNext = pb?.Controls?.IsNextEnabled ?? false,
                    CanSeek = pb?.Controls?.IsPlaybackPositionEnabled ?? false,
                    CanShuffle = pb?.Controls?.IsShuffleEnabled ?? false,
                    CanRepeat = pb?.Controls?.IsRepeatEnabled ?? false,
                    Shuffle = pb?.IsShuffleActive ?? false,
                    Repeat = pb?.AutoRepeatMode == MediaPlaybackAutoRepeatMode.Track,
                };
                var vol = AppVolume.Get(Process(s.SourceAppUserModelId));
                if (vol != null) info.Volume = Math.Round(vol.Value * 100);
                // 時間：Windows 只在 App 回報時更新 Position，播放中要自己加上經過的時間
                if (tl != null)
                {
                    var pos = tl.Position.TotalSeconds;
                    if (info.Playing) pos += (DateTimeOffset.Now - tl.LastUpdatedTime).TotalSeconds;
                    info.Position = Math.Max(0, Math.Min(info.Duration > 0 ? info.Duration : pos, pos));
                }
                var key = info.App + "|" + info.Title + "|" + info.Artist;
                if (key != coverKey) { coverKey = key; cover = null; if (props?.Thumbnail != null) cover = await ReadCover(props.Thumbnail); }
                info.Cover = cover;
                if (onChange == cb) cb(info);
                lastKey = key;
            }
            catch (Exception e) { Store.Log("讀「正在播放」失敗: " + e.Message); }
        }

        static async Task<string> ReadCover(IRandomAccessStreamReference r)
        {
            try
            {
                using (var stream = await Wait(r.OpenReadAsync()))
                {
                    if (stream.Size == 0 || stream.Size > 2_000_000) return null;
                    using (var reader = new DataReader(stream))
                    {
                        await Wait(reader.LoadAsync((uint)stream.Size));
                        var bytes = new byte[stream.Size];
                        reader.ReadBytes(bytes);
                        var type = string.IsNullOrEmpty(stream.ContentType) ? "image/png" : stream.ContentType;
                        return $"data:{type};base64,{Convert.ToBase64String(bytes)}";
                    }
                }
            }
            catch { return null; }
        }

        /// <summary>等 WinRT 的非同步呼叫做完（直接引用系統的 winmd，沒有 System.Runtime.WindowsRuntime 的 await 擴充，自己接 Completed）</summary>
        static Task<T> Wait<T>(IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = (o, status) =>
            {
                if (status == AsyncStatus.Completed) tcs.TrySetResult(o.GetResults());
                else if (status == AsyncStatus.Error) tcs.TrySetException(o.ErrorCode ?? new Exception("WinRT 呼叫失敗"));
                else tcs.TrySetCanceled();
            };
            return tcs.Task;
        }

        /// <summary>App 的名字：Spotify.exe → Spotify、chrome.exe → Chrome；Store App 的 ID 取驚嘆號前面那段</summary>
        static string AppName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            var n = id;
            var bang = n.IndexOf('!'); if (bang > 0) n = n.Substring(0, bang);
            var us = n.IndexOf('_'); if (us > 0 && n.Contains(".")) n = n.Substring(0, us);   // SpotifyAB.SpotifyMusic_zpdnekdrzrea0
            n = Path.GetFileNameWithoutExtension(n);
            if (n.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0) return "Spotify";
            if (n.IndexOf("chrome", StringComparison.OrdinalIgnoreCase) >= 0) return "Chrome";
            if (n.IndexOf("msedge", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("MicrosoftEdge", StringComparison.OrdinalIgnoreCase) >= 0) return "Edge";
            if (n.IndexOf("firefox", StringComparison.OrdinalIgnoreCase) >= 0) return "Firefox";
            if (n.IndexOf("kkbox", StringComparison.OrdinalIgnoreCase) >= 0) return "KKBOX";
            if (n.IndexOf("ZuneMusic", StringComparison.OrdinalIgnoreCase) >= 0) return "媒體播放器";
            var dot = n.LastIndexOf('.'); if (dot > 0 && dot < n.Length - 1) n = n.Substring(dot + 1);
            return n.Length > 0 ? char.ToUpper(n[0]) + n.Substring(1) : n;
        }

        /// <summary>App 的程序名（給音量混合器找它）：Spotify、chrome、msedge……</summary>
        static string Process(string id)
        {
            switch (AppName(id))
            {
                case "Spotify": return "Spotify";
                case "Chrome": return "chrome";
                case "Edge": return "msedge";
                case "Firefox": return "firefox";
                case "KKBOX": return "KKBOX";
                case "媒體播放器": return "Microsoft.Media.Player";
            }
            var n = id ?? "";
            var bang = n.IndexOf('!'); if (bang > 0) n = n.Substring(0, bang);
            return Path.GetFileNameWithoutExtension(n);
        }

        // ---- 遙控 ----
        public static async void SetShuffle(bool on) { try { if (session != null) await Wait(session.TryChangeShuffleActiveAsync(on)); } catch { } Report(); }
        public static async void SetRepeat(bool on)
        {
            try { if (session != null) await Wait(session.TryChangeAutoRepeatModeAsync(on ? MediaPlaybackAutoRepeatMode.Track : MediaPlaybackAutoRepeatMode.None)); } catch { }
            Report();
        }
        /// <summary>只調那個程式的音量（0～100）；瀏覽器是整個瀏覽器一起</summary>
        public static void SetVolume(double v) { if (session != null) AppVolume.Set(Process(session.SourceAppUserModelId), (float)(v / 100)); }
        public static async void Toggle() { try { if (session != null) await Wait(session.TryTogglePlayPauseAsync()); } catch { } }
        public static async void Next() { try { if (session != null) await Wait(session.TrySkipNextAsync()); } catch { } }
        public static async void Prev() { try { if (session != null) await Wait(session.TrySkipPreviousAsync()); } catch { } }
        public static async void Seek(double seconds)
        {
            try { if (session != null) await Wait(session.TryChangePlaybackPositionAsync((long)(seconds * 10_000_000))); } catch { }
            Report();
        }
    }
}
