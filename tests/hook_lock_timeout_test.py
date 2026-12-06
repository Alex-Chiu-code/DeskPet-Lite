"""鉤子等鎖不能拖住 AI（#45 @Ink-Stained-Clouds）：別的進程一直佔著某把鎖時，鉤子要在 Claude 的 5 秒上限內正常退出（退出碼 0、不輸出東西）；
佔著的是外層的事件鎖就整條丟掉，佔著的是裡面的記錄鎖就只跳過那一項，狀態照寫。
Windows 用 msvcrt、macOS 用 fcntl，兩邊都跑：python3 -m unittest tests.hook_lock_timeout_test
"""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest

HOOK = Path(__file__).resolve().parent.parent / "integrations" / "deskpet-lite-hook.py"


def hold(f):
    if os.name == "nt":
        import msvcrt
        f.seek(0)
        msvcrt.locking(f.fileno(), msvcrt.LK_NBLCK, 1)
    else:
        import fcntl
        fcntl.flock(f, fcntl.LOCK_EX | fcntl.LOCK_NB)


def release(f):
    if os.name == "nt":
        import msvcrt
        f.seek(0)
        msvcrt.locking(f.fileno(), msvcrt.LK_UNLCK, 1)
    else:
        import fcntl
        fcntl.flock(f, fcntl.LOCK_UN)


class HookLockTimeoutTest(unittest.TestCase):
    def test_contended_observer_locks_exit_successfully(self):
        for relative in ("events/.claude-hooks.lock", ".claude-models.lock",
                         ".claude-sessions.lock", ".claude-events.lock"):
            with self.subTest(lock=relative), tempfile.TemporaryDirectory() as directory:
                data = Path(directory)
                path = data / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                env = dict(os.environ, DESKPET_LITE_DATA_DIR=directory, DESKPET_LITE_STATE_DIR=directory)
                event = {"hook_event_name": "PreToolUse", "session_id": "lock-test",
                         "tool_name": "Read", "model": "claude"}
                with path.open("w+b") as lock:
                    lock.write(b"0")
                    lock.flush()
                    hold(lock)
                    try:
                        start = time.monotonic()
                        result = subprocess.run([sys.executable, "-I", str(HOOK), "claude"],
                                                input=json.dumps(event).encode(), capture_output=True,
                                                env=env, cwd=directory, timeout=4)
                        self.assertEqual(result.returncode, 0, result.stderr.decode(errors="replace"))
                        self.assertEqual(result.stdout, b"")
                        self.assertLess(time.monotonic() - start, 4)
                        state = data / "claude-state.json"
                        self.assertEqual(state.exists(), relative != ".claude-events.lock")
                    finally:
                        release(lock)


if __name__ == "__main__":
    unittest.main(verbosity=2)
