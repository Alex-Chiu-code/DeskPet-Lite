// 台詞與語音資料（2026-12-11，照莉莉絲原版的對話資料庫）：每個角色資料夾一份 dialogue.json，說什麼、配什麼語音、什麼時候說都寫在那裡，
// 程式只管「什麼情境觸發哪一組」。characters/_default/dialogue.json 是大家共用的預設，角色沒寫的那一組用預設的。
// 格式和每一組的觸發時機見 characters/對話資料說明.md。
//
// 一句台詞：字串，或 { text, voice, pose, hours: [起, 迄], weight, next }
//   voice：同一個資料夾 voice/ 裡的音檔；pose：說這句時換的立繪；hours：幾點到幾點才說（含頭尾，可以跨午夜，[22, 4]）；
//   weight：抽中的份量（預設 1）；next：說完接著說的下一句（同樣是字串或物件）
// 外殼（Store.cs、mac 的 App+Characters）把各資料夾的 dialogue.json 原樣放進角色清單的 dialogue（{ 資料夾名: 內容 }），
// charactersBase 是 characters 資料夾的網址（音檔網址從這裡接）；
// Node 測試直接從磁碟讀（fromDisk），兩邊用同一套整理
;(function (root) {
  const DEFAULT = '_default'
  const textOf = e => (typeof e === 'string' ? e : e && typeof e.text === 'string' ? e.text : '')
  const asList = v => (Array.isArray(v) ? v : v == null ? [] : [v])

  function hourOk(e, hour) {
    const r = e && typeof e === 'object' && e.hours
    if (!Array.isArray(r) || r.length !== 2) return true
    const [a, b] = r
    return a <= b ? hour >= a && hour <= b : hour >= a || hour <= b
  }
  // 一組台詞在這個鐘點能說的字：時段不對的拿掉，weight 幾份就放幾次；一句都沒有時給 undefined（讓呼叫的地方退回預設）
  function texts(list, hour) {
    const out = []
    for (const e of asList(list)) {
      const t = textOf(e)
      if (!t || !hourOk(e, hour)) continue
      const w = e && typeof e === 'object' && Number.isFinite(e.weight) ? Math.max(0, Math.round(e.weight)) : 1
      for (let i = 0; i < w; i++) out.push(t)
    }
    return out.length ? out : undefined
  }

  // 角色資料夾 voice/ 裡某個音檔的網址
  const voiceUrl = (folder, file, base = 'https://deskpet-lite.data/characters') => `${String(base).replace(/\/$/, '')}/${encodeURIComponent(folder)}/voice/${encodeURIComponent(file)}`

  // 某資料夾的某一節（lines、pairChat、notebook……）
  const sectionOf = (raw, folder, name) => raw && raw[folder] && raw[folder][name]

  // 一個角色（穿著 skin 時疊上那套衣服的）的台詞表。legacy：舊寫法 character.json 裡的 lines（自訂角色、測試用），寫了的同名組優先。
  // 回傳 { lines, voice, meta, greeting }：
  //   lines：組名 → 現在能說的字（每次讀都按當下鐘點算，所以寫 hours 的組會隨時間變）
  //   voice：台詞 → 音檔網址；meta：台詞 → 那句的完整資料（pose、next……）
  function forCharacter(raw, id, { skin = '', legacy = {}, base = 'https://deskpet-lite.data/characters', now = () => new Date() } = {}) {
    const layers = [[id, sectionOf(raw, id, 'lines')], ...(skin && skin !== id ? [[skin, sectionOf(raw, skin, 'lines')]] : [])].filter(([, l]) => l)
    const groups = {}, from = {}
    for (const [folder, l] of layers) for (const k of Object.keys(l)) { groups[k] = l[k]; from[k] = folder }
    const voice = {}, meta = {}
    const note = (e, folder) => {
      if (!e || typeof e !== 'object') return
      const t = textOf(e)
      if (!t) return
      meta[t] = e
      if (typeof e.voice === 'string' && e.voice) voice[t] = voiceUrl(folder, e.voice, base)
      if (e.next) note(typeof e.next === 'string' ? null : e.next, folder)
    }
    for (const k of Object.keys(groups)) for (const e of asList(groups[k])) note(e, from[k])
    const lines = {}
    for (const k of Object.keys(groups)) Object.defineProperty(lines, k, { enumerable: true, configurable: true, get: () => texts(groups[k], now().getHours()) })
    for (const k of Object.keys(legacy || {})) Object.defineProperty(lines, k, { enumerable: true, configurable: true, writable: true, value: legacy[k] })
    const g = groups.greeting ? texts(groups.greeting, now().getHours()) : null
    return { lines, voice, meta, greeting: g ? g[0] : undefined }
  }

  // 大家共用的預設台詞（_default 的 lines）：組名 → 字
  function defaults(raw, now = () => new Date()) {
    const l = sectionOf(raw, DEFAULT, 'lines') || {}
    const out = {}
    for (const k of Object.keys(l)) Object.defineProperty(out, k, { enumerable: true, configurable: true, get: () => texts(l[k], now().getHours()) })
    return out
  }

  // 各模組的表：把每個資料夾 dialogue.json 裡 section.table 的內容拼回一張表。
  // 角色資料夾裡寫的是「這個角色的那一份」，放回 table[角色]（depth 2：table[第一層鍵][角色]）；_default 寫的是整張表的其餘部分
  function table(raw, section, name, { depth = 1 } = {}) {
    const out = {}
    const base = sectionOf(raw, DEFAULT, section)?.[name]
    if (base && typeof base === 'object') Object.assign(out, JSON.parse(JSON.stringify(base)))
    for (const folder of Object.keys(raw || {})) {
      if (folder === DEFAULT) continue
      const mine = sectionOf(raw, folder, section)?.[name]
      if (mine === undefined) continue
      if (depth === 1) out[folder] = mine
      else for (const k of Object.keys(mine)) { out[k] = out[k] || {}; out[k][folder] = mine[k] }
    }
    return out
  }
  // 只放在 _default 的整塊資料（陣列或物件）
  const shared = (raw, section, name) => sectionOf(raw, DEFAULT, section)?.[name]

  // 角色兩兩之間的表（鍵是「甲+乙」）：寫在哪一個角色的資料夾都行（莉莉絲的都寫在她自己那份，私人版本才有）
  function pairTable(raw, section, name) {
    const out = {}
    for (const folder of Object.keys(raw || {})) {
      const mine = sectionOf(raw, folder, section)?.[name]
      if (mine) Object.assign(out, mine)
    }
    return out
  }

  // Node（測試、工具）：從 repo 的 characters/ 讀全部 dialogue.json
  function fromDisk(dir) {
    const fs = require('fs'), path = require('path')
    const base = dir || path.join(__dirname, '..', '..', 'characters')
    const raw = {}
    let names = []
    try { names = fs.readdirSync(base) } catch { return raw }
    for (const d of names) {
      const f = path.join(base, d, 'dialogue.json')
      if (fs.existsSync(f)) raw[d] = JSON.parse(fs.readFileSync(f, 'utf8'))
    }
    return raw
  }

  // 各模組登記自己的 load(raw)；頁面拿到角色清單時一次全部餵資料（install）
  const loaders = []
  let current = null
  function register(fn) { loaders.push(fn); if (current) fn(current) }
  function install(raw) { current = raw || {}; for (const fn of loaders) fn(current) }
  // Node 裡第一次 require 某個模組時，自動從磁碟讀一次（瀏覽器裡等外殼給）
  function nodeRaw() {
    if (typeof module === 'undefined' || typeof require !== 'function') return null
    if (!current) current = fromDisk()
    return current
  }

  const api = { DEFAULT, textOf, hourOk, voiceUrl, texts, forCharacter, defaults, table, shared, pairTable, fromDisk, register, install, nodeRaw, get raw() { return current } }
  root.Dialogue = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
