// 小本子第一頁的批註和落款：批註按三個大數字（一起幹的活 / 幹活時長 / 摸頭）所在的檔挑，落款按情況換。
// 主桌寵頁面打開本子時挑好（notebookFor），放進 view.notesPicked / view.signPicked；character.json 的 notebook 覆蓋照舊優先（notebook-themes.js）。
// 文字在各角色資料夾 dialogue.json 的 notebook 那一節（notes、signs；格式見 characters/對話資料說明.md），'*' 在 _default
;(function (root) {
  // 檔的下限：輪數、幹活小時、摸頭次數
  const BANDS = { rounds: [0, 1, 10, 100, 1000], work: [0, 1, 10, 100], pats: [0, 1, 20, 100] }
  const STATS = ['rounds', 'work', 'pats']   // 第一頁從左到右
  function bandOf(stat, value) {
    const edges = BANDS[stat]
    let b = 0
    for (let i = 1; i < edges.length; i++) if (value >= edges[i]) b = i
    return b
  }
  // 批註：notes[三個數字之一] = 每檔幾句（0 檔還沒有，寫 []）
  // 落款：signs[種類]：anniv 紀念日（認識整 7 / 30 / 100 / 365 天當天，之後每 100 天）、night 深夜（0–5 點）、busy 今天 ≥ 30 輪、miss 隔了 3 天以上、normal 平常
  const Dlg = root.Dialogue || (typeof require === 'function' ? require('./dialogue.js') : null)
  let NOTES = {}, SIGNS = {}
  function load(raw) { NOTES = Dlg.table(raw, 'notebook', 'notes'); SIGNS = Dlg.table(raw, 'notebook', 'signs') }
  const BUSY_ROUNDS = 30, MISS_MS = 3 * 86_400_000
  const ANNIV = new Set([7, 30, 100, 365])
  const pickOf = (list, rnd) => list.length ? list[Math.floor(rnd() * list.length)] : null

  // view：Notebook.view 給的（rounds、workMs、pats）→ 三條批註（沒有的是 null）。
  // skin：她穿著的皮膚 id；性格不一樣的皮膚（魔術師等）有自己的批註就用，沒寫的那一項退回原角色
  function notesFor(id, view, rnd = Math.random, skin = '') {
    const own = NOTES[skin], book = NOTES[id] || NOTES['*']
    const value = { rounds: view.rounds || 0, work: (view.workMs || 0) / 3_600_000, pats: view.pats || 0 }
    return STATS.map(stat => pickOf(((own && own[stat]) || book[stat])[bandOf(stat, value[stat])] || [], rnd))
  }
  // 哪一種落款：view.daysKnown 是「認識第幾天」（第一天是 1），所以認識整 N 天是第 N+1 天
  function signKind(view, nowMs) {
    const n = (view.daysKnown || 0) - 1
    if (n > 0 && (ANNIV.has(n) || (n > 100 && n % 100 === 0))) return 'anniv'
    const h = new Date(nowMs).getHours()
    if (h < 6) return 'night'
    if ((view.todayRounds || 0) >= BUSY_ROUNDS) return 'busy'
    if (view.lastEnd && nowMs - view.lastEnd >= MISS_MS) return 'miss'
    return 'normal'
  }
  function signFor(id, view, nowMs, rnd = Math.random, skin = '') {
    const kind = signKind(view, nowMs)
    return pickOf(SIGNS[skin]?.[kind] || (SIGNS[id] || SIGNS['*'])[kind], rnd)
  }

  if (Dlg) { Dlg.nodeRaw(); Dlg.register(load) }   // Node（測試）直接從磁碟讀；頁面等外殼交來角色清單時讀
  const api = { BANDS, get NOTES() { return NOTES }, get SIGNS() { return SIGNS }, bandOf, notesFor, signFor, signKind, load }
  root.NotebookLines = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
