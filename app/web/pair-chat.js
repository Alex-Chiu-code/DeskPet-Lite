// 多桌寵的每對臺詞：兩隻都在場、都閒著時偶爾一問一答（也有 A → B → A 三句的），按這一對的心數（0–10 顆）分三檔說不同的話。
// 純函數 + 臺詞數據；主桌寵頁面按 FRIEND_TICK 調 pick，挑中了就讓兩隻先後說（見 index.html「每對臺詞」）。
// 穿著皮膚時按皮膚換臺詞（SKIN_PAIRS / COMBOS / OUTFITS），說話時按臺詞換一張合適的立繪（poseOf）。
;(function (root) {
  // 同一場裡兩段對話至少隔這麼久；每次檢查時再按 CHANCE 擲一次，別一到點就說
  const GAP_MS = 8 * 60_000
  const CHANCE = 0.35
  // 第二句隔多久接上（舊的固定值，關係升級之外不再用；見 replyAfter）
  const REPLY_MS = 3500
  // 氣泡停多久：按字數，最少 12 秒、最多 20 秒（用戶反饋：沒留意就演完了）
  const bubbleMs = text => Math.min(20000, Math.max(12000, 12000 + Math.max(0, [...String(text || '')].length - 6) * 600))
  // 下一隻等前一句顯示一陣（字多的久一點）再接話：前一句還在，兩個氣泡同時在
  const replyAfter = text => 4000 + Math.min([...String(text || '')].length, 14) * 100
  // 一段的時間表：[{ who, text, pose, at, ms }]，at 從 0 起
  function schedule(lines) {
    let at = 0
    return lines.map(([who, text, pose, fx], i) => {
      if (i) at += replyAfter(lines[i - 1][1])
      return { who, text, pose, fx, at, ms: bubbleMs(text) }
    })
  }
  // 0–3 顆心客氣生疏，4–7 顆熟絡，8–10 顆很親密
  const tierOf = hearts10 => hearts10 >= 8 ? 2 : hearts10 >= 4 ? 1 : 0

  // ---- 臺詞資料 ----
  // 都在各角色資料夾的 dialogue.json 的 pairChat 那一節（格式見 characters/對話資料說明.md）：
  //   pairs：每一對 { '甲+乙'（按字母序）: 三檔（0–3 顆心生疏、4–7 熟絡、8–10 親密），每檔若干段，每段 [[誰, 說什麼(, 立繪)], …] }，寫在哪一隻的資料夾都行
  //   skinPairs：性格不一樣的皮膚，穿著這套時她所在的每一對整套換成這裡的 { 對方: 三檔 }（對方常接著她的道具、口吻說，所以兩邊一起換）
  //   skinPairsWith：同上，反過來寫在對方的資料夾 { 皮膚: 三檔 }（新角色把「別人的皮膚和她」也寫在自己那份，不用改別人的檔）
  //   combos：兩邊都穿著特定的衣服時專門寫的（優先）{ '甲穿的+乙穿的': 三檔 }（皮膚 id，沒穿皮膚就是角色 id）
  //   outfitReplies：只是換裝的皮膚：原版臺詞照用，每檔多一段「對方誇新衣服 → 她按這套衣服回一句」；praise：她怎麼誇別人的新衣服
  //   levelUp：一對剛升到 認識了 / 好朋友 / 摯友 時她說的 [{ text, pose }]（對誰都說這句，換上 pose 那張立繪，程序在她身邊飄一圈心）
  //   _default 的 generic / timed / pats：任何兩隻都能說的通用對話、時段對話、互相摸頭
  const Dlg = root.Dialogue || (typeof require === 'function' ? require('./dialogue.js') : null)
  let LINES = {}, SKIN_PAIRS = {}, COMBOS = {}, OUTFITS = {}, PRAISE = {}, LEVEL_LINES = {}, LEVEL_POSES = {}, GENERIC = [[], [], []], TIMED = {}, PATS = [[], [], []]
  function load(raw) {
    LINES = Dlg.pairTable(raw, 'pairChat', 'pairs')
    SKIN_PAIRS = Dlg.table(raw, 'pairChat', 'skinPairs')
    for (const folder of Object.keys(raw || {})) for (const [skin, tiers] of Object.entries(raw[folder]?.pairChat?.skinPairsWith || {}))
      (SKIN_PAIRS[skin] = SKIN_PAIRS[skin] || {})[folder] = tiers
    COMBOS = Dlg.pairTable(raw, 'pairChat', 'combos')
    OUTFITS = Dlg.table(raw, 'pairChat', 'outfitReplies')
    PRAISE = Dlg.table(raw, 'pairChat', 'praise')
    LEVEL_LINES = {}; LEVEL_POSES = {}
    for (const [w, list] of Object.entries(Dlg.table(raw, 'pairChat', 'levelUp'))) {
      LEVEL_LINES[w] = list.map(Dlg.textOf); LEVEL_POSES[w] = list.map(x => (x && x.pose) || null)
    }
    GENERIC = Dlg.shared(raw, 'pairChat', 'generic') || [[], [], []]
    TIMED = Dlg.shared(raw, 'pairChat', 'timed') || {}
    PATS = Dlg.shared(raw, 'pairChat', 'pats') || [[], [], []]
  }

  // ---- 關係升級 ----
  // 一對剛升到新的關係（認識了 / 好朋友 / 摯友）：兩隻各說一句（levelUp），程序在她身邊飄一圈心（friend_up 特效）。
  // 在場又都閒著的幾對裡，有沒有升了級還沒演的：levelOf(鍵) 現在的關係，shownOf(鍵) 演過的最高關係。
  // 有就返回 { key, level, lines }（一下升了好幾檔只演最高那檔），誰先說隨機。lines 每項是 [誰, 臺詞, 立繪, 特效]
  function levelUp({ present, busy = [], levelOf, shownOf, wear = () => '', rnd = Math.random }) {
    const idle = [...new Set(present)].filter(ch => !busy.includes(ch))
    for (let i = 0; i < idle.length; i++) for (let j = i + 1; j < idle.length; j++) {
      const key = keyOf(idle[i], idle[j]), level = levelOf(key) || 0
      if (!LINES[key] || level <= (shownOf(key) || 0)) continue
      const as = ch => LEVEL_LINES[wear(ch)] ? wear(ch) : ch
      const line = ch => [ch, LEVEL_LINES[as(ch)][level - 1], LEVEL_POSES[as(ch)][level - 1], 'friend_up']
      const [a, b] = rnd() < 0.5 ? [idle[i], idle[j]] : [idle[j], idle[i]]
      return { key, level, lines: [line(a), line(b)] }
    }
    return null
  }

  // 說這句時換成什麼立繪（6 秒後回去）：寫了第三項就用它，否則按字面挑；挑不出來就不換
  function poseOf(text) {
    if (/胖/.test(text)) return 'puffed'
    if (/[！～]|嘿嘿|:3/.test(text)) return 'happy'
    if (/？/.test(text)) return 'listening'
    return null
  }
  const withPoses = lines => lines.map(([who, text, pose]) => [who, text, pose === undefined ? poseOf(text) : pose])

  // 兩個角色 id → 鍵（和 friendship.js 的 pairKey 一樣）
  const keyOf = (a, b) => a < b ? `${a}+${b}` : `${b}+${a}`

  // 這一對、這一檔能說的幾段：{ id, lines }。wear(角色) → 她穿的皮膚 id（沒穿是 ''）
  function exchanges(a, b, tier, wear, rnd) {
    const wa = wear(a) || a, wb = wear(b) || b
    const combo = COMBOS[keyOf(wa, wb)]
    if (combo) return combo[tier].map((lines, i) => ({ id: `${keyOf(wa, wb)}/${tier}/${i}`, lines }))
    const own = SKIN_PAIRS[wa]?.[b] ? [wa, b] : SKIN_PAIRS[wb]?.[a] ? [wb, a] : null
    const list = own ? SKIN_PAIRS[own[0]][own[1]][tier].map((lines, i) => ({ id: `${own[0]}+${own[1]}/${tier}/${i}`, lines }))
      : LINES[keyOf(a, b)][tier].map((lines, i) => ({ id: `${keyOf(a, b)}/${tier}/${i}`, lines }))
    // 換裝的：對方誇一句，她按衣服回（兩邊都換裝就各算一段）
    for (const [ch, w, other, wo] of [[a, wa, b, wb], [b, wb, a, wa]]) {
      const replies = OUTFITS[w]
      if (replies && PRAISE[wo]) list.push({ id: `${w}+${wo}/outfit`, lines: [[other, PRAISE[wo]], [ch, replies[Math.floor(rnd() * replies.length)]]] })
    }
    return list
  }

  // ---- 通用對話（像 AIC 的「*」）：不指定角色，任何兩隻都能說，自訂角色也能參加。0 / 1 是兩個人（說的時候隨機誰先）----
  // 也按心數分三檔（生疏、熟絡、親密），好感解鎖照舊
  // 時段對話（timed）：早上 5–11 點、晚上 21–2 點、深夜 0–5 點；在那個時段併進通用的候選，不分檔
  const slotsOf = hour => [
    ...(hour >= 5 && hour < 11 ? ['morning'] : []),
    ...(hour >= 21 || hour < 2 ? ['night'] : []),
    ...(hour < 5 ? ['late'] : []),
  ]
  // 這一對能說的通用段：{ id, lines }（誰先說隨機）
  function generic(a, b, tier, hour, rnd) {
    const who = rnd() < 0.5 ? [a, b] : [b, a]
    const fill = lines => lines.map(([i, text]) => [who[i], text])
    return [
      ...GENERIC[tier].map((lines, i) => ({ id: `any/${tier}/${i}`, lines: fill(lines) })),
      ...slotsOf(hour).flatMap(s => (TIMED[s] || []).map((lines, i) => ({ id: `time/${s}/${i}`, lines: fill(lines) }))),
    ]
  }
  // 有專屬臺詞的一對：這麼多機會說專屬的，其餘說通用的（AIC 是 70%）
  const OWN_SHARE = 0.7

  // ---- 互相摸頭（活潑模式擲骰，像 AIC）：要「認識了」才會；[摸的人說, 被摸的說]，按心數分檔 ----
  function patLines(a, b, tier, rnd) {
    const list = PATS[tier], [x, y] = list[Math.floor(rnd() * list.length)]
    return [[a, x, 'happy'], [b, y, 'pat']]
  }

  // 挑一段：present 在場的角色，busy 正在幹活的角色，hearts10(鍵) → 這一對的心數（0–10），wear(角色) → 穿的皮膚，
  // lastAt 上次說的時間，recent 最近說過的段 id 不重複，rnd 隨機數（測試用）。返回 { key, tier, id, lines: [[誰, 說什麼, 立繪或 null]] }
  // extra(a, b, tier) → [{ id, lines }]：別處給的候選（pet-talk.js 的看數字說話），並進這一對這一檔
  // gapMs、chance：和上一段至少隔多久、這次擲多少（活潑、陪伴模式由總管頁給；不給是原本的 8 分鐘、35%）。hour：現在幾點（時段對話；不給按 nowMs）
  // 任何兩隻都能聊：有專屬臺詞的一對 OWN_SHARE 機會說專屬的（含 extra），其餘和沒有專屬臺詞的（自訂角色）說通用的
  // ownShare：有專屬臺詞時說專屬的機會（不給是 OWN_SHARE；1 = 只說專屬的，不擲）
  function pick({ present, busy = [], hearts10, wear = () => '', nowMs, lastAt = 0, recent = [], rnd = Math.random, extra, gapMs = GAP_MS, chance = CHANCE, hour, ownShare = OWN_SHARE }) {
    if (nowMs - lastAt < gapMs) return null
    const idle = [...new Set(present)].filter(ch => !busy.includes(ch))
    const pairs = []
    for (let i = 0; i < idle.length; i++) for (let j = i + 1; j < idle.length; j++) pairs.push([idle[i], idle[j]])
    if (!pairs.length || rnd() >= chance) return null
    const [a, b] = pairs[Math.floor(rnd() * pairs.length)]
    const key = keyOf(a, b), tier = tierOf(hearts10(key) || 0)
    const own = LINES[key] ? [...exchanges(a, b, tier, wear, rnd), ...(extra ? extra(a, b, tier) : [])] : []
    const useOwn = own.length > 0 && (ownShare >= 1 || rnd() < ownShare)
    const all = useOwn ? own : generic(a, b, tier, hour ?? new Date(nowMs).getHours(), rnd)
    const fresh = all.filter(x => !recent.includes(x.id))
    const pool = fresh.length ? fresh : all
    const got = pool[Math.floor(rnd() * pool.length)]
    return { key, tier, id: got.id, lines: withPoses(got.lines) }
  }

  if (Dlg) { Dlg.nodeRaw(); Dlg.register(load) }   // Node（測試）直接從磁碟讀；頁面等外殼交來角色清單時讀
  const api = { get LINES() { return LINES }, get SKIN_PAIRS() { return SKIN_PAIRS }, get COMBOS() { return COMBOS }, get OUTFITS() { return OUTFITS },
    get PRAISE() { return PRAISE }, get LEVEL_LINES() { return LEVEL_LINES }, get LEVEL_POSES() { return LEVEL_POSES }, get GENERIC() { return GENERIC },
    get TIMED() { return TIMED }, get PATS() { return PATS }, load, OWN_SHARE, pick, levelUp, poseOf, withPoses, tierOf, keyOf, slotsOf, generic, patLines, GAP_MS, CHANCE, REPLY_MS, bubbleMs, replyAfter, schedule }
  root.PairChat = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
