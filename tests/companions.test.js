const test = require('node:test')
const assert = require('node:assert/strict')
const C = require('../app/web/companions.js')

const NOW = 1_800_000_000_000
const ago = sec => NOW / 1000 - sec   // 會話裡的 ts 是秒

function byKey(list) { return Object.fromEntries(list.map(c => [c.key, c])) }

// ---- clientsOf ----

test('沒有 client 的舊條目：客戶端就用角色名，key 是 claude@claude', () => {
  const list = C.clientsOf({ claude: { s1: { pose: 'running', event: 'PreToolUse', ts: ago(5) } } }, NOW)
  assert.equal(list.length, 1)
  assert.deepEqual(list[0], { key: 'claude@claude', character: 'claude', client: 'claude', working: true, lastTs: ago(5) })
})

test('claude-desktop 和 claude-cli 各一條：兩個 key', () => {
  const list = C.clientsOf({ claude: {
    a: { pose: 'thinking', ts: ago(5), client: 'claude-desktop' },
    b: { pose: 'running', ts: ago(8), client: 'claude-cli' },
  } }, NOW)
  assert.deepEqual(list.map(c => c.key).sort(), ['claude@claude-cli', 'claude@claude-desktop'])
})

test('同一個 key 的多個會話合併：任一干活就算幹活，lastTs 取最大', () => {
  const list = C.clientsOf({ claude: {
    a: { pose: 'idle', ts: ago(2), client: 'claude-cli' },
    b: { pose: 'running', ts: ago(30), client: 'claude-cli' },
  } }, NOW)
  assert.equal(list.length, 1)
  assert.equal(list[0].working, true)
  assert.equal(list[0].lastTs, ago(2))
})

test('proud 和其他待機類姿態不算幹活', () => {
  for (const pose of ['idle', 'sleeping', 'happy', 'proud', 'tired']) {
    const [c] = C.clientsOf({ gpt: { s: { pose, ts: ago(1), client: 'codex' } } }, NOW)
    assert.equal(c.working, false, pose)
  }
})

test('asking 算幹活', () => {
  const [c] = C.clientsOf({ gpt: { s: { pose: 'asking', ts: ago(1), client: 'codex' } } }, NOW)
  assert.equal(c.working, true)
})

test('asking 不受 3 分鐘兜底，但最多算 10 分鐘：9 分鐘前算幹活，11 分鐘前不算', () => {
  const at = sec => C.clientsOf({ gpt: { s: { pose: 'asking', ts: ago(sec), client: 'codex' } } }, NOW)[0].working
  assert.equal(at(9 * 60), true)
  assert.equal(at(11 * 60), false)
})

test('模型調用中（Antigravity 的 PreInvocation、Gemini CLI 的 BeforeModel）思考很久也算幹活，最多 10 分鐘；別的思考照舊 3 分鐘', () => {
  // Antigravity 一次思考可以 6 分鐘以上（用戶實測 367 秒），中間一個事件都不發
  const at = (event, sec) => C.clientsOf({ gemini: { s: { pose: 'thinking', event, ts: ago(sec), client: 'antigravity' } } }, NOW)[0].working
  assert.equal(at('PreInvocation', 6 * 60), true)
  assert.equal(at('BeforeModel', 6 * 60), true)
  assert.equal(at('PreInvocation', 11 * 60), false)
  assert.equal(at('PostToolUse', 4 * 60), false)
  assert.equal(C.stuckAfter({ pose: 'thinking', event: 'PreInvocation' }), 600_000)
  assert.equal(C.stuckAfter({ pose: 'running', event: 'PreToolUse' }), 180_000)
})

test('一輪結束（Stop / SessionEnd）不管什麼姿態都不算幹活；中途出錯的 oops 還算', () => {
  const w = s => C.clientsOf({ claude: { s: { ts: ago(5), client: 'claude-cli', ...s } } }, NOW)[0].working
  assert.equal(w({ pose: 'surprised', event: 'Stop' }), false)
  assert.equal(w({ pose: 'oops', event: 'Stop' }), false)
  assert.equal(w({ pose: 'running', event: 'SessionEnd' }), false)
  assert.equal(w({ pose: 'oops', event: 'PostToolUseFailure' }), true)
})

test('4 分鐘前的 running 不算幹活（3 分鐘卡住兜底）', () => {
  const [c] = C.clientsOf({ gpt: { s: { pose: 'running', ts: ago(240), client: 'codex' } } }, NOW)
  assert.equal(c.working, false)
  const [d] = C.clientsOf({ gpt: { s: { pose: 'running', ts: ago(170), client: 'codex' } } }, NOW)
  assert.equal(d.working, true)
})

test('導出時間常數', () => {
  assert.equal(C.STUCK_AFTER, 180_000)
  assert.equal(C.LEAVE_AFTER, 60_000)
  assert.equal(C.CLI_RECENT, 600_000)
  assert.equal(C.CLAIM_STICK, 60_000)
  assert.equal(C.CLAIM_FRESH, 1_800_000)
})

// ---- mainClaim ----

const desktopCli = (desktop, cli) => C.clientsOf({ claude: {
  a: { ts: ago(10), pose: 'running', client: 'claude-desktop', ...desktop },
  b: { ts: ago(20), pose: 'running', client: 'claude-cli', ...cli },
} }, NOW)

test('前臺是 Claude 桌面：佔著 claude@claude-desktop', () => {
  const clients = desktopCli({ ts: ago(30) }, { ts: ago(1) })   // 終端那個事件更新，但前臺對得上桌面
  const r = C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'ai', character: 'claude', client: 'claude-desktop' }, clients, last: null, nowMs: NOW })
  assert.equal(r.key, 'claude@claude-desktop')
  assert.equal(r.since, NOW)
})

test('前臺是普通程序：佔著最近有事件的那個', () => {
  const clients = desktopCli({ ts: ago(30) }, { ts: ago(1) })
  const r = C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'other' }, clients, last: null, nowMs: NOW })
  assert.equal(r.key, 'claude@claude-cli')
})

test('前臺是終端：取這個角色最近幹過活的命令行客戶端', () => {
  const clients = desktopCli({ ts: ago(1) }, { ts: ago(30) })
  const r = C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'terminal' }, clients, last: null, nowMs: NOW })
  assert.equal(r.key, 'claude@claude-cli')
})

