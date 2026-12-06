// 「新功能」（What's New）：每版的新功能，寫給普通用戶看的短文案——只寫新功能，不寫修了什麼（修復看 CHANGELOG）。
// 更新後桌寵頭頂的卡片（index.html）數條數，設置裡的「新功能」頁（settings.html）列出來。兩個平臺共用，隨包發佈。
// 發版前在最上面加一版（沒有新功能的版本不寫）；QQ 群不寫在這裡，設置頁「新功能」最下面一直有一行（1.3.8 時寫在那一版裡，收起來就看不到了）；go：「去設置 ›」跳到哪個標籤頁、哪個開關（key 是設置頁裡 data-key 的名字）。
// 設計見 docs/superpowers/specs/2026-10-16-whats-new-design.md；測試 tests/whats_new.test.js
;(function (root) {
  const LIST = [
    { version: '1.4.1', items: [
      { icon: '🫘', title: '新角色：豆包', text: '抱著豆包頭套的生活小幫手：紫到青的漸變長髮、側馬尾，話多嘴甜、反應快，出錯了先「我錯了我錯了，嘿嘿」，鬧彆扭時把頭套戴上躲起來。用豆包的模型時（TRAE、DeepSeek Harness、WorkBuddy、OpenCode、Cursor 裡）她來演。她在桌面上時，DeepSeek 偶爾會偷戴她的頭套來冒充……', go: { tab: 'character' } },
      { icon: '🧸', title: '迷你小幫手', text: '她腳邊多了一個 Q 版的自己，跟著她思考、幹活、睡覺、歡呼。兩個 AI 升到「好朋友」時會互送小幫手，送了就一直留在她身邊，最多 6 個圍著她。不想要可以在「角色」頁關掉，或者只顯示她自己的。', go: { tab: 'character', key: 'showMinis' } },
      { icon: '🔭', title: '群星 GPT', text: 'GPT 的新皮膚：觀星者，拿著黃銅小望遠鏡和星圖，腰上一圈星環。右鍵「換角色 → GPT · 群星」。穿著它時，DeepSeek 會趁她不在溜進觀星臺找「鯨魚座」……', go: { tab: 'character' } },
      { icon: '🔌', title: '接入 OpenCode、TRAE、CC GUI', text: 'OpenCode、TRAE（字節的 AI 編程 IDE，國內版）和 CC GUI 裡幹活時她也會跟著動，按當前模型換角色。在「接入 AI」頁點一下就好；TRAE 還要在它的設置 → Hooks 裡打開「已配置的 Hooks」，CC GUI 要完全退出再打開。', go: { tab: 'ai' } },
      { icon: '📊', title: 'Gemini 額度只看 Gemini 的', text: 'Gemini 的額度默認只顯示它自己的 5 小時和本週，排法和 GPT、Claude 一樣；想看 Antigravity 裡 Claude、GPT 模型的額度，在「額度」頁換成「5小時和 Claude/GPT」。關掉 Antigravity 後也接著顯示最後一次的數。', go: { tab: 'quota', key: 'agyQuotaMode' } },
    ] },
    { version: '1.4.0', items: [
      { icon: '🎻', title: '新角色：Kimi', text: '從月亮上來的音樂少女小女僕：銀白長髮、拉小提琴，話多、有點愛做夢，大活幹完謝幕鞠躬。用 Kimi 的模型時（ZCode、WorkBuddy、Cursor 裡，或者 Claude Code 走 Kimi 的接口）她來演。Kimi 在桌面上時，DeepSeek 偶爾會借了她的髮夾和小提琴、舉著紙板月亮來冒充她……', go: { tab: 'character' } },
      { icon: '🔌', title: '接入 Kimi Code', text: 'Kimi Code（月之暗面的命令行編程工具）裡幹活時她也會跟著動，按會話的模型換角色。在「接入 AI」頁點一下 Kimi Code 就好。', go: { tab: 'ai' } },
      { icon: '📖', title: '我們的小本子', text: '右鍵她 →「我們的小本子」，旁邊翻開一本小冊子：一起幹了多少輪、多長時間、最忙的一天，摸了幾次頭、戳了幾下，還有小成就和紀念日。每個角色一本自己風格的本子。翻到第二頁是朋友們的留言，發生過事的日子（升級成好朋友、一起聊過天、過節……）能往回翻。拖本子的邊緣可以整本放大縮小。' },
      { icon: '🥤', title: '久坐、喝水提醒', text: '到點主桌寵伸個懶腰，或者捧著杯子喝口水，提醒你一句，半分鐘後自己收起。間隔可選 30–120 分鐘；她正在幹活時等手上的事停下再說，夜裡不提醒。在「通用」頁打開（默認關）。', go: { tab: 'general', key: 'sitRemind' } },
      { icon: '👻', title: '讓開', text: '她擋住按鈕時，鼠標停在她身上按一下 ⌥（Windows 是 Ctrl）：她變成半透明，鼠標穿過她，直接點後面的東西；鼠標離開她就恢復。' },
      { icon: '🎩', title: '魔術師 Gemini', text: 'Gemini 的新皮膚：小禮帽、短披風、黑白小魔杖，機靈愛讓你猜「哪隻手」，有一整套魔術師口吻的臺詞。右鍵「換角色 → Gemini · 魔術師」。穿著它時，DeepSeek 會偷偷借走她的帽子……', go: { tab: 'character' } },
      { icon: '💬', title: '她們聊得更多了', text: '幾隻桌寵在一起時，每對能聊的話多了好幾倍，會拿真實的數字聊天（今天誰幹得多、認識幾天），三隻以上還會輪流接一個話題；氣泡停得更久，看得出在對話。降智龍崽、Claude 衛衣、聖女、魔術師這幾套性格不同的皮膚，說話也換成各自的口吻。', go: { tab: 'character', key: 'multiPets' } },
    ] },
    { version: '1.3.9', items: [
      { icon: '👯', title: '多桌寵', text: '同時開著幾個 AI（比如 Claude 和 Codex）時，幹活的那幾個各出來一隻，各演各的；你離開 AI 軟件一會兒，幹完活的就先去休息。在「角色」頁打開「幾個 AI 各顯示一隻」，還能固定主桌寵、選她們什麼時候在（幹活時才來，或者程序開著就在）。想熱鬧一下，右鍵「集合！」把每個角色都叫出來排排站，「解散」再送回去（開關關著也能用）。Claude 要分出桌面和終端兩隻，需要在「接入 AI」頁點一次「更新」。', go: { tab: 'character', key: 'multiPets' } },
      { icon: '💞', title: '她們的友誼', text: '一起站在桌面上、一起幹活、前後腳幹完、你先後摸了兩隻的頭，她們都會慢慢親近起來。一起站過的每一對會列在「角色」頁下面的「她們的友誼」裡，最多 10 顆心；漲得不快，也不會往下掉。兩隻都閒著時偶爾會聊兩句，心越多聊得越親近。', go: { tab: 'character' } },
    ] },
    { version: '1.3.8', items: [
      { icon: '😈', title: '新角色：Grok', text: '戴著小王冠、愛查證愛抬槓的哥特小惡魔女王：說話直、敢懟，閒著會把手機懟到你面前「@grok is this true? 真的」。Grok Build 裡幹活時跟著做動作（在「接入 AI」頁接入），別家程序裡用 Grok 模型時也自動換成她。還藏著一個彩蛋：DeepSeek 偷戴她的王冠……', go: { tab: 'character' } },
      { icon: '🔌', title: '接入 Cursor', text: 'Cursor 裡幹活時她也會跟著動：用 Claude 模型演 Claude、GPT 模型演 GPT……換模型她就換人，Cursor 自家的模型由當前角色來演。在「接入 AI」頁點一下 Cursor 就好，新開的對話生效。', go: { tab: 'ai' } },
      { icon: '🃏', title: '換角色窗口', text: '右鍵「換角色…」打開一個大窗口：左邊是這套衣服的大立繪，下面是她的每套衣服和所有角色，鼠標停在卡片上先預覽，點一下就換。改名字、峰谷換裝也在這裡。', go: { tab: 'character' } },
      { icon: '📊', title: '額度條', text: '額度可以換成進度條顯示：每個額度一條，後面是剩餘百分比和重置時間，剩得越少顏色越暖（藍 → 橙 → 紅）。在「額度」頁把「額度顯示樣式」換成「額度條」。', go: { tab: 'quota', key: 'quotaStyle' } },
    ] },
    { version: '1.3.7', items: [
      { icon: '🪭', title: '新角色：Qwen（千問）', text: '溫柔大方的富家千金：大活幹完請你喝奶茶，額度快用完時掏出金卡，閒著會分小禮物給大家。在 Qwen Code 裡用千問模型時自動換成她，也可以在「角色」頁手動選。千問桌面客戶端沒有對外接口，她跟不了它幹活。', go: { tab: 'character' } },
      { icon: '🔌', title: '接入 Qwen Code', text: '阿里的 Qwen Code 命令行也能接了：她會跟著幹活做動作。在「接入 AI」頁點一下 Qwen Code 就好，新開的會話生效。這項接入還沒在真實的 Qwen Code 裡完整測過（幹活時的事件要登錄才能觸發），遇到問題歡迎反饋。', go: { tab: 'ai' } },
      { icon: '⏰', title: '峰谷時段', text: 'DeepSeek、GLM 的額度下面多了一條今天的時間條：紅色高峰、綠色空閒，一眼看出現在貴不貴（嫌看不清可以換成一行文字）。還能在「角色」頁選高峰、空閒各穿哪件衣服，到點她自己換。', go: { tab: 'quota', key: 'peakStyle' } },
      { icon: '🐳', title: 'DeepSeek 新衣服：睡衣、冬裝', text: '兩套新皮膚：雲朵睡衣（更困、更想躺）和鯨魚兜帽冬裝（怕冷、惦記熱乎乎的白飯）。在「角色」頁換上；也可以讓她空閒時段自動換上睡衣。兩套衣服各藏著一個彩蛋：深夜偷穿睡衣的「聖女」Claude，和雪人裡的狐狸。', go: { tab: 'character' } },
      { icon: '😴', title: '新彩蛋', text: '千問在場時偶爾會撞見：DeepSeek 把你交代的活偷偷外包給了千問，自己抱著枕頭睡大覺。點她一下試試？' },
    ] },
    { version: '1.3.6', items: [
      { icon: '📱', title: 'GPT 的新動作', text: '被問「會重置嗎？」時她會查手機，再搖鈴鐺、期待、懷疑或者搖頭。原版和降智龍崽各一套。' },
      { icon: '✨', title: '「新功能」頁', text: '就是這裡。以後每次更新，新加的功能都會寫在這一頁，更新完她也會提醒你來看。' },
    ] },
    { version: '1.3.5', items: [
      { icon: '🔌', title: '插件更新提醒', text: 'DeepSeek Harness 的插件有新版本、或者更新了還沒重開 Harness 時，「接入 AI」頁會寫明怎麼做，她也會提一句。只提醒，不會自己改 Harness 的配置。', go: { tab: 'ai' } },
      { icon: '🎭', title: '自定義角色替別的 AI 演', text: '自己畫的角色可以替 Claude、GPT 這些 AI 演幹活的動作。在角色的 character.json 裡寫 reactTo，用法見倉庫裡的「自定義角色」文檔。' },
    ] },
    { version: '1.3.4', items: [
      { icon: '🐉', title: '降智龍崽皮膚', text: 'GPT 換上龍崽連體服，變成天然呆。穿著它時有專屬彩蛋：DeepSeek 端著白米飯路過，點一下龍崽就聞著飯香爬過來。在「角色」頁給 GPT 換衣服。', go: { tab: 'character' } },
      { icon: '🔤', title: '文字大小單獨調', text: '人調小了，名牌、氣泡、額度的字也能保持看得清：單獨拖「文字大小」滑塊就和人物分開了，點鎖鏈圖標再鎖回去。', go: { tab: 'look' } },
      { icon: '📊', title: '合併顯示各家額度', text: '額度小窗把各家 AI 的額度排成一張表，每家一行，不用來回切角色。', go: { tab: 'quota', key: 'quotaAggregate' } },
    ] },
  ]

  // 去掉開頭的 v 和 - 後面的部分：1.3.6-test.2 按 1.3.6 算
  const base = v => String(v || '').replace(/^v/i, '').split('-')[0]
  const parts = v => base(v).split('.').map(n => parseInt(n, 10) || 0)
  // a 比 b 新（只看正式版本號）
  function newer(a, b) {
    const x = parts(a), y = parts(b)
    for (let i = 0; i < Math.max(x.length, y.length); i++) if ((x[i] || 0) !== (y[i] || 0)) return (x[i] || 0) > (y[i] || 0)
    return false
  }
  // 比 last 新、不比 current 新的版本里的全部條目（從新到舊）；沒有 last（新安裝）就是空的
  function since(list, last, current) {
    if (!last) return []
    return list.filter(v => newer(v.version, last) && !newer(v.version, current)).flatMap(v => v.items)
  }
  // 「新功能」標籤要不要亮紅點
  const unseen = (list, seen, current) => since(list, seen, current).length > 0
  // 設置頁列哪幾版：不比 current 新的前 n 個
  const recent = (list, current, n = 5) => list.filter(v => !newer(v.version, current)).slice(0, n)

  const api = { LIST, base, newer, since, unseen, recent }
  root.WhatsNew = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
