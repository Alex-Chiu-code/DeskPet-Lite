// 視窗配色跟著角色（DeskPet-Lite UI 改版 1）：設置、換角色、Token 視窗用目前角色的主題色（character.json 的 accent）。
// 用色相算出整套顏色：強調色在淺色模式壓暗、深色模式提亮（白字按鈕、連結才看得清楚），底色、邊框帶一點同色調。
// applyTheme(null) = 原本的暖色（設置裡「視窗配色：原本的暖色」，或角色沒寫 accent）。跟著系統深淺色切換。
(function () {
  let current = null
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
  function paint() {
    const root = document.documentElement.style
    const t = hsl(current)
    if (!t) { for (const v of VARS) root.removeProperty(v); document.documentElement.removeAttribute('data-theme'); return }
    const { h } = t, s = Math.max(28, Math.min(70, t.s))
    const set = dark()
      ? { '--accent': c(h, s, 68), '--accent-ink': c(h, 30, 12), '--bg': c(h, 14, 11), '--panel': c(h, 13, 15), '--line': c(h, 12, 24), '--hover': c(h, 13, 19), '--field': c(h, 13, 13), '--muted': c(h, 10, 64), '--ink': c(h, 18, 91) }
      : { '--accent': c(h, s, 44), '--accent-ink': '#fff', '--bg': c(h, 30, 96), '--panel': '#fff', '--line': c(h, 24, 88), '--hover': c(h, 40, 97), '--field': c(h, 40, 99), '--muted': c(h, 9, 48), '--ink': c(h, 25, 19) }
    for (const [k, v] of Object.entries(set)) root.setProperty(k, v)
    document.documentElement.setAttribute('data-theme', 'character')
  }
  window.applyTheme = accent => { if (accent === current) return; current = accent || null; paint() }
  try { matchMedia('(prefers-color-scheme: dark)').addEventListener('change', paint) } catch {}
})()
