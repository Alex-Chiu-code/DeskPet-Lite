"""遊樂器材的佔位圖（DeskPet-Lite 第 5 批）。使用者用 Gemini／ChatGPT 畫好正式圖之前先用這些。
畫在 4 倍大再縮小（反鋸齒）。輸出到 art/equipment/placeholder/（正式圖換上以後只留著當構圖草稿；正式圖是 tools/gear-art.py 做的）。執行：python tools/gear-placeholders.py
座標是 0～1 的比例，當初和 app/web/gear/gear.json 裡的點對得上（換正式圖時重新對過）。"""
from PIL import Image, ImageDraw
import os, math

OUT = os.path.join(os.path.dirname(__file__), '..', 'art', 'equipment', 'placeholder')
SS = 4
INK = (92, 64, 58, 255)       # 線條：深棕（和立繪的描線接近）

def canvas(w, h):
    return Image.new('RGBA', (w * SS, h * SS), (0, 0, 0, 0))

def save(img, name, w, h):
    img.resize((w, h), Image.LANCZOS).save(os.path.join(OUT, name))

def P(pts, w, h):
    return [(x * w * SS, y * h * SS) for x, y in pts]

def slide():
    w, h = 600, 520
    im = canvas(w, h); d = ImageDraw.Draw(im)
    lw = 5 * SS
    # 支架（滑道下面）
    for x0, y0 in ((0.62, 0.55), (0.80, 0.78)):
        d.line(P([(x0, y0), (x0, 1.0)], w, h), fill=INK, width=lw + 2 * SS)
        d.line(P([(x0, y0), (x0, 1.0)], w, h), fill=(236, 200, 150, 255), width=lw - SS)
    # 梯子：兩根柱子＋橫檔
    for x in (0.10, 0.30):
        d.rounded_rectangle(P([(x - 0.022, 0.17), (x + 0.022, 1.0)], w, h), radius=6 * SS, fill=(214, 150, 108, 255), outline=INK, width=lw)
    for i in range(6):
        y = 0.30 + i * 0.13
        d.rounded_rectangle(P([(0.10, y - 0.012), (0.30, y + 0.012)], w, h), radius=4 * SS, fill=(236, 186, 140, 255), outline=INK, width=int(lw * 0.7))
    # 平台
    d.rounded_rectangle(P([(0.06, 0.19), (0.44, 0.25)], w, h), radius=8 * SS, fill=(250, 170, 190, 255), outline=INK, width=lw)
    # 欄杆
    d.arc(P([(0.06, 0.02), (0.44, 0.36)], w, h), 180, 360, fill=INK, width=lw)
    # 滑道：從平台右邊彎下來到右下
    top, bot = [], []
    n = 40
    for i in range(n + 1):
        t = i / n
        x = 0.42 + 0.56 * t
        y = 0.22 + 0.74 * (1 - math.cos(t * math.pi)) / 2
        top.append((x, y - 0.035)); bot.append((x, y + 0.035))
    poly = top + bot[::-1]
    d.polygon(P(poly, w, h), fill=(140, 200, 240, 255), outline=INK)
    d.line(P(top, w, h), fill=INK, width=lw); d.line(P(bot, w, h), fill=INK, width=lw)
    hi = [(x, y + 0.012) for x, y in top]
    d.line(P(hi, w, h), fill=(225, 245, 255, 255), width=3 * SS)
    # 平台下的小星星裝飾
    cx, cy, r = 0.25 * w * SS, 0.105 * h * SS, 14 * SS
    star = [(cx + (r if k % 2 == 0 else r * 0.45) * math.cos(math.pi / 2 + k * math.pi / 5), cy - (r if k % 2 == 0 else r * 0.45) * math.sin(math.pi / 2 + k * math.pi / 5)) for k in range(10)]
    d.polygon(star, fill=(255, 220, 120, 255), outline=INK)
    save(im, 'slide.png', w, h)

