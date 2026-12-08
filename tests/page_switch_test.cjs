// 換角色的那 330 毫秒裡別的事件 / 計時器不能串到別的角色上。
// 跑的是 app/web/index.html 裡整段真實腳本（加上幾個輔助腳本），DOM 和時鐘是假的；不開窗口、不聯網。
//   node tests/page_switch_test.cjs
'use strict'
const { makePage, START, WEB } = require('./page_harness.cjs')
const path = require('path')

const POSES = ['idle', 'thinking', 'listening', 'reading', 'writing', 'running', 'happy', 'oops', 'asking', 'busy_left', 'busy_right',
  'edge_left', 'edge_right', 'edge_left_peek', 'edge_right_peek', 'sleeping', 'tired', 'surprised', 'pat']
const frames = (id, list) => Object.fromEntries(list.map(p => [p, [`${id}/${p}.webp`]]))
function manifest() {
  return { characters: {
    gpt: { name: 'GPT', greeting: 'GPT hello', lines: { busy: ['GPT busy!'], asking: ['GPT asks'] }, poses: frames('gpt', POSES) },
    grok: { name: 'Grok', greeting: 'Grok hello', lines: { busy: ['Grok busy!'] }, poses: frames('grok', POSES) },
    claude: { name: 'Claude', greeting: 'Claude hello', lines: { busy: ['Claude busy!'] }, poses: frames('claude', POSES) },
    'egg-gpt': { name: 'EggGPT', egg: true, host: 'gpt', lines: { pop: ['egg pop'], pretend: ['egg pretend'], caught: ['egg caught'], bye: ['egg bye'] },
      poses: frames('egg-gpt', ['pop', 'pretend', 'caught', 'bye']) },
  } }
}
// 和外殼一樣啟動：init（先換上排第一的），再安靜地換回上次的 GPT
async function fresh() {
  const e = makePage()
  e.run(`init(${JSON.stringify(manifest())})`)
  await e.advance(1000)
  e.run(`setCharacter('gpt', true)`)
  await e.advance(1000)
  e.run(`hook('grok','idle','SessionStart');hook('claude','idle','SessionStart')`)
  return e
}
function assert(c, msg) { if (!c) throw Error(msg) }

const cases = [
  ['render_recovery_says_why_she_vanished', async e => {
    e.run(`justRecovered()`)
    await e.advance(3000)
    assert(e.state().bubble.includes('重啟'), 'no recovery line: ' + e.state().bubble)
    await e.advance(9000)
    assert(e.state().bubble === '', 'recovery line stuck: ' + e.state().bubble)
  }],
  ['async_reset_answer_is_cancelled_after_switching_away_and_back', async e => {
    e.run(`resetsOn=true; devResetsSaved={}; var __resetAnswers=0; tellReset=()=>{__resetAnswers++}; void askReset()`)
    await e.advance(100)
    e.run(`setCharacter('claude',true)`)
    await e.advance(100)
    e.run(`setCharacter('gpt',true)`)
    await e.advance(1500)
    assert(e.run('__resetAnswers')===0, 'obsolete asynchronous reset response changed a new GPT display')
  }],
  ['peak_outfit_change_treats_pending_character_switch_as_busy', async e => {
    assert(!e.run('peakBusy()'), 'precondition: idle page is not busy')
    e.run(`setCharacter('claude',true)`)
    assert(e.run('peakBusy()'), 'peak outfit migration could run during character swap')
    await e.advance(1000)
    assert(!e.run('peakBusy()'), 'completed quiet switch left peak outfit migration busy')
  }],
  ['old_outfit_speech_does_not_survive_new_display_generation', async e => {
    e.run(`manifest.characters.gpt.skin='sleep'; manifest.characters.gpt.lines.peakStart=['old outfit']; outfitLine={id:'gpt',skin:'sleep',key:'peakStart',at:Date.now()}; refreshLook('gpt')`)
    await e.advance(400)
    e.run(`setCharacter('claude',true)`)
    await e.advance(100)
    e.run(`setCharacter('gpt',true)`)
    await e.advance(1000)
    assert(e.state().charId==='gpt' && e.state().bubble!=='old outfit', `old peak outfit speech crossed display generation: ${JSON.stringify(e.state())}`)
  }],
  ['cancel_pending_switch_back_keeps_stage_visible', async e => {
    e.run(`setCharacter('claude')`)
    await e.advance(100)
    e.run(`setCharacter('gpt',true)`)
    await e.advance(2000)
    assert(e.state().charId==='gpt' && !e.state().stageHidden, `return switch hid current character: ${JSON.stringify(e.state())}`)
  }],
  ['repeated_foreground_poll_does_not_postpone_switch_forever', async e => {
    for (let i=0;i<10;i++) {
      e.run(`setCharacter('claude',true)`)
      await e.advance(300)
    }
    assert(e.state().charId==='claude' && !e.state().stageHidden, `repeated polling starves switch: ${JSON.stringify(e.state())}`)
  }],
  ['sessions_during_switch_do_not_juggle_the_new_character', async e => {
    e.run(`setSessions('gpt', sess(['s1','writing'],['s2','reading']))`)
    await e.advance(2000)
    assert(e.state().multi, 'precondition: GPT juggles two sessions')
    e.run(`setCharacter('claude')`)
    await e.advance(150)
    e.run(`setSessions('gpt', sess(['s1','running'],['s2','reading']))`)   // 下一次輪詢：GPT 那邊還在忙
    await e.advance(250)
    let s = e.state()
    assert(s.charId === 'claude' && !s.multi && s.cards === 0, `Claude shows GPT's cards: ${JSON.stringify(s)}`)
    await e.advance(1000)
    s = e.state()
    assert(s.bubble === 'Claude hello' && !/^busy_/.test(s.pose), `Claude's greeting was cut by GPT's cards: ${JSON.stringify(s)}`)
  }],
  ['current_sessions_join_own_sessions', async e => {
    // Cursor 這類多模型宿主的 current 會話：和她自己的會話一起演，誰也不蓋掉誰（先到後到都一樣）
    e.run(`setSessions('gpt', sess(['s1','writing'])); setSessions('current', sess(['x1','reading']))`)
    await e.advance(2000)
    let s = e.state()
    assert(s.multi && s.cards === 2, `current overwrote GPT's own sessions: ${JSON.stringify(s)}`)
    e.run(`setSessions('gpt', sess(['s1','running']))`)   // 下一次輪詢她自己的會話：current 那張還在
    await e.advance(500)
    s = e.state()
    assert(s.multi && s.cards === 2, `own sessions overwrote current: ${JSON.stringify(s)}`)
  }],
  ['restored_listening_moves_on_to_thinking', async e => {
    e.run(`hook('claude','listening','UserPromptSubmit'); setCharacter('claude')`)   // Windows 跟著最新的事件換角色
    await e.advance(5000)
    assert(e.state().pose === 'thinking', `stuck in '${e.state().pose}'`)
  }],
  ['no_egg_while_switching', async e => {
    e.run(`setCharacter('grok')`)
    await e.advance(100)
    assert(e.run(`playEgg(true)`) === false, 'an egg started during the switch')
    await e.advance(50000)
    assert(e.state().charId === 'grok', `ended on ${e.state().charId}`)
  }],
  ['switch_during_egg_poof_cancels_the_egg', async e => {
    e.run(`playEgg(true)`)
    await e.advance(100)
    e.run(`setCharacter('grok'); setCharacter('grok')`)
    await e.advance(2000)
    const s = e.state()
    assert(s.charId === 'grok' && !s.egg && !s.stageHidden, `after the switch: ${JSON.stringify(s)}`)
    assert(!e.errors.length, `page errors: ${JSON.stringify(e.errors)}`)
    e.run(`hook('grok','writing','PreToolUse')`)
    await e.advance(500)
    assert(e.state().pose === 'writing', 'Grok ignores her own work')
  }],
  ['celebration_during_switch_waits_for_her', async e => {
    const now = e.clk.now() / 1000
    e.run(`setQuota('gpt', {text:'5h 20%', windows:[{label:'5h', used:80, reset:${now + 3600}}]})`)
    e.run(`setCharacter('grok')`)
    await e.advance(150)
    e.run(`setQuota('gpt', {text:'5h 95%', windows:[{label:'5h', used:5, reset:${now + 3600 + 18000}}]})`)   // 提前重置了
    await e.advance(1000)
    e.run(`setCharacter('gpt')`)
    await e.advance(2000)
    assert(['reset', 'happy'].includes(e.state().pose), `GPT never celebrated: ${e.state().pose}`)
  }],
  ['asking_cards_keep_effects_hidden', async e => {
    e.run(`setSessions('gpt', sess(['s1','asking','Notification'],['s2','writing']))`)
    await e.advance(300)
    const s = e.state()
    assert(s.multi && s.pose === 'asking' && s.fxHidden, `effects shown next to the cards: ${JSON.stringify(s)}`)
  }],
  ['switched_in_character_stays_awake', async e => {
    await e.advance(11 * 60 * 1000)   // 十來分鐘沒動靜
    e.run(`setCharacter('grok')`)     // 你切到了 Cursor
    await e.advance(21000)
    assert(e.state().pose !== 'sleeping', 'Grok fell asleep right after showing up')
  }],
  ['never_sleep_setting', async e => {
    // 設置裡打開「不睡覺」：正睡著就醒；閒多久、AI 會話結束都不睡；關掉後照舊會睡
    await e.advance(12 * 60 * 1000)
    assert(e.state().pose === 'sleeping', `did not fall asleep normally: ${e.state().pose}`)
    e.run('setNeverSleep(true)')
    assert(e.state().pose === 'idle', `did not wake up: ${e.state().pose}`)
    await e.advance(30 * 60 * 1000)
    assert(e.state().pose !== 'sleeping', 'fell asleep with the setting on')
    e.run(`hook('gpt','sleeping','SessionEnd')`)
    await e.advance(2000)
    assert(e.state().pose !== 'sleeping', 'slept on SessionEnd with the setting on')
    e.run('setNeverSleep(false)')
    await e.advance(12 * 60 * 1000)
    assert(e.state().pose === 'sleeping', `did not sleep after turning it off: ${e.state().pose}`)
  }],
  ['reset_notice_is_not_used_up_on_the_fading_stage', async e => {
    e.run(`resetsOn = true; resetsData = CodexResets.parse({data:{scheduled_reset:{id:'r1', announced_at:new Date(Date.now()-60000).toISOString(), scheduled_for:new Date(Date.now()+3600000).toISOString()}}}); announceReset()`)
    await e.advance(2800)
    e.run(`setCharacter('grok')`)    // 3 秒那次剛好落在換角色的時候
    await e.advance(1000)
    assert(e.run(`resetsTold().length`) === 0, 'the notice was marked as told while GPT was being switched away')
    e.run(`setCharacter('gpt')`)
    await e.advance(1000)
    e.run(`say('')`)                 // 招呼說完，閒下來了
    await e.advance(10000)
    assert(e.says().some(x => x.charId === 'gpt' && /重置/.test(x.line || '')), 'GPT never told the notice')
  }],
  ['new_manifest_keeps_a_pending_switch', async e => {
    e.run(`setCharacter('grok')`)
    await e.advance(100)
    e.run(`init(${JSON.stringify(manifest())})`)   // 換衣服時外殼重新 init
    await e.advance(1000)
    const s = e.state()
    assert(s.charId === 'grok' && !s.stageHidden, `after init: ${JSON.stringify(s)}`)
  }],
  ['switch_to_a_removed_character_is_dropped', async e => {
    const m = manifest(); delete m.characters.grok
    e.run(`setCharacter('grok')`)
    await e.advance(100)
    e.run(`init(${JSON.stringify(m)})`)
    await e.advance(1000)
    const s = e.state()
    assert(s.charId === 'gpt' && !s.stageHidden && s.caption === 'GPT', `after init: ${JSON.stringify(s)}`)
    assert(!e.errors.length, `page errors: ${JSON.stringify(e.errors)}`)
  }],
  ['redress_does_not_take_over_a_pending_switch', async e => {
    e.run(`setCharacter('grok')`)
    await e.advance(400)
    e.run(`setCharacter('claude')`)
    e.run(`refreshLook('grok')`)     // 還顯示著 Grok 時給她換了衣服
    await e.advance(1000)
    assert(e.state().charId === 'claude', `ended on ${e.state().charId}`)
  }],
]

