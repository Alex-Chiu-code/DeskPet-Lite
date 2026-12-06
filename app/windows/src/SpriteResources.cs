using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace CrossPet
{
    /// <summary>立繪（https://deskpet-lite.data/characters/…）由程序自己讀文件交給 WebView2，不用「虛擬域名 → 文件夾」映射。
    /// 為什麼：有的用戶那裡，WebView2 把數據目錄（%LOCALAPPDATA%\DeskPet-Lite）映射成虛擬域名時請求整個失敗——
    /// 1.3.3 立繪全是破圖，1.3.4 測試版 1 把網頁也挪到數據目錄後連網頁都打不開；安裝目錄的映射一直正常。
    /// 根本原因沒查清（數據目錄裡有 WebView2 自己的瀏覽器數據？新版 WebView2 的限制？），換成自己讀文件後，
    /// 報告問題的用戶那裡 358 張立繪全部正常。這個辦法是那位用戶排查並實測的，感謝。
    /// 注意：同一個域名不能再做文件夾映射，否則映射優先、這裡收不到請求</summary>
    static class SpriteResources
    {
        public static void Attach(CoreWebView2 core)
        {
            core.AddWebResourceRequestedFilter($"https://{Store.DataHost}/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += async (_, e) =>
            {
                if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != Store.DataHost || !uri.IsDefaultPort) return;
                // 啟動時網頁會預加載全部立繪（幾百張）：文件放到後臺讀，界面線程不卡；讀完回到界面線程再答覆（WebView2 的對象只能在界面線程用）
                var deferral = e.GetDeferral();
                try
                {
                    if (e.Request.Method != "GET" && e.Request.Method != "HEAD") { e.Response = Reply(core, 405, "Method Not Allowed"); return; }
                    if (!SpritePath.TryResolve(Store.Characters, uri.AbsolutePath, out var file, out var mime)) { e.Response = Reply(core, 403, "Forbidden"); return; }
                    if (!File.Exists(file)) { e.Response = Reply(core, 404, "Not Found"); return; }
                    // 整個文件讀進內存再交出去：WebView2 在這個回調結束後才異步讀流，不能交一個馬上要關掉的文件流
                    var bytes = await Task.Run(() => File.ReadAllBytes(file));
                    var body = e.Request.Method == "HEAD" ? new byte[0] : bytes;
                    e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(body, false), 200, "OK",
                        Headers + $"Content-Type: {mime}\r\nContent-Length: {bytes.Length}\r\n");
                }
                catch (Exception ex)
                {
                    // 讀圖時窗口被關掉（比如設置窗口）、WebView2 已經沒了：答覆也會出錯。這是 async void，漏出去的異常會讓整個程序崩掉，全部接住
                    Store.Log("讀立繪失敗: " + uri.AbsolutePath + " — " + ex.Message);
                    try { e.Response = Reply(core, 500, "Read Failed"); } catch { }
                }
                finally { try { deferral.Complete(); } catch { } }
            };
        }

        // 網頁在另一個域名（deskpet-lite.app）：允許它讀；立繪可能被用戶換掉，不緩存
        static readonly string Headers = $"Access-Control-Allow-Origin: https://{Store.AppHost}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n";

        static CoreWebView2WebResourceResponse Reply(CoreWebView2 core, int status, string reason) =>
            core.Environment.CreateWebResourceResponse(new MemoryStream(new byte[0], false), status, reason,
                Headers + "Content-Type: text/plain; charset=utf-8\r\nContent-Length: 0\r\n");
    }
}
