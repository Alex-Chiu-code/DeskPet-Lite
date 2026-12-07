"""把 Gemini 生的器材圖（art/equipment/output/，洋紅底 JPG）做成遊戲用的圖，寫到 app/web/gear/。

    python tools/gear-art.py            （要 Pillow、numpy）

- 去背：洋紅程度 min(R,B)-G 越高越透明；半透明的邊扣掉背景色；JPG 混進細線的洋紅把綠色拉回來。
- 裁到物件邊緣（底邊就是地面），縮成遊戲裡大約 2 倍大（gear.json 的 height 是人物 100% 時的 DIP）。
- 蹺蹺板：底座圖要和木板一樣寬（零件 width = 1.0），所以把底座放在木板寬的透明畫布正中間、底部。
- 換了圖、重生了哪一張，重跑這個；形狀變了要再對 gear.json 的點和牆。
原本的佔位圖在 art/equipment/placeholder/（tools/gear-placeholders.py 畫的）。
"""
import os
import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(__file__), "..")
SRC = os.path.join(ROOT, "art", "equipment", "output")
DST = os.path.join(ROOT, "app", "web", "gear")


def key(name, spill=28):
    im = np.asarray(Image.open(os.path.join(SRC, name + ".jpg")).convert("RGB")).astype(np.float32)
    edge = np.concatenate([im[0], im[-1], im[:, 0], im[:, -1]])
    bg = np.median(edge, axis=0)
    m = np.minimum(im[..., 0], im[..., 2]) - im[..., 1]
    mb = min(bg[0], bg[2]) - bg[1]
    a = 1 - np.clip((m - 0.30 * mb) / (0.50 * mb), 0, 1)
    aa = np.maximum(a, 1e-3)[..., None]
    col = np.clip((im - (1 - aa) * bg) / aa, 0, 255)
    # 物件本身的薰衣草紫 min(R,B)-G 只有 10～20；比 spill 多的是混進來的洋紅
    col[..., 1] = np.maximum(col[..., 1], np.minimum(col[..., 0], col[..., 2]) - spill)
    img = Image.fromarray(np.dstack([col, a * 255]).astype(np.uint8), "RGBA")
    al = np.asarray(img.getchannel("A"))
    ys, xs = np.where(al > 40)
    return img.crop((xs.min(), ys.min(), xs.max() + 1, ys.max() + 1))


def fit_h(img, h):
    return img.resize((max(1, round(img.width * h / img.height)), h), Image.LANCZOS)


def save(img, file):
    img.save(os.path.join(DST, file), optimize=True)
    print(f"{file:18} {img.size}")


save(fit_h(key("01-slide"), 840), "slide.png")
save(fit_h(key("02-swing-frame"), 720), "swing-frame.png")
save(fit_h(key("03-swing-seat"), 552), "swing-seat.png")
save(fit_h(key("06-trampoline"), 280), "trampoline.png")
save(fit_h(key("07-basketball-hoop"), 800), "hoop.png")
save(fit_h(key("08-soccer-goal", spill=6), 300), "goal.png")   # 網子很細，洋紅混得多，拉重一點
for n, f in (("09-basketball", "basketball.png"), ("10-soccer-ball", "soccerball.png")):
    b = key(n); s = max(b.size)
    sq = Image.new("RGBA", (s, s)); sq.alpha_composite(b, ((s - b.width) // 2, (s - b.height) // 2))
    save(sq.resize((128, 128), Image.LANCZOS), f)

# 蹺蹺板：木板 347 DIP 寬（2 倍 = 694 px），底座的軸心離地 60 DIP，整張 130 DIP 高
plank = key("05-seesaw-plank")
plank = plank.resize((694, round(plank.height * 694 / plank.width)), Image.LANCZOS)
save(plank, "seesaw-plank.png")
base = fit_h(key("04-seesaw-base"), 150)           # 圓軸心在底座圖的 0.2 高 → 離地 120 px
canvas = Image.new("RGBA", (694, 260))
canvas.alpha_composite(base, ((694 - base.width) // 2, 260 - base.height))
save(canvas, "seesaw-base.png")
