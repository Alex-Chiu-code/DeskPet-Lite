#!/bin/bash
# 小本子 Mac：從 Claude Code / Codex 記錄裡抽精簡事件，和 expected.json 比
set -euo pipefail
cd "$(dirname "$0")/.."
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT
cp tests/notebook_scan_main.swift "$TMP/main.swift"   # 頂層代碼要在叫 main.swift 的文件裡
swiftc -O app/mac/NotebookScan.swift "$TMP/main.swift" -o "$TMP/scan"
"$TMP/scan" tests/fixtures/notebook/home | python3 -I tests/notebook_scan_check.py
