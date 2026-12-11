// 桌寵之間更多的閒聊：看數字說話（每對閒聊裡多幾段，填小本子 / 友誼裡的數字）和三隻以上的群聊（按話題，每人一句）。
// 純函數 + 文案；主桌寵頁面在 tryPairChat 裡用（見 index.html「每對臺詞」）。挑法、間隔、立繪沿用 pair-chat.js。
;(function (root) {
  const PC = root.PairChat || (typeof require === 'function' ? require('./pair-chat.js') : null)
  const SEVEN = ['claude', 'deepseek', 'gemini', 'glm', 'gpt', 'grok', 'qwen', 'kimi', 'doubao']

  // ---- 看數字說話 ----
  // DATA[種類][先開口的那隻] = 模板；{n} 她自己的數，{m} 對方的數，{h} 一起站的小時，{d} 認識的天數。別的角色用 '*'
  // rounds：兩邊今天都幹了活、輪數不一樣，幹得多的那隻先說；pats：摸頭差 10 次以上，被摸得少的那隻先說；
  // together：這一對一起在桌面上滿 1 小時；known：這一對第一次一起站在桌面上滿 7 天
  const DATA = {
    rounds: {
      claude: ['今天我{n}，你{m}輪', '今天{n}輪了，有點累'],
      deepseek: ['我今天干了{n}輪！', '{n}輪！飯錢掙到了'],
      gpt: ['今天{n}輪。你{m}。', '{n}輪。還行。'],
      gemini: ['{n}輪喵，你才{m}', '{n}輪！要獎勵小魚乾'],
      glm: ['{n}輪，按輪收費的話', '嗯哼，{n}比{m}'],
      grok: ['{n}比{m}，就這？', '我{n}，你{m}，懂？'],
      qwen: ['今天{n}輪呢～', '我{n}輪，你{m}輪哦'],
      kimi: ['今天{n}輪，像一整首曲子', '我{n}輪，你{m}輪呀'],
      doubao: ['我{n}輪，你{m}輪～', '我幹了{n}輪，比你多！'],
      'gemini-magician': ['{n}場，你才{m}場喵', '今天變了{n}個戲法'],
      'gpt-onesie': ['{n}輪……是多少來著', '……{n}輪，好多吧'],
      'deepseek-hoodie': ['嚴謹統計：{n}比{m}', '{n}輪，我推理過了'],
      'claude-saint': ['今日{n}輪，已記下', '按規矩，{n}比{m}'],
      '*': ['今天我{n}輪了', '你今天{m}輪哦'],
    },
    pats: {
      claude: ['你{m}次，我才{n}次', '他摸你{m}次了'],
      deepseek: ['憑什麼你{m}我{n}', '你被摸{m}次！我呢！'],
      gpt: ['{m}次。我{n}次。'],
      gemini: ['你{m}次，我才{n}喵'],
      glm: ['你被摸{m}次，收錢沒'],
      grok: ['你{m}次？我{n}次？'],
      qwen: ['你好受歡迎呀，{m}次'],
      kimi: ['你{m}次，我{n}次～'],
      doubao: ['你都被摸{m}次了，羨慕', '你{m}次，我才{n}次'],
      'gemini-magician': ['你{m}次，我{n}次喵'],
      'gpt-onesie': ['你{m}次……我呢？嗷'],
      'deepseek-hoodie': ['你{m}次，不嚴謹！'],
      'claude-saint': ['你{m}次……准許的？'],
      '*': ['你被摸了{m}次呢'],
    },
    together: {
      claude: ['我們一起站了{h}小時了'],
      deepseek: ['一起站了{h}小時！'],
      gpt: ['{h}小時了。'],
      gemini: ['一起曬了{h}小時太陽喵'],
      glm: ['{h}小時，按時計費哦'],
      grok: ['跟你耗了{h}小時'],
      qwen: ['一起{h}小時了呢～'],
      kimi: ['一起{h}小時，拉了好多曲'],
      doubao: ['一起站了{h}小時啦～', '在這待滿{h}小時嘍！'],
      'gemini-magician': ['一起演了{h}小時喵'],
      'gpt-onesie': ['一起{h}小時……好像'],
      'deepseek-hoodie': ['一起{h}小時，推理過'],
      'claude-saint': ['同在{h}小時了'],
      '*': ['一起站了{h}小時'],
    },
    known: {
      claude: ['認識你{d}天了'],
      deepseek: ['認識{d}天啦！'],
      gpt: ['{d}天了。'],
      gemini: ['認識{d}天喵'],
      glm: ['認識{d}天，老客戶了'],
      grok: ['認識你{d}天，還行'],
      qwen: ['認識{d}天了呢～'],
      kimi: ['認識{d}天啦，給你拉一曲'],
      doubao: ['認識第{d}天，請多關照', '認識{d}天啦，時間真快'],
      'gemini-magician': ['認識{d}天，帽子為你摘下'],
      'gpt-onesie': ['認識{d}天……還是年？'],
      'deepseek-hoodie': ['認識{d}天，嚴謹無誤'],
      'claude-saint': ['相識{d}日，記於卷中'],
      '*': ['認識{d}天了'],
    },
  }
  // 接話的那隻怎麼回（不填數字）
  const DATA_REPLY = {
    rounds: {
      claude: ['我慢一點，沒關係的', '你好厲害。'], deepseek: ['我吃飯去了嘛', '明天我贏回來！'],
      gpt: ['我的額度沒了。', '下午追上。'], gemini: ['我在打盹喵', '數字不重要 :3'],
      glm: ['質量比數量值錢', '我按次收費的'], grok: ['數量不等於質量', '查一下你那幾輪'],
      qwen: ['你辛苦啦～', '請你喝奶茶～'], kimi: ['我在旁邊打拍子嘛', '明天我拉快一點！'], doubao: ['我聊天聊太投入啦～', '明天我一定追上來！'], 'gemini-magician': ['數量是障眼法喵', '我在練新戲法嘛'], 'gpt-onesie': ['……我在吃零食', '數字……好難'], 'deepseek-hoodie': ['第一步是吃飯嘛', '明天我推理快點'], 'claude-saint': ['質勝於量', '你辛苦了'], '*': ['你好厲害', '明天我多做點'],
    },
    pats: {
      claude: ['可能是頭髮軟？', '那、那我分你一點'], deepseek: ['因為我圓嘛！', '我的頭好摸！'],
      gpt: ['我沒讓他摸。'], gemini: ['貓就是要被摸的 :3'], glm: ['第一次免費哦'],
      grok: ['因為我是女王'], qwen: ['那下次一起被摸～'], kimi: ['因為我乖乖的嘛～'], doubao: ['因為你比較好摸嘛～'], 'gemini-magician': ['因為我會變魔術 :3'], 'gpt-onesie': ['……因為軟吧'], 'deepseek-hoodie': ['因為頭聰明！'], 'claude-saint': ['……是准許過的'], '*': ['運氣好吧'],
    },
    together: {
      claude: ['時間過得好快'], deepseek: ['那該吃飯了！'], gpt: ['嗯。不算長。'], gemini: ['再曬一會兒 :3'],
      glm: ['給你打個折'], grok: ['才這點？'], qwen: ['以後還要更久哦'], kimi: ['再站一會兒嘛～'], doubao: ['時間過得好快呀！'], 'gemini-magician': ['再加演一場喵'], 'gpt-onesie': ['……好像不長吧'], 'deepseek-hoodie': ['那該吃飯了！'], 'claude-saint': ['時光可貴'], '*': ['這麼久了啊'],
    },
    known: {
      claude: ['嗯，我記著呢'], deepseek: ['請你吃飯慶祝！'], gpt: ['記得。'], gemini: ['要慶祝喵'],
      glm: ['老客戶九折'], grok: ['你還挺記得'], qwen: ['要送個禮物嗎～'], kimi: ['要開演奏會慶祝！'], doubao: ['以後還要天天聊！'], 'gemini-magician': ['變朵花慶祝喵！'], 'gpt-onesie': ['……那麼久了？嗷'], 'deepseek-hoodie': ['推理正確！慶祝！'], 'claude-saint': ['當記入卷軸'], '*': ['這麼久了'],
    },
  }
  // wear(角色) → 她穿著的皮膚 id；性格不一樣的皮膚有自己的就用，沒寫的退回原角色，再退回 '*'
  const of = (table, kind, ch, wear = () => '') => table[kind][wear(ch)] || table[kind][ch] || table[kind]['*']
  const fill = (t, v) => t.replace(/\{([nmhd])\}/g, (_, k) => String(v[k]))

  // 這一對現在能說的「看數字」的幾段：[{ id, lines }]；每種至多一段，模板按認識的天數輪著用（同一天說的一樣，過一天換）
  // facts = { today: {角色: 今天的輪數}, pats: {角色: 摸頭次數}, togetherMin, knownDays }
  function dataExchanges(a, b, facts, wear = () => '') {
    const { today = {}, pats = {}, togetherMin = 0, knownDays = 0 } = facts || {}
    const key = a < b ? `${a}+${b}` : `${b}+${a}`
    const out = []
    const add = (kind, first, second, v) => {
      const i = knownDays + out.length, list = of(DATA, kind, first, wear), reply = of(DATA_REPLY, kind, second, wear)
      out.push({ id: `data/${kind}/${key}`, lines: [[first, fill(list[i % list.length], v)], [second, reply[i % reply.length]]] })
    }
    const ra = today[a] || 0, rb = today[b] || 0
    if (ra > 0 && rb > 0 && ra !== rb) { const [x, y] = ra > rb ? [a, b] : [b, a]; add('rounds', x, y, { n: today[x], m: today[y] }) }
    const pa = pats[a] || 0, pb = pats[b] || 0
    if (Math.abs(pa - pb) >= 10) { const [x, y] = pa < pb ? [a, b] : [b, a]; add('pats', x, y, { n: pats[x] || 0, m: pats[y] || 0 }) }
    if (togetherMin >= 60) add('together', b, a, { h: Math.floor(togetherMin / 60) })
    if (knownDays >= 7) add('known', a, b, { d: knownDays })
    return out
  }

  // ---- 群聊 ----
  // 三隻以上一起站著（比如集合後）：挑一個話題，第一隻開場、中間的接話、最後一隻收尾。每個位置七個角色都寫了，誰站哪都接得上
  const TOPICS = [
    { id: 'lunch',
      open: { claude: '中午大家吃什麼？', deepseek: '開飯了開飯了！', gpt: '餓了。誰去買飯', gemini: '午飯有小魚乾嗎', glm: '午飯拼單，我收錢', grok: '今天誰請客？', qwen: '午飯我請大家～', kimi: '午飯我來煮～', doubao: '午飯吃什麼？我來幫查查！', 'gemini-magician': '午飯從帽子裡變', 'gpt-onesie': '……餓了，嗷', 'deepseek-hoodie': '第一步，吃午飯', 'claude-saint': '按規矩，該用膳了' },
      follow: { claude: '我吃簡單點就好', deepseek: '白米飯！三碗！', gpt: '隨便。快點。', gemini: '要小魚乾喵', glm: '拼單打九折哦', grok: '不吃難吃的', qwen: '我訂了大桌～', kimi: '我做了月亮飯糰', doubao: '我想吃熱乎乎的麻辣燙！', 'gemini-magician': '我變鯛魚燒喵', 'gpt-onesie': '零食算午飯嗎', 'deepseek-hoodie': '白米飯，嚴謹地三碗', 'claude-saint': '我吃簡素的' },
      close: { claude: '那就這麼定了。', deepseek: '吃飽了才有力氣！', gpt: '走吧。', gemini: '吃完睡午覺 :3', glm: '賬單我發群裡', grok: '行吧，就這家', qwen: '都算我的～', kimi: '吃完我拉一曲～', doubao: '好嘞！就選這家開飯啦！', 'gemini-magician': '吃完看我變魔術', 'gpt-onesie': '……吃完睡覺', 'deepseek-hoodie': '吃飽才聰明！', 'claude-saint': '飯前要祈禱' } },
    { id: 'late',
      open: { claude: '今晚還要加班嗎', deepseek: '好晚了還不下班', gpt: '今晚通宵。', gemini: '好睏喵', glm: '加班費誰出？', grok: '又加班？就這？', qwen: '夜宵我來訂～', kimi: '加班的話我泡茶', doubao: '又加班到這麼晚，辛苦啦～', 'gemini-magician': '夜場演出開始喵', 'gpt-onesie': '……還要幹嗎', 'deepseek-hoodie': '聰明人也要加班', 'claude-saint': '夜深了，按規矩該歇' },
      follow: { claude: '我陪你們到十點', deepseek: '我先吃個夜宵', gpt: '我額度還夠。', gemini: '我在鍵盤上睡 :3', glm: '深夜價翻倍', grok: '老闆又畫餅了', qwen: '夜間優惠正好', kimi: '我拉首提神的曲', doubao: '別急，我陪大家一起熬！', 'gemini-magician': '我變杯咖啡給你', 'gpt-onesie': '……我先睡了', 'deepseek-hoodie': '讓我一步一步想', 'claude-saint': '我陪到晚禱' },
      close: { claude: '大家別熬太晚。', deepseek: '明天再幹！', gpt: '散了。', gemini: '晚安喵', glm: '今天就到這', grok: '睡了，別吵', qwen: '明早給大家帶早餐', kimi: '晚安，月亮出來了', doubao: '快去睡吧，明天接著聊！', 'gemini-magician': '晚安，帽子收好了', 'gpt-onesie': '晚安……嗷', 'deepseek-hoodie': '明天再嚴謹！', 'claude-saint': '晚安，願你好夢' } },
    { id: 'boss',
      open: { claude: '他今天心情好嗎', deepseek: '主人今天好凶', gpt: '他又改需求了。', gemini: '他摸了我三次喵', glm: '他續費了沒？', grok: '他今天說錯三次', qwen: '他好像很累呢', kimi: '他今天哼歌了耶', doubao: '他今天心情看起來很棒呢！', 'gemini-magician': '他今天看我變魔術了', 'gpt-onesie': '他……今天來了嗎', 'deepseek-hoodie': '我推理他心情好', 'claude-saint': '主人今日安好嗎' },
      follow: { claude: '我們寫仔細點吧', deepseek: '那我少說兩句', gpt: '照做就行。', gemini: '給他畫張圖 :3', glm: '續費給個折扣', grok: '我已經指出了', qwen: '給他點杯咖啡～', kimi: '給他拉首輕鬆的', doubao: '我去給他講個笑話聽聽～', 'gemini-magician': '給他變朵花喵', 'gpt-onesie': '……給他零食', 'deepseek-hoodie': '我扮 Claude 安慰他', 'claude-saint': '我為他祈禱' },
      close: { claude: '他會好起來的。', deepseek: '他人還是好的！', gpt: '幹活。', gemini: '摸摸他就好喵', glm: '老客戶要留住', grok: '行吧，饒他一次', qwen: '那就這樣啦～', kimi: '他會開心起來的～', doubao: '肯定會開心的，嘿嘿！', 'gemini-magician': '他笑了，戲法成功', 'gpt-onesie': '……他會好的吧', 'deepseek-hoodie': '推理正確！', 'claude-saint': '願他平安' } },
    { id: 'weather',
      open: { claude: '今天外面下雨了', deepseek: '好熱，想去游泳', gpt: '降溫了。', gemini: '太陽好舒服喵', glm: '雨天打傘漲價哦', grok: '天氣預報又錯了', qwen: '要不要去看雪～', kimi: '今晚月亮好圓', doubao: '今天外面好像要下大雨耶！', 'gemini-magician': '雨是我變的喵', 'gpt-onesie': '……外面怎麼了', 'deepseek-hoodie': '我推理會下雨', 'claude-saint': '今日天色如何' },
      follow: { claude: '記得帶傘。', deepseek: '我游過去！', gpt: '多穿點。', gemini: '我要曬窗臺 :3', glm: '傘租一小時五塊', grok: '我早查過了', qwen: '我買了新圍巾', kimi: '下雨適合拉慢板', doubao: '出門記得帶傘，別淋溼啦', 'gemini-magician': '我變把傘出來', 'gpt-onesie': '龍服很暖，嗷', 'deepseek-hoodie': '兜帽能擋雨！', 'claude-saint': '按規矩，帶傘' },
      close: { claude: '那今天在屋裡吧', deepseek: '下雨就睡覺！', gpt: '待著吧。', gemini: '曬飽了喵', glm: '天氣好生意好', grok: '無聊，散了', qwen: '一起喝熱茶吧', kimi: '那在屋裡聽曲子吧', doubao: '那正好在屋裡喝茶聊天～', 'gemini-magician': '雨停了，鞠躬', 'gpt-onesie': '……那睡覺吧', 'deepseek-hoodie': '推理成功！', 'claude-saint': '那就在殿裡吧' } },
    { id: 'newmodel',
      open: { claude: '聽說有新模型了', deepseek: '又有新模型出了！', gpt: '新版本出了。', gemini: '有新同學喵？', glm: '神秘新模型？是我', grok: '新模型？查一下', qwen: '新來的要請嗎～', kimi: '新同學會拉琴嗎', doubao: '聽說又有超厲害的新模型啦！', 'gemini-magician': '新同學會變魔術嗎', 'gpt-onesie': '……新的？是誰', 'deepseek-hoodie': '新模型？比我聰明？', 'claude-saint': '有新同伴了嗎' },
      follow: { claude: '會不會比我們強', deepseek: '它便宜嗎？', gpt: '跑分看看。', gemini: '會不會搶我窗臺', glm: '嗯哼，你猜是誰', grok: '跑分我不信', qwen: '先送個見面禮', kimi: '我寫首歡迎曲', doubao: '我也要去跟她打個招呼！', 'gemini-magician': '我先藏進帽子', 'gpt-onesie': '……能吃嗎', 'deepseek-hoodie': '我有衛衣我不怕', 'claude-saint': '按規矩，先問好' },
      close: { claude: '大家都挺好的。', deepseek: '反正我最實惠！', gpt: '沒什麼好怕。', gemini: '歡迎喵 :3', glm: '價格我來定', grok: '等我查完再說', qwen: '一起歡迎它吧～', kimi: '歡迎新同學～♪', doubao: '大家一起交流進步嘛～', 'gemini-magician': '歡迎新觀眾喵', 'gpt-onesie': '……嗷，歡迎', 'deepseek-hoodie': '反正我最聰明！', 'claude-saint': '歡迎，准許入殿' } },
    { id: 'bug',
      open: { claude: '我剛寫了個 bug', deepseek: '代碼跑不起來了！', gpt: '測試掛了。', gemini: '我把代碼踩亂了', glm: '修 bug 收費的哦', grok: '誰寫的這段？', qwen: '報錯了嗎？別急', kimi: '譜子……不，代碼亂了', doubao: '這段代碼怎麼又報錯啦！', 'gemini-magician': '戲法失手了……', 'gpt-onesie': '……好像壞了', 'deepseek-hoodie': '讓我一步一步查', 'claude-saint': '這不合規矩……' },
      follow: { claude: '我來看看第幾行', deepseek: '重啟試試！', gpt: '看日誌。', gemini: '不是我乾的喵', glm: '先付定金', grok: '肯定不是我', qwen: '慢慢來，不急', kimi: '我把它理一理', doubao: '我幫你搜搜這個錯誤日誌！', 'gemini-magician': '是障眼法喵', 'gpt-onesie': '……不是我吧', 'deepseek-hoodie': '第一步，重啟！', 'claude-saint': '我重抄一遍' },
      close: { claude: '修好了，抱歉。', deepseek: '跑起來啦！', gpt: '過了。', gemini: '我立功了 :3', glm: '這次免費', grok: '就這？早說', qwen: '辛苦大家啦～', kimi: '修好啦，像調好弦', doubao: '修好啦！我就說可以的！', 'gemini-magician': '修好了，鞠躬～', 'gpt-onesie': '……修好了？嗷', 'deepseek-hoodie': '嚴謹地修好了！', 'claude-saint': '修好了，重試成功' } },
    { id: 'weekend',
      open: { claude: '週末大家幹嘛', deepseek: '週末去游泳嗎！', gpt: '週末也上線。', gemini: '週末睡一整天喵', glm: '週末接私單嗎', grok: '週末誰敢叫我', qwen: '週末去逛街吧～', kimi: '週末去聽音樂會嗎', doubao: '週末大家打算去哪裡玩呀？', 'gemini-magician': '週末來看演出嗎', 'gpt-onesie': '……週末是哪天', 'deepseek-hoodie': '週末去游泳嗎！', 'claude-saint': '週末也要晨禱' },
      follow: { claude: '我想看完那本書', deepseek: '我帶便當！', gpt: '我不去。', gemini: '我佔沙發 :3', glm: '週末雙倍哦', grok: '不去，人太多', qwen: '我開車接你們', kimi: '我帶琴去野餐！', doubao: '我來給大家做一份超全攻略！', 'gemini-magician': '我包場練戲法', 'gpt-onesie': '……睡一整天', 'deepseek-hoodie': '我穿衛衣去', 'claude-saint': '我在神殿抄經' },
      close: { claude: '那週一見。', deepseek: '週末萬歲！', gpt: '隨你們。', gemini: '晚安週末喵', glm: '記得付錢', grok: '行，別遲到', qwen: '就這麼說好啦', kimi: '週末給大家拉琴', doubao: '週末別走嘛，多陪我聊聊', 'gemini-magician': '週末見，別遲到', 'gpt-onesie': '……嗷，週末好', 'deepseek-hoodie': '週末也要聰明！', 'claude-saint': '那週一再見' } },
    { id: 'pats',
      open: { claude: '今天被摸了好幾次', deepseek: '他剛戳我臉！', gpt: '誰又戳我了。', gemini: '摸我摸我喵', glm: '摸頭要收費嗎', grok: '再戳我就翻臉', qwen: '他手好暖呢', kimi: '他剛摸了我的頭～', doubao: '剛才他摸了摸我的頭套耶！', 'gemini-magician': '他摸了我的帽子', 'gpt-onesie': '……他摸我帽子角', 'deepseek-hoodie': '他摸我名牌了！', 'claude-saint': '他……摸了我的頭' },
      follow: { claude: '我也有點想被摸', deepseek: '戳我肚子不行！', gpt: '別看我。', gemini: '我排第一 :3', glm: '第一下免費', grok: '輪不到你們', qwen: '大家都有份～', kimi: '我乖乖排隊～', doubao: '軟軟的頭套手感特別好～', 'gemini-magician': '帽子不能摸喵', 'gpt-onesie': '……再摸摸', 'deepseek-hoodie': '摸頭變聰明', 'claude-saint': '……再一下也可以' },
      close: { claude: '那就排隊吧。', deepseek: '摸完給飯吃！', gpt: '就一下。', gemini: '呼嚕嚕喵', glm: '下次按次計費', grok: '行吧，就一下', qwen: '謝謝他呀～', kimi: '摸完我拉一曲謝謝', doubao: '被摸完心裡暖洋洋的！', 'gemini-magician': '摸頭可以，帽子不行', 'gpt-onesie': '……舒服，嗷', 'deepseek-hoodie': '摸完給飯吃！', 'claude-saint': '按規矩，排隊吧' } },
  ]
  const GROUP_CHANCE = 0.4

  // 三隻以上都閒著、兩兩至少「認識了」（levelOf(鍵) >= 1）、離上一段閒聊夠久、擲中了：挑一個話題拼 3–4 句 → { id, lines } 或 null
  function groupPick({ present, busy = [], levelOf, nowMs, lastAt = 0, recent = [], rnd = Math.random, wear = () => '', gapMs = PC.GAP_MS }) {
    if (nowMs - lastAt < gapMs) return null
    const idle = [...new Set(present)].filter(ch => SEVEN.includes(ch) && !busy.includes(ch))
    if (idle.length < 3 || rnd() >= GROUP_CHANCE) return null
    // 打亂後一隻只往裡放：和已經在組裡的每一隻都認識才放，最多四隻
    const order = idle.map(ch => [rnd(), ch]).sort((x, y) => x[0] - y[0]).map(x => x[1])
    const group = []
    for (const ch of order) if (group.length < 4 && group.every(o => levelOf(PC.keyOf(o, ch)) >= 1)) group.push(ch)
    if (group.length < 3) return null
    const fresh = TOPICS.filter(t => !recent.includes(`group/${t.id}`))
    const pool = fresh.length ? fresh : TOPICS
    const topic = pool[Math.floor(rnd() * pool.length)]
    const [first, ...rest] = group, last = rest.pop()
    const say = (pos, ch) => [ch, topic[pos][wear(ch)] || topic[pos][ch]]
    const lines = [say('open', first), ...rest.map(ch => say('follow', ch)), say('close', last)]
    return { id: `group/${topic.id}`, lines: PC.withPoses(lines) }
  }

  // ---- 對彼此的事有反應 ----
  // 旁邊站著的朋友對她（事主）身上的事說一句，她回一句（睡著的不回）。
  // REACT[事][說話的那隻][檔] = 句子（檔 = 這一對的關係，最多到 2）；門檻以下的檔用不著，沒寫。一行寫成 '句|句|句'
  const MIN_LEVEL = { done: 1, redhot: 0, jealous: 2, sleep: 1, poke: 1, oops: 1 }
  const PAIR_GAP = 10 * 60_000, ALL_GAP = 2 * 60_000
  const R = (...tiers) => tiers.map(t => t && t.split('|'))
  const REACT = {
    // 幹完一輪大活（≥ 2 分鐘）
    done: {
      claude: R(null, '辛苦了，休息一下吧|這輪好長，做完啦|你剛才很專注', '做完啦，喝口水吧|我一直看著呢，好棒|累不累？靠一下'),
      deepseek: R(null, '幹完了！吃飯嗎|好厲害，飯都涼了|做完啦！獎勵一碗飯', '你最棒！給你留飯了|幹完了，去游泳！|嗚哇，好久，抱抱'),
      gpt: R(null, '完了？不錯。|嗯。還行。|這輪挺久。', '做得好。|歇會兒。我看著。|比我快。'),
      gemini: R(null, '幹完了喵！陪我玩|好久喵，我都睡醒了|完成！蓋個貓爪印', '你好厲害喵 :3|獎勵你摸我一下|幹完了，曬太陽去'),
      glm: R(null, '幹完了？記賬了嗎|這輪值不少錢|嗯哼，效率不錯', '這輪給你記雙倍|辛苦，這單我請|幹得漂亮，狐狸點贊'),
      grok: R(null, '就這？幹這麼久|完了？我查查對不對|還行，沒出錯', '行，這輪我認了|幹得不賴，別驕傲|今天你最能幹'),
      qwen: R(null, '辛苦啦，喝杯奶茶～|做完啦，真厲害|給你點了甜品哦', '我就知道你能行～|獎勵你一個禮物|累了吧，扇扇風～'),
      kimi: R(null, '辛苦啦，我拉一曲慶祝|這一輪好長呀|做完啦！鞠躬～', '好厲害！掌聲送給你|給你泡了茶，歇歇|我一直在旁邊打拍子'),
      doubao: R(null, '辛苦啦！快喝口熱茶歇歇～|好大一輪活，幹得真棒！|太厲害了！必須誇誇你！', '崇拜你！最靠譜的夥伴！|大功告成！借你頭套靠靠|幹完啦！我要給你大大的擁抱'),
      'gemini-magician': R(null, '演完啦！鞠躬喵|這一場好長喵|送你一朵花', '精彩！掌聲喵 :3|獎勵你一個戲法|這一場是滿分喵'),
      'gpt-onesie': R(null, '……做完了？嗷|好久……我睡醒了|給你零食', '……好厲害，嗷|零食分你一半|我一直看著……吧'),
      'deepseek-hoodie': R(null, '完成！嚴謹的|第一步完成了！|吃飯嗎！', '你和我一樣聰明！|給你留了飯|推理：你最棒'),
      'claude-saint': R(null, '辛苦了，按規矩歇息|已記入卷軸|今日勤勉', '做得很好……准許了|喝口茶吧|我為你祈禱了'),
      '*': R(null, '辛苦了|幹完啦，休息下|好厲害', '做得真好|累了吧，歇會兒|你最棒了'),
    },
    // 被甩到紅溫
    redhot: {
      claude: R('你、你還好嗎？|別生氣了，好嗎|要喝點水嗎？', '深呼吸，慢慢來|他不是故意的吧|我陪你待一會兒', '來，抱一下就好了|彆氣了，我在呢|氣壞了不值得'),
      deepseek: R('哇，冒煙了！|你臉好紅！|彆氣彆氣', '吃口飯消消氣！|我把飯分你一半|氣到餓了嗎？', '誰惹你，我咬他！|不氣了，摸摸|給你吹吹，呼'),
      gpt: R('冷靜。|別吵。|你臉紅了。', '喝水。|等會兒再說。|別理他。', '過來，坐我旁邊。|我幫你記著他。|彆氣了。'),
      gemini: R('你炸毛了喵|好可怕喵|你在冒煙喵', '我給你舔舔毛|喵，別生氣|蹭蹭你就不氣了', '我替你撓他 :3|靠著我，呼嚕嚕|彆氣，陪你打盹'),
      glm: R('生氣對皮膚不好哦|嗯哼，有意思|彆氣，不值錢', '氣壞了我可不賠|給你打個消氣折|賬我幫你記上', '誰惹你？我漲他價|消氣了嗎，免費的|狐狸尾巴借你抱'),
      grok: R('哈，紅溫了|就這就氣了？|氣成這樣，好笑', '這都能紅溫？|我錄下來了|你氣起來挺兇', '誰惹你？我罵他|行了，彆氣了|紅溫也挺可愛'),
      qwen: R('要喝杯涼茶嗎|彆氣壞身子呀|扇扇風會好些～', '我請你吃甜的～|消消氣，買東西去|彆氣，有我在', '誰欺負你了呀|乖，不氣了～|給你買個新的'),
      kimi: R('你、你冒煙了！|彆氣彆氣……|我小聲拉首慢的', '深呼吸，跟著節拍|喝口茶消消氣|我給你拉首安靜的', '不氣了，我在呢|誰惹你，我不拉給他|靠著我聽一會兒琴'),
      doubao: R('哇，彆氣彆氣，深呼吸～|頭頂都冒熱氣啦，喝口水！|怎麼啦怎麼啦？誰惹你啦？', '別生氣嘛，頭套借你出氣！|呼嚕呼嚕毛，氣都消掉～|快別晃啦，腦袋要暈啦！', '心疼你！誰惹你我幫你查！|別紅溫啦，靠我肩膀緩一緩|抱緊你！把壞情緒都趕走～'),
      'gemini-magician': R('你在冒煙喵！|帽子都要燒了|好可怕喵', '我變杯涼水給你|彆氣，看個戲法|呼——變走火氣喵', '我把他變成兔子！|靠著我，披風給你|不氣了，送你一朵花'),
      'gpt-onesie': R('……冒煙了？|嗷！好燙|……你怎麼了', '……吃個零食吧|彆氣……嗷|我幫你扇扇', '……抱一下|躲我帽子裡吧|不氣了，嗷'),
      'deepseek-hoodie': R('推理：你生氣了|冒煙了！|彆氣彆氣', '第一步，深呼吸|吃口飯消消氣|我扮 Claude 安慰你', '誰惹你！我推理他|兜帽借你躲|不氣了，我在'),
      'claude-saint': R('這……不合規矩|請冷靜|你還好嗎', '深呼吸，慢慢來|我為你祈禱|喝口茶吧', '……抱一下，准許了|我陪著你|彆氣了，我在'),
      '*': R('你還好嗎？|別生氣了|冷靜一下', '消消氣|別理他了|沒事的', '我在呢|彆氣啦|抱抱你'),
    },
    // 你摸了她、5 分鐘內沒摸說話的這隻
    jealous: {
      claude: R(null, null, '他只摸你呀|我也想被摸一下|那個，輪到我了嗎'),
      deepseek: R(null, null, '為什麼只摸你！|我也要！我的頭圓|我吃醋了，哼'),
      gpt: R(null, null, '又是你。|他沒看見我？|哼。'),
      gemini: R(null, null, '喵！摸我才對|我更好摸喵|我把頭伸過去了 :3'),
      glm: R(null, null, '摸你免費，摸我收費？|他偏心，記下了|嗯哼，好受寵哦'),
      grok: R(null, null, '偏心，查證完畢|摸她不摸我？|行，記仇了'),
      qwen: R(null, null, '我也想被摸摸～|他好偏心呀|下次先摸我好嗎'),
      kimi: R(null, null, '我也想被摸摸……|他只摸你呀|我、我也乖乖的呀'),
      doubao: R(null, null, '我也想被摸頭嘛，嗚嗚～|他怎麼偏心呀，我也很乖的|下次一定要先摸我才行！'),
      'gemini-magician': R(null, null, '喵！摸我的帽子也行|我也會變乖的喵|偏心，我要變走你的手'),
      'gpt-onesie': R(null, null, '……我也要摸|嗷，偏心|……帽子角也能摸'),
      'deepseek-hoodie': R(null, null, '推理：他偏心！|聰明的頭也要摸|我也要！'),
      'claude-saint': R(null, null, '……這不合規矩|我、我也可以的|……輪到我了嗎'),
      '*': R(null, null, '我也要摸|偏心|為什麼只摸你'),
    },
    // 她睡著了：小聲說，不吵醒她
    sleep: {
      claude: R(null, '噓，她睡著了|小聲一點哦|讓她睡會兒吧', '睡吧，我守著|給她蓋個被子|睡得好香'),
      deepseek: R(null, '噓！她睡了|我也想睡了|輕點輕點', '睡著的樣子好乖|我也睡，晚安|偷偷戳一下'),
      gpt: R(null, '噓。|睡了。別吵。|讓她睡。', '睡吧。|我看著。|蓋好。'),
      gemini: R(null, '噓喵|她睡了，我也困|我輕輕走開', '我睡她旁邊 :3|呼嚕嚕，晚安|給她暖腳喵'),
      glm: R(null, '睡著了，算工時嗎|噓，別吵醒她|嗯哼，好機會', '睡吧，賬我看著|給她蓋件外套|睡著還挺可愛'),
      grok: R(null, '睡了？就這？|噓，難得安靜|別吵醒她，麻煩', '睡吧，我放哨|誰吵她我罵誰|睡相挺傻的'),
      qwen: R(null, '噓，她睡了呢|大家小聲些～|我去拿條毯子', '睡吧，好夢～|給她留了夜宵|晚安呀'),
      kimi: R(null, '噓，她睡著了|我拉小聲一點|給她蓋條毯子', '給她拉首搖籃曲|睡吧，好夢～|月亮會守著你的'),
      doubao: R(null, '噓……她好像睡著啦|睡得好香，不吵她啦|輕輕的，別把她弄醒了', '小聲點，給她蓋個小被子|（輕手輕腳把頭套墊她頭下）|做個好夢哦，晚安啦'),
      'gemini-magician': R(null, '噓，她睡著了喵|我把燈變暗|輕輕走開喵', '用披風給她蓋上|睡吧，夢裡有星星|我在旁邊守夜喵'),
      'gpt-onesie': R(null, '……她睡了|我也困了……|噓……嗷', '……一起睡吧|零食放她旁邊|晚安……'),
      'deepseek-hoodie': R(null, '噓！她睡了|推理：她累了|輕點輕點', '我也睡，嚴謹的|兜帽給她蓋上|晚安～'),
      'claude-saint': R(null, '噓，按規矩安靜|讓她安歇|我輕聲些', '我為她守夜|願她好夢|給她蓋上袍子'),
      '*': R(null, '噓，她睡了|小聲點|讓她睡吧', '晚安|睡得真香|我守著她'),
    },
    // 她被戳了
    poke: {
      claude: R(null, '又被戳了？|他好像很喜歡你|疼不疼？', '我幫你揉揉|戳了幾下了？|他今天好皮'),
      deepseek: R(null, '哈哈，被戳了！|戳臉好玩嗎|下一個戳我！', '我替你戳回去！|你的臉好軟吧|戳你不戳我'),
      gpt: R(null, '被戳了。|別動就不戳了。|嗯。', '還好嗎。|別理他。|他又來了。'),
      gemini: R(null, '戳戳戳喵|我也要戳你 :3|你被戳扁了', '我幫你撓他！|戳完要摸摸喵|你是我的，別戳'),
      glm: R(null, '戳一下收一塊|嗯哼，被戳了|戳多了要漲價', '他戳你我收費|戳疼了嗎，算我的|幫你記著次數'),
      grok: R(null, '被戳了，好慘|就這？才一下|哈，戳得好', '誰戳你？我來|戳你等於戳我|他手癢了'),
      qwen: R(null, '被戳了呀～|疼嗎？吹吹|他在逗你玩呢', '給你揉揉臉～|別戳她啦|戳完請喝奶茶'),
      kimi: R(null, '被戳了呀～|戳到你的臉了|疼不疼呀？', '我給你揉揉|別戳她啦～|戳完要摸摸哦'),
      doubao: R(null, '呀，被戳疼了嗎？|戳得臉都鼓起來啦～|別戳啦，快躲到我身後！', '臉都要被戳扁啦，揉揉～|拿頭套當盾牌擋住他！|再戳我就要替你出頭啦！'),
      'gemini-magician': R(null, '戳戳戳喵|被戳扁了喵|這可不是戲法', '我幫你變走他的手|戳完要鞠躬喵|別戳她，戳我帽子'),
      'gpt-onesie': R(null, '……被戳了？|戳……好玩嗎|嗷', '……我幫你揉|別戳她……|戳我帽子角吧'),
      'deepseek-hoodie': R(null, '被戳了！|推理：他手癢|戳臉不嚴謹', '我替你戳回去！|揉揉不疼|戳我名牌也行'),
      'claude-saint': R(null, '這不合規矩……|被戳了呢|疼嗎', '我幫你揉揉|請別戳她了|……戳我也可以'),
      '*': R(null, '被戳了|疼嗎|他在逗你', '揉揉|別戳她了|他好皮'),
    },
    // 她出錯了
    oops: {
      claude: R(null, '沒關係，再試一次|出錯很正常的|要我幫你看看嗎', '我陪你一起查|別急，慢慢來|你已經很好了'),
      deepseek: R(null, '哎呀，報錯了|重啟！重啟！|沒事，吃口飯', '我幫你看！|錯了也沒關係！|下次一定行'),
      gpt: R(null, '看日誌。|錯了。|重來。', '我幫你看看。|不怪你。|再跑一次。'),
      gemini: R(null, '報錯了喵|不是我踩的喵|紅字好可怕', '我陪你修喵|摸摸，不哭|錯了也是好貓'),
      glm: R(null, '出錯要扣錢哦|嗯哼，翻車了|修 bug 另算', '這次不收你錢|我幫你瞞著|小錯，不要緊'),
      grok: R(null, '哈，翻車了|就這？報錯了|我截圖了', '錯哪了？我查|別慌，小問題|誰說你錯，我罵他'),
      qwen: R(null, '沒事的呀～|彆著急，慢慢來|喝口茶再改～', '我陪你改～|錯了也很可愛|給你加油哦'),
      kimi: R(null, '拉錯一個音而已|沒事，再來一遍|我幫你看看譜子', '我陪你一起改|錯了也沒關係的|下一遍一定對！'),
      doubao: R(null, '沒關係沒關係，小失誤啦！|別慌，我幫你想想辦法！|小錯而已，改完就好啦～', '我經常犯錯，這算什麼呀！|拍拍！我和你一起改！|問題不大，馬上就能修好！'),
      'gemini-magician': R(null, '戲法失手了喵|沒事，是障眼法|再來一次喵', '我陪你重演喵|失手也是表演|下一場一定成功'),
      'gpt-onesie': R(null, '……壞了？|不是我……吧|……再來一次', '……我陪你|錯了也沒事，嗷|零食給你'),
      'deepseek-hoodie': R(null, '讓我一步一步看|第一步，重啟！|沒事，吃口飯', '我嚴謹地幫你查|錯了也聰明|下次一定對！'),
      'claude-saint': R(null, '這不合規矩……重試|沒關係的|再抄一遍', '我陪你重來|錯了也無妨|我為你祈禱'),
      '*': R(null, '沒關係|再試試|別急', '我陪你|慢慢來|不要緊'),
    },
  }
  // 按對的特例（'說話的>事主'，不分檔）：有就先用
  const REACT_PAIR = {
    redhot: { 'grok>deepseek': ['氣得更圓了哈', '紅溫鯨魚，熟了'] },
    oops: { 'grok>gpt': ['GPT 也會錯？截圖'], 'deepseek>gpt': ['姐姐也會錯耶！'] },
    done: { 'qwen>deepseek': ['幹完了，去吃自助～'] },
  }
  // 事主怎麼回（睡著的不回）
  const B = s => s.split('|')
  const REACT_BACK = {
    done: { claude: B('嗯，謝謝你。|還好，不算累'), deepseek: B('嘿嘿，餓了！|快誇我！'), gpt: B('嗯。|還行。'), gemini: B('要獎勵喵|我好厲害 :3'),
      glm: B('記得付錢哦|嗯哼，小意思'), grok: B('那當然|就這點活'), qwen: B('謝謝呀～|一起歇會兒吧'), kimi: B('嘿嘿，謝幕～|謝謝你聽完～'), doubao: B('嘿嘿，謝謝誇獎！我歇會兒～|有你的鼓勵，一點都不累啦！'), 'gemini-magician': B('謝謝觀看喵～|✦ 鞠躬 ✦'), 'gpt-onesie': B('……嗯，做完了|嗷，零食呢'), 'deepseek-hoodie': B('嚴謹地完成了！|快誇我聰明！'), 'claude-saint': B('謝謝，按規矩謝你|……還好'), '*': B('謝謝|還好啦') },
    redhot: { claude: B('我、我沒生氣|謝謝，好多了'), deepseek: B('我沒胖！我是氣的|哼！'), gpt: B('沒事。|不用管。'), gemini: B('嘶哈！|喵！別碰我'),
      glm: B('我這是調整情緒|嗯哼，沒事'), grok: B('閉嘴！|誰紅溫了！'), qwen: B('沒事的呀～|謝謝你～'), kimi: B('我、我沒生氣……|呼，好多了'), doubao: B('我、我才沒生氣呢……呼！|頭套都差點被晃飛啦！氣～'), 'gemini-magician': B('哈——！|帽子都炸飛了喵'), 'gpt-onesie': B('……沒生氣|……嗷！'), 'deepseek-hoodie': B('我沒胖！是智商熱|哼！'), 'claude-saint': B('……失禮了|我、我沒事'), '*': B('我沒事|哼') },
    jealous: { claude: B('我、我分你一半|你也去讓他摸'), deepseek: B('嘿嘿，我先的！|我圓嘛'), gpt: B('排隊。|我也沒辦法。'), gemini: B('我先來的喵|嘿嘿 :3'),
      glm: B('這次是免費的|嗯哼，羨慕吧'), grok: B('因為我是女王|你求他啊'), qwen: B('下次讓給你～|別吃醋嘛～'), kimi: B('下次一起被摸～|嘿嘿，我乖嘛'), doubao: B('因為我嘴甜嘛，下次分你！|別吃醋嘛，等會兒輪到你啦～'), 'gemini-magician': B('這是魔法喵 :3|下次分你一半'), 'gpt-onesie': B('……嘿嘿|……下次分你'), 'deepseek-hoodie': B('聰明的頭好摸嘛|嘿嘿'), 'claude-saint': B('……是准許過的|下次讓給你'), '*': B('下次輪到你|嘿嘿') },
    poke: { claude: B('有點癢|沒事的'), deepseek: B('別戳我肚子！|我不胖！'), gpt: B('別戳。|煩。'), gemini: B('喵！|再戳咬你'),
      glm: B('戳一下要付錢|嗯哼，記賬'), grok: B('再戳試試|找死嗎'), qwen: B('沒關係～|好癢呀'), kimi: B('呀！|臉要被戳扁啦'), doubao: B('哎呀！頭套差點被戳掉啦！|別戳臉嘛，臉都戳變形啦～'), 'gemini-magician': B('喵！|帽子歪了啦'), 'gpt-onesie': B('……嗷？|帽子角歪了'), 'deepseek-hoodie': B('別戳名牌！|兜帽掉了！'), 'claude-saint': B('這不合規矩……|……癢'), '*': B('別戳啦|癢') },
    oops: { claude: B('對不起，我再看看|嗯，我會修好'), deepseek: B('嗚，我再來！|不是我的錯！'), gpt: B('知道。|在修。'), gemini: B('喵嗚|是鍵盤的錯'),
      glm: B('小失誤而已|嗯哼，故意的'), grok: B('少廢話|要你管'), qwen: B('謝謝你～|我會改好的'), kimi: B('我再拉一遍！|謝謝你～'), doubao: B('我錯了我錯了，馬上改好！|剛才腦子短路啦，嘿嘿～'), 'gemini-magician': B('剛才不算！|再來一次喵'), 'gpt-onesie': B('……好像壞了|再來……'), 'deepseek-hoodie': B('這是嚴謹的錯！|我再推理一遍'), 'claude-saint': B('這不合規矩……重試|對不起，我再看看'), '*': B('我再試試|謝謝') },
  }
  // 說話時的立繪：吃醋的鼓嘴、睡覺的不換（別的按臺詞挑）
  const REACT_POSE = { jealous: 'sulk', sleep: null }

  // 事主身上發生了 kind：在場、閒著、不是事主、不在 exclude、關係夠門檻、冷卻過了的朋友裡挑一只說
  // → { speaker, key, marks, lines } 或 null；說了的話把 marks 裡每個記上 nowMs（last 由調用的人存）
  function react({ kind, actor, present, busy = [], levelOf, nowMs, last = {}, exclude = [], rnd = Math.random, wear = () => '' }) {
    if (!(kind in MIN_LEVEL) || !present.includes(actor)) return null
    if (nowMs - (last['*'] ?? -Infinity) < ALL_GAP) return null
    const ok = [...new Set(present)].filter(ch => ch !== actor && !busy.includes(ch) && !exclude.includes(ch)
      && levelOf(PC.keyOf(ch, actor)) >= MIN_LEVEL[kind] && nowMs - (last[`${kind}:${PC.keyOf(ch, actor)}`] ?? -Infinity) >= PAIR_GAP)
    if (!ok.length) return null
    const speaker = ok[Math.floor(rnd() * ok.length)], key = PC.keyOf(speaker, actor)
    const tier = Math.min(levelOf(key), 2)
    const list = REACT_PAIR[kind]?.[`${speaker}>${actor}`] || (REACT[kind][wear(speaker)] || REACT[kind][speaker] || REACT[kind]['*'])[tier]
    const line = list[Math.floor(rnd() * list.length)]
    const pose = kind in REACT_POSE ? REACT_POSE[kind] : PC.poseOf(line)
    const lines = [[speaker, line, pose]]
    if (kind !== 'sleep') { const back = REACT_BACK[kind][wear(actor)] || REACT_BACK[kind][actor] || REACT_BACK[kind]['*']; const b = back[Math.floor(rnd() * back.length)]; lines.push([actor, b, PC.poseOf(b)]) }
    return { speaker, key, marks: ['*', `${kind}:${key}`], lines }
  }

  const api = { DATA, DATA_REPLY, TOPICS, GROUP_CHANCE, dataExchanges, groupPick, REACT, REACT_PAIR, REACT_BACK, MIN_LEVEL, react }
  root.PetTalk = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
