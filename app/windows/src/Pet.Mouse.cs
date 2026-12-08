using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    sealed partial class Pet
    {
        Task UpdateHitRects() => body.UpdateHitRects();

        // ---------------- 鼠標：單擊摸頭、拖動換位置、右鍵菜單（網頁交來，見 index.html 的 setPointerBridge） ----------------
        bool HandlePointer(Dictionary<string, object> m)
        {
            if (!(m.TryGetValue("pointer", out var pv) && pv is string pointer)) return false;
            CloseNotebook();   // 在她身上按下（拖、點、右鍵）：小本子先收起（同 macOS 點面板外面）
            // 拖窗口要進系統的移動循環（鬆手才返回）、菜單要等彈出：都排到網頁控件的回調返回之後
            if (pointer == "drag") { if (!RaceTrack.Locked(this)) ui.BeginInvoke(new Action(body.Drag)); }   // 賽跑中拖不動
            // 點的位置是網頁座標（CSS 像素）：網頁要知道是不是點在「新功能」卡片的按鈕上
            else if (pointer == "click") Js($"handleClick('pat', {Num(Convert.ToDouble(m["x"]))}, {Num(Convert.ToDouble(m["y"]))})");
            // 按住 Shift 右鍵才出現「開發者控制檯」（macOS 版是 ⌥）
            else if (pointer == "menu") { var shift = m.TryGetValue("shift", out var sv) && sv is bool b && b; ui.BeginInvoke(new Action(() => ShowMenu(shift))); }
            return true;
        }

        void ShowMenu(bool shift)
        {
            Hitch.Mark("開右鍵選單");
            body.ShowMenu(menu => FillMenu(menu, shift));
        }
        Forms.ContextMenuStrip openMenu => body.OpenMenu;
    }
}
