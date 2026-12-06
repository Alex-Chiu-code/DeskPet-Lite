// 性格不一樣的皮膚用自己的小本子和互動文字（docs/superpowers/specs/2026-11-16-notebook-skin-lines-design.md）：
// 先按皮膚 id 找，沒寫的那一項退回原角色；只是換衣服的皮膚（睡衣、冬裝、毛衣）照舊用原版
const test = require('node:test')
const assert = require('node:assert/strict')
const L = require('../app/web/notebook-lines.js')
const NF = require('../app/web/notebook-friends.js')
const T = require('../app/web/pet-talk.js')

const MG = 'gemini-magician'
const zero = () => 0
const view = { rounds: 300, workMs: 20 * 3_600_000, pats: 50, daysKnown: 5 }
const noon = new Date(2026, 10, 16, 12).getTime()

test('第一頁批註、落款：穿魔術師用她的，原皮用 Gemini 的，換衣服皮膚用原版', () => {
  assert.deepEqual(L.notesFor('gemini', view, zero, MG), ['幾百場了喵！', '好久的演出', '摸頭是魔法嗎'])
  assert.deepEqual(L.notesFor('gemini', view, zero), L.notesFor('gemini', view, zero, ''))
  assert.equal(L.notesFor('gemini', view, zero)[0], L.NOTES.gemini.rounds[3][0])
  assert.deepEqual(L.notesFor('deepseek', view, zero, 'deepseek-knit'), L.notesFor('deepseek', view, zero))
  assert.equal(L.signFor('gemini', view, noon, zero, MG), '✦ 魔術師 Gemini')
  assert.equal(L.signFor('gemini', view, noon, zero), L.SIGNS.gemini.normal[0])
})

test('第二頁留言：寫的人穿魔術師換她寫的話，主人穿魔術師換寫給她的和她的回覆；說話的人照樣記 gemini', () => {
  const facts = { first: 1, minutes: 120, days: 40, rounds: 10, pats: 5 }
  const texts = b => b.lines.map(l => l.text)
  const all = (o, w) => new Set([2, 3].flatMap(lv => NF.MSG[w][o][lv].flatMap(m => [...m.t.map(([, t]) => t), m.r].filter(Boolean))))
  const wrote = new Set(), got = new Set()
  for (let d = 1; d <= 30; d++) {
    const day = `2026-11-${String(d).padStart(2, '0')}`
    const a = NF.block({ owner: 'claude', friend: 'gemini', level: 3, facts, day, friendSkin: MG })
    texts(a).forEach(t => wrote.add(t))
    assert.ok(a.lines.every(l => l.who === 'gemini' || l.who === 'claude'), JSON.stringify(a.lines))
    const b = NF.block({ owner: 'gemini', friend: 'claude', level: 2, facts, day, ownerSkin: MG })
    texts(b).forEach(t => got.add(t))
    assert.ok(b.lines.every(l => l.who === 'gemini' || l.who === 'claude'), JSON.stringify(b.lines))
  }
  const mine = all('claude', MG), toMe = all(MG, 'claude')
  assert.ok([...wrote].every(t => mine.has(t)), [...wrote].join())
  assert.ok([...got].some(t => toMe.has(t)), [...got].join())
  // 穿換衣服皮膚的：照舊用原版
  const day = '2026-11-03'
  assert.deepEqual(NF.block({ owner: 'claude', friend: 'deepseek', level: 3, facts, day, friendSkin: 'deepseek-knit' }),
    NF.block({ owner: 'claude', friend: 'deepseek', level: 3, facts, day }))
  // 魔術師寫給每個別的角色、每個別的角色寫給魔術師，好朋友和摯友都至少 4 條
  for (const o of NF.SEVEN.filter(c => c !== 'gemini')) for (const lv of [2, 3]) {
    assert.ok(NF.MSG[MG][o]?.[lv]?.length >= 4, `${MG}→${o} ${lv}`)
    assert.ok(NF.MSG[o][MG]?.[lv]?.length >= 4, `${o}→${MG} ${lv}`)
  }
  assert.ok(NF.GREET[MG] && NF.DATA_MSG[MG] && NF.STICKER[MG] && NF.CAMEO[MG])
})

