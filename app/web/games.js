// 小遊戲（DeskPet-Lite）：規則、賠率照 DeskPet HD 的 games.py。
// 猜拳、猜糖果、比大小：贏家抽水 5%。骰寶、高低牌、賽跑：賠率本身就含莊家優勢，不另外抽水。
// 每局先下注：基本注 BB＝目前顯卡 10 秒的產出；一局最多 100 BB，也不能超過全部資產；資產不到 1 BB 不能開局。
// 選項浮在她頭上的「遊戲卡」（#gameCard；點法和新聞卡一樣：外殼把點擊座標交給 handleClick → gameClickAt）。
// 錢一律外殼算（Games.cs）：這裡只回報輸贏 {game:'settle', delta, round}，外殼回 gameWallet(資產, BB)。
// 賽跑：外殼找場上的桌寵、移動視窗（Games.cs 的 RaceTrack），這裡只管下注、押誰、結算。
// 不碰好感度、小本子（玩了幾局只記在錢包的統計裡）。
const GAME_NAMES = { rps: '猜拳', candy: '猜糖果', dice: '比大小', sicbo: '骰寶', hilo: '高低牌', race: '寵物賽跑' }
const GAME_RAKE = 0.05, HILO_EDGE = 0.95, RACE_EDGE = 0.95
const HANDS = { rock: ['✊', '石頭'], scissors: ['✌️', '剪刀'], paper: ['✋', '布'] }
const BEATS = { rock: 'scissors', scissors: 'paper', paper: 'rock' }
const roll6 = () => 1 + Math.floor(Math.random() * 6)
const die = (v, t = '') => ({ e: String(v), t, card: true })   // 骰子：白底方塊寫點數（⚀⚁ 這種符號在微軟正黑體裡太小）
const RANKS = 'A 2 3 4 5 6 7 8 9 10 J Q K'.split(' ')
const SUITS = ['♠', '♥', '♦', '♣']
const GAME_LINES = {
  win: ['我贏了！', '嘿嘿，我贏了～', '耶！'],
  lose: ['嗚……你贏了', '可惡，再來！', '你好厲害……'],
  draw: ['平手！', '一樣耶～'],
}
let game = null

function gameOn() { return !!game }
function gameFmt(n) {   // 和 Economy.Fmt 一樣：萬、億、兆…
  const units = [[1e20, '垓'], [1e16, '京'], [1e12, '兆'], [1e8, '億'], [1e4, '萬']]
  for (const [v, u] of units) if (Math.abs(n) >= v) { const x = n / v; return (x < 10 ? x.toFixed(2) : x < 100 ? x.toFixed(1) : x.toFixed(0)) + u }
  return Math.abs(n) >= 100 ? Math.round(n).toLocaleString('en-US') : String(Math.round(n * 10) / 10)
}
function gameMe() { return char()?.name || '我' }
// 換表情（只換臉）：show 會順便說那個表情的臺詞，玩的時候氣泡藏著，結束後會露出不相干的話，所以清掉
function gameFace(p) { show(p, true); say('') }

