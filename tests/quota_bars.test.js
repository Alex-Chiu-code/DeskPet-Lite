// 額度條樣式（app/web/quota-bars.js）：node --test tests/quota_bars.test.js
process.env.TZ = 'Asia/Shanghai'
const test = require('node:test')
const assert = require('node:assert')
const B = require('../app/web/quota-bars.js')

const bj = s => Date.parse(s + ':00+08:00') / 1000
const now = bj('2026-10-21T10:00')   // 週三

test('顏色三檔：多於 30% 藍、10%–30% 橙、10% 及以下紅', () => {
  assert.deepStrictEqual([100, 31, 30, 11, 10, 0].map(B.level), ['ok', 'ok', 'mid', 'mid', 'low', 'low'])
})

test('重置時間短寫：24 小時內、7 天內、更遠', () => {
  assert.equal(B.shortWhen(now + 5.6 * 3600, now), '15:36')
  assert.equal(B.shortWhen(bj('2026-10-22T03:40'), now), '3:40')   // 不補零
  assert.equal(B.shortWhen(bj('2026-10-26T08:00'), now), '週一')
  assert.equal(B.shortWhen(bj('2026-11-02T08:00'), now), '11/2')
})

test('有 bars、只有一個池：每個窗口一行', () => {
  const r = B.of({ text: 'x', bars: [{ label: '5小時', left: 0.91, reset: now + 3600 }, { label: '本週', left: 0.25 }] }, now)
  assert.deepStrictEqual(r.rows, [
    { kind: 'bar', label: '5小時', pct: 91, level: 'ok', when: '11:00' },
    { kind: 'bar', label: '本週', pct: 25, level: 'mid', when: null }])
  assert.equal(r.note, null)
})

test('Gemini 有幾個池：每個池只畫一條（和文字樣式一樣按 pickBar 挑），不是每個窗口一條', () => {
  const H = 3600, D = 86400
  const bars = [
    { label: 'Gemini 5小時', left: 1, reset: now + 5 * H, group: 'Gemini' }, { label: 'Gemini 本週', left: 0.99, reset: now + 3 * D, group: 'Gemini' },
    { label: 'Argon 本週', left: 0.46, reset: now + 4 * D, group: 'Argon' },
    { label: 'Claude/GPT 5小時', left: 1, reset: now + 5 * H, group: 'Claude/GPT' }, { label: 'Claude/GPT 本週', left: 1, reset: now + 6 * D, group: 'Claude/GPT' }]
  const r = B.of({ text: 'x', bars }, now)
  assert.deepStrictEqual(r.rows.map(x => [x.label, x.pct]), [['Gemini 本週', 99], ['Argon 本週', 46], ['Claude/GPT 本週', 100]])
})

test('剩餘 10% 算快用完（紅），過了重置時間算滿、不寫時間', () => {
  assert.equal(B.of({ text: 'x', bars: [{ label: '5小時', left: 0.1, reset: now + 60 }] }, now).rows[0].level, 'low')
  assert.deepStrictEqual(B.of({ text: 'x', bars: [{ label: '5小時', left: 0.05, reset: now - 60 }] }, now).rows[0],
    { kind: 'bar', label: '5小時', pct: 100, level: 'ok', when: null })
})

test('沒有 bars 時從文字拆（舊版 Claude mod）：時間用文字裡原樣的', () => {
  const r = B.of({ text: '5小時 剩餘 91% ｜ 本週 剩餘 8% · 10/26 重置', low: true }, now)
  assert.deepStrictEqual(r.rows.map(x => [x.label, x.pct, x.level, x.when]), [['5小時', 91, 'ok', null], ['本週', 8, 'low', '10/26']])
})

test('拆字：「· 15:20 的數據」進 note；q.note 優先', () => {
  assert.equal(B.of({ text: '5小時 剩餘 40% · 15:20 的數據' }, now).note, '15:20 的數據')
  assert.equal(B.of({ text: 'x', bars: [{ label: '本週', left: 0.4 }], note: '15:20 的數據' }, now).note, '15:20 的數據')
})

test('拆不動的段落保留成文字行；一根條都沒有（只有餘額）時返回 null，整塊照舊按文字樣式畫', () => {
  assert.deepStrictEqual(B.of({ text: '5小時 剩餘 50% ｜ 餘額 ¥4.96', low: true }, now).rows[1], { kind: 'text', text: '餘額 ¥4.96', low: true })
  assert.equal(B.of({ text: '餘額 ¥4.96', low: true }, now), null)
})

test('沒有額度 → null', () => {
  assert.equal(B.of(null, now), null)
  assert.equal(B.of({ text: '' }, now), null)
})

// 名牌下的額度表是固定四列的網格（名字、條、百分比、時間）。兩條都過了重置時間（都沒時間）時，
// 每行只畫三格會讓下一行的名字擠進上一行的第四格：「5小時 ▬ 100% 本週」，第二行只剩條和百分比
test('每行都佔滿四格：都沒有重置時間時也留空的時間格，不會串到下一行', () => {
  const el = fakeEl()
  B.render(el, B.of({ text: 'x', bars: [{ label: '5小時', left: 1, reset: now - 60 }, { label: '本週', left: 1, reset: now - 60 }] }, now))
  assert.deepStrictEqual(el.children.map(r => r.children.map(c => c.className)),
    [['ql', 'qtrack', 'qp', 'qt'], ['ql', 'qtrack', 'qp', 'qt']])
})

function fakeEl() {
  const make = tag => ({ tag, className: '', textContent: '', style: {}, children: [],
    append(...xs) { this.children.push(...xs) }, replaceChildren(...xs) { this.children = xs } })
  global.document = { createElement: make }
  return make('div')
}

test('快用完：過了重置時間、還沒新數據就算恢復（姿態別一直累）', () => {
  const five = { label: '5小時', left: 0.03, reset: now + 3600 }, week = { label: '本週', left: 0.8, reset: now + 5 * 86400 }
  assert.equal(B.lowNow({ low: true, bars: [five, week] }, now), true)
  assert.equal(B.lowNow({ low: true, bars: [five, week] }, now + 3601), false)   // 5 小時窗口重置了
  assert.equal(B.lowNow({ low: true, bars: [five, { ...week, left: 0.05 }] }, now + 3601), true)   // 本週也快用完、還沒重置
  assert.equal(B.lowNow({ low: false, bars: [five] }, now), false)
  assert.equal(B.lowNow({ low: true, text: '餘額 ¥1' }, now + 99999), true)   // 沒有 bars（餘額）：照原本的
  assert.equal(B.lowNow({ low: true, bars: [{ label: '5小時', left: 0.02 }] }, now + 99999), true)   // 不知道什麼時候重置：照原本的
  assert.equal(B.lowNow(null, now), false)
})
