// 台詞與語音資料（app/web/dialogue.js、characters/*/dialogue.json）
const test = require('node:test')
const assert = require('node:assert')
const fs = require('fs')
const path = require('path')
const D = require('../app/web/dialogue.js')

const at = h => () => new Date(2026, 11, 11, h, 0, 0)

test('一句台詞：字串或物件；hours 跨午夜；weight 幾份放幾次', () => {
  const list = ['a', { text: 'b', hours: [22, 4] }, { text: 'c', weight: 3 }, { text: 'd', weight: 0 }]
  assert.deepEqual(D.texts(list, 12), ['a', 'c', 'c', 'c'])
  assert.deepEqual(D.texts(list, 23), ['a', 'b', 'c', 'c', 'c'])
  assert.deepEqual(D.texts(list, 3), ['a', 'b', 'c', 'c', 'c'])
  assert.equal(D.texts([{ text: 'x', hours: [8, 9] }], 12), undefined)
})

test('角色的台詞：皮膚疊在原版上、語音網址、說完接下一句的資料', () => {
  const raw = {
    a: { lines: { pat: ['摸'], greeting: ['你好'], chime: [{ text: '早', hours: [8, 8] }, { text: '午', hours: [12, 12] }] } },
    'a-skin': { lines: { pat: [{ text: '換衣服的摸', voice: 'p.ogg', next: { text: '接著說', voice: 'n.ogg' } }] } },
  }
  const plain = D.forCharacter(raw, 'a', { now: at(8) })
  assert.deepEqual(plain.lines.pat, ['摸'])
  assert.deepEqual(plain.lines.chime, ['早'])
  assert.equal(plain.greeting, '你好')
  const skin = D.forCharacter(raw, 'a', { skin: 'a-skin', base: 'file:///c/characters/', now: at(12) })
  assert.deepEqual(skin.lines.pat, ['換衣服的摸'])
  assert.deepEqual(skin.lines.chime, ['午'])
  assert.equal(skin.voice['換衣服的摸'], 'file:///c/characters/a-skin/voice/p.ogg')
  assert.equal(skin.voice['接著說'], 'file:///c/characters/a-skin/voice/n.ogg')
  assert.equal(D.textOf(skin.meta['換衣服的摸'].next), '接著說')
})

test('character.json 舊寫法的 lines（自訂角色）優先', () => {
  const d = D.forCharacter({ a: { lines: { pat: ['新'] } } }, 'a', { legacy: { pat: ['舊'], hum: ['哼'] } })
  assert.deepEqual(d.lines.pat, ['舊'])
  assert.deepEqual(d.lines.hum, ['哼'])
})

test('repo 裡的 dialogue.json 都讀得進來、寫了 voice 的音檔都在', () => {
  const dir = path.join(__dirname, '..', 'characters')
  const raw = D.fromDisk(dir)
  assert.ok(raw._default?.lines?.idle, '沒有共用預設台詞')
  const walk = (e, folder) => {
    if (!e || typeof e !== 'object') return
    if (Array.isArray(e)) return e.forEach(x => walk(x, folder))
    if (typeof e.voice === 'string') assert.ok(fs.existsSync(path.join(dir, folder, 'voice', e.voice)), `${folder} 缺音檔 ${e.voice}`)
    for (const v of Object.values(e)) walk(v, folder)
  }
  for (const [folder, d] of Object.entries(raw)) walk(d, folder)
})

test('互聊：別人的皮膚和她的整套可以寫在她自己的資料夾（skinPairsWith）', () => {
  const P = require('../app/web/pair-chat.js')
  const tiers = [[[['x', '一'], ['claude', '二']]], [], []]
  P.load({ x: { pairChat: { skinPairsWith: { 'claude-saint': tiers } } } })
  try { assert.deepEqual(P.SKIN_PAIRS['claude-saint'].x, tiers) } finally { P.load(D.fromDisk()) }
})
