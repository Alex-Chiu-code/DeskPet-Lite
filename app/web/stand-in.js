// 自定義角色響應其他 AI 的事件：character.json 裡寫 "reactTo": ["claude", "gpt"]（或 "*" 代表所有 AI），
// 這個角色在場時，這些 AI 的工作狀態、多會話、慶祝（reset / 吃飯）也由她來演，不用等換成那個 AI 自己的角色。
// 內置角色不受影響，照常響應自己的 AI。
//
// 代碼裡叫“代演 / standIn / standsIn”：是 current 通道（沒有對應角色的模型由當前角色來演）的通用化。
// 對用戶只說“響應 / 來演”，不說“代演”，免得被理解成別的角色被頂掉了。
// 只在她是當前角色時生效，不會自己切出去——想讓她常駐，要關掉「跟隨前臺應用」（Windows 還有「跟隨 AI 工作事件」）。
// 純函數，網頁和測試（tests/stand_in.test.js）共用。
;(function (root) {
  // reactTo 可以寫 "*"、["claude", "gpt"]，也容忍只寫一個 "claude"；別的寫法當沒寫
  function listOf(spec) {
    if (spec === '*') return '*'
    if (Array.isArray(spec)) return spec.filter(x => typeof x === 'string')
    return typeof spec === 'string' && spec ? [spec] : null
  }
  // spec：她的 reactTo 字段；own：她自己的角色 id；host：事件來自哪個 AI（角色 id）
  function covers(spec, own, host) {
    const list = listOf(spec)
    if (!list || typeof host !== 'string' || host === own) return false
    return list === '*' || list.includes(host)
  }
  // 額度小窗裡該顯示哪些 AI 的額度：她自己加上她響應的。沒寫或不認識就原樣返回全部
  function quotaIds(spec, own, all) {
    const list = listOf(spec)
    if (!list || list === '*') return all
    return all.filter(id => id === own || list.includes(id))
  }

  // ---- 連線與秘書模式（DeskPet-Lite，設定 →「連線」；規則和使用者一起定的，2026-12-07）----
  // links = { 角色: { to: [AI 的角色 id…], sec: true/false } }（settings.json 的 "links"）。
  // - 連著某個 AI、又是秘書：那個 AI 在工作時她來演（她是主桌寵時；額外那幾隻只演自己那家）
  // - 不是秘書：什麼都不演，也不累積
  // - 小本子輪數、里程碑、工作帶來的好感：只記給在場、正演著它的秘書；都不在場就記給這個 AI 自己的角色（她是秘書的話）
  // 沒設過的角色 = 連自己的 AI（加上 character.json 的 reactTo）、是秘書：什麼都沒設時和以前一模一樣
  const usable = (chars, id) => !!chars && !!chars[id] && !chars[id].egg
  function playsOf(links, chars, ch) {
    if (!usable(chars, ch)) return []
    const l = links && typeof links === 'object' ? links[ch] : null
    if (l && typeof l === 'object') {
      if (l.sec === false) return []
      return Array.isArray(l.to) ? l.to.filter((x, i, a) => typeof x === 'string' && usable(chars, x) && a.indexOf(x) === i) : []
    }
    const extra = listOf(chars[ch].reactTo)
    const all = Object.keys(chars).filter(id => usable(chars, id))
    return [ch, ...(extra === '*' ? all : extra || [])].filter((x, i, a) => usable(chars, x) && a.indexOf(x) === i)
  }
  const plays = (links, chars, ch, ai) => playsOf(links, chars, ch).includes(ai)
  // 在場的這隻正演著 ai 嗎：主桌寵演她連著的全部；額外那幾隻只演自己那家
  const playing = (links, chars, ch, ai, main) => ch === main ? plays(links, chars, ch, ai) : ch === ai && plays(links, chars, ch, ai)
  // ai 的一輪工作記給誰（present：在場的角色，主桌寵 main 也在裡面）
  function creditTo(links, chars, ai, present, main) {
    const on = (present || []).filter((ch, i, a) => a.indexOf(ch) === i && playing(links, chars, ch, ai, main))
    if (on.length) return on
    return plays(links, chars, ai, ai) ? [ai] : []
  }
  // 「跟隨 AI 工作事件」換成誰：當前角色在演它就不換（null）；它自己的角色是秘書就換成她；不然第一位連著它的秘書；都沒有就不換
  function followTarget(links, chars, ai, current) {
    if (current && plays(links, chars, current, ai)) return null
    if (plays(links, chars, ai, ai)) return ai
    return Object.keys(chars || {}).find(ch => plays(links, chars, ch, ai)) || null
  }

  const api = { covers, quotaIds, playsOf, plays, playing, creditTo, followTarget }
  root.StandIn = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
