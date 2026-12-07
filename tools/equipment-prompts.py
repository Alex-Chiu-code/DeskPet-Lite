"""產生器材美術的提示詞和構圖草稿（給 Gemini／ChatGPT 生圖用），寫到 art/equipment/gemini-pack/。

    python tools/equipment-prompts.py

- 每張圖一個 .txt（英文提示詞，上面幾行是給人看的：存檔名、要附哪些圖）。
- layout-XX.png：用原本的佔位圖（art/equipment/placeholder/）放在白底上當構圖草稿。程式的物理（籃框、球門的牆、
  鞦韆的轉軸、溜滑梯的路線）是照佔位圖的比例寫在 gear.json 裡的，新圖照這個構圖畫，接進去才不用重調。
- 改了 gear.json 的器材形狀，就要重跑一次。
"""
import os
from PIL import Image

ROOT = os.path.join(os.path.dirname(__file__), "..")
GEAR = os.path.join(ROOT, "art", "equipment", "placeholder")
OUT = os.path.join(ROOT, "art", "equipment", "gemini-pack")
STYLE_REFS = ["style-theme.png", "style-claude-idle.png", "style-gemini-idle.png", "style-kimi-idle.png", "style-deepseek-idle.png"]

STYLE = """STYLE LOCK (same for every image in this set):
- This is a prop for an existing desktop-pet app. The FIRST attached image (style-theme.png) shows exactly the look wanted for every prop in this set: an elegant "celestial princess" playground. The other attached images (style-*-idle.png) are the chibi characters who will play on it, for line weight and scale.
- Match style-theme.png closely: clean dark-brown lineart with a continuous closed outline, soft cel shading (base colour + one soft shadow tone + small highlights), refined and ornate but still cute, the same illustrator and the same level of polish and detail. Not 3D, not a photo, not flat vector clip-art, not pixel art, not a chunky plastic toy.
- Theme and materials (from style-theme.png): ivory / cream painted wood with gold trim, gold rims and small gold finials; deep navy and soft lavender panels with thin gold filigree, crescent moons and little stars; satin bows and flowing ribbons in lavender and soft peach; white lace edging; gold chains; small gold star ornaments. Colour palette: ivory, cream, gold, deep navy, lavender, a touch of peach.
- Decorations must be attached to the prop itself (bows, ribbons, little stars, lace). Keep it to ONE prop: do not add the gazebo, flower pots, plants, loose stars on the ground or any other prop from style-theme.png.
- Background: REAL transparent background (PNG with alpha). If transparent output is not possible, use one flat solid #FF00FF magenta background instead, with no gradient and no anti-aliased halo, and do not use magenta anywhere in the object.
- Nothing else in the image: no characters, no ground, no grass, no cast shadow, no glow, no text, no logo, no frame, no sparkles.
- The object is complete (nothing cut off by the image edge), with a small empty margin on all sides. Whatever stands on the ground touches the bottom margin line.
- SCALE: H = the standing height of one chibi character. Sizes below are given in H so the prop fits the characters.
- LAYOUT: the attached layout-*.png is a rough placeholder that the app's physics is built on. Keep its layout, viewpoint and proportions (where each part is, which side faces where, the overall width-to-height ratio) and redraw it properly in the style above. Do not copy its flat colours or thin lines."""

