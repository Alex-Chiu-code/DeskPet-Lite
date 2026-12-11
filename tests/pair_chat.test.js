const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('fs'), path = require('path')
const P = require('../app/web/pair-chat.js')
const F = require('../app/web/friendship.js')

// 上線的角色（不含彩蛋、皮膚）：characters/*/character.json 裡沒有 egg、skinOf 的
const DIR = path.join(__dirname, '..', 'characters')
const CHARS = fs.readdirSync(DIR).filter(id => {
  try { const j = JSON.parse(fs.readFileSync(path.join(DIR, id, 'character.json'), 'utf8')); return !j.egg && !j.skinOf } catch { return false }
}).sort()
const seq = list => { let i = 0; return () => list[i++ % list.length] }
const POSES = ['happy', 'listening', 'puffed', 'pat']
// 一段：兩句、兩個人各說一句、都是這一對裡的人、每句不長（氣泡放得下），寫了立繪的必須是認得的
// 一段兩句或三句（A → B → A），相鄰兩句不是同一個人
function checkExchange(key, who, lines) {
  assert.ok(lines.length === 2 || lines.length === 3, `${key} 一段 ${lines.length} 句`)
  for (let i = 1; i < lines.length; i++) assert.notEqual(lines[i - 1][0], lines[i][0], `${key} 同一個人自問自答`)
  for (const [w, text, pose] of lines) {
    assert.ok(who.includes(w), `${key} 裡出現了 ${w}`)
    assert.ok(typeof text === 'string' && text.length > 0 && text.length <= 14, `${key} 這句太長：${text}`)
    assert.ok(pose === undefined || POSES.includes(pose), `${key} 立繪 ${pose}`)
  }
}
const skinOf = id => { try { return JSON.parse(fs.readFileSync(path.join(DIR, id, 'character.json'), 'utf8')).skinOf } catch { return undefined } }

test('每一對都有臺詞：三檔、每檔至少六段（有三句來回的），兩個人輪著說、不重複', () => {
  assert.ok(CHARS.length >= 7)
  for (let i = 0; i < CHARS.length; i++) for (let j = i + 1; j < CHARS.length; j++) {
    const key = F.pairKey(CHARS[i], CHARS[j])
    assert.equal(P.keyOf(CHARS[j], CHARS[i]), key)
    const tiers = P.LINES[key]
    assert.ok(tiers, `缺 ${key}`)
    assert.equal(tiers.length, 3, key)
    for (const tier of tiers) {
      assert.ok(tier.length >= 6, `${key} 一檔只有 ${tier.length} 段`)
      assert.ok(tier.some(lines => lines.length === 3), `${key} 一檔沒有三句來回的`)
      for (const lines of tier) checkExchange(key, key.split('+'), lines)
    }
    const said = tiers.flat().flat().map(([, t]) => t)
    assert.equal(new Set(said).size, said.length, `${key} 有重複的句子：${said.filter((t, i) => said.indexOf(t) !== i)}`)
  }
  assert.equal(Object.keys(P.LINES).length, CHARS.length * (CHARS.length - 1) / 2, '不該有多餘的對')
})

test('心數分檔：0–3 / 4–7 / 8–10', () => {
  assert.deepEqual([0, 3, 4, 7, 8, 10].map(P.tierOf), [0, 0, 1, 1, 2, 2])
})

const base = { present: ['claude', 'gpt'], hearts10: () => 0, nowMs: 100 * 60_000, lastAt: 0 }

test('離上次不到 8 分鐘、擲沒中、湊不出一對閒著的：不說', () => {
  assert.equal(P.pick({ ...base, lastAt: base.nowMs - P.GAP_MS + 1, rnd: () => 0 }), null)
  assert.equal(P.pick({ ...base, rnd: () => P.CHANCE }), null)
  assert.equal(P.pick({ ...base, busy: ['gpt'], rnd: () => 0 }), null)
  assert.equal(P.pick({ ...base, present: ['claude', 'claude'], rnd: () => 0 }), null)
})

test('挑中：按心數拿那一檔；最近說過的不重複（全說過了再從頭來）', () => {
  const low = P.pick({ ...base, rnd: () => 0 })
  assert.equal(low.key, 'claude+gpt'); assert.equal(low.tier, 0)
  assert.deepEqual(low.lines.map(([w, t]) => [w, t]), P.LINES['claude+gpt'][0][0])
  const high = P.pick({ ...base, hearts10: k => k === 'claude+gpt' ? 9 : 0, rnd: () => 0 })
  assert.equal(high.tier, 2)
  const next = P.pick({ ...base, recent: [low.id], rnd: () => 0 })
  assert.equal(next.id, 'claude+gpt/0/1')
  const all = P.LINES['claude+gpt'][0].map((_, i) => `claude+gpt/0/${i}`)
  const again = P.pick({ ...base, recent: all, rnd: () => 0 })
  assert.equal(again.id, 'claude+gpt/0/0')
})

