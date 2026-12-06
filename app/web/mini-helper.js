// 迷你小幫手：陪在桌寵腳邊的一組小人（她自己的 + 好朋友送的，最多 6 個，見 crew）。
// 素材是一張橫條 characters/<角色>/mini.webp（tools/mini_sheet.py 拼的），FRAMES 是格子順序；
// 外殼把它當「姿態 mini」掃進清單，網頁從 char().poses.mini 拿地址。
// 動作全交給代碼：主桌寵換姿態時 moodOf(姿態) 決定小幫手在幹嘛；繞圈跑、換幀、上下浮動都是 CSS 動畫，
// 她幹活一干幾個小時時也不用 JS 每幀算位置。
// moodOf、crew、spotsFor 是純函數，網頁和測試（tests/mini_helper.test.js）共用；attach 只在網頁裡用。
;(function (root) {
  const FRAMES = ['idle', 'happy', 'sleep', 'run-a', 'run-b', 'run-c', 'wave', 'read', 'worried',
    'think-a', 'think-b', 'notes', 'carry-a', 'carry-b', 'carry-c', 'point', 'gift',
    'move-a', 'move-b', 'move-c']
  const CELL_W = 136, CELL_H = 148          // 和 tools/mini_sheet.py 一樣
  // 畫布（#stage 250×241）裡的尺寸：站著的小人 43 高（桌寵畫布 580×560 裡 100 高，人物 420 高）
  const K = 43 / 140
  const W = CELL_W * K, H = CELL_H * K
  const RX = 88, BASE = 13, RY = 6, LAP = 5.2   // 繞圈：半寬、離底、前後半高、一圈秒數

  // 主桌寵的姿態 → 小幫手在幹嘛。沒列出的都是 idle
  const MOOD = {}
  const put = (mood, poses) => poses.forEach(p => { MOOD[p] = mood })
  put('think', ['thinking', 'deepthink', 'reset_check'])
  put('busy', ['writing', 'running', 'searching', 'delegating', 'drawing', 'compact', 'update',
    'busy_left', 'busy_right', 'swamped_left', 'swamped_right'])
  put('read', ['reading'])
  put('asking', ['asking'])
  put('sleep', ['sleeping'])
  put('happy', ['happy', 'proud', 'reset', 'reset_bell', 'reset_hope', 'forgiven', 'friend_up', 'feast'])
  put('wave', ['greet_morning', 'greet_noon', 'greet_afternoon', 'greet_evening', 'greet_night', 'greet_dawn', 'bye', 'roll_call'])
  put('worried', ['oops', 'surprised', 'dizzy', 'annoyed', 'puffed', 'redhot', 'sulk', 'pout', 'sorry', 'reset_nope', 'caught'])
  function moodOf(pose) {
    if (typeof pose !== 'string') return 'idle'
    if (/^edge_/.test(pose)) return 'hidden'   // 縮在屏幕邊上：小幫手先藏起來
    if (/^fest_/.test(pose)) return 'happy'
    return MOOD[pose] || 'idle'
  }

  // 待機站位（畫布座標：x 離中線、y 正 = 靠前），按順序填：右、左、腳前偏右、偏左、身後兩側（往後、高一點，從前面那個頭上探出來）。
  // 第一個是她自己的，位置不隨人數變；|x| ≤ 104 才不出畫布（畫布半寬 125，小人半寬約 21）
  const SPOTS = [[88, 2], [-88, 2], [42, 11], [-42, 11], [104, -12], [-104, -12]]
  // 人少（3 個以內）擠在她右邊站成一小堆：她自己的照舊在右邊，第二個站到腳前偏右，第三個在右後方從頭上探出來。
  // 待機一起跑一圈時第二個跟在第一個後面，像排隊；幹活時照舊在圈上均勻錯開
  const FEW = [[88, 2], [48, 11], [104, -12]]
  const spotsFor = n => {
    const k = Math.max(0, Math.min(n, SPOTS.length))
    return (k <= FEW.length ? FEW : SPOTS).slice(0, k).map(([x, y]) => ({ x, y }))
  }

  // 幀序列 → background-position 的關鍵幀（配 steps(1) 用）
  const pos = name => `${(FRAMES.indexOf(name) / (FRAMES.length - 1) * 100).toFixed(4)}% 0`
  function cycle(id, names) {
    const step = 100 / names.length
    return `@keyframes ${id} {` + names.map((n, i) => `${(i * step).toFixed(2)}% { background-position: ${pos(n)} }`).join(' ') +
      ` 100% { background-position: ${pos(names[0])} } }`
  }
  const HOP = LAP / 6   // 撲跳：一圈 6 跳
  // 繞圈的前後起伏，lift = 離地多高（飛 25、遊 10）
  const lapY = (id, lift) => `@keyframes ${id} { 0% { transform: translateY(${-lift}px); animation-timing-function: ease-out }
  25% { transform: translateY(${RY - lift}px) scale(1.05); animation-timing-function: ease-in }
  50% { transform: translateY(${-lift}px); animation-timing-function: ease-out }
  75% { transform: translateY(${-RY - lift}px) scale(.9); animation-timing-function: ease-in } 100% { transform: translateY(${-lift}px) } }`
  function css() {
    const f = n => `.mini .spr.f-${n} { background-position: ${pos(n)} }`
    return `
.mini { position: absolute; left: 50%; bottom: ${BASE}px; width: 0; height: 0; z-index: 1; pointer-events: none; transition: opacity .3s; }
.mini.off { opacity: 0; }
.mini .mx, .mini .my, .mini .mh, .mini .mf { position: absolute; left: 0; bottom: 0; }
.mini .spr { position: absolute; left: ${-W / 2}px; bottom: 0; width: ${W}px; height: ${H}px; background-repeat: no-repeat;
  background-size: ${FRAMES.length * 100}% 100%; transform-origin: 50% 100%; }
${FRAMES.map(f).join('\n')}
/* 繞圈：從她右邊出發，前半圈從她前面往左跑（大一點、翻過來），後半圈繞到她身後往右跑（小一點、被她擋住）。
   錯開、從自己的位置起跑都靠行內的 animation-delay / animation-iteration-count */
.mini.lap { animation: mini-z ${LAP}s infinite; }
.mini.lap .mx { animation: mini-x ${LAP}s infinite; }
.mini.lap .my { animation: mini-y ${LAP}s infinite; }
.mini.lap .mf { animation: mini-f ${LAP}s infinite; }
/* 飛：離地高一截、一路上下起伏；遊：離地一點、起伏更大更慢；撲：一跳一跳，落地停一拍 */
.mini.lap.m-fly .my { animation-name: mini-y-fly; }
.mini.lap.m-swim .my { animation-name: mini-y-swim; }
.mini.lap.m-fly .mh { animation: mini-hover 1.3s ease-in-out infinite; }
.mini.lap.m-swim .mh { animation: mini-paddle 2.2s ease-in-out infinite; }
.mini.lap.m-pounce .mh { animation: mini-leap ${HOP.toFixed(3)}s infinite; }
@keyframes mini-z { 0%, 49.9% { z-index: 1 } 50%, 100% { z-index: -1 } }
@keyframes mini-x { 0% { transform: translateX(${RX}px); animation-timing-function: ease-in-out } 50% { transform: translateX(${-RX}px); animation-timing-function: ease-in-out } 100% { transform: translateX(${RX}px) } }
${lapY('mini-y', 0)}
${lapY('mini-y-fly', 25)}
${lapY('mini-y-swim', 10)}
@keyframes mini-f { 0%, 49.9% { transform: scaleX(-1) } 50%, 100% { transform: none } }
@keyframes mini-hover { 50% { transform: translateY(-6px) } }
@keyframes mini-paddle { 50% { transform: translateY(-8px) } }
@keyframes mini-leap { 0% { transform: none; animation-timing-function: ease-out } 35% { transform: translateY(-14px); animation-timing-function: ease-in } 70%, 100% { transform: none } }
${cycle('mini-run', ['run-a', 'run-b', 'run-c', 'run-b'])}
${cycle('mini-carry', ['carry-a', 'carry-b', 'carry-c', 'carry-b'])}
${cycle('mini-move', ['move-a', 'move-b', 'move-c', 'move-b'])}
@keyframes mini-pf { 0% { background-position: ${pos('move-a')} } 12% { background-position: ${pos('move-b')} } 70%, 100% { background-position: ${pos('move-c')} } }
.mini .spr.run { animation: mini-run .44s steps(1) infinite; }
.mini .spr.carry { animation: mini-carry .44s steps(1) infinite; }
.mini .spr.fly { animation: mini-move .36s steps(1) infinite; }
.mini .spr.swim { animation: mini-move .6s steps(1) infinite; }
.mini .spr.pounce { animation: mini-pf ${HOP.toFixed(3)}s steps(1) infinite; }
.mini .spr.bob { animation: mini-bob 2.4s ease-in-out infinite; }
.mini .spr.hop { animation: mini-hop 1.1s ease-out infinite; }
.mini .spr.breathe { animation: mini-breathe 3s ease-in-out infinite; }
.mini .spr.wave { animation: mini-rock .6s ease-in-out 3; }
.mini .spr.shake { animation: mini-shake .5s ease-in-out infinite; }
.mini .spr.call { animation: mini-call 1.6s ease-out infinite; }
.mini .spr.bow { animation: mini-bow 1.6s ease-in-out 1; }
@keyframes mini-bob { 50% { transform: translateY(-1px) } }
@keyframes mini-hop { 35% { transform: translateY(-8px) } 60%, 100% { transform: none } }
@keyframes mini-breathe { 50% { transform: scale(1.03, .97) } }
@keyframes mini-rock { 50% { transform: rotate(-6deg) } }
@keyframes mini-shake { 25% { transform: translateX(-1px) } 75% { transform: translateX(1px) } }
@keyframes mini-call { 0%, 40%, 100% { transform: none } 15% { transform: translateY(-4px) } 28% { transform: none } 34% { transform: translateY(-2px) } }
@keyframes mini-bow { 0% { transform: translateY(-16px); opacity: 0 } 25% { transform: none; opacity: 1 } 55% { transform: rotate(8deg) } 75% { transform: none } }
html.tucked .mini { visibility: hidden; }`
  }

  // 站位 → 繞圈上最近的那一點（0–1）：靠前的在前半圈（右往左），靠後的在後半圈（左往右）。
  // 待機跑一圈從這裡起跑、跑回這裡，不會先瞬移到她右邊
  function phaseOf({ x, y }) {
    const c = v => Math.max(-1, Math.min(1, v))
    return y >= 0 ? Math.acos(c(x / RX)) / Math.PI / 2 : .5 + Math.acos(c(-x / RX)) / Math.PI / 2
  }

  // stage：小幫手放進去的那層（index.html 的 #figure：鋪滿 #stage、只裝她身子，自己 isolation: isolate——後半圈的 z-index: -1 只沉到她身後，不沉到整頁後面）；
  // 返回 { setCrew([{ id, sheet, move }]), setMood(mood), setOn(on), gift(id), size() }
  // 每個成員一個 .mini（外層定位 + z 層 → .mx 左右 → .my 前後 → .mh 飛 / 遊 / 撲的起伏 → .mf 翻轉 → .spr 精靈圖）
  function attach(stage) {
    const style = document.createElement('style'); style.textContent = css(); (document.head || document.documentElement).appendChild(style)
    const members = new Map()   // id → 成員，按 crew 順序
    let order = [], mood = 'idle', on = true
    let lapEpoch = 0             // 這一輪幹活開始繞圈的時刻
    const laps = new Set()       // 待機時正在一起跑一圈的
    const onTrack = m => Math.abs(m.spot.x) <= RX   // 站位在跑道上（前四個）
    const visible = () => on && mood !== 'hidden'

    function make(c) {
      const div = cls => { const d = document.createElement('div'); d.className = cls; return d }
      const m = { id: c.id, sheet: '', move: c.move || 'run', timer: null, i: 0, spot: { x: RX, y: 0 } }
      m.el = div('mini off m-' + m.move); m.mx = div('mx'); m.my = div('my'); m.mh = div('mh'); m.mf = div('mf'); m.spr = div('spr')
      m.el.appendChild(m.mx); m.mx.appendChild(m.my); m.my.appendChild(m.mh); m.mh.appendChild(m.mf); m.mf.appendChild(m.spr)
      stage.appendChild(m.el)
      return m
    }
    // 先清空再換：同一個 class 也會從頭播（撲跳的幀要和 .mh 的跳一起重來）
    const frame = (m, name, anim) => { m.spr.className = 'spr'; void m.spr.offsetWidth; m.spr.className = 'spr' + (name ? ' f-' + name : '') + (anim ? ' ' + anim : '') }
    const runAnim = (m, busy) => m.move === 'run' ? (busy ? 'carry' : 'run') : m.move   // 飛 / 遊 / 撲的幹活時也用自己的移動幀
    function lap(m, yes, delay, count) {
      const parts = [m.el, m.mx, m.my, m.mf]
      if (yes) { m.el.classList.remove('lap'); void m.el.offsetWidth }   // 重新起跑
      m.el.classList.toggle('lap', yes)
      for (const p of parts) { p.style.animationDelay = yes ? delay + 's' : ''; p.style.animationIterationCount = yes ? count : '' }
    }
    function place(m) {   // 站到自己的位置：靠前的大一點、蓋住靠後的；身後的沉到她後面
      const { x, y } = m.spot
      m.mx.style.transform = `translateX(${x}px)`
      m.my.style.transform = `translateY(${y}px) scale(${(1 + y / 100).toFixed(3)})`
      m.el.style.zIndex = y < 0 ? '-1' : String(1 + Math.round(y / 4))
    }
    function stop(m) {
      clearTimeout(m.timer); m.timer = null; m.el.onanimationend = null
      laps.delete(m)
      m.el.classList.remove('f-gift')
    }
    function idle(m) {   // 站在自己的位置輕輕晃，隔 9–20 秒自己找點事：跑一圈 / 揮手 / 坐下看書（她自己的偶爾記筆記）
      stop(m); lap(m, false); frame(m, 'idle', 'bob')
      m.timer = setTimeout(() => {
        // 身後兩側那兩個（在跑道外）不跑：從那裡起跑和最前面那隻同一個起點，會疊在一起
        const tricks = [...(onTrack(m) ? ['lap'] : []), 'wave', 'read', ...(m.i === 0 ? ['notes'] : [])]
        let t = tricks[Math.floor(Math.random() * tricks.length)]
        if (t === 'lap' && laps.size) t = 'wave'   // 已經在跑了就改成揮手
        if (t === 'lap') {
          // 站在跑道上的一起跑：各自從自己的位置起跑、跑一圈回到原位，不會有人站在跑道上擋路
          // （分兩邊站時左右兩隻正好在兩端；人少擠在右邊時第二個跟在第一個後面跑）
          for (const o of order) {
            if (!onTrack(o) || o.el.classList.contains('f-gift')) continue
            stop(o); laps.add(o)
            const p = phaseOf(o.spot)
            lap(o, true, (-p * LAP).toFixed(3), (1 + p).toFixed(3)); frame(o, null, runAnim(o, false))
            o.el.onanimationend = e => { if (e.target === o.el) idle(o) }
            o.timer = setTimeout(() => idle(o), LAP * 1000 + 500)   // 兜底：animationend 丟了也會回來；先到的那個調 idle，idle 裡 stop 掉另一個
          }
        } else if (t === 'wave') { frame(m, 'wave', 'wave'); m.timer = setTimeout(() => idle(m), 1800) }
        else { frame(m, t, 'breathe'); m.timer = setTimeout(() => idle(m), 5000) }
      }, 9000 + Math.random() * 11000)
    }
    function think(m, n, notes) {   // 兩幀來回換（歪頭）；notes：換幾次低頭記一筆
      if (notes && n % 5 === 4) { frame(m, 'notes', 'breathe'); m.timer = setTimeout(() => think(m, n + 1, notes), 2600); return }
      frame(m, n % 2 ? 'think-b' : 'think-a', 'bob'); m.timer = setTimeout(() => think(m, n + 1, notes), 1500)
    }
    // 幹活：大家一起繞圈，在圈上均勻錯開（兩隻差半圈）。不留人站著：待機站位就在跑道上（左右兩隻正好在兩端），
    // 站著的會擋住跑過來的那隻。都按同一個起點算，中途重跑的（送完禮）也落在自己該在的位置
    function busy(m) {
      lap(m, true, (-((Date.now() - lapEpoch) / 1000 % LAP) - LAP * m.i / order.length).toFixed(3), 'infinite'); frame(m, null, runAnim(m, true))
    }
    function act(m) {   // 按現在的 mood 做事（不含錯開的等待）
      stop(m); place(m)
      if (mood === 'busy') return busy(m)
      lap(m, false)
      if (mood === 'think') return think(m, 0, true)
      if (mood === 'read') return frame(m, 'read', 'breathe')
      if (mood === 'asking') return frame(m, 'point', 'call')
      if (mood === 'sleep') return frame(m, 'sleep', 'breathe')
      if (mood === 'happy') return frame(m, 'happy', 'hop')
      if (mood === 'wave') return frame(m, 'wave', 'wave')
      if (mood === 'worried') return frame(m, 'worried', 'shake')
      idle(m)
    }
    function render() {
      const show = visible()
      if (show && mood === 'busy') lapEpoch = Date.now()
      order.forEach((m, i) => {
        stop(m); m.i = i
        m.el.classList.toggle('off', !show)
        if (!show) { lap(m, false); frame(m, 'idle'); return }
        if (mood === 'busy' || mood === 'idle') return act(m)   // 幹活、待機本來就各幹各的
        lap(m, false); place(m)
        if (i === 0) return act(m)
        m.timer = setTimeout(() => act(m), i * 250)   // 其他 mood：一個接一個換，不齊刷刷
      })
    }
    return {
      setCrew(list) {
        const next = (list || []).filter(c => c && c.id && c.sheet).slice(0, MAX_CREW)
        const same = next.length === order.length && next.every((c, i) => order[i].id === c.id)
        const keep = new Set(next.map(c => c.id))
        for (const [id, m] of members) if (!keep.has(id)) { stop(m); m.el.remove(); members.delete(id) }
        order = next.map(c => members.get(c.id) || members.set(c.id, make(c)).get(c.id))
        const spots = spotsFor(order.length)
        next.forEach((c, i) => {   // 換衣服只換圖，不重建、不打斷動畫
          const m = order[i]
          if (m.sheet !== c.sheet) { m.sheet = c.sheet; m.spr.style.backgroundImage = `url("${c.sheet.replace(/"/g, '%22')}")` }
          m.spot = spots[i]
        })
        if (!same) render()
      },
      setMood(m) { if (m === mood) return; mood = m; render() },
      setOn(v) { if (!!v === on) return; on = !!v; render() },
      gift(id) {   // 剛收到時演一次：從上面落下來、捧著禮物鞠個躬，3.2 秒後回到現在的 mood
        const m = members.get(id)
        if (!m || !visible()) return
        stop(m); lap(m, false); place(m); m.el.classList.add('f-gift'); frame(m, 'gift', 'bow')
        m.timer = setTimeout(() => act(m), 3200)
      },
      size() { return visible() ? order.length : 0 },
    }
  }

  // 移動方式按原版：gpt 飛，gemini、glm 撲，其他跑（deepseek 試過遊，loki 覺得還是跑步好看）。
  // 皮膚另說的（MOVE_SKIN）：穿著它、用的又是它自己那套圖時按皮膚的。連體衣的翅膀只是衣服上的裝飾，跑著走不飛；
  // 皮膚沒有自己的圖、借原版那套時，幀是原版畫的，照原版的走
  const MOVE = { gpt: 'fly', gemini: 'pounce', glm: 'pounce' }
  const MOVE_SKIN = { 'gpt-onesie': 'run' }
  const moveOf = (id, c) => (c && c.skin && MOVE_SKIN[c.skin] && c.poses && c.poses.mini && c.poses.mini[0] ? MOVE_SKIN[c.skin] : MOVE[id] || 'run')

  // 小幫手的圖：先看姿態 mini；沒有且穿著皮膚，就把皮膚目錄的 idle 路徑換成原角色的 mini.webp；都沒有就是沒有
  function sheetOf(id, c) {
    const own = c && c.poses && c.poses.mini && c.poses.mini[0]
    if (own) return own
    const idle = c && c.skin && c.poses && c.poses.idle && c.poses.idle[0]
    const from = c && c.skin ? `/characters/${c.skin}/` : ''
    if (!idle || !idle.includes(from)) return ''
    return idle.replace(from, `/characters/${id}/`).replace(/[^/]*$/, 'mini.webp')
  }

  // 種子洗牌：FNV 取種子 + mulberry（和 notebook-events.js 同一套寫法，抄進來不跨文件依賴）
  function seeded(text) {
    let h = 2166136261
    for (const c of text) { h ^= c.codePointAt(0); h = Math.imul(h, 16777619) >>> 0 }
    return () => { h = (h + 0x6D2B79F5) >>> 0; let t = h; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296 }
  }

  // 該顯示哪幾個：她自己（有圖的話）排第一，後面是好感度到 2 級的好友，按分數從高到低；
  // 好友多了按「今天 + 她的 id」每天輪換，同一天不變。friends: false（設置「只有她自己的」）就只要她自己
  const MAX_CREW = 6
  function crew(receiver, { store = {}, manifest = {}, today = '', levelOf = () => 0, friends: withFriends = true } = {}) {
    const chars = (manifest && manifest.characters) || {}
    const entry = id => ({ id, sheet: sheetOf(id, chars[id]), move: moveOf(id, chars[id]) })
    const self = chars[receiver] && !chars[receiver].egg ? entry(receiver) : null
    const mine = self && self.sheet ? [self] : []
    const friends = []
    for (const key of withFriends ? Object.keys(store || {}) : []) {
      const pair = key.split('+')
      if (pair.length !== 2 || !pair.includes(receiver)) continue
      const id = pair[0] === receiver ? pair[1] : pair[0]
      const rec = store[key] || {}
      const points = Number(rec.points) || 0
      if (id === receiver || levelOf(points) < 2) continue
      if (rec.giftShown !== true && (Number(rec.shown) || 0) < 2) continue   // 剛到好朋友、升級那段對話還沒演：先不出來，等送禮那一幕
      if (!chars[id] || chars[id].egg) continue
      const e = entry(id)
      if (e.sheet) friends.push({ e, points })
    }
    friends.sort((a, b) => b.points - a.points)
    const room = MAX_CREW - mine.length
    let pick = friends
    if (friends.length > room) {
      const rnd = seeded(`${today}|${receiver}`)
      const bag = friends.slice()
      for (let i = bag.length - 1; i > 0; i--) { const j = Math.floor(rnd() * (i + 1)); [bag[i], bag[j]] = [bag[j], bag[i]] }
      pick = bag.slice(0, room).sort((a, b) => b.points - a.points)   // 洗完再按分數排回去，順序穩定
    }
    return mine.concat(pick.map(f => f.e))
  }

  const api = { FRAMES, moodOf, moveOf, crew, MAX_CREW, spotsFor }
  root.MiniHelper = Object.assign({ attach }, api)
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
