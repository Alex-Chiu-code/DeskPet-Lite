// 桌寵之間更多的閒聊：看數字說話（每對閒聊裡多幾段，填小本子 / 友誼裡的數字）和三隻以上的群聊（按話題，每人一句）。
// 純函數 + 文案；主桌寵頁面在 tryPairChat 裡用（見 index.html「每對臺詞」）。挑法、間隔、立繪沿用 pair-chat.js。
;(function (root) {
  const PC = root.PairChat || (typeof require === 'function' ? require('./pair-chat.js') : null)
  const SEVEN = ['claude', 'deepseek', 'gemini', 'glm', 'gpt', 'grok', 'qwen', 'kimi', 'doubao']

  // ---- 看數字說話 ----
  // 臺詞都在各角色資料夾的 dialogue.json 的 petTalk 那一節（格式見 characters/對話資料說明.md）：
  //   data[種類] = 她先開口時的模板：{n} 她自己的數，{m} 對方的數，{h} 一起站的小時，{d} 認識的天數；dataReply[種類] = 她接話時說的（不填數字）
  //     rounds：兩邊今天都幹了活、輪數不一樣，幹得多的那隻先說；pats：摸頭差 10 次以上，被摸得少的那隻先說；
  //     together：這一對一起在桌面上滿 1 小時；known：這一對第一次一起站在桌面上滿 7 天。別的角色用 _default 的 '*'
  //   topics[話題] = { open, follow, close }：群聊時她開場 / 接話 / 收尾說的；話題的順序在 _default 的 topics
  //   react[事] = 三檔（這一對的關係，最多到 2；門檻以下的檔用不著，寫 null）：旁邊的朋友出事時她說的；reactBack[事] = 她自己出事被說時回的
  //   reactTo[事][事主] = 她對某一隻專門說的（不分檔，有就先用）
  const Dlg = root.Dialogue || (typeof require === 'function' ? require('./dialogue.js') : null)
  let DATA = {}, DATA_REPLY = {}, TOPICS = [], REACT = {}, REACT_PAIR = {}, REACT_BACK = {}
  function load(raw) {
    DATA = Dlg.table(raw, 'petTalk', 'data', { depth: 2 })
    DATA_REPLY = Dlg.table(raw, 'petTalk', 'dataReply', { depth: 2 })
    REACT = Dlg.table(raw, 'petTalk', 'react', { depth: 2 })
    REACT_BACK = Dlg.table(raw, 'petTalk', 'reactBack', { depth: 2 })
    TOPICS = (Dlg.shared(raw, 'petTalk', 'topics') || []).map(t => ({ id: t.id, open: { ...t.open }, follow: { ...t.follow }, close: { ...t.close } }))
    REACT_PAIR = {}
    for (const folder of Object.keys(raw || {})) {
      const own = raw[folder]?.petTalk
      for (const t of TOPICS) for (const pos of ['open', 'follow', 'close']) if (own?.topics?.[t.id]?.[pos] !== undefined) t[pos][folder] = own.topics[t.id][pos]
      for (const [kind, m] of Object.entries(own?.reactTo || {})) for (const [actor, list] of Object.entries(m)) (REACT_PAIR[kind] = REACT_PAIR[kind] || {})[`${folder}>${actor}`] = list
    }
  }
  // wear(角色) → 她穿著的皮膚 id；性格不一樣的皮膚有自己的就用，沒寫的退回原角色，再退回 '*'
  const of = (table, kind, ch, wear = () => '') => table[kind][wear(ch)] || table[kind][ch] || table[kind]['*']
  const fill = (t, v) => t.replace(/\{([nmhd])\}/g, (_, k) => String(v[k]))

  // 這一對現在能說的「看數字」的幾段：[{ id, lines }]；每種至多一段，模板按認識的天數輪著用（同一天說的一樣，過一天換）
  // facts = { today: {角色: 今天的輪數}, pats: {角色: 摸頭次數}, togetherMin, knownDays }
  function dataExchanges(a, b, facts, wear = () => '') {
    const { today = {}, pats = {}, togetherMin = 0, knownDays = 0 } = facts || {}
    const key = a < b ? `${a}+${b}` : `${b}+${a}`
    const out = []
    const add = (kind, first, second, v) => {
      const i = knownDays + out.length, list = of(DATA, kind, first, wear), reply = of(DATA_REPLY, kind, second, wear)
      out.push({ id: `data/${kind}/${key}`, lines: [[first, fill(list[i % list.length], v)], [second, reply[i % reply.length]]] })
    }
    const ra = today[a] || 0, rb = today[b] || 0
    if (ra > 0 && rb > 0 && ra !== rb) { const [x, y] = ra > rb ? [a, b] : [b, a]; add('rounds', x, y, { n: today[x], m: today[y] }) }
    const pa = pats[a] || 0, pb = pats[b] || 0
    if (Math.abs(pa - pb) >= 10) { const [x, y] = pa < pb ? [a, b] : [b, a]; add('pats', x, y, { n: pats[x] || 0, m: pats[y] || 0 }) }
    if (togetherMin >= 60) add('together', b, a, { h: Math.floor(togetherMin / 60) })
    if (knownDays >= 7) add('known', a, b, { d: knownDays })
    return out
  }

  // ---- 群聊 ----
  // 三隻以上一起站著（比如集合後）：挑一個話題，第一隻開場、中間的接話、最後一隻收尾。每個位置 SEVEN 裡的角色都寫了，誰站哪都接得上
  const GROUP_CHANCE = 0.4

  // 三隻以上都閒著、兩兩至少「認識了」（levelOf(鍵) >= 1）、離上一段閒聊夠久、擲中了：挑一個話題拼 3–4 句 → { id, lines } 或 null
  function groupPick({ present, busy = [], levelOf, nowMs, lastAt = 0, recent = [], rnd = Math.random, wear = () => '', gapMs = PC.GAP_MS }) {
    if (nowMs - lastAt < gapMs) return null
    const idle = [...new Set(present)].filter(ch => SEVEN.includes(ch) && !busy.includes(ch))
    if (idle.length < 3 || rnd() >= GROUP_CHANCE) return null
    // 打亂後一隻只往裡放：和已經在組裡的每一隻都認識才放，最多四隻
    const order = idle.map(ch => [rnd(), ch]).sort((x, y) => x[0] - y[0]).map(x => x[1])
    const group = []
    for (const ch of order) if (group.length < 4 && group.every(o => levelOf(PC.keyOf(o, ch)) >= 1)) group.push(ch)
    if (group.length < 3) return null
    const fresh = TOPICS.filter(t => !recent.includes(`group/${t.id}`))
    const pool = fresh.length ? fresh : TOPICS
    const topic = pool[Math.floor(rnd() * pool.length)]
    const [first, ...rest] = group, last = rest.pop()
    const say = (pos, ch) => [ch, topic[pos][wear(ch)] || topic[pos][ch]]
    const lines = [say('open', first), ...rest.map(ch => say('follow', ch)), say('close', last)]
    return { id: `group/${topic.id}`, lines: PC.withPoses(lines) }
  }

  // ---- 對彼此的事有反應 ----
  // 旁邊站著的朋友對她（事主）身上的事說一句，她回一句（睡著的不回）。
  const MIN_LEVEL = { done: 1, redhot: 0, jealous: 2, sleep: 1, poke: 1, oops: 1 }
  const PAIR_GAP = 10 * 60_000, ALL_GAP = 2 * 60_000
  // 說話時的立繪：吃醋的鼓嘴、睡覺的不換（別的按臺詞挑）
  const REACT_POSE = { jealous: 'sulk', sleep: null }

  // 事主身上發生了 kind：在場、閒著、不是事主、不在 exclude、關係夠門檻、冷卻過了的朋友裡挑一只說
  // → { speaker, key, marks, lines } 或 null；說了的話把 marks 裡每個記上 nowMs（last 由調用的人存）
  function react({ kind, actor, present, busy = [], levelOf, nowMs, last = {}, exclude = [], rnd = Math.random, wear = () => '' }) {
    if (!(kind in MIN_LEVEL) || !present.includes(actor)) return null
    if (nowMs - (last['*'] ?? -Infinity) < ALL_GAP) return null
    const ok = [...new Set(present)].filter(ch => ch !== actor && !busy.includes(ch) && !exclude.includes(ch)
      && levelOf(PC.keyOf(ch, actor)) >= MIN_LEVEL[kind] && nowMs - (last[`${kind}:${PC.keyOf(ch, actor)}`] ?? -Infinity) >= PAIR_GAP)
    if (!ok.length) return null
    const speaker = ok[Math.floor(rnd() * ok.length)], key = PC.keyOf(speaker, actor)
    const tier = Math.min(levelOf(key), 2)
    const list = REACT_PAIR[kind]?.[`${speaker}>${actor}`] || (REACT[kind][wear(speaker)] || REACT[kind][speaker] || REACT[kind]['*'])[tier]
    const line = list[Math.floor(rnd() * list.length)]
    const pose = kind in REACT_POSE ? REACT_POSE[kind] : PC.poseOf(line)
    const lines = [[speaker, line, pose]]
    if (kind !== 'sleep') { const back = REACT_BACK[kind][wear(actor)] || REACT_BACK[kind][actor] || REACT_BACK[kind]['*']; const b = back[Math.floor(rnd() * back.length)]; lines.push([actor, b, PC.poseOf(b)]) }
    return { speaker, key, marks: ['*', `${kind}:${key}`], lines }
  }

  if (Dlg) { Dlg.nodeRaw(); Dlg.register(load) }   // Node（測試）直接從磁碟讀；頁面等外殼交來角色清單時讀
  const api = { get DATA() { return DATA }, get DATA_REPLY() { return DATA_REPLY }, get TOPICS() { return TOPICS }, GROUP_CHANCE, dataExchanges, groupPick,
    get REACT() { return REACT }, get REACT_PAIR() { return REACT_PAIR }, get REACT_BACK() { return REACT_BACK }, MIN_LEVEL, react, load }
  root.PetTalk = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
