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
        // ---------------- 位置（按物理像素存，多顯示器、不同縮放都對） ----------------
        void RestorePosition()
        {
            Native.GetWindowRect(hwnd, out var r);
            int w = r.Right - r.Left, h = r.Bottom - r.Top, x, y;
            if (Store.Settings.TryGetValue("position", out var pos) && pos is Dictionary<string, object> p && p.ContainsKey("x"))
            { x = Convert.ToInt32(p["x"]); y = Convert.ToInt32(p["y"]); }
            else { var wa = Forms.Screen.PrimaryScreen.WorkingArea; x = wa.Right - w - 40; y = wa.Bottom - h - 100; }
            var (cx, cy) = ClampFigure(x, y, w, h, FigureInsets);
            Native.MoveTo(hwnd, cx, cy);
            if (Toss.SavedOnFloor("position")) regroundUntil = DateTime.Now.AddSeconds(8);   // 上次站在地上：量好人物範圍後放回地上（Toss.Reground）
            Raise();
        }
        void SavePosition()
        {
            Native.GetWindowRect(hwnd, out var r);
            Store.Settings["position"] = new Dictionary<string, object> { ["x"] = r.Left, ["y"] = r.Top, ["floor"] = Regrounding || Toss.OnFloor(this) };
            Store.SaveSettings();
        }
        /// <summary>重開後還沒放回地上（最多等 8 秒）</summary>
        DateTime regroundUntil;
        bool Regrounding => DateTime.Now < regroundUntil;
        void RegroundIfPending() { if (Regrounding && Toss.Reground(this)) regroundUntil = default; }
    }
}