// ---------------- 遊戲卡 ----------------
function gameRender() {
  const g = game, c = $('gameCard')
  if (!g || !c) return
  c.textContent = ''
  if (g.kind !== 'race' || !g.racing) {   // 右上角的 ✕：隨時不玩（賽跑跑的時候不給，只能跳過）
    const x = document.createElement('button'); x.className = 'x'; x.dataset.g = '__close'; x.textContent = '✕'; c.appendChild(x)
  }
  if (g.big?.length) {
    const row = document.createElement('div'); row.className = 'big'
    for (const it of g.big) {
      const s = document.createElement('span'); if (it.card) s.className = 'card'
      const e = document.createElement('b'); e.textContent = it.e
      const t = document.createElement('small'); t.textContent = it.t || ''
      s.append(e, t); row.appendChild(s)
    }
    c.appendChild(row)
  }
  const t = document.createElement('div'); t.className = 'txt'; t.textContent = g.text || ''; c.appendChild(t)
  if (g.opts?.length) {
    const n = g.opts.length, row = document.createElement('div')
    row.className = 'btns' + (n === 4 || n === 5 ? ' two' : n === 6 ? ' three' : '')   // 4、5 個排兩欄，6 個排三欄
    for (const o of g.opts) {
      const b = document.createElement('button'); b.dataset.g = o.k; if (o.main) b.className = 'go'
      b.textContent = (o.e ? o.e + ' ' : '') + o.t; row.appendChild(b)
    }
    c.appendChild(row)
  }
  c.classList.remove('hidden')
  document.body.classList.add('gaming')
  placeGameCard()
}
// 卡片縮進看得到的範圍（螢幕 ∩ 窗口，外殼 setVisibleArea 給的；和氣泡的 placeBubble 一樣）：她站在螢幕邊上時不會被切掉
function placeGameCard() {
  const c = $('gameCard')
  if (!c || c.classList.contains('hidden')) return
  c.style.translate = ''
  if (!visArea) { c.style.maxWidth = ''; return }
  const cw = canvasW || innerWidth, ch = canvasH || innerHeight
  const area = { l: Math.max(0, visArea.l), t: Math.max(0, visArea.t), r: Math.min(cw, visArea.r), b: Math.min(ch, visArea.b) }
  c.style.maxWidth = `min(calc(236px * var(--k)), ${Math.max(120, area.r - area.l - 6).toFixed(1)}px)`
  const r = toCanvas(c.getBoundingClientRect())
  let dx = 0, dy = 0
  if (r.left + r.width > area.r - 2) dx = area.r - 2 - (r.left + r.width)
  if (r.left + dx < area.l + 2) dx = area.l + 2 - r.left
  if (r.top < area.t + 2) dy = area.t + 2 - r.top
  if (dx || dy) c.style.translate = `${dx.toFixed(1)}px ${dy.toFixed(1)}px`
}
// 問一個問題（timeout 毫秒沒選＝不理她，結束；0＝一直等）
function gameAsk(text, opts, onPick, timeout = 20000) {
  const g = game
  if (!g) return
  Object.assign(g, { text, opts, onPick })
  clearTimeout(g.timer)
  if (timeout) g.timer = setTimeout(() => { if (game === g) gameCancel(true) }, timeout)
  gameRender()
}
// 只顯示文字（揭曉中，沒有選項）
function gameInfo(text) {
  const g = game
  if (!g) return
  Object.assign(g, { text, opts: null, onPick: null })
  clearTimeout(g.timer)
  gameRender()
}
function gameShow(big) { if (game) { game.big = big; gameRender() } }
function gameLater(ms, fn) { const g = game; setTimeout(() => { if (game === g) fn() }, ms) }
// 點擊（外殼交來畫布座標）：點在卡片上回 true（按鈕照按鈕辦，空白處什麼都不做）
function gameClickAt(x, y) {
  const card = $('gameCard')
  if (!game || !card || card.classList.contains('hidden')) return false
  const r = toCanvas(card.getBoundingClientRect())
  if (!(x >= r.left && x <= r.left + r.width && y >= r.top && y <= r.top + r.height)) return false
  const k = document.elementFromPoint(x * fit + fitX, y * fit + fitY)?.closest('[data-g]')?.dataset.g
  if (k) gameClick(k)
  return true
}
function gameClick(k) {
  const g = game
  if (!g) return
  lastActive = Date.now()
  if (k === '__close') { gameEnd(); return }
  const f = g.onPick
  if (!f) return
  g.onPick = null
  clearTimeout(g.timer)
  f(k)
}

