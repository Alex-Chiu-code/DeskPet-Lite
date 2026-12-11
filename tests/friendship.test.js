const test = require('node:test')
const assert = require('node:assert/strict')
const F = require('../app/web/friendship.js')

// 用本地時間構造，日期邊界跟著本機時區走，不依賴時區
const at = (d, h, min = 0) => new Date(2026, 9, d, h, min).getTime()

test('pairKey 按字典序用 + 連起來；同角色為 null', () => {
  assert.equal(F.pairKey('gpt', 'claude'), 'claude+gpt')
  assert.equal(F.pairKey('claude', 'gpt'), 'claude+gpt')
  assert.equal(F.pairKey('gpt', 'gpt'), null)
})

test('同角色、未知 kind 不加點，store 不變', () => {
  const store = { 'claude+gpt': { points: 5, day: '2026-10-31', today: 5, lastCowork: 0 } }
  assert.deepEqual(F.award(store, 'gpt', 'gpt', 'together', at(31, 10)), store)
  assert.deepEqual(F.award(store, 'gpt', 'claude', 'hug', at(31, 10)), store)
})

test('四種加點：together +1、cowork +2、cofinish +2、pats +2', () => {
  const now = at(31, 10)
  assert.equal(F.award({}, 'gpt', 'claude', 'together', now)['claude+gpt'].points, 1)
  assert.equal(F.award({}, 'gpt', 'claude', 'cowork', now)['claude+gpt'].points, 2)
  assert.equal(F.award({}, 'gpt', 'claude', 'cofinish', now)['claude+gpt'].points, 2)
  assert.equal(F.award({}, 'gpt', 'claude', 'pats', now)['claude+gpt'].points, 2)
  const rec = F.award({}, 'claude', 'gpt', 'together', now)['claude+gpt']
  assert.deepEqual(rec, { points: 1, day: '2026-10-31', today: 1, lastCowork: 0 })
})

test('award 返回新對象，不改原對象', () => {
  const store = { 'claude+gpt': { points: 5, day: '2026-10-31', today: 5, lastCowork: 0 } }
  const snapshot = JSON.parse(JSON.stringify(store))
  const next = F.award(store, 'gpt', 'claude', 'pats', at(31, 10))
  assert.notEqual(next, store)
  assert.deepEqual(store, snapshot)
  assert.equal(next['claude+gpt'].points, 7)
})

test('10 分鐘內兩次 cowork 只加 2；過了 10 分鐘再加', () => {
  let s = F.award({}, 'gpt', 'claude', 'cowork', at(31, 10, 0))
  s = F.award(s, 'claude', 'gpt', 'cowork', at(31, 10, 9))
  assert.equal(s['claude+gpt'].points, 2)
  s = F.award(s, 'gpt', 'claude', 'cowork', at(31, 10, 10))
  assert.equal(s['claude+gpt'].points, 4)
})

test('每天沒有上限（2026-12-11）；today 記今天加了多少，跨天重新算', () => {
  let s = {}
  for (let i = 0; i < 14; i++) s = F.award(s, 'gpt', 'claude', 'together', at(31, 10))
  assert.equal(s['claude+gpt'].points, 14)
  s = F.award(s, 'gpt', 'claude', 'cowork', at(31, 11))
  assert.equal(s['claude+gpt'].points, 16)
  s = F.award(s, 'gpt', 'claude', 'pats', at(31, 12))
  assert.equal(s['claude+gpt'].points, 18)
  for (let i = 0; i < 15; i++) s = F.award(s, 'gpt', 'claude', 'pats', at(31, 13))
  assert.equal(s['claude+gpt'].points, 48)
  assert.equal(s['claude+gpt'].today, 48)
  assert.equal(F.award(s, 'gpt', 'claude', 'chat', at(31, 14)), s)   // 聊天不加好感
  // 別的對不受影響
  s = F.award(s, 'gpt', 'deepseek', 'pats', at(31, 12))
  assert.equal(s['deepseek+gpt'].points, 2)
  // 第二天（本地日期）重新算
  s = F.award(s, 'gpt', 'claude', 'pats', new Date(2026, 10, 1, 0, 5).getTime())
  assert.equal(s['claude+gpt'].points, 50)
  assert.equal(s['claude+gpt'].today, 2)
  assert.equal(s['claude+gpt'].day, '2026-11-01')
})

test('hearts：0–10 顆整心，門檻 15/35/65/105/150/200/255/315/380/450（前快後慢）', () => {
  const cases = [[0, 0], [14, 0], [15, 1], [34, 1], [35, 2], [65, 3], [104, 3], [105, 4], [150, 5],
    [200, 6], [255, 7], [314, 7], [315, 8], [380, 9], [449, 9], [450, 10], [9999, 10]]
  for (const [p, h] of cases) assert.equal(F.hearts(p), h, `points ${p}`)
})

