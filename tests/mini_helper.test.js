// 迷你小幫手：主桌寵的姿態 → 小幫手在幹嘛（app/web/mini-helper.js）
const test = require('node:test')
const assert = require('node:assert/strict')
const M = require('../app/web/mini-helper.js')

test('mood_of：思考、幹活、等你、睡覺、出錯各有各的；貼邊藏起來；沒列出的是待機', () => {
  assert.equal(M.moodOf('thinking'), 'think')
  assert.equal(M.moodOf('deepthink'), 'think')
  for (const p of ['writing', 'searching', 'busy_left', 'busy_right', 'swamped_left', 'compact', 'delegating']) assert.equal(M.moodOf(p), 'busy', p)
  assert.equal(M.moodOf('asking'), 'asking')
  assert.equal(M.moodOf('reading'), 'read')
  assert.equal(M.moodOf('sleeping'), 'sleep')
  assert.equal(M.moodOf('oops'), 'worried')
  assert.equal(M.moodOf('greet_morning'), 'wave')
  assert.equal(M.moodOf('fest_spring'), 'happy')
  for (const p of ['edge_left', 'edge_right_peek']) assert.equal(M.moodOf(p), 'hidden', p)
  for (const p of ['idle', 'tired', 'listening', 'pat', 'pop', undefined, null]) assert.equal(M.moodOf(p), 'idle', String(p))
})