// ---------------- 流程 ----------------
// 外殼調（右鍵「玩 ▸ 小遊戲」）：bal＝資產，bb＝基本注，maxBB＝一局最多幾 BB，runners＝賽跑的選手（角色 id，她自己排最後）
function gameStart(kind, bal, bb, maxBB, runners) {
  if (!GAME_NAMES[kind]) return
  if (game) gameEnd(true)
  if (pose === 'sleeping') gameFace('yawn')
  game = { kind, bal, bb, maxBB, bet: 0, net: 0, score: [0, 0], rounds: 0, runners: runners || [], big: null }
  toShell({ game: 'on' })
  lastActive = Date.now()
  say('')
  gameRound()
}
// 外殼回：資產和 BB（每次結算之後）
function gameWallet(bal, bb) { if (game) { game.bal = bal; game.bb = bb } }
function gameRound() {
  const g = game
  if (g.kind === 'race' && g.runners.length < 2) {
    gameInfo('人不夠，跑不起來……\n沒有其他角色可以請來一起跑')
    gameLater(4000, () => gameEnd(true))
    return
  }
  gameBet(GAME_PLAY[g.kind])
}
function gameNoMoney() {
  const g = game
  gameShow(null)
  gameInfo(`資產不到 1 BB 不能玩喔～\n（有 ${gameFmt(g.bal)}，BB 是 ${gameFmt(g.bb)}）\n先去掛機賺一點再來！`)
  gameLater(5000, () => gameEnd(true))
}
function gameBet(then) {
  const g = game
  if (g.bal < g.bb) { gameNoMoney(); return }
  const cap = Math.min(g.bal, g.bb * g.maxBB)
  g.bet = Math.max(g.bb, Math.min(cap, g.bet || g.bb))
  g.big = null
  const opts = [{ k: 'go', e: '💠', t: `下注 ${gameFmt(g.bet)}`, main: true }]
  if (g.bet < cap) opts.push({ k: 'up', e: '➕', t: '加 1 BB' }, { k: 'x2', e: '⏫', t: '翻倍' }, { k: 'max', e: '💰', t: cap >= g.bal ? '全下' : '押上限' })
  if (g.bet > g.bb) opts.push({ k: 'min', e: '↩️', t: '回 1 BB' })
  gameAsk(`${GAME_NAMES[g.kind]}・這局押多少？\n💠 資產 ${gameFmt(g.bal)}・1 BB＝${gameFmt(g.bb)}`, opts, k => {
    if (k === 'go') { then(); return }
    if (k === 'up') g.bet = Math.min(cap, g.bet + g.bb)
    else if (k === 'x2') g.bet = Math.min(cap, g.bet * 2)
    else if (k === 'max') g.bet = cap
    else if (k === 'min') g.bet = g.bb
    gameBet(then)
  })
}
// 錢：delta 正＝你拿到、負＝你付出；round＝這局結束了（記一局）
function gamePay(delta, round = true) {
  const g = game
  if (delta < 0) delta = -Math.min(-delta, g.bal)
  g.bal = Math.max(0, g.bal + delta); g.net += delta
  toShell({ game: 'settle', delta, round })
}
// 有抽水的遊戲：一選完就結算（不等動畫），回傳要顯示的輸贏文字。outcome 是她的角度
function gameSettle(outcome) {
  const g = game, b = g.bet
  if (outcome === 'lose') { const w = b * (1 - GAME_RAKE); gamePay(w); return `\n💠 你贏了 +${gameFmt(w)}（抽水 ${gameFmt(b * GAME_RAKE)}）` }
  if (outcome === 'win') { const paid = Math.min(b, g.bal); gamePay(-paid); return `\n💠 −${gameFmt(paid)}（剩 ${gameFmt(g.bal)}）` }
  gamePay(0)
  return '\n💠 平手，籌碼退回'
}
// 賠率自帶莊家優勢的遊戲：照「拿回多少」結算（ret＝0 就是輸光）。回傳 [她的角度的結果, 文字]
function gamePayout(ret) {
  const g = game, net = ret - g.bet
  if (net > 1e-9) { gamePay(net); return ['lose', `\n💠 你贏了 +${gameFmt(net)}`] }
  if (net < -1e-9) { const paid = Math.min(-net, g.bal); gamePay(-paid); return ['win', `\n💠 −${gameFmt(paid)}（剩 ${gameFmt(g.bal)}）`] }
  gamePay(0)
  return ['draw', '\n💠 平手，籌碼退回']
}
// 揭曉之後的反應（outcome 是她的角度）
function gameReact(outcome, text) {
  const g = game
  g.rounds++
  if (outcome === 'win') { g.score[1]++; gameFace('happy'); hop() }
  else if (outcome === 'lose') { g.score[0]++; gameFace('annoyed') }
  else gameFace('surprised')
  gameInfo(`${text}\n${pick(GAME_LINES[outcome])}`)
  gameLater(2600, gameAgain)
}
function gameAgain() {
  const g = game
  if (g.bal < g.bb) { gameNoMoney(); return }
  gameAsk(`你 ${g.score[0]} : ${g.score[1]} 我\n再一局？`, [{ k: 'again', e: '🔁', t: '再一局', main: true }, { k: 'stop', e: '👋', t: '不玩了' }],
    k => k === 'again' ? gameRound() : gameEnd())
}
function gameCancel(timeout) {
  gameEnd(true)
  say(timeout ? '你不理我了啦……' : '不玩了嗎……')
}
function gameEnd(quiet) {
  const g = game
  if (!g) return
  if (g.kind === 'hilo' && g.pot > 0) gamePay(g.pot)   // 高低牌中途不玩：彩金照樣給你
  if (g.kind === 'race') toShell({ game: 'raceEnd' })   // 選手放回原位
  clearTimeout(g.timer)
  game = null
  $('gameCard')?.classList.add('hidden')
  document.body.classList.remove('gaming')
  toShell({ game: 'off' })
  if (quiet || !g.rounds) return
  const money = !g.net ? '' : g.net > 0 ? `\n這場你贏了 ${gameFmt(g.net)} token` : `\n這場你輸了 ${gameFmt(-g.net)} token`
  if (g.kind === 'race') { say(`賽跑結束！押中 ${g.score[0]} 次、沒中 ${g.score[1]} 次${money}`); return }
  const [a, b] = g.score
  say(`${GAME_NAMES[g.kind]}結束！你 ${a} : ${b} 我\n${a > b ? '你好強！' : b > a ? '嘿嘿，我贏了～' : '平分秋色！'}${money}`)
}

