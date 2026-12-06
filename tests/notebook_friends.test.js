// 小本子第二頁：朋友留言的文案和挑法（notebook-friends.js）
const test = require('node:test')
const assert = require('node:assert/strict')
const NF = require('../app/web/notebook-friends.js')

const SEVEN = ['claude', 'deepseek', 'gemini', 'glm', 'gpt', 'grok', 'qwen', 'kimi', 'doubao']
const facts = { first: new Date(2026, 9, 28, 10).getTime(), minutes: 600, days: 12, rounds: 340, pats: 128 }
const days = n => Array.from({ length: n }, (_, i) => { const d = new Date(2026, 10, 1 + i); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` })
const sig = b => JSON.stringify(b)

test('same_day_same_block：同一天打開看到的一樣', () => {
  const a = NF.block({ owner: 'claude', friend: 'deepseek', level: 2, facts, day: '2026-11-09' })
  const b = NF.block({ owner: 'claude', friend: 'deepseek', level: 2, facts, day: '2026-11-09' })
  assert.equal(sig(a), sig(b))
})

test('next_day_may_change：30 天裡至少出現 2 種', () => {
  for (const level of [0, 1, 2, 3]) {
    const seen = new Set(days(30).map((day, i) => sig(NF.block({ owner: 'claude', friend: 'deepseek', level, facts: { ...facts, days: facts.days + i }, day }).lines)))
    assert.ok(seen.size >= 2, `level ${level} 只有 ${seen.size} 種`)
  }
})

test('level_controls_amount：剛見面一句；好朋友有回覆、貼紙；摯友來回幾句、貼紙、合照', () => {
  for (const day of days(10)) {
    const l0 = NF.block({ owner: 'claude', friend: 'gpt', level: 0, facts, day })
    assert.equal(l0.lines.length, 1)
    assert.equal(l0.lines[0].who, 'gpt')
    assert.equal(l0.sticker, null); assert.equal(l0.photo, null); assert.ok(l0.hint)
    const l2 = NF.block({ owner: 'claude', friend: 'gpt', level: 2, facts, day })
    assert.ok(l2.lines.length >= 2 && l2.lines.some(l => l.who === 'claude'), sig(l2))
    assert.ok(l2.sticker); assert.equal(l2.photo, null); assert.ok(l2.hint)
    const l3 = NF.block({ owner: 'claude', friend: 'gpt', level: 3, facts, day })
    assert.ok(l3.lines.length >= 2 && l3.lines.some(l => l.who === 'claude') && l3.lines.some(l => l.who === 'gpt'), sig(l3))
    assert.ok(l3.sticker); assert.deepEqual(l3.photo, { date: facts.first }); assert.equal(l3.hint, null)
    assert.equal(NF.block({ owner: 'claude', friend: 'gpt', level: 3, facts: { ...facts, first: 0 }, day }).photo, null)
  }
})

test('msg_all_directed_pairs：七個角色兩兩、兩個方向，好朋友和摯友每格至少 4 條', () => {
  for (const w of SEVEN) for (const o of SEVEN) if (w !== o) for (const level of [2, 3]) {
    const list = NF.MSG[w]?.[o]?.[level]
    assert.ok(list && list.length >= 4, `${w}→${o} ${level}`)
  }
})

test('lengths：寫的人每句不超過 24 字，回覆不超過 14 字，數字模板填滿後不超過 24 字', () => {
  const said = (who, t, max) => assert.ok(t.length > 0 && [...t].length <= max, `${who}: ${t}`)
  for (const w of Object.keys(NF.MSG)) for (const o of Object.keys(NF.MSG[w])) for (const level of [2, 3]) for (const m of NF.MSG[w][o][level]) {
    for (const [who, t] of m.t) said(`${w}→${o}`, t, who === w ? 24 : 14)
    if (m.r) said(`${w}→${o} 回覆`, m.r, 14)
  }
  for (const [w, by] of Object.entries(NF.GREET)) for (const level of [0, 1]) {
    assert.ok(by[level].length >= 3, `GREET ${w} ${level}`)
    for (const m of by[level]) for (const t of m.t) said(w, t, 24)
  }
  for (const [w, list] of Object.entries(NF.DATA_MSG)) {   // 只有「認識了」這檔用
    assert.ok(list.length >= 2, `DATA_MSG ${w}`)
    for (const t of list) { assert.ok(!/\{(?!h\}|d\})/.test(t), `只能用 {h} {d}：${t}`); said(w, t.replace(/\{[hd]\}/g, '99999'), 24) }
  }
  for (const w of [...SEVEN, '*']) {
    assert.ok(NF.GREET[w] && NF.DATA_MSG[w] && NF.STICKER[w]?.length && NF.CAMEO[w]?.length, w)
    for (const c of NF.CAMEO[w]) assert.ok((c.text && [...c.text].length <= 24) || (c.stamp && [...c.stamp].length <= 6), JSON.stringify(c))
  }
  for (const level of [0, 1, 2]) assert.ok(NF.HINT[level])
})

test('數字留言填的是真數字；用不上的數（沒一起站滿一小時）不挑', () => {
  const seen = new Set()
  for (const day of days(60)) for (const l of NF.block({ owner: 'claude', friend: 'deepseek', level: 1, facts: { ...facts, minutes: 30 }, day }).lines) {
    assert.ok(!/\{|\}/.test(l.text), l.text)
    assert.ok(!/ 0 個小時| 0 小時/.test(l.text), l.text)
    seen.add(l.text)
  }
  assert.ok([...seen].some(t => /12|340|128|10 月 28 日/.test(t)), [...seen].join(' / '))
})

// 2026-11-18：好朋友、摯友只寫具體小事，不用數字句（以前好朋友有一半概率把「10 月 13 日第一次見到你」硬拼在留言前面，兩件事擠一條）
test('close_friends_no_numbers：好朋友、摯友的留言裡沒有數字句（自定義角色也一樣）', () => {
  const odd = { first: new Date(2026, 6, 23).getTime(), minutes: 4321 * 60, days: 777, rounds: 6543, pats: 9876 }
  const marks = /4321|777|6543|9876|7 月 23 日/
  for (const day of days(40)) for (const level of [2, 3]) {
    for (const w of [...SEVEN, 'alice']) for (const o of SEVEN) if (w !== o) {
      for (const l of NF.block({ owner: o, friend: w, level, facts: odd, day }).lines) assert.ok(!marks.test(l.text), `${w}→${o} ${level}: ${l.text}`)
    }
  }
})

test('generic_owner_and_friend：自定義角色（kimi）用通用的，不空', () => {
  for (const level of [0, 1, 2, 3]) for (const [owner, friend] of [['kimi', 'claude'], ['claude', 'kimi'], ['kimi', 'alice']]) {
    const b = NF.block({ owner, friend, level, facts, day: '2026-11-09' })
    assert.ok(b.lines.length >= 1 && b.lines.every(l => l.text), `${owner}/${friend}/${level}: ${sig(b)}`)
    assert.equal(b.lines[0].who, friend)
  }
})

test('cameo_rules：至少兩個朋友、有一個好朋友以上才有；隔天出現；說話的是另一個朋友', () => {
  const day = '2026-11-09'
  assert.equal(NF.cameo({ owner: 'claude', friends: [{ id: 'grok', level: 3 }], day }), null)
  assert.equal(NF.cameo({ owner: 'claude', friends: [{ id: 'grok', level: 1 }, { id: 'gpt', level: 1 }], day }), null)
  const friends = [{ id: 'deepseek', level: 3 }, { id: 'grok', level: 2 }, { id: 'gpt', level: 1 }]
  const got = days(10).map(day => NF.cameo({ owner: 'claude', friends, day }))
  const shown = got.filter(Boolean)
  assert.ok(shown.length >= 2 && shown.length <= 8, `10 天出現 ${shown.length} 次`)
  for (const c of shown) {
    assert.notEqual(c.who, 'deepseek', '插嘴的不是第一個（心最多的）那個')
    assert.ok(['grok', 'gpt'].includes(c.who))
    assert.ok(c.text || c.stamp)
  }
  assert.equal(sig(NF.cameo({ owner: 'claude', friends, day })), sig(NF.cameo({ owner: 'claude', friends, day })))
})

test('rotate_cycles_without_repeat：一輪裡不重複，下一輪從頭來', () => {
  const list = ['a', 'b', 'c', 'd']
  const got = [0, 1, 2, 3].map(i => NF.rotate(list, 'claude|gpt|msg', i))
  assert.equal(new Set(got).size, 4)
  assert.equal(NF.rotate(list, 'claude|gpt|msg', 4), got[0])
})

test('block_rotates_by_days：按認識的天數輪流，和哪天打開無關', () => {
  const n = NF.MSG.gpt.claude[3].length
  const text = (days, day) => NF.block({ owner: 'claude', friend: 'gpt', level: 3, day, facts: { days } }).lines.map(l => l.text).join()
  const seen = new Set()
  for (let d = 0; d < n; d++) seen.add(text(d, '2026-11-01'))
  assert.equal(seen.size, n)
  assert.equal(text(1, '2026-11-01'), text(1, '2026-12-25'))
})