test('前臺是 AI 但沒給 client：取最近有事件的那個', () => {
  const clients = desktopCli({ ts: ago(30) }, { ts: ago(1) })
  const r = C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'ai' }, clients, last: null, nowMs: NOW })
  assert.equal(r.key, 'claude@claude-cli')
})

test('只看主桌寵當前角色的客戶端；沒有就是 null', () => {
  const clients = C.clientsOf({ gpt: { s: { pose: 'running', ts: ago(1), client: 'codex' } } }, NOW)
  const r = C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'other' }, clients, last: null, nowMs: NOW })
  assert.equal(r.key, null)
})

test('主桌寵角色只剩很久以前的會話：不算佔著（Windows 反饋：前天的 deepseek@workbuddy 讓主桌寵一直是 DeepSeek）', () => {
  const stale = C.clientsOf({ deepseek: { w: { pose: 'proud', event: 'Stop', ts: ago(230780), client: 'workbuddy' } } }, NOW)
  assert.equal(C.mainClaim({ mainCharacter: 'deepseek', foreground: { kind: 'ai', character: 'gpt', client: 'codex' }, clients: stale, last: null, nowMs: NOW }).key, null)
  // 上次佔著它也一樣：停下早過了粘住期，又沒有新的會話
  const last = { key: 'deepseek@workbuddy', since: NOW - 300_000_000 }
  assert.equal(C.mainClaim({ mainCharacter: 'deepseek', foreground: { kind: 'other' }, clients: stale, last, nowMs: NOW }).key, null)
})

test('停下 29 分鐘的會話還算佔著，31 分鐘不算', () => {
  const at = sec => C.clientsOf({ claude: { a: { pose: 'proud', event: 'Stop', ts: ago(sec), client: 'claude-desktop' } } }, NOW)
  assert.equal(C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'other' }, clients: at(29 * 60), last: null, nowMs: NOW }).key, 'claude@claude-desktop')
  assert.equal(C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'other' }, clients: at(31 * 60), last: null, nowMs: NOW }).key, null)
})

test('已經佔著桌面、桌面還在幹活，終端有更新的事件：不換', () => {
  const last = { key: 'claude@claude-desktop', since: NOW - 300_000 }
  const clients = desktopCli({ ts: ago(60) }, { ts: ago(1) })
  const r = C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'terminal' }, clients, last, nowMs: NOW })
  assert.deepEqual(r, last)
})

test('桌面停了 59 秒不換，61 秒換', () => {
  const last = { key: 'claude@claude-desktop', since: NOW - 300_000 }
  const at59 = desktopCli({ pose: 'proud', ts: ago(59) }, { ts: ago(1) })
  assert.deepEqual(C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'other' }, clients: at59, last, nowMs: NOW }), last)
  const at61 = desktopCli({ pose: 'proud', ts: ago(61) }, { ts: ago(1) })
  const r = C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'other' }, clients: at61, last, nowMs: NOW })
  assert.equal(r.key, 'claude@claude-cli')
  assert.equal(r.since, NOW)
})

test('粘住期過了、重新選還是同一個：since 不變', () => {
  const last = { key: 'claude@claude-desktop', since: NOW - 300_000 }
  const clients = desktopCli({ pose: 'proud', ts: ago(120) }, { pose: 'proud', ts: ago(200) })
  assert.deepEqual(C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'other' }, clients, last, nowMs: NOW }), last)
})

test('佔著的客戶端已經沒有會話了：重新選', () => {
  const last = { key: 'claude@claude-desktop', since: NOW - 300_000 }
  const clients = C.clientsOf({ claude: { b: { pose: 'running', ts: ago(1), client: 'claude-cli' } } }, NOW)
  assert.equal(C.mainClaim({ mainCharacter: 'claude', foreground: { kind: 'other' }, clients, last, nowMs: NOW }).key, 'claude@claude-cli')
})

test('換了 mainCharacter：粘住失效，立刻重新選', () => {
  const last = { key: 'claude@claude-desktop', since: NOW - 300_000 }
  const clients = C.clientsOf({
    claude: { a: { pose: 'running', ts: ago(1), client: 'claude-desktop' } },
    gpt: { c: { pose: 'running', ts: ago(5), client: 'codex' } },
  }, NOW)
  const r = C.mainClaim({ mainCharacter: 'gpt', foreground: { kind: 'other' }, clients, last, nowMs: NOW })
  assert.deepEqual(r, { key: 'gpt@codex', since: NOW })
})

// ---- inAISoftware ----

const codexAt = sec => C.clientsOf({ gpt: { s: { pose: 'proud', ts: ago(sec), client: 'codex' } } }, NOW)

test('終端在前臺、9 分鐘前 codex 幹過活 → 算；11 分鐘 → 不算', () => {
  assert.equal(C.inAISoftware({ foreground: { kind: 'terminal' }, clients: codexAt(9 * 60), nowMs: NOW }), true)
  assert.equal(C.inAISoftware({ foreground: { kind: 'terminal' }, clients: codexAt(11 * 60), nowMs: NOW }), false)
})

test('終端在前臺、只有 claude-desktop 幹過活 → 不算', () => {
  const clients = C.clientsOf({ claude: { a: { pose: 'running', ts: ago(5), client: 'claude-desktop' } } }, NOW)
  assert.equal(C.inAISoftware({ foreground: { kind: 'terminal' }, clients, nowMs: NOW }), false)
})

test('終端在前臺、沒有 client 的舊 Claude 條目 5 分鐘前有事件 → 算（按 claude-cli）', () => {
  const clients = C.clientsOf({ claude: { s: { pose: 'proud', event: 'Stop', ts: ago(300) } } }, NOW)
  assert.equal(clients[0].key, 'claude@claude')
  assert.equal(C.inAISoftware({ foreground: { kind: 'terminal' }, clients, nowMs: NOW }), true)
})

test('ai / ours → 算；other → 不算', () => {
  assert.equal(C.inAISoftware({ foreground: { kind: 'ours' }, clients: [], nowMs: NOW }), true)
  assert.equal(C.inAISoftware({ foreground: { kind: 'ai', character: 'claude' }, clients: [], nowMs: NOW }), true)
  assert.equal(C.inAISoftware({ foreground: { kind: 'other' }, clients: codexAt(5), nowMs: NOW }), false)
})

// ---- decide ----

