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
        /// <summary>右鍵選單（主桌寵、托盤、每一隻同伴都用這份，長得一樣）。who：點的是哪隻同伴；主桌寵和托盤是 null。
        /// 跟「這一隻」有關的（小本子、摸摸頭、戳一下、換衣服）對點的那隻生效；其餘全體共用</summary>
        internal void FillMenu(Forms.ContextMenuStrip menu, bool developer, Companion who = null)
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
            // 右鍵選單分層（DeskPet-Lite，lite-modes-design.md 的 E）：小本子、設定、退出留在最上層，其他收進子選單。
            // 之後加的「活潑模式才有」的項目（捉迷藏、擺器材……）只在活潑模式出現
            Forms.ToolStripMenuItem Group(string text, params Forms.ToolStripItem[] items)
            {
                var g = new Forms.ToolStripMenuItem(text);
                foreach (var i in items) if (i != null) g.DropDownItems.Add(i);
                return g;
            }
            var target = who?.Character ?? current;
            Action<string> hers = js => { if (who != null) who.Js(js); else Js(js); };
            menu.Items.Add(Item("我們的小本子", () => { if (who != null) who.OpenOwnNotebook(); else OpenOwnNotebook(); }));
            // Token：錢包、顯卡、抽卡、圖鑑（兩種模式都有；和小本子一樣是開一個視窗，放最上層）
            menu.Items.Add(Item("Token…", () =>
            {
                if (tokenWindow == null) { tokenWindow = new TokenWindow(env, () => current); tokenWindow.Closed += () => tokenWindow = null; }
                tokenWindow.Show();
            }));

            // 秘書模式（設定 →「連線」頁的同一個開關）：開著才演她連著的 AI 的工作
            var secOn = IsSecretary(target);
            menu.Items.Add(Item("秘書模式（演 AI 工作）", () => ToggleSecretary(target), secOn));

            // 餵食（Food.cs）：點的那隻吃；一份 60 Token
            var feedWho = who != null ? (ITossBody)who : this;
            var feed = new Forms.ToolStripMenuItem($"餵她吃點心（{Economy.Fmt(Economy.FeedCost)} Token）");
            foreach (var k in Foods.Menu) { var fid = k.Id; var fi = Item(k.Name, () => Foods.Give(feedWho, fid)); fi.Image = Foods.Icon(fid); feed.DropDownItems.Add(fi); }
            var eggItem = Item("召喚彩蛋", () => Js("playEgg(true)"));
            eggItem.Enabled = eggAllowed && !mainAway;   // 有別的桌寵在場時不演彩蛋（頁面發 eggAllowed:false）；主桌寵在家也不演
            if (!(who == null && mainAway)) menu.Items.Add(Group("互動",
                Item("摸摸頭", () => hers("handleClick('pat')")),
                Item("戳一下", () => hers("handleClick('poke')")),
                feed,
                eggItem,   // 彩蛋只在主桌寵演
                CodexResets && current == "gpt" && who == null ? Item("會重置嗎？", () => Js("askReset()")) : null));   // 只有 GPT 有這個需求

            // 夥伴：叫她出來只叫一個角色來陪著。主桌寵演著的不列，已經站著的打勾、點不了（送走用她的「讓她先回去」）。
            // 集合不受開關限制，一直在；正集合著（包括叫了一隻出來）時多一項「解散」，「集合！」把還沒來的都叫來
            Forms.ToolStripMenuItem call = null;
            var others = Characters().Where(c => c.id != current || mainAway).ToList();   // 主桌寵在家：她也列出來，選她就是叫她回來
            if (others.Count > 0)
            {
                var standing = new HashSet<string>(companions.Values.Select(c => c.Character));
                call = new Forms.ToolStripMenuItem("叫她出來");
                // 數量不設上限，只提示建議數量（設計第 3 項：打遊戲時較省資源；超過只提示、不擋）
                var many = standing.Count >= RecommendedCompanions;
                var hint = new Forms.ToolStripMenuItem(many ? $"⚠ 已經 {standing.Count} 隻了，建議 {RecommendedCompanions} 隻以內（打遊戲時較省資源）"
                                                             : $"現在 {standing.Count} 隻・建議 {RecommendedCompanions} 隻以內") { Enabled = false };
                call.DropDownItems.Add(hint);
                call.DropDownItems.Add(new Forms.ToolStripSeparator());
                foreach (var (id, name) in others)
                {
                    var cid = id;
                    var item = Item(name, () => { if (cid == current) CallMainBack(); else CallCompanion(cid); });
                    if (standing.Contains(id)) { item.Checked = true; item.Enabled = false; }
                    call.DropDownItems.Add(item);
                }
            }
            var gatherAll = Item("集合！", GatherCompanions);
            if (others.Count > RecommendedCompanions) gatherAll.ToolTipText = $"會叫出 {others.Count} 隻，超過建議的 {RecommendedCompanions} 隻（打遊戲時較吃資源）";
            menu.Items.Add(Group("夥伴", call, gatherAll, pageGathering ? Item("解散", DismissCompanions) : null));
            // 玩：擺出器材（擺著的打勾，再點一下收起）、丟一顆球下來（在場時多一個「收起球」）只在活潑模式；陪讀兩種模式都有
            {
                Forms.ToolStripMenuItem gear = null, ball = null, ballAway = null;
                if (Modes.IsLively && Gears.Specs.Count > 0)
                {
                    gear = new Forms.ToolStripMenuItem("擺出器材");
                    foreach (var spec in Gears.Specs) { var gid = spec.Id; gear.DropDownItems.Add(Item(spec.Name, () => Gears.Toggle(gid), Gears.IsPlaced(gid))); }
                    if (Gears.Specs.Any(s => Gears.IsPlaced(s.Id))) { gear.DropDownItems.Add(new Forms.ToolStripSeparator()); gear.DropDownItems.Add(Item("全部收起", Gears.RemoveAll)); }
                }
                if (Modes.IsLively) { ball = Item("丟一顆球下來", Balls.Drop); if (Balls.HasLoose) ballAway = Item("收起球", Balls.RemoveLoose); }
                // 陪讀（Pet.Study.cs）
                Forms.ToolStripItem study;
                if (Studying) study = Item($"陪讀中（剩 {StudyLeft} 分）— 結束", () => EndStudy(false));
                else
                {
                    var s = new Forms.ToolStripMenuItem("陪讀");
                    s.DropDownItems.Add(Item("25 分鐘", () => StartStudy(25)));
                    s.DropDownItems.Add(Item("50 分鐘", () => StartStudy(50)));
                    study = s;
                }
                // 小遊戲（Games.cs、games.js）：賽跑會移動大家的視窗，只在活潑模式
                var games = new Forms.ToolStripMenuItem("小遊戲");
                var gameWho = who != null ? (ITossBody)who : this;
                foreach (var (gid, gname) in Games.List)
                    if (gid != "race" || Modes.IsLively) games.DropDownItems.Add(Item(gname, () => Games.Start(gameWho, gid)));
                // 陽台（Balcony.cs）：不分模式
                var balcony = new Forms.ToolStripMenuItem("陽台");
                if (Balconies.Count < Balconies.Max) balcony.DropDownItems.Add(Item("擺一個陽台", Balconies.Add));
                if (Balconies.Count > 0)
                {
                    var putWho = who != null ? (ITossBody)who : this;
                    if (Platforms.OnBalcony(putWho)) balcony.DropDownItems.Add(Item("從陽台下來", () => { Platforms.Leave(putWho); Toss.Settle(putWho); }));
                    else balcony.DropDownItems.Add(Item("站到陽台上", () => Balconies.PutOn(putWho)));
                    balcony.DropDownItems.Add(new Forms.ToolStripSeparator());
                    balcony.DropDownItems.Add(Item("全部收起", Balconies.RemoveAll));
                }
                menu.Items.Add(Group("玩", gear, ball, ballAway, (gear != null || ball != null) ? new Forms.ToolStripSeparator() : null, games, study, balcony));
            }

            // 換衣服：點的那隻的角色有別的衣服（皮膚）時列出來，原版排第一。衣服按角色記，同一個角色的幾隻一起換（Wear）
            if (Store.SkinChoices.TryGetValue(target, out var outfits) && outfits.Count > 0)
            {
                var wornNow = Store.Skins != null && Store.Skins.TryGetValue(target, out var wn) ? wn as string ?? "" : "";
                var baseOutfit = Store.BaseOutfit.TryGetValue(target, out var bon) && bon != null ? bon : "原版";
                var outfit = new Forms.ToolStripMenuItem("換衣服");
                foreach (var (sid, sname) in new[] { ("", baseOutfit) }.Concat(outfits)) { var k = sid; outfit.DropDownItems.Add(Item(sname, () => Wear(target, k), wornNow == k)); }
                menu.Items.Add(outfit);
            }

            // 同伴的「換角色」（DeskPet-Lite，使用者選的做法 A）：換掉被點的那隻，原地換。
            // - 選主桌寵現在的角色：兩隻對調（主桌寵換成她，就地對調是原本就有的；AI 工作帶出來的先由頁面轉成叫出來的，見 prepareMainSwap）
            // - 別隻同伴正在演的：灰掉
            // - 其他角色都能換（大家平等）：AI 工作帶出來的換成那家的秘書就接著演，換成別人就變成叫出來的（頁面 recastCompanion）
            if (who != null && Characters().Count > 1)
            {
                var switchHer = new Forms.ToolStripMenuItem("換角色");
                var onScreen = new HashSet<string>(companions.Values.Where(c => c != who).Select(c => c.Character));
                foreach (var (id, name) in Characters())
                {
                    var cid = id;
                    Forms.ToolStripMenuItem item;
                    if (id == who.Character) { item = Item(name, () => { }, true); item.Enabled = false; }
                    else if (onScreen.Contains(id)) { item = Item(name, () => { }); item.Enabled = false; item.ToolTipText = "她已經在畫面上了"; }
                    else if (id == current)
                    {
                        var mine = who.Character;
                        var wid = who.Id;
                        item = Item(name, async () => { await Eval($"prepareMainSwap({Q(wid)})"); SwitchTo(mine, "manual", "menu"); });
                    }
                    else item = Item(name, () => Js($"recastCompanion({Q(who.Id)}, {Q(cid)})"));
                    switchHer.DropDownItems.Add(item);
                }
                menu.Items.Add(switchHer);
            }
            else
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
            }
            // 讓她先回去（同伴才有，放最上層好找）：交給主桌寵頁面判（她這個客戶端開始新的一輪活之前不再出現），頁面再發 companionLeave 讓她走
            if (who != null) menu.Items.Add(Item("讓她先回去", () => Js($"sendHome({Q(who.Id)})")));
            else if (!mainAway) menu.Items.Add(Item("讓她先回去", SendMainHome));   // 主桌寵也能回家（Pet.Away.cs）；點托盤圖示叫回來
            Sep();

            menu.Items.Add(Group("模式",
                Item("陪伴（安靜待著）", () => SetMode(Modes.Calm), Modes.Current == Modes.Calm),
                Item("活潑（會動會玩）", () => SetMode(Modes.Lively), Modes.Current == Modes.Lively)));

            var layer = new Forms.ToolStripMenuItem("顯示層級");
            foreach (var (mode, title) in new[] { ("always", "始終在最上層"), ("ai", "跟著 AI（用 AI 時才浮在最上層）"), ("normal", "普通窗口（不置頂）") })
            {
                var m = mode;
                layer.DropDownItems.Add(Item(title, () => { Store.Settings["layer"] = m; Store.SaveSettings(); ApplyLayer(); }, LayerMode == m));
            }
            menu.Items.Add(Group("顯示", layer,
                Item("回到右下角", Recenter),
                Item(HotkeyLabel != null ? $"暫時隱藏（{HotkeyLabel}）" : "暫時隱藏", () => SetUserHidden(true))));
            if (developer)
            {
                menu.Items.Add(Group("開發者",
                    Item("開發者控制檯…", OpenDev),
                    Item("測試渲染失敗並重啟…", () =>
                    {
                        if (Lang.Box("這會主動觸發渲染失敗的恢復流程，桌寵及設置窗口會關閉，然後嘗試自動重開。是否繼續？",
                            "DeskPet-Lite 開發測試", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                            Program.InjectRenderFailure();
                    })));
            }
            menu.Items.Add(Item("設置…", () => OpenSettings()));
            menu.Items.Add(Item("退出 DeskPet-Lite", UserQuit));
            MenuStyle.Apply(menu, UiTheme.For(who?.Character ?? current));   // 圓角、跟著角色的顏色、小圖示（MenuStyle.cs；要在換简体字之前，圖示照繁體字找）
            Lang.Apply(menu.Items);   // 简体模式：整份選單（含子選單）顯示前換字
        }

        /// <summary>同時叫出來的建議數量（只提示，不擋）</summary>
        const int RecommendedCompanions = 4;

        /// <summary>切換陪伴／活潑模式（全部角色一起）。切到陪伴：就地停下，不回原位（正在掉的照沒重力的規則滑完停下）；
        /// 切到活潑：有重力的話，停在半空中的會在下一輪（0.25 秒內）掉下來（Toss.Settle）</summary>
        internal void SetMode(string mode)
        {
            if (!Modes.Valid(mode) || mode == Modes.Current) return;
            Modes.SetCurrent(mode);
            BroadcastLively();
            PushSettings();
        }
        /// <summary>模式或活潑設定變了：主桌寵、每一隻同伴的網頁都更新</summary>
        void BroadcastLively() { Js(Modes.LivelyJs); CompanionsJs(Modes.LivelyJs); Gears.Sync(); }   // 器材只在活潑模式出現
    }
}