test('pick 的 extra：別處給的候選並進這一對這一檔', () => {
  const n = P.LINES['claude+gpt'][0].length
  const extra = (a, b, tier) => [{ id: `x/${a}+${b}/${tier}`, lines: [['gpt', '多的一段'], ['claude', '嗯']] }]
  const recent = P.LINES['claude+gpt'][0].map((_, i) => `claude+gpt/0/${i}`)
  const got = P.pick({ ...base, recent, extra, rnd: () => 0 })
  assert.equal(got.id, 'x/claude+gpt/0')
  assert.equal(got.lines[0][1], '多的一段')
  assert.ok(n >= 6)
})

test('三隻在場、一隻在忙：只在閒著的兩隻裡挑', () => {
  for (const r of [0, 0.5, 0.99]) {
    const got = P.pick({ ...base, present: ['claude', 'gpt', 'grok'], busy: ['claude'], rnd: seq([0, r, 0]) })
    assert.equal(got.key, 'gpt+grok')
  }
})

test('性格不一樣的皮膚：和每個別的角色都有整套（三檔、每檔至少兩段）；皮膚真的存在', () => {
  for (const [skin, pairs] of Object.entries(P.SKIN_PAIRS)) {
    const own = skinOf(skin)
    assert.ok(CHARS.includes(own), `${skin} 不是哪個角色的皮膚`)
    for (const other of CHARS.filter(c => c !== own)) {
      const tiers = pairs[other]
      assert.ok(tiers && tiers.length === 3, `${skin} 缺和 ${other} 的`)
      for (const tier of tiers) { assert.ok(tier.length >= 2); for (const lines of tier) checkExchange(`${skin}+${other}`, [own, other], lines) }
    }
  }
  for (const [key, tiers] of Object.entries(P.COMBOS)) {
    const who = key.split('+').map(w => skinOf(w) || w)
    assert.ok(who.every(w => CHARS.includes(w)), key)
    assert.equal(tiers.length, 3, key)
    for (const tier of tiers) { assert.ok(tier.length >= 2); for (const lines of tier) checkExchange(key, who, lines) }
  }
  for (const [skin, replies] of Object.entries(P.OUTFITS)) {
    assert.ok(CHARS.includes(skinOf(skin)), skin)
    for (const r of replies) assert.ok(r.length <= 14, r)
  }
  for (const [w, line] of Object.entries(P.PRAISE)) { assert.ok(CHARS.includes(skinOf(w) || w), w); assert.ok(line.length <= 14, line) }
})

const only = (wear, present, hearts = 0) => {
  const seen = new Set()
  for (let i = 0; i < 40; i++) {
    const r = [0, 0, ...Array(40).fill(0)].map((_, k) => k < 2 ? 0 : ((i * 7 + k) % 10) / 10)
    const got = P.pick({ ownShare: 1, present, hearts10: () => hearts, wear: ch => wear[ch] || '', nowMs: 1e9, recent: [...seen], rnd: seq(r) })
    seen.add(got.id)
  }
  return [...seen]
}

test('穿聖女的 Claude 和 DeepSeek：用聖女那套，不用原版', () => {
  const ids = only({ claude: 'claude-saint' }, ['claude', 'deepseek'])
  assert.ok(ids.length >= 2 && ids.every(id => id.startsWith('claude-saint+deepseek/0/')), ids.join())
  const got = P.pick({ ownShare: 1, present: ['claude', 'deepseek'], hearts10: () => 0, wear: ch => ch === 'claude' ? 'claude-saint' : '', nowMs: 1e9, rnd: () => 0 })
  assert.deepEqual(got.lines.map(([w, t]) => [w, t]), P.SKIN_PAIRS['claude-saint'].deepseek[0][0])
})

test('DeepSeek 穿 Claude 衛衣碰上 Claude（原版 / 聖女）：專屬那組，不誇衣服', () => {
  for (const [wear, key] of [[{ deepseek: 'deepseek-hoodie' }, 'claude+deepseek-hoodie'], [{ deepseek: 'deepseek-hoodie', claude: 'claude-saint' }, 'claude-saint+deepseek-hoodie']]) {
    const ids = only(wear, ['claude', 'deepseek'], 9)
    assert.ok(ids.every(id => id.startsWith(key + '/2/')), ids.join())
  }
  const ids = only({ claude: 'claude-saint', gpt: 'gpt-onesie' }, ['claude', 'gpt'], 5)
  assert.ok(ids.every(id => id.startsWith('claude-saint+gpt-onesie/1/')), ids.join())
})

