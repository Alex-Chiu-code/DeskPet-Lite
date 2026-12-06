const test = require('node:test')
const assert = require('node:assert/strict')
const { eventTarget, eventSkip, foregroundTarget } = require('../app/web/follow-policy.js')
const characters = ['gpt', 'deepseek', 'claude']
const decide = args => eventTarget({ eventId: 'deepseek', foregroundId: 'gpt', followApps: true, followEvents: true, characters, ...args })

test('Codex 在前臺，WorkBuddy 連續事件和前臺複查不應讓角色來回切換', () => {
  let current = 'gpt'
  const switches = []
  for (let i = 0; i < 5; i++) {
    const target = decide({})
    if (target && target !== current) { current = target; switches.push(target) }
    // Windows 在宿主模型記錄更新時重新檢查仍在前臺的 Codex。
    if (current !== 'gpt') { current = 'gpt'; switches.push(current) }
  }
  assert.deepEqual(switches, [])
})

test('反向也一樣：WorkBuddy 的 DeepSeek 在前臺時，後臺 GPT 不搶角色', () => {
  assert.equal(decide({ foregroundId: 'deepseek', eventId: 'gpt' }), null)
})

test('終端或普通程序在前臺，仍按事件換角色', () => {
  for (const foregroundId of [null, '', 'terminal', 'workbuddy']) {
    assert.equal(decide({ foregroundId }), 'deepseek')
  }
})

test('關閉跟隨前臺後，已識別的 AI 在前臺也允許跟隨事件', () => {
  assert.equal(decide({ followApps: false }), 'deepseek')
})

test('關閉跟隨事件、current 通道及未知角色不會自動切換', () => {
  assert.equal(decide({ followEvents: false }), null)
  for (const eventId of [null, '', 'current', 'unknown']) assert.equal(decide({ eventId }), null)
})

test('多桌寵打開時，跟隨事件不再給主桌寵換角色', () => {
  assert.equal(decide({ multiPets: true, foregroundId: null }), null)
  assert.equal(decide({ multiPets: false, foregroundId: null }), 'deepseek')
})

test('固定主桌寵：前臺是別的 AI 也不換', () => {
  assert.equal(foregroundTarget({ foregroundId: 'gpt', current: 'claude', mainPet: 'claude', standing: [] }), null)
})

test('要換成的角色已經有一隻額外的站著、主桌寵沒佔著：照樣換（頁面裡那隻讓給主桌寵；Windows 反饋：只用 GPT，主桌寵一直是前天的 DeepSeek）', () => {
  assert.equal(foregroundTarget({ foregroundId: 'gpt', current: 'deepseek', mainPet: '', standing: ['gpt'], mainClaimed: false }), 'gpt')
  assert.equal(foregroundTarget({ foregroundId: 'gpt', current: 'deepseek', mainPet: '', standing: ['gpt'], mainClaimed: true }), null)
})

test('不固定、沒有站著的：照常換成前臺的角色；已經是她就不換', () => {
  assert.equal(foregroundTarget({ foregroundId: 'gpt', current: 'claude', mainPet: '', standing: ['deepseek'] }), 'gpt')
  assert.equal(foregroundTarget({ foregroundId: 'gpt', current: 'gpt', mainPet: '', standing: [] }), null)
})

test('瀏覽器在前臺、Claude 和 GPT 同時幹活：當前角色還在忙就不來回切', () => {
  let current = 'claude'
  const last = { claude: { pose: 'running', t: 0 }, gpt: { pose: 'running', t: 0 } }
  const switches = []
  // 兩邊交替來事件，每 0.3～6 秒一條（loki 11-02 日誌裡的節奏）
  for (const [t, id, pose] of [[0.3, 'gpt', 'drawing'], [0.6, 'claude', 'running'], [6, 'gpt', 'running'], [6.5, 'claude', 'thinking'], [12, 'gpt', 'thinking']]) {
    last[id] = { pose, t }
    const target = eventTarget({ eventId: id, foregroundId: null, followApps: true, followEvents: true, characters,
      currentPose: last[current].pose, currentAge: t - last[current].t })
    if (target && target !== current) { current = target; switches.push(target) }
  }
  assert.deepEqual(switches, [])
})

test('當前角色做完了（happy）或 20 秒沒動靜，別的 AI 的事件可以接手', () => {
  const base = { eventId: 'gpt', foregroundId: null, followApps: true, followEvents: true, characters }
  for (const pose of ['idle', 'sleeping', 'happy', 'proud', 'bye']) {
    assert.equal(eventTarget({ ...base, currentPose: pose, currentAge: 1 }), 'gpt', pose)
  }
  assert.equal(eventTarget({ ...base, currentPose: 'running', currentAge: 20 }), 'gpt')
  assert.equal(eventTarget({ ...base, currentPose: 'running', currentAge: 19.9 }), null)
  assert.equal(eventTarget({ ...base, currentPose: null, currentAge: null }), 'gpt')   // 還沒收到過她的狀態
})

test('跳過原因分得清：前臺 AI 優先 / 當前角色在忙 / 關了跟隨', () => {
  const base = { eventId: 'gpt', followApps: true, followEvents: true, characters }
  assert.equal(eventSkip({ ...base, foregroundId: 'claude' }), 'front-ai')
  assert.equal(eventSkip({ ...base, foregroundId: null, currentPose: 'running', currentAge: 3 }), 'current-busy')
  assert.equal(eventSkip({ ...base, followEvents: false }), 'off')
  assert.equal(eventSkip({ ...base, foregroundId: null }), null)
})

test('多桌寵：誰先來誰當主桌寵，主桌寵的角色有會話時跟隨前臺不換（11-03）', () => {
  // 開著 Claude 幹活，切到 Codex：主桌寵還是 Claude，GPT 幹活時冒它自己那隻
  assert.equal(foregroundTarget({ foregroundId: 'gpt', current: 'claude', mainPet: '', standing: [], mainClaimed: true }), null)
  // 主桌寵的角色一個會話都沒有（昨天留下的角色）：第一個來的 AI 當主桌寵
  assert.equal(foregroundTarget({ foregroundId: 'gpt', current: 'claude', mainPet: '', standing: [], mainClaimed: false }), 'gpt')
})