// 一條會話 → clients；t 是相對 NOW 的毫秒（可正可負），sec 是會話距 t 的秒數
const sess = (character, client, pose, sec, t = 0, event) =>
  ({ [character]: { [character + client]: { pose, ts: (NOW + t) / 1000 - sec, client, ...(event ? { event } : {}) } } })
const merge = (...parts) => {
  const out = {}
  for (const p of parts) for (const [ch, ss] of Object.entries(p)) out[ch] = { ...(out[ch] || {}), ...ss }
  return out
}
const cl = (t, ...parts) => C.clientsOf(merge(...parts), NOW + t)

function run(input) {
  return C.decide({
    claimKey: 'claude@claude-desktop', mainCharacter: 'claude', inAI: true,
    rest: 'auto', gathered: [], running: null, coveredByStandIn: new Set(), prev: null,
    ...input,
    nowMs: NOW + (input.t || 0),
  })
}
const keys = r => r.pets.map(p => p.key)

const desktopBusy = t => sess('claude', 'claude-desktop', 'running', 2, t)
const codexBusy = t => sess('gpt', 'codex', 'running', 1, t)
const codexDone = (t, sec = 1) => sess('gpt', 'codex', 'proud', sec, t, 'Stop')

test('Claude 主桌寵佔著 desktop，codex 幹活 → pets 有 gpt@codex', () => {
  const r = run({ clients: cl(0, desktopBusy(0), codexBusy(0)) })
  assert.deepEqual(r.pets, [{ key: 'gpt@codex', character: 'gpt', client: 'codex', via: 'work', quota: true }])
  assert.deepEqual(r.leaving, [])
})

test('codex 幹完、inAI 為 true 過了 5 分鐘 → 還在', () => {
  const a = run({ clients: cl(0, codexBusy(0)) })
  const b = run({ t: 300_000, clients: cl(300_000, codexDone(0, 0)), prev: a.state })   // 剛乾完
  const c = run({ t: 600_000, clients: cl(600_000, codexDone(300_000, 0)), prev: b.state })
  assert.deepEqual(keys(c), ['gpt@codex'])
  assert.deepEqual(c.leaving, [])
})

test('inAI 為 false 持續 59 秒 → 還在；61 秒 → 在 leaving 裡', () => {
  const a = run({ clients: cl(0, codexBusy(0)) })
  const b = run({ t: 1000, inAI: false, clients: cl(1000, codexDone(1000)), prev: a.state })
  assert.deepEqual(keys(b), ['gpt@codex'])
  const c59 = run({ t: 60_000, inAI: false, clients: cl(60_000, codexDone(1000)), prev: b.state })
  assert.deepEqual(keys(c59), ['gpt@codex'])
  assert.deepEqual(c59.leaving, [])
  const c61 = run({ t: 62_000, inAI: false, clients: cl(62_000, codexDone(1000)), prev: c59.state })
  assert.deepEqual(keys(c61), [])
  assert.deepEqual(c61.leaving, ['gpt@codex'])
})

test('走開 50 秒、回到 AI 軟件 1 秒、再走開 50 秒 → 還在', () => {
  const done = cl(0, codexDone(0))
  let r = run({ clients: cl(0, codexBusy(0)) })
  r = run({ t: 1000, inAI: false, clients: done, prev: r.state })
  r = run({ t: 51_000, inAI: false, clients: done, prev: r.state })
  r = run({ t: 51_000, inAI: true, clients: done, prev: r.state })
  r = run({ t: 52_000, inAI: false, clients: done, prev: r.state })
  r = run({ t: 102_000, inAI: false, clients: done, prev: r.state })
  assert.deepEqual(keys(r), ['gpt@codex'])
  assert.deepEqual(r.leaving, [])
})

test('走開 5 分鐘時她一直在幹活、這才停下 → 停下後 59 秒還在，61 秒在 leaving 裡', () => {
  let r = run({ clients: cl(0, codexBusy(0)) })
  for (let t = 1000; t <= 301_000; t += 60_000) r = run({ t, inAI: false, clients: cl(t, codexBusy(t)), prev: r.state })
  assert.deepEqual(keys(r), ['gpt@codex'])
  const stopped = cl(301_000, codexDone(301_000))
  r = run({ t: 301_000, inAI: false, clients: stopped, prev: r.state })
  assert.deepEqual(keys(r), ['gpt@codex'])
  const at59 = run({ t: 360_000, inAI: false, clients: stopped, prev: r.state })
  assert.deepEqual(keys(at59), ['gpt@codex'])
  assert.deepEqual(at59.leaving, [])
  const at61 = run({ t: 362_000, inAI: false, clients: stopped, prev: at59.state })
  assert.deepEqual(at61.leaving, ['gpt@codex'])
})

test('3 分鐘卡住兜底讓她變成不幹活：從發現的那一刻起算 1 分鐘，不按舊的 lastTs 立刻走', () => {
  // 最後一條 running 在 t=0；走開很久；t=181 秒時兜底判成不幹活
  let r = run({ clients: cl(0, codexBusy(0)) })
  r = run({ t: 1000, inAI: false, clients: cl(1000, codexBusy(0)), prev: r.state })
  r = run({ t: 120_000, inAI: false, clients: cl(120_000, codexBusy(0)), prev: r.state })
  r = run({ t: 181_000, inAI: false, clients: cl(181_000, codexBusy(0)), prev: r.state })
  assert.deepEqual(keys(r), ['gpt@codex'])
  r = run({ t: 240_000, inAI: false, clients: cl(240_000, codexBusy(0)), prev: r.state })
  assert.deepEqual(keys(r), ['gpt@codex'])
  r = run({ t: 242_000, inAI: false, clients: cl(242_000, codexBusy(0)), prev: r.state })
  assert.deepEqual(r.leaving, ['gpt@codex'])
})

test('codex 會話全部消失 → 立刻在 leaving 裡', () => {
  const a = run({ clients: cl(0, codexBusy(0)) })
  const b = run({ t: 1000, clients: cl(1000, desktopBusy(1000)), prev: a.state })
  assert.deepEqual(keys(b), [])
  assert.deepEqual(b.leaving, ['gpt@codex'])
})

