const test = require('node:test')
const assert = require('node:assert')
const { covers, quotaIds } = require('../app/web/stand-in.js')

test('covers：寫了 "*" 響應所有別家 AI，但不包括她自己', () => {
  assert.strictEqual(covers('*', 'iris', 'claude'), true)
  assert.strictEqual(covers('*', 'iris', 'gpt'), true)
  assert.strictEqual(covers('*', 'iris', 'iris'), false)
})

test('covers：寫了列表只響應列表裡的', () => {
  assert.strictEqual(covers(['claude', 'gpt'], 'iris', 'claude'), true)
  assert.strictEqual(covers(['claude', 'gpt'], 'iris', 'deepseek'), false)
})

test('covers：容忍只寫一個字符串；沒寫 / 寫錯了的當沒寫', () => {
  assert.strictEqual(covers('claude', 'iris', 'claude'), true)
  assert.strictEqual(covers('claude', 'iris', 'gpt'), false)
  for (const bad of [undefined, null, '', [], {}, 3, true]) assert.strictEqual(covers(bad, 'iris', 'claude'), false)
  assert.strictEqual(covers('*', 'iris', undefined), false)
})

test('quotaIds：reactTo 列表裡的加上她自己；"*" 或沒寫就是全部', () => {
  const all = ['claude', 'deepseek', 'gemini', 'gpt', 'iris']
  assert.deepStrictEqual(quotaIds(['claude', 'gpt'], 'iris', all), ['claude', 'gpt', 'iris'])
  assert.deepStrictEqual(quotaIds('deepseek', 'iris', all), ['deepseek', 'iris'])
  assert.deepStrictEqual(quotaIds('*', 'iris', all), all)
  assert.deepStrictEqual(quotaIds(undefined, 'iris', all), all)
})

// ---- 連線與秘書模式（DeskPet-Lite）----
const S = require('../app/web/stand-in.js')
const C = { claude: {}, gemini: {}, gpt: {}, kimi: {}, 'egg-claude': { egg: true }, iris: { reactTo: ['claude'] } }

test('沒設過：連自己（加上 reactTo）、是秘書，記帳和以前一樣', () => {
  assert.deepStrictEqual(S.playsOf(null, C, 'claude'), ['claude'])
  assert.deepStrictEqual(S.playsOf(null, C, 'iris'), ['iris', 'claude'])
  assert.deepStrictEqual(S.creditTo(null, C, 'claude', ['gemini'], 'gemini'), ['claude'])
  assert.strictEqual(S.followTarget(null, C, 'claude', 'gemini'), 'claude')
  assert.deepStrictEqual(S.playsOf(null, C, 'egg-claude'), [])
})

test('秘書：在場的秘書演、累積；不是秘書不演不累積；都不在場記給自己那家（她是秘書的話）', () => {
  const L = { claude: { to: ['claude'], sec: false }, gemini: { to: ['gemini', 'claude'], sec: true }, kimi: { to: ['claude'] } }
  assert.deepStrictEqual(S.playsOf(L, C, 'claude'), [])
  assert.deepStrictEqual(S.creditTo(L, C, 'claude', ['gemini', 'gpt'], 'gemini'), ['gemini'])
  assert.deepStrictEqual(S.creditTo(L, C, 'claude', ['gpt'], 'gpt'), [])
  assert.deepStrictEqual(S.creditTo(L, C, 'claude', ['kimi'], 'kimi'), ['kimi'])
  assert.deepStrictEqual(S.creditTo(L, C, 'claude', ['gpt', 'kimi'], 'gpt'), ['kimi'], '站著的額外那隻是秘書也演、也累積')
  assert.deepStrictEqual(S.creditTo(L, C, 'claude', ['gemini', 'kimi'], 'gemini'), ['gemini', 'kimi'], '在場的秘書都累積')
  assert.deepStrictEqual(S.creditTo({}, C, 'gpt', ['claude'], 'claude'), ['gpt'])
})

test('跟隨工作事件：在演就不換；自己那家是秘書換她；不然第一位秘書', () => {
  const L = { claude: { to: ['claude'], sec: false }, gemini: { to: ['claude'], sec: true } }
  assert.strictEqual(S.followTarget(L, C, 'claude', 'gemini'), null)
  assert.strictEqual(S.followTarget(L, C, 'claude', 'gpt'), 'gemini')
  assert.strictEqual(S.followTarget({ claude: { to: [], sec: true } }, C, 'claude', 'gpt'), 'iris')
})
