// 和她聊天（chat-talk.js）：開場 → 隨機話題 → 她回答；話題可以往下選、可以接劇本；不理她、被打斷就收起來。
// 跑的是 app/web/index.html 裡整段真實腳本，DOM 和時鐘是假的；不開窗口、不聯網。
//   node tests/chat_talk_page_test.cjs
'use strict'
const { makePage } = require('./page_harness.cjs')

const POSES = ['idle', 'thinking', 'listening', 'happy', 'surprised', 'pat', 'tired', 'sleeping']
const frames = (id, list) => Object.fromEntries(list.map(p => [p, [`${id}/${p}.webp`]]))
const manifest = () => ({ characters: {
  gpt: { name: 'GPT', greeting: 'GPT hello', poses: frames('gpt', POSES) },
  claude: { name: 'Claude', greeting: 'Claude hello', poses: frames('claude', POSES) },
} })
const CHAT = {
  open: [{ text: '想聊天嗎？', voice: 'o.ogg' }],
  show: 2,
  topics: [
    { label: '聊心情', reply: ['心情怎麼樣？'], more: [{ label: '開心', reply: [{ text: '太好了！', pose: 'happy' }] }, { label: '累了', reply: ['休息一下吧'] }] },
    { label: '你是誰', go: 'a' },
    { label: '沒什麼', reply: ['那就陪著你'] },
  ],
  nodes: {
    a: { text: '我是誰呢……', then: 'b' },
    b: { text: '你覺得呢？', choices: [{ label: '朋友', go: 'c' }, { label: '不知道', go: 'd' }] },
    c: { text: '嗯，朋友！', pose: 'happy' },
    d: { text: '那就慢慢認識吧' },
  },
}
async function fresh() {
  const e = makePage()
  e.run(`init(${JSON.stringify(manifest())})`)
  e.run(`Dialogue.install(Object.assign({}, Dialogue.raw, { gpt: Object.assign({}, Dialogue.raw.gpt, { chat: ${JSON.stringify(CHAT)} }) }))`)
  await e.advance(1000)
  e.run(`setCharacter('gpt', true)`)
  await e.advance(5000)
  return e
}
function assert(c, msg) { if (!c) throw Error(msg) }
const g = e => e.run(`game && { kind: game.kind, text: game.text, opts: game.opts && game.opts.map(o => o.t), asking: !!game.onPick }`)
// 等到她問你（有選項、等著點）
async function untilAsk(e, ms = 15000) { for (let t = 0; t < ms; t += 300) { const s = g(e); if (s?.asking) return s; await e.advance(300) } throw Error('never asked: ' + JSON.stringify(g(e))) }
async function pickLabel(e, label) {
  const s = await untilAsk(e)
  const i = s.opts.indexOf(label)
  assert(i >= 0, `no option ${label}: ${JSON.stringify(s.opts)}`)
  e.run(`gameClick('${i}')`)
}

const cases = [
  ['opens_with_line_and_random_topics', async e => {
    assert(e.run(`chatStart(true)`) === true, 'did not start')
    assert(g(e).kind === 'chat' && g(e).text === '想聊天嗎？', 'opener not shown: ' + JSON.stringify(g(e)))
    const s = await untilAsk(e)
    assert(s.opts.length === 2, 'show:2 not respected: ' + JSON.stringify(s.opts))
    assert(e.msgs().some(m => m.game === 'on'), 'shell not told (she would wander off)')
  }],
  ['topic_with_more_then_reply', async e => {
    e.run(`Math.random = () => 0.99`)   // 洗牌不換位：聊心情、你是誰
    e.run(`chatStart(true)`)
    await pickLabel(e, '聊心情')
    const s = await untilAsk(e)
    assert(s.text === '心情怎麼樣？' && s.opts.includes('開心'), 'sub topics not offered: ' + JSON.stringify(s))
    await pickLabel(e, '開心')
    await e.advance(300)
    assert(g(e).text === '太好了！' && e.state().pose === 'happy', 'reply/pose wrong: ' + JSON.stringify([g(e), e.state().pose]))
    await e.advance(10000)
    assert(!g(e), 'chat did not close after the last reply')
    assert(e.msgs().some(m => m.game === 'off'), 'shell not told chat ended')
  }],
  ['script_nodes_and_choices', async e => {
    e.run(`Math.random = () => 0.99`)
    e.run(`chatStart(true)`)
    const s = await untilAsk(e)
    assert(s.opts.includes('你是誰'), 'script topic missing: ' + JSON.stringify(s.opts))
    await pickLabel(e, '你是誰')
    await e.advance(300)
    assert(g(e).text === '我是誰呢……', 'first node not said')
    const q = await untilAsk(e)
    assert(q.text === '你覺得呢？' && q.opts.join() === '朋友,不知道', 'choices wrong: ' + JSON.stringify(q))
    await pickLabel(e, '朋友')
    await e.advance(300)
    assert(g(e).text === '嗯，朋友！', 'choice target not said')
    await e.advance(10000)
    assert(!g(e), 'did not end after the script')
  }],
  ['ignored_closes_quietly', async e => {
    e.run(`chatStart(true)`)
    await untilAsk(e)
    await e.advance(31000)
    assert(!g(e), 'still waiting after 30 s')
    assert(e.state().bubble === '', 'complained after timeout: ' + e.state().bubble)
  }],
  ['interrupt_and_close_button_end_it', async e => {
    e.run(`chatStart(true)`)
    await untilAsk(e)
    e.run(`voiceStop()`)   // 被拎起來、貼邊、摸她……都會先停配音
    assert(!g(e), 'interaction did not end the chat')
    await e.advance(6 * 60000)
    e.run(`chatStart(true)`)
    await untilAsk(e)
    e.run(`gameClick('__close')`)
    assert(!g(e), '✕ did not close')
  }],
  ['no_data_no_chat_and_not_too_often', async e => {
    e.run(`setCharacter('claude', true)`)
    await e.advance(5000)
    assert(e.run(`chatStart(true)`) === false && !g(e), 'started without chat data')
    e.run(`setCharacter('gpt', true)`)
    await e.advance(5000)
    e.run(`setPageHidden(false); var __played = []; Audio = class { constructor(u) { this.src = u; this.paused = false; __played.push(u) } play() { return Promise.resolve() } pause() { this.paused = true } }`)
    e.run(`chatStart(true)`)
    assert(e.run(`__played[0]`) === 'https://deskpet-lite.data/characters/gpt/voice/o.ogg', 'voice not played: ' + e.run(`__played[0]`))
    e.run(`if (voiceAudio) voiceAudio.paused = true`)   // 配音放完
    await untilAsk(e); e.run(`chatEnd()`)
    assert(e.run(`chatCanStart()`) === false, 'may start again right after a chat')
  }],
]

;(async () => {
  const failures = []
  for (const [name, fn] of cases) {
    try { const e = await fresh(); await fn(e); if (e.errors.length) throw Error('page errors: ' + e.errors.join(' | ')) }
    catch (err) { failures.push({ name, error: String(err && err.message || err) }) }
  }
  console.log(JSON.stringify({ passed: cases.length - failures.length, failed: failures.length, failures }, null, 2))
  process.exitCode = failures.length ? 1 : 0
})()
