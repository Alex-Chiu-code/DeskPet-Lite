// 小本子第二頁的「事」：這一對升級了、今天聊過、過節、認識整 N 天、她昨天很忙、今天被摸 / 戳得多、隔了好久又碰面。
// 發生的時候記（升級的日期、哪天聊過，事後都算不出來），只記 id、日期、種類和數字（chat 另記當時對方說的那一句，是寫好的臺詞）。
// 純函數；主桌寵頁面調用，存進小本子的存儲（deskpet-lite-notebook / notebook.json）的 events。
// 設計：docs/superpowers/specs/2026-11-16-notebook-diary-design.md
;(function (root) {
  const Friendship = root.Friendship || (typeof require === 'function' ? require('./friendship.js') : null)
  const KINDS = ['levelup', 'chat', 'fest', 'anniv', 'busy', 'pats', 'reunion']
  const KEEP = 60                 // 每本本子留最近這麼多個有事的日子
  const BUSY_ROUNDS = 30, PATS_TODAY = 20, REUNION_DAYS = 7, FEST_WRITERS = 3
  const ANNIV = new Set([7, 30, 100, 365])   // 和第一頁落款一樣：這幾天，加上 100 以後每個 100 的倍數
  const isAnniv = n => n > 0 && (ANNIV.has(n) || (n > 100 && n % 100 === 0))

  // 和 notebook.js 的一樣（這裡不 require 它，免得兩個文件互相引用）
  const pairKey = (a, b) => (a < b ? `${a}+${b}` : `${b}+${a}`)
  const pad = n => String(n).padStart(2, '0')
  const localDay = ms => { const d = new Date(ms); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}` }
  const dayStart = ms => { const d = new Date(ms); return new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime() }
  const daysBetween = (a, b) => Math.round((dayStart(b) - dayStart(a)) / 86_400_000)
  const prevDay = ms => { const d = new Date(ms); return localDay(new Date(d.getFullYear(), d.getMonth(), d.getDate() - 1).getTime()) }

  const idOf = e => `${e.day}|${e.kind}|${e.owner}|${e.friend}`
  const levelOfPoints = p => (Friendship ? Friendship.level(p || 0) : 0)

  // 按日子新的在前；每本本子只留最近 KEEP 個有事的日子
  function tidy(events) {
    const seen = new Set(), out = []
    for (const e of events) if (e && typeof e.day === 'string' && KINDS.includes(e.kind) && e.owner && e.friend && !seen.has(idOf(e))) { seen.add(idOf(e)); out.push(e) }
    out.sort((x, y) => (x.day < y.day ? 1 : x.day > y.day ? -1 : 0))
    const days = {}
    return out.filter(e => { const d = (days[e.owner] = days[e.owner] || new Set()); if (!d.has(e.day)) { if (d.size >= KEEP) return false; d.add(e.day) } return true })
  }
  const withEvents = (store, add) => (add.length ? { ...store, events: tidy([...add, ...(store.events || [])]) } : store)

  // 說完的一段對話：說話的人裡每兩隻，各給對方的本子記一條（同一天同一對只記第一次）
  function recordChat(store, lines, nowMs, { installed = [] } = {}) {
    const ok = new Set(installed), day = localDay(nowMs)
    const who = [...new Set((lines || []).map(([w]) => w).filter(w => ok.has(w)))]
    const add = []
    for (const owner of who) for (const friend of who) {
      if (owner === friend) continue
      const q = lines.find(([w]) => w === friend)?.[1] || ''
      add.push({ day, kind: 'chat', owner, friend, q })
    }
    if (!add.length) return store
    const have = new Set((store.events || []).map(idOf))
    return withEvents(store, add.filter(e => !have.has(idOf(e))))
  }

  // 每分鐘一次（在 Notebook.addMinute 之前：要用到上一次的 pairs[key].last）。按日期、按數字的事在這裡補記
  function tick(store, { nowMs, present = [], friendship = {}, fest = null, installed = [] }) {
    const ok = new Set(installed), day = localDay(nowMs)
    const pairs = { ...(store.pairs || {}) }
    const add = []
    const both = (kind, a, b, more) => { add.push({ day, kind, owner: a, friend: b, ...more }, { day, kind, owner: b, friend: a, ...more }) }
    const points = k => friendship[k]?.points || 0

    for (const k of new Set([...Object.keys(friendship), ...Object.keys(pairs)])) {
      const [a, b] = k.split('+')
      if (!ok.has(a) || !ok.has(b)) continue
      const lv = levelOfPoints(points(k)), p = pairs[k]
      // 升級：沒記過關係的只記下現在的（剛裝新版時不把已有的關係都算成剛升級）
      if (!p || !Number.isFinite(p.lv)) { if (points(k) > 0) pairs[k] = { first: 0, minutes: 0, ...(p || {}), lv } }
      // gift：這一下才成好朋友（越級也算），本子上補一句收到小幫手
      else if (lv > p.lv) { both('levelup', a, b, { n: lv, gift: p.lv < 2 && lv >= 2 }); pairs[k] = { ...p, lv } }
      if (!p) continue
      if (lv >= 1 && p.first && isAnniv(daysBetween(p.first, nowMs))) both('anniv', a, b, { n: daysBetween(p.first, nowMs) })
      if (p.last && present.includes(a) && present.includes(b)) {
        const gap = daysBetween(p.last, nowMs)
        if (gap >= REUNION_DAYS) both('reunion', a, b, { n: gap })
      }
    }

    // 本子主人的朋友：認識了以上，心多的在前
    const friendsOf = owner => Object.keys(friendship)
      .map(k => { const [a, b] = k.split('+'); return { k, other: a === owner ? b : b === owner ? a : null } })
      .filter(x => x.other && ok.has(x.other) && levelOfPoints(points(x.k)) >= 1)
      .sort((x, y) => points(y.k) - points(x.k) || (pairs[y.k]?.minutes || 0) - (pairs[x.k]?.minutes || 0))
      .map(x => x.other)

    const owners = [...ok]
    if (fest) {
      const since = localDay(nowMs - 7 * 86_400_000)
      for (const owner of owners) {
        const done = (store.events || []).some(e => e.kind === 'fest' && e.owner === owner && e.n === fest && e.day > since && e.day !== day)
        if (!done) for (const friend of friendsOf(owner).slice(0, FEST_WRITERS)) add.push({ day, kind: 'fest', owner, friend, n: fest })
      }
    }
    const yesterday = prevDay(nowMs)
    for (const owner of owners) {
      const rec = store.chars?.[owner]
      if (!rec) continue
      const best = friendsOf(owner)[0]
      if (!best) continue
      const rounds = rec.days?.[yesterday] || 0
      if (rounds >= BUSY_ROUNDS) add.push({ day, kind: 'busy', owner, friend: best, n: rounds })
      const t = rec.today
      if (t && t.day === day) {
        const pats = t.pats || 0, pokes = t.pokes || 0
        if (Math.max(pats, pokes) >= PATS_TODAY) add.push({ day, kind: 'pats', owner, friend: best, n: Math.max(pats, pokes), m: pokes > pats ? 'pokes' : 'pats' })
      }
    }

    const have = new Set((store.events || []).map(idOf))
    const out = { ...store, pairs }
    if (!Object.keys(pairs).length) delete out.pairs
    const fresh = add.filter(e => !have.has(idOf(e)))
    return fresh.length || store.events ? { ...out, events: tidy([...fresh, ...(store.events || [])]) } : out
  }

  const eventsOn = (store, owner, day) => (store.events || []).filter(e => e.owner === owner && e.day === day)
  const daysOf = (store, owner) => [...new Set((store.events || []).filter(e => e.owner === owner).map(e => e.day))]
  const mergeEvents = (a, b) => tidy([...(Array.isArray(a) ? a : []), ...(Array.isArray(b) ? b : [])])

  const api = { KINDS, KEEP, recordChat, tick, eventsOn, daysOf, mergeEvents }
  root.NotebookDiary = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