test('只是換裝：原版臺詞照用，再多一段對方誇衣服、她按衣服回', () => {
  const ids = only({ deepseek: 'deepseek-knit' }, ['deepseek', 'grok'])
  assert.ok(ids.includes('deepseek-knit+grok/outfit') && ids.some(id => id.startsWith('deepseek+grok/0/')), ids.join())
  let got
  for (let i = 0; i < 50 && !(got && got.id.endsWith('/outfit')); i++) got = P.pick({ ownShare: 1, present: ['deepseek', 'grok'], hearts10: () => 0, wear: ch => ch === 'deepseek' ? 'deepseek-knit' : '', nowMs: 1e9, rnd: seq([0, 0, 0.99, i % 2 ? 0.9 : 0]) })
  assert.equal(got.lines[0][0], 'grok'); assert.equal(got.lines[0][1], P.PRAISE.grok)
  assert.equal(got.lines[1][0], 'deepseek'); assert.ok(P.OUTFITS['deepseek-knit'].includes(got.lines[1][1]))
})

test('說話時挑立繪：寫了用寫的，沒寫按字面（胖 → 鼓臉，！～ → 開心，？ → 傾聽，別的不換）', () => {
  assert.equal(P.poseOf('你不許說我胖哦'), 'puffed')
  assert.equal(P.poseOf('借、借來穿一下嘛！'), 'happy')
  assert.equal(P.poseOf('就碰一下嘛 :3'), 'happy')
  assert.equal(P.poseOf('那件衛衣……是我的？'), 'listening')
  assert.equal(P.poseOf('……規矩的卷軸。'), null)
  const got = P.pick({ ownShare: 1, present: ['claude', 'gpt'], hearts10: () => 9, wear: ch => ch === 'gpt' ? 'gpt-onesie' : '', nowMs: 1e9, rnd: seq([0, 0, 0.6]) })
  assert.deepEqual(got.lines[1], ['gpt', '嗯……軟的哦。', 'pat'])
})

const withLevel = () => {
  const skins = fs.readdirSync(DIR).filter(id => CHARS.includes(skinOf(id)))
  return [...CHARS, ...skins]
}
test('升級臺詞：每個角色和每套皮膚都有三檔，不長', () => {
  for (const w of withLevel()) {
    const lines = P.LEVEL_LINES[w]
    assert.ok(lines && lines.length === 3, `缺 ${w}`)
    for (const l of lines) assert.ok(l.length > 0 && l.length <= 14, `${w} 這句太長：${l}`)
  }
})

test('升級臺詞的立繪：每句一張、各角色都畫了，不是一律同一張', () => {
  for (const w of withLevel()) {
    const poses = P.LEVEL_POSES[w]
    assert.ok(poses && poses.length === 3, `缺 ${w}`)
    const files = fs.readdirSync(path.join(DIR, w))
    for (const p of poses) assert.ok(files.some(f => f === p + '.webp' || f.startsWith(p + '-')), `${w} 沒畫 ${p}`)
  }
  assert.ok(new Set(Object.values(P.LEVEL_POSES).flat()).size >= 4)
})

test('levelUp：新皮膚還沒寫升級臺詞時說原角色那句', () => {
  const up = P.levelUp({ present: ['gpt', 'grok'], shownOf: () => 0, rnd: () => 0, levelOf: () => 1, wear: ch => ch === 'gpt' ? 'gpt-not-yet' : '' })
  assert.deepEqual(up.lines.find(([w]) => w === 'gpt').slice(1, 3), [P.LEVEL_LINES.gpt[0], P.LEVEL_POSES.gpt[0]])
})

test('levelUp：升了級沒演過才演；只演最高那檔；在忙的不算；按穿的說', () => {
  const base = { present: ['claude', 'gpt', 'grok'], shownOf: () => 0, rnd: () => 0 }
  assert.equal(P.levelUp({ ...base, levelOf: () => 0 }), null)
  const up = P.levelUp({ ...base, levelOf: k => k === 'gpt+grok' ? 2 : 0, wear: ch => ch === 'gpt' ? 'gpt-onesie' : '' })
  assert.equal(up.key, 'gpt+grok'); assert.equal(up.level, 2)
  assert.deepEqual(up.lines, [['gpt', P.LEVEL_LINES['gpt-onesie'][1], P.LEVEL_POSES['gpt-onesie'][1], 'friend_up'], ['grok', P.LEVEL_LINES.grok[1], P.LEVEL_POSES.grok[1], 'friend_up']])
  assert.equal(P.levelUp({ ...base, levelOf: () => 2, shownOf: () => 2 }), null)
  assert.equal(P.levelUp({ ...base, busy: ['grok'], levelOf: k => k === 'gpt+grok' ? 1 : 0 }), null)
  assert.equal(P.levelUp({ ...base, levelOf: () => 3, shownOf: () => 1 }).level, 3)
})

