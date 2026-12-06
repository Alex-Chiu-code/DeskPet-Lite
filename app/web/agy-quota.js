// Antigravity 的 Gemini 額度按設置「顯示哪些」挑（設計見 docs/superpowers/specs/2026-11-24-gemini-額度顯示模式-design.md，測試 tests/agy_quota.test.js）。
// 外殼交來 { text, low, bars }：text 每組挑一行（Gemini、Claude/GPT），bars 是每組每個窗口一項、帶 group。
// - week（默認）：只看 Gemini 組的各個窗口，排得和 GPT / Claude 的額度一樣：「5小時 剩餘 89% · 15:35 重置 ｜ 本週 剩餘 95%」
//   （文字格式同 codex-quota.js：只在剩得最少的那個後面標重置時間；過了重置時間的算滿）
// - cg：原樣，就是外殼挑的兩組各一行
// 兩種都會在舊數據後面標「HH:mm 的數據」（見 view）
;(function (root) {
  const pad = n => String(n).padStart(2, '0')
  function when(sec, nowSec) {
    const d = new Date(sec * 1000)
    return sec - nowSec < 86400 ? `${pad(d.getHours())}:${pad(d.getMinutes())}` : `${d.getMonth() + 1}/${d.getDate()}`
  }

  // Antigravity 關了 / 問不到時外殼接著交最後一次的數（source: 'stale'，at 是幾點問到的）：和 GPT 一樣在後面標「HH:mm 的數據」
  function view(q, mode, nowSec) {
    const v = pick(q, mode, nowSec)
    if (!v || q.source !== 'stale' || !(q.at > 0)) return v
    const d = new Date(q.at * 1000), note = `${pad(d.getHours())}:${pad(d.getMinutes())} 的數據`
    return { ...v, text: `${v.text} · ${note}`, note }
  }

  function pick(q, mode, nowSec) {
    if (mode === 'cg' || !q || !Array.isArray(q.bars)) return q
    const own = q.bars.filter(b => b.group === 'Gemini')
    if (!own.length) return q
    const bars = own.map(b => ({ label: String(b.label).replace(/^Gemini\s+/, ''), left: b.left, ...(b.reset ? { reset: b.reset } : {}) }))
    const past = b => b.reset > 0 && b.reset <= nowSec
    const pct = b => Math.max(0, Math.min(100, Math.round((+b.left || 0) * 100)))
    const live = bars.filter(b => !past(b))
    const least = live.length ? Math.min(...live.map(pct)) : 100
    let marked = false
    const text = bars.map(b => {
      if (past(b)) return `${b.label} 剩餘 100%`
      let s = `${b.label} 剩餘 ${pct(b)}%`
      if (!marked && pct(b) === least && b.reset > 0) { marked = true; s += ` · ${when(b.reset, nowSec)} 重置` }
      return s
    }).join(' ｜ ')
    return { text, low: least <= 10, bars }
  }

  root.AgyQuota = { view }
  if (typeof module !== 'undefined') module.exports = { view }
})(typeof window !== 'undefined' ? window : globalThis)