# (編號, 名字, 佔位圖, 畫布, 附的前面成品, 備註, 要畫什麼)
ITEMS = [
    ("01", "slide", "slide.png", "1536x1024 (landscape)", [], "Draw this one FIRST: it becomes the style anchor for the rest of the set.",
     "A children's playground SLIDE seen from the side. On the LEFT a short ladder with 4 rungs goes straight up to a small platform with a low rail; "
     "from the platform a wide, smoothly curved slide chute runs down to the RIGHT and flattens out near the ground at the far right. "
     "Platform height about 1.5 H, total width about 2.1 H. Ivory wooden ladder and platform with gold-capped posts, a cream chute with deep-navy side panels decorated with gold stars and filigree, a lavender bow on the platform rail."),
    ("02", "swing-frame", "swing-frame.png", "1536x1024 (landscape)", ["01-slide"], "Must match 01-slide in style, line weight and colours.",
     "The FRAME of a single playground SWING: one horizontal top beam with two legs that splay outwards to the left and right down to the ground (a wide A shape), "
     "exactly like the layout picture. Height about 2.0 H, width about 2.5 H. NO seat and NO chains: only the frame, because the seat is a separate image. "
     "One small gold hook under the exact middle of the top beam, where the chains attach. Decorate it like the swing in style-theme.png: ivory wood with gold trim, a peach satin ribbon draped along the top beam with a bow and a gold star in the middle, lavender bows with gold stars at the top of each leg, ribbon tails hanging down the legs."),
    ("03", "swing-seat", "swing-seat.png", "1024x1536 (portrait)", ["01-slide", "02-swing-frame"],
     "The app swings this part left and right around the top centre: keep it symmetric, with both chains meeting at the top centre of the image.",
     "Only the SEAT of the swing from 02-swing-frame with its two chains (or ropes), seen from the front: the two chains start together at the TOP-CENTRE of the image "
     "(the pivot the app rotates around) and spread down to the two ends of a small wooden plank seat at the bottom, forming a tall narrow triangle like the layout picture. "
     "Seat about 0.7 H wide; chains about 1.3 H long. The seat is a small cushioned bench like the one in style-theme.png: lavender cushion with gold piping and a little gold star, ivory-and-gold carved frame. Gold chains. Nothing else."),
    ("04", "seesaw-base", "seesaw-base.png", "1536x1024 (landscape)", ["01-slide"], "",
     "Only the BASE of a playground SEESAW seen from the side: a sturdy short triangular stand with a round pivot hub at the top, about 0.6 H tall and 0.5 H wide, "
     "sitting in the middle of the image like the layout picture (the wide empty space on both sides is where the plank will be). NO plank: the plank is a separate image. Deep-navy panels with gold filigree and a small gold crescent moon emblem, ivory and gold trim."),
    ("05", "seesaw-plank", "seesaw-plank.png", "1536x1024 (landscape)", ["01-slide", "04-seesaw-base"],
     "The app tilts this plank around its centre, so it must be straight, perfectly level and symmetric.",
     "Only the PLANK of the seesaw from 04-seesaw-base, perfectly horizontal, seen from the side: one long, thin wooden board about 1.9 H long (very long and thin, "
     "like the layout picture), with a small handle sticking up near each end and a small round hub mark in the exact centre. Ivory wood with gold edges, a thin deep-navy inlay stripe with tiny gold stars along its length, gold handles with lavender ribbon bows. The plank's centre is the image centre."),
    ("06", "trampoline", "trampoline.png", "1536x1024 (landscape)", ["01-slide"], "The app squashes it a little when someone bounces.",
     "A small round TRAMPOLINE seen from the side and slightly from above, so the top of the mat is a flat wide ellipse. Diameter about 1.5 H, height about 0.5 H, "
     "short ivory legs with gold feet, a soft padded lavender rim with a gold trim and a little lace edge, a deep-navy mat with faint gold stars, small gold springs visible under the pad."),
    ("07", "basketball-hoop", "hoop.png", "1024x1536 (portrait)", ["01-slide"],
     "Important: SIDE view, the hoop opens to the LEFT (the characters shoot from the left).",
     "A playground BASKETBALL HOOP seen exactly from the SIDE, like the layout picture: on the RIGHT a straight pole stands on a small flat base on the ground; "
     "an arm reaches from the top of the pole to the LEFT and holds a backboard, which from the side is a thin vertical board; the orange rim sticks out to the LEFT "
     "of the backboard (from the side the rim is a short flat ellipse) with a white rope net hanging under it. Total height about 2.2 H; rim height about 1.65 H; "
     "rim width about 0.45 H. Nothing in front of the rim on the left side. Style: ivory pole with gold bands and a gold star finial on top, a deep-navy backboard with gold filigree edges and a small gold crescent moon, a gold rim, a white net with a lace-like pattern and a small lavender bow, a navy-and-gold base."),
    ("08", "soccer-goal", "goal.png", "1536x1024 (landscape)", ["01-slide"],
     "Important: SIDE view, the goal mouth faces the LEFT (the characters kick from the left).",
     "A small kid-size SOCCER GOAL seen exactly from the SIDE, like the layout picture: the front post stands straight up at the far LEFT (this is the open mouth, "
     "facing left); from the top of the post the roof of the net slopes gently down to the RIGHT, and at the back on the right a slanted back frame goes down to the ground. "
     "Ivory tubes with gold caps and gold joints, a soft white net with a delicate lace-like pattern, a lavender ribbon bow with a gold star on the top of the front post. About 0.95 H tall and 1.6 H wide."),
    ("09", "basketball", "basketball.png", "1024x1024 (square)", ["01-slide", "07-basketball-hoop"], "Draw it perfectly round: the app spins it.",
     "Only one small BASKETBALL, perfectly round, filling about 80% of the image, seen straight on: a warm peach-orange basketball with deep-navy seams and a few tiny gold stars, soft highlight. Its real size in the app is about 0.18 H."),
    ("10", "soccer-ball", "soccerball.png", "1024x1024 (square)", ["01-slide", "08-soccer-goal"], "Draw it perfectly round: the app spins it.",
     "Only one small SOCCER BALL, perfectly round, filling about 80% of the image, seen straight on, an ivory soccer ball with deep-navy patches and one small gold star, soft highlight. "
     "Its real size in the app is about 0.19 H."),
]


def layout(src, canvas, dst):
    """佔位圖放在白底畫布正中間（照提示詞的畫布比例，四邊留白），當構圖草稿"""
    w, h = (int(v) for v in canvas.split()[0].split("x"))
    w, h = w // 2, h // 2
    im = Image.open(os.path.join(GEAR, src)).convert("RGBA")
    s = min(w * 0.86 / im.width, h * 0.86 / im.height)
    im = im.resize((max(1, int(im.width * s)), max(1, int(im.height * s))), Image.LANCZOS)
    out = Image.new("RGBA", (w, h), (255, 255, 255, 255))
    out.alpha_composite(im, ((w - im.width) // 2, h - im.height - int(h * 0.07)))
    out.convert("RGB").save(dst)


os.makedirs(OUT, exist_ok=True)
for n, name, src, canvas, prev, note, draw in ITEMS:
    guide = f"layout-{n}-{name}.png"
    layout(src, canvas, os.path.join(OUT, guide))
    attach = STYLE_REFS + [guide] + [f"{p} (your approved result)" for p in prev]
    head = [f"# {n}-{name}", "", f"Save as: {n}-{name}.png", f"Image size: {canvas}", "Attach (in this order): " + ", ".join(attach)]
    if note:
        head.append("Note: " + note)
    text = "\n".join(head) + "\n\n---- copy everything below this line into the AI ----\n\n" + STYLE + "\n\nDRAW THIS:\n" + draw + "\n"
    with open(os.path.join(OUT, f"{n}-{name}.txt"), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
print("寫好了：", OUT)