test("rest:'stay' 時走開 10 分鐘 → 還在；running 不含它 → 走", () => {
  // 主桌寵是 GPT、佔著 codex；Claude 桌面（有窗口的程序）冒一隻，codex（命令行）不看 running
  const base = { rest: 'stay', mainCharacter: 'gpt', claimKey: 'gpt@codex' }
  // 外殼認得 Claude 桌面：開始時 running 裡有她（之後沒了才算程序關掉）
  const a = run({ ...base, running: new Set(['claude@claude-desktop']), clients: cl(0, desktopBusy(0), sess('gemini', 'gemini', 'running', 1)) })
  assert.deepEqual(keys(a), ['claude@claude-desktop', 'gemini@gemini'])
  const idle = t => cl(t, sess('claude', 'claude-desktop', 'proud', 1, 0, 'Stop'), sess('gemini', 'gemini', 'proud', 1, 0, 'Stop'))
  const b = run({ ...base, t: 1000, inAI: false, clients: idle(1000), prev: a.state })
  const c = run({ ...base, t: 601_000, inAI: false, clients: idle(601_000), prev: b.state })
  assert.deepEqual(keys(c), ['claude@claude-desktop', 'gemini@gemini'])
  assert.deepEqual(c.leaving, [])
  const d = run({ ...base, t: 602_000, inAI: false, running: new Set(), clients: idle(602_000), prev: c.state })
  assert.deepEqual(keys(d), ['gemini@gemini'])
  assert.deepEqual(d.leaving, ['claude@claude-desktop'])
})

test('sentHome 後同一 key 舊會話還在 → 不出現；新一輪 working → 出現', () => {
  const a = run({ clients: cl(0, codexBusy(0)) })
  const sent = C.sendHome(a.state, 'gpt@codex', NOW + 1000)
  const b = run({ t: 1000, clients: cl(1000, codexBusy(0)), prev: sent })   // 還是 1 秒前那條
  assert.deepEqual(keys(b), [])
  assert.deepEqual(b.leaving, ['gpt@codex'])
  const c = run({ t: 5000, clients: cl(5000, codexDone(5000)), prev: b.state })   // 這一輪做完
  assert.deepEqual(keys(c), [])
  const d = run({ t: 9000, clients: cl(9000, codexBusy(9000)), prev: c.state })   // 新一輪
  assert.deepEqual(keys(d), ['gpt@codex'])
  assert.deepEqual(d.state.sentHome, {})
})

test('幹活中途送回去：這一輪後面的事件不放她回來；Stop 後還不回來；新一輪開始才出現', () => {
  let r = run({ clients: cl(0, codexBusy(0)) })
  r = run({ t: 1000, clients: cl(1000, codexBusy(1000)), prev: C.sendHome(r.state, 'gpt@codex', NOW + 1000) })
  assert.deepEqual(r.leaving, ['gpt@codex'])
  for (const t of [3000, 6000, 9000, 12_000]) {   // 同一輪裡接著來的 PreToolUse / PostToolUse
    r = run({ t, clients: cl(t, codexBusy(t)), prev: r.state })
    assert.deepEqual(keys(r), [], String(t))
  }
  r = run({ t: 15_000, clients: cl(15_000, codexDone(15_000)), prev: r.state })
  assert.deepEqual(keys(r), [])
  r = run({ t: 20_000, clients: cl(20_000, codexBusy(20_000)), prev: r.state })
  assert.deepEqual(keys(r), ['gpt@codex'])
  assert.deepEqual(r.state.sentHome, {})
})

test('集合來的收編了 gpt@codex，codex 會話全部結束 → 退回 gpt@gather；gpt 別的客戶端幹活由她再收編，不多冒一隻', () => {
  let r = run({ gathered: ['gpt'], clients: cl(0, codexBusy(0)) })
  assert.deepEqual(keys(r), ['gpt@codex'])
  r = run({ t: 1000, gathered: ['gpt'], clients: cl(1000, desktopBusy(1000)), prev: r.state })
  assert.deepEqual(r.pets.map(p => [p.key, p.client, p.via]), [['gpt@gather', null, 'gather']])
  assert.deepEqual(r.leaving, [])
  r = run({ t: 2000, gathered: ['gpt'], clients: cl(2000, sess('gpt', 'chatgpt', 'running', 1, 2000)), prev: r.state })
  assert.deepEqual(r.pets.map(p => [p.key, p.client, p.via]), [['gpt@chatgpt', 'chatgpt', 'gather']])
})

test('gathered 裡有主桌寵正演著的角色：不叫她', () => {
  const r = run({ gathered: ['claude', 'gpt'], clients: cl(0, desktopBusy(0), sess('claude', 'claude-cli', 'running', 1)) })
  assert.deepEqual(r.pets.map(p => [p.key, p.via]), [['gpt@gather', 'gather'], ['claude@claude-cli', 'work']])
})

test('sendHome 沒有 state 時給的初始 state 和 decide 的同一個形狀', () => {
  const s = C.sendHome(null, 'gpt@codex', NOW)
  assert.deepEqual(Object.keys(s).sort(), ['awaySince', 'gatherKeys', 'idleSince', 'pets', 'sentHome'])
})

test("集合 ['gpt','deepseek'] → 兩隻 via:'gather'、client:null；codex 開始幹活 → gpt 那隻收編為 gpt@codex，只有一隻 gpt", () => {
  const a = run({ gathered: ['gpt', 'deepseek'], clients: cl(0, desktopBusy(0)) })
  assert.deepEqual(a.pets.map(p => [p.character, p.client, p.via]), [['gpt', null, 'gather'], ['deepseek', null, 'gather']])
  const b = run({ t: 1000, gathered: ['gpt', 'deepseek'], clients: cl(1000, desktopBusy(1000), codexBusy(1000)), prev: a.state })
  assert.deepEqual(b.pets.map(p => [p.key, p.client, p.via]), [['gpt@codex', 'codex', 'gather'], [a.pets[1].key, null, 'gather']])
  assert.equal(b.pets.filter(p => p.character === 'gpt').length, 1)
  assert.deepEqual(b.leaving, [])
  assert.equal(b.state.gatherKeys.gpt, 'gpt@codex')
})

test("解散（gathered:[]）→ 兩隻都在 leaving", () => {
  const a = run({ gathered: ['gpt', 'deepseek'], clients: cl(0, desktopBusy(0)) })
  const b = run({ t: 1000, gathered: [], clients: cl(1000, desktopBusy(1000)), prev: a.state })
  assert.deepEqual(b.pets, [])
  assert.deepEqual(b.leaving, a.pets.map(p => p.key))
  assert.deepEqual(b.state.gatherKeys, {})
})