def trampoline():
    w, h = 520, 190
    im = canvas(w, h); d = ImageDraw.Draw(im)
    lw = 5 * SS
    # 腳
    for x in (0.16, 0.38, 0.62, 0.84):
        d.line(P([(x, 0.45), (x - 0.03 if x < 0.5 else x + 0.03, 1.0)], w, h), fill=INK, width=lw + 3 * SS)
        d.line(P([(x, 0.45), (x - 0.03 if x < 0.5 else x + 0.03, 1.0)], w, h), fill=(120, 130, 160, 255), width=lw - SS)
    # 外框（藍色軟墊）
    d.ellipse(P([(0.02, 0.10), (0.98, 0.62)], w, h), fill=(110, 170, 235, 255), outline=INK, width=lw)
    # 跳床面
    d.ellipse(P([(0.10, 0.17), (0.90, 0.54)], w, h), fill=(60, 64, 90, 255), outline=INK, width=int(lw * 0.8))
    d.ellipse(P([(0.22, 0.22), (0.60, 0.36)], w, h), fill=(90, 96, 130, 255))
    # 軟墊上的小點
    for k in range(10):
        a = k / 10 * 2 * math.pi
        x = 0.5 + 0.44 * math.cos(a); y = 0.36 + 0.24 * math.sin(a)
        d.ellipse(P([(x - 0.012, y - 0.03), (x + 0.012, y + 0.03)], w, h), fill=(255, 236, 160, 255))
    save(im, 'trampoline.png', w, h)

def swing():
    # 架子（不含座位）：整張畫布就是鞦韆的範圍，座位盪的時候也要在畫布裡
    w, h = 640, 520
    im = canvas(w, h); d = ImageDraw.Draw(im)
    lw = 5 * SS
    wood, wood2 = (214, 150, 108, 255), (236, 186, 140, 255)
    for x0, x1 in ((0.05, 0.17), (0.95, 0.83)):   # 兩邊 A 字腳
        for xb in (x0, x1):
            d.line(P([(0.5 * (x0 + x1), 0.07), (xb, 1.0)], w, h), fill=INK, width=lw + 6 * SS)
            d.line(P([(0.5 * (x0 + x1), 0.07), (xb, 1.0)], w, h), fill=wood, width=lw)
    d.rounded_rectangle(P([(0.06, 0.04), (0.94, 0.10)], w, h), radius=8 * SS, fill=(250, 170, 190, 255), outline=INK, width=lw)
    for x in (0.11, 0.89):
        d.ellipse(P([(x - 0.02, 0.045), (x + 0.02, 0.095)], w, h), fill=wood2, outline=INK, width=int(lw * 0.6))
    save(im, 'swing-frame.png', w, h)
    # 座位＋鏈子：頂端收在圖片上緣正中間（轉軸）
    w, h = 180, 380
    im = canvas(w, h); d = ImageDraw.Draw(im)
    for xe in (0.12, 0.88):   # 繩子：深色描邊＋淺色繩身（深色、淺色背景都看得到）
        d.line(P([(0.5, 0.02), (xe, 0.91)], w, h), fill=INK, width=9 * SS)
        d.line(P([(0.5, 0.02), (xe, 0.91)], w, h), fill=(236, 200, 150, 255), width=5 * SS)
    d.rounded_rectangle(P([(0.02, 0.90), (0.98, 0.985)], w, h), radius=6 * SS, fill=(250, 200, 110, 255), outline=INK, width=5 * SS)
    d.ellipse(P([(0.44, 0.0), (0.56, 0.04)], w, h), fill=(120, 120, 135, 255), outline=INK, width=2 * SS)
    save(im, 'swing-seat.png', w, h)