// ---------------- 各個遊戲 ----------------
function gameRps() {
  const g = game
  gameAsk(g.rounds ? '再來！出什麼？' : '猜拳！你要出什麼？', Object.entries(HANDS).map(([k, [e, t]]) => ({ k, e, t })), mine => {
    const hers = pick(Object.keys(HANDS))
    const outcome = mine === hers ? 'draw' : BEATS[hers] === mine ? 'win' : 'lose'
    const money = gameSettle(outcome)
    gameInfo('剪刀……')
    gameLater(550, () => gameInfo('石頭……'))
    gameLater(1100, () => {
      gameInfo('布！')
      gameShow([{ e: HANDS[mine][0], t: '你' }, { e: HANDS[hers][0], t: gameMe() }])
      gameLater(700, () => gameReact(outcome, `你出${HANDS[mine][1]}，我出${HANDS[hers][1]}${money}`))
    })
  })
}
function gameCandy() {
  gameFace('thinking')
  gameAsk('糖果藏好了～\n在哪隻手呢？', [{ k: 'left', e: '👈', t: '左手' }, { k: 'right', e: '👉', t: '右手' }], hand => {
    const real = Math.random() < 0.5 ? 'left' : 'right'
    const money = gameSettle(hand === real ? 'lose' : 'win')
    const candy = { e: '🍬', t: '在這裡！' }, empty = { e: '✋', t: '' }
    gameShow(real === 'left' ? [candy, empty] : [empty, candy])
    const side = real === 'left' ? '左' : '右'
    gameInfo('')
    gameLater(500, () => hand === real ? gameReact('lose', `被你猜中了！在${side}手${money}`) : gameReact('win', `嘿嘿～在${side}手啦${money}`))
  })
}
// 骰子轉一轉再停下來：game.big[i] 換成點數
function gameSpin(i, label, value, steps, then, n = 0) {
  const g = game
  if (!g?.big?.[i]) return
  if (n < steps) {
    g.big[i] = die(roll6(), label); gameRender()
    gameLater(70 + n * 8, () => gameSpin(i, label, value, steps, then, n + 1))
  } else { g.big[i] = die(value, `${label} ${value} 點`); gameRender(); then() }
}
function gameDice() {
  const g = game
  gameAsk(g.rounds ? '換你擲囉～' : '來比大小！你先擲～', [{ k: 'roll', e: '🎲', t: '擲骰子', main: true }], () => {
    const you = roll6(), her = roll6()
    const outcome = you === her ? 'draw' : her > you ? 'win' : 'lose'
    const money = gameSettle(outcome)
    gameInfo('骨碌骨碌……')
    gameShow([die('?', '你')])
    gameSpin(0, '你', you, 10, () => gameLater(500, () => {
      gameInfo('換我！')
      gameFace('thinking')
      game.big.push(die('?', gameMe())); gameRender()
      gameSpin(1, gameMe(), her, 14, () => gameLater(400, () => gameReact(outcome, `你 ${you} 點，我 ${her} 點${money}`)))
    }))
  })
}
// 骰寶：三顆骰子。大／小（豹子通殺）賠 1 倍、押點數出現幾顆賠幾倍、任意豹子賠 30 倍
const SICBO_BETS = { big: '大', small: '小', triple: '豹子' }
function sicboReturns(kind, dice) {   // 押 1 拿回幾倍（含本金）
  const s = dice[0] + dice[1] + dice[2], triple = dice[0] === dice[1] && dice[1] === dice[2]
  if (kind === 'big') return s >= 11 && !triple ? 2 : 0
  if (kind === 'small') return s <= 10 && !triple ? 2 : 0
  if (kind === 'triple') return triple ? 31 : 0
  const n = dice.filter(d => d === kind).length
  return n ? 1 + n : 0
}
function gameSicbo() {
  gameAsk('骰寶！押什麼？\n11～17 大、4～10 小（豹子大小都輸）',
    [{ k: 'big', e: '🔺', t: '大 ×2' }, { k: 'small', e: '🔻', t: '小 ×2' }, { k: 'num', e: '🎯', t: '押點數' }, { k: 'triple', e: '🐆', t: '豹子 ×31' }], k => {
      if (k === 'num') {
        gameAsk('押哪個點數？\n出現 1 顆 ×2、2 顆 ×3、3 顆 ×4', [1, 2, 3, 4, 5, 6].map(i => ({ k: String(i), e: '🎲', t: `${i} 點` })), n => sicboShake(Number(n)))
        return
      }
      sicboShake(k)
    })
}
function sicboShake(kind) {
  const g = game
  const dice = [roll6(), roll6(), roll6()]
  const [outcome, money] = gamePayout(g.bet * sicboReturns(kind, dice))
  const what = SICBO_BETS[kind] || `${kind} 點`
  gameInfo(`你押「${what}」！\n搖～搖～搖～`)
  gameFace('thinking')
  gameShow([die('?'), die('?', '骰寶'), die('?')])
  const spin = (i = 0) => {
    if (!game?.big) return
    if (i < 16) { game.big = [die(roll6()), die(roll6(), '骰寶'), die(roll6())]; gameRender(); gameLater(70 + i * 9, () => spin(i + 1)); return }
    const s = dice[0] + dice[1] + dice[2]
    const tag = dice[0] === dice[1] && dice[1] === dice[2] ? '豹子！' : s >= 11 ? '大' : '小'
    game.big = [die(dice[0]), die(dice[1], `${s} 點 ${tag}`), die(dice[2])]; gameRender()
    gameLater(700, () => gameReact(outcome, `${dice.join(' ')}，共 ${s} 點，${tag}\n你押「${what}」${money}`))
  }
  gameLater(600, spin)
}
// 高低牌：猜下一張比這張大還是小。猜對彩金乘上賠率，可以一直猜，也可以隨時收手；猜錯就沒了
function hiloReturn(k) { return k ? HILO_EDGE * 12 / k : 0 }   // 下一張有 k 種點數會贏（一樣大算平手、彩金不變）
function hiloDraw() { const r = 1 + Math.floor(Math.random() * 13); return [r, pick(SUITS) + RANKS[r - 1]] }
function gameHilo() {
  const g = game
  g.bet = Math.min(g.bet, g.bal)
  gamePay(-g.bet, false)   // 先收下注，收手時再把彩金還你
  g.pot = g.bet; g.steps = 0
  hiloDeal(null, hiloDraw())
}
function hiloDeal(head, card) {
  const g = game
  g.card = card
  gameShow([{ e: card[1], t: '這張', card: true }])
  const r = card[0], opts = []
  for (const [k, e, name, n] of [['hi', '⬆', '比它大', 13 - r], ['lo', '⬇', '比它小', r - 1]]) {
    const m = hiloReturn(n)
    if (m >= 1.1) opts.push({ k, e, t: `${name} ×${m.toFixed(2)}` })   // 幾乎穩贏的那邊賠率不到 1.1，不開放
  }
  opts.push({ k: 'swap', e: '🔄', t: '換一張' })
  if (g.steps) opts.push({ k: 'cash', e: '💰', t: `收手 ${gameFmt(g.pot)}`, main: true })
  gameAsk(`${head ? head + '\n' : ''}下一張比它大還是小？\n彩金 ${gameFmt(g.pot)}・一樣大算平手`, opts, hiloGuess)
}
function hiloGuess(k) {
  const g = game
  if (k === 'swap') { hiloDeal('換一張～', hiloDraw()); return }
  if (k === 'cash') { hiloCash(); return }
  const r = g.card[0]
  const m = hiloReturn(k === 'hi' ? 13 - r : r - 1)
  const nxt = hiloDraw()
  gameInfo('下一張是……')
  gameLater(800, () => { game.big = [{ e: g.card[1], t: '這張', card: true }, { e: nxt[1], t: '下一張', card: true }]; gameRender() })
  if (nxt[0] === r) { gameLater(2000, () => hiloDeal(`${nxt[1]}，一樣大！平手，彩金留著`, nxt)); return }
  if ((nxt[0] > r) === (k === 'hi')) {
    g.pot *= m; g.steps++
    gameLater(2000, () => hiloDeal(`${nxt[1]}，猜對了！彩金變成 ${gameFmt(g.pot)}`, nxt))
    return
  }
  const lost = g.bet
  g.pot = 0
  toShell({ game: 'settle', delta: 0, round: true })
  gameLater(1800, () => gameReact('win', `${nxt[1]}……猜錯了\n💠 −${gameFmt(lost)}（剩 ${gameFmt(g.bal)}）`))
}
function hiloCash() {
  const g = game, pot = g.pot
  g.pot = 0
  gamePay(pot)
  const gain = pot - g.bet
  gameReact(gain > 0 ? 'lose' : 'draw', `收手！拿回 ${gameFmt(pot)}\n💠 這局 ${gain >= 0 ? '+' : '−'}${gameFmt(Math.abs(gain))}`)
}
// 寵物賽跑：押誰第一（賠率＝參賽數 × 0.95，每隻贏的機率一樣）。外殼把選手排到螢幕左邊往右跑
function raceNames() { return game.runners.map(id => manifest?.characters?.[id]?.name || id) }
function gameRace() {
  const g = game, names = raceNames(), m = g.runners.length * RACE_EDGE
  gameAsk(`選手：${names.join('、')}\n押誰第一？（押中 ×${m.toFixed(2)}）`, g.runners.map((id, i) => ({ k: String(i), e: '🏃', t: names[i] })), k => {
    g.pick = Number(k); g.racing = true
    gameInfo(`你押 ${names[g.pick]}！\n各就各位……`)   // 跳過在終點那裡（外殼的小按鈕，RaceSkip.cs）
    toShell({ game: 'race' })
  })
}
// 外殼回：跑的狀態（預備、開跑）
// 開跑後頭上不放卡片（使用者 2026-12-08），可以講話；跑完 raceResult 的 gameInfo 會再把卡片拿出來
function raceStatus(text) {
  const g = game
  if (g?.kind !== 'race' || !g.racing) return
  if (text !== '開跑！') { g.text = text; gameRender(); return }
  $('gameCard')?.classList.add('hidden')
  document.body.classList.remove('gaming')
  say(text)
  setTimeout(() => { if ($('bubble').textContent === text) say('') }, 1500)
}
// 外殼回：誰第一（-1＝跑不成，例如選手不見了）
function raceResult(win) {
  const g = game
  if (!g || g.kind !== 'race' || !g.racing) return
  g.racing = false
  const names = raceNames()
  if (win < 0) { gameInfo('比賽中斷了……\n籌碼退回'); gameLater(2600, gameEnd); return }
  const n = g.runners.length
  const [outcome, money] = gamePayout(win === g.pick ? g.bet * n * RACE_EDGE : 0)
  g.rounds++
  if (outcome === 'lose') { g.score[0]++; gameFace('happy'); hop() } else g.score[1]++
  gameInfo(`🏁 ${names[win]} 第一名！\n${win === g.pick ? '你押中了！' : `你押的 ${names[g.pick]} 沒跑贏～`}${money}`)
  gameLater(3000, () => {
    if (game.bal < game.bb) { gameNoMoney(); return }
    gameAsk(`押中 ${game.score[0]} 次、沒中 ${game.score[1]} 次\n再跑一場？`, [{ k: 'again', e: '🔁', t: '再跑一場', main: true }, { k: 'stop', e: '👋', t: '不玩了' }],
      k => k === 'again' ? gameRound() : gameEnd())
  })
}
const GAME_PLAY = { rps: gameRps, candy: gameCandy, dice: gameDice, sicbo: gameSicbo, hilo: gameHilo, race: gameRace }

// 賽跑的選手（每一隻的頁面）：外殼排隊、開跑、到終點時調
// racing：排好跑道到她跑到終點，點她、摸她都不理（使用者 2026-12-08：賽跑不受別的事打斷）
let racing = false
function raceCue(what) {
  const l = $('lean')
  if (what === 'line') { wandering = 'race'; racing = true; l.classList.remove('walking', 'crouch'); wanderDir(1) }
  else if (what === 'run') { wandering = 'race'; racing = true; wanderDir(1); l.classList.add('walking') }
  else if (what === 'stop') { racing = false; l.classList.remove('walking') }
  else if (what === 'done') { racing = false; l.classList.remove('walking'); if (wandering === 'race') wandering = null }
}
function raceSay(line) { say(line) }

// 成就（外殼 Economy.cs / Wallet.cs 判、獎勵已經入帳）：主桌寵說一句恭喜。正在玩小遊戲就等玩完再說
function achievementUnlocked(text, tries = 0) {
  if (gameOn() && tries < 60) { setTimeout(() => achievementUnlocked(text, tries + 1), 5000); return }
  if (role !== 'main') return
  show('happy', true)
  say(text)
  hop()
}
