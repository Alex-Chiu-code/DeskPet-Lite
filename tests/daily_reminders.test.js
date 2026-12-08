// 吃飯提醒、深夜催睡的時間規則（app/web/daily-reminders.js）。本機時間按 UTC 算
process.env.TZ = 'UTC'
const test = require('node:test')
const assert = require('node:assert')
const D = require('../app/web/daily-reminders.js')

const MIN = 60000
const T = (s, day = '2026-12-09') => Date.parse(`${day}T${s}:00Z`)
function run(cfg, from, to, busyAt = () => false, state = { said: [] }) {
  const said = []
  for (let t = from; t <= to; t += MIN) {
    const r = D.tick(state, cfg, t, busyAt(t))
    state = r.state
    if (r.say) said.push([new Date(t).toISOString().slice(5, 16), r.say.kind + r.say.n])
  }
  return { state, said }
}

test('關著什麼都不說', () => {
  assert.deepStrictEqual(run({}, T('00:00'), T('23:59')).said, [])
})

test('吃飯：12 點、18 點各說一次', () => {
  assert.deepStrictEqual(run({ meal: true }, T('00:00'), T('23:59')).said, [['12-09T12:00', 'lunch0'], ['12-09T18:00', 'dinner0']])
})

test('吃飯：忙著就等，一小時內空下來再說；過了一小時就算了', () => {
  const busy = t => t < T('12:40')
  assert.deepStrictEqual(run({ meal: true }, T('11:50'), T('13:30'), busy).said, [['12-09T12:40', 'lunch0']])
  assert.deepStrictEqual(run({ meal: true }, T('11:50'), T('13:30'), () => true).said, [])
})

test('吃飯：12:30 才開電腦也會說', () => {
  assert.deepStrictEqual(run({ meal: true }, T('12:30'), T('12:40')).said, [['12-09T12:30', 'lunch0']])
})

test('催睡：23:30 開始，每 30 分鐘一次、最多三次', () => {
  const r = run({ sleep: true, sleepAt: '23:30' }, T('22:00'), T('04:00', '2026-12-10'))
  assert.deepStrictEqual(r.said, [['12-09T23:30', 'sleep0'], ['12-10T00:00', 'sleep1'], ['12-10T00:30', 'sleep2']])
})

test('催睡：設 00:30 是隔天凌晨', () => {
  const r = run({ sleep: true, sleepAt: '00:30' }, T('22:00'), T('04:00', '2026-12-10'))
  assert.deepStrictEqual(r.said.map(x => x[0]), ['12-10T00:30', '12-10T01:00', '12-10T01:30'])
})

test('催睡：凌晨 1 點才開電腦，從那一次接著催', () => {
  const r = run({ sleep: true, sleepAt: '23:30' }, T('01:05', '2026-12-10'), T('04:00', '2026-12-10'))
  assert.deepStrictEqual(r.said, [['12-10T01:05', 'sleep2']])
})

test('催睡：5 點以後不算前一晚', () => {
  assert.deepStrictEqual(run({ sleep: true, sleepAt: '01:00' }, T('05:00', '2026-12-10'), T('12:00', '2026-12-10')).said, [])
})

test('不認得的時間退回 23:30', () => {
  assert.deepStrictEqual(run({ sleep: true, sleepAt: '20:00' }, T('22:00'), T('23:45')).said, [['12-09T23:30', 'sleep0']])
})

test('busy 可以按種類：吃飯忙、催睡照說', () => {
  const r = D.tick({ said: [] }, { meal: true, sleep: true }, T('23:30'), k => k !== 'sleep')
  assert.strictEqual(r.say.kind, 'sleep')
})
