// 更新紀錄（DeskPet-Lite）：每版一兩句的超簡略概要。設置的「更新紀錄」頁列出來，更新後桌寵頭頂的卡片數條數。
// 發版前在最上面加一版，同時改根目錄的 VERSION。go：「去設置 ›」跳到哪個標籤頁、哪個開關（key 是設置頁裡 data-key 的名字）。
// DeskPet-Lite 的版本號自己從 0.1.0 算起（原本 CrossPet 1.4.1 的那些更新內容已清掉）
;(function (root) {
  const LIST = [
    { version: '0.11.0', items: [
      { icon: '🥚', title: '彩蛋只找場上的', text: '隨機彩蛋只會從現在站在畫面上的角色裡挑主角，不在場的不會被臨時請出來。' },
      { icon: '🗂️', title: '台詞獨立成檔', text: '每個角色的台詞、配音、互聊、小本子留言都寫在自己資料夾的 dialogue.json，改台詞、加配音不用動程式（寫法見 characters/對話資料說明.md）。' },
      { icon: '💬', title: '和她聊天', text: '角色資料寫了聊天話題的，閒著時偶爾會找你聊：給你幾個話題選，她照你選的回答，有配音就用配音。' },
      { icon: '🚶', title: '走路、跑步立繪', text: '角色畫了走路、跑步的立繪，走動時就換上。' },
    ] },
    { version: '0.10.1', items: [
      { icon: '🤾', title: '工作中也能抓', text: '她在演 AI 工作時被抓起來，也會先演抓取的反應和台詞；放下或落地後回去工作，說回原本那句。' },
      { icon: '🧹', title: '小修正', text: '關掉秘書模式、或在設定裡拿掉她和某家 AI 的連線時，她手上那家的工作馬上收掉，不再算在工作中；鬼抓人、鬥牛不會找正在演 AI 工作的她。' },
    ] },
    { version: '0.10.0', items: [
      { icon: '🏀', title: '鬥牛', text: '右鍵「互動 ▸ 大家一起 ▸ 鬥牛」：兩隻在籃框下 1 對 1，輪流進攻、會蓋火鍋，先進 3 球的贏（活潑模式）。' },
      { icon: '🤾', title: '抓起來的反應', text: '抓著她會晃，轉太快會暈，拋太高會尖叫，在空中接住她會開心，摔太重會喊痛。每個角色說的都不一樣。' },
      { icon: '🏃', title: '鬼抓人更生動', text: '被逼到牆邊會先慌一下、喊一句，再從旁邊衝過去，不會在原地抖。' },
      { icon: '🖱️', title: '工作中也能逗', text: '她在演 AI 工作時，在她身上滾滾輪也會有反應，晃一下又回去工作。' },
      { icon: '🧰', title: '道具只在工作時', text: '主控台、清單這些工作道具只在 AI 工作時才擺出來，被摸、玩遊戲時不會出現。' },
      { icon: '🙋', title: '叫她出來', text: '「叫她出來」移到右鍵選單最上層，和「讓她先回去」放在一起。' },
      { icon: '🎨', title: '新圖示', text: '換上新的程式圖示。' },
    ] },
    { version: '0.9.0', items: [
      { icon: '🎵', title: '音樂台', text: '右鍵「工具 ▸ 音樂台…」播本機音樂，DJ 會報歌名、大家跟著跳；也能跟 Spotify、YouTube 等「正在播放」連動，控制隨機、重複和音量。' },
      { icon: '📝', title: '待辦與倒數', text: '右鍵「工具 ▸ 待辦…」：用星盤挑時間（也能打字、滾滾輪），時間到由你指定的她提醒你；另有倒數計時分頁。' },
      { icon: '🍚', title: '吃飯、催睡', text: '中午、晚上提醒吃飯；深夜到了會催你去睡。', go: { tab: 'general', key: 'mealRemind' } },
      { icon: '🪶', title: '新玩法', text: '逗貓棒、在她身上滾滾輪運球、丟到別隻頭上疊高高（甩太大力會散掉）。' },
      { icon: '🎉', title: '大家一起', text: '右鍵「互動 ▸ 大家一起」：排排站、開派對、一起睡／叫醒大家，活潑模式還能玩鬼抓人。' },
      { icon: '🃏', title: '圖鑑加成', text: '圖鑑收集度提高 Token 獲取，越稀有的卡佔越多，收齊兩倍。' },
      { icon: '📦', title: '設定搬家', text: '設定「進階 ▸ 設定搬家」：設定、待辦、好感度、小本子、錢包打包成一個檔，換電腦或重灌時匯入。', go: { tab: 'general' } },
      { icon: '🧹', title: '小修正', text: '右鍵選單第三層好選了，不會滑過去就收起來。' },
    ] },
    { version: '0.8.0', items: [
      { icon: '🤝', title: '大家平級', text: '沒有主桌寵了，畫面上每一隻都一樣：都能拖、丟、右鍵，招呼和提醒由你最近互動的那隻說。下次打開時，上次在畫面上的都會回到原位。', go: { tab: 'character' } },
      { icon: '✅', title: '畫面上的角色', text: '設置「角色」頁點角色卡片，就能叫她出來或讓她回去；最多 9 隻，超過 4 隻會提醒比較吃資源。換角色視窗換的是打開它的那隻。', go: { tab: 'character' } },
      { icon: '🥚', title: '彩蛋新玩法', text: '彩蛋開演時其他人先躲起來，主角不在畫面上會臨時被叫出來，演完大家回到原位；AI 在工作、賽跑或玩遊戲時不會隨機冒出來。' },
      { icon: '🧹', title: '小修正', text: '全螢幕後她不會再躲到視窗後面；賽跑會把正在走動、玩器材的也找來；額度條的重置時間寫「週一」。' },
    ] },
    { version: '0.7.0', items: [
      { icon: '🍙', title: '餵食與請客', text: '右鍵「互動 ▸ 餵她吃點心」花 60 Token，點心掉下來她走過去吃；活潑模式她們偶爾會帶點心送朋友。' },
      { icon: '🎲', title: '小遊戲', text: '右鍵「玩 ▸ 小遊戲」：猜拳、猜糖果、比大小、骰寶、高低牌，用 Token 下注；活潑模式還有寵物賽跑。' },
      { icon: '🏆', title: '成就', text: 'Token 視窗新的「成就」分頁：七種成就各有銅、銀、金三級，達成直接拿 Token。' },
      { icon: '📖', title: '陪讀', text: '右鍵「玩 ▸ 陪讀」25 或 50 分鐘，她陪你一起專心。' },
      { icon: '⚽', title: '器材更好玩', text: '器材可以拖到任何地方，丟出去會翻滾、落地晃一晃站好；右鍵能水平翻轉。球和點心在角色前面，投進時球會穿過網子。' },
      { icon: '🏰', title: '陽台', text: '右鍵「玩 ▸ 陽台」：最多擺 3 個石頭陽台，可以拖動、拉寬，把她放上去就站在那裡。' },
      { icon: '🧸', title: '小細節', text: '右鍵選單開著時她待在原地；右鍵可以開關「秘書模式」；活潑模式叫夥伴出來，演完出場會自己掉到地上。' },
    ] },
    { version: '0.6.0', items: [
      { icon: '🎈', title: '陪伴／活潑模式', text: '右鍵「模式」切換：陪伴安安靜靜，活潑會自己走動、站在視窗上、跟別隻互動，還會吃醋、撒嬌。' },
      { icon: '🛝', title: '遊樂器材', text: '右鍵「玩 ▸ 擺出器材」：溜滑梯、鞦韆、蹺蹺板、彈跳床、籃框、足球門，換上星月公主風的正式美術。也可以丟一顆球下來給她們踢。' },
      { icon: '🪙', title: 'Token', text: '右鍵「Token…」：顯卡掛機賺 Token、升級超頻、抽卡收集圖鑑。秘書在工作時賺兩倍。' },
      { icon: '🎨', title: '跟著角色配色', text: '設置、換角色、Token 視窗和右鍵選單用目前角色的顏色；設置頁分頁重整、說明收進「?」。可換回原本的暖色。', go: { tab: 'look' } },
    ] },
    { version: '0.5.0', items: [
      { icon: '🔗', title: '連線與秘書', text: '設定新的「連線」頁：每個角色連哪幾家 AI、要不要當秘書。在場的秘書演那家的工作，小本子和好感度也跟著她累積；沒秘書在場時會叫一位來代班。', go: { tab: 'character' } },   // 連線頁後來併進「角色」頁
      { icon: '✨', title: '換圖更俐落', text: '待機換圖改成瞬間切換，不再透明閃一下。' },
    ] },
    { version: '0.4.0', items: [
      { icon: '📐', title: '邊邊角角都能放', text: '對話框碰到螢幕邊會自己縮進來；她可以擺到任何角落，拖出螢幕外會滑回來。' },
      { icon: '🧲', title: '貼邊檔位', text: '「要拉多外面才貼」有四檔：靠近就貼、碰到邊、超出 1/4、超出一半。', go: { tab: 'general', key: 'edgeDock' } },
      { icon: '🪟', title: '站在工作列上', text: '腳可以踩到工作列，名牌退到工作列底下；全屏時腳踩螢幕底。' },
    ] },
    { version: '0.3.0', items: [
      { icon: '💬', title: '角色風格對話框', text: '照 DeskPet 動畫版：每個角色自己的顏色、形狀和小裝飾，字多留久一點，時間到自己收起。可換回原版。', go: { tab: 'look' } },
      { icon: '🗂️', title: '設定重新分類', text: '「通用」分成基本、拖曳與丟出去、陪伴與提醒、效能、進階。' },
    ] },
    { version: '0.2.0', items: [
      { icon: '🥏', title: '丟出去', text: '甩一下放手，她照力道滑出去、撞牆反彈、撞開別隻，東倒西歪再站穩。地面材質、反彈或貼邊都能選。', go: { tab: 'general', key: 'toss' } },
    ] },
    { version: '0.1.0', items: [
      { icon: '🈶', title: '繁體介面', text: '預設繁體，「通用」裡一鍵切简体。', go: { tab: 'general' } },
      { icon: '🔒', title: '自己的版本', text: '能和 CrossPet 同時開；拿掉對外回報與自動更新，快捷鍵 Ctrl+Alt+L。' },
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
