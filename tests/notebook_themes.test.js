const test = require('node:test')
const assert = require('node:assert/strict')
const T = require('../app/web/notebook-themes.js')

const IDS = ['claude', 'deepseek', 'gpt', 'gemini', 'glm', 'grok', 'qwen', 'kimi']
const view = (o = {}) => ({
  id: 'claude', name: 'Claude', firstMet: new Date(2026, 9, 2, 10).getTime(), daysKnown: 37, rounds: 312, workMs: 41.4 * 3_600_000,
  minutes: 96 * 60, pats: 128, pokes: 23, angry: 4, busiest: { date: '2026-11-03', rounds: 46 }, longestMs: (2 * 60 + 13) * 60_000,
  friend: { id: 'deepseek', name: 'DeepSeek', level: '摯友', hearts: 8.5, image: '../characters/deepseek/idle.webp' },
  milestones: [{ id: 'round100', label: '第 100 輪活', date: '2026-11-07' }, { id: 'night', label: '凌晨 3 點還在陪你', date: '2026-10-28' }],
  before: 0, backfilled: false, total: { days: 37, rounds: 1284 }, notes: null, sign: null, ...o,
})

test('themeFor：八個角色各有主題；不認識的用 Claude 的手冊', () => {
  for (const id of IDS) {
    const t = T.themeFor(id)
    assert.equal(t.id, id)
    assert.equal(typeof t.book, 'string')
    assert.equal(t.notes.length, 3)
    assert.ok('sign' in t)
    assert.equal(typeof t.cover, 'string')
  }
  assert.equal(T.themeFor('alice').id, 'claude')
  assert.equal(T.themeFor(undefined).id, 'claude')
})

test('noteFor：character.json 裡寫了就用她的，沒寫用主題的', () => {
  const t = T.themeFor('claude')
  assert.equal(T.noteFor(t, view({ notes: [null, '自己寫的', null] }), 1), '自己寫的')
  assert.equal(T.noteFor(t, view(), 1), t.notes[1])
  assert.equal(T.signFor(t, view({ sign: '落款' })), '落款')
  assert.equal(T.signFor(t, view()), t.sign)
})

test('panel：數字、細節、朋友、小成就、合計', () => {
  const html = T.panel(view(), T.themeFor('claude'))
  for (const s of ['Claude 的隨身手冊', '認識第 <b>37</b> 天', '10 月 2 日初見', '>312<', '>41<', '>128<', '11 月 3 日', '46 輪', '2 小時 13 分', '96 小時',
    '23 <span class="dim">/</span> 4 次', 'DeepSeek', '摯友 · 8.5', '第 100 輪活', '11 月 7 日', '凌晨 3 點還在陪你', '<b>1,284</b>'])
    assert.ok(html.includes(s), s)
  assert.ok(!html.includes('認識你之前'))
  assert.ok(!html.includes('補算'))
})

test('標題：用戶起的名字 + 的 + 本子名；英文名後空一格', () => {
  assert.equal(T.bookTitle('白龍', '冰晶匣'), '白龍的冰晶匣')
  assert.equal(T.bookTitle('GPT', '冰晶匣'), 'GPT 的冰晶匣')
  assert.equal(T.bookTitle('  ', '冰晶匣'), '冰晶匣')
  assert.ok(T.panel(view({ id: 'gpt', name: '小冰' }), T.themeFor('gpt')).includes('>小冰的冰晶匣<'))
  assert.ok(T.panel(view({ id: 'deepseek', name: '大肥魚' }), T.themeFor('deepseek')).includes('>大肥魚的潮汐日誌<'))
})

test('panel：最新的小成就標成 new，最多 4 個', () => {
  const ms = [1, 2, 3, 4, 5].map(i => ({ id: 'round1', label: 'm' + i, date: '2026-11-0' + (6 - i) }))
  const html = T.panel(view({ milestones: ms }), T.themeFor('gpt'))
  assert.equal((html.match(/<li/g) || []).length, 4)
  assert.ok(html.includes('<li class="new">'))
  assert.ok(!html.includes('m5'))
})

test('panel：沒有朋友整欄不顯示；沒有小成就顯示一句鼓勵', () => {
  const html = T.panel(view({ friend: null, milestones: [] }), T.themeFor('glm'))
  assert.ok(!html.includes('最好的朋友'))
  assert.ok(html.includes('還沒有小成就'))
})

test('panel：還沒見過面；補算過、認識之前有輪數也不顯示那兩行', () => {
  const html = T.panel(view({ firstMet: 0, daysKnown: 0, rounds: 0, workMs: 0, minutes: 0, busiest: null, longestMs: 0, before: 12, backfilled: true }), T.themeFor('qwen'))
  assert.ok(html.includes('還沒一起幹過活呢'))
  assert.ok(!html.includes('認識你之前'))
  assert.ok(!html.includes('補算'))
  assert.ok(html.includes('>0<'))
})

