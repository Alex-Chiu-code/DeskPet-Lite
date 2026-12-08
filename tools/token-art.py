# Token 視窗美術：把 art/token/output 裡選好的圖處理成 app/web/token/ 用的 PNG
#   顯卡：去掉洋紅底（邊緣反混色，不留粉邊）、裁到剩顯卡、縮到寬 384（畫面上 96px，4 倍清晰度）
#   卡背：裁掉外圍深色，只留象牙白外框以內，縮成 300x450，四角圓角
# 用法：python tools/token-art.py   （要 Pillow、numpy）
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "art/token/output"
OUT = ROOT / "app/web/token"

GPUS = {   # 樣子 → 原圖（04、06 原圖是假透明格子，用 Claude 換成洋紅底的 -keyed 版）
    "retro": "01-gpu-retro-v2.jpg",
    "blower": "02-gpu-blower.jpg",
    "titan": "03-gpu-titan.jpg",
    "dual": "04-gpu-dual-keyed.png",
    "triple": "05-gpu-triple.jpg",
    "dc": "06-gpu-dc-keyed.png",
}
CARD_BACK = "07-card-back-v2.jpg"
GPU_W = 384
KEY_LO, KEY_HI = 50.0, 190.0   # 洋紅程度 min(R,B)-G：低於 LO 全不透明，高於 HI 全透明


def key_magenta(path):
    a = np.asarray(Image.open(path).convert("RGB")).astype(np.float64)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    m = np.minimum(r, b) - g
    alpha = 1 - np.clip((m - KEY_LO) / (KEY_HI - KEY_LO), 0, 1)
    # 反混色：半透明的邊是「顏色 × a + 洋紅 × (1-a)」，把洋紅扣掉
    mag = np.array([255.0, 0.0, 255.0])
    safe = np.maximum(alpha, 1e-3)[..., None]
    rgb = np.clip((a - (1 - alpha[..., None]) * mag) / safe, 0, 255)
    rgba = np.dstack([rgb, alpha * 255]).astype(np.uint8)
    im = Image.fromarray(rgba, "RGBA")
    box = im.getchannel("A").point(lambda v: 255 if v > 12 else 0).getbbox()
    pad = 6
    box = (max(0, box[0] - pad), max(0, box[1] - pad), min(im.width, box[2] + pad), min(im.height, box[3] + pad))
    return im.crop(box)


def resize_rgba(im, w):
    h = round(im.height * w / im.width)
    # 先預乘再縮，透明處的顏色才不會滲進邊緣
    pre = im.convert("RGBa").resize((w, h), Image.LANCZOS)
    return pre.convert("RGBA")


def card_back(path):
    im = Image.open(path).convert("RGB")
    a = np.asarray(im).astype(int)
    bright = (a.min(2) > 170)   # 象牙白外框
    rows = np.where(bright.mean(1) > 0.3)[0]
    cols = np.where(bright.mean(0) > 0.3)[0]
    box = (cols[0], rows[0], cols[-1] + 1, rows[-1] + 1)
    im = im.crop(box).resize((300, 450), Image.LANCZOS).convert("RGBA")
    mask = Image.new("L", im.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, im.width - 1, im.height - 1), radius=18, fill=255)
    im.putalpha(mask)
    return im, box


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for kind, name in GPUS.items():
        im = resize_rgba(key_magenta(SRC / name), GPU_W)
        im.save(OUT / f"gpu-{kind}.png", optimize=True)
        print(f"gpu-{kind}.png", im.size)
    cb, box = card_back(SRC / CARD_BACK)
    cb.save(OUT / "card-back.png", optimize=True)
    print("card-back.png", cb.size, "crop", box)


if __name__ == "__main__":
    main()
