// 工作中的她：被抓起來先演抓取的反應、再回去工作；關掉秘書模式或拿掉連線時，手上的工作馬上收掉、不算在工作中。
// 跑的是 app/web/index.html 裡整段真實腳本（加上幾個輔助腳本），DOM 和時鐘是假的；不開窗口、不聯網。
//   node tests/work_react_page_test.cjs
'use strict'
const { makePage, WEB } = require('./page_harness.cjs')
const path = require('path')

const POSES = ['idle', 'thinking', 'listening', 'reading', 'writing', 'running', 'happy', 'oops', 'asking', 'sleeping', 'tired', 'surprised', 'dizzy', 'pat']
const frames = (id, list) => Object.fromEntries(list.map(p => [p, [`${id}/${p}.webp`]]))
const LINES = { writing: ['寫程式中'], grab: ['被抓起來了'], catch: ['接住了'], fly: ['飛起來了'], flyLand: ['平安落地'], land: ['好痛'], spin: ['轉暈了'] }
const manifest = () => ({ characters: {
  gpt: { name: 'GPT', greeting: 'GPT hello', lines: LINES, poses: frames('gpt', POSES) },
  claude: { name: 'Claude', greeting: 'Claude hello', lines: LINES, poses: frames('claude', POSES) },
} })
async function fresh() {
  const e = makePage()
  e.run(`init(${JSON.stringify(manifest())})`)
  await e.advance(1000)
  e.run(`setCharacter('gpt', true)`)
  await e.advance(1000)
  e.run(`hook('claude','idle','SessionStart')`)
  await e.advance(4000)   // 打招呼說完
  return e
}
function assert(c, msg) { if (!c) throw Error(msg) }
const working = e => e.run(`aiActivity()`) === 'work'
const lastAiWorking = e => { const m = e.msgs().filter(x => 'aiWorking' in x); return m.length ? m[m.length - 1].aiWorking : null }
// 她在寫程式，氣泡是工作的那句
async function atWork(e, who = 'gpt') {
  e.run(`hook('${who}','writing','PreToolUse')`)
  await e.advance(500)
  e.run(`say('寫程式中')`)
  assert(e.state().pose === 'writing' && working(e), `precondition: not working: ${JSON.stringify(e.state())}`)
}