test('互動：看數字、群聊、接話都按穿的挑，說話的人還是原角色', () => {
  const wear = ch => ch === 'gemini' ? MG : ''
  const facts = { today: { gemini: 9, claude: 3 }, pats: {}, togetherMin: 0, knownDays: 0 }
  const x = T.dataExchanges('claude', 'gemini', facts, wear)[0]
  assert.equal(x.lines[0][0], 'gemini'); assert.ok(T.DATA.rounds[MG].some(t => x.lines[0][1] === t.replace('{n}', 9).replace('{m}', 3)), x.lines[0][1])
  const plain = T.dataExchanges('claude', 'gemini', facts)[0].lines[0][1]
  assert.ok(T.DATA.rounds.gemini.some(t => plain === t.replace('{n}', 9).replace('{m}', 3)), plain)
  for (const t of T.TOPICS) for (const pos of ['open', 'follow', 'close']) assert.ok(t[pos][MG] && [...t[pos][MG]].length <= 14, `${t.id}/${pos}`)
  const g = T.groupPick({ present: ['gemini', 'claude', 'gpt'], levelOf: () => 1, nowMs: 1e9, rnd: () => 0, wear })
  const line = g.lines.find(l => l[0] === 'gemini')[1]
  assert.ok(T.TOPICS.some(t => ['open', 'follow', 'close'].some(p => t[p][MG] === line)), line)
  const r = T.react({ kind: 'done', actor: 'claude', present: ['claude', 'gemini'], levelOf: () => 2, nowMs: 1e9, rnd: () => 0, wear })
  assert.equal(r.speaker, 'gemini'); assert.ok(T.REACT.done[MG][2].includes(r.lines[0][1]), r.lines[0][1])
  const back = T.react({ kind: 'poke', actor: 'gemini', present: ['claude', 'gemini'], levelOf: () => 2, nowMs: 1e9, rnd: () => 0, wear })
  assert.ok(T.REACT_BACK.poke[MG].includes(back.lines[1][1]), back.lines[1][1])
  for (const kind of Object.keys(T.REACT)) assert.ok(T.REACT[kind][MG], kind)
})

test('四套性格皮膚（降智龍崽、Claude 衛衣、聖女、魔術師）每張表都有自己的', () => {
  const PC = require('../app/web/pair-chat.js')
  const SKINS = { 'gpt-onesie': 'gpt', 'deepseek-hoodie': 'deepseek', 'claude-saint': 'claude', [MG]: 'gemini' }
  for (const [skin, base] of Object.entries(SKINS)) {
    assert.ok(L.NOTES[skin] && L.SIGNS[skin], `${skin} 批註/落款`)
    assert.ok(NF.GREET[skin] && NF.DATA_MSG[skin] && NF.STICKER[skin] && NF.CAMEO[skin], `${skin} 留言表`)
    for (const o of NF.SEVEN.filter(c => c !== base)) for (const lv of [2, 3]) {
      assert.ok(NF.MSG[skin][o]?.[lv]?.length >= 4, `${skin}→${o} ${lv}`)
      assert.ok(NF.MSG[o][skin]?.[lv]?.length >= 4, `${o}→${skin} ${lv}`)
    }
    for (const kind of Object.keys(T.DATA)) assert.ok(T.DATA[kind][skin] && T.DATA_REPLY[kind][skin], `${skin} DATA ${kind}`)
    for (const t of T.TOPICS) for (const pos of ['open', 'follow', 'close']) assert.ok(t[pos][skin], `${skin} ${t.id}/${pos}`)
    for (const kind of Object.keys(T.REACT)) assert.ok(T.REACT[kind][skin], `${skin} REACT ${kind}`)
    for (const kind of Object.keys(T.REACT_BACK)) assert.ok(T.REACT_BACK[kind][skin], `${skin} BACK ${kind}`)
    assert.ok(PC.SKIN_PAIRS[skin], `${skin} 兩隻閒聊`)
  }
})