test('閒聊間隔至少 8 分鐘', () => { assert.equal(P.GAP_MS, 8 * 60_000) })

test('氣泡停留按字數：最少 12 秒、最多 20 秒', () => {
  assert.equal(P.bubbleMs('你好'), 12000)
  assert.equal(P.bubbleMs('一二三四五六七八九十一二三四'), 16800)
  assert.equal(P.bubbleMs('字'.repeat(40)), 20000)
})

test('一段的時間表：後一句等前一句顯示一陣再接', () => {
  const lines = [['claude', '吃了嗎？'], ['deepseek', '吃了三碗白米飯！'], ['claude', '……']]
  const s = P.schedule(lines)
  assert.deepEqual(s.map(x => x.at), [0, P.replyAfter('吃了嗎？'), P.replyAfter('吃了嗎？') + P.replyAfter('吃了三碗白米飯！')])
  assert.deepEqual(s.map(x => x.ms), lines.map(([, t]) => P.bubbleMs(t)))
  assert.equal(P.replyAfter('吃了嗎？'), 4400)
  assert.equal(P.replyAfter('字'.repeat(30)), 5400)
})

// ---- 朝 AIC 方向（2026-12-11）：任何兩隻都能聊（通用對話）、時段對話、互相摸頭 ----
test('通用對話：三檔、每段兩到三句、兩個人輪著說；時段對話也是', () => {
  assert.equal(P.GENERIC.length, 3)
  const check = lines => {
    assert.ok(lines.length >= 2 && lines.length <= 3)
    lines.forEach(([who, text], i) => { assert.equal(who, i % 2); assert.ok(text.length <= 20, text) })
  }
  for (const tier of P.GENERIC) { assert.ok(tier.length >= 6); tier.forEach(check) }
  for (const list of Object.values(P.TIMED)) { assert.ok(list.length >= 3); list.forEach(check) }
})

test('時段：早上 5–11、晚上 21–2、深夜 0–5', () => {
  assert.deepEqual(P.slotsOf(4), ['late'])
  assert.deepEqual(P.slotsOf(5), ['morning'])
  assert.deepEqual(P.slotsOf(10), ['morning'])
  assert.deepEqual(P.slotsOf(11), [])
  assert.deepEqual(P.slotsOf(21), ['night'])
  assert.deepEqual(P.slotsOf(1), ['night', 'late'])
  assert.deepEqual(P.slotsOf(3), ['late'])
})

test('沒有專屬臺詞的一對（自訂角色）也會聊：說通用的，按心數分檔', () => {
  const got = P.pick({ present: ['claude', 'someone'], hearts10: () => 9, nowMs: 1e9, hour: 15, rnd: () => 0 })
  assert.equal(got.key, 'claude+someone'); assert.equal(got.tier, 2)
  assert.ok(got.id.startsWith('any/2/'), got.id)
  assert.deepEqual(new Set(got.lines.map(l => l[0])), new Set(['claude', 'someone']))
})

test('有專屬臺詞的一對：七成說專屬的、其餘說通用的；晚上會出現時段對話', () => {
  const pickWith = (share, hour) => P.pick({ present: ['claude', 'gpt'], hearts10: () => 0, nowMs: 1e9, hour, rnd: seq([0, 0, share, 0, 0]) })
  assert.ok(pickWith(0.69, 15).id.startsWith('claude+gpt/0/'))
  assert.ok(pickWith(0.7, 15).id.startsWith('any/0/'))
  const ids = new Set()
  for (let i = 0; i < 60; i++) ids.add(P.pick({ present: ['claude', 'gpt'], hearts10: () => 0, nowMs: 1e9, hour: 22, ownShare: 0, rnd: seq([0, 0, 0, 0, i / 60]) }).id)
  assert.ok([...ids].some(id => id.startsWith('time/night/')), [...ids].join())
})

test('間隔、機率可以由總管頁給（活潑：不等、每次都說）', () => {
  assert.ok(P.pick({ ...base, lastAt: base.nowMs - 1000, gapMs: 0, chance: 1, rnd: () => 0.99 }))
  assert.equal(P.pick({ ...base, lastAt: base.nowMs - 60_000, gapMs: 120_000, chance: 1, rnd: () => 0 }), null)
})

test('互相摸頭：摸的人開心、被摸的換摸頭圖；三檔都有', () => {
  assert.equal(P.PATS.length, 3)
  for (const tier of [0, 1, 2]) {
    const lines = P.patLines('claude', 'gpt', tier, () => 0)
    assert.equal(lines[0][0], 'claude'); assert.equal(lines[0][2], 'happy')
    assert.equal(lines[1][0], 'gpt'); assert.equal(lines[1][2], 'pat')
  }
})