test('主桌寵 Claude 佔著 desktop、cli 也在幹活 → 冒一隻 claude@claude-cli，quota:false', () => {
  const r = run({ clients: cl(0, desktopBusy(0), sess('claude', 'claude-cli', 'running', 1)) })
  assert.deepEqual(r.pets, [{ key: 'claude@claude-cli', character: 'claude', client: 'claude-cli', via: 'work', quota: false }])
})

test('主桌寵是 GPT，兩隻 Claude → 先出現的那隻 quota:true', () => {
  const base = { mainCharacter: 'gpt', claimKey: 'gpt@codex' }
  const a = run({ ...base, clients: cl(0, desktopBusy(0)) })
  const b = run({ ...base, t: 1000, clients: cl(1000, sess('claude', 'claude-cli', 'running', 1, 1000), desktopBusy(1000)), prev: a.state })
  assert.deepEqual(b.pets.map(p => [p.key, p.quota]), [['claude@claude-desktop', true], ['claude@claude-cli', false]])
})

test('coveredByStandIn 含 gpt → codex 幹活不冒；叫出來的 gpt 照樣站著，但不收編 codex', () => {
  const r = run({ coveredByStandIn: new Set(['gpt']), gathered: ['gpt'], clients: cl(0, desktopBusy(0), codexBusy(0)) })
  assert.deepEqual(r.pets.map(p => [p.character, p.client, p.via]), [['gpt', null, 'gather']])
  const w = run({ coveredByStandIn: new Set(['gpt']), clients: cl(0, desktopBusy(0), codexBusy(0)) })
  assert.deepEqual(w.pets, [])
})

test('換主桌寵後新角色代演了叫出來的那隻的角色 → 她不消失', () => {
  const a = run({ gathered: ['claude'], clients: cl(0) })
  const b = run({ t: 1000, gathered: ['claude'], coveredByStandIn: new Set(['claude']), clients: cl(1000), prev: a.state })
  assert.deepEqual(b.pets.map(p => p.character), ['claude'])
  assert.deepEqual(b.leaving, [])
})

test('解散時收編的客戶端還在幹活 → 不走，轉成 via:work 留著（不 bye、不重新冒）；沒在幹活的照常走', () => {
  const a = run({ gathered: ['gpt', 'deepseek'], clients: cl(0, desktopBusy(0), codexBusy(0)) })
  assert.equal(a.pets[0].key, 'gpt@codex')
  const b = run({ t: 1000, gathered: [], clients: cl(1000, desktopBusy(1000), codexBusy(1000)), prev: a.state })
  assert.deepEqual(b.pets.map(p => [p.key, p.client, p.via]), [['gpt@codex', 'codex', 'work']])
  assert.deepEqual(b.leaving, [a.pets[1].key])
  assert.deepEqual(b.state.gatherKeys, {})
})

test('解散時收編的客戶端已經停了 → 照常走', () => {
  const a = run({ gathered: ['gpt'], clients: cl(0, desktopBusy(0), codexBusy(0)) })
  const b = run({ t: 1000, gathered: [], clients: cl(1000, desktopBusy(1000), codexDone(1000)), prev: a.state })
  assert.deepEqual(b.pets, [])
  assert.deepEqual(b.leaving, ['gpt@codex'])
})

test('workPets:false（開關關著只集合）→ 幹活的客戶端不冒；集合來的照樣收編；已站著的 work 那隻走；解散後收編的也走', () => {
  const r = run({ workPets: false, clients: cl(0, desktopBusy(0), codexBusy(0)) })
  assert.deepEqual(r.pets, [])
  const g = run({ workPets: false, gathered: ['gpt'], clients: cl(0, desktopBusy(0), codexBusy(0)) })
  assert.deepEqual(g.pets.map(p => [p.key, p.via]), [['gpt@codex', 'gather']])
  const w = run({ clients: cl(0, desktopBusy(0), codexBusy(0)) })
  const off = run({ t: 1000, workPets: false, clients: cl(1000, desktopBusy(1000), codexBusy(1000)), prev: w.state })
  assert.deepEqual(off.pets, [])
  assert.deepEqual(off.leaving, ['gpt@codex'])
  const d = run({ t: 1000, workPets: false, gathered: [], clients: cl(1000, desktopBusy(1000), codexBusy(1000)), prev: g.state })
  assert.deepEqual(d.pets, [])
  assert.deepEqual(d.leaving, ['gpt@codex'])
})

test("rest:'stay'、running 不含她但還在幹活：只走一次，之後不再冒出來（不會 bye / 再冒循環）", () => {
  const base = { rest: 'stay', mainCharacter: 'gpt', claimKey: 'gpt@codex' }
  const a = run({ ...base, running: new Set(['gpt@codex', 'claude@claude-desktop']), clients: cl(0, desktopBusy(0)) })
  assert.deepEqual(keys(a), ['claude@claude-desktop'])
  const running = new Set(['gpt@codex'])   // Claude 桌面關掉了
  const b = run({ ...base, t: 1000, running, clients: cl(1000, desktopBusy(1000)), prev: a.state })
  assert.deepEqual(keys(b), [])
  assert.deepEqual(b.leaving, ['claude@claude-desktop'])
  const c = run({ ...base, t: 2000, running, clients: cl(2000, desktopBusy(2000)), prev: b.state })
  assert.deepEqual(keys(c), [])
  assert.deepEqual(c.leaving, [])
  const d = run({ ...base, t: 7000, running, clients: cl(7000, desktopBusy(7000)), prev: c.state })
  assert.deepEqual(keys(d), [])
  assert.deepEqual(d.leaving, [])
})

test("rest:'stay'：外殼認不出的有窗口的程序（從沒在 running 裡出現過）幹活 → 出現，之後一直留著（只看 SessionEnd）", () => {
  const base = { rest: 'stay', mainCharacter: 'gpt', claimKey: 'gpt@codex' }
  const running = new Set(['gpt@codex'])
  const a = run({ ...base, running, clients: cl(0, desktopBusy(0)) })
  assert.deepEqual(keys(a), ['claude@claude-desktop'])
  const idle = t => cl(t, sess('claude', 'claude-desktop', 'proud', 1, 0, 'Stop'))
  const b = run({ ...base, t: 1000, running, inAI: false, clients: idle(1000), prev: a.state })
  const c = run({ ...base, t: 601_000, running, inAI: false, clients: idle(601_000), prev: b.state })
  assert.deepEqual(keys(c), ['claude@claude-desktop'])
  assert.deepEqual(c.leaving, [])
  // 會話全部結束（SessionEnd 刪掉）才走
  const d = run({ ...base, t: 602_000, running, clients: cl(602_000), prev: c.state })
  assert.deepEqual(keys(d), [])
  assert.deepEqual(d.leaving, ['claude@claude-desktop'])
})

