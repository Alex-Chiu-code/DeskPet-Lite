// Claude Code 增強版 mod 寫客戶端（多桌寵按「角色 + 客戶端」各站一隻）：node --test tests/claude_mod_client.test.mjs
// 用假的引擎接口（$）跑 register.ts 的 tool.call：狀態目錄、HOME 都指到臨時目錄，不碰真實的 /tmp/deskpet-lite 和數據目錄。
// 規則同 deskpet-lite-hook.py 的 detect_client：CLAUDE_CODE_ENTRYPOINT 是 claude-desktop → claude-desktop，其他值或沒有 → claude-cli
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, readFileSync, existsSync } from 'node:fs'
import { mkdir, readFile, writeFile, stat } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { register } from '../integrations/claude-code/mod/hooks/register.ts'

delete process.env.CLAUDE_CODE_ENTRYPOINT   // 測試本身跑在 Claude Code 裡，繼承來的值不能算數

const root = mkdtempSync(join(tmpdir(), 'deskpet-lite-mod-client-'))
const stateDir = join(root, 'state')   // mod 把狀態目錄緩存在模塊裡，整個文件共用一個
const handlers = {}
register((name, f) => { handlers[name] = f })

function engine(sid, entrypoint) {
  const env = { DESKPET_LITE_STATE_DIR: stateDir, HOME: root, CLAUDE_CODE_ENTRYPOINT: entrypoint }
  return {
    env: { get: async (k) => env[k] },
    session: { id: async () => sid },
    fs: {
      write: async (p, s) => { await mkdir(dirname(p), { recursive: true }); await writeFile(p, s) },
      read: async (p) => readFile(p, 'utf8'),
      exists: async (p) => existsSync(p),
      stat: async (p) => stat(p),
    },
    process: { run: async () => ({ stdout: '', exitCode: 1 }) },
  }
}
const json = (f) => JSON.parse(readFileSync(join(stateDir, f), 'utf8'))
const callTool = (sid, entrypoint) =>
  handlers['tool.call'](engine(sid, entrypoint), { tool: 'Bash' }, async () => ({ isError: false }))

test('ENTRYPOINT=claude-desktop：會話條目帶 client，另寫 claude@claude-desktop-state.json，主文件不帶 client', async () => {
  await callTool('s-desktop', 'claude-desktop')
  assert.equal(json('claude-sessions.json')['s-desktop'].client, 'claude-desktop')
  const extra = json('claude@claude-desktop-state.json')
  assert.equal(extra.client, 'claude-desktop')
  assert.equal(extra.pose, 'thinking')
  assert.equal(extra.event, 'PostToolUse')
  const main = json('claude-state.json')
  assert.equal(main.pose, 'thinking')
  assert.ok(!('client' in main), JSON.stringify(main))
})

test('ENTRYPOINT 是 cli 或沒有：都算 claude-cli', async () => {
  await callTool('s-cli', 'cli')
  await callTool('s-none', undefined)
  const sessions = json('claude-sessions.json')
  assert.equal(sessions['s-cli'].client, 'claude-cli')
  assert.equal(sessions['s-none'].client, 'claude-cli')
  assert.equal(json('claude@claude-cli-state.json').client, 'claude-cli')
})

test('turn.step 按模型換角色：kimi / moonshot 認成 kimi，沒裝 kimi 時退回 claude', async () => {
  const step = async (sid, model) => {
    const gen = handlers['turn.step'](engine(sid, 'cli'), { model }, async function* () { return {} })
    for (let r = await gen.next(); !r.done; r = await gen.next());
    return json('claude-host.json').character
  }
  assert.equal(await step('s-k0', 'kimi-k2.6'), 'claude')   // 角色文件夾裡還沒有 kimi
  const dir = join(root, 'Library', 'Application Support', 'DeskPet-Lite', 'characters', 'kimi')
  await mkdir(dir, { recursive: true }); await writeFile(join(dir, 'character.json'), '{}')
  assert.equal(await step('s-k1', 'kimi-k2.6'), 'kimi')
  assert.equal(await step('s-k2', 'moonshot-v1-128k'), 'kimi')
  assert.equal(await step('s-d0', 'doubao-seed-code'), 'claude')   // 沒裝 doubao
  const dd = join(root, 'Library', 'Application Support', 'DeskPet-Lite', 'characters', 'doubao')
  await mkdir(dd, { recursive: true }); await writeFile(join(dd, 'character.json'), '{}')
  assert.equal(await step('s-d1', 'doubao-seed-code'), 'doubao')
})
