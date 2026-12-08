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
            void AddIf(Forms.ToolStripItem i) { if (i != null) menu.Items.Add(i); }
            // 子選單：空的不列（例如沒有角色在畫面上時的「跟她」）
            Forms.ToolStripMenuItem Group(string text, IEnumerable<Forms.ToolStripItem> items)
            {
                var g = new Forms.ToolStripMenuItem(text);
                foreach (var i in items) if (i != null) g.DropDownItems.Add(i);
                return g.DropDownItems.Count > 0 ? g : null;
            }

            if (latestRelease is var (tag, url))
            {
                if (updateZip != null) menu.Items.Add(Item(updating ? $"⬆️ 正在更新到 {tag}…" : $"⬆️ 更新到 {tag}", () => _ = SelfUpdate()));
                else menu.Items.Add(Item($"⬆️ 有新版本 {tag}，點這裡下載", () => Open(url)));
                Sep();
            }
            // 右鍵選單分段（使用者 2026-12-09）：
            //   工具（小本子、Token、工具 ▸、秘書模式）→ 跟她（互動 ▸、換衣服、叫她出來 ▸、換角色、讓她先回去）→ 設定（模式、顯示、設置、退出）。
            //   互動 ▸ 再折成「跟她 / 大家一起 / 玩」三個子選單。新功能掛進對應的那一段（下面的 MenuXxx），不要再加最上層的項目。
            //   「活潑模式才有」的項目只在活潑模式出現
            // 大家平級：who 是點的那隻（托盤是最近互動的那隻）。畫面上一隻都沒有時 who = null，跟「這一隻」有關的項目都不列
            var target = who?.Character ?? FocusCharacter;
            if (who != null) menu.Items.Add(Item("我們的小本子", who.OpenOwnNotebook));
            // Token：錢包、顯卡、抽卡、圖鑑（兩種模式都有；和小本子一樣是開一個視窗，放最上層）
            menu.Items.Add(Item("Token…", () =>
            {
                uiFor = target;   // 視窗的書跟著從誰的選單開的（不分主次）
                if (tokenWindow == null) { tokenWindow = new TokenWindow(env, () => UiCharacter); tokenWindow.Closed += () => tokenWindow = null; }
                tokenWindow.Show();
            }));
            AddIf(Group("工具", MenuTools(who, Item)));
            // 秘書模式（設定 →「連線」頁的同一個開關）：開著才演她連著的 AI 的工作
            // 開關狀態寫在右邊（「開著／關著」）：最上層有圖示，打勾會蓋掉圖示、畫成一個藍方塊（使用者 2026-12-09 嫌難看）
            if (who != null)
            {
                var sec = Item("秘書模式（演 AI 工作）", () => ToggleSecretary(target));
                sec.ShortcutKeyDisplayString = IsSecretary(target) ? "開著" : "關著";
                menu.Items.Add(sec);
            }
            Sep();

            AddIf(Group("互動", new[] {
                Group("跟她", MenuWithHer(who, Item)),
                Group("大家一起", MenuTogether(who, Item)),
                Group("玩", MenuPlay(who, Item)) }));

            // 換衣服：點的那隻的角色有別的衣服（皮膚）時列出來，原版排第一。衣服按角色記，同一個角色的幾隻一起換（Wear）
            if (who != null && Store.SkinChoices.TryGetValue(target, out var outfits) && outfits.Count > 0)
            {
                var wornNow = Store.Skins != null && Store.Skins.TryGetValue(target, out var wn) ? wn as string ?? "" : "";
                var baseOutfit = Store.BaseOutfit.TryGetValue(target, out var bon) && bon != null ? bon : "原版";
                var outfit = new Forms.ToolStripMenuItem("換衣服");
                foreach (var (sid, sname) in new[] { ("", baseOutfit) }.Concat(outfits)) { var k = sid; outfit.DropDownItems.Add(Item(sname, () => Wear(target, k), wornNow == k)); }
                menu.Items.Add(outfit);
            }

            AddIf(MenuCall(who, Item));

            // 換角色（使用者 2026-12-08：不分主次）：每一隻都一樣，換掉被點的那隻、原地換。
            // 畫面上已經有的角色（主桌寵、夥伴都算）灰掉。主桌寵在家時她的角色不算在畫面上。
            // 一個角色一行：換過去穿她最近一次的衣服（衣服按角色記，見 Wear），沒換過就是原版（使用者 2026-12-08）
            if (who != null && Characters().Count > 1)
            {
                var me = target;
                var onScreen = new HashSet<string>(companions.Values.Where(c => c != who).Select(c => c.Character));
                var whoId = who.Id;
                Action<string> become = cid => Js($"recastCompanion({Q(whoId)}, {Q(cid)})");
                var switchTo = new Forms.ToolStripMenuItem("換角色");
                foreach (var (id, name) in Characters())
                {
                    var cid = id;
                    var mine = cid == me;
                    var item = Item(name, () => { if (!mine) become(cid); }, mine);
                    if (mine) item.Enabled = false;
                    else if (onScreen.Contains(cid)) { item.Enabled = false; item.ToolTipText = "她已經在畫面上了"; }
                    switchTo.DropDownItems.Add(item);
                }
                menu.Items.Add(switchTo);
            }
            // 讓她先回去（同伴才有，放最上層好找）：交給主桌寵頁面判（她這個客戶端開始新的一輪活之前不再出現），頁面再發 companionLeave 讓她走
            if (who != null) menu.Items.Add(Item("讓她先回去", () => { EggUserLineup(); Js($"sendHome({Q(who.Id)})"); }));
            Sep();

            AddIf(Group("模式", new[] {
                Item("陪伴（安靜待著）", () => SetMode(Modes.Calm), Modes.Current == Modes.Calm),
                Item("活潑（會動會玩）", () => SetMode(Modes.Lively), Modes.Current == Modes.Lively) }));

            var layer = new Forms.ToolStripMenuItem("顯示層級");
            foreach (var (mode, title) in new[] { ("always", "始終在最上層"), ("ai", "跟著 AI（用 AI 時才浮在最上層）"), ("normal", "普通窗口（不置頂）") })
            {
                var m = mode;
                layer.DropDownItems.Add(Item(title, () => { Store.Settings["layer"] = m; Store.SaveSettings(); ApplyLayer(); }, LayerMode == m));
            }
            AddIf(Group("顯示", new Forms.ToolStripItem[] { layer,
                who != null ? Item("回到右下角", () => Recenter(who)) : Item("大家出來", Recenter),
                Item(HotkeyLabel != null ? $"暫時隱藏（{HotkeyLabel}）" : "暫時隱藏", () => SetUserHidden(true)) }));
            if (developer)
            {
                AddIf(Group("開發者", new[] {
                    Item("開發者控制檯…", OpenDev),
                    Item("測試渲染失敗並重啟…", () =>
                    {
                        if (Lang.Box("這會主動觸發渲染失敗的恢復流程，桌寵及設置窗口會關閉，然後嘗試自動重開。是否繼續？",
                            "DeskPet-Lite 開發測試", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                            Program.InjectRenderFailure();
                    }) }));
            }
            menu.Items.Add(Item("設置…", () => { uiFor = target; OpenSettings(); PushSettings(); }));
            menu.Items.Add(Item("退出 DeskPet-Lite", UserQuit));
            MenuStyle.Apply(menu, UiTheme.For(target));   // 圓角、跟著角色的顏色、小圖示（MenuStyle.cs；要在換简体字之前，圖示照繁體字找）
            Lang.Apply(menu.Items);   // 简体模式：整份選單（含子選單）顯示前換字
        }

        // ---------------- 選單的各段（每段自己決定列什麼；新功能加在對應的那段） ----------------
        delegate Forms.ToolStripMenuItem MenuItemMaker(string text, Action click, bool? check = null);

        /// <summary>工具 ▸：開視窗、計時這類「幫你做事」的（音樂台、待辦、陪讀）</summary>
        IEnumerable<Forms.ToolStripItem> MenuTools(Companion who, MenuItemMaker Item)
        {
            // 音樂台（Music.cs）：點的那隻當 DJ；開著時換 DJ，音樂不斷
            yield return Item(Music.Open && who != null && who.Character == Music.Dj ? "音樂台（她在當 DJ）…" : "音樂台…", () => OpenMusic(who));
            // 待辦（Todo.cs）：點的那隻打開，新增的預設由她提醒
            yield return Item(Todo.Open ? "待辦（開著）…" : "待辦…", () => OpenTodo(who));
            // 陪讀（Pet.Study.cs）：要有一隻陪
            if (who == null) yield break;
            if (Studying) yield return Item($"陪讀中（剩 {StudyLeft} 分）— 結束", () => EndStudy(false));
            else
            {
                var s = new Forms.ToolStripMenuItem("陪讀");
                s.DropDownItems.Add(Item("25 分鐘", () => StartStudy(25)));
                s.DropDownItems.Add(Item("50 分鐘", () => StartStudy(50)));
                yield return s;
            }
        }

        /// <summary>互動 ▸ 跟她 ▸：對點的那一隻（摸、戳、餵）</summary>
        IEnumerable<Forms.ToolStripItem> MenuWithHer(Companion who, MenuItemMaker Item)
        {
            if (who == null) yield break;
            yield return Item("摸摸頭", () => who.Js("handleClick('pat')"));
            yield return Item("戳一下", () => who.Js("handleClick('poke')"));
            // 餵食（Food.cs）：點的那隻吃；一份 60 Token
            var feed = new Forms.ToolStripMenuItem($"餵她吃點心（{Economy.Fmt(Economy.FeedCost)} Token）");
            foreach (var k in Foods.Menu) { var fid = k.Id; var fi = Item(k.Name, () => Foods.Give(who, fid)); fi.Image = Foods.Icon(fid); feed.DropDownItems.Add(fi); }
            yield return feed;
            // 「會重置嗎？」：Lite 關掉了查 Codex 重置的功能（index.html RESETS_URL），點了沒反應，不列
        }

        /// <summary>叫她出來 ▸：每個角色都能叫（大家平級）。已經站著的打勾、點不了（送走用她的「讓她先回去」）。
        /// 放最上層、和「讓她先回去」同一段（使用者 2026-12-09：收在 互動 ▸ 大家一起 裡找不到）</summary>
        Forms.ToolStripMenuItem MenuCall(Companion who, MenuItemMaker Item)
        {
            var all = Characters().ToList();
            if (all.Count == 0) return null;
            var standing = new HashSet<string>(companions.Values.Select(c => c.Character));
            var call = new Forms.ToolStripMenuItem("叫她出來");
            // 數量不設上限，只提示建議數量（打遊戲時較省資源；超過只提示、不擋）
            var many = standing.Count >= RecommendedCompanions;
            call.DropDownItems.Add(new Forms.ToolStripMenuItem(many ? $"⚠ 已經 {standing.Count} 隻了，建議 {RecommendedCompanions} 隻以內（打遊戲時較省資源）"
                                                                  : $"現在 {standing.Count} 隻・建議 {RecommendedCompanions} 隻以內") { Enabled = false });
            call.DropDownItems.Add(new Forms.ToolStripSeparator());
            var near = who?.Hwnd ?? IntPtr.Zero;
            foreach (var (id, name) in all)
            {
                var cid = id;
                var item = Item(name, () => { EggUserLineup(); CallCompanion(cid, near); });
                if (standing.Contains(id)) { item.Checked = true; item.Enabled = false; }
                call.DropDownItems.Add(item);
            }
            return call;
        }

        /// <summary>互動 ▸ 大家一起 ▸：集合解散、彩蛋（叫她出來在最上層，見 MenuCall）（之後的排排站、開派對、一起睡、鬼抓人也放這裡）</summary>
        IEnumerable<Forms.ToolStripItem> MenuTogether(Companion who, MenuItemMaker Item)
        {
            var all = Characters().ToList();
            // 集合不受限制，一直在；正集合著時多一項「解散」
            var gatherAll = Item("集合！", () => { EggUserLineup(); GatherCompanions(); });
            if (all.Count > RecommendedCompanions) gatherAll.ToolTipText = $"會叫出 {all.Count} 隻，超過建議的 {RecommendedCompanions} 隻（打遊戲時較吃資源）";
            yield return gatherAll;
            if (pageGathering) yield return Item("解散", () => { EggUserLineup(); DismissCompanions(); });
            // 排排站・開派對・一起睡（Pet.Together.cs）：畫面上有人才有；賽跑、彩蛋演著時灰掉
            if (companions.Values.Any(c => c.IsReady))
            {
                var fun = new Forms.ToolStripMenuItem("排排站・開派對・一起睡");
                var line = Item("排排站", () => LineUpAll(who));
                if (companions.Values.Count(c => c.IsReady) < 2) { line.Enabled = false; line.ToolTipText = "要兩隻以上"; }
                fun.DropDownItems.Add(line);
                fun.DropDownItems.Add(Item("開派對", PartyAll));
                fun.DropDownItems.Add(new Forms.ToolStripSeparator());
                fun.DropDownItems.Add(Item("一起睡", SleepAll));
                fun.DropDownItems.Add(Item("叫醒大家", WakeAll));
                if (EggRunning || RaceTrack.Running || RaceTrack.Gathering) fun.Enabled = false;
                yield return fun;
                // 鬼抓人（TagGame.cs）：只在活潑模式，右邊寫「活潑」提醒；玩著時變成「結束鬼抓人」
                if (TagGame.Running) yield return Item("結束鬼抓人", TagGame.Stop);
                else
                {
                    var tag = Item("鬼抓人", () => TagGame.Start(OnScreen().Cast<ITossBody>().ToList(), who));
                    tag.ShortcutKeyDisplayString = "活潑";
                    if (!Modes.IsLively || companions.Values.Count(c => c.IsReady) < 2 || EggRunning || RaceTrack.Running || RaceTrack.Gathering) tag.Enabled = false;
                    yield return tag;
                }
                // 鬥牛（Play.cs，使用者 2026-12-09：和鬼抓人放一起）：要擺籃框、兩隻站在籃框那塊地上；不能玩時點的那隻說為什麼。玩著時變成「結束鬥牛」
                if (Play.DuelRunning) yield return Item("結束鬥牛", Play.StopDuel);
                else
                {
                    var near = (ITossBody)who ?? OnScreen().Cast<ITossBody>().FirstOrDefault();
                    var duelItem = Item("鬥牛", () => { var why = Play.StartDuel(OnScreen().Cast<ITossBody>().ToList(), near); if (why != null) near?.TossJs($"duelSay({Q(why)})"); });
                    duelItem.ShortcutKeyDisplayString = "活潑";
                    if (!Modes.IsLively || companions.Values.Count(c => c.IsReady) < 2 || EggRunning || RaceTrack.Running || RaceTrack.Gathering || TagGame.Running) duelItem.Enabled = false;
                    yield return duelItem;
                }
            }
            // 彩蛋（Pet.Egg.cs）：主角隨機挑，大家先冒煙藏起來，演完再回來。正在演、賽跑中時灰掉
            var egg = Item("召喚彩蛋", () => StartEgg("menu"));
            if (EggRunning || RaceTrack.Running || RaceTrack.Gathering) egg.Enabled = false;
            yield return egg;
        }

        /// <summary>互動 ▸ 玩 ▸：要有一隻來玩（who）。小遊戲、陽台不分模式；器材、球只在活潑模式</summary>
        IEnumerable<Forms.ToolStripItem> MenuPlay(Companion who, MenuItemMaker Item)
        {
            if (who == null) yield break;
            // 小遊戲（Games.cs、games.js）：賽跑會移動大家的視窗，只在活潑模式
            var games = new Forms.ToolStripMenuItem("小遊戲");
            var body = (ITossBody)who;
            foreach (var (gid, gname) in Games.List)
                if (gid != "race" || Modes.IsLively) games.DropDownItems.Add(Item(gname, () => Games.Start(body, gid)));
            yield return games;
            if (Modes.IsLively)
            {
                if (Gears.Specs.Count > 0)
                {
                    // 擺出器材：擺著的打勾，再點一下收起
                    var gear = new Forms.ToolStripMenuItem("擺出器材");
                    foreach (var spec in Gears.Specs) { var gid = spec.Id; gear.DropDownItems.Add(Item(spec.Name, () => Gears.Toggle(gid), Gears.IsPlaced(gid))); }
                    if (Gears.Specs.Any(s => Gears.IsPlaced(s.Id))) { gear.DropDownItems.Add(new Forms.ToolStripSeparator()); gear.DropDownItems.Add(Item("全部收起", Gears.RemoveAll)); }
                    yield return gear;
                }
                yield return Item("丟一顆球下來", Balls.Drop);
                if (Balls.HasLoose) yield return Item("收起球", Balls.RemoveLoose);
            }
            // 逗貓棒（Teaser.cs）：不分模式（陪伴模式原地蹦、活潑模式撲上去）
            yield return Item(Teaser.Out ? "收起逗貓棒" : "拿出逗貓棒", () => Teaser.Toggle(this));
            // 陽台（Balcony.cs）：不分模式
            var balcony = new Forms.ToolStripMenuItem("陽台");
            if (Balconies.Count < Balconies.Max) balcony.DropDownItems.Add(Item("擺一個陽台", Balconies.Add));
            if (Balconies.Count > 0)
            {
                if (Platforms.OnBalcony(body)) balcony.DropDownItems.Add(Item("從陽台下來", () => { Platforms.Leave(body); Toss.Settle(body); }));
                else balcony.DropDownItems.Add(Item("站到陽台上", () => Balconies.PutOn(body)));
                balcony.DropDownItems.Add(new Forms.ToolStripSeparator());
                balcony.DropDownItems.Add(Item("全部收起", Balconies.RemoveAll));
            }
            yield return balcony;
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