test('frames：和 tools/mini_sheet.py 的格子順序一樣', () => {
  const py = require('fs').readFileSync(require('path').join(__dirname, '../tools/mini_sheet.py'), 'utf8')
  const list = JSON.parse(py.match(/FRAMES = (\[[\s\S]*?\])/)[1].replace(/'/g, '"'))
  assert.deepEqual(list, M.FRAMES)
})

// ---- crew：該顯示哪幾個 ----
const manifest = { characters: {
  claude: { poses: { idle: ['file:///x/characters/claude/idle.webp'], mini: ['file:///x/characters/claude/mini.webp'] } },
  deepseek: { poses: { idle: ['file:///x/characters/deepseek-pajamas/idle.webp'], mini: ['file:///x/characters/deepseek-pajamas/mini.webp'] }, skin: 'deepseek-pajamas' },
  gpt: { skin: 'gpt-onesie', poses: { idle: ['https://deskpet-lite.data/characters/gpt-onesie/idle.webp'] } },
  gemini: { poses: { idle: ['…/gemini/idle.webp'], mini: ['…/gemini/mini.webp'] } },
  'egg-claude': { egg: true, poses: { mini: ['…'] } },
} }
const lv = p => (p >= 150 ? 2 : p >= 15 ? 1 : 0)
const S = (pts) => ({ points: pts, shown: 2 })   // 升到好朋友那段對話已經演過（老的一對都是這樣）

test('crew_self_first_then_good_friends_by_points', () => {
  const store = { 'claude+deepseek': S(200), 'claude+gemini': S(400), 'claude+gpt': S(20) }
  const c = M.crew('claude', { store, manifest, today: '2026-11-20', levelOf: lv })
  assert.deepEqual(c.map(x => x.id), ['claude', 'gemini', 'deepseek'])   // gpt 只「認識了」不算
  assert.equal(c[2].sheet, 'file:///x/characters/deepseek-pajamas/mini.webp')   // 穿著睡衣就是睡衣那套
  assert.deepEqual(c.map(x => x.move), ['run', 'pounce', 'run'])   // deepseek 跑步（游泳試過不用了）
})
// 設置「只顯示她自己的」：朋友送的一個都不出來
test('crew_own_only_when_friends_off', () => {
  const store = { 'claude+deepseek': S(200), 'claude+gemini': S(400) }
  assert.deepEqual(M.crew('claude', { store, manifest, today: '2026-11-20', levelOf: lv, friends: false }).map(x => x.id), ['claude'])
})
test('crew_falls_back_to_base_sheet_when_skin_has_none', () => {
  const c = M.crew('claude', { store: { 'claude+gpt': S(200) }, manifest, today: '2026-11-20', levelOf: lv })
  assert.equal(c[1].sheet, 'https://deskpet-lite.data/characters/gpt/mini.webp')
  assert.equal(c[1].move, 'fly')
})
test('crew_skips_unknown_and_egg_characters', () => {
  const store = { 'claude+my-own': S(500), 'claude+egg-claude': S(500) }
  assert.deepEqual(M.crew('claude', { store, manifest, today: '2026-11-20', levelOf: lv }).map(x => x.id), ['claude'])
})
test('crew_without_own_sheet_still_shows_friends', () => {
  const m = { characters: { ...manifest.characters, kimi: { poses: { idle: ['…/kimi/idle.webp'] } } } }
  // kimi 沒有 mini 也沒有皮膚：自己那格沒有，好友照常
  assert.deepEqual(M.crew('kimi', { store: { 'gemini+kimi': S(200) }, manifest: m, today: '2026-11-20', levelOf: lv }).map(x => x.id), ['gemini'])
})
test('crew_caps_at_six_and_rotates_daily', () => {
  const ids = ['a1', 'a2', 'a3', 'a4', 'a5', 'a6', 'a7']
  const m = { characters: { claude: manifest.characters.claude } }
  for (const id of ids) m.characters[id] = { poses: { mini: [`…/${id}/mini.webp`] } }
  const store = Object.fromEntries(ids.map((id, i) => [`${id}+claude`, S(200 + i)]))   // pairKey 按字母序
  const day1 = M.crew('claude', { store, manifest: m, today: '2026-11-20', levelOf: lv })
  assert.equal(day1.length, 6); assert.equal(day1[0].id, 'claude')
  assert.deepEqual(M.crew('claude', { store, manifest: m, today: '2026-11-20', levelOf: lv }), day1)   // 同一天不變
  const week = new Set(['21', '22', '23', '24', '25', '26', '27', '28', '29', '30'].flatMap(d => M.crew('claude', { store, manifest: m, today: `2026-11-${d}`, levelOf: lv }).map(x => x.id)))
  assert.equal(week.size, 8)   // 十天下來 7 個好友都輪到過（種子固定，結果是確定的）
})
// 剛升到好朋友、升級那段對話還沒演（shown < 2、沒 giftShown）：小幫手先不出來，等送禮那一幕
test('crew_waits_for_level_up_chat_before_showing_friend', () => {
  const at = rec => M.crew('claude', { store: { 'claude+gemini': rec }, manifest, today: '2026-11-20', levelOf: lv }).map(x => x.id)
  assert.deepEqual(at({ points: 200, shown: 1 }), ['claude'])
  assert.deepEqual(at({ points: 200 }), ['claude'])
  assert.deepEqual(at({ points: 200, shown: 2 }), ['claude', 'gemini'])   // 升級那句演過了（看不見時壓著的送禮也是 shown = 2）
  assert.deepEqual(at({ points: 200, shown: 1, giftShown: true }), ['claude', 'gemini'])
})
test('move_of', () => {
  assert.equal(M.moveOf('gpt'), 'fly'); assert.equal(M.moveOf('deepseek'), 'run')
  assert.equal(M.moveOf('gemini'), 'pounce'); assert.equal(M.moveOf('glm'), 'pounce'); assert.equal(M.moveOf('kimi'), 'run')
})
// 連體衣的翅膀只是衣服上的裝飾（loki 定的）：穿著它、用它自己那套圖時跑著走，不飛
test('onesie_runs_instead_of_flying', () => {
  const onesie = { skin: 'gpt-onesie', poses: { idle: ['…/gpt-onesie/idle.webp'], mini: ['…/gpt-onesie/mini.webp'] } }
  assert.equal(M.moveOf('gpt', onesie), 'run')
  const m = { characters: { ...manifest.characters, gpt: onesie } }
  assert.equal(M.crew('claude', { store: { 'claude+gpt': S(200) }, manifest: m, today: '2026-11-20', levelOf: lv })[1].move, 'run')
  assert.equal(M.moveOf('gpt', { skin: 'gpt-other', poses: { mini: ['…/gpt-other/mini.webp'] } }), 'fly')   // 別的皮膚照原版
})

// ---- 一組：站位、幹活分工 ----
// 人少（3 個以內）擠在她右邊站成一小堆；4 個起分到兩邊
test('spots_one_side_when_few_both_sides_when_many', () => {
  for (let n = 1; n <= 3; n++) assert.ok(M.spotsFor(n).every(p => p.x > 0), `n=${n}: ${JSON.stringify(M.spotsFor(n))}`)
  for (let n = 4; n <= 6; n++) {
    const s = M.spotsFor(n)
    assert.ok(s.some(p => p.x > 0) && s.some(p => p.x < 0), `n=${n}: ${JSON.stringify(s)}`)
  }
})

test('spots_stay_inside_canvas_and_apart', () => {
  for (let n = 1; n <= 6; n++) {
    const s = M.spotsFor(n)
    assert.equal(s.length, n)
    for (const p of s) assert.ok(Math.abs(p.x) <= 104, `n=${n} x=${p.x}`)
    assert.deepEqual(s[0], M.spotsFor(1)[0])   // 第一個（她自己）的位置不隨人數變
    for (let i = 0; i < n; i++) for (let j = i + 1; j < n; j++)   // 不疊成一團：左右至少差 16，或者前後至少差 10
      assert.ok(Math.abs(s[i].x - s[j].x) >= 16 || Math.abs(s[i].y - s[j].y) >= 10, `n=${n} ${i}/${j}`)
  }
})