// ---- 多桌寵（主桌寵頁面）----
const MULTI_KEYS = ['companions', 'companionLeave', 'companionCall', 'eggAllowed', 'friendship', 'patted', 'gone']
const multiMsgs = e => e.msgs().filter(m => MULTI_KEYS.some(k => k in m))
const companionLists = e => e.msgs().filter(m => 'companions' in m).map(m => m.companions)
const lastCompanions = e => companionLists(e).slice(-1)[0]
// companions 消息裡帶著 gathering（正集合著：外殼菜單顯示「解散」）
const lastGathering = e => e.msgs().filter(m => 'companions' in m).slice(-1)[0]?.gathering
// 外殼打開開關後先交一輪狀態；頁面開頭等一下再算（見 index.html 的 COMPANIONS_WARMUP）
async function multiOn(e, main, extra = '') {
  if (main && e.state().charId !== main) { e.run(`setCharacter('${main}', true)`); await e.advance(1000) }
  e.run(`setRole('main'); setMultiPets({ on: true, rest: 'auto', mainPet: '' }); ${extra}`)
  await e.advance(2000)
}
// 額外那隻（或對照用的主桌寵）的頁面：外殼先 setRole 再 init。localStorage 寫入、聯網都記下來
async function rolePage(role, m = manifest()) {
  const e = makePage()
  e.run(`var __writes = []; { const set = localStorage.setItem; localStorage.setItem = (k, v) => { __writes.push(k); return set(k, v) } }
         var __fetches = 0; fetch = () => { __fetches++; return new Promise(() => {}) }`)
  if (role === 'companion') e.run(`setRole('companion', { id: 'gpt@codex', key: 'gpt@codex', character: 'gpt', client: 'codex', label: '終端' })`)
  e.run(`init(${JSON.stringify(m)})`)
  await e.advance(1000)
  return e
}
// 第四節那些只該做一次的事挨個來一遍：登場招呼（時段）、換衣服、重置提醒、插件更新、新功能卡片、有新版本、事件、額度
async function onceOnlyRound(e) {
  e.run(`setCharacter('gpt')`)
  await e.advance(1000)
  e.run(`setPeakSkins({ deepseek: { peak: 'night', valley: '' } }); setCodexResets(true)`)
  e.run(`setPluginUpdates([{ bundled: '2.0.0', installed: '1.0.0', label: 'Codex' }]); justUpdated('1.3.8', '1.3.6')`)
  e.run(`hook('gpt','writing','PreToolUse')`)
  await e.advance(3000)
  e.run(`hook('gpt','happy','Stop')`)
  const now = e.clk.now() / 1000
  e.run(`setQuota('gpt', {text:'5h 20%', windows:[{label:'5h', used:80, reset:${now + 3600}}]})`)
  e.run(`setQuota('gpt', {text:'5h 95%', windows:[{label:'5h', used:5, reset:${now + 3600 + 18000}}]})`)
  await e.advance(10 * 60000)
  e.run(`notifyUpdate('v9.9.9')`)
  await e.advance(100)
  return {
    writes: e.run('__writes'), fetches: e.run('__fetches'), wear: e.msgs().filter(m => m.wear).length,
    news: e.run(`$('newsText').textContent`), says: e.says().map(x => x.line).join('|'), egg: e.run('playEgg(true)'),
  }
}
const friendStore = e => { const s = e.run(`localStorage.getItem('deskpet-lite-friendship')`); return s ? JSON.parse(s) : {} }
const friendRows = e => e.msgs().filter(m => 'friendship' in m).map(m => m.friendship).slice(-1)[0]
const multiCases = [
  ['companion_does_no_once_only', async e => {
    const m = manifest()
    m.characters.gpt.lines.greet_morning = ['早上好']
    m.characters.deepseek = { name: 'DeepSeek', greeting: 'DS hello', poses: frames('deepseek', POSES) }
    // 對照：主桌寵頁面同樣一輪，這些事都會做（測試本身能看出來）
    const main = await onceOnlyRound(await rolePage('main', m))
    for (const k of ['deskpet-lite-greeted', 'deskpet-lite-peak-applied', 'deskpet-lite-quota-memory'])
      assert(main.writes.includes(k), `control: main did not write ${k}: ${JSON.stringify(main.writes)}`)
    assert(main.fetches > 0 && main.wear > 0 && main.news && main.says.includes('有新版本') && main.says.includes('插件有新版本') && main.egg === true,
      `control: ${JSON.stringify(main)}`)
    // 額外那隻：一樣都不做，也不寫 localStorage
    const c = await rolePage('companion', m)
    const r = await onceOnlyRound(c)
    assert(r.writes.length === 0, `companion wrote localStorage: ${JSON.stringify(r.writes)}`)
    assert(r.fetches === 0, 'companion fetched codex-resets')
    assert(r.wear === 0, 'companion changed outfits')
    assert(!r.news, `companion showed the news card: ${r.news}`)
    assert(!r.says.includes('有新版本') && !r.says.includes('插件有新版本') && !r.says.includes('早上好'), `companion said once-only lines: ${r.says}`)
    assert(r.egg === false && !c.state().egg, 'companion played an egg')
    // 事件、摸頭、氣泡照常
    c.run(`hook('gpt','writing','PreToolUse')`)
    await c.advance(3000)
    assert(c.state().pose === 'writing', `companion ignores her events: ${c.state().pose}`)
    c.run(`handleClick('pat')`)
    await c.advance(100)
    assert(c.state().pose === 'pat', `companion not patted: ${c.state().pose}`)
    assert(c.msgs().filter(m => m.patted === true).length === 1, `no patted message: ${JSON.stringify(c.msgs())}`)
    assert(!c.msgs().some(m => 'companions' in m || 'friendship' in m), `companion did main-page work: ${JSON.stringify(c.msgs())}`)
    assert(c.run(`$('caption').dataset.label`) === '終端', 'client label not shown under the name')
    assert(!c.errors.length, `page errors: ${JSON.stringify(c.errors)}`)
  }],
  ['main_claimed_keeps_first_comer', async e => {
    // 誰先來誰當主桌寵：主桌寵的角色有會話時，外殼問「跟隨前臺」換不換，答案是不換（11-03）
    await multiOn(e, 'claude')
    const ask = () => e.run(`FollowPolicy.foregroundTarget(Object.assign({ foregroundId: 'gpt', current: 'claude', mainPet: '', standing: [] }, { mainClaimed: mainClaimed() }))`)
    assert(ask() === 'gpt', `main with no sessions should follow the first comer: ${ask()}`)
    e.run(`setSessions('claude', csess(['s1','writing','claude-desktop'])); setForeground({ kind: 'ai', character: 'claude', client: 'claude-desktop' })`)
    await e.advance(3000)
    assert(e.run('mainClaimed()') === true, 'claude sessions did not claim the main pet')
    assert(ask() === null, `switched away from the first comer: ${ask()}`)
  }],
  ['stale_main_yields_to_standing_companion', async e => {
    // 11-09 Windows 反饋：主桌寵 Claude 只剩前天的會話、GPT 在幹活冒成額外那隻 → 前臺是 GPT 時主桌寵換成 GPT，
    // 那隻說 bye 走，不留一隻 Claude 在桌面上
    await multiOn(e, 'claude')
    e.run(`setSessions('claude', { w: { pose: 'proud', event: 'Stop', ts: Date.now() / 1000 - 230780, client: 'claude-cli' } })`)
    e.run(`setSessions('gpt', csess(['s1','writing','codex'])); setForeground({ kind: 'ai', character: 'gpt', client: 'codex' })`)
    await e.advance(3000)
    assert(JSON.stringify(lastCompanions(e).map(p => p.id)) === '["gpt@codex"]', `before: ${JSON.stringify(lastCompanions(e))}`)
    assert(e.run('mainClaimed()') === false, 'a two-day-old session still claims the main pet')
    const ask = e.run(`FollowPolicy.foregroundTarget(Object.assign({ foregroundId: 'gpt', current: 'claude', mainPet: '', standing: ['gpt'] }, { mainClaimed: mainClaimed() }))`)
    assert(ask === 'gpt', `did not follow the foreground: ${ask}`)
    e.run(`setCharacter('gpt')`)
    await e.advance(3000)
    assert(e.msgs().some(m => m.companionLeave === 'gpt@codex'), `extra GPT did not leave: ${JSON.stringify(multiMsgs(e).slice(-4))}`)
    await e.advance(20000)
    assert(JSON.stringify(lastCompanions(e)) === '[]', `after: ${JSON.stringify(lastCompanions(e))}`)
    assert(e.run('mainClaimed()') === true, 'main GPT did not take the codex client')
    assert(!e.errors.length, `page errors: ${JSON.stringify(e.errors)}`)
  }],
  ['companion_waves_on_quit', async e => {
    // 退出時外殼也讓額外那隻 farewell：她揮手（bye）、說一句道別，之後狀態事件不再打斷
    const c = await rolePage('companion')
    c.run('farewell(null, 2000)')
    await c.advance(300)
    const s = c.state()
    assert(s.pose === 'bye', `companion did not wave: ${JSON.stringify(s)}`)
    c.run(`hook('gpt','writing','PreToolUse')`)
    await c.advance(500)
    assert(c.state().pose === 'bye', `work event interrupted the farewell: ${c.state().pose}`)
  }],
  ['companion_leave_now', async e => {
    const c = await rolePage('companion')
    c.run(`setCharacter('gpt', true)`)
    await c.advance(1000)
    c.run(`leaveNow()`)
    await c.advance(100)
    const line = c.state().bubble
    assert(line, 'no bye line')
    assert(/m-bob|m-leave/.test(c.run(`$('body').className`)), `no bye motion: ${c.run(`$('body').className`)}`)
    await c.advance(500)
    assert(c.run(`$('body').className`) === 'm-leave', `no leave motion before the poof: ${c.run(`$('body').className`)}`)
    assert(!c.msgs().some(m => m.gone), 'gone before the bye line was shown')
    c.run(`say('別的話'); leaveNow()`)   // 道別時別的話蓋不掉；再調一次也只走一次
    assert(c.state().bubble === line, `bye line replaced: ${c.state().bubble}`)
    await c.advance(3000)
    assert(c.msgs().filter(m => m.gone === true).length === 1, `gone: ${JSON.stringify(c.msgs())}`)
    assert(c.state().stageHidden, 'still visible after poof')
    assert(!c.errors.length, `page errors: ${JSON.stringify(c.errors)}`)
  }],
  ['friendship_together_ten_minutes', async e => {
    e.run(`pageHidden = false`)   // 測試頁默認按「窗口看不見」跑（不畫特效）；在場要看得見。直接改變量，不開逐幀刷新
    e.run(`gather()`)
    await e.advance(1500)
    await e.advance(8 * 60000)
    assert(!friendStore(e)['gpt+grok']?.points, `points before 10 minutes: ${JSON.stringify(friendStore(e))}`)
    await e.advance(2 * 60000)
    const s = friendStore(e)
    assert(s['gpt+grok']?.points === 1 && s['claude+gpt']?.points === 1 && s['claude+grok']?.points === 1, `after 10 minutes: ${JSON.stringify(s)}`)
    const rows = friendRows(e)
    assert(rows && rows.length === 3 && rows.some(r => r.label === 'GPT ♥ Grok'), `rows: ${JSON.stringify(rows)}`)
    // 只在變化時發
    const n = e.msgs().filter(m => 'friendship' in m).length
    await e.advance(60000)
    assert(e.msgs().filter(m => 'friendship' in m).length === n, 'unchanged rows were re-sent')
    // 窗口藏起來（鎖屏 / 全屏隱藏）時不算在場
    e.run(`pageHidden = true`)
    await e.advance(10 * 60000)
    assert(friendStore(e)['gpt+grok'].points === 1, `counted while hidden: ${JSON.stringify(friendStore(e))}`)
    // 壞掉的存儲：當成空的，照樣記
    e.run(`localStorage.setItem('deskpet-lite-friendship', '{oops')`)
    e.run(`pageHidden = false`)
    await e.advance(10 * 60000)
    assert(friendStore(e)['gpt+grok']?.points === 1, `corrupt store: ${JSON.stringify(friendStore(e))}`)
  }],
  ['pair_chat_gather', async e => {
    e.run(`pageHidden = false; Math.random = () => 0`)   // 擲骰子都取 0：站位上的第一對、第一檔第一段
    e.run(`globalThis.__said = []; { const o = say; say = l => { if (l) __said.push(l); return o(l) } }`)
    e.run(`gather()`)
    await e.advance(1500)
    const calls = () => e.msgs().filter(m => m.companionCall?.fn === 'chat')
    await e.advance(65000)
    // 集合照角色順序站（character.json 的 order，再按資料夾名），骰子取 0 抽的是站位上的第一對
    const [p1, p2] = e.run(`presentCharacters()`)
    const [[w1, l1], [w2, l2]] = e.run(`PairChat.LINES[PairChat.keyOf('${p1}', '${p2}')][0][0]`)
    const main = e.run(`mainCharacter()`)
    // 一句由額外那隻說（外殼轉 companionCall），一句由主桌寵自己說，先後隔 REPLY_MS
    const [other, own, otherLine, ownLine] = w1 === main ? [w2, w1, l2, l1] : [w1, w2, l1, l2]
    assert(own === main, `precondition: main ${main} not in ${p1}+${p2}`)
    const otherId = e.run(`companionsState.pets.find(p => p.character === '${other}').id`)
    assert(calls().length === 1 && calls()[0].companionCall.id === otherId && calls()[0].companionCall.args[0] === otherLine, `companion line: ${JSON.stringify(calls())}`)
    assert(e.run(`__said`).includes(ownLine), `main line: ${JSON.stringify(e.run(`__said`))}`)
    await e.advance(20000)
    assert(e.state().bubble !== ownLine, 'own line not cleared')
    // 8 分鐘內不再說；之後再說時換一段
    await e.advance(6 * 60000)
    assert(calls().length === 1, `chatted again too soon: ${calls().length}`)
    await e.advance(3 * 60000)
    const later = e.msgs().filter(m => m.companionCall?.fn === 'chat').length + (e.state().bubble ? 1 : 0)
    assert(later >= 1, 'no second chat')
    // 主桌寵在幹活：她不說（也不挑她）
    e.run(`hook('${main}','writing','PreToolUse')`)
    await e.advance(100)
    e.run(`chat('不該說')`)
    assert(e.state().bubble !== '不該說', 'chatted while working')
    assert(!e.errors.length, `page errors: ${JSON.stringify(e.errors)}`)
  }],
  ['friend_level_up', async e => {
    // 已經攢到好朋友（4 顆心 = 105 分）、還沒演過：集合後兩隻都閒著，下一分鐘演升級，記下演過；不再重複演
    e.run(`localStorage.setItem('deskpet-lite-friendship', JSON.stringify({ 'claude+gpt': { points: 105, day: '2026-01-01', today: 0, lastCowork: 0 } }))`)
    e.run(`pageHidden = false; Math.random = () => 0.9`)
    e.run(`globalThis.__said = []; { const o = say; say = l => { if (l) __said.push(l); return o(l) } }`)
    e.run(`gather()`)
    await e.advance(1500)
    await e.advance(65000)
    const ups = e.msgs().filter(m => m.companionCall?.fn === 'chat' && m.companionCall.args[2] === 'friend_up')
    const main = e.run(`mainCharacter()`), other = main === 'gpt' ? 'claude' : 'gpt'
    const lines = e.run(`PairChat.LEVEL_LINES`)
    assert(ups.length === 1 && ups[0].companionCall.args[0] === lines[other][1], `companion level line: ${JSON.stringify(ups)}`)
    assert(ups[0].companionCall.args[1] === e.run(`PairChat.LEVEL_POSES`)[other][1], `companion level pose: ${JSON.stringify(ups)}`)
    assert(e.run(`__said`).includes(lines[main][1]), `main level line: ${JSON.stringify(e.run(`__said`))}`)
    assert(friendStore(e)['claude+gpt'].shown === 2, `shown not saved: ${JSON.stringify(friendStore(e))}`)
    await e.advance(30 * 60000)
    assert(e.msgs().filter(m => m.companionCall?.args?.[2] === 'friend_up').length === 1, 'level-up played twice')
    // 主桌寵說的那一刻換上配這句的圖，特效是升級的飄心
    e.run(`chat('測試', 'pat', 'friend_up')`)
    await e.advance(300)
    assert(e.state().pose === 'pat', `level-up pose: ${e.state().pose}`)
    assert(e.run(`$('fx').innerHTML`) === e.run(`'<svg viewBox="0 0 ' + CrossFx.CW + ' ' + CrossFx.CH + '" xmlns="http://www.w3.org/2000/svg">' + CrossFx.surroundings('friend_up') + '</svg>'`), 'level-up fx not hearts')
    assert(!e.errors.length, `page errors: ${JSON.stringify(e.errors)}`)
  }],
  ['companion_chat_line', async e => {
    const c = await rolePage('companion')
    c.run(`setCharacter('gpt', true)`)
    await c.advance(1000)
    const before = c.state().pose
    c.run(`chat('一起喝茶？')`)
    assert(c.state().bubble === '一起喝茶？', `companion bubble: ${c.state().bubble}`)
    assert(c.state().pose === before, `no look given but pose changed: ${c.state().pose}`)
    await c.advance(6500)
    assert(c.state().bubble === '一起喝茶？', 'companion chat cleared before 12s')
    await c.advance(6000)
    assert(c.state().bubble !== '一起喝茶？', 'companion chat not cleared')
    // 帶立繪：說的時候換上，氣泡收起時回到常態；不帶幹活的特效（happy 平時配清單綵帶）
    c.run(`chat('好耶 :3', 'happy')`)
    assert(c.state().pose === 'happy', `chat look: ${c.state().pose}`)
    await c.advance(300)
    assert(c.run(`$('fx').innerHTML`) === '', `chat fx: ${c.run(`$('fx').innerHTML`)}`)
    c.run(`chat('好朋友！', 'proud', 'friend_up')`)
    await c.advance(300)
    assert(c.run(`$('fx').innerHTML`).includes(c.run(`CrossFx.surroundings('friend_up')`)), 'companion level-up fx not hearts')
    await c.advance(12500)
    assert(c.state().pose !== 'happy', `chat look not reverted: ${c.state().pose}`)
    c.run(`chat('亂寫的', 'nope')`)
    assert(c.state().pose !== 'nope', 'unknown look applied')
    assert(!c.errors.length, `page errors: ${JSON.stringify(c.errors)}`)
  }],
  ['friendship_cowork_cofinish_pats', async e => {
    await multiOn(e, 'claude')
    e.run(`setForeground({ kind: 'ai', character: 'claude', client: 'claude-desktop' })`)
    e.run(`setSessions('claude', csess(['d1','writing','claude-desktop'])); setSessions('gpt', csess(['s1','writing','codex']))`)
    await e.advance(100)
    assert(lastCompanions(e).length === 1, `precondition: ${JSON.stringify(lastCompanions(e))}`)
    assert(friendStore(e)['claude+gpt']?.points === 2, `cowork: ${JSON.stringify(friendStore(e))}`)
    await e.advance(30000)
    assert(friendStore(e)['claude+gpt'].points === 2, 'cowork counted twice within 10 minutes')
    // 前後腳幹完（5 分鐘內）
    e.run(`setSessions('gpt', csess(['s1','happy','codex','Stop']))`)
    await e.advance(60000)
    e.run(`setSessions('claude', csess(['d1','happy','claude-desktop','Stop']))`)
    await e.advance(100)
    assert(friendStore(e)['claude+gpt'].points === 4, `cofinish: ${JSON.stringify(friendStore(e))}`)
    // 5 分鐘內分別摸了兩隻（額外那隻由外殼轉 notePat，主桌寵是自己被點）
    e.run(`notePat('gpt')`)
    await e.advance(1000)
    e.run(`handleClick('pat')`)
    await e.advance(100)
    assert(friendStore(e)['claude+gpt'].points === 6, `pats: ${JSON.stringify(friendStore(e))}`)
    // 同角色不算、只有一隻時不記
    e.run(`notePat('claude')`)
    assert(Object.keys(friendStore(e)).length === 1, `extra pairs: ${JSON.stringify(friendStore(e))}`)
  }],
  ['cofinish_same_pair_not_repeated', async e => {
    // 前後腳幹完記過一次後，這一對的「幹完時間」清掉：同一對在 5 分鐘內不能再靠一個人幹完反覆 +2
    await multiOn(e, 'claude')
    e.run(`setForeground({ kind: 'ai', character: 'claude', client: 'claude-desktop' })`)
    e.run(`setSessions('claude', csess(['d1','writing','claude-desktop'])); setSessions('gpt', csess(['s1','writing','codex']))`)
    await e.advance(100)
    const base = friendStore(e)['claude+gpt'].points
    e.run(`setSessions('gpt', csess(['s1','happy','codex','Stop']))`)
    await e.advance(30000)
    e.run(`setSessions('claude', csess(['d1','happy','claude-desktop','Stop']))`)
    await e.advance(100)
    assert(friendStore(e)['claude+gpt'].points === base + 2, `cofinish: ${JSON.stringify(friendStore(e))}`)
    e.run(`setSessions('gpt', csess(['s1','writing','codex']))`)
    await e.advance(30000)
    e.run(`setSessions('gpt', csess(['s1','happy','codex','Stop']))`)
    await e.advance(100)
    assert(friendStore(e)['claude+gpt'].points === base + 2, `cofinish repeated: ${JSON.stringify(friendStore(e))}`)
  }],
  ['friendship_rows_sent_after_init', async e => {
    // 重啟後開關關著：主桌寵頁面 init 完把存著的友誼交一次給外殼（設置頁顯示灰的列表）；額外那隻不發
    const seeded = page => page.run(`localStorage.setItem('deskpet-lite-friendship', JSON.stringify(Friendship.award({}, 'claude', 'gpt', 'cofinish', Date.now())))`)
    const f = makePage()
    seeded(f)
    f.run(`init(${JSON.stringify(manifest())})`)
    await f.advance(1000)
    const sent = f.msgs().filter(m => 'friendship' in m)
    assert(sent.length === 1 && sent[0].friendship.length === 1 && sent[0].friendship[0].label.includes('Claude'), `main: ${JSON.stringify(sent)}`)
    f.run(`init(${JSON.stringify(manifest())})`)   // 換衣服時外殼會重新 init：不重複發
    await f.advance(1000)
    assert(f.msgs().filter(m => 'friendship' in m).length === 1, `re-sent on re-init: ${JSON.stringify(f.msgs())}`)
    const g = makePage()   // 存儲是空的：不發
    g.run(`init(${JSON.stringify(manifest())})`)
    await g.advance(1000)
    assert(!g.msgs().some(m => 'friendship' in m), `empty store sent: ${JSON.stringify(g.msgs())}`)
    const c = makePage()
    seeded(c)
    c.run(`setRole('companion', { id: 'gpt@codex', key: 'gpt@codex', character: 'gpt', client: 'codex', label: '' })`)
    c.run(`init(${JSON.stringify(manifest())})`)
    await c.advance(1000)
    assert(!c.msgs().some(m => 'friendship' in m), `companion sent friendship: ${JSON.stringify(c.msgs())}`)
  }],
  ['friendship_backup_restore', async e => {
    // 外殼載入完先交回 friendship.json：網頁的存儲被清掉了也能找回；init 發的友誼行就是並好的；記賬時每次都交一份給外殼存
    const rec = points => ({ points, day: '2026-01-01', today: 0, lastCowork: 0 })
    const f = makePage()
    f.run(`restoreFriendship(${JSON.stringify({ 'claude+gpt': rec(105) })})`)
    assert(friendStore(f)['claude+gpt'].points === 105, `not restored: ${JSON.stringify(friendStore(f))}`)
    assert(!f.msgs().some(m => 'friendshipStore' in m), `echoed an unchanged backup: ${JSON.stringify(f.msgs())}`)
    f.run(`init(${JSON.stringify(manifest())})`)
    await f.advance(1000)
    const rows = f.msgs().filter(m => 'friendship' in m)
    assert(rows.length === 1 && rows[0].friendship[0].hearts === 4, `rows: ${JSON.stringify(rows)}`)
    f.run(`friendAward([['claude', 'gpt']], 'pats')`)
    const backups = f.msgs().filter(m => 'friendshipStore' in m)
    assert(backups.length === 1 && backups[0].friendshipStore['claude+gpt'].points === 107, `backup: ${JSON.stringify(backups)}`)
    // 網頁這邊比備份新（或備份沒有）：回寫一次讓備份跟上；沒有備份、網頁也是空的：不發
    const g = makePage()
    g.run(`localStorage.setItem('deskpet-lite-friendship', ${JSON.stringify(JSON.stringify({ 'claude+gpt': rec(50) }))})`)
    g.run(`restoreFriendship(${JSON.stringify({ 'claude+gpt': rec(20) })})`)
    const up = g.msgs().filter(m => 'friendshipStore' in m)
    assert(up.length === 1 && up[0].friendshipStore['claude+gpt'].points === 50 && friendStore(g)['claude+gpt'].points === 50, `stale backup: ${JSON.stringify(up)}`)
    const h = makePage()
    h.run('restoreFriendship(null)')
    assert(!h.msgs().some(m => 'friendshipStore' in m) && !h.run(`localStorage.getItem('deskpet-lite-friendship')`), 'empty restore wrote something')
  }],
  ['companion_first_character_gets_entrance', async e => {
    // 額外那隻的角色正好是清單裡排第一的（claude）：init 不能先悄悄換上她，讓外殼的 setCharacter 成了空操作、沒有噗和招呼
    const c = makePage()
    c.run(`setRole('companion', { id: 'claude@claude-cli', key: 'claude@claude-cli', character: 'claude', client: 'claude-cli', label: '' })`)
    c.run(`var __poofs = 0; { const p = $('poof'), add = p.classList.add.bind(p.classList); p.classList.add = (...a) => { if (a.includes('go')) __poofs++; return add(...a) } }`)
    c.run(`init(${JSON.stringify(manifest())}); setCharacter('claude')`)
    await c.advance(1000)
    assert(c.state().charId === 'claude', `charId: ${c.state().charId}`)
    assert(c.run('__poofs') >= 1, 'no poof for the first character')
    assert(c.says().some(x => x.line === 'Claude hello'), `no greeting: ${JSON.stringify(c.says())}`)
    assert(!c.errors.length, `page errors: ${JSON.stringify(c.errors)}`)
  }],
  ['gather_entrance_is_uniform', async e => {
    // 集合來的（id 是 <角色>@gather，重號的帶 #n）：不管哪個角色、招呼冷卻沒冷卻，都演同一個得意動作、說「（名字）到！」；
    // 幹活來的照舊說自己的招呼
    for (const [id, ch, name] of [['claude@gather', 'claude', 'Claude'], ['gpt@gather#2', 'gpt', 'GPT']]) {
      const c = makePage()
      c.run(`setRole('companion', { id: '${id}', key: '${ch}@gather', character: '${ch}', client: null, label: '' })`)
      c.run(`init(${JSON.stringify(manifest())}); setCharacter('${ch}')`)
      await c.advance(1000)
      assert(c.says().some(x => x.line === `${name}到！`), `${id} says: ${JSON.stringify(c.says())}`)
      assert(c.state().pose === 'proud', `${id} pose: ${c.state().pose}`)
      await c.advance(7000)
      assert(c.state().pose === 'idle', `${id} did not settle: ${c.state().pose}`)
      assert(!c.errors.length, `page errors: ${JSON.stringify(c.errors)}`)
    }
    // 畫了舉手答到的專屬圖（roll_call）就用它
    const r = makePage(), m = manifest()
    m.characters.claude.poses.roll_call = m.characters.claude.poses.idle
    r.run(`setRole('companion', { id: 'claude@gather', key: 'claude@gather', character: 'claude', client: null, label: '' })`)
    r.run(`init(${JSON.stringify(m)}); setCharacter('claude')`)
    await r.advance(1000)
    assert(r.state().pose === 'roll_call', `roll_call pose: ${r.state().pose}`)
    await r.advance(7000)
    assert(r.state().pose === 'idle', `roll_call did not settle: ${r.state().pose}`)
    const w = makePage()
    w.run(`setRole('companion', { id: 'claude@claude-cli', key: 'claude@claude-cli', character: 'claude', client: 'claude-cli', label: '' })`)
    w.run(`init(${JSON.stringify(manifest())}); setCharacter('claude')`)
    await w.advance(1000)
    assert(!w.says().some(x => x.line.endsWith('到！')), `work pet says: ${JSON.stringify(w.says())}`)
  }],
  ['send_home_prefers_window_id', async e => {
    // 窗口 id 和別的那隻的 key 撞了（集合接管後 id 留著舊 key）：先按 id 認
    await multiOn(e, 'gpt')
    e.run(`var __sent = []; { const sh = Companions.sendHome; Companions.sendHome = (s, k, t) => { __sent.push(k); return sh(s, k, t) } }`)
    e.run(`companionsState = { pets: [
      { id: 'claude@claude-cli#2', key: 'claude@claude-cli', character: 'claude', client: 'claude-cli', via: 'work', quota: false },
      { id: 'claude@claude-cli', key: 'claude@claude-desktop', character: 'claude', client: 'claude-desktop', via: 'gather', quota: true },
    ], awaySince: null, idleSince: {}, sentHome: {}, gatherKeys: {} }`)
    e.run(`sendHome('claude@claude-cli')`)
    assert(JSON.stringify(e.run('__sent')) === '["claude@claude-desktop"]', `sent home: ${JSON.stringify(e.run('__sent'))}`)
  }],
  ['open_mode_program_open_shows_pet', async e => {
    // 「AI 程序開著就在」：Claude 桌面開著、還沒會話 → 冒一隻 Claude；關掉 → 她走
    await multiOn(e, 'gpt')
    e.run(`setMultiPets({ on: true, rest: 'open', mainPet: '' }); setRunning(['claude@claude-desktop', 'gpt@claude-desktop'])`)
    await e.advance(100)
    const list = lastCompanions(e)
    assert(list && list.length === 1 && list[0].key === 'claude@claude-desktop' && list[0].character === 'claude', `companions: ${JSON.stringify(companionLists(e))}`)
    e.run(`setRunning([])`)
    await e.advance(6000)
    assert(!(lastCompanions(e) || []).some(p => p.key === 'claude@claude-desktop'), `still there after close: ${JSON.stringify(companionLists(e))}`)
  }],
  ['gather_answers_present_pet', async e => {
    // 已經站著的那隻（程序開著就在）：集合時不另開，叫她就地答到；解散時她不走
    await multiOn(e, 'gpt')
    e.run(`setMultiPets({ on: true, rest: 'open', mainPet: '' }); setRunning(['claude@claude-desktop', 'gpt@claude-desktop'])`)
    await e.advance(100)
    const id = lastCompanions(e)[0].id
    e.run(`gather()`)
    await e.advance(20000)
    const calls = e.msgs().filter(m => m.companionCall?.fn === 'answerRoll')
    assert(calls.length === 1 && calls[0].companionCall.id === id, `answerRoll: ${JSON.stringify(calls)}`)
    assert(lastCompanions(e).filter(p => p.character === 'claude').length === 1, `claude twice: ${JSON.stringify(lastCompanions(e))}`)
    const leaves = () => e.msgs().filter(m => m.companionLeave === id).length
    e.run(`dismiss()`)
    await e.advance(20000)
    assert(leaves() === 0, 'open-program pet left on dismiss')
    assert(lastCompanions(e).length === 1 && lastCompanions(e)[0].id === id, `after dismiss: ${JSON.stringify(lastCompanions(e))}`)
  }],
  ['switch_main_swaps_with_companion', async e => {
    // 主桌寵 Claude、叫出來的 GPT 在場；主桌寵換成 GPT → 那隻同一個窗口就地換成 Claude，不說 bye、不併排兩隻 GPT，之後也不另冒 Claude
    await multiOn(e, 'claude')
    e.run(`callCompanion('gpt')`)
    await e.advance(3000)
    assert(JSON.stringify(lastCompanions(e).map(p => p.id + '/' + p.character)) === '["gpt@gather/gpt"]', `before: ${JSON.stringify(lastCompanions(e))}`)
    const n = companionLists(e).length
    e.run(`setCharacter('gpt')`)
    await e.advance(50)
    const first = companionLists(e)[n]
    assert(first && first.length === 1 && first[0].id === 'gpt@gather' && first[0].character === 'claude', `first list after switch: ${JSON.stringify(companionLists(e).slice(n))}`)
    await e.advance(20000)
    assert(!e.msgs().some(m => m.companionLeave), `left: ${JSON.stringify(e.msgs().filter(m => m.companionLeave))}`)
    assert(JSON.stringify(lastCompanions(e).map(p => p.id + '/' + p.character)) === '["gpt@gather/claude"]', `after: ${JSON.stringify(lastCompanions(e))}`)
    assert(e.run(`JSON.stringify(gathered)`) === '["claude"]', `gathered: ${e.run(`JSON.stringify(gathered)`)}`)
    // 換回 Claude：再對調回來
    e.run(`setCharacter('claude')`)
    await e.advance(2000)
    assert(JSON.stringify(lastCompanions(e).map(p => p.id + '/' + p.character)) === '["gpt@gather/gpt"]', `back: ${JSON.stringify(lastCompanions(e))}`)
    assert(!e.errors.length, `page errors: ${JSON.stringify(e.errors)}`)
  }],
  ['yield_fades_page', async e => {
    // 外殼調 setYield：整頁變透明（html.yield），再調一次回來
    e.run(`setYield(true)`)
    assert(e.run(`document.documentElement.classList.contains('yield')`) === true, 'yield on')
    e.run(`setYield(false)`)
    assert(e.run(`document.documentElement.classList.contains('yield')`) === false, 'yield off')
    assert(!e.errors.length, `page errors: ${JSON.stringify(e.errors)}`)
  }],
  ['feedback_diagnose_pets', async e => {
    // 反饋「幾隻桌寵不對」附的狀態：網頁算出的那幾只、外殼交來的窗口、開著的程序都在，能 JSON 化
    await multiOn(e, 'claude')
    e.run(`callCompanion('gpt')`)
    await e.advance(3000)
    e.run(`setRunning(['gpt@codex', 'claude@codex'])`)
    const d = JSON.parse(e.run(`JSON.stringify(diagnosePets([{ id: 'gpt@gather', character: 'gpt' }]))`))
    assert(d.on === true && d.main === 'claude', `head: ${JSON.stringify(d)}`)
    assert(JSON.stringify(d.pets.map(p => p.id + '/' + p.character + '/' + p.via)) === '["gpt@gather/gpt/gather"]', `pets: ${JSON.stringify(d.pets)}`)
    assert(JSON.stringify(d.running) === '["codex"]' && d.characterOf.codex, `running: ${JSON.stringify(d)}`)
    assert(JSON.stringify(d.gathered) === '["gpt"]' && d.windows.length === 1, `rest: ${JSON.stringify(d)}`)
    assert(!e.errors.length, `page errors: ${JSON.stringify(e.errors)}`)
  }],
  ['gather_answers_called_pet', async e => {
    // 先「叫她出來」一隻，再集合：她不另開，輪到她時就地答到，別的照常一隻只來
    await multiOn(e, 'claude')
    e.run(`callCompanion('gpt')`)
    await e.advance(3000)
    const id = lastCompanions(e)[0].id
    e.run(`gather()`)
    await e.advance(20000)
    const calls = e.msgs().filter(m => m.companionCall?.fn === 'answerRoll')
    assert(calls.length === 1 && calls[0].companionCall.id === id, `answerRoll: ${JSON.stringify(calls)}`)
    const list = lastCompanions(e)
    assert(list.filter(p => p.character === 'gpt').length === 1 && list.length > 1, `list: ${JSON.stringify(list)}`)
  }],
  ['companion_answer_roll', async e => {
    const c = await rolePage('companion')
    c.run(`setCharacter('gpt', true)`)
    await c.advance(1000)
    c.run(`answerRoll()`)
    assert(c.state().bubble === c.run(`char().name`) + '到！', `bubble: ${c.state().bubble}`)
    assert(['roll_call', 'proud'].includes(c.state().pose), `pose: ${c.state().pose}`)
  }],
  ['open_mode_remembers_host_character', async e => {
    // Cursor 裡上次用的是 GPT：會話沒了、Cursor 還開著 → 出 GPT；記在 localStorage 裡
    await multiOn(e, 'claude')
    e.run(`setMultiPets({ on: true, rest: 'open', mainPet: '' }); setSessions('gpt', csess(['s1','writing','cursor']))`)
    await e.advance(100)
    assert(JSON.parse(e.run(`localStorage.getItem('deskpet-lite-client-characters')`)).cursor === 'gpt', 'cursor → gpt not remembered')
    e.run(`setSessions('gpt', '{}'); setRunning(['claude@cursor', 'gpt@cursor'])`)
    await e.advance(100)
    const list = lastCompanions(e)
    assert(list && list.length === 1 && list[0].key === 'gpt@cursor', `companions: ${JSON.stringify(companionLists(e))}`)
  }],
  ['multi_off_untouched', async e => {
    // 開關關著：會話、按客戶端的狀態、前臺、集合都來了，也不發任何多桌寵消息，主桌寵照舊演
    e.run(`setSessions('gpt', csess(['s1','writing','codex'])); setSessions('claude', csess(['c1','reading','claude-cli']))`)
    e.run(`setForeground({ kind: 'terminal' }); setRunning(['claude@claude-desktop'])`)
    e.run(`applyClientState('gpt', 'codex', { pose: 'reading', event: 'PreToolUse', ts: Date.now() / 1000 })`)
    await e.advance(500)
    assert(e.state().pose !== 'reading', 'applyClientState played while the switch is off')
    e.run(`hook('gpt','writing','PreToolUse')`)
    await e.advance(3000)
    assert(e.state().pose === 'writing', `main pet ignores her own work: ${e.state().pose}`)
    assert(e.run(`playEgg(true)`) === true, 'egg blocked while the switch is off')
    e.run(`notePat('claude'); handleClick('pat')`)
    await e.advance(60000)
    assert(multiMsgs(e).length === 0, `multi-pet messages while off: ${JSON.stringify(multiMsgs(e))}`)
    assert(!e.run(`localStorage.getItem('deskpet-lite-friendship')`), 'friendship recorded with a single pet')
  }],
  ['main_emits_companion_for_codex', async e => {
    await multiOn(e, 'claude')
    e.run(`setForeground({ kind: 'ai', character: 'claude', client: 'claude-desktop' })`)
    e.run(`setSessions('claude', csess(['c1','idle','claude-desktop','SessionStart'])); setSessions('gpt', csess(['s1','writing','codex']))`)
    await e.advance(100)
    const list = lastCompanions(e)
    assert(list && list.length === 1, `companions: ${JSON.stringify(companionLists(e))}`)
    const p = list[0]
    assert(p.id === 'gpt@codex' && p.key === 'gpt@codex' && p.character === 'gpt' && p.client === 'codex' && p.quota === true && p.label === '',
      `entry: ${JSON.stringify(p)}`)
    assert(e.state().charId === 'claude', 'main pet switched to GPT')
    // Codex 幹完了，你切到瀏覽器：1 分鐘後她走（companionLeave），列表變空
    e.run(`setSessions('gpt', csess(['s1','happy','codex','Stop'])); setForeground({ kind: 'other' })`)
    await e.advance(70000)
    assert(e.msgs().some(m => m.companionLeave === 'gpt@codex'), `no companionLeave: ${JSON.stringify(multiMsgs(e))}`)
    assert(lastCompanions(e).length === 0, `still listed: ${JSON.stringify(lastCompanions(e))}`)
    // 列表沒變時不重複發
    const n = companionLists(e).length
    await e.advance(30000)
    assert(companionLists(e).length === n, 'unchanged list was re-sent')
  }],
  ['main_plays_only_claimed_client', async e => {
    await multiOn(e, 'claude')
    e.run(`setForeground({ kind: 'ai', character: 'claude', client: 'claude-desktop' })`)
    e.run(`setSessions('claude', csess(['d1','thinking','claude-desktop'],['c1','writing','claude-cli']))`)
    await e.advance(3000)
    let s = e.state()
    assert(!s.multi && s.cards === 0, `main juggles the other client's sessions: ${JSON.stringify(s)}`)
    const list = lastCompanions(e)
    assert(list.length === 1 && list[0].key === 'claude@claude-cli' && list[0].label === '終端' && list[0].quota === false,
      `companions: ${JSON.stringify(list)}`)
    e.run(`applyClientState('claude', 'claude-cli', { pose: 'running', event: 'PreToolUse', ts: Date.now() / 1000 })`)
    e.run(`applyCharState('claude', { pose: 'running', event: 'PreToolUse', ts: Date.now() / 1000 })`)   // 舊的按角色那份：被終端那隻寫過
    await e.advance(3000)
    assert(e.state().pose !== 'running', `main played the terminal client: ${e.state().pose}`)
    e.run(`applyClientState('claude', 'claude-desktop', { pose: 'reading', event: 'PreToolUse', ts: Date.now() / 1000 })`)
    await e.advance(3000)
    assert(e.state().pose === 'reading', `main ignores her claimed client: ${e.state().pose}`)
  }],
  ['unknown_model_current_played_by_main', async e => {
    // 多模型宿主裡沒有對應角色的模型（current-state.json）：開關開著、主桌寵的角色已有按客戶端的狀態時也由主桌寵演（設計第一節）
    await multiOn(e, 'claude')
    e.run(`setForeground({ kind: 'ai', character: 'claude', client: 'claude-desktop' })`)
    e.run(`setSessions('claude', csess(['d1','idle','claude-desktop']))`)
    e.run(`applyClientState('claude', 'claude-desktop', { pose: 'idle', event: 'Stop', ts: Date.now() / 1000 })`)
    await e.advance(3000)
    e.run(`applyCharState('current', { pose: 'writing', event: 'PreToolUse', ts: Date.now() / 1000 })`)
    await e.advance(500)
    assert(e.state().pose === 'writing', `current swallowed with the switch on: ${e.state().pose}`)
  }],
  ['current_sessions_no_extra_pet', async e => {
    // 開關開著：current 會話（client 是 cursor）不算主桌寵角色的另一個客戶端，不冒一隻永遠沒狀態的；由主桌寵演
    await multiOn(e, 'claude')
    e.run(`setForeground({ kind: 'ai', character: 'claude', client: 'claude-desktop' })`)
    e.run(`setSessions('claude', csess(['d1','writing','claude-desktop'])); setSessions('current', csess(['x1','reading','cursor']))`)
    await e.advance(3000)
    assert((lastCompanions(e) || []).length === 0, `extra pet for current: ${JSON.stringify(lastCompanions(e))}`)
    const s = e.state()
    assert(s.multi && s.cards === 2, `main does not show current sessions: ${JSON.stringify(s)}`)
  }],
  ['no_client_files_fallback', async e => {
    // 舊鉤子：會話沒有 client、沒有 @ 狀態文件 → 只有一隻 Claude，主桌寵照舊按 <角色>-state.json 演（Review Focus 1）
    await multiOn(e, 'claude')
    e.run(`setSessions('claude', sess(['c1','writing'])); hook('claude','writing','PreToolUse')`)
    await e.advance(3000)
    assert(e.state().pose === 'writing', `main does not play the old state: ${e.state().pose}`)
    assert((lastCompanions(e) || []).length === 0, `extra Claude appeared: ${JSON.stringify(lastCompanions(e))}`)
  }],
  ['egg_blocked_with_companions', async e => {
    await multiOn(e, 'gpt')
    e.run(`setSessions('claude', csess(['c1','writing','claude-cli']))`)
    await e.advance(500)
    assert(lastCompanions(e).length === 1, `precondition: ${JSON.stringify(lastCompanions(e))}`)
    assert(e.msgs().some(m => m.eggAllowed === false), 'no eggAllowed:false')
    assert(e.run(`playEgg(true)`) === false, 'egg played next to a companion')
    // 只剩主桌寵：彩蛋照舊；正演著時冒出額外那隻：彩蛋收掉、換回原來的角色
    const f = await fresh()
    await multiOn(f, 'gpt')
    assert(f.run(`playEgg(true)`) === true, 'egg blocked with nobody around')
    await f.advance(3000)
    assert(f.state().egg, 'egg not playing')
    f.run(`setSessions('claude', csess(['c1','writing','claude-cli']))`)
    await f.advance(1500)
    const s = f.state()
    assert(!s.egg && s.charId === 'gpt' && s.caption === 'GPT' && !s.stageHidden, `egg not ended: ${JSON.stringify(s)}`)
    assert(f.msgs().some(m => m.eggAllowed === false), 'no eggAllowed:false')
    assert(!f.errors.length, `page errors: ${JSON.stringify(f.errors)}`)
  }],
  ['reload_resends_full_list', async e => {
    await multiOn(e, 'claude', `setSessions('gpt', csess(['s1','writing','codex']))`)
    assert(lastCompanions(e).length === 1, `precondition: ${JSON.stringify(companionLists(e))}`)
    // 頁面重載（Windows 渲染重啟）：新頁面，外殼重新交一遍；第一次 companions 就是完整列表，沒有先發一個空的
    const f = await fresh()
    f.run(`setCharacter('claude', true)`)
    await f.advance(1000)
    f.run(`setRole('main'); setMultiPets({ on: true, rest: 'auto', mainPet: '' })`)
    await f.advance(300)
    f.run(`setSessions('gpt', csess(['s1','writing','codex'])); setForeground({ kind: 'ai', character: 'claude', client: 'claude-desktop' })`)
    await f.advance(3000)
    assert(f.msgs().some(m => m.eggAllowed === false), 'reloaded page did not re-send eggAllowed')
    const lists = companionLists(f)
    assert(lists.length >= 1 && lists[0].length === 1 && lists[0][0].id === 'gpt@codex', `first list after reload: ${JSON.stringify(lists)}`)
    // 列表沒變也會定時算一次，但不重複發
    await f.advance(20000)
    assert(companionLists(f).length === 1, `re-sent: ${JSON.stringify(companionLists(f))}`)
  }],
  ['call_one_companion', async e => {
    // 「叫她出來」：多桌寵開關關著也能叫；只叫來這一個，算集合（菜單顯示「解散」），一起在場攢好感
    e.run(`setRole('main'); pageHidden = false`)   // 在場要看得見（測試頁默認按看不見跑，見 friendship_together_ten_minutes）
    assert(e.run(`callCompanion('claude')`) === true, 'call refused')
    await e.advance(2000)
    let list = lastCompanions(e)
    assert(list && list.length === 1 && list[0].character === 'claude' && list[0].id === 'claude@gather', `called: ${JSON.stringify(list)}`)
    assert(lastGathering(e) === true, 'not marked as gathering')
    assert(e.run(`callCompanion('claude')`) === false, 'called the same one twice')
    assert(e.run(`callCompanion('gpt')`) === false, 'called the main pet')
    assert(e.run(`callCompanion('egg-gpt')`) === false, 'called an egg')
    await e.advance(11 * 60 * 1000)
    const store = JSON.parse(e.run(`localStorage.getItem('deskpet-lite-friendship')`) || '{}')
    assert(store['claude+gpt']?.points > 0, `no friendship while called out: ${JSON.stringify(store)}`)
    // 讓她先回去：走掉、不再算集合
    e.run(`sendHome('claude@gather')`)
    await e.advance(2000)
    assert(lastCompanions(e).length === 0 && lastGathering(e) === false, `still here: ${JSON.stringify(multiMsgs(e).slice(-2))}`)
  }],
  ['called_companions_come_back_after_restart', async e => {
    // 叫出來 / 集合來的記在 deskpet-lite-gathered：重啟（新頁面、同一份存儲）後一隻接一隻再叫回來；送走的不回來
    e.run(`setRole('main')`)
    e.run(`callCompanion('claude'); callCompanion('grok')`)
    await e.advance(2000)
    e.run(`sendHome('grok@gather')`)
    await e.advance(2000)
    const saved = e.run(`localStorage.getItem('deskpet-lite-gathered')`)
    assert(saved === '["claude"]', `saved: ${saved}`)
    const f = makePage()
    f.run(`localStorage.setItem('deskpet-lite-gathered', ${JSON.stringify(saved)})`)
    f.run(`init(${JSON.stringify(manifest())}); setCharacter('gpt', true)`)
    await f.advance(4000)
    const list = lastCompanions(f)
    assert(list && list.length === 1 && list[0].character === 'claude', `after restart: ${JSON.stringify(list)}`)
    f.run(`init(${JSON.stringify(manifest())})`)   // 換衣服時外殼重新 init：不重複叫
    await f.advance(4000)
    assert(lastCompanions(f).length === 1, `re-init called again: ${JSON.stringify(lastCompanions(f))}`)
    f.run('dismiss()')
    await f.advance(3000)
    assert(f.run(`localStorage.getItem('deskpet-lite-gathered')`) === '[]', 'dismiss did not clear the saved list')
  }],
  ['gather_prepares_before_arriving', async e => {
    // Windows 外殼說能預開（setShellPrepares）：集合先交要來的角色讓外殼在屏幕外開好，備好了才一隻只登場；
    // 外殼一直不回（崩了、老版本）就等 5 秒照常來。macOS 不說：照舊直接來（gather_staggered 測）
    await multiOn(e, 'gpt')
    e.run(`setShellPrepares(true); gather()`)
    const prep = e.msgs().filter(m => 'companionsPrepare' in m)
    assert(prep.length === 1 && prep[0].companionsPrepare.characters.includes('claude') && !prep[0].companionsPrepare.characters.includes('gpt'), `prepare: ${JSON.stringify(prep)}`)
    assert(e.state().bubble === 'GPT到！', `main did not answer first: ${e.state().bubble}`)
    assert(lastGathering(e) === true, 'menu would not show 解散 while preparing')
    await e.advance(3000)
    assert(!(lastCompanions(e) || []).length, `arrived before prepared: ${JSON.stringify(lastCompanions(e))}`)
    e.run(`companionsPrepared(${prep[0].companionsPrepare.batch})`)
    await e.advance(100)
    assert(lastCompanions(e).length === 1, `first did not arrive right after prepared: ${JSON.stringify(lastCompanions(e))}`)
    await e.advance(1000)
    assert(lastCompanions(e).length === 2, `not one per second: ${JSON.stringify(lastCompanions(e))}`)
    e.run(`companionsPrepared(${prep[0].companionsPrepare.batch})`)   // 重複回：不重新排一遍
    await e.advance(10000)
    const n = prep[0].companionsPrepare.characters.length
    assert(lastCompanions(e).length === n, `expected ${n}: ${JSON.stringify(lastCompanions(e))}`)
    // 叫一隻：外殼不回也照樣來（等滿 5 秒）
    e.run(`dismiss()`)
    await e.advance(15000)
    assert(lastCompanions(e).length === 0, 'dismiss')
    e.run(`callCompanion('claude')`)
    await e.advance(4000)
    assert(!lastCompanions(e).length, 'called one arrived before the timeout')
    await e.advance(1500)
    assert(lastCompanions(e).length === 1 && lastCompanions(e)[0].character === 'claude', `timeout fallback: ${JSON.stringify(lastCompanions(e))}`)
    // 備著的時候解散：那批作廢，備好了也不來
    e.run(`dismiss()`)
    await e.advance(3000)
    e.run(`gather()`)
    const b2 = e.msgs().filter(m => 'companionsPrepare' in m).slice(-1)[0].companionsPrepare.batch
    e.run(`dismiss()`)
    e.run(`companionsPrepared(${b2})`)
    await e.advance(8000)
    assert(!lastCompanions(e).length, `cancelled batch still arrived: ${JSON.stringify(lastCompanions(e))}`)
  }],
  ['parked_companion_waits_then_arrives', async e => {
    // 屏幕外備著的那隻：悄悄換上、整頁藏著、不說話；arriveNow 才噗一下出來答到
    const c = makePage()
    c.run(`setRole('companion', { id: 'claude@gather', key: 'claude@gather', character: 'claude', client: null, label: '', parked: true })`)
    c.run(`init(${JSON.stringify(manifest())})`)
    await c.advance(1000)
    assert(c.run(`document.body.classList.contains('parked')`) === true, 'parked page not hidden')
    assert(c.state().charId === 'claude' && c.state().bubble === '', `parked spoke: ${JSON.stringify(c.state())}`)
    c.run(`setRole('companion', { id: 'claude@gather', key: 'claude@gather', character: 'claude', client: null, label: '' }); arriveNow()`)
    assert(c.run(`document.body.classList.contains('parked')`) === false, 'still hidden after arriveNow')
    await c.advance(500)
    assert(c.state().bubble === 'Claude到！' && !c.state().stageHidden, `arrival: ${JSON.stringify(c.state())}`)
    c.run(`arriveNow()`)   // 已經出來了：不再噗一次
    await c.advance(500)
    assert(!c.state().stageHidden, 'second arriveNow hid her')
  }],
  ['gather_staggered', async e => {
    await multiOn(e, 'gpt')
    e.run(`gather()`)
    // 主桌寵自己也答到（舉手的圖沒有就用 proud）
    assert(e.state().bubble === 'GPT到！' && ['roll_call', 'proud'].includes(e.state().pose), `main roll call: ${e.state().bubble} ${e.state().pose}`)
    await e.advance(10)
    let list = lastCompanions(e)
    assert(list.length === 1, `first one: ${JSON.stringify(list)}`)
    await e.advance(1000)
    list = lastCompanions(e)
    const chars = list.map(p => p.character)
    assert(list.length === 2 && chars.includes('claude') && chars.includes('grok'), `after 1s: ${JSON.stringify(list)}`)
    assert(!chars.includes('gpt') && !chars.includes('egg-gpt'), `main / egg summoned: ${JSON.stringify(list)}`)
    assert(list.every(p => p.id === p.character + '@gather'), `ids: ${JSON.stringify(list)}`)
    assert(lastGathering(e) === true, `gathering while gathered: ${JSON.stringify(multiMsgs(e).slice(-1))}`)
    assert(e.msgs().filter(m => 'companions' in m).every(m => typeof m.gathering === 'boolean'), `shape: ${JSON.stringify(multiMsgs(e))}`)
    // 集合來的 Claude 收編了幹活的終端：key 換成那個客戶端，id 不變（外殼按 id 認窗口）
    e.run(`setSessions('claude', csess(['c1','writing','claude-cli']))`)
    await e.advance(100)
    const c = lastCompanions(e).find(p => p.character === 'claude')
    assert(c && c.id === 'claude@gather' && c.key === 'claude@claude-cli', `adopted: ${JSON.stringify(lastCompanions(e))}`)
    // 解散：Grok 說 bye 走；Claude 收編的終端還在幹活，她不走、不重新冒，窗口 id 不變
    e.run(`dismiss()`)
    await e.advance(3000)
    const leaves = e.shellMsgs.filter(x => 'companionLeave' in x.msg)
    assert(leaves.length === 1 && leaves[0].msg.companionLeave === 'grok@gather', `dismiss: ${JSON.stringify(leaves)}`)
    const after = lastCompanions(e)
    assert(after.length === 1 && after[0].id === 'claude@gather' && after[0].key === 'claude@claude-cli', `left over: ${JSON.stringify(after)}`)
    // 解散完：留下的是幹活那隻，不算集合了（列表沒變也要告訴外殼 gathering 變 false）
    assert(lastGathering(e) === false, `gathering after dismiss: ${JSON.stringify(multiMsgs(e).slice(-3))}`)
  }],
  ['window_ids_stay_unique', async e => {
    // 幹活冒出來的 Claude 終端那隻被集合接管（id 還是 claude@claude-cli）→ 終端會話結束退回沒收編 → 收編桌面 →
    // 終端又開新會話冒出新的一隻：新那隻的 id 不能和她撞
    await multiOn(e, 'gpt')
    e.run(`setSessions('claude', csess(['c1','writing','claude-cli']))`)
    await e.advance(100)
    e.run(`gather()`)
    await e.advance(1500)
    e.run(`setSessions('claude', {})`)
    await e.advance(100)
    e.run(`setSessions('claude', csess(['d1','writing','claude-desktop']))`)
    await e.advance(100)
    e.run(`setSessions('claude', csess(['d1','writing','claude-desktop'],['c2','writing','claude-cli']))`)
    await e.advance(100)
    const list = lastCompanions(e), ids = list.map(p => p.id)
    assert(list.filter(p => p.character === 'claude').length === 2, `claudes: ${JSON.stringify(list)}`)
    assert(new Set(ids).size === ids.length, `duplicate ids: ${JSON.stringify(list)}`)
  }],
  ['multi_on_while_gathered_and_quick_dismiss', async e => {
    // 關著時集合了，再打開開關：不等 1.5 秒熱身，馬上按開著算
    e.run(`gather()`)
    await e.advance(1500)
    const n = companionLists(e).length
    e.run(`setSessions('gpt', csess(['s1','writing','codex'])); setCharacter('claude', true)`)
    await e.advance(1000)
    e.run(`setMultiPets({ on: true, rest: 'auto', mainPet: '' })`)
    assert(companionLists(e).length > n && lastCompanions(e).some(p => p.key === 'gpt@codex'), `no immediate update: ${JSON.stringify(lastCompanions(e))}`)
    // 剛打開、還在熱身時集合又馬上解散：沒有可錯開的，直接收尾（關著時發空列表、eggAllowed 回 true）
    const f = await fresh()
    f.run(`gather(); dismiss()`)
    await f.advance(100)
    f.run(`setMultiPets({ on: true, rest: 'auto', mainPet: '' })`)
    f.run(`gather()`)
    await f.advance(10)
    f.run(`dismiss()`)
    f.run(`setMultiPets({ on: false, rest: 'auto', mainPet: '' })`)
    await f.advance(30000)
    assert(!f.errors.length, `page errors: ${JSON.stringify(f.errors)}`)
    const last = f.msgs().filter(m => 'companions' in m).slice(-1)[0]
    assert(!last || last.companions.length === 0, `left over: ${JSON.stringify(multiMsgs(f))}`)
  }],
  ['gather_while_off', async e => {
    // 集合不受開關限制：開關關著也能叫；只是不冒幹活的那幾只
    e.run(`setCharacter('gpt', true)`)
    await e.advance(1000)
    e.run(`setSessions('grok', csess(['g1','writing','grok'])); gather()`)
    await e.advance(1500)
    let list = lastCompanions(e)
    assert(list && list.length === 2 && list.every(p => p.id.endsWith('@gather')), `gathered: ${JSON.stringify(companionLists(e))}`)
    assert(lastGathering(e) === true, `gathering while off: ${JSON.stringify(multiMsgs(e).slice(-1))}`)
    assert(e.run(`playEgg(true)`) === false, 'egg next to gathered pets')
    // 集合來的 Claude 收編幹活的終端；GPT 主桌寵沒佔著的 codex 不冒
    e.run(`setSessions('claude', csess(['c1','writing','claude-cli'])); setSessions('gpt', csess(['s1','writing','codex']))`)
    await e.advance(100)
    list = lastCompanions(e)
    assert(list.length === 2 && list.find(p => p.character === 'claude').key === 'claude@claude-cli' && !list.some(p => p.character === 'gpt'), `off + work: ${JSON.stringify(list)}`)
    // 解散：都走（開關關著不轉成幹活那隻），列表空了發一次空列表，之後不再發
    e.run(`dismiss()`)
    await e.advance(3000)
    const leaves = e.msgs().filter(m => 'companionLeave' in m).map(m => m.companionLeave)
    assert(leaves.length === 2 && leaves.includes('claude@gather'), `leaves: ${JSON.stringify(leaves)}`)
    assert(lastCompanions(e).length === 0 && e.msgs().filter(m => 'eggAllowed' in m).slice(-1)[0].eggAllowed === true, `after dismiss: ${JSON.stringify(multiMsgs(e))}`)
    assert(lastGathering(e) === false, `gathering after dismiss while off: ${JSON.stringify(multiMsgs(e).slice(-3))}`)
    const n = multiMsgs(e).length
    await e.advance(30000)
    assert(multiMsgs(e).length === n, `messages after dismiss: ${JSON.stringify(multiMsgs(e).slice(n))}`)
    assert(e.run(`playEgg(true)`) === true, 'egg still blocked after dismiss')
  }],
  ['send_home_and_switch_off', async e => {
    await multiOn(e, 'claude', `setSessions('gpt', csess(['s1','writing','codex']))`)
    e.run(`sendHome('gpt@codex')`)
    await e.advance(100)
    assert(e.msgs().some(m => m.companionLeave === 'gpt@codex') && lastCompanions(e).length === 0, `sendHome: ${JSON.stringify(multiMsgs(e))}`)
    e.run(`setSessions('grok', csess(['g1','writing','grok']))`)
    await e.advance(100)
    assert(lastCompanions(e).length === 1, `grok: ${JSON.stringify(lastCompanions(e))}`)
    // 關掉開關：發一次空列表讓外殼全關，之後不再發
    e.run(`setMultiPets({ on: false, rest: 'auto', mainPet: '' })`)
    await e.advance(100)
    assert(lastCompanions(e).length === 0, 'no empty list on switch off')
    const n = multiMsgs(e).length
    e.run(`setSessions('gpt', csess(['s1','writing','codex']))`)
    await e.advance(30000)
    assert(multiMsgs(e).length === n, `messages after switch off: ${JSON.stringify(multiMsgs(e).slice(n))}`)
  }],
  ['quota_celebration_goes_to_the_companion', async e => {
    await multiOn(e, 'claude', `setSessions('gpt', csess(['s1','writing','codex']))`)
    const now = e.clk.now() / 1000
    e.run(`setQuota('gpt', {text:'5h 20%', windows:[{label:'5h', used:80, reset:${now + 3600}}]})`)
    e.run(`setQuota('gpt', {text:'5h 95%', windows:[{label:'5h', used:5, reset:${now + 3600 + 18000}}]})`)
    await e.advance(100)
    const call = e.msgs().find(m => m.companionCall)
    assert(call && call.companionCall.id === 'gpt@codex' && call.companionCall.fn === 'celebrate' && call.companionCall.args[1] === 'reset',
      `companionCall: ${JSON.stringify(multiMsgs(e))}`)
  }],
]
const multiNames = new Set(multiCases.map(c => c[0]))
cases.push(...multiCases)

;(async () => {
  const failures = []
  for (const [name, fn] of cases) {
    const e = await fresh()
    try {
      await fn(e)
      // 開關默認關：沒打開過的場景一條多桌寵消息都不能有
      if (!multiNames.has(name) && multiMsgs(e).length) throw Error(`multi-pet messages with the switch off: ${JSON.stringify(multiMsgs(e))}`)
      if (multiNames.has(name) && e.errors.length) throw Error(`page errors: ${JSON.stringify(e.errors)}`)
    } catch (err) { failures.push({ name, error: err.message }) }
  }
  console.log(JSON.stringify({ file: path.join(WEB, 'index.html'), passed: cases.length - failures.length, failed: failures.length, failures }, null, 2))
  if (failures.length) process.exitCode = 1
})()
