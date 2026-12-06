using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Forms = System.Windows.Forms;

namespace CrossPet
{
    /// <summary>
    /// 介面語言（DeskPet-Lite）：預設繁體，設定可以一鍵切到简体（settings.json 的 "lang"："zh-Hant" / "zh-Hans"）。
    /// 程式裡的文字都是繁體；简体時只在「顯示」的地方逐字換字，對照表和網頁共用 web/lang-t2s.js。
    /// 網頁那邊由 web/lang.js 換；外殼這邊管右鍵選單（Apply）、訊息框（Box）、視窗標題（T）。
    /// 每個 WebView 經過 Pet.Map 時登記（Attach），切換時通知全部開著的頁面，頁面每次載完也再對一次。
    /// </summary>
    static class Lang
    {
        public static bool Simplified => Store.Settings.TryGetValue("lang", out var v) && v as string == "zh-Hans";
        public static string Code => Simplified ? "zh-Hans" : "zh-Hant";

        static Dictionary<char, char> map;
        static Dictionary<char, char> Map
        {
            get
            {
                if (map != null) return map;
                map = new Dictionary<char, char>();
                try
                {
                    var text = File.ReadAllText(Path.Combine(Store.Install, "web", "lang-t2s.js"));
                    var i = text.IndexOf('{', text.IndexOf("__deskpetT2S", StringComparison.Ordinal)); var j = text.LastIndexOf('}');   // 註解裡可能有大括號：從變數名後面開始找
                    if (Store.Json.DeserializeObject(text.Substring(i, j - i + 1)) is Dictionary<string, object> d)
                        foreach (var kv in d)
                            if (kv.Key.Length == 1 && kv.Value is string s && s.Length == 1) map[kv.Key[0]] = s[0];
                }
                catch (Exception e) { Store.Log("讀不到繁簡對照表 lang-t2s.js：" + e.Message); }
                return map;
            }
        }

        /// <summary>简体模式時把字逐字換成简体；繁體模式原樣回傳</summary>
        public static string T(string s)
        {
            if (!Simplified || string.IsNullOrEmpty(s)) return s;
            var m = Map;
            var a = s.ToCharArray();
            for (int i = 0; i < a.Length; i++) if (m.TryGetValue(a[i], out var c)) a[i] = c;
            return new string(a);
        }

        /// <summary>右鍵選單建好、顯示之前呼叫：整棵選單（含子選單）換字</summary>
        public static void Apply(Forms.ToolStripItemCollection items)
        {
            if (!Simplified) return;
            foreach (Forms.ToolStripItem it in items)
            {
                it.Text = T(it.Text);
                if (!string.IsNullOrEmpty(it.ToolTipText)) it.ToolTipText = T(it.ToolTipText);
                if (it is Forms.ToolStripDropDownItem dd) Apply(dd.DropDownItems);
            }
        }

        // 訊息框：和 MessageBox.Show 一樣的用法，文字先換
        public static MessageBoxResult Box(string text) => MessageBox.Show(T(text));
        public static MessageBoxResult Box(string text, string caption) => MessageBox.Show(T(text), T(caption));
        public static MessageBoxResult Box(string text, string caption, MessageBoxButton button) => MessageBox.Show(T(text), T(caption), button);
        public static MessageBoxResult Box(string text, string caption, MessageBoxButton button, MessageBoxImage icon) => MessageBox.Show(T(text), T(caption), button, icon);

        static readonly List<WeakReference<CoreWebView2>> cores = new List<WeakReference<CoreWebView2>>();

        /// <summary>Pet.Map 呼叫：登記這個頁面，載完時和外殼的設定對一次（localStorage 被清掉等情況）</summary>
        public static void Attach(CoreWebView2 core)
        {
            cores.RemoveAll(w => !w.TryGetTarget(out _));
            cores.Add(new WeakReference<CoreWebView2>(core));
            core.DOMContentLoaded += (_, __) => Sync(core);
        }

        static void Sync(CoreWebView2 core)
        {
            try { _ = core.ExecuteScriptAsync($"window.setLang && setLang('{Code}')"); } catch { }   // 視窗已經關掉的會丟例外：忽略
        }

        /// <summary>設定頁切換：存起來，通知所有開著的頁面</summary>
        public static void Set(string code)
        {
            if (code != "zh-Hant" && code != "zh-Hans") return;
            Store.Settings["lang"] = code;
            Store.SaveSettings();
            foreach (var w in cores.ToArray()) if (w.TryGetTarget(out var core)) Sync(core);
        }
    }
}
