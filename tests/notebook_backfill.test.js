const test = require('node:test')
const assert = require('node:assert/strict')
const N = require('../app/web/notebook.js')
const B = require('../app/web/notebook-backfill.js')

const at = (m, d, h, min = 0, sec = 0) => new Date(2026, m - 1, d, h, min, sec).getTime()
const S = 1000

test('characterForModel：和鉤子的對照表一樣', () => {
  const cases = { 'claude-opus-5-5': 'claude', 'deepseek-chat': 'deepseek', 'glm-4.6': 'glm', 'coder-model': 'qwen',
    'x-ai/grok-4.7': 'grok', 'gemini-3-pro': 'gemini', 'gpt-6.1-sol': 'gpt', 'kimi-k2': 'kimi', 'o3-mini': 'gpt',
    'Qwen3-Coder': 'qwen', '<synthetic>': null, '': null }
  for (const [m, ch] of Object.entries(cases)) assert.equal(B.characterForModel(m), ch, m)
  assert.equal(B.characterForModel(undefined), null)
})

const T0 = at(11, 1, 10)
const claude = events => [{ source: 'claude-code', events }]

test('Claude：一輪從你發的那句到她最後一句回覆', () => {
  const r = B.roundsOf(claude([
    { t: T0, k: 'p' }, { t: T0 + 10 * S, k: 'a', m: 'claude-x' }, { t: T0 + 40 * S, k: 'a', m: 'claude-x' },
    { t: T0 + 100 * S, k: 'p' }, { t: T0 + 130 * S, k: 'a', m: 'claude-x' },
  ]))
  assert.deepEqual(r, [{ ch: 'claude', start: T0, end: T0 + 40 * S }, { ch: 'claude', start: T0 + 100 * S, end: T0 + 130 * S }])
})

test('Claude：事件順序亂也按時間排', () => {
  const r = B.roundsOf(claude([{ t: T0 + 10 * S, k: 'a', m: 'claude-x' }, { t: T0, k: 'p' }]))
  assert.deepEqual(r, [{ ch: 'claude', start: T0, end: T0 + 10 * S }])
})

test('Claude：發了沒回的不算一輪；開頭沒有提問的回覆也不算', () => {
  const r = B.roundsOf(claude([{ t: T0 - 5 * S, k: 'a', m: 'claude-x' }, { t: T0, k: 'p' }, { t: T0 + 5 * S, k: 'p' }, { t: T0 + 9 * S, k: 'a', m: 'claude-x' }, { t: T0 + 20 * S, k: 'p' }]))
  assert.deepEqual(r, [{ ch: 'claude', start: T0 + 5 * S, end: T0 + 9 * S }])
})

test('Claude：一輪的角色按最後一句回覆的模型算（中途換成 DeepSeek）', () => {
  const r = B.roundsOf(claude([{ t: T0, k: 'p' }, { t: T0 + S, k: 'a', m: 'claude-x' }, { t: T0 + 2 * S, k: 'a', m: 'deepseek-chat' }]))
  assert.equal(r[0].ch, 'deepseek')
})

test('Codex：一整輪直接給；沒有模型名、認不出的模型都算 GPT（同鉤子）', () => {
  const r = B.roundsOf([{ source: 'codex', events: [
    { t: T0, k: 'r', m: '', end: T0 + 60 * S }, { t: T0 + 100 * S, k: 'r', m: 'my-local', end: T0 + 120 * S },
    { t: T0 + 200 * S, k: 'r', m: 'deepseek-v4', end: T0 + 210 * S },
  ] }])
  assert.deepEqual(r.map(x => x.ch), ['gpt', 'gpt', 'deepseek'])
  assert.equal(r[0].end, T0 + 60 * S)
})

test('Claude Code 裡認不出的模型算 Claude（同鉤子）', () => {
  const r = B.roundsOf(claude([{ t: T0, k: 'p' }, { t: T0 + S, k: 'a', m: 'local-llama' }]))
  assert.equal(r[0].ch, 'claude')
})

test('對應的角色沒裝：算給那個程序默認的角色（同鉤子）', () => {
  const r = B.roundsOf(claude([{ t: T0, k: 'p' }, { t: T0 + S, k: 'a', m: 'kimi-k2' }]), ['claude', 'gpt'])
  assert.equal(r[0].ch, 'claude')
})

test('不認識的來源跳過', () => {
  assert.deepEqual(B.roundsOf([{ source: 'other', events: [{ t: T0, k: 'r', m: 'gpt-5', end: T0 + S }] }]), [])
})

const payload = files => ({ installedAt: at(10, 5, 0), files })

test('補算：裝 DeskPet-Lite 之前的輪單獨記 before', () => {
  const s = B.apply(N.empty(at(11, 2, 0)), payload(claude([
    { t: at(10, 1, 10), k: 'p' }, { t: at(10, 1, 10, 5), k: 'a', m: 'claude-x' },
    { t: at(10, 6, 10), k: 'p' }, { t: at(10, 6, 10, 5), k: 'a', m: 'claude-x' },
  ])))
  assert.equal(s.chars.claude.before, 1)
  assert.equal(s.chars.claude.rounds, 1)
})

test('補算：新版開始記之後（liveSince 起）的輪不算，免得和實時記的重複', () => {
  const s = B.apply(N.empty(at(10, 6, 12)), payload(claude([
    { t: at(10, 6, 10), k: 'p' }, { t: at(10, 6, 10, 5), k: 'a', m: 'claude-x' },
    { t: at(10, 6, 12, 1), k: 'p' }, { t: at(10, 6, 12, 5), k: 'a', m: 'claude-x' },
  ])))
  assert.equal(s.chars.claude.rounds, 1)
})

test('補算：記下安裝日、標上已補算；再補一次原樣返回', () => {
  const s = B.apply(N.empty(at(11, 2, 0)), payload([]))
  assert.equal(s.installedAt, at(10, 5, 0))
  assert.equal(s.backfilled, true)
  assert.equal(B.apply(s, payload(claude([{ t: at(10, 6, 10), k: 'p' }, { t: at(10, 6, 11), k: 'a', m: 'claude-x' }]))), s)
})

test('補算：小成就用當時的日期', () => {
  const s = B.apply(N.empty(at(11, 2, 0)), payload(claude([{ t: at(10, 6, 10), k: 'p' }, { t: at(10, 6, 11), k: 'a', m: 'claude-x' }])))
  assert.equal(s.chars.claude.milestones.round1, '2026-10-06')
})

test('補算：壞的輸入不崩（files 不是數組、事件缺字段）', () => {
  const s0 = N.empty(at(11, 2, 0))
  assert.equal(B.apply(s0, { installedAt: at(10, 5, 0), files: null }).backfilled, true)
  const s = B.apply(s0, payload([{ source: 'claude-code', events: [null, { k: 'p' }, { t: 'x', k: 'a' }, { t: at(10, 6, 10), k: 'p' }, { t: at(10, 6, 11), k: 'a', m: 'claude-x' }] }]))
  assert.equal(s.chars.claude.rounds, 1)
})
