// 多桌寵：按客戶端分桌寵、主桌寵佔著哪個客戶端、你是不是還在 AI 軟件裡。
// 純函數，外殼和頁面都不在這裡讀文件；「誰站著、誰離開」（decide）也在這裡。
;(function (root) {
  // 幹活判定沿用主頁面的 3 分鐘卡住兜底（index.html 的 STUCK_AFTER）
  const STUCK_AFTER = 180_000
  // 額外那隻：不幹活、也不在 AI 軟件裡，持續這麼久才離開（防閃）
  const LEAVE_AFTER = 60_000
  // 終端在前臺時，命令行客戶端這麼久內有過事件才算「在 AI 軟件裡」
  const CLI_RECENT = 600_000
  // 主桌寵佔著的客戶端停下後，還粘住這麼久不換
  const CLAIM_STICK = 60_000
  // 主桌寵的角色最近這麼久內有過動靜的會話才算佔著客戶端；更早的（比如前天留下的）不算，
  // 不然一條舊會話就讓「誰先來誰當」一直成立，切到別的 AI 也不換（11-09 Windows 反饋）
  const CLAIM_FRESH = 30 * 60_000

  // 這些姿態不算幹活；「等你回答」（asking）算
  const WORKING_EXCLUDED = new Set(['idle', 'sleeping', 'happy', 'proud', 'tired'])
  // 跑在終端裡的客戶端
  const CLI_CLIENTS = new Set(['claude-cli', 'codex', 'deepseek', 'gemini', 'qwen', 'kimi', 'grok', 'hermes'])
  // 沒有 client 的舊條目（key 是 角色@角色）：這些角色默認接入的是命令行客戶端
  // （claude → Claude Code 命令行、gpt → codex，其餘同名命令行）
  const LEGACY_CLI_CHARACTERS = new Set(['claude', 'gpt', 'deepseek', 'gemini', 'qwen', 'grok'])

  // 一輪結束（Stop / SessionEnd）不管什麼姿態都不算幹活：被打斷、出錯收尾時鉤子會寫 oops / surprised + Stop。
  // 一輪中途的 oops（比如 PostToolUseFailure）還算幹活。
  // 「等你回答」不受 3 分鐘卡住兜底（同 index.html），但最多算 CLI_RECENT：終端關掉不發 SessionEnd 時不至於一直站著。
  // 正在調用模型（Antigravity 的 PreInvocation、Gemini CLI 的 BeforeModel 之後的思考）：一次調用裡不發任何事件，
  // Gemini 深度思考一次能想 6 分鐘以上（11-18 實測 367 秒），按 3 分鐘兜底會當成停了、多桌寵那隻先走了。
  // 這種思考和「等你回答」一樣最多算 CLI_RECENT；代價是中途被你打斷、客戶端又不髮結束時，她多想一會兒
  const MODEL_CALL = new Set(['PreInvocation', 'BeforeModel'])
  function stuckAfter(s) {
    return s && (s.pose === 'asking' || (s.pose === 'thinking' && MODEL_CALL.has(s.event))) ? CLI_RECENT : STUCK_AFTER
  }

  function isWorking(s, ageMs) {
    if (!s.pose || WORKING_EXCLUDED.has(s.pose)) return false
    if (s.event === 'Stop' || s.event === 'SessionEnd') return false
    return ageMs < stuckAfter(s)
  }

  // 命令行客戶端；沒有 client 的舊條目（客戶端就是角色名，比如 claude@claude、gpt@gpt）按角色默認接入的那個算
  function isCli(c) {
    return CLI_CLIENTS.has(c.client) || (c.client === c.character && LEGACY_CLI_CHARACTERS.has(c.character))
  }

  // sessionsByChar: { 角色: { 會話 id: { pose, event, ts(秒), client? } } }
  // 同一個「角色@客戶端」的會話併成一隻：任一會話在幹活就算幹活，lastTs 取最新。
  // 舊條目沒有 client 時客戶端就用角色名（claude@claude）。
  function clientsOf(sessionsByChar, nowMs) {
    const byKey = new Map()
    for (const [character, sessions] of Object.entries(sessionsByChar || {})) {
      for (const s of Object.values(sessions || {})) {
        if (!s || typeof s !== 'object') continue
        const client = s.client || character
        const key = character + '@' + client
        const ts = Number(s.ts) || 0
        const working = isWorking(s, nowMs - ts * 1000)
        const c = byKey.get(key)
        if (!c) byKey.set(key, { key, character, client, working, lastTs: ts })
        else {
          c.working = c.working || working
          if (ts > c.lastTs) c.lastTs = ts
        }
      }
    }
    return [...byKey.values()]
  }

  function latest(list) {
    let best = null
    for (const c of list) if (!best || c.lastTs > best.lastTs) best = c
    return best
  }

  // 主桌寵佔著她當前角色的哪個客戶端。
  // 佔著的客戶端還在幹活、或停下不到 CLAIM_STICK，就粘住不換（免得同一角色兩個客戶端都在幹活時來回對調）；
  // 換了角色、或佔著的客戶端已經沒有會話了，立刻重新選。只在 CLAIM_FRESH 內有過動靜的會話裡選，都沒有就是 null（沒佔著）。
  // 重新選：前臺對得上的客戶端（Claude 桌面 → claude-desktop；終端 → 最近有事件的命令行客戶端），
  // 對不上就取最近有事件的那個。
  // last / 返回值：{ key, since }，since 是開始佔著這個客戶端的時間（毫秒）
  function mainClaim({ mainCharacter, foreground, clients, last, nowMs }) {
    const mine = (clients || []).filter(c => c.character === mainCharacter)
    const held = last && last.key && mine.find(c => c.key === last.key)
    if (held && (held.working || nowMs - held.lastTs * 1000 < CLAIM_STICK)) return last

    const fresh = mine.filter(c => c.working || nowMs - c.lastTs * 1000 < CLAIM_FRESH)
    const fg = foreground || {}
    let pick = null
    if (fg.kind === 'ai' && fg.client) pick = fresh.find(c => c.client === fg.client) || null
    else if (fg.kind === 'terminal') pick = latest(fresh.filter(isCli))
    if (!pick) pick = latest(fresh)

    const key = pick ? pick.key : null
    if (last && last.key === key) return last
    return { key, since: nowMs }
  }

  // 你是不是還在 AI 軟件裡：AI 程序或我們自己的窗口在前臺；
  // 終端在前臺時，只有命令行客戶端最近 CLI_RECENT 內有過事件才算。
  function inAISoftware({ foreground, clients, nowMs }) {
    const kind = foreground && foreground.kind
    if (kind === 'ai' || kind === 'ours') return true
    if (kind !== 'terminal') return false
    return (clients || []).some(c => isCli(c) && nowMs - c.lastTs * 1000 < CLI_RECENT)
  }

  // 「AI 程序開著就在」（rest:'open'）：程序開著、還沒會話時出哪個角色。
  // 上次在這個程序裡的角色（rememberClients 記的）優先，沒記過用程序默認的角色，客戶端名本身是角色名（deepseek、gemini……）也算；
  // Cursor、WorkBuddy、ZCode 這類多模型的程序沒記過就不知道是誰，返回 null（開始對話後再出）。沒裝的角色不算
  const CLIENT_DEFAULT_CHARACTER = { 'claude-desktop': 'claude', 'claude-cli': 'claude', codex: 'gpt', antigravity: 'gemini' }
  function clientCharacter(client, remembered, validCharacters) {
    for (const ch of [(remembered || {})[client], CLIENT_DEFAULT_CHARACTER[client], client]) if (ch && validCharacters.has(ch)) return ch
    return null
  }
  // 每個客戶端最近有動靜的那個角色（clientCharacter 用）；沒變就返回原來那份（調用方按 === 判斷要不要存）
  function rememberClients(remembered, clients) {
    const out = { ...(remembered || {}) }
    const best = {}
    for (const c of clients || []) if (!best[c.client] || c.lastTs > best[c.client].lastTs) best[c.client] = c
    let changed = false
    for (const [client, c] of Object.entries(best)) if (out[client] !== c.character) { out[client] = c.character; changed = true }
    return changed ? out : remembered
  }

  // 集合來、還沒收編客戶端的那隻用的 key
  const gatherKey = character => character + '@gather'

  // 「讓她先回去」：記下送回去的時間，下一次 decide 讓她走，直到這個 key 有新一輪的活。
  // sentHome[key] = { t: 送回去的時間, sawIdle: 之後看到過她不幹活（這一輪做完了）}
  // 集合來的那隻要送走，調用方同時把她的角色從 gathered 裡去掉（decide 裡集合來的不看 sentHome）。
  function sendHome(state, key, nowMs) {
    const s = state || { pets: [], awaySince: null, idleSince: {}, sentHome: {}, gatherKeys: {} }
    return { ...s, sentHome: { ...(s.sentHome || {}), [key]: { t: nowMs, sawIdle: false } } }
  }

  // 主桌寵從 from 換成 to，而 to 已經有一隻額外的站著：兩個對調——那隻就地換成 from（窗口、位置、id 不變，外殼就地換角色），
  // 不然會兩隻 to 同時在、那隻再說 bye 走，from 也憑空沒了。
  // 集合來的那隻換成集合來的 from；幹活那隻換成主桌寵原來佔著的客戶端（fromClaim，<from>@<客戶端>），沒佔著就不對調（那隻讓給主桌寵、說 bye 走）。
  // 返回 { state, gathered }：gathered 是新的集合名單（集合來的才變：去掉 to、加上 from）；不用對調時原樣返回
  function swapMain(state, { from, to, fromClaim, gathered }) {
    const g = gathered || []
    if (!state || !from || !to || from === to) return { state, gathered: g }
    const pets = state.pets || []
    const i = pets.findIndex(x => x.character === to)
    if (i < 0 || pets.some(x => x.character === from)) return { state, gathered: g }
    const pet = pets[i]
    const work = pet.via !== 'gather' && typeof fromClaim === 'string' && fromClaim.startsWith(from + '@')
    // 幹活冒出來的那隻、主桌寵原來又沒佔著客戶端（她的角色沒有最近的會話）：不對調。
    // 主桌寵接著佔走這個客戶端，那隻說 bye 走；原來的角色沒在用，不留一隻「集合來的」在桌面上
    if (pet.via !== 'gather' && !work) return { state, gathered: g }
    const swapped = work
      ? { ...pet, character: from, key: fromClaim, client: fromClaim.slice(from.length + 1), via: 'work', quota: false }
      : { ...pet, character: from, key: gatherKey(from), client: null, via: 'gather', quota: false }
    const next = { ...state, pets: pets.map((x, j) => j === i ? swapped : x) }
    return { state: next, gathered: work ? g : [...g.filter(ch => ch !== to && ch !== from), from] }
  }

  // 誰站著、誰走。每次狀態變化調一次，返回該站著的 pets（按出現先後）和這次要說 bye 走的 leaving。
  // 「離開滿 LEAVE_AFTER 才走」只在調用時判斷：調用方除了狀態變化時調，還要定時調（比如每幾秒一次），
  // 不然沒有新事件時她會一直不走。
  // 規則見設計第二節：
  // - 主桌寵佔著的 claimKey、reactTo 代演的角色（coveredByStandIn）不出現
  // - 額外那隻：沒佔著的客戶端幹活就出現；auto 下「不幹活」和「不在 AI 軟件裡」同時成立滿 LEAVE_AFTER 才走
  //   （從兩者中較晚開始的那一刻起算；停下的時刻按 decide 第一次看到她不幹活記，存在 state.idleSince）；
  //   stay 下只在會話全部消失、或有窗口的程序關掉（在 running 裡見過、現在不含她；記在 state.runningSeen）時走
  // - open（AI 程序開著就在）：客戶端「開著」就出現、不開著就走，不看幹不幹活、你在不在 AI 軟件裡。
  //   開著 = 程序在跑（running 裡有她）；不然有窗口的程序在 running 裡見過就算關了；其餘（命令行、外殼認不出的程序）
  //   看會話：在幹活或 CLI_RECENT 內有過動靜（和鉤子的 SESSION_KEEP 一樣 10 分鐘）。
  //   在跑、還沒會話的客戶端按 characterOf（客戶端 → 角色，頁面按 clientCharacter 算好）補一條；主桌寵還沒佔著客戶端時，
  //   她自己角色的那條歸她，不另出一隻
  // - 會話全部消失（上次站著、這次 clients 裡沒有她的 key；SessionEnd 會從會話表裡刪掉會話）立刻走
  // - 集合來的每個角色一隻，不按上面的規則走，解散（不在 gathered 裡）才走；
  //   她的角色有客戶端開始幹活、而且那個客戶端沒有自己的那隻時，收編它（key / client 換成那個客戶端）。
  //   集合來的每個角色只有一隻，外殼按角色認她的窗口（收編時 key 變了，窗口和位置不變）
  // - 解散時收編著的客戶端還在幹活：她不走，轉成幹活冒出來的那隻（via 'work'）留著，不說 bye 再冒一次
  // - workPets 為 false（開關關著、只是集合）：不冒幹活的那幾只，已站著的幹活那隻走；集合來的照樣收編、解散就走
  // - quota：同一角色只有一隻為 true；主桌寵是這個角色時都為 false
  function decide({ nowMs, clients, claimKey, mainCharacter, inAI, rest, gathered, running, coveredByStandIn, prev, workPets = true, characterOf, playerFor }) {
    const p = prev || {}
    const covered = coveredByStandIn || new Set()
    const open = rest === 'open'
    const list = [...(clients || [])]
    const aliasOpen = new Set()
    if (open && running != null) {
      const has = new Set(list.map(c => c.client))
      const runningClients = new Set([...running].map(k => k.slice(k.indexOf('@') + 1)))
      for (const client of runningClients) {
        const character = !has.has(client) && (characterOf || {})[client]
        if (!character) continue
        // 舊鉤子寫的會話不帶 client（key 是 角色@角色）：多半就是這個開著的程序寫的，算同一只，不另補一隻。
        // 會話過期清掉後，上次站著的、主桌寵佔著的這隻舊 key 也留著，外殼照舊按這個 key 喂她舊會話
        const legacyKey = character + '@' + character
        if (list.some(c => c.key === legacyKey)) { aliasOpen.add(legacyKey); continue }
        if ((p.pets || []).some(x => x.key === legacyKey)) {
          list.push({ key: legacyKey, character, client: character, working: false, lastTs: 0 })
          aliasOpen.add(legacyKey)
          continue
        }
        list.push({ key: character + '@' + client, character, client, working: false, lastTs: 0 })
      }
    }
    const byKey = new Map(list.map(c => [c.key, c]))
    // 主桌寵正演著的角色不重複叫
    const gatherSet = new Set((gathered || []).filter(ch => ch !== mainCharacter))
    const awaySince = inAI ? null : (p.awaySince != null ? p.awaySince : nowMs)
    const leaving = []

    // 送回去的：會話都沒了就不用再記（再出現必然是新一輪）。
    // 送回去時這一輪可能還沒做完，後面的事件不算新一輪：要先看到她不幹活（這一輪做完），再幹活才放出來
    const sentHome = {}
    for (const [key, v] of Object.entries(p.sentHome || {})) {
      const h = typeof v === 'number' ? { t: v, sawIdle: false } : v
      const c = byKey.get(key)
      if (!c) continue
      if (!c.working) { sentHome[key] = { t: h.t, sawIdle: true }; continue }
      if (h.sawIdle && c.lastTs * 1000 > h.t) continue
      sentHome[key] = { t: h.t, sawIdle: h.sawIdle }
    }
    // 外殼只報它認得的程序：在 running 裡見過的 key 才知道她的程序開沒開著。見過一次就一直記著（走了也不刪：
    // 刪了下一輪就成了「沒見過」，她還在幹活又會冒出來）；程序再打開時 key 回到 running，自然不算關掉
    const runningSeen = new Set(p.runningSeen || [])
    if (running != null) for (const key of running) runningSeen.add(key)
    // stay 下有窗口的程序關掉了（見過、現在 running 裡沒有）：也算擋住，不然第 1 步剛讓她走、第 4 步看她還在幹活又冒出來。
    // 從沒見過的（外殼認不出的程序）和命令行一樣只看 SessionEnd
    const programClosed = c => rest === 'stay' && running != null && !isCli(c) && runningSeen.has(c.key) && !running.has(c.key)
    const isOpen = c => {
      if (running != null && running.has(c.key)) return true
      if (aliasOpen.has(c.key)) return true
      if (running != null && !isCli(c) && runningSeen.has(c.key)) return false
      return c.working || nowMs - c.lastTs * 1000 < CLI_RECENT
    }
    const blocked = c => c.key === claimKey || covered.has(c.character) || sentHome[c.key] != null || programClosed(c)
      || (open && (!isOpen(c) || (!claimKey && c.character === mainCharacter)))

    // 1. 上次站著的：先定誰留誰走
    // 額外那隻停下的時刻：這一次調用才發現她不幹活就記成 nowMs（3 分鐘兜底判停也一樣，不按舊的 lastTs 倒推）
    const idleSince = {}
    const kept = []
    for (const pet of p.pets || []) {
      if (pet.via === 'gather') {
        // 叫出來的（集合、叫她出來）不管 coveredByStandIn：主桌寵代演的只是那家 AI 的工作，這隻是使用者親手叫的（DeskPet-Lite）
        if (!gatherSet.has(pet.character)) {
          // 解散時她收編的客戶端還在幹活（open 下：程序還開著）就不走，轉成幹活那隻；不然走了第 4 步又冒出來
          const c = pet.client && byKey.get(pet.key)
          if (workPets && c && (c.working || open) && !blocked(c)) kept.push({ ...pet, via: 'work' })
          else leaving.push(pet.key)
          continue
        }
        // 收編的客戶端被主桌寵佔了、或會話全部結束：退回沒收編的樣子，她還留著，之後能再收編這個角色別的客戶端
        if (pet.client && (pet.key === claimKey || !byKey.has(pet.key))) kept.push({ ...pet, key: gatherKey(pet.character), client: null })
        else kept.push({ ...pet })
        continue
      }
      const c = byKey.get(pet.key)
      let go = !workPets || !c || blocked(c)
      // stay、open 下不按「不幹活、不在 AI 軟件裡」走（程序關掉、不開著已經算進 blocked）
      if (!go && rest !== 'stay' && !open && !c.working) {
        const prevIdle = p.idleSince && p.idleSince[pet.key]
        idleSince[pet.key] = prevIdle != null ? prevIdle : nowMs
        // 兩條都不滿足（不幹活、不在 AI 軟件裡）持續 LEAVE_AFTER：從較晚的那個時刻起算
        go = awaySince != null && nowMs - Math.max(awaySince, idleSince[pet.key]) >= LEAVE_AFTER
      }
      if (go) delete idleSince[pet.key]
      if (go) leaving.push(pet.key)
      else kept.push({ ...pet })
    }

    const taken = new Set(kept.filter(x => x.client).map(x => x.key))
    // open 下開著沒幹活的也收編：她的程序開著本來就該在，不收編的話第 4 步會再冒一隻同角色的
    const adoptable = character => latest(list.filter(c =>
      c.character === character && (c.working || open) && !blocked(c) && !taken.has(c.key)))

    // 2. 集合來、還沒收編的：她的角色有客戶端開始幹活就收編
    for (const pet of kept) {
      if (pet.via !== 'gather' || pet.client) continue
      const c = adoptable(pet.character)
      if (c) { pet.key = c.key; pet.client = c.client; taken.add(c.key) }
    }

    // 3. 新集合來的：這個角色已經有一隻額外的站著就直接歸她（不重複叫），記進 answered 讓頁面叫她答到；
    //    不然收編在幹活的客戶端，都沒有就空著來
    const answered = []
    for (const character of gatherSet) {
      if (kept.some(x => x.via === 'gather' && x.character === character)) continue
      const own = kept.find(x => x.via === 'work' && x.character === character)
      if (own) { own.via = 'gather'; answered.push(own.key); continue }
      const c = adoptable(character)
      if (c) taken.add(c.key)
      kept.push({ key: c ? c.key : gatherKey(character), character, client: c ? c.client : null, via: 'gather', quota: false })
    }

    // 4. 新幹活的客戶端各冒一隻（open 下開著的都冒，blocked 裡已經去掉不開著的）
    for (const c of workPets ? list : []) {
      if ((!open && !c.working) || blocked(c) || taken.has(c.key)) continue
      // 誰出來（DeskPet-Lite 連線頁）：playerFor 回這個客戶端由哪個角色出來演；null = 不叫（在場的秘書已經在演，或沒有秘書）。
      // 位置照舊按客戶端（key）記，什麼時候走也照這個客戶端的規則，只是換一個角色站在這裡
      const character = playerFor ? playerFor(c, kept) : c.character
      if (!character) continue
      taken.add(c.key)
      kept.push({ key: c.key, character, client: c.client, via: 'work', quota: false })
    }

    // 額度：同一角色只有先出現的那隻顯示；主桌寵是這個角色時都不顯示
    const quotaShown = new Set()
    for (const pet of kept) {
      pet.quota = pet.character !== mainCharacter && !quotaShown.has(pet.character)
      quotaShown.add(pet.character)
    }

    const gatherKeys = {}
    for (const pet of kept) if (pet.via === 'gather') gatherKeys[pet.character] = pet.client ? pet.key : null

    return { pets: kept, leaving, answered, state: { pets: kept.map(x => ({ ...x })), awaySince, idleSince, sentHome, gatherKeys, runningSeen: [...runningSeen] } }
  }

  const api = {
    STUCK_AFTER, LEAVE_AFTER, CLI_RECENT, CLAIM_STICK, CLAIM_FRESH,
    WORKING_EXCLUDED, CLI_CLIENTS,
    isCli, stuckAfter, clientsOf, mainClaim, inAISoftware, decide, sendHome, swapMain, clientCharacter, rememberClients,
  }
  root.Companions = api
  if (typeof module !== 'undefined') module.exports = api
})(typeof window !== 'undefined' ? window : globalThis)