test("rest:'stay'：程序關掉走了之後再打開、又幹活 → 再出現", () => {
  const base = { rest: 'stay', mainCharacter: 'gpt', claimKey: 'gpt@codex' }
  const open = new Set(['gpt@codex', 'claude@claude-desktop']), closed = new Set(['gpt@codex'])
  const a = run({ ...base, running: open, clients: cl(0, desktopBusy(0)) })
  const b = run({ ...base, t: 1000, running: closed, clients: cl(1000, desktopBusy(1000)), prev: a.state })
  assert.deepEqual(b.leaving, ['claude@claude-desktop'])
  const c = run({ ...base, t: 6000, running: closed, clients: cl(6000, desktopBusy(6000)), prev: b.state })
  assert.deepEqual(keys(c), [])
  assert.deepEqual(c.leaving, [])
  const d = run({ ...base, t: 9000, running: open, clients: cl(9000, desktopBusy(9000)), prev: c.state })
  assert.deepEqual(keys(d), ['claude@claude-desktop'])
  assert.deepEqual(d.leaving, [])
})

test("rest:'stay'：沒有 client 的舊 gpt@gpt 算命令行，不看 running", () => {
  const base = { rest: 'stay', mainCharacter: 'claude', claimKey: 'claude@claude-desktop' }
  const old = t => ({ gpt: { s: { pose: 'running', ts: (NOW + t) / 1000 - 1 } } })
  const a = run({ ...base, running: new Set(), clients: cl(0, old(0)) })
  assert.deepEqual(keys(a), ['gpt@gpt'])
  const b = run({ ...base, t: 1000, running: new Set(), clients: cl(1000, old(1000)), prev: a.state })
  assert.deepEqual(keys(b), ['gpt@gpt'])
  assert.deepEqual(b.leaving, [])
})

test('isCli：hermes 和各角色沒有 client 的舊條目按默認接入算；claude-desktop / cursor 不算', () => {
  assert.equal(C.CLI_CLIENTS.has('hermes'), true)
  for (const ch of ['claude', 'gpt', 'deepseek', 'gemini', 'qwen', 'grok']) assert.equal(C.isCli({ character: ch, client: ch }), true, ch)
  assert.equal(C.isCli({ character: 'claude', client: 'claude-desktop' }), false)
  assert.equal(C.isCli({ character: 'claude', client: 'cursor' }), false)
  assert.equal(C.isCli({ character: 'glm', client: 'glm' }), false)
})

// ---- rest:'open'：AI 程序開著就在 ----
// characterOf：在跑的程序（running 裡的客戶端）還沒有會話時出哪個角色（頁面按 clientCharacter 算好交進來）

const openBase = { rest: 'open', mainCharacter: 'gpt', claimKey: 'gpt@codex', characterOf: { 'claude-desktop': 'claude' } }

test("rest:'open'：Claude 桌面開著、還沒會話 → 出一隻 claude@claude-desktop；程序關掉 → 走", () => {
  const a = run({ ...openBase, running: new Set(['claude@claude-desktop', 'gpt@claude-desktop']), clients: [] })
  assert.deepEqual(keys(a), ['claude@claude-desktop'])
  const b = run({ ...openBase, t: 1000, running: new Set(), clients: [], prev: a.state })
  assert.deepEqual(keys(b), [])
  assert.deepEqual(b.leaving, ['claude@claude-desktop'])
})

test("rest:'open'：程序開著、會話閒著、你也離開 AI 軟件很久 → 一直在", () => {
  const running = new Set(['claude@claude-desktop'])
  const idle = t => cl(t, sess('claude', 'claude-desktop', 'proud', 1, 0, 'Stop'))
  const a = run({ ...openBase, running, clients: idle(0) })
  const b = run({ ...openBase, t: 1000, running, inAI: false, clients: idle(1000), prev: a.state })
  const c = run({ ...openBase, t: 3_600_000, running, inAI: false, clients: idle(3_600_000), prev: b.state })
  assert.deepEqual(keys(c), ['claude@claude-desktop'])
  assert.deepEqual(c.leaving, [])
})

test("rest:'open'：命令行 AI 有會話就在（10 分鐘內有動靜），10 分鐘沒動靜先走，又幹活再來", () => {
  const base = { ...openBase, mainCharacter: 'gpt', claimKey: 'gpt@codex', running: new Set() }
  const a = run({ ...base, clients: cl(0, sess('gemini', 'gemini', 'idle', 1, 0, 'SessionStart')) })
  assert.deepEqual(keys(a), ['gemini@gemini'])
  // 之後一直沒新事件：會話停在時刻 0 前 1 秒那次
  const b = run({ ...base, t: 590_000, inAI: false, clients: cl(590_000, sess('gemini', 'gemini', 'idle', 1)), prev: a.state })
  assert.deepEqual(keys(b), ['gemini@gemini'])
  const c = run({ ...base, t: 601_000, inAI: false, clients: cl(601_000, sess('gemini', 'gemini', 'idle', 1)), prev: b.state })
  assert.deepEqual(keys(c), [])
  assert.deepEqual(c.leaving, ['gemini@gemini'])
  const d = run({ ...base, t: 700_000, clients: cl(700_000, sess('gemini', 'gemini', 'running', 1, 700_000)), prev: c.state })
  assert.deepEqual(keys(d), ['gemini@gemini'])
})

test("rest:'open'：codex 是命令行客戶端，但程序（Codex 桌面 / codex 進程）在跑就算開著", () => {
  const base = { ...openBase, mainCharacter: 'claude', claimKey: 'claude@claude-desktop', characterOf: { codex: 'gpt' } }
  const a = run({ ...base, running: new Set(['gpt@codex', 'claude@codex']), clients: cl(0, desktopBusy(0)) })
  assert.deepEqual(keys(a), ['gpt@codex'])
  const old = t => cl(t, desktopBusy(t), sess('gpt', 'codex', 'proud', 1200, 0, 'Stop'))   // 會話 20 分鐘沒動靜了
  const b = run({ ...base, t: 1000, running: new Set(['gpt@codex']), clients: old(1000), prev: a.state })
  assert.deepEqual(keys(b), ['gpt@codex'])
})

