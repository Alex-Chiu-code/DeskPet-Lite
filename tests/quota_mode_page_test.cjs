// 設置「顯示哪些」接進桌寵頁面：Gemini（Antigravity）額度按模式顯示，換模式立刻重畫。
// 跑 app/web/index.html 整段真實腳本，DOM 和時鐘是假的；不開窗口、不聯網。
//   node tests/quota_mode_page_test.cjs
'use strict'
const { makePage, WEB } = require('./page_harness.cjs')
const path = require('path')

const POSES = ['idle', 'thinking', 'listening', 'happy', 'tired']
const manifest = { characters: Object.fromEntries(['claude', 'gemini'].map(id =>
  [id, { name: id, greeting: id + ' hello', lines: {}, poses: Object.fromEntries(POSES.map(p => [p, [`/characters/${id}/${p}.webp`]])) }])) }
const SHELL_TEXT = 'Gemini 5小時 剩餘 89% · 15:35 重置 ｜ Claude/GPT 5小時 剩餘 100%'
const sample = now => ({ text: SHELL_TEXT, low: false, bars: [
  { label: 'Gemini 5小時', left: 0.89, reset: now + 3600, group: 'Gemini' },
  { label: 'Gemini 本週', left: 0.95, reset: now + 3 * 86400, group: 'Gemini' },
  { label: 'Claude/GPT 5小時', left: 1, group: 'Claude/GPT' },
  { label: 'Claude/GPT 本週', left: 1, group: 'Claude/GPT' },
] })
async function fresh() {
  const e = makePage()
  e.run(`init(${JSON.stringify(manifest)})`)
  await e.advance(1000)
  e.run(`setCharacter('gemini'); setQuotaStyle('text')`)
  await e.advance(1000)
  return e
}
const feed = e => e.run(`setQuota('gemini', ${JSON.stringify(sample(0))}.bars ? (q => (q.bars.forEach(b => b.reset && (b.reset += Date.now() / 1000)), q))(${JSON.stringify(sample(0))}) : null)`)
const lines = e => e.run(`$('quota').children.map(c => c.textContent)`)
function assert(c, msg) { if (!c) throw Error(msg) }

const cases = [
  ['agy_mode_default_week', async () => {
    const e = await fresh(); feed(e)
    const l = lines(e)
    assert(l.length === 2 && l[0].startsWith('5小時 剩餘 89%') && l[1].startsWith('本週 剩餘 95%'), `week: ${JSON.stringify(l)}`)
  }],
  ['agy_mode_cg_switches_back', async () => {
    const e = await fresh(); feed(e)
    e.run(`setAgyQuotaMode('cg')`)
    const l = lines(e)
    assert(l.length === 2 && l[0].startsWith('Gemini 5小時') && l[1].startsWith('Claude/GPT'), `cg: ${JSON.stringify(l)}`)
    e.run(`setAgyQuotaMode('week')`)
    assert(lines(e)[0].startsWith('5小時 剩餘'), `back to week: ${JSON.stringify(lines(e))}`)
  }],
  ['agy_mode_before_quota', async () => {
    const e = await fresh()
    e.run(`setAgyQuotaMode('cg')`); feed(e)
    assert(lines(e)[1]?.startsWith('Claude/GPT'), `cg first: ${JSON.stringify(lines(e))}`)
  }],
  ['agy_mode_null_quota', async () => {
    const e = await fresh()
    e.run(`setQuota('gemini', null)`)
    e.run(`setAgyQuotaMode('cg'); setAgyQuotaMode('week')`)
    assert(lines(e).length === 0, `null: ${JSON.stringify(lines(e))}`)
  }],
  // Antigravity 關了：外殼接著交最後一次的數（source: stale），兩種模式都標「HH:mm 的數據」
  ['agy_stale_keeps_last_with_time', async () => {
    const e = await fresh()
    e.run(`setQuota('gemini', Object.assign(${JSON.stringify(sample(0))}, { source: 'stale', at: Date.now() / 1000 - 600 }))`)
    const l = lines(e)
    assert(l.length === 2 && /· \d\d:\d\d 的數據$/.test(l[1]), `week stale: ${JSON.stringify(l)}`)
    e.run(`setAgyQuotaMode('cg')`)
    assert(/· \d\d:\d\d 的數據$/.test(lines(e).at(-1)), `cg stale: ${JSON.stringify(lines(e))}`)
  }],
  ['agy_mode_bars_style', async () => {
    const e = await fresh(); e.run(`$('foot').offsetHeight = 40; setQuotaStyle('bars')`); feed(e)   // 假 DOM 沒有排版：告訴它底欄放得下，不然退回文字
    const labels = e.run(`$('quota').children.map(r => r.children[0]?.textContent)`)
    assert(JSON.stringify(labels) === JSON.stringify(['5小時', '本週']), `bars: ${JSON.stringify(labels)}`)
  }],
]

;(async () => {
  const failures = []
  for (const [name, fn] of cases) {
    try { await fn() } catch (err) { failures.push({ name, error: err.message }) }
  }
  console.log(JSON.stringify({ file: path.join(WEB, 'index.html'), passed: cases.length - failures.length, failed: failures.length, failures }, null, 2))
  if (failures.length) process.exitCode = 1
})()
