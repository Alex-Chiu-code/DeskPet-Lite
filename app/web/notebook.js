// 她的小本子：你和她的相處記錄（輪數、時長、摸頭、小成就……只記數字和日期，不記對話內容）。
// 純函數；只由主桌寵頁面調用並存進 localStorage（deskpet-lite-notebook），外殼另存一份 notebook.json。
// 設計：docs/superpowers/specs/2026-11-08-notebook-design.md
;(function (root) {
  const Friendship = root.Friendship || (typeof require === 'function' ? require('./friendship.js') : null)
  const Diary = root.NotebookDiary || (typeof require === 'function' ? require('./notebook-diary.js') : null)
  const DAY = 86_400_000
  // 按天的輪數只留最近這麼多天（算「最忙的一天」用；最忙那天另外記著，刪了也不丟）
  const KEEP_DAYS = 60
  const KINDS = ['pats', 'pokes', 'angry']
  const LEVEL_NAMES = ['剛見面', '認識了', '好朋友', '摯友']

  // 小成就：順序就是檢查順序。label 是面板上的一行，line 是達成時她說的通用臺詞（character.json 的 milestones 可以覆蓋）
  const MILESTONES = {
    days7: { label: '認識 7 天', line: '認識一個星期啦，以後也請多關照～' },
    days30: { label: '認識 30 天', line: '認識一個月了呢！' },
    days100: { label: '認識 100 天', line: '一百天了！謝謝你一直在。' },
    days365: { label: '認識一週年', line: '一週年快樂！明年也一起吧。' },
    round1: { label: '第 1 輪活', line: '第一輪活幹完啦！' },
    round100: { label: '第 100 輪活', line: '一起幹了 100 輪啦！' },
    round1000: { label: '第 1000 輪活', line: '1000 輪了……我們真能幹。' },
    busy50: { label: '一天干了 50 輪', line: '今天干了 50 輪，歇會兒吧？' },
    night: { label: '凌晨 {h} 點還在陪你', line: '都凌晨 {h} 點了，早點睡呀。' },
    pats100: { label: '摸頭 100 次', line: '已經被摸了 100 次頭了……' },
    friend: { label: '第一次有了好朋友', line: '我有好朋友啦！' },
  }
  const DAYS_AT = { days7: 7, days30: 30, days100: 100, days365: 365 }
  const ROUNDS_AT = { round1: 1, round100: 100, round1000: 1000 }

  function localDay(ms) {
    const d = new Date(ms)
    const pad = n => String(n).padStart(2, '0')
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`
  }
  // 本地日期那天的 0 點（跨夏令時也按日曆日算）
  const dayStart = ms => { const d = new Date(ms); return new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime() }
  const daysBetween = (fromMs, toMs) => Math.round((dayStart(toMs) - dayStart(fromMs)) / DAY)
  const addDays = (ms, n) => { const d = new Date(ms); return new Date(d.getFullYear(), d.getMonth(), d.getDate() + n).getTime() }

  function empty(nowMs) {
    return { v: 1, installedAt: 0, liveSince: nowMs, backfilled: false, chars: {} }
  }
  function blank() {
    return { firstMet: 0, minutes: 0, rounds: 0, workMs: 0, longestMs: 0, busiest: null, days: {},
      pats: 0, pokes: 0, angry: 0, before: 0, lastTs: 0, lastEnd: 0, nightHour: null, milestones: {} }
  }
  const recOf = (store, ch) => ({ ...blank(), ...((store.chars || {})[ch] || {}) })
  const put = (store, ch, rec) => ({ ...store, chars: { ...(store.chars || {}), [ch]: rec } })
  const meet = (rec, ms) => (rec.firstMet && rec.firstMet <= ms ? rec.firstMet : ms)

  function recordRound(store, ch, startMs, endMs) {
    const rec = recOf(store, ch)
    if (store.installedAt && startMs < store.installedAt) return put(store, ch, { ...rec, before: rec.before + 1 })
    const ms = Math.max(0, endMs - startMs)
    const day = localDay(endMs)
    let days = { ...rec.days, [day]: (rec.days[day] || 0) + 1 }
    const keys = Object.keys(days).sort()
    if (keys.length > KEEP_DAYS) for (const k of keys.slice(0, keys.length - KEEP_DAYS)) delete days[k]
    const busiest = !rec.busiest || days[day] > rec.busiest.rounds ? { date: day, rounds: days[day] } : rec.busiest
    return put(store, ch, {
      ...rec, firstMet: meet(rec, startMs), rounds: rec.rounds + 1, workMs: rec.workMs + ms,
      longestMs: Math.max(rec.longestMs, ms), days, busiest, lastEnd: Math.max(rec.lastEnd, endMs),
    })
  }

  const pairKey = (a, b) => (a < b ? `${a}+${b}` : `${b}+${a}`)
  // 在桌面上的一分鐘：每隻 +1；同時在場的每一對也 +1（第二頁「一起站了多久」「第一次一起」）
  function addMinute(store, chars, nowMs) {
    let out = store
    const list = [...new Set(chars || [])]
    for (const ch of list) {
      const rec = recOf(out, ch)
      out = put(out, ch, { ...rec, firstMet: meet(rec, nowMs), minutes: rec.minutes + 1 })
    }
    if (list.length < 2) return out
    const pairs = { ...(out.pairs || {}) }
    for (let i = 0; i < list.length; i++) for (let j = i + 1; j < list.length; j++) {
      const key = pairKey(list[i], list[j]), p = pairs[key] || { first: nowMs, minutes: 0 }
      pairs[key] = { ...p, first: Math.min(p.first || nowMs, nowMs), minutes: (p.minutes || 0) + 1, last: nowMs }
    }
    return { ...out, pairs }
  }

  function bump(store, ch, kind, nowMs) {
    if (!KINDS.includes(kind)) return store
    const rec = recOf(store, ch)
    // 今天的摸 / 戳次數（第二頁「今天被摸了好多次」用）：換天從 0 數
    const day = localDay(nowMs), t = rec.today && rec.today.day === day ? rec.today : { day, pats: 0, pokes: 0 }
    const today = kind === 'angry' ? rec.today : { ...t, [kind]: t[kind] + 1 }
    return put(store, ch, { ...rec, firstMet: meet(rec, nowMs), [kind]: rec[kind] + 1, ...(today ? { today } : {}) })
  }

  // 看有沒有新達成的小成就；日期：認識 N 天按 firstMet 往後數，其餘按 nowMs（這一輪結束 / 這次摸頭的時刻）
  function checkMilestones(store, ch, nowMs, opts) {
    const rec = recOf(store, ch)
    const got = { ...rec.milestones }
    const reached = []
    let nightHour = rec.nightHour
    const hit = (id, date) => { if (!got[id]) { got[id] = date; reached.push(id) } }
    if (rec.firstMet) for (const [id, n] of Object.entries(DAYS_AT)) if (daysBetween(rec.firstMet, nowMs) >= n) hit(id, localDay(addDays(rec.firstMet, n)))
    for (const [id, n] of Object.entries(ROUNDS_AT)) if (rec.rounds >= n) hit(id, localDay(nowMs))
    if ((rec.days[localDay(nowMs)] || 0) >= 50) hit('busy50', localDay(nowMs))
    if (rec.lastEnd && !got.night) {
      const h = new Date(rec.lastEnd).getHours()
      if (h < 5) { nightHour = h; hit('night', localDay(rec.lastEnd)) }
    }
    if (rec.pats >= 100) hit('pats100', localDay(nowMs))
    if (opts && opts.friendLevel >= 1) hit('friend', localDay(nowMs))
    if (!reached.length) return { store, reached }
    return { store: put(store, ch, { ...rec, milestones: got, nightHour }), reached }
  }

  const milestoneLabel = (id, rec) => MILESTONES[id].label.replace('{h}', rec.nightHour == null ? '' : rec.nightHour)

  // 和她分最高的那一對（還沒有一對有分：null）
  function bestFriend(friendship, ch, names) {
    if (!Friendship) return null
    let best = null
    for (const [key, r] of Object.entries(friendship || {})) {
      if (!r || !Number.isFinite(r.points) || r.points <= 0) continue
      const [a, b] = key.split('+')
      const other = a === ch ? b : b === ch ? a : null
      if (!other || (best && best.points >= r.points)) continue
      best = { other, points: r.points }
    }
    if (!best) return null
    return { id: best.other, name: (names && names[best.other]) || best.other, level: LEVEL_NAMES[Friendship.level(best.points)],
      hearts: Friendship.hearts(best.points) + Friendship.partial(best.points) }
  }

  function view(store, ch, { names, friendship, nowMs }) {
    const rec = recOf(store, ch)
    const all = Object.values(store.chars || {})
    const firstAll = all.map(r => r.firstMet).filter(Boolean)
    const since = store.installedAt || (firstAll.length ? Math.min(...firstAll) : 0)
    const milestones = Object.entries(rec.milestones)
      .filter(([id]) => MILESTONES[id])
      .map(([id, date]) => ({ id, label: milestoneLabel(id, rec), date }))
      .sort((x, y) => (x.date < y.date ? 1 : x.date > y.date ? -1 : 0))
    return {
      id: ch, name: (names && names[ch]) || ch, firstMet: rec.firstMet,
      daysKnown: rec.firstMet ? daysBetween(rec.firstMet, nowMs) + 1 : 0,
      rounds: rec.rounds, workMs: rec.workMs, minutes: rec.minutes, pats: rec.pats, pokes: rec.pokes, angry: rec.angry,
      busiest: rec.busiest, longestMs: rec.longestMs, friend: bestFriend(friendship, ch, names), milestones,
      before: rec.before, backfilled: !!store.backfilled,
      todayRounds: rec.days[localDay(nowMs)] || 0, lastEnd: rec.lastEnd || 0,
      total: { days: since ? daysBetween(since, nowMs) + 1 : 0, rounds: all.reduce((n, r) => n + (r.rounds || 0), 0) },
    }
  }

  // 第二頁的朋友：友誼記錄裡有分、對方裝著的那幾對；心多的在前，同心看一起站得久的，最多 FRIENDS_MAX 個
  const FRIENDS_MAX = 4
  function friendsOf(store, ch, { friendship, installed }) {
    if (!Friendship) return []
    const ok = new Set(installed || [])
    const out = []
    for (const [key, r] of Object.entries(friendship || {})) {
      if (!r || !Number.isFinite(r.points) || r.points <= 0) continue
      const [a, b] = key.split('+')
      const other = a === ch ? b : b === ch ? a : null
      if (!other || !ok.has(other)) continue
      const p = (store.pairs || {})[pairKey(ch, other)] || {}
      out.push({ id: other, key: pairKey(ch, other), level: Friendship.level(r.points), points: r.points,
        hearts: Friendship.hearts(r.points) + Friendship.partial(r.points), first: p.first || 0, minutes: p.minutes || 0 })
    }
    out.sort((x, y) => y.points - x.points || y.minutes - x.minutes)
    return out.slice(0, FRIENDS_MAX).map(({ points, ...f }) => f)
  }
  // 她參與的最近幾段對話（第二頁最下面）
  const CHATS_SHOWN = 5
  const chatsOf = (store, ch) => (store.chats || []).filter(c => c.lines.some(([who]) => who === ch)).slice(0, CHATS_SHOWN)

  // 外殼存的備份（notebook.json）並回網頁的存儲：每個角色留「多的那份」，絕不把數往回拉；壞記錄丟掉
  const NUMS = ['firstMet', 'minutes', 'rounds', 'workMs', 'longestMs', 'pats', 'pokes', 'angry', 'before', 'lastTs']
  const validRec = r => r && typeof r === 'object' && !Array.isArray(r) && NUMS.every(k => r[k] === undefined || Number.isFinite(r[k]))
  const size = r => (r.rounds || 0) + (r.minutes || 0) + (r.pats || 0) + (r.pokes || 0) + (r.angry || 0) + (r.before || 0)
  const isStore = s => s && typeof s === 'object' && !Array.isArray(s)
  function merge(local, saved) {
    if (!isStore(saved)) return local
    if (!isStore(local)) local = empty(Number.isFinite(saved.liveSince) ? saved.liveSince : Date.now())
    const chars = {}
    for (const [ch, r] of Object.entries(local.chars || {})) if (validRec(r)) chars[ch] = r
    for (const [ch, r] of Object.entries(saved.chars || {})) if (validRec(r) && (!chars[ch] || size(r) > size(chars[ch]))) chars[ch] = r
    const pos = [local.installedAt, saved.installedAt].filter(x => Number.isFinite(x) && x > 0)
    const live = [local.liveSince, saved.liveSince].filter(Number.isFinite)
    // 每一對：分鐘取多的、第一次取早的；對話按時間去重、新的在前
    const pairs = {}
    for (const src of [local.pairs, saved.pairs]) for (const [key, p] of Object.entries(isStore(src) ? src : {})) {
      if (!p || !Number.isFinite(p.minutes)) continue
      const q = pairs[key]
      const last = Math.max(q?.last || 0, p.last || 0), lv = Math.max(q?.lv ?? -1, Number.isFinite(p.lv) ? p.lv : -1)
      pairs[key] = { ...(q ? { first: Math.min(q.first || p.first, p.first || q.first), minutes: Math.max(q.minutes, p.minutes) } : { first: p.first || 0, minutes: p.minutes }),
        ...(last ? { last } : {}), ...(lv >= 0 ? { lv } : {}) }
    }
    const seen = new Set(), chats = []
    for (const c of [...(Array.isArray(local.chats) ? local.chats : []), ...(Array.isArray(saved.chats) ? saved.chats : [])])
      if (c && Number.isFinite(c.t) && Array.isArray(c.lines) && !seen.has(c.t)) { seen.add(c.t); chats.push(c) }
    chats.sort((x, y) => y.t - x.t)
    const out = { ...local, installedAt: pos.length ? Math.min(...pos) : 0, liveSince: live.length ? Math.min(...live) : local.liveSince,
      backfilled: !!(local.backfilled || saved.backfilled), chars }
    if (Object.keys(pairs).length) out.pairs = pairs
    if (chats.length) out.chats = chats.slice(0, CHAT_KEEP)
    const events = Diary ? Diary.mergeEvents(local.events, saved.events) : []
    if (events.length) out.events = events
    return out
  }

  // 最近她們聊了什麼（第二頁最下面）：新的在前，全局留 CHAT_KEEP 段，只存角色和臺詞
  const CHAT_KEEP = 30
  function logChat(store, lines, nowMs) {
    const entry = { t: nowMs, lines: lines.map(([who, text]) => [who, text]) }
    return { ...store, chats: [entry, ...(store.chats || [])].slice(0, CHAT_KEEP) }
  }

  const api = { logChat, CHAT_KEEP, friendsOf, chatsOf, pairKey, empty, recordRound, addMinute, bump, checkMilestones, view, merge, MILESTONES, LEVEL_NAMES, localDay }
  root.Notebook = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
