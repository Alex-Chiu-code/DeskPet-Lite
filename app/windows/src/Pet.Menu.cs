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
        // ---------------- 菜單 ----------------
        void FillMenu(Forms.ContextMenuStrip menu, bool developer)
        {
            menu.Items.Clear();
            Forms.ToolStripMenuItem Item(string text, Action click, bool? check = null)
            {
                var i = new Forms.ToolStripMenuItem(text);
                if (check.HasValue) i.Checked = check.Value;
                i.Click += (_, __) => { try { click(); } catch (Exception e) { Store.Log("菜單出錯: " + e); } };
                return i;
            }
            void Sep() => menu.Items.Add(new Forms.ToolStripSeparator());

            if (latestRelease is var (tag, url))
            {
                if (updateZip != null) menu.Items.Add(Item(updating ? $"⬆️ 正在更新到 {tag}…" : $"⬆️ 更新到 {tag}", () => _ = SelfUpdate()));
                else menu.Items.Add(Item($"⬆️ 有新版本 {tag}，點這裡下載", () => Open(url)));
                Sep();
            }
            menu.Items.Add(Item("摸摸頭", () => Js("handleClick('pat')")));
            menu.Items.Add(Item("戳一下", () => Js("handleClick('poke')")));
            menu.Items.Add(Item("我們的小本子", OpenOwnNotebook));
            var eggItem = Item("召喚彩蛋", () => Js("playEgg(true)"));
            eggItem.Enabled = eggAllowed;   // 有別的桌寵在場時不演彩蛋（頁面發 eggAllowed:false）
            menu.Items.Add(eggItem);
            // 多桌寵：集合不受開關限制，一直在；正集合著（包括叫了一隻出來）時多一項「解散」，「集合！」把還沒來的都叫來
            menu.Items.Add(Item("集合！", GatherCompanions));
            if (pageGathering) menu.Items.Add(Item("解散", DismissCompanions));
            // 叫她出來：只叫一個角色來陪著（不用兩個 AI 同時幹活）。主桌寵演著的不列，已經站著的打勾、點不了（送走用她的「讓她先回去」）
            var others = Characters().Where(c => c.id != current).ToList();
            if (others.Count > 0)
            {
                var standing = new HashSet<string>(companions.Values.Select(c => c.Character));
                var call = new Forms.ToolStripMenuItem("叫她出來");
                foreach (var (id, name) in others)
                {
                    var cid = id;
                    var item = Item(name, () => CallCompanion(cid));
                    if (standing.Contains(id)) { item.Checked = true; item.Enabled = false; }
                    call.DropDownItems.Add(item);
                }
                menu.Items.Add(call);
            }
            if (CodexResets && current == "gpt") menu.Items.Add(Item("會重置嗎？", () => Js("askReset()")));   // 只有 GPT 有這個需求
            Sep();
            // 右鍵直接換（用戶要回來的）：一項一套，有別的衣服（皮膚）的角色展開成幾項：「DeepSeek · 女僕裝」「DeepSeek · Claude 衛衣」。
            // 最下面「看圖選…」打開角色窗口（卡片牆）
            if (Characters().Count > 1)
            {
                var switchTo = new Forms.ToolStripMenuItem("換角色");
                foreach (var (id, name) in Characters())
                {
                    var cid = id;
                    if (Store.SkinChoices.TryGetValue(id, out var skins) && skins.Count > 0)
                    {
                        var worn = Store.Skins != null && Store.Skins.TryGetValue(id, out var w) ? w as string ?? "" : "";
                        var baseName = Store.BaseOutfit.TryGetValue(id, out var bo) && bo != null ? bo : "原版";
                        switchTo.DropDownItems.Add(Item($"{name} · {baseName}", () => { Wear(cid, ""); SwitchTo(cid, "skin", ""); }, cid == current && worn == ""));
                        foreach (var (sid, sname) in skins) { var k = sid; switchTo.DropDownItems.Add(Item($"{name} · {sname}", () => { Wear(cid, k); SwitchTo(cid, "skin", k); }, cid == current && worn == k)); }
                    }
                    else switchTo.DropDownItems.Add(Item(name, () => SwitchTo(cid, "manual", "menu"), cid == current));
                }
                switchTo.DropDownItems.Add(new Forms.ToolStripSeparator());
                switchTo.DropDownItems.Add(Item("看圖選…", OpenCharacterWindow));
                menu.Items.Add(switchTo);
                Sep();
            }
            var layer = new Forms.ToolStripMenuItem("顯示層級");
            foreach (var (mode, title) in new[] { ("always", "始終在最上層"), ("ai", "跟著 AI（用 AI 時才浮在最上層）"), ("normal", "普通窗口（不置頂）") })
            {
                var m = mode;
                layer.DropDownItems.Add(Item(title, () => { Store.Settings["layer"] = m; Store.SaveSettings(); ApplyLayer(); }, LayerMode == m));
            }
            menu.Items.Add(layer);
            menu.Items.Add(Item("設置…", () => OpenSettings()));
            if (developer)
            {
                menu.Items.Add(Item("開發者控制檯…", OpenDev));
                menu.Items.Add(Item("測試渲染失敗並重啟…", () =>
                {
                    if (Lang.Box("這會主動觸發渲染失敗的恢復流程，桌寵及設置窗口會關閉，然後嘗試自動重開。是否繼續？",
                        "DeskPet-Lite 開發測試", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                        Program.InjectRenderFailure();
                }));
            }
            menu.Items.Add(Item("回到右下角", Recenter));
            menu.Items.Add(Item(HotkeyLabel != null ? $"暫時隱藏（{HotkeyLabel}）" : "暫時隱藏", () => SetUserHidden(true)));
            Sep();
            menu.Items.Add(Item("退出 DeskPet-Lite", UserQuit));
            Lang.Apply(menu.Items);   // 简体模式：整份選單（含子選單）顯示前換字
        }
    }
}
