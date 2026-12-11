// 和她聊天（DeskPet-Lite，2026-12-12）：角色的 dialogue.json 寫了 chat 這一節，她閒著時偶爾（和彩蛋一樣的機率）
// 主動找你聊天：先說一句開場，給你幾個隨機的話題選；選了她就回答（有配音就用配音），有的話題還能往下選。
// 卡片、點擊、聊天時不亂走，全部沿用小遊戲的那一套（games.js 的 #gameCard、gameAsk、gameEnd；kind 是 'chat'）。
// 不碰好感度、小本子。
//
// dialogue.json 的格式（一句台詞和 lines 一樣：字串，或 { text, voice, pose, hours }）：
//   "chat": {
//     "open":   [台詞……],            開場（隨機一句，hours 照樣算）
//     "show":   3,                     每次給幾個話題（從 topics 裡隨機挑）
//     "topics": [話題……],
//     "nodes":  { "id": 節點, … }      劇本：一句一句往下接，中間可以讓你選
//   }
//   話題：{ "label": "按鈕上的字", "reply": [台詞……]（隨機一句）, "more": [話題……]（說完再讓你選）, "show": 4, "go": "節點 id" }
//   節點：{ "text", "voice", "pose", "then": "下一個節點 id", "choices": [{ "label", "go" }] }（choices 和 then 都沒有＝聊完）
const CHAT_WAIT_MS = 30000   // 等你選，太久不理她就收起來（不抱怨）
let chatAt = 0               // 上一次聊天結束的時間：剛聊完不會馬上又來

function chatData(id = charId) {
  const c = manifest.characters?.[id]
  if (!c || c.egg) return null
  const raw = Dialogue.raw || {}
  for (const folder of [c.skin, id]) {
    const d = folder && raw[folder]?.chat
    if (d && Array.isArray(d.topics) && d.topics.length) return { folder, ...d }
  }
  return null
}
function chatOn() { return game?.kind === 'chat' }
function chatLineOf(list) {
  const ok = (Array.isArray(list) ? list : [list]).filter(e => e && (typeof e === 'string' || Dialogue.hourOk(e, new Date().getHours())))
  return ok.length ? pick(ok) : null
}
function chatPick(list, n) {
  const a = [...(list || [])]
  for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [a[i], a[j]] = [a[j], a[i]] }
  return a.slice(0, Math.max(1, n || 3))
}

// 能不能開始聊（閒著、沒在演別的）
function chatCanStart() {
  return !director && !!charId && !egg && !$('stage').classList.contains('swap') && !gameOn() && !tucked && !pageHidden && !wandering && farewellLine === null && !updatingNow
    && (pose === 'idle' || pose === 'tired') && !aiActivity() && !!chatData() && Date.now() - chatAt > 5 * 60000
}
function chatStart(force) {
  if (!force && !chatCanStart()) return false
  const d = chatData()
  if (!d) return false
  if (game) gameEnd(true)
  game = { kind: 'chat', d, big: null, rounds: 0 }
  toShell({ game: 'on' })
  lastActive = Date.now()
  hideNews()
  say('')
  const open = chatLineOf(d.open)
  if (open) chatSay(open, () => chatMenu(Dialogue.textOf(open), d.topics, d.show))
  else chatMenu('想聊點什麼？', d.topics, d.show)
  return true
}
// 她說一句（卡片上顯示、放配音、換立繪），說完（配音放完，沒配音就按字數等）再 then
function chatSay(line, then) {
  const g = game
  if (!chatOn()) return
  const text = Dialogue.textOf(line)
  if (!text) { then?.(); return }
  gameInfo(text)
  const e = typeof line === 'object' ? line : {}
  const p = e.pose && hasPose(e.pose) ? e.pose : 'idle'   // 說話時放下「在聽」的樣子；setPose 只換圖（show 會順便說那個表情的話）
  if (pose !== p) setPose(p, true)
  voiceStop(true)
  if (e.voice) {
    const c = char()
    if (c) { c.voice = c.voice || {}; c.voice[text] = Dialogue.voiceUrl(g.d.folder, e.voice, manifest.charactersBase) }
    playVoice(text)
  }
  const least = Math.min(5000, 1200 + [...text].length * 110)
  const t0 = Date.now()
  const wait = () => {
    if (game !== g) return
    if ((voicePlaying() && voiceLine === text) || Date.now() - t0 < least) { setTimeout(wait, 300); return }
    then?.()
  }
  setTimeout(wait, 300)
}
// 等你選（text 留在卡片上；listening 立繪表示在聽）
function chatAsk(text, opts, onPick) {
  if (!chatOn()) return
  const p = hasPose('listening') ? 'listening' : 'idle'
  if (pose !== p) setPose(p, true)
  gameAsk(text, opts, onPick, 0)
  const g = game
  clearTimeout(g.wait)
  g.wait = setTimeout(() => { if (game === g && g.onPick) chatEnd() }, CHAT_WAIT_MS)
}
function chatMenu(text, topics, n) {
  const list = chatPick(topics, n)
  chatAsk(text, list.map((t, i) => ({ k: String(i), t: t.label })), k => chatTopic(list[+k]))
}
function chatTopic(t) {
  if (!t || !chatOn()) return
  const g = game
  g.rounds++
  if (t.go) { chatNode(t.go); return }
  const r = chatLineOf(t.reply)
  const after = () => t.more?.length ? chatMenu(Dialogue.textOf(r) || '……', t.more, t.show || 4) : chatLater(chatEnd)
  if (r) chatSay(r, after); else after()
}
function chatNode(id) {
  const g = game
  const n = g?.d.nodes?.[id]
  if (!n) { chatLater(chatEnd); return }
  chatSay(n, () => {
    if (n.choices?.length) chatAsk(Dialogue.textOf(n), n.choices.map((c, i) => ({ k: String(i), t: c.label })), k => chatNode(n.choices[+k].go))
    else if (n.then) chatNode(n.then)
    else chatLater(chatEnd)
  })
}
function chatLater(fn) { const g = game; setTimeout(() => { if (game === g) fn() }, 1800) }
// 收起來：quietly＝不說話（被打斷）
function chatEnd() {
  if (!chatOn()) return
  clearTimeout(game.wait)
  chatAt = Date.now()
  gameEnd(true)
  voiceStop(true)
  if (!egg && !tucked) setPose(restPose(), true)
}
