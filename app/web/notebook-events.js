// 小本子第二頁「事」的留言：一件事（notebook-diary.js 記的）→ 朋友在她本子上寫的一塊。全是寫好的模板按條件挑。
// 文字在各角色資料夾 dialogue.json 的 notebook 那一節：eventMsg[種類]（她寫給別人）、eventReply[種類]（她當本子主人時回的）、giftLine；
// '*' 在 _default。空：{n} 數字（天數、輪數、次數）、{fest} 節日名。格式見 characters/對話資料說明.md
// 先按皮膚 id 找，沒寫的退回原角色，再退回 '*'（用戶自己做的角色走 '*'）。
// 設計：docs/superpowers/specs/2026-11-16-notebook-diary-design.md
;(function (root) {
  const FEST_NAMES = { halloween: '萬聖節', christmas: '聖誕節', newyear: '元旦', spring: '春節', lantern: '元宵節', dragonboat: '端午節', midautumn: '中秋節', national: '國慶節' }
  const Dlg = root.Dialogue || (typeof require === 'function' ? require('./dialogue.js') : null)
  let EVENT_MSG = {}, EVENT_REPLY = {}, GIFT_LINE = {}
  // eventMsg：levelup { 1: 認識了, 2: 好朋友, 3: 摯友 }、chat、anniv、busy、reunion、pats { pats, pokes }、fest { 節日: …, '*': 通用 }；eventReply：levelup、anniv
  // giftLine：升到好朋友那天附帶的「送你一隻我的小幫手」（按原角色寫，皮膚走 of() 的退回）
  function load(raw) {
    EVENT_MSG = Dlg.table(raw, 'notebook', 'eventMsg', { depth: 2 })
    EVENT_REPLY = Dlg.table(raw, 'notebook', 'eventReply', { depth: 2 })
    GIFT_LINE = Dlg.table(raw, 'notebook', 'giftLine')
  }

  // 同一件事每次打開一樣：按字符串算個數當種子（和 notebook-friends.js 的一樣）
  function seeded(text) {
    let h = 2166136261
    for (const c of text) { h ^= c.codePointAt(0); h = Math.imul(h, 16777619) >>> 0 }
    return () => { h = (h + 0x6D2B79F5) >>> 0; let t = h; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296 }
  }
  const one = (list, rnd) => list[Math.floor(rnd() * list.length)]
  const of = (table, id, skin) => (skin && table[skin]) || table[id] || table['*']
  const fill = (t, ev) => t.replace(/\{n\}/g, String(ev.n ?? '')).replace(/\{fest\}/g, FEST_NAMES[ev.n] || '節日')

  // 一件事 → { lines: [{ who, text }], quote }。說話的人記原角色 id（字體、名字按原角色）
  function block({ ev, owner, ownerSkin = '', friendSkin = '', level = 0 }) {
    const rnd = seeded(`${ev.day}|${owner}|${ev.friend}|${ev.kind}`)
    const mine = of(EVENT_MSG[ev.kind], ev.friend, friendSkin)
    let list = mine
    if (ev.kind === 'levelup') list = mine[ev.n] || mine[1]
    else if (ev.kind === 'fest') list = mine[ev.n] || mine['*']
    else if (ev.kind === 'pats') list = mine[ev.m === 'pokes' ? 'pokes' : 'pats']
    const lines = [{ who: ev.friend, text: fill(one(list, rnd), ev) }]
    // 好朋友那天多一句送小幫手，排在主人回覆之前。這句用自己的種子（同一串加 |gift）：不動 rnd，舊記錄裡別的句子一字不變
    if (ev.kind === 'levelup' && (ev.gift ?? ev.n === 2)) {
      const giftRnd = seeded(`${ev.day}|${owner}|${ev.friend}|${ev.kind}|gift`)
      lines.push({ who: ev.friend, text: one(of(GIFT_LINE, ev.friend, friendSkin), giftRnd) })
    }
    if (level >= 2 && EVENT_REPLY[ev.kind]) lines.push({ who: owner, text: one(of(EVENT_REPLY[ev.kind], owner, ownerSkin), rnd) })
    return { lines, quote: ev.kind === 'chat' && ev.q ? ev.q : null }
  }

  if (Dlg) { Dlg.nodeRaw(); Dlg.register(load) }   // Node（測試）直接從磁碟讀；頁面等外殼交來角色清單時讀
  const api = { FEST_NAMES, get EVENT_MSG() { return EVENT_MSG }, get EVENT_REPLY() { return EVENT_REPLY }, get GIFT_LINE() { return GIFT_LINE }, block, load }
  root.NotebookEvents = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