test('panel：時長的寫法', () => {
  assert.equal(T.hoursOrMinutes(0), '0 分鐘')
  assert.equal(T.hoursOrMinutes(45 * 60_000), '45 分鐘')
  assert.equal(T.hoursOrMinutes(96 * 3_600_000), '96 小時')
  assert.equal(T.duration(30_000), '不到 1 分')
  assert.equal(T.duration(13 * 60_000), '13 分')
  assert.equal(T.duration(2 * 3_600_000), '2 小時')
  assert.equal(T.duration(2 * 3_600_000 + 13 * 60_000), '2 小時 13 分')
})

test('panel：名字裡的尖括號不當成標籤', () => {
  const html = T.panel(view({ friend: { id: 'x', name: '<b>壞</b>', level: '認識了', hearts: 1 } }), T.themeFor('grok'))
  assert.ok(html.includes('&lt;b&gt;壞'))
})

test('panel：帶封面（翻書動畫用）', () => {
  for (const id of IDS) assert.ok(T.panel(view({ id }), T.themeFor(id)).includes('class="cover'), id)
})

// ---- 第二頁 ----
const NOW = new Date(2026, 10, 9, 16, 0).getTime()
const blk = (who, owner, extra = {}) => ({ lines: [{ who, text: '你好呀' }, { who: owner, text: '你好' }], sticker: '🍚', photo: null, hint: '再好一點', ...extra })
const page2 = (o = {}) => ({ now: NOW, ownerImage: '../characters/claude/idle.webp', cameo: null, chats: [],
  friends: [{ id: 'deepseek', name: 'DeepSeek', image: '../characters/deepseek/idle.webp', levelName: '好朋友', hearts: 5, block: blk('deepseek', 'claude') }], ...o })
const count = (html, s) => html.split(s).length - 1

test('panel_has_two_pages_and_tabs：兩頁疊在一起，右邊兩個書籤、每頁一個翻頁角', () => {
  const html = T.panel(view({ page2: page2() }), T.themeFor('claude'))
  assert.equal(count(html, 'class="sheet pg pg1'), 1)
  assert.equal(count(html, 'class="sheet pg pg2'), 1)
  assert.ok(html.includes('data-page="1"') && html.includes('data-page="2"'))
  assert.ok(html.includes('class="tabs"'))
  assert.equal(count(html, 'class="corner"'), 2)
  // 沒給 page2（舊外殼 / 舊數據）也有第二頁，寫著還沒有朋友
  assert.ok(T.panel(view(), T.themeFor('claude')).includes('還沒有一起站過的朋友'))
})

test('friends_page_writer_fonts：留言用寫的人的字，回覆用本子主人的字', () => {
  for (const id of IDS) {
    const fr = id === 'deepseek' ? 'claude' : 'deepseek'
    const html = T.panel(view({ id, page2: page2({ friends: [{ id: fr, name: fr, image: 'x.webp', levelName: '好朋友', hearts: 5, block: blk(fr, id) }] }) }), T.themeFor(id))
    assert.ok(html.includes(`class="ln w-${fr}"`), id)
    assert.ok(html.includes(`class="ln w-${id} reply"`), id)
  }
  const css = require('fs').readFileSync(require('path').join(__dirname, '..', 'app', 'web', 'notebook-themes.css'), 'utf8')
  for (const id of IDS) assert.ok(css.includes(`.w-${id} {`), `css .w-${id}`)
  assert.ok(css.includes('.w-other {'))
})

test('custom_writer_font：寫的人是自定義角色（alice）→ w-other', () => {
  const html = T.panel(view({ page2: page2({ friends: [{ id: 'alice', name: 'Alice', image: null, levelName: '認識了', hearts: 1, block: { lines: [{ who: 'alice', text: '嗨' }], sticker: null, photo: null, hint: 'x' } }] }) }), T.themeFor('claude'))
  assert.ok(html.includes('class="ln w-other"'))
})

test('empty_friends_message：一個朋友都沒有', () => {
  const html = T.panel(view({ page2: page2({ friends: [] }) }), T.themeFor('grok'))
  assert.ok(html.includes('還沒有一起站過的朋友，多叫她們出來玩吧'))
})

test('貼紙、合照、提示、插嘴、留言裡的字都轉義', () => {
  const b = blk('deepseek', 'claude', { photo: { date: new Date(2026, 9, 28).getTime() }, hint: null, lines: [{ who: 'deepseek', text: '<b>x</b>' }] })
  const html = T.panel(view({ page2: page2({ friends: [{ id: 'deepseek', name: 'DeepSeek', image: 'd.webp', levelName: '摯友', hearts: 9, block: b }], cameo: { who: 'grok', name: 'Grok', stamp: '已閱·還行' } }) }), T.themeFor('claude'))
  assert.ok(html.includes('🍚'))
  assert.ok(html.includes('10 月 28 日') && html.includes('class="photo'))
  assert.ok(html.includes('class="stamp w-grok"') && html.includes('已閱·還行'))
  assert.ok(!html.includes('<b>x</b>') && html.includes('&lt;b&gt;x&lt;/b&gt;'))
  const hint = T.panel(view({ page2: page2() }), T.themeFor('claude'))
  assert.ok(hint.includes('class="locked"') && hint.includes('再好一點'))
})

