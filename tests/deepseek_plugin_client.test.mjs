// DeepSeek Harness 插件寫客戶端（多桌寵按「角色 + 客戶端」各站一隻）：node --test tests/deepseek_plugin_client.test.mjs
// 假的 Harness 只記事件處理函數；狀態目錄、數據目錄都指到臨時目錄。等預期的最後一條寫出來再斷言，不用固定的毫秒數
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, readFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { apply } from '../integrations/deepseek/dsh-plugin-deskpet-lite/lib/index.js'

delete process.env.CLAUDE_CODE_ENTRYPOINT   // 測試本身跑在 Claude Code 裡

function harness() {
  globalThis.fetch = async () => ({ ok: true, json: async () => ({ is_available: false, balance_infos: [] }) })
  const dataDir = mkdtempSync(join(tmpdir(), 'deskpet-lite-dsh-client-'))
  const stateDir = join(dataDir, 'state')
  const handlers = {}
  const ctx = { on(n, f) { (handlers[n] ||= []).push(f) }, inject() { throw new Error('none') }, effect() {}, logger: { warn() {} },
    credentials: { resolve: async () => ({ value: 'sk-test' }) } }
  apply(ctx, { stateDir, dataDir, autostart: false, balanceGapMs: 1e9 })
  const fire = async (n, ...a) => { for (const h of handlers[n] || []) await h(...a, async () => {}) }
  const read = (f) => { try { return JSON.parse(readFileSync(join(stateDir, f), 'utf8')) } catch { return undefined } }
  // 一直讀到 ok(值) 為真；5 秒還沒等到就失敗，報最後讀到的內容
  const until = async (f, ok) => {
    const deadline = Date.now() + 5000
    for (;;) {
      const v = read(f)
      if (ok(v)) return v
      if (Date.now() > deadline) assert.fail(`等不到 ${f}：${JSON.stringify(v)}`)
      await new Promise((r) => setTimeout(r, 10))
    }
  }
  return { fire, until, read }
}

test('一輪事件後：會話條目帶 client: deepseek，另寫 deepseek@deepseek-state.json，主文件不帶 client', async () => {
  const h = harness()
  const session = { id: 'ds-1', header: {}, requestContext: () => ({ provider: 'deepseek-official', model: 'deepseek-chat' }) }
  await h.fire('agent/pre-step', { messages: [{ role: 'user', content: 'hi' }] })
  await h.fire('session/event', session, { type: 'turn/start', data: {} })
  await h.fire('tools/pre-execute', { name: 'Bash', arguments: {} })
  await h.fire('session/event', session, { type: 'tool/call', data: { name: 'Bash', arguments: {} } })
  await h.fire('tools/post-execute', { name: 'Bash' }, { isError: false })
  await h.fire('session/event', session, { type: 'tool/result', data: {} })
  await h.fire('agent/turn-stopping')
  await h.fire('session/event', session, { type: 'turn/end', data: { reason: { kind: 'completed' } } })

  const sessions = await h.until('deepseek-sessions.json', (v) => v?.['ds-1']?.event === 'Stop')
  assert.equal(sessions['ds-1'].client, 'deepseek')
  const extra = await h.until('deepseek@deepseek-state.json', (v) => v?.event === 'Stop')
  assert.equal(extra.client, 'deepseek')
  assert.equal(extra.pose, 'happy')
  // 主文件只看不帶 client：連續幾次主文件寫入本來就不排隊（插件原有行為，這裡不改），最後落盤的不一定是 Stop
  const main = await h.until('deepseek-state.json', (v) => v !== undefined)
  assert.ok(!('client' in main), JSON.stringify(main))
})

test('按模型換了角色：寫 <角色>@deepseek-state.json', async () => {
  const h = harness()
  const session = { id: 'ds-2', header: {}, requestContext: () => ({ provider: 'openrouter', model: 'openai/gpt-5' }) }
  await h.fire('session/event', session, { type: 'turn/start', data: {} })   // 先看到路由，角色換成 gpt
  await h.fire('agent/turn-stopping')
  const extra = await h.until('gpt@deepseek-state.json', (v) => v?.event === 'Stop')
  assert.equal(extra.client, 'deepseek')
  const sessions = await h.until('gpt-sessions.json', (v) => v?.['ds-2'])
  assert.equal(sessions['ds-2'].client, 'deepseek')
})

test('同一會話中途從 DeepSeek 換成 GPT：一輪開頭記到了 DeepSeek，換過去後給 DeepSeek 收尾，不再卡在聽 / 思考', async () => {
  const h = harness()
  let route = { provider: 'deepseek-official', model: 'deepseek-chat' }
  const session = { id: 'ds-3', header: {}, requestContext: () => route }
  // 先用 DeepSeek 完整幹一輪
  await h.fire('agent/pre-step', { messages: [{ role: 'user', content: 'hi' }] })
  await h.fire('session/event', session, { type: 'turn/start', data: {} })
  await h.fire('agent/turn-stopping')
  await h.fire('session/event', session, { type: 'turn/end', data: { reason: { kind: 'completed' } } })
  await h.until('deepseek@deepseek-state.json', (v) => v?.event === 'Stop')
  // 在 Harness 裡把模型切到 GPT 再發一條：pre-step 時插件還不知道換了模型
  route = { provider: 'openrouter', model: 'openai/gpt-5' }
  await h.fire('agent/pre-step', { messages: [{ role: 'user', content: 'again' }] })
  await h.fire('session/event', session, { type: 'turn/start', data: {} })
  await h.fire('tools/pre-execute', { name: 'Bash', arguments: {} })
  await h.fire('session/event', session, { type: 'tool/call', data: { name: 'Bash', arguments: {} } })
  await h.fire('agent/turn-stopping')
  await h.fire('session/event', session, { type: 'turn/end', data: { reason: { kind: 'completed' } } })
  await h.until('gpt@deepseek-state.json', (v) => v?.event === 'Stop')
  const ds = await h.until('deepseek@deepseek-state.json', (v) => v?.event === 'Stop')
  assert.equal(ds.pose, 'idle')
  const main = await h.until('deepseek-state.json', (v) => v?.event === 'Stop')
  assert.equal(main.pose, 'idle')
})

test('兩個會話各用一個模型、DeepSeek 那個還在幹活：換到 GPT 時不給 DeepSeek 收尾', async () => {
  const h = harness()
  const ds = { id: 'ds-a', header: {}, requestContext: () => ({ provider: 'deepseek-official', model: 'deepseek-chat' }) }
  const gpt = { id: 'gpt-b', header: {}, requestContext: () => ({ provider: 'openrouter', model: 'openai/gpt-5' }) }
  await h.fire('agent/pre-step', { messages: [{ role: 'user', content: 'hi' }] })
  await h.fire('session/event', ds, { type: 'turn/start', data: {} })
  await h.fire('tools/pre-execute', { name: 'Bash', arguments: {} })
  await h.fire('session/event', ds, { type: 'tool/call', data: { name: 'Bash', arguments: {} } })
  await h.until('deepseek@deepseek-state.json', (v) => v?.event === 'PreToolUse')
  await h.fire('session/event', gpt, { type: 'turn/start', data: {} })
  await h.until('gpt-sessions.json', (v) => v?.['gpt-b'])
  await new Promise((r) => setTimeout(r, 100))
  assert.equal(h.read('deepseek@deepseek-state.json').event, 'PreToolUse')
})