test('partial：正在攢的那顆攢到幾分之幾，往下取到 ¼；滿 10 顆是 0', () => {
  // 第 1 顆 0–15；第 5 顆 105–150（要 45 分）
  const cases = [[0, 0], [3, 0], [4, 0.25], [7, 0.25], [8, 0.5], [12, 0.75], [14, 0.75], [15, 0],
    [105, 0], [116, 0], [117, 0.25], [127, 0.25], [128, 0.5], [138, 0.5], [139, 0.75], [149, 0.75], [150, 0], [449, 0.75], [450, 0], [9999, 0]]
  for (const [p, q] of cases) assert.equal(F.partial(p), q, `points ${p}`)
})

test('level：0 剛見面、1 認識了（1 顆心）、2 好朋友（4 顆）、3 摯友（8 顆）', () => {
  assert.deepEqual([0, 14, 15, 104, 105, 314, 315, 9999].map(F.level), [0, 0, 1, 1, 2, 2, 3, 3])
})

test('award 保留記錄裡別的字段（演過的關係 shown）', () => {
  const s = F.award({ 'claude+gpt': { points: 20, day: '2026-10-31', today: 0, lastCowork: 0, shown: 1 } }, 'claude', 'gpt', 'pats', at(31, 10))
  assert.equal(s['claude+gpt'].shown, 1)
})

test('rows：只列 points > 0，按點數從高到低，label 用名字（沒有名字用 id）', () => {
  const store = {
    'claude+gpt': { points: 20, day: '2026-10-31', today: 12, lastCowork: 0 },
    'deepseek+gpt': { points: 40, day: '2026-10-31', today: 15, lastCowork: 0 },
    'claude+deepseek': { points: 0, day: '2026-10-31', today: 0, lastCowork: 0 },
    'claude+qwen': { points: 3, day: '2026-10-31', today: 3, lastCowork: 0 },
  }
  const names = { claude: 'Claude', gpt: 'GPT', deepseek: 'DeepSeek' }
  assert.deepEqual(F.rows(store, names), [
    { a: 'deepseek', b: 'gpt', label: 'DeepSeek ♥ GPT', hearts: 2, partial: 0 },
    { a: 'claude', b: 'gpt', label: 'Claude ♥ GPT', hearts: 1, partial: 0.25 },
    { a: 'claude', b: 'qwen', label: 'Claude ♥ qwen', hearts: 0, partial: 0 },
  ])
  assert.deepEqual(F.rows({}, names), [])
})

test('merge：每對取分數高的；同分留網頁的；壞記錄和壞 key 不要；不是對象就原樣返回', () => {
  const rec = (points, extra = {}) => ({ points, day: '2026-11-01', today: 0, lastCowork: 0, ...extra })
  const local = { 'claude+gpt': rec(40), 'claude+qwen': rec(10, { shown: 1 }) }
  const saved = {
    'claude+gpt': rec(20),                 // 備份舊了：不往回拉
    'claude+qwen': rec(10),                // 同分：留網頁的（帶 shown）
    'deepseek+gpt': rec(70, { shown: 2 }), // 網頁這邊沒有：整條拿回來
    'gpt+claude': rec(99),                 // key 順序不對
    'claude+claude': rec(99),
    'gemini+grok': { points: 'x' },
    'glm+grok': { points: -1 },
  }
  const out = F.merge(local, saved)
  assert.deepEqual(out, { ...local, 'deepseek+gpt': rec(70, { shown: 2 }) })
  assert.equal(F.merge({ 'claude+gpt': rec(5) }, { 'claude+gpt': rec(30) })['claude+gpt'].points, 30)
  assert.equal(F.merge(local, local), local)
  assert.equal(F.merge(local, null), local)
  assert.equal(F.merge(local, [1]), local)
})

test('merge_keeps_giftShown_from_either_side', () => {
  const local = { 'claude+gpt': { points: 160, giftShown: true } }
  const saved = { 'claude+gpt': { points: 170 } }
  assert.deepEqual(F.merge(local, saved)['claude+gpt'], { points: 170, giftShown: true })
  assert.equal(F.merge({ 'claude+gpt': { points: 180 } }, { 'claude+gpt': { points: 150, giftShown: true } })['claude+gpt'].giftShown, true)
})

test('localDay 導出：本地日期 YYYY-MM-DD', () => {
  assert.equal(typeof F.localDay, 'function')
  assert.equal(F.localDay(new Date(2026, 10, 1, 0, 5).getTime()), '2026-11-01')
})

test('間隔常量', () => {
  assert.equal(F.TOGETHER_MS, 600_000)
  assert.equal(F.COFINISH_MS, 300_000)
  assert.equal(F.PATS_MS, 300_000)
})