test('chats_section_five_max：最近聊了什麼最多 5 段，今天的寫時間、別的天寫日子', () => {
  const chat = (t, i) => ({ t, lines: [{ who: 'claude', name: 'Claude', text: `第${i}句` }, { who: 'gpt', name: 'GPT', text: '嗯。' }] })
  const chats = [0, 1, 2, 3, 4, 5, 6].map(i => chat(NOW - i * 3_600_000 * 5, i))
  const html = T.panel(view({ page2: page2({ chats }) }), T.themeFor('claude'))
  assert.equal(count(html, '<li class="chat">'), 5)
  assert.ok(html.includes('今天 16:00'))
  assert.ok(html.includes('11 月 8 日'))
  assert.ok(html.includes('class="w-gpt"'))
})

// ---- 第二頁的葉：今天一張，往回翻有事的那幾天 ----
const evItem = (kind, more = {}) => ({ id: 'gpt', name: 'GPT', image: 'gpt/idle.webp', levelName: '好朋友', hearts: 5, kind,
  block: { lines: [{ who: 'gpt', text: '記著。' }], quote: null }, ...more })
const leafPage = (o = {}) => ({ now: Date.now(), ownerImage: '', friends: [], cameo: null, chats: [], today: [], history: [], ...o })
const leaves = html => html.match(/class="sub( on)?"/g) || []

test('page2_has_today_leaf_first：沒有往回翻的頁時只有今天一張', () => {
  const html = T.panel(view({ page2: leafPage() }), T.themeFor('claude'))
  assert.deepEqual(leaves(html), ['class="sub on"'])
  assert.ok(!html.includes('sub-next'))
})

test('history_day_splits_after_four：一天超過 4 塊拆成幾張', () => {
  const html = T.panel(view({ page2: leafPage({ history: [{ day: '2026-11-14', label: '11 月 14 日 · 中秋節', items: [1, 2, 3, 4, 5].map(() => evItem('fest')) }] }) }), T.themeFor('claude'))
  assert.equal(leaves(html).length, 3)
  assert.ok(html.includes('11 月 14 日 · 中秋節 · 1/2') && html.includes('11 月 14 日 · 中秋節 · 2/2'))
})

test('last_leaf_prev_disabled：最後一張的往前翻灰掉', () => {
  const html = T.panel(view({ page2: leafPage({ history: [{ day: '2026-11-14', label: '11 月 14 日', items: [evItem('anniv')] }] }) }), T.themeFor('claude'))
  const prev = html.match(/<button class="sub-prev"[^>]*>/g)
  assert.equal(prev.length, 2)
  assert.ok(!prev[0].includes('disabled') && prev[1].includes('disabled'), prev.join())
  assert.ok(html.includes('data-sub="1"') && html.includes('class="sub-next" data-sub="0"'))
})

test('chat_quote_rendered：聊天那塊引著當時那句（轉義過）', () => {
  const html = T.panel(view({ page2: leafPage({ today: [evItem('chat', { block: { lines: [{ who: 'gpt', text: '記著。' }], quote: '<嗯>' } })] }) }), T.themeFor('claude'))
  assert.ok(html.includes('&lt;嗯&gt;') && !html.includes('<嗯>'))
  assert.ok(html.includes('今天的事'))
})

// 11-18：第二頁按高度拆張後由 notebook.html 用 subNav 重畫翻頁；按鈕帶字、標第幾張，只有一張時不顯示
test('sub_nav_labels_and_position：帶字的按鈕、第幾張，只有一張時空', () => {
  assert.equal(T.subNav(0, 1), '<div class="sub-nav"></div>')
  const first = T.subNav(0, 3), mid = T.subNav(1, 3), last = T.subNav(2, 3)
  assert.ok(first.includes('>往前翻<') && first.includes('1 / 3') && !first.includes('sub-next'), first)
  assert.ok(mid.includes('data-sub="2"') && mid.includes('class="sub-next" data-sub="0"') && mid.includes('2 / 3'), mid)
  assert.ok(/<button class="sub-prev"[^>]*disabled/.test(last) && last.includes('3 / 3'), last)
})

test('avatar_always_base_character', () => {
  // 穿著皮膚也用原角色的頭像；沒有頭像退回待機圖
  const skin = T.avatarImg('https://deskpet-lite.data/characters/gpt-onesie/idle.webp', 'gpt')
  assert.match(skin, /src="https:\/\/deskpet-lite\.data\/characters\/gpt\/avatar\.webp" data-fallback="https:\/\/deskpet-lite\.data\/characters\/gpt-onesie\/idle\.webp"/)
  const own = T.avatarImg('../characters/gpt/idle.webp', 'gpt')
  assert.match(own, /src="\.\.\/characters\/gpt\/avatar\.webp" data-fallback="\.\.\/characters\/gpt\/idle\.webp"/)
  assert.equal(T.avatarImg(null, 'gpt'), '<span class="av"></span>')
})