test("rest:'open'：Cursor 開著，上次在裡面的是 Claude → 先出 claude@cursor；開始用 GPT → 換成 gpt@cursor", () => {
  const base = { ...openBase, characterOf: { cursor: 'claude' } }
  const running = new Set(['claude@cursor', 'gpt@cursor'])
  const a = run({ ...base, running, clients: [] })
  assert.deepEqual(keys(a), ['claude@cursor'])
  const b = run({ ...base, t: 1000, running, clients: cl(1000, sess('gpt', 'cursor', 'thinking', 1)), prev: a.state })
  assert.deepEqual(keys(b), ['gpt@cursor'])
  assert.deepEqual(b.leaving, ['claude@cursor'])
})

test("rest:'open'：程序開著但不知道是誰（characterOf 裡沒有）→ 不出", () => {
  const a = run({ ...openBase, characterOf: {}, running: new Set(['claude@cursor', 'gpt@cursor']), clients: [] })
  assert.deepEqual(keys(a), [])
})

test("rest:'open'：主桌寵還沒佔著客戶端、程序是她自己的角色 → 不另出一隻（她就是那隻）", () => {
  const a = run({ ...openBase, mainCharacter: 'claude', claimKey: null, running: new Set(['claude@claude-desktop']), clients: [] })
  assert.deepEqual(keys(a), [])
})

test("rest:'open'：workPets:false（開關關著）→ 程序開著也不出", () => {
  const a = run({ ...openBase, workPets: false, running: new Set(['claude@claude-desktop']), clients: [] })
  assert.deepEqual(keys(a), [])
})

test("rest:'open'：讓她先回去 → 程序還開著也不回來；幹活了再來", () => {
  const running = new Set(['claude@claude-desktop'])
  const a = run({ ...openBase, running, clients: [] })
  const sent = C.sendHome(a.state, 'claude@claude-desktop', NOW + 1000)
  const b = run({ ...openBase, t: 2000, running, clients: [], prev: sent })
  assert.deepEqual(keys(b), [])
  const c = run({ ...openBase, t: 60_000, running, clients: [], prev: b.state })
  assert.deepEqual(keys(c), [])
  const d = run({ ...openBase, t: 70_000, running, clients: cl(70_000, desktopBusy(70_000)), prev: c.state })
  assert.deepEqual(keys(d), ['claude@claude-desktop'])
})

test('clientCharacter：上次在裡面的角色 > 程序默認的角色 > 客戶端名就是角色；沒裝的角色不算', () => {
  const valid = new Set(['claude', 'gpt', 'gemini', 'deepseek'])
  assert.equal(C.clientCharacter('cursor', { cursor: 'gpt' }, valid), 'gpt')
  assert.equal(C.clientCharacter('cursor', {}, valid), null)
  assert.equal(C.clientCharacter('codex', {}, valid), 'gpt')
  assert.equal(C.clientCharacter('codex', { codex: 'deepseek' }, valid), 'deepseek')
  assert.equal(C.clientCharacter('claude-desktop', {}, valid), 'claude')
  assert.equal(C.clientCharacter('antigravity', {}, valid), 'gemini')
  assert.equal(C.clientCharacter('deepseek', {}, valid), 'deepseek')
  assert.equal(C.clientCharacter('cursor', { cursor: 'grok' }, valid), null)   // 記著的角色沒裝
})

test('rememberClients：每個客戶端記最近有動靜的那個角色；沒變就返回原來那份', () => {
  const was = { cursor: 'claude' }
  const clients = C.clientsOf(merge(sess('gpt', 'cursor', 'idle', 5), sess('claude', 'cursor', 'idle', 50), sess('gemini', 'gemini', 'idle', 1)), NOW)
  assert.deepEqual(C.rememberClients(was, clients), { cursor: 'gpt', gemini: 'gemini' })
  const same = { cursor: 'gpt', gemini: 'gemini' }
  assert.equal(C.rememberClients(same, clients), same)
})

// ---- 集合 / 解散碰上已經在場的 ----

test("集合：這個角色已經有一隻幹活的站著 → 不另叫，歸她，並在 answered 裡（頁面讓她答到）", () => {
  const running = new Set(['claude@claude-desktop'])
  const a = run({ ...openBase, running, clients: [] })
  assert.deepEqual(keys(a), ['claude@claude-desktop'])
  assert.deepEqual(a.answered, [])
  const b = run({ ...openBase, t: 1000, running, clients: [], gathered: ['claude'], prev: a.state })
  assert.deepEqual(keys(b), ['claude@claude-desktop'])
  assert.equal(b.pets[0].via, 'gather')
  assert.deepEqual(b.answered, ['claude@claude-desktop'])
  const c = run({ ...openBase, t: 2000, running, clients: [], gathered: ['claude'], prev: b.state })
  assert.deepEqual(c.answered, [])
})

test("rest:'open'：解散時程序還開著的那隻不走（轉回幹活那隻），別的照常走", () => {
  const running = new Set(['claude@claude-desktop'])
  const a = run({ ...openBase, running, clients: [] })
  const b = run({ ...openBase, t: 1000, running, clients: [], gathered: ['claude', 'gemini'], prev: a.state })
  assert.deepEqual(keys(b).sort(), ['claude@claude-desktop', 'gemini@gather'])
  const c = run({ ...openBase, t: 2000, running, clients: [], gathered: [], prev: b.state })
  assert.deepEqual(keys(c), ['claude@claude-desktop'])
  assert.equal(c.pets[0].via, 'work')
  assert.deepEqual(c.leaving, ['gemini@gather'])
  const d = run({ ...openBase, t: 3000, running, clients: [], gathered: [], prev: c.state })
  assert.deepEqual(d.leaving, [])
})

test("rest:'open'：集合來的那隻，她的程序後來開了（沒幹活）→ 收編，不另冒一隻；解散也不走", () => {
  const a = run({ ...openBase, running: new Set(), clients: [], gathered: ['claude'] })
  assert.deepEqual(keys(a), ['claude@gather'])
  const running = new Set(['claude@claude-desktop'])
  const b = run({ ...openBase, t: 1000, running, clients: [], gathered: ['claude'], prev: a.state })
  assert.deepEqual(keys(b), ['claude@claude-desktop'])
  const c = run({ ...openBase, t: 2000, running, clients: [], gathered: [], prev: b.state })
  assert.deepEqual(keys(c), ['claude@claude-desktop'])
  assert.deepEqual(c.leaving, [])
})