def seesaw():
    # 底座：整張畫布就是蹺蹺板的範圍（木板翹起來也在裡面）
    w, h = 640, 240
    im = canvas(w, h); d = ImageDraw.Draw(im)
    lw = 5 * SS
    d.polygon(P([(0.5, 0.52), (0.40, 1.0), (0.60, 1.0)], w, h), fill=(140, 200, 240, 255), outline=INK)
    d.line(P([(0.5, 0.52), (0.40, 1.0), (0.60, 1.0), (0.5, 0.52)], w, h), fill=INK, width=lw)
    d.ellipse(P([(0.47, 0.47), (0.53, 0.63)], w, h), fill=(255, 220, 120, 255), outline=INK, width=lw)
    save(im, 'seesaw-base.png', w, h)
    # 木板：水平、左右對稱，轉軸在正中間
    w, h = 640, 44
    im = canvas(w, h); d = ImageDraw.Draw(im)
    d.rounded_rectangle(P([(0.01, 0.12), (0.99, 0.88)], w, h), radius=12 * SS, fill=(250, 170, 190, 255), outline=INK, width=5 * SS)
    for x in (0.06, 0.94):   # 兩端的握把
        d.rounded_rectangle(P([(x - 0.012, 0.0), (x + 0.012, 0.3)], w, h), radius=3 * SS, fill=(236, 186, 140, 255), outline=INK, width=3 * SS)
    d.line(P([(0.05, 0.38), (0.95, 0.38)], w, h), fill=(255, 215, 225, 255), width=3 * SS)
    save(im, 'seesaw-plank.png', w, h)

def hoop():
    # 側面看的籃框，開口朝左：右邊是底座和柱子，柱子頂伸出橫桿接籃板，籃框從籃板往左伸，下面掛網子
    w, h = 300, 600
    im = canvas(w, h); d = ImageDraw.Draw(im)
    lw = 5 * SS
    d.rounded_rectangle(P([(0.55, 0.93), (0.98, 1.0)], w, h), radius=8 * SS, fill=(120, 160, 220, 255), outline=INK, width=lw)   # 底座
    d.rounded_rectangle(P([(0.80, 0.10), (0.87, 0.94)], w, h), radius=6 * SS, fill=(200, 205, 215, 255), outline=INK, width=lw)  # 柱子
    d.rounded_rectangle(P([(0.60, 0.10), (0.84, 0.14)], w, h), radius=6 * SS, fill=(200, 205, 215, 255), outline=INK, width=lw)  # 橫桿
    d.rounded_rectangle(P([(0.58, 0.03), (0.64, 0.31)], w, h), radius=4 * SS, fill=(255, 255, 255, 255), outline=INK, width=lw)  # 籃板
    d.rectangle(P([(0.595, 0.17), (0.625, 0.24)], w, h), outline=(240, 110, 90, 255), width=3 * SS)
    # 網子：從籃框往下收窄
    net = (255, 255, 255, 255)
    for k in range(6):
        t = k / 5
        x0 = 0.21 + (0.57 - 0.21) * t
        x1 = 0.28 + (0.50 - 0.28) * t
        d.line(P([(x0, 0.255), (x1, 0.40)], w, h), fill=INK, width=4 * SS)
        d.line(P([(x0, 0.255), (x1, 0.40)], w, h), fill=net, width=2 * SS)
    for y in (0.30, 0.35, 0.40):
        k = (y - 0.255) / (0.40 - 0.255)
        d.line(P([(0.21 + 0.07 * k, y), (0.57 - 0.07 * k, y)], w, h), fill=INK, width=4 * SS)
        d.line(P([(0.21 + 0.07 * k, y), (0.57 - 0.07 * k, y)], w, h), fill=net, width=2 * SS)
    d.rounded_rectangle(P([(0.18, 0.24), (0.59, 0.265)], w, h), radius=4 * SS, fill=(245, 120, 60, 255), outline=INK, width=4 * SS)   # 籃框
    save(im, 'hoop.png', w, h)

