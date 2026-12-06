#!/bin/sh
# 多桌寵：額外那幾只第一次出現放在哪（Mac 版 App.companionSlots 的純計算），先 app/build.sh 編譯，再 tests/companion_place_probe.sh
# 參數：主桌寵 x y 寬 高、幾隻、每隻寬 高、可見區 x y 寬 高（屏幕點，y 向上）；每行打印一隻的 x y 寬 高
# 規則：放在主桌寵左邊，放不下放右邊，再放不下往上一排；每隻都在可見區裡、兩兩不重疊、不壓著主桌寵（Review Focus 5）
set -eu
cd "$(dirname "$0")/.."
BIN=build/DeskPet-Lite.app/Contents/MacOS/DeskPet-Lite
fail=0
MODE=--companion-place-probe
run() {   # 和 window_place_probe.sh 一樣 5 秒超時：參數不認識時 App 會當成正常啟動，別真開出一隻桌寵來
  perl -e 'alarm 5; exec @ARGV' "$BIN" "$MODE" "$@" 2>/dev/null || true
}
# 名字 主桌寵(4) 幾隻 寬 高 可見區(4)：幾隻都要有、都在可見區裡、兩兩不重疊、不壓主桌寵
# SHARE=59/362：只比去掉頂上氣泡空白的那部分（屏幕放不下整窗口時允許壓著氣泡空白）
# SIDE=0.065：左右再各去掉這麼多（屏幕排不下時左右相鄰的壓著兩邊的透明邊，見 App.sideShare）
SHARE=0
SIDE=0
check_layout() {
  name=$1; shift
  count=$5; mx=$1; my=$2; mw=$3; mh=$4; vx=$8; vy=$9; vw=${10}; vh=${11}
  out=$(run "$@")
  verdict=$(printf '%s\n' "$out" | awk -v s="$SHARE" -v e="$SIDE" -v n="$count" -v mx="$mx" -v my="$my" -v mw="$mw" -v mh="$mh" \
      -v vx="$vx" -v vy="$vy" -v vw="$vw" -v vh="$vh" '
    BEGIN { k = 0 }
    NF == 4 { X[k] = $1; x[k] = $1 + $3 * e; y[k] = $2; W[k] = $3; w[k] = $3 * (1 - 2 * e); H[k] = $4; h[k] = $4 * (1 - s); k++ }
    function over(ax, ay, aw, ah, bx, by, bw, bh) { return ax < bx + bw - 0.01 && bx < ax + aw - 0.01 && ay < by + bh - 0.01 && by < ay + ah - 0.01 }
    END {
      if (k != n) { print "只有 " k + 0 " 只（要 " n " 只）"; exit }
      for (i = 0; i < k; i++) {
        if (X[i] < vx - 0.01 || y[i] < vy - 0.01 || X[i] + W[i] > vx + vw + 0.01 || y[i] + H[i] > vy + vh + 0.01) { print "第 " i + 1 " 只出了可見區：" X[i] " " y[i]; exit }
        if (over(x[i], y[i], w[i], h[i], mx + mw * e, my, mw * (1 - 2 * e), mh * (1 - s))) { print "第 " i + 1 " 只壓著主桌寵：" x[i] " " y[i]; exit }
        for (j = 0; j < i; j++) if (over(x[i], y[i], w[i], h[i], x[j], y[j], w[j], h[j])) { print "第 " j + 1 " 和第 " i + 1 " 只重疊"; exit }
      }
      print "ok"
    }')
  if [ "$verdict" = "ok" ]; then echo "PASS $name"; else echo "FAIL $name：$verdict"; fail=1; fi
}
# 名字 期望第幾行 期望輸出 參數…：檢查某一隻的具體位置（左邊先、放不下放右邊、再往上一排）
check_slot() {
  name=$1; line=$2; want=$3; shift 3
  got=$(run "$@" | sed -n "${line}p")
  [ -n "$got" ] || got="（沒有輸出）"
  if [ "$got" = "$want" ]; then echo "PASS $name"; else echo "FAIL $name：期望 $want，得到 $got"; fail=1; fi
}
# Review Focus 5：主桌寵在屏幕右下（默認位置：右邊留 40、底下 100），叫出 12 只
check_layout bottom-right-12 1620 100 260 362 12 260 362 0 0 1920 1055
# 第一隻緊挨在主桌寵左邊、底邊對齊
check_slot first-left 1 "1360 100 260 362" 1620 100 260 362 1 260 362 0 0 1920 1055
# 左邊排滿了（6 只）：右邊放不下，第 7 只往上一排，先放在主桌寵正上方
check_slot row-up 7 "1620 462 260 362" 1620 100 260 362 7 260 362 0 0 1920 1055
# 主桌寵在屏幕最左邊：左邊放不下，放右邊
check_slot left-edge-right 1 "300 100 260 362" 40 100 260 362 1 260 362 0 0 1920 1055
check_layout left-edge-5 40 100 260 362 5 260 362 0 0 1920 1055
# 副屏（可見區不從 0 開始）、主桌寵貼邊縮進屏幕外一半：照樣都在可見區裡
check_layout second-screen -2050 400 260 362 6 260 362 -1920 80 1920 1000
# 文字放大後畫布比人物寬（每隻比主桌寵窄 / 寬）：也不重疊
check_layout wider-main 1500 100 348 341 8 260 362 0 0 1920 1055
check_layout wider-companion 1620 100 260 362 8 348 341 0 0 1920 1055
# 筆記本屏幕（可見區高 859，兩排整窗口要 862）、主桌寵在右上：整窗口只排得下一排 3 格；
# 6 只要壓著氣泡空白排成兩排，人物不重疊（以前後 3 只疊在前 3 只上）
SHARE=$(awk 'BEGIN { print 59 / 362 }')
check_layout laptop-two-rows 1164 513 310 431 6 310 431 0 85 1512 859
# 主桌寵在屏幕中間偏下（11-02 截圖）：和她底邊對齊往上、往下都差一點排不下第二排，以前後 3 只錯開 24 點疊在前 3 只上；
# 現在改按屏幕底邊 / 頂邊對齊排兩排
check_layout laptop-middle-300 1164 300 310 431 6 310 431 0 85 1512 859
check_layout laptop-middle-200 1164 200 310 431 6 310 431 0 85 1512 859
check_layout laptop-middle-400 1164 400 310 431 6 310 431 0 85 1512 859
# 一隻一隻放（11-02 第二次截圖）：以前每隻按已經站著幾隻排格子，前 3 只在主桌寵那排、後 3 只換成貼屏幕底邊的排法，對不上就疊了；
# 記過的位置（拖過的）佔了後面要用的格子也不用
MODE=--companion-seq-probe
check_layout seq-middle 1146 381 310 431 6 310 431 0 83 1512 874
check_layout seq-saved 1146 381 310 431 6 310 431 0 83 1512 874 60 245 463 198 964 513
check_layout seq-saved-few 1146 381 310 431 3 310 431 0 83 1512 874 463 198 60 245
# 主桌寵在屏幕正中間（11-03 截圖）：左邊 618 點放兩列整窗口差 2 點，以前只排得下 4 格，第 5、6 只錯開 48 點疊在前面那隻上；
# 現在左右相鄰壓著兩邊的透明邊排（人物、名牌、額度條不壓）
SIDE=0.065
check_layout seq-center-6 618 338 310 431 6 310 431 0 86 1512 871
MODE=--companion-place-probe
check_layout center-6 618 338 310 431 6 310 431 0 86 1512 871
SIDE=0
SHARE=0
check_layout laptop-three-fit 1164 513 310 431 3 310 431 0 85 1512 859
# 屏幕太小放不下：只要求都在可見區裡（重疊躲不開）
out=$(run 1100 100 260 362 20 260 362 0 0 1440 875)
bad=$(printf '%s\n' "$out" | awk 'NF == 4 { k++; if ($1 < -0.01 || $2 < -0.01 || $1 + $3 > 1440.01 || $2 + $4 > 875.01) b++ } END { if (k != 20) print "只有 " k + 0 " 只"; else if (b) print b " 只出了可見區"; else print "ok" }')
if [ "$bad" = "ok" ]; then echo "PASS too-many-clamped"; else echo "FAIL too-many-clamped：$bad"; fail=1; fi
exit $fail
