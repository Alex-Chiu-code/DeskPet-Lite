"""陽台圖：把 Gemini 畫的整張陽台切成三段，寫到 app/web/balcony/。

用法：python tools/balcony-art.py art/balcony/output/<圖>.png

- 去掉背景的雜點（Gemini 透明圖周圍常有半透明的小點）
- 切成左端、中段（6 根欄杆柱＋1 個托架，可以重複鋪）、右端
- 寫 balcony.json：height（DIP 高）、floor（站的那條線在高度的比例）

切的位置是照 2026-12-08 那張圖量的（欄杆柱間距 64.25 px）。換了一張構圖不一樣的圖，要重量 CUT_*、FLOOR_Y。
"""
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "app" / "web" / "balcony"

TOP, BOTTOM = 348, 708          # 上下裁切（金色小圓頂到托架底）
LEFT, RIGHT = 70, 1530          # 左右裁切
CUT_A, CUT_B = 415, 800         # 中段：兩根欄杆柱中間的空隙，6 根柱子（6 × 64.25）
CUT_C = 1185                    # 右端從這裡開始（和 CUT_A 左右對稱）
FLOOR_Y = 572                   # 石板頂面中間：腳踩的地方
HEIGHT_DIP = 74                 # 遊戲裡的高度（DIP），欄杆到腳大約是角色的 0.3 倍高
ERASE = [(360, 542, 406, 556)]  # 擦掉：左端欄杆下的小石墩（右端切不到它那一個，留著會左右不對稱）


def clean(img: Image.Image) -> Image.Image:
    """半透明的雜點：附近 4 px 內沒有實心的地方就清掉"""
    a = img.getchannel("A")
    solid = a.point(lambda v: 255 if v >= 230 else 0).filter(ImageFilter.MaxFilter(9))
    arr = np.array(img)
    keep = np.array(solid) > 0
    arr[..., 3] = np.where(keep, arr[..., 3], 0)
    return Image.fromarray(arr)


def main(src: str) -> None:
    img = clean(Image.open(src).convert("RGBA"))
    arr = np.array(img)
    for x0, y0, x1, y1 in ERASE:
        arr[y0:y1, x0:x1, 3] = 0
    img = Image.fromarray(arr)
    OUT.mkdir(parents=True, exist_ok=True)
    pieces = {
        "left": (LEFT, CUT_A),
        "mid": (CUT_A, CUT_B),
        "right": (CUT_C, RIGHT),
    }
    for name, (x0, x1) in pieces.items():
        img.crop((x0, TOP, x1, BOTTOM)).save(OUT / f"{name}.png", optimize=True)
    spec = {
        "height": HEIGHT_DIP,
        "floor": round((FLOOR_Y - TOP) / (BOTTOM - TOP), 4),
        "left": "left.png",
        "mid": "mid.png",
        "right": "right.png",
    }
    (OUT / "balcony.json").write_text(json.dumps(spec, ensure_ascii=False) + "\n", encoding="utf-8")
    # 預覽：左端＋中段兩次＋右端
    parts = [Image.open(OUT / f"{n}.png") for n in ("left", "mid", "mid", "right")]
    w = sum(p.width for p in parts)
    prev = Image.new("RGBA", (w, BOTTOM - TOP), (40, 60, 90, 255))
    x = 0
    for p in parts:
        prev.alpha_composite(p, (x, 0))
        x += p.width
    prev.save(ROOT / "art" / "balcony" / "output" / "preview-tiled.png")
    print("寫好了：", OUT, spec)


if __name__ == "__main__":
    main(sys.argv[1])
