// 多桌寵的友誼記賬：每對角色攢好感點，換算成 0–10 顆心。
// 純函數；只由主桌寵頁面調用 award 並存進 localStorage（deskpet-lite-friendship），設置頁只讀 rows。
;(function (root) {
  // 一起在場每 10 分鐘記一次 together
  const TOGETHER_MS = 600_000
  // 前後腳幹完、分別摸頭都按 5 分鐘內算
  const COFINISH_MS = 300_000
  const PATS_MS = 300_000
  // 同時幹活：同一對 10 分鐘內只算一次
  const COWORK_GAP = 600_000
  // 每對每天（本地日期）最多加這麼多，別漲太快：天天一起幹活，約 1 個月滿 10 顆心（11-03 從 25 降下來，以前 10 天就滿了）
  const DAILY_CAP = 15
  const POINTS = { together: 1, cowork: 2, cofinish: 2, pats: 2 }
  // 第 1–10 顆心各要累計多少分：前面快、越往後越慢。天天拿滿上限時大約第 1、3、5、7、10、14、17、21、26、30 天
  const THRESHOLDS = [15, 35, 65, 105, 150, 200, 255, 315, 380, 450]

  function pairKey(a, b) {
    if (a === b) return null
    return a < b ? `${a}+${b}` : `${b}+${a}`
  }

  function localDay(ms) {
    const d = new Date(ms)
    const pad = n => String(n).padStart(2, '0')
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`
  }

  function award(store, a, b, kind, nowMs) {
    const key = pairKey(a, b)
    if (!key || !Object.prototype.hasOwnProperty.call(POINTS, kind)) return store
    const prev = store[key] || { points: 0, day: '', today: 0, lastCowork: 0 }
    const day = localDay(nowMs)
    const rec = { ...prev, day, today: prev.day === day ? prev.today : 0 }
    if (kind === 'cowork') {
      if (prev.lastCowork && nowMs - prev.lastCowork < COWORK_GAP) return store
      rec.lastCowork = nowMs
    }
    // 只加不減；到上限的部分截掉
    const gain = Math.max(0, Math.min(POINTS[kind], DAILY_CAP - rec.today))
    rec.points += gain
    rec.today += gain
    return { ...store, [key]: rec }
  }

  function hearts(points) {
    return THRESHOLDS.filter(t => points >= t).length
  }
  // 正在攢的那顆心攢到幾分之幾：這顆心已經攢到的分 ÷ 這顆心一共要的分，往下取到四分之一（0 / 0.25 / 0.5 / 0.75）；滿 10 顆是 0
  function partial(points) {
    const h = hearts(points)
    if (h >= THRESHOLDS.length) return 0
    const from = h ? THRESHOLDS[h - 1] : 0, to = THRESHOLDS[h]
    return Math.floor(Math.max(0, points - from) / (to - from) * 4) / 4
  }

  // 關係：0 剛見面、1 認識了（1 顆心）、2 好朋友（4 顆）、3 摯友（8 顆）。升到新的一檔時兩隻演一次「關係升級」（pair-chat.js）
  const LEVEL_HEARTS = [1, 4, 8]
  function level(points) {
    const h = hearts(points)
    return LEVEL_HEARTS.filter(n => h >= n).length
  }

  function rows(store, names) {
    return Object.keys(store)
      .filter(key => store[key] && store[key].points > 0)
      .sort((x, y) => store[y].points - store[x].points)
      .map(key => {
        const [a, b] = key.split('+')
        const name = id => (names && names[id]) || id
        return { a, b, label: `${name(a)} ♥ ${name(b)}`, hearts: hearts(store[key].points), partial: partial(store[key].points) }
      })
  }

  // 外殼在數據目錄存的備份（friendship.json）並回網頁的存儲：每一對取分數高的那份（同分留網頁的），壞的記錄不要。
  // 網頁的存儲被清掉了靠它找回；備份舊了（比如換回了舊的數據文件夾）也不會把分數往回拉
  // 兩邊任一邊演過送禮（giftShown）就保留這個記號；不改入參，沒變的那條原樣返回
  const valid = r => r && typeof r === 'object' && Number.isFinite(r.points) && r.points >= 0
  function merge(local, saved) {
    if (!saved || typeof saved !== 'object' || Array.isArray(saved)) return local
    let out = local
    for (const key of Object.keys(saved)) {
      const [a, b] = key.split('+')
      if (pairKey(a, b) !== key || !valid(saved[key])) continue
      const won = valid(local[key]) && local[key].points >= saved[key].points ? local[key] : saved[key]
      const gift = saved[key].giftShown === true || (local[key] && local[key].giftShown === true)
      const rec = gift && won.giftShown !== true ? { ...won, giftShown: true } : won
      if (rec !== local[key]) out = { ...out, [key]: rec }
    }
    return out
  }

  const api = { pairKey, award, hearts, partial, level, rows, merge, localDay, LEVEL_HEARTS, TOGETHER_MS, COFINISH_MS, PATS_MS }
  root.Friendship = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
