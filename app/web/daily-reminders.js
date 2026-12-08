// 吃飯提醒、深夜催睡（設置裡默認關，使用者 2026-12-09）：按「幾點」算，和久坐／喝水（break-reminders.js，按間隔算）是一家。
// 這裡只算「這一分鐘說不說、說哪個」，演什麼、說什麼在 index.html；純函數，網頁和測試（tests/daily_reminders.test.js）共用。
//   吃飯：午餐 12:00、晚餐 18:00，各說一次。她在忙就等，一小時內空下來再說，過了就算了。
//   催睡：到了你設的時間（23:00～01:00）還開著電腦就說，之後每 30 分鐘再催一次，一晚最多三次；凌晨 5 點以後不算。
;(function (root) {
  const MIN = 60000
  const MEALS = [['lunch', 12, 0], ['dinner', 18, 0]]
  const SLEEP_CHOICES = ['23:00', '23:30', '00:00', '00:30', '01:00']
  const SLEEP_DEFAULT = '23:30'
  const SLEEP_TIMES = 3, SLEEP_GAP = 30 * MIN
  const MEAL_WINDOW = 60 * MIN

  const dayKey = d => `${d.getFullYear()}-${d.getMonth() + 1}-${d.getDate()}`
  const at = (base, h, m) => { const d = new Date(base); d.setHours(h, m, 0, 0); return d }

  // 現在這一刻有哪些「時段」開著：{ key（同一個時段只說一次）, kind, n（催睡第幾次，0 起）}
  function slots(cfg, nowMs) {
    const now = new Date(nowMs), out = []
    if (cfg.meal) for (const [kind, h, m] of MEALS) {
      const s = at(now, h, m).getTime()
      if (nowMs >= s && nowMs < s + MEAL_WINDOW) out.push({ key: `${kind}-${dayKey(now)}`, kind, n: 0 })
    }
    if (cfg.sleep) {
      const [h, m] = (SLEEP_CHOICES.includes(cfg.sleepAt) ? cfg.sleepAt : SLEEP_DEFAULT).split(':').map(Number)
      // 「這一晚」：算到凌晨 5 點。5 點前屬於前一天晚上
      const night = new Date(nowMs - 5 * 60 * MIN)
      const start = at(night, h, m)
      if (h < 12) start.setDate(start.getDate() + 1)   // 00:00、00:30、01:00 是隔天凌晨
      const until = at(night, 5, 0); until.setDate(until.getDate() + 1)
      for (let n = 0; n < SLEEP_TIMES; n++) {
        const s = start.getTime() + n * SLEEP_GAP
        const e = n === SLEEP_TIMES - 1 ? until.getTime() : Math.min(s + SLEEP_GAP, until.getTime())   // 最後一次開到 5 點：很晚才開電腦也會被催一次
        if (nowMs >= s && nowMs < e) out.push({ key: `sleep-${dayKey(night)}-${n}`, kind: 'sleep', n })
      }
    }
    return out
  }

  // state：{ said: [說過的 key…] }。busy(kind)：她這會兒忙不忙（由頁面判斷，可以按種類不同；也可以直接給 true/false）
  // → 忙就先不說，時段還開著就下一分鐘再看
  function tick(state, cfg, nowMs, busy) {
    const said = new Set(state?.said || [])
    const isBusy = k => (typeof busy === 'function' ? busy(k) : !!busy)
    const s = slots(cfg, nowMs).find(x => !said.has(x.key) && !isBusy(x.kind))
    if (!s) return { state: { said: [...said] }, say: null }
    said.add(s.key)
    return { state: { said: [...said].slice(-20) }, say: s }
  }

  const api = { MEALS, SLEEP_CHOICES, SLEEP_DEFAULT, slots, tick }
  root.DailyReminders = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
