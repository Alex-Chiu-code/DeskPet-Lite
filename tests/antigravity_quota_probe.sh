#!/bin/sh
# Gemini（Antigravity）額度排版：先 app/build.sh 編譯，再 tests/antigravity_quota_probe.sh
# 樣本在 tests/fixtures/antigravity/（只留模型名和額度字段）
set -eu
cd "$(dirname "$0")/.."
BIN=build/DeskPet-Lite.app/Contents/MacOS/DeskPet-Lite
F=tests/fixtures/antigravity
fail=0
check() {   # 名字 樣本 期望（Python 表達式，q 是結果）
  out=$(perl -e 'alarm 5; exec @ARGV' "$BIN" --agy-quota-probe "$F/$2.json" 2>/dev/null || echo '"（沒有輸出）"')
  python3 - "$1" "$3" "$out" <<'PY' || fail=1
import json, sys
name, expect, out = sys.argv[1:4]
try: q = json.loads(out)
except Exception: q = None
ok = False
try: ok = bool(eval(expect, {"q": q}))
except Exception: pass
print(("PASS" if ok else "FAIL"), name, "" if ok else out)
sys.exit(0 if ok else 1)
PY
}
# 2026-10-14 實測：非 Ultra 賬號裡「Gemini 4 Argon」標著不可用、額度信息是空的，以前被當成「剩 0%」排在第一行
# 固定兩行，和 Antigravity 自己「View Usage」的分組一樣：Gemini 一行、Claude/GPT 一行，數字相同也不合並
check "不可用的模型不算進額度" ultra-only-model 'q["text"].split(" ｜ ")[0].startswith("Gemini 剩餘 100%") and q["text"].split(" ｜ ")[1] == "Claude/GPT 剩餘 100%" and q["low"] is False'
check "真用完了還是 0%" gemini-used-up 'q["text"].startswith("Gemini 剩餘 0%") and "重置" in q["text"].split(" ｜ ")[0] and q["text"].split(" ｜ ")[1] == "Claude/GPT 剩餘 100%" and q["low"] is True'
check "兩個池 + 不可用模型" two-pools-with-unavailable 'q["text"].startswith("Gemini 剩餘 52%") and q["text"].split(" ｜ ")[1] == "Claude/GPT 剩餘 99%" and " 0%" not in q["text"] and q["low"] is False'
# 主要來源：額度彙總（RetrieveUserQuotaSummary，和 Antigravity 的「View Usage」同一份數據，剛對話完就更新）
check "彙總：兩組各一行，98% 是新數據" summary-live 'q["text"].split(" ｜ ")[0].startswith("Gemini 剩餘 100%") and "重置" in q["text"].split(" ｜ ")[0] and q["text"].split(" ｜ ")[1].startswith("Claude/GPT 剩餘 98% · ") and q["text"].split(" ｜ ")[1].endswith(" 重置") and q["low"] is False'
check "彙總：用完時比例被省略，算 0%" summary-gemini-used-up 'q["text"].startswith("Gemini 剩餘 0%") and q["low"] is True'
check "彙總：一組有兩個窗口，只留剩餘最少的那個" summary-two-windows 'q["text"].split(" ｜ ")[0].startswith("Gemini 今日 剩餘 40%") and q["text"].split(" ｜ ")[1].startswith("Claude/GPT 剩餘 98% · ") and "本週" not in q["text"]'
check "彙總：獨立額度池（Gemini 4 Argon）保留名字，每組一行" summary-multi-pool 'q["text"].split(" ｜ ")[0].startswith("Gemini 本週 剩餘 99%") and q["text"].split(" ｜ ")[1].startswith("Gemini 4 Argon 剩餘 46% · ") and q["text"].split(" ｜ ")[2].startswith("Claude/GPT") and len(q["text"].split(" ｜ ")) == 3 and "Five Hour" not in q["text"]'
check "彙總：5h 最緊時顯示成「5小時」" summary-5h-tightest 'q["text"].split(" ｜ ")[0].startswith("Gemini 5小時 剩餘 30%") and q["text"].split(" ｜ ")[1].startswith("Claude/GPT 剩餘 100% · ") and "本週" not in q["text"]'
check "彙總：兩個窗口一樣緊（50%），不管接口順序都顯示 5小時 和它的重置時間" summary-tie-5h-first 'q["text"].split(" ｜ ")[0].startswith("Gemini 5小時 剩餘 50% · ") and q["text"].split(" ｜ ")[0].endswith(" 重置")'
check "彙總：同上，周額度排在前面結果一樣" summary-tie-weekly-first 'q["text"].split(" ｜ ")[0].startswith("Gemini 5小時 剩餘 50% · ")'
check "彙總：5h 滿了顯示周額度和重置時間" summary-multi-pool 'q["text"].split(" ｜ ")[0].startswith("Gemini 本週 剩餘 99% · ") and q["text"].split(" ｜ ")[2].startswith("Claude/GPT 本週 剩餘 100% · ")'
check "彙總：周額度 ≤10% 時不被 5h 蓋住" summary-weekly-low 'q["text"].split(" ｜ ")[0].startswith("Gemini 本週 剩餘 5% · ") and q["low"] is True'
check "彙總：每一行都帶重置時間" summary-all-50 'all(seg.endswith(" 重置") for seg in q["text"].split(" ｜ ")) and len(q["text"].split(" ｜ ")) == 3'
# 2026-11-24 實測：Gemini 4 Argon 並進了「Gemini Models」，不再單獨一組：回到兩行，bars 裡沒有 Argon
check "彙總：Argon 並進 Gemini 後兩組兩行" summary-argon-merged 'len(q["text"].split(" ｜ ")) == 2 and q["text"].split(" ｜ ")[0].startswith("Gemini 5小時 剩餘 96%") and q["text"].split(" ｜ ")[1].startswith("Claude/GPT 本週 剩餘 100%") and "Argon" not in q["text"] and [b["group"] for b in q["bars"]] == ["Gemini", "Gemini", "Claude/GPT", "Claude/GPT"] and q["low"] is False'
# 合併顯示用的結構化額度條 bars：每個窗口一項 {label, left, reset?, group}，同一個池的窗口挨著排（短窗口在前）；排版（Gemini + Arg 一行、Agy C/G 另起一行）在網頁層
check "bars：每個窗口一項，label = 池名 + 窗口名，同一個池挨著排" summary-multi-pool '[b["label"] for b in q["bars"]] == ["Gemini 5小時", "Gemini 本週", "Argon 本週", "Claude/GPT 5小時", "Claude/GPT 本週"] and [b["group"] for b in q["bars"]] == ["Gemini", "Gemini", "Argon", "Claude/GPT", "Claude/GPT"] and [b["left"] for b in q["bars"]] == [1, 0.99, 0.46, 1, 1] and all(isinstance(b["reset"], int) and b["reset"] > 1.7e9 for b in q["bars"])'
check "bars：窗口名按接口的窗口 id（今日 / 本週），沒有 Argon 時只有兩個池" summary-two-windows '[b["label"] for b in q["bars"]] == ["Gemini 今日", "Gemini 本週", "Claude/GPT 本週"]'
check "bars：全部用完（比例被省略）= left 0，每項都帶 reset" summary-all-used-up 'len(q["bars"]) == 5 and all(b["left"] == 0 and "reset" in b for b in q["bars"])'
check "bars：沒有重置時間就不寫 reset 字段" summary-no-reset 'q["bars"] == [{"label": "Gemini 本週", "left": 0.7, "group": "Gemini"}]'
check "彙總是空的：不顯示（程序會退回查用戶狀態）" summary-empty 'q == {}'
# 令牌在哪：Antigravity 2.34 起不寫在啟動參數裡了，寫在 ~/.gemini/antigravity/daemon/hub_<端口>.json（2026-11 實測 2.34.0）
D=$(mktemp -d); trap 'rm -rf "$D"' EXIT
hub() {   # 名字 期望（q 是結果），目錄 $D 由調用前準備好
  out=$(perl -e 'alarm 5; exec @ARGV' "$BIN" --agy-hub-probe "$D" 2>/dev/null || echo '"（沒有輸出）"')
  python3 - "$1" "$2" "$out" <<'PY' || fail=1
import json, sys
name, expect, out = sys.argv[1:4]
try: q = json.loads(out)
except Exception: q = "bad"
ok = False
try: ok = bool(eval(expect, {"q": q}))
except Exception: pass
print(("PASS" if ok else "FAIL"), name, "" if ok else out)
sys.exit(0 if ok else 1)
PY
}
ALIVE=$$; DEAD=2147480
hub "沒有 daemon 文件：null（程序退回查啟動參數，兼容舊版）" 'q is None'
printf '{"pid":%s,"httpsPort":51880,"httpPort":51881,"lsVersion":"2.34.0","csrfToken":"tok-live"}' $ALIVE > "$D/hub_51881.json"
hub "新版：從 hub 文件取 pid、https 端口、令牌" 'q == {"pid": '$ALIVE', "token": "tok-live", "port": 51880}'
printf '{"pid":%s,"httpsPort":40000,"csrfToken":"tok-dead"}' $DEAD > "$D/hub_40001.json"
hub "進程已經沒了的舊文件不認（哪怕更新）" 'q["token"] == "tok-live"'
printf '{"pid":%s,"httpsPort":50000,"csrfToken":"tok-old"}' $ALIVE > "$D/hub_50001.json"; touch -t 202001010000 "$D/hub_50001.json"
hub "幾個都活著：取最新改過的那個" 'q["token"] == "tok-live"'
printf '{"pid":%s,"httpsPort":51880,"csrfToken":""}' $ALIVE > "$D/hub_51881.json"
hub "令牌是空的不認，退到別的文件" 'q["token"] == "tok-old"'
printf '{"pid":%s,"csrfToken":"tok-noport"}' $ALIVE > "$D/hub_51881.json"
hub "沒寫端口：port 不給（程序回頭查監聽端口）" 'q == {"pid": '$ALIVE', "token": "tok-noport"}'
echo 'not json' > "$D/hub_51881.json"
hub "壞文件跳過" 'q["token"] == "tok-old"'
exit $fail
