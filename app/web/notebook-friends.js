// 小本子第二頁「朋友們的留言」：朋友在她的本子上寫的話、她的回覆、貼紙、合照、路過插一嘴的。全是寫好的文案按條件挑。
// 按「哪天 | 本子主人 | 寫的人」挑（同一天打開一樣，過一天換），像留言是一天寫一次。主桌寵頁面打開本子時挑好送給面板。
;(function (root) {
  const SEVEN = ['claude', 'deepseek', 'gemini', 'glm', 'gpt', 'grok', 'qwen', 'kimi', 'doubao']

  // ---- 留言的文字：各角色資料夾 dialogue.json 的 notebook 那一節（格式見 characters/對話資料說明.md），'*' 在 _default ----
  //   greet：剛見面 / 認識了，對誰都能說的 { 0: [{ t: [句, 句] }], 1: … }
  //   msg[本子主人]：好朋友 / 摯友時寫給她的 { 2: [{ t: [[誰, 句]…], r: 主人的回覆 }], 3: [{ t: [[誰, 句]…] }] }（像在本子上來回聊）
  //   dataMsg：填數字的留言（只在「認識了」這檔用）：{h} 一起站的小時、{d} 認識的天數
  //   sticker：貼紙（好朋友起，寫的人貼的）；cameo：路過插一嘴（text 說一句，stamp 蓋個章）
  const Dlg = root.Dialogue || (typeof require === 'function' ? require('./dialogue.js') : null)
  let GREET = {}, MSG = {}, DATA_MSG = {}, STICKER = {}, CAMEO = {}
  function load(raw) {
    GREET = Dlg.table(raw, 'notebook', 'greet'); MSG = Dlg.table(raw, 'notebook', 'msg'); DATA_MSG = Dlg.table(raw, 'notebook', 'dataMsg')
    STICKER = Dlg.table(raw, 'notebook', 'sticker'); CAMEO = Dlg.table(raw, 'notebook', 'cameo')
  }
  // 沒到摯友時底下的提示
  const HINT = { 0: '多一起站一會兒，她會寫更多', 1: '再熟一點，她會回你的話', 2: '再好一點，她會在這頁貼照片' }

  // 同一天同樣：按字符串算個數，再用它當種子出一串 0–1 的數
  function seeded(text) {
    let h = 2166136261
    for (const c of text) { h ^= c.codePointAt(0); h = Math.imul(h, 16777619) >>> 0 }
    return () => { h = (h + 0x6D2B79F5) >>> 0; let t = h; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296 }
  }
  const one = (list, rnd) => list[Math.floor(rnd() * list.length)]
  // 輪流：按 seed 洗一次牌，第 i 天用第 i 條（取餘），一輪用完才重複
  function rotate(list, seed, i) {
    const rnd = seeded(seed), order = list.map((_, k) => k)
    for (let k = order.length - 1; k > 0; k--) { const j = Math.floor(rnd() * (k + 1)); [order[k], order[j]] = [order[j], order[k]] }
    const n = Math.max(0, Math.floor(i) || 0)
    return list[order[n % list.length]]
  }
  const of = (table, id, skin) => table[skin] || table[id] || table['*']
  const dateOf = ms => { const x = new Date(ms); return `${x.getMonth() + 1} 月 ${x.getDate()} 日` }

  // 填得上的數字留言（用到的數都有才算）
  function dataLines(writer, facts, skin) {
    const v = { h: Math.floor((facts.minutes || 0) / 60), d: facts.days || 0 }
    return of(DATA_MSG, writer, skin).filter(t => [...t.matchAll(/\{(\w+)\}/g)].every(([, k]) => v[k])).map(t => t.replace(/\{(\w+)\}/g, (_, k) => String(v[k])))
  }

  // 一個朋友在她本子上的那一塊：{ lines: [{ who, text }], sticker, photo: { date } | null, hint }
  // facts = { first: 第一次一起站在桌面上的時間, minutes: 一起站的分鐘, days: 認識的天數, rounds: 主人的總輪數, pats: 主人被摸的次數 }
  // ownerSkin / friendSkin：兩邊穿著的皮膚 id。寫的人穿皮膚換她寫的話，主人穿皮膚換寫給她的、她回的；都是先找皮膚的，沒寫退回原角色。
  // 說話的人照樣記原角色 id（字體、名字按原角色）
  function block({ owner, friend, level, facts = {}, day, ownerSkin = '', friendSkin = '' }) {
    const rnd = seeded(`${day}|${owner}|${friend}`)
    const lv = Math.max(0, Math.min(3, level | 0))
    const lines = []
    const fw = friendSkin || friend, ow = ownerSkin || owner
    const whoOf = w => (w === fw || w === friend ? friend : owner)
    const say = (who, text) => lines.push({ who: whoOf(who), text })
    const turn = facts.days || 0, seed = what => `${owner}|${friend}|${what}`
    const greet = lvl => { for (const t of rotate(of(GREET, friend, friendSkin)[lvl], seed(`greet${lvl}`), turn).t) say(friend, t) }
    const data = () => { const list = dataLines(friend, facts, friendSkin); if (list.length) say(friend, rotate(list, seed('data1'), turn)); return list.length > 0 }
    const msg = (MSG[fw]?.[ow] || MSG[fw]?.[owner] || MSG[friend]?.[ow] || MSG[friend]?.[owner])?.[lv]
    if (lv === 0) greet(0)
    else if (lv === 1) { if (rnd() < 0.5 || !data()) greet(1) }
    else if (!msg) greet(1)   // 自定義角色：沒有寫給她的，用認識了的那幾句
    else if (lv === 2) {
      // 好朋友起不用數字句：只寫一件具體的小事（以前一半概率把數字句拼在前面，兩件事擠一條，讀著彆扭）
      const m = rotate(msg, seed('msg2'), turn)
      for (const [who, t] of m.t) say(who, t)
      if (m.r) say(owner, m.r)
    } else for (const [who, t] of rotate(msg, seed('msg3'), turn).t) say(who, t)
    return {
      lines,
      sticker: lv >= 2 ? one(of(STICKER, friend, friendSkin), rnd) : null,
      photo: lv >= 3 && facts.first ? { date: facts.first } : null,
      hint: lv < 3 ? HINT[lv] : null,
    }
  }

  // 路過插一嘴：至少兩個朋友、其中有好朋友以上時，隔天出現一次；說話的是心最多的那個以外的朋友。friends 按心多到少排
  function cameo({ owner, friends, day, wear = () => '' }) {
    if (!friends || friends.length < 2 || !friends.some(f => f.level >= 2)) return null
    // 隔天：按日期單雙數（和主人的名字錯開，幾本本子不在同一天）
    const [y, mo, da] = String(day).split('-').map(Number)
    const n = Math.round(Date.UTC(y, mo - 1, da) / 86_400_000) + Math.floor(seeded(owner)() * 2)
    if (!Number.isFinite(n) || n % 2) return null
    const rnd = seeded(`${day}|${owner}|cameo`)
    const who = one(friends.slice(1), rnd).id
    return { who, ...one(of(CAMEO, who, wear(who)), rnd) }
  }

  if (Dlg) { Dlg.nodeRaw(); Dlg.register(load) }   // Node（測試）直接從磁碟讀；頁面等外殼交來角色清單時讀
  const api = { SEVEN, get GREET() { return GREET }, get MSG() { return MSG }, get DATA_MSG() { return DATA_MSG }, get STICKER() { return STICKER }, get CAMEO() { return CAMEO },
    HINT, block, cameo, dateOf, rotate, load }
  root.NotebookFriends = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