const cases = [
  // ---- 秘書模式、連線 ----
  ['secretary_off_mid_work_stops_at_once', async e => {
    await atWork(e)
    await e.advance(2500)
    assert(lastAiWorking(e) === true, 'shell was not told she is working')
    e.run(`setLinks({ gpt: { to: ['gpt'], sec: false } })`)
    await e.advance(100)
    assert(e.state().pose === 'idle', 'still on the work pose: ' + e.state().pose)
    assert(!working(e), 'still counted as working')
    await e.advance(2500)
    assert(lastAiWorking(e) === false, 'shell still thinks she is working (Token x2)')
    e.run(`hook('gpt','running','PreToolUse')`)
    await e.advance(500)
    assert(e.state().pose === 'idle' && !working(e), 'played a new event while not a secretary: ' + e.state().pose)
  }],
  ['secretary_back_on_plays_again', async e => {
    e.run(`setLinks({ gpt: { to: ['gpt'], sec: false } })`)
    await atWork(e).catch(() => {})
    assert(!working(e), 'worked while not a secretary')
    e.run(`setLinks({ gpt: { to: ['gpt'], sec: true } })`)
    e.run(`hook('gpt','reading','PreToolUse')`)
    await e.advance(500)
    assert(e.state().pose === 'reading' && working(e), 'did not play after turning the secretary back on: ' + e.state().pose)
  }],
  ['unlink_own_ai_mid_work_stops_at_once', async e => {
    e.run(`setLinks({ gpt: { to: ['gpt'], sec: true } })`)
    await atWork(e)
    e.run(`setLinks({ gpt: { to: [], sec: true } })`)
    await e.advance(100)
    assert(e.state().pose === 'idle' && !working(e), 'still working after unlinking her own AI: ' + e.state().pose)
    assert(e.state().bubble === '', 'work line left in the bubble: ' + e.state().bubble)
  }],
  ['unlink_stand_in_ai_mid_work_stops_at_once', async e => {
    e.run(`setLinks({ gpt: { to: ['gpt', 'claude'], sec: true } })`)
    await atWork(e, 'claude')
    e.run(`setLinks({ gpt: { to: ['gpt'], sec: true } })`)
    await e.advance(100)
    assert(e.state().pose === 'idle' && !working(e), 'still playing Claude after unlinking it: ' + e.state().pose)
  }],
  ['unlink_other_ai_keeps_her_own_work', async e => {
    e.run(`setLinks({ gpt: { to: ['gpt', 'claude'], sec: true } })`)
    await atWork(e)
    e.run(`setLinks({ gpt: { to: ['gpt'], sec: true } })`)
    await e.advance(100)
    assert(e.state().pose === 'writing' && working(e), 'unlinking another AI stopped her own work: ' + e.state().pose)
  }],
  // ---- 工作中被抓起來 ----
  ['grab_at_work_reacts_then_goes_back_to_work', async e => {
    e.run(`setLively(true, true)`)
    await atWork(e)
    e.run(`grabbed(false)`)
    await e.advance(50)
    assert(e.state().pose === 'surprised' && e.state().bubble === '被抓起來了', 'no grab reaction at work: ' + JSON.stringify(e.state()))
    e.run(`hook('gpt','running','PreToolUse')`)   // 拎著的時候 AI 又動了：先記著
    await e.advance(1000)
    assert(e.state().pose === 'surprised', 'work pose took over while held: ' + e.state().pose)
    e.run(`dropped()`)
    await e.advance(1500)
    assert(e.state().pose === 'running', 'did not go back to the latest work after the drop: ' + e.state().pose)
    assert(e.state().bubble === '寫程式中', 'did not say the work line again: ' + e.state().bubble)
    assert(working(e), 'not working after the drop')
  }],
  ['held_long_at_work_stays_held', async e => {
    e.run(`setLively(true, true)`)
    await atWork(e)
    e.run(`grabbed(false)`)
    await e.advance(8000)   // 拎著不放：抓取的表情幾秒後收起，但還是拎著的樣子，不跳回工作
    assert(e.state().pose === 'surprised', 'jumped back to work while still held: ' + e.state().pose)
    e.run(`dropped()`)
    await e.advance(1500)
    assert(e.state().pose === 'writing', 'not back to work: ' + e.state().pose)
  }],
  ['thrown_up_at_work_flies_lands_then_works', async e => {
    e.run(`setLively(true, true)`)
    await atWork(e)
    e.run(`grabbed(false)`); await e.advance(300)
    e.run(`dropped(); tossed(0, 0.5, false, 0, false, 0.6)`)
    await e.advance(100)
    assert(e.state().pose === 'happy' && e.state().bubble === '飛起來了', 'no fly reaction at work: ' + JSON.stringify(e.state()))
    await e.advance(1500)
    e.run(`landed(400)`)
    await e.advance(100)
    assert(e.state().bubble === '平安落地', 'no landing line: ' + e.state().bubble)
    await e.advance(2500)
    assert(e.state().pose === 'writing' && e.state().bubble === '寫程式中', 'not back to work after landing: ' + JSON.stringify(e.state()))
  }],
  ['hard_landing_at_work_hurts_then_works', async e => {
    e.run(`setLively(true, true)`)
    await atWork(e)
    e.run(`grabbed(false)`); await e.advance(300)
    e.run(`dropped(); tossed(0.3, 0.5, true, 900, false, 0)`)
    await e.advance(800)
    e.run(`landed(2000)`)
    await e.advance(100)
    assert(e.state().pose === 'dizzy' && e.state().bubble === '好痛', 'no hard landing reaction at work: ' + JSON.stringify(e.state()))
    await e.advance(3000)
    assert(e.state().pose === 'writing', 'not back to work after the hard landing: ' + e.state().pose)
  }],
  ['caught_in_the_air_at_work', async e => {
    e.run(`setLively(true, true)`)
    await atWork(e)
    e.run(`grabbed(false)`); await e.advance(300)
    e.run(`dropped(); tossed(0, 0.5, false, 0, false, 0.6)`)
    await e.advance(300)
    e.run(`grabbed(true)`)
    await e.advance(50)
    assert(e.state().bubble === '接住了', 'no catch line at work: ' + e.state().bubble)
    e.run(`dropped()`)
    await e.advance(1500)
    assert(e.state().pose === 'writing' && e.state().bubble === '寫程式中', 'lost the work line after a catch: ' + JSON.stringify(e.state()))
  }],
  ['grab_at_work_in_quiet_mode_does_nothing', async e => {
    await atWork(e)
    e.run(`grabbed(false)`)
    await e.advance(50)
    assert(e.state().pose === 'writing' && e.state().bubble === '寫程式中', 'quiet mode reacted to a grab: ' + JSON.stringify(e.state()))
    e.run(`dropped()`)
    await e.advance(1500)
    assert(e.state().pose === 'writing', 'quiet mode lost the work pose: ' + e.state().pose)
  }],
  ['grab_when_idle_still_reacts', async e => {
    e.run(`setLively(true, true)`)
    e.run(`grabbed(false)`)
    await e.advance(50)
    assert(e.state().pose === 'surprised' && e.state().bubble === '被抓起來了', 'idle grab reaction broke: ' + JSON.stringify(e.state()))
    e.run(`dropped()`)
    await e.advance(1500)
    assert(e.state().pose === 'idle', 'idle grab did not settle: ' + e.state().pose)
  }],
]

;(async () => {
  const failures = []
  for (const [name, fn] of cases) {
    const e = await fresh()
    try {
      await fn(e)
      if (e.errors.length) throw Error(`page errors: ${JSON.stringify(e.errors)}`)
    } catch (err) { failures.push({ name, error: err.message }) }
  }
  console.log(JSON.stringify({ file: path.join(WEB, 'index.html'), passed: cases.length - failures.length, failed: failures.length, failures }, null, 2))
  if (failures.length) process.exitCode = 1
})()
