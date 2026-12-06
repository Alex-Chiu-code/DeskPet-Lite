# 鉤子按客戶端記狀態的迴歸測試：python3 -m unittest tests.hook_client_test -v
# 多桌寵按「角色 + 客戶端」各站一隻：會話條目帶 client，另外寫一份 <角色>@<客戶端>-state.json。
# 設計見 docs/superpowers/specs/2026-10-31-multi-pets-design.md 第一節、第六節「接入層」。
# 和 tests/hook_test.py 一樣用沙箱數據 / 狀態目錄跑真的 deskpet-lite-hook.py，不碰本機配置，也不開桌寵
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
HOOK = REPO / 'integrations/deskpet-lite-hook.py'
# 跑測試的終端本身可能就在 Claude Code / Grok Build 裡，這些環境變量會被子進程繼承，先清掉
INHERITED = ('CLAUDE_CODE_ENTRYPOINT', 'GROK_HOOK_EVENT', 'ANTHROPIC_MODEL', 'ANTHROPIC_BASE_URL')


class HookClientTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.data = Path(self.tmp.name) / 'data'
        self.state = Path(self.tmp.name) / 'state'
        self.data.mkdir()
        self.state.mkdir()
        (self.data / 'ai-autostart-off').write_text('test')   # 不讓鉤子順手打開真的桌寵
        self.transcript = Path(self.tmp.name) / 'rollout.jsonl'   # Codex 的事件要有對話記錄文件才算數
        self.transcript.write_text('')
    def tearDown(self):
        self.tmp.cleanup()
    def fire(self, host, event, entrypoint=None):
        env = {k: v for k, v in os.environ.items() if k not in INHERITED}
        env.update(DESKPET_LITE_DATA_DIR=str(self.data), DESKPET_LITE_STATE_DIR=str(self.state),
                   CODEX_HOME=str(Path(self.tmp.name, 'no-codex')))
        if entrypoint:
            env['CLAUDE_CODE_ENTRYPOINT'] = entrypoint
        p = subprocess.run([sys.executable, str(HOOK), host], input=json.dumps(event).encode(),
                           capture_output=True, env=env, timeout=10)
        out = p.stderr.decode('utf-8', 'replace')
        self.assertNotIn('Traceback', out)
        self.assertEqual(p.returncode, 0, out)
    def read(self, name):
        try:
            return json.loads((self.state / name).read_text(encoding='utf-8'))
        except FileNotFoundError:
            return None
    def ledger(self, integration):
        p = self.data / 'events' / f'{integration}.jsonl'
        return [json.loads(l) for l in p.read_text(encoding='utf-8').splitlines() if l.strip()]

    def test_claude_desktop_entrypoint(self):
        self.fire('claude', {'hook_event_name': 'PreToolUse', 'session_id': 's1', 'tool_name': 'Bash'},
                  entrypoint='claude-desktop')
        self.assertEqual(self.read('claude-sessions.json')['s1']['client'], 'claude-desktop')
        own = self.read('claude@claude-desktop-state.json')
        self.assertIsNotNone(own)
        self.assertEqual(own['pose'], 'running')
        self.assertEqual(own['client'], 'claude-desktop')
        # 原來的主文件照寫，內容和按客戶端那份一樣（只是少個 client）
        main = self.read('claude-state.json')
        self.assertEqual(main['pose'], 'running')
        self.assertEqual({k: v for k, v in own.items() if k != 'client'}, main)
        # 事件記錄每行帶上 client，反饋排查用
        self.assertEqual(self.ledger('claude-hooks')[-1]['client'], 'claude-desktop')

    def test_claude_cli_default(self):
        self.fire('claude', {'hook_event_name': 'PreToolUse', 'session_id': 's1', 'tool_name': 'Bash'})
        self.assertEqual(self.read('claude-sessions.json')['s1']['client'], 'claude-cli')
        self.assertEqual(self.read('claude@claude-cli-state.json')['pose'], 'running')
        self.assertIsNone(self.read('claude@claude-desktop-state.json'))
        # 別的入口（IDE 插件、SDK）也算終端
        self.fire('claude', {'hook_event_name': 'PreToolUse', 'session_id': 's2', 'tool_name': 'Read'},
                  entrypoint='claude-vscode')
        self.assertEqual(self.read('claude-sessions.json')['s2']['client'], 'claude-cli')
        self.assertEqual(self.read('claude@claude-cli-state.json')['pose'], 'reading')
        self.assertEqual(self.ledger('claude-hooks')[-1]['client'], 'claude-cli')

    def add_character(self, cid):
        d = self.data / 'characters' / cid
        d.mkdir(parents=True, exist_ok=True)
        (d / 'character.json').write_text('{"name": "X"}', encoding='utf-8')
        (d / 'idle.webp').write_bytes(b'x')

    def test_session_moves_to_new_character_when_model_changes(self):
        # ZCode 舊對話裡把模型從 DeepSeek 換成 GLM：這個會話只能算 GLM 的，不能在 DeepSeek 名下還算「幹活中」，
        # 不然多桌寵同時冒出 GLM 和 DeepSeek 兩隻（用戶反饋，1.3.10）
        for c in ('deepseek', 'glm'):
            self.add_character(c)
        self.fire('zcode', {'hook_event_name': 'PreToolUse', 'session_id': 'z1', 'model': 'deepseek-v3', 'tool_name': 'Bash'})
        self.assertEqual(self.read('deepseek-sessions.json')['z1']['client'], 'zcode')
        # 別的會話、別的客戶端的同一角色不受影響
        self.fire('zcode', {'hook_event_name': 'PreToolUse', 'session_id': 'z2', 'model': 'deepseek-v3', 'tool_name': 'Read'})
        self.fire('zcode', {'hook_event_name': 'PreToolUse', 'session_id': 'z1', 'model': 'glm-4.6', 'tool_name': 'Bash'})
        self.assertEqual(self.read('glm-sessions.json')['z1']['client'], 'zcode')
        self.assertNotIn('z1', self.read('deepseek-sessions.json'))
        self.assertIn('z2', self.read('deepseek-sessions.json'))
        # 宿主自己記模型的表（zcode-sessions.json，值是模型名）原樣留著
        self.assertEqual(self.read('zcode-sessions.json')['z1'], 'glm-4.6')
        # 換回來也一樣
        self.fire('zcode', {'hook_event_name': 'PreToolUse', 'session_id': 'z1', 'model': 'deepseek-v3', 'tool_name': 'Bash'})
        self.assertNotIn('z1', self.read('glm-sessions.json'))
        self.assertIn('z1', self.read('deepseek-sessions.json'))

    def test_kimi_code_events(self):
        # Kimi Code：多模型宿主，模型名只在 SessionStart 裡給（真機收到的格式：kimi-code/<模型別名>），默認演 Kimi
        for c in ('kimi', 'claude'):
            self.add_character(c)
        base = {'session_id': 'k1', 'cwd': '/tmp', 'client_type': 'kimi_code_cli'}
        self.fire('kimi', {**base, 'hook_event_name': 'SessionStart', 'source': 'startup', 'model': 'kimi-code/kimi-for-coding-highspeed', 'profile': 'agent'})
        self.fire('kimi', {**base, 'hook_event_name': 'UserPromptSubmit', 'prompt': [{'type': 'text', 'text': 'hi'}], 'is_steer': False})
        self.assertEqual(self.read('kimi-state.json')['pose'], 'listening')
        self.fire('kimi', {**base, 'hook_event_name': 'PreToolUse', 'tool_name': 'Read', 'tool_input': {'path': 'a.txt'}, 'tool_call_id': 't1'})
        self.assertEqual(self.read('kimi-state.json')['pose'], 'reading')
        self.assertEqual(self.read('kimi-sessions.json')['k1']['client'], 'kimi')
        self.assertEqual(self.read('kimi-models.json')['k1'], 'kimi-code/kimi-for-coding-highspeed')   # 不和會話狀態搶同一個文件
        self.fire('kimi', {**base, 'hook_event_name': 'PermissionRequest', 'tool_name': 'Bash'})
        self.assertEqual(self.read('kimi-state.json')['pose'], 'asking')
        self.fire('kimi', {**base, 'hook_event_name': 'PermissionResult', 'tool_name': 'Bash'})
        self.assertEqual(self.read('kimi-state.json')['pose'], 'thinking')
        self.fire('kimi', {**base, 'hook_event_name': 'PreCompact', 'trigger': 'auto', 'token_count': 1})
        self.assertEqual(self.read('kimi-state.json')['pose'], 'compact')
        self.fire('kimi', {**base, 'hook_event_name': 'StopFailure', 'error_type': 'APIStatusError', 'error_message': 'x'})
        self.assertEqual(self.read('kimi-state.json')['pose'], 'oops')
        # 同一個 Kimi Code 裡換成 Claude 的模型：新會話由 Claude 來演
        self.fire('kimi', {**base, 'session_id': 'k2', 'hook_event_name': 'SessionStart', 'source': 'startup', 'model': 'my-anthropic/claude-sonnet-5'})
        self.fire('kimi', {**base, 'session_id': 'k2', 'hook_event_name': 'PreToolUse', 'tool_name': 'Bash', 'tool_input': {'command': 'ls'}})
        self.assertEqual(self.read('claude-state.json')['pose'], 'running')
        self.assertEqual(self.read('claude-sessions.json')['k2']['client'], 'kimi')
        self.assertIsNotNone((self.state / 'seen-kimi').exists() or None)

    def test_opencode_model_routing_and_client(self):
        for c in ('claude', 'gpt'):
            self.add_character(c)
        self.fire('opencode', {'hook_event_name': 'SessionStart', 'session_id': 'oc1',
                               'model': 'anthropic/claude-sonnet-5'})
        self.fire('opencode', {'hook_event_name': 'PreToolUse', 'session_id': 'oc1', 'tool_name': 'Read'})
        own = self.read('claude@opencode-state.json')
        self.assertEqual((own['pose'], own['client'], own['host']), ('reading', 'opencode', 'opencode'))
        self.assertEqual(self.read('claude-sessions.json')['oc1']['client'], 'opencode')
        self.assertEqual(self.read('opencode-sessions.json')['oc1'], 'anthropic/claude-sonnet-5')
        self.assertTrue((self.state / 'seen-opencode').exists())
        self.fire('opencode', {'hook_event_name': 'ModelChanged', 'session_id': 'oc1', 'model': 'openai/gpt-6'})
        self.assertEqual(self.read('opencode-host.json')['character'], 'gpt')
        self.assertEqual(self.read('opencode-host.json')['model'], 'openai/gpt-6')
        self.fire('opencode', {'hook_event_name': 'PreToolUse', 'session_id': 'oc1', 'tool_name': 'Bash'})
        self.assertEqual(self.read('gpt@opencode-state.json')['pose'], 'running')
        self.assertNotIn('oc1', self.read('claude-sessions.json'))
        self.assertEqual(self.ledger('opencode')[-1]['client'], 'opencode')

    def test_codex_client(self):
        self.fire('gpt', {'hook_event_name': 'PreToolUse', 'session_id': 's1', 'turn_id': 'T1', 'cwd': '/tmp',
                          'model': 'gpt-test', 'tool_name': 'exec_command', 'transcript_path': str(self.transcript)})
        self.assertEqual(self.read('gpt@codex-state.json')['pose'], 'running')
        self.assertEqual(self.read('gpt@codex-state.json')['client'], 'codex')
        self.assertEqual(self.read('gpt-sessions.json')['s1']['client'], 'codex')
        self.assertEqual(self.ledger('codex')[-1]['client'], 'codex')

    def test_after_carried_per_client(self):
        # 同一客戶端：工具開始後馬上結束，按客戶端那份也捎帶上剛才的動作
        self.fire('claude', {'hook_event_name': 'PreToolUse', 'session_id': 'd1', 'tool_name': 'Read'},
                  entrypoint='claude-desktop')
        self.fire('claude', {'hook_event_name': 'PostToolUse', 'session_id': 'd1', 'tool_name': 'Read'},
                  entrypoint='claude-desktop')
        own = self.read('claude@claude-desktop-state.json')
        self.assertEqual((own['pose'], own.get('after')), ('thinking', 'reading'))

        # 兩邊交錯：桌面開始讀文件 → 終端開始跑命令（主文件被終端蓋掉）→ 桌面工具結束。
        # 桌面那份要從自己的上一條捎帶 reading；終端的 PostToolUse 只捎帶自己的 running，不捎帶桌面的
        self.fire('claude', {'hook_event_name': 'PreToolUse', 'session_id': 'd1', 'tool_name': 'Read'},
                  entrypoint='claude-desktop')
        self.fire('claude', {'hook_event_name': 'PreToolUse', 'session_id': 'c1', 'tool_name': 'Bash'})
        self.fire('claude', {'hook_event_name': 'PostToolUse', 'session_id': 'd1', 'tool_name': 'Read'},
                  entrypoint='claude-desktop')
        self.assertEqual(self.read('claude@claude-desktop-state.json').get('after'), 'reading')
        self.fire('claude', {'hook_event_name': 'PostToolUse', 'session_id': 'c1', 'tool_name': 'Bash'})
        cli = self.read('claude@claude-cli-state.json')
        self.assertEqual((cli['pose'], cli.get('after')), ('thinking', 'running'))
        # 桌面那份沒被終端的事件改動
        self.assertEqual(self.read('claude@claude-desktop-state.json')['session'], 'd1')

    def test_other_client_post_does_not_carry_this_after(self):
        # 終端還沒寫過自己那份（退回讀主文件）：主文件裡是桌面的工具動作，會話不同，不能捎帶
        self.fire('claude', {'hook_event_name': 'PreToolUse', 'session_id': 'd1', 'tool_name': 'Read'},
                  entrypoint='claude-desktop')
        self.fire('claude', {'hook_event_name': 'PostToolUse', 'session_id': 'c1', 'tool_name': 'Bash'})
        cli = self.read('claude@claude-cli-state.json')
        self.assertEqual(cli['pose'], 'thinking')
        self.assertNotIn('after', cli)


if __name__ == '__main__':
    unittest.main()
