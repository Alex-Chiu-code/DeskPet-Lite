// 視窗配色跟著角色（DeskPet-Lite UI 改版 1）：設置、換角色、Token 視窗用目前角色的主題色（character.json 的 accent）。
// 用色相算出整套顏色：強調色在淺色模式壓暗、深色模式提亮（白字按鈕、連結才看得清楚），底色、邊框帶一點同色調。
// applyTheme(null) = 原本的暖色（設置裡「視窗配色：原本的暖色」，或角色沒寫 accent）。跟著系統深淺色切換。
// UI 改版 3（照角色風格）：applyTheme(accent, { id, figure })——底色鋪一層她的淡紋理（程式畫的，每個角色一種，見 MOTIFS），
// 頁面上 [data-figure] 那格放她的待機立繪。原本的暖色不鋪紋理
(function () {
  let current = null, who = null
  const dark = () => window.matchMedia && matchMedia('(prefers-color-scheme: dark)').matches
  const VARS = ['--accent', '--bg', '--panel', '--line', '--hover', '--field', '--muted', '--ink', '--accent-ink']
  function hsl(hex) {
    const m = /^#?([0-9a-f]{6})$/i.exec(hex || '')
    if (!m) return null
    const n = parseInt(m[1], 16), r = (n >> 16 & 255) / 255, g = (n >> 8 & 255) / 255, b = (n & 255) / 255
    const max = Math.max(r, g, b), min = Math.min(r, g, b), l = (max + min) / 2, d = max - min
    let h = 0, s = 0
    if (d) {
      s = d / (1 - Math.abs(2 * l - 1))
      h = max === r ? ((g - b) / d) % 6 : max === g ? (b - r) / d + 2 : (r - g) / d + 4
      h = (h * 60 + 360) % 360
    }
    return { h, s: s * 100 }
  }
  const c = (h, s, l) => `hsl(${h.toFixed(0)} ${s.toFixed(0)}% ${l.toFixed(0)}%)`
  // UI 改版 4：九本書（和小本子同一套，樣式在 ui-books.css）。motif 是紋理的顏色、深淺；dark = 深色的本子
  const BOOKS = {
    claude: { ink: '#b25a32', op: .10 }, deepseek: { ink: '#2582b6', op: .14 }, gpt: { ink: '#5577b2', op: .12 },
    gemini: { ink: '#f4cb7f', op: .22, dark: true }, glm: { ink: '#b8322a', op: .0 }, grok: { ink: '#ffffff', op: .0, dark: true },
    qwen: { ink: '#c9a24a', op: .16 }, kimi: { ink: '#3a4a9c', op: .12 }, doubao: { ink: '#6a5ad8', op: .12 },
  }
  const bookOf = id => { if (!id) return null; const k = String(id).replace(/^egg-/, '').split('-')[0]; return BOOKS[k] ? k : null }
  const BOOK_CLASSES = ['book', 'book-light', 'book-dark', ...Object.keys(BOOKS).map(k => 'book-' + k)]
  function paint() {
    const root = document.documentElement.style, cls = document.documentElement.classList
    const t = hsl(current), book = t ? bookOf(who?.id) : null
    cls.remove(...BOOK_CLASSES)
    if (book) {   // 她的書：顏色、字、框都由 ui-books.css 給，不用色相算的那套
      const b = BOOKS[book]
      for (const v of VARS) root.removeProperty(v)
      cls.add('book', 'book-' + book, b.dark ? 'book-dark' : 'book-light')
      document.documentElement.setAttribute('data-theme', 'book')
      if (b.op) root.setProperty('--motif', `url("data:image/svg+xml,${encodeURIComponent(motif(motifOf(who?.id), b.ink, b.op))}")`)
      else root.removeProperty('--motif')   // 本子自己有紙紋（橫線、點陣）
      return
    }
    if (!t) { for (const v of VARS) root.removeProperty(v); root.removeProperty('--motif'); document.documentElement.removeAttribute('data-theme'); return }
    const { h } = t, s = Math.max(28, Math.min(70, t.s))
    const set = dark()
      ? { '--accent': c(h, s, 68), '--accent-ink': c(h, 30, 12), '--bg': c(h, 14, 11), '--panel': c(h, 13, 15), '--line': c(h, 12, 24), '--hover': c(h, 13, 19), '--field': c(h, 13, 13), '--muted': c(h, 10, 64), '--ink': c(h, 18, 91) }
      : { '--accent': c(h, s, 44), '--accent-ink': '#fff', '--bg': c(h, 30, 96), '--panel': '#fff', '--line': c(h, 24, 88), '--hover': c(h, 40, 97), '--field': c(h, 40, 99), '--muted': c(h, 9, 48), '--ink': c(h, 25, 19) }
    for (const [k, v] of Object.entries(set)) root.setProperty(k, v)
    document.documentElement.setAttribute('data-theme', 'character')
    const ink = dark() ? c(h, s, 72) : c(h, s, 48), op = dark() ? 0.13 : 0.16
    root.setProperty('--motif', `url("data:image/svg+xml,${encodeURIComponent(motif(motifOf(who?.id), ink, op))}")`)
  }

  // ---- 紋理：一格 SVG，重複鋪滿。按角色（蛋形版、衣服算同一個角色；個別衣服可以有自己的） ----
  const MOTIFS = { claude: 'paper', 'claude-saint': 'sparkles', gpt: 'snow', 'gpt-astra': 'stars', deepseek: 'bubbles', gemini: 'sparkles',
    'gemini-magician': 'stars', doubao: 'bubbles', glm: 'hex', kimi: 'moons', qwen: 'clouds', grok: 'diag' }
  function motifOf(id) {
    if (!id) return 'dots'
    const s = String(id).replace(/^egg-/, '')
    return MOTIFS[s] || MOTIFS[s.split('-')[0]] || 'dots'
  }
  function motif(kind, col, op) {
    const svg = (w, h, body) => `<svg xmlns='http://www.w3.org/2000/svg' width='${w}' height='${h}'><g fill='none' stroke='${col}' fill-opacity='${op}' stroke-opacity='${op}' stroke-width='1.2' stroke-linecap='round'>${body}</g></svg>`
    const star = (x, y, r) => `<path fill='${col}' stroke='none' d='M${x} ${y - r}Q${x} ${y} ${x + r} ${y}Q${x} ${y} ${x} ${y + r}Q${x} ${y} ${x - r} ${y}Q${x} ${y} ${x} ${y - r}Z'/>`
    const dot = (x, y, r) => `<circle fill='${col}' stroke='none' cx='${x}' cy='${y}' r='${r}'/>`
    switch (kind) {
      case 'stars': return svg(90, 90, star(18, 20, 6) + star(62, 58, 4) + star(74, 14, 2.5) + dot(40, 76, 1.4) + dot(8, 52, 1.1) + dot(52, 32, 1))
      case 'sparkles': return svg(72, 72, star(20, 22, 7) + star(54, 52, 4.5) + dot(56, 16, 1.3) + dot(14, 58, 1.3))
      case 'snow': return svg(80, 80, `<g transform='translate(22 24)'><path d='M0-8V8M-7-4L7 4M-7 4L7-4'/></g><g transform='translate(60 58) scale(.6)'><path d='M0-8V8M-7-4L7 4M-7 4L7-4'/></g>` + dot(64, 16, 1.2) + dot(16, 64, 1.1))
      case 'paper': return svg(22, 22, dot(11, 11, 1.1))
      case 'grid': return svg(26, 26, `<path d='M0 .5H26M.5 0V26'/>`)
      case 'waves': return svg(80, 26, `<path d='M0 13Q10 4 20 13T40 13T60 13T80 13'/>`)
      case 'bubbles': return svg(70, 70, `<circle cx='18' cy='20' r='9'/><circle cx='52' cy='48' r='5'/><circle cx='50' cy='14' r='2.5'/><circle cx='16' cy='56' r='3.5'/>`)
      case 'hex': return svg(30, 52, `<path d='M15 0L30 9V26L15 35L0 26V9Z M15 35V52'/>`)
      case 'moons': return svg(80, 80, `<path fill='${col}' stroke='none' d='M26 12A11 11 0 1 0 34 32A9 9 0 1 1 26 12Z'/>` + dot(62, 58, 1.6) + dot(56, 20, 1.1) + dot(18, 66, 1.2))
      case 'clouds': return svg(90, 60, `<path d='M14 34Q14 26 22 26Q25 18 33 21Q40 16 44 24Q52 24 52 32Q52 36 46 36H18Q14 36 14 34Z'/>` + dot(72, 14, 1.3))
      case 'diag': return svg(14, 14, `<path d='M0 14L14 0'/>`)
      default: return svg(28, 28, dot(14, 14, 1.4))
    }
  }
  // 立繪：頁面上放一格 <img data-figure>
  function figure() {
    for (const img of document.querySelectorAll('img[data-figure]')) {
      const src = who?.figure || ''
      if (img.getAttribute('src') !== src) { if (src) img.src = src; else img.removeAttribute('src') }
    }
  }
  window.applyTheme = (accent, w) => {
    const id = w?.id || null, fig = w?.figure || null
    const whoChanged = id !== (who?.id || null) || fig !== (who?.figure || null)
    if (whoChanged) { who = { id, figure: fig }; figure() }
    if (accent === current && !whoChanged) return
    current = accent || null; paint()
  }
  try { matchMedia('(prefers-color-scheme: dark)').addEventListener('change', paint) } catch {}
})()
