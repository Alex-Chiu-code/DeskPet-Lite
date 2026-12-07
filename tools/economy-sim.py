"""Token 經濟與抽卡的數值模擬（設計見 docs/superpowers/specs/lite-modes-design.md 的 B-1）。

加了新角色、新姿態，或想調數值時跑一次：
    python tools/economy-sim.py
會印出：到最後一張顯卡要幾小時、每小時抽幾抽、全圖鑑平均要幾抽／幾小時。
"""
import os
import random
import re
import statistics

# ---- 顯卡（參考 DeskPet HD economy.py；價格成長改成 3.85）----
PROD_BASE, PROD_GROWTH = 1.0, 3.0
PRICE_FIRST, PRICE_GROWTH = 1500, 3.85
OC_MAX, OC_STEP = 10, .15
GPU_COUNT = 25
START_TOKENS = 1000

# ---- 抽卡 ----
PULL_SHARE = .20          # 標準進度：收入的兩成拿去抽卡
PULLS_PER_HOUR = 15       # 標準進度每小時抽幾抽
RARITY = {"N": .85, "SR": .10, "SSR": .05}
NEW_BIAS = .50            # 新卡保底：抽完稀有度後，這個機率保證是該稀有度裡還沒有的


def prod(t, oc):
    return PROD_BASE * PROD_GROWTH ** t * (1 + OC_STEP * oc)


def price(t):
    return PRICE_FIRST * PRICE_GROWTH ** (t - 1)


def oc_price(t, oc):
    return prod(t, 0) * 60 * 1.32 ** oc


def reference(dt=10):
    """標準進度：兩成收入抽卡，其餘貪心買回本最快的（升級或超頻）。回傳 (總小時, 每小時的產出)。"""
    bal, t, oc, secs, hourly = START_TOKENS, 0, 0, 0, []
    while t < GPU_COUNT - 1:
        p = prod(t, oc)
        bal += p * dt * (1 - PULL_SHARE)
        secs += dt
        if secs % 3600 == 0:
            hourly.append(p)
        while True:
            opts = [("up", price(t + 1), prod(t + 1, 0) - p)]
            if oc < OC_MAX:
                opts.append(("oc", oc_price(t, oc), prod(t, oc + 1) - p))
            kind, cost, gain = min((o for o in opts if o[2] > 0), key=lambda o: o[1] / o[2])
            if bal < cost:
                break
            bal -= cost
            t, oc = (t + 1, 0) if kind == "up" else (t, oc + 1)
            p = prod(t, oc)
    return secs / 3600, hourly


def pull_cost(n, hourly):
    """第 n 抽（從 0 起）的價格：標準進度第 n/15 小時的產出 × 48 秒。"""
    h = min(int(n / PULLS_PER_HOUR), len(hourly) - 1)
    return PULL_SHARE * hourly[h] * 3600 / PULLS_PER_HOUR


def cards():
    root = os.path.join(os.path.dirname(__file__), "..", "characters")
    count = {"N": 0, "SR": 0, "SSR": 0}
    for ch in os.listdir(root):
        d = os.path.join(root, ch)
        if not os.path.isdir(d) or ch.startswith("egg-"):
            continue
        for f in os.listdir(d):
            if not f.endswith(".webp"):
                continue
            p = f[:-5]
            if re.match(r"(edge_|idle-blink|idle$|avatar|portrait|mini|clawd)", p):
                continue
            count["SSR" if p.startswith("fest_") else "SR" if p.startswith("greet_") else "N"] += 1
    return count


def complete(count, rng):
    owned = {k: 0 for k in count}
    total, n = sum(count.values()), 0
    keys, weights = list(RARITY), list(RARITY.values())
    while sum(owned.values()) < total:
        n += 1
        r = rng.choices(keys, weights)[0]
        if owned[r] < count[r] and (rng.random() < NEW_BIAS or rng.random() < 1 - owned[r] / count[r]):
            owned[r] += 1
    return n


if __name__ == "__main__":
    hours, hourly = reference()
    print(f"最後一張顯卡：約 {hours:.0f} 小時")
    print(f"抽卡價格：第 1 抽 {pull_cost(0, hourly):,.0f}，第 1500 抽 {pull_cost(1500, hourly):,.3g}")
    count = cards()
    print(f"圖鑑 {sum(count.values())} 張：{count}")
    rng = random.Random(1)
    runs = sorted(complete(count, rng) for _ in range(200))
    mean = statistics.mean(runs)
    print(f"全圖鑑平均 {mean:.0f} 抽 ≈ {mean / PULLS_PER_HOUR:.0f} 小時；"
          f"九成落在 {runs[10] / PULLS_PER_HOUR:.0f}～{runs[190] / PULLS_PER_HOUR:.0f} 小時")