def goal():
    # 側面看的足球門，門口朝左：左邊是門柱（側面看是一根直的），上面和後面是網子
    w, h = 600, 360
    im = canvas(w, h); d = ImageDraw.Draw(im)
    lw = 5 * SS
    net = (255, 255, 255, 255)
    # 網子格線（在屋頂和後網圍起來的範圍裡）
    for k in range(1, 10):
        x = 0.06 + 0.88 * k / 10
        top = 0.06 + 0.12 * k / 10
        d.line(P([(x, top), (x + 0.0, 0.98)], w, h), fill=(255, 255, 255, 150), width=2 * SS)
    for k in range(1, 8):
        y = 0.18 + 0.80 * k / 8
        d.line(P([(0.06, y), (0.90 + 0.08 * (y - 0.18) / 0.80, y)], w, h), fill=(255, 255, 255, 150), width=2 * SS)
    for a, b in (((0.06, 0.06), (0.90, 0.18)), ((0.90, 0.18), (0.98, 0.98))):
        d.line(P([a, b], w, h), fill=INK, width=7 * SS)
        d.line(P([a, b], w, h), fill=net, width=3 * SS)
    d.rounded_rectangle(P([(0.06, 0.95), (0.98, 0.99)], w, h), radius=4 * SS, fill=(220, 220, 225, 255), outline=INK, width=3 * SS)  # 地上的框
    d.rounded_rectangle(P([(0.035, 0.03), (0.085, 1.0)], w, h), radius=8 * SS, fill=(255, 255, 255, 255), outline=INK, width=lw)     # 門柱
    save(im, 'goal.png', w, h)

def balls():
    w = h = 128
    # 籃球
    im = canvas(w, h); d = ImageDraw.Draw(im)
    d.ellipse(P([(0.04, 0.04), (0.96, 0.96)], w, h), fill=(240, 130, 60, 255), outline=INK, width=5 * SS)
    d.line(P([(0.5, 0.05), (0.5, 0.95)], w, h), fill=INK, width=3 * SS)
    d.line(P([(0.05, 0.5), (0.95, 0.5)], w, h), fill=INK, width=3 * SS)
    d.arc(P([(-0.35, 0.1), (0.35, 0.9)], w, h), 300, 60, fill=INK, width=3 * SS)
    d.arc(P([(0.65, 0.1), (1.35, 0.9)], w, h), 120, 240, fill=INK, width=3 * SS)
    save(im, 'basketball.png', w, h)
    # 足球：白底＋五邊形
    im = canvas(w, h); d = ImageDraw.Draw(im)
    d.ellipse(P([(0.04, 0.04), (0.96, 0.96)], w, h), fill=(255, 255, 255, 255), outline=INK, width=5 * SS)
    def pent(cx, cy, r, rot):
        return [(cx + r * math.cos(rot + i * 2 * math.pi / 5), cy + r * math.sin(rot + i * 2 * math.pi / 5)) for i in range(5)]
    d.polygon(P(pent(0.5, 0.5, 0.15, -math.pi / 2), w, h), fill=(60, 60, 70, 255))
    for i in range(5):
        a = -math.pi / 2 + i * 2 * math.pi / 5
        cx, cy = 0.5 + 0.40 * math.cos(a), 0.5 + 0.40 * math.sin(a)
        d.line(P([(0.5 + 0.15 * math.cos(a), 0.5 + 0.15 * math.sin(a)), (cx, cy)], w, h), fill=INK, width=3 * SS)
        d.pieslice(P([(cx - 0.12, cy - 0.12), (cx + 0.12, cy + 0.12)], w, h), 0, 360, fill=(60, 60, 70, 255))
    d.ellipse(P([(0.04, 0.04), (0.96, 0.96)], w, h), outline=INK, width=5 * SS)
    # 球外面的部分擦掉（五邊形畫出界了）
    mask = canvas(w, h); ImageDraw.Draw(mask).ellipse(P([(0.02, 0.02), (0.98, 0.98)], w, h), fill=(255, 255, 255, 255))
    im.putalpha(Image.composite(im.getchannel('A'), Image.new('L', im.size, 0), mask.getchannel('A')))
    save(im, 'soccerball.png', w, h)

if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    slide(); trampoline(); swing(); seesaw(); hoop(); goal(); balls()
    print('ok')
