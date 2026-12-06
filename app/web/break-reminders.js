// 久坐提醒、喝水提醒（設置裡默認關）：只按時間算，不看鍵鼠、不看 AI 會話。
// 這裡只算「這一分鐘說不說、說哪個」，演什麼、說什麼在 index.html；純函數，網頁和測試（tests/break_reminders.test.js）共用。
// 設計見 docs/superpowers/specs/2026-11-17-break-reminders-design.md
;(function (root) {
  const MIN = 60000
  const CHOICES = [30, 45, 60, 90, 120]          // 設置裡能選的間隔（分鐘）
  const DEFAULTS = { sit: 45, water: 60 }
  const KINDS = ['sit', 'water']                 // 同時到點時排前面的先說
  const WAIT_MAX = 10 * MIN                      // 她忙著就等，最多等這麼久，還不空就跳過這一次
  const HIDE_RESET = 5 * MIN                     // 藏起來 / 屏幕睡著這麼久，算起來過了：久坐重新計時
  const WATER_DELAY = 5 * MIN                    // 和久坐同時到點時，喝水往後推這麼久

  const fresh = nowMs => ({ sit: { from: nowMs, waitFrom: null }, water: { from: nowMs, waitFrom: null } })
  const restart = (state, kind, nowMs) => ({ ...state, [kind]: { from: nowMs, waitFrom: null } })
  const back = (state, hiddenMs, nowMs) => (hiddenMs >= HIDE_RESET ? restart(state, 'sit', nowMs) : state)
  // 夜裡 23:00–7:00（本機時間）不提醒
  const isNight = nowMs => { const h = new Date(nowMs).getHours(); return h >= 23 || h < 7 }

  // cfg：{ sit: 分鐘, water: 分鐘 }，0 = 關。busy：她這會兒在忙（幹活、彩蛋、更新……），由頁面判斷
  function tick(state, cfg, nowMs, busy) {
    const next = { ...state }, due = []
    for (const k of KINDS) {
      const every = cfg[k] * MIN
      if (!every) continue
      // 夜裡一直重新計時：不攢到早上一起說
      if (isNight(nowMs)) { next[k] = { from: nowMs, waitFrom: null }; continue }
      if (nowMs - state[k].from < every) continue
      if (busy) {
        const waitFrom = state[k].waitFrom ?? nowMs
        next[k] = nowMs - waitFrom >= WAIT_MAX ? { from: nowMs, waitFrom: null } : { ...state[k], waitFrom }
        continue
      }
      due.push(k)
    }
    if (!due.length) return { state: next, say: null }
    const say = due[0]
    next[say] = { from: nowMs, waitFrom: null }
    // 剩下的（喝水）往後推幾分鐘再說，不連著兩句
    for (const k of due.slice(1)) next[k] = { from: nowMs - cfg[k] * MIN + WATER_DELAY, waitFrom: null }
    return { state: next, say }
  }

  const api = { CHOICES, DEFAULTS, fresh, restart, back, isNight, tick }
  root.BreakReminders = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
