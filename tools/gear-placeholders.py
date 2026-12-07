"""遊樂器材的佔位圖（DeskPet-Lite 第 5 批）。使用者用 Gemini／ChatGPT 畫好正式圖之前先用這些。
畫在 4 倍大再縮小（反鋸齒）。輸出到 app/web/gear/。執行：python tools/gear-placeholders.py
座標是 0～1 的比例，和 app/web/gear/gear.json 裡的點對得上。"""
from PIL import Image, ImageDraw
import os, math

OUT = os.path.join(os.path.dirname(__file__), '..', 'app', 'web', 'gear')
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

if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    slide(); trampoline(); swing(); seesaw()
    print('ok')