// ---- swapMain：主桌寵換成在場那隻的角色 → 對調 ----

test("swapMain：集合來的 GPT 在場，主桌寵 Claude 換成 GPT → 那隻就地換成集合來的 Claude（id 不變），名單 gpt 換成 claude", () => {
  const state = { pets: [{ id: 'gpt@gather', key: 'gpt@codex', character: 'gpt', client: 'codex', via: 'gather', quota: true }] }
  const r = C.swapMain(state, { from: 'claude', to: 'gpt', fromClaim: 'claude@claude-desktop', gathered: ['gpt', 'gemini'] })
  assert.deepEqual(r.state.pets, [{ id: 'gpt@gather', key: 'claude@gather', character: 'claude', client: null, via: 'gather', quota: false }])
  assert.deepEqual(r.gathered, ['gemini', 'claude'])
  // 接著 decide：主桌寵是 GPT，Claude 桌面開著 → 收編，不另冒一隻、也不走
  const d = run({ ...openBase, mainCharacter: 'gpt', claimKey: 'gpt@codex', running: new Set(['claude@claude-desktop', 'gpt@codex']), clients: [], gathered: r.gathered, prev: r.state })
  assert.deepEqual(keys(d).filter(k => k.startsWith('claude')), ['claude@claude-desktop'])
  assert.equal(d.pets.find(p => p.character === 'claude').id, 'gpt@gather')
  assert.deepEqual(d.leaving, [])
})

test("swapMain：幹活冒出來的 GPT，主桌寵原來佔著 claude@claude-desktop → 換成幹活的 Claude 那隻，名單不變", () => {
  const state = { pets: [{ id: 'gpt@codex', key: 'gpt@codex', character: 'gpt', client: 'codex', via: 'work', quota: true }] }
  const r = C.swapMain(state, { from: 'claude', to: 'gpt', fromClaim: 'claude@claude-desktop', gathered: [] })
  assert.deepEqual(r.state.pets[0], { id: 'gpt@codex', key: 'claude@claude-desktop', character: 'claude', client: 'claude-desktop', via: 'work', quota: false })
  assert.deepEqual(r.gathered, [])
  // 主桌寵沒佔著客戶端（她的角色沒有最近的會話）：不對調。主桌寵接著佔走這個客戶端，幹活那隻走，舊角色不留下來
  const r2 = C.swapMain(state, { from: 'claude', to: 'gpt', fromClaim: null, gathered: [] })
  assert.equal(r2.state, state)
  assert.deepEqual(r2.gathered, [])
})

test("swapMain：沒有 to 的那隻、或者 from 已經站著 → 不對調", () => {
  const state = { pets: [{ id: 'g', key: 'gemini@gather', character: 'gemini', client: null, via: 'gather' }] }
  assert.equal(C.swapMain(state, { from: 'claude', to: 'gpt', gathered: ['gemini'] }).state, state)
  const both = { pets: [{ id: 'a', key: 'gpt@gather', character: 'gpt', via: 'gather' }, { id: 'b', key: 'claude@claude-cli', character: 'claude', client: 'claude-cli', via: 'work' }] }
  assert.equal(C.swapMain(both, { from: 'claude', to: 'gpt', gathered: ['gpt'] }).state, both)
})

// ---- rest:'open' + 舊鉤子（會話沒寫 client，key 是 角色@角色）----
// 用戶沒在「接入 AI」裡點「更新」時，Codex、Claude 桌面寫的會話還是舊格式。程序開著補的那隻不能另算一隻

test("rest:'open' 舊鉤子：Codex 開著、舊會話 gpt@gpt 也在 → 只有一隻 GPT（就是 gpt@gpt），不另補 gpt@codex", () => {
  const base = { ...openBase, mainCharacter: 'grok', claimKey: null, characterOf: { codex: 'gpt' } }
  const running = new Set(['gpt@codex', 'claude@codex', 'grok@codex'])
  const a = run({ ...base, running, clients: cl(0, sess('gpt', undefined, 'proud', 30, 0, 'Stop')) })
  assert.deepEqual(keys(a), ['gpt@gpt'])
  // 舊會話 10 分鐘沒動靜被鉤子清掉了：程序還開著，她還在（還是 gpt@gpt，不換成另一隻）
  const b = run({ ...base, t: 900_000, running, clients: [], prev: a.state })
  assert.deepEqual(keys(b), ['gpt@gpt'])
  assert.deepEqual(b.leaving, [])
  // 點了「更新」：新鉤子寫的會話帶 client → 按客戶端分，舊的那隻換成 gpt@codex
  const c = run({ ...base, t: 1_000_000, running, clients: cl(1_000_000, sess('gpt', 'codex', 'thinking', 1, 1_000_000)), prev: b.state })
  assert.deepEqual(keys(c), ['gpt@codex'])
})

test("rest:'open' 舊鉤子：主桌寵 Claude 佔著舊會話 claude@claude，Claude 桌面開著 → 不另冒一隻「桌面」的 Claude", () => {
  const base = { ...openBase, mainCharacter: 'claude', claimKey: 'claude@claude', characterOf: { 'claude-desktop': 'claude' } }
  const a = run({ ...base, running: new Set(['claude@claude-desktop']), clients: cl(0, sess('claude', undefined, 'running', 2, 0)) })
  assert.deepEqual(keys(a), [])
})

// DeskPet-Lite 連線頁：playerFor 決定這個客戶端由誰出來演（代班的秘書站在客戶端的位置，key 不變）
test('playerFor：換成代班的秘書站在客戶端位置；回 null 不叫', () => {
  const clients = cl(0, desktopBusy(0), codexBusy(0))
  const sub = run({ clients, playerFor: c => c.character === 'gpt' ? 'kimi' : c.character })
  assert.deepEqual(sub.pets.map(p => [p.key, p.character]), [['gpt@codex', 'kimi']])
  const none = run({ clients, playerFor: () => null })
  assert.deepEqual(none.pets, [])
  const kept = run({ clients, prev: sub.state, playerFor: () => null })
  assert.deepEqual(kept.pets.map(p => [p.key, p.character]), [['gpt@codex', 'kimi']], '已經站著的照舊按客戶端留著')
})
