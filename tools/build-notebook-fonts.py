#!/usr/bin/env python3
"""小本子的八款角色字体：按面板上会用到的字做子集，出 app/web/fonts/notebook/*.woff2。

只在开发机上跑（要 fontTools 和 brotli：pip install fonttools brotli）。源字体放 ~/.cache/crosspet-fonts/，
没有就打印下载地址退出。用到的字 = notebook-themes.js、notebook.js、notebook-lines.js、notebook-friends.js、notebook-events.js、pair-chat.js、pet-talk.js 里的所有字 + 各角色 character.json 的
name / notebook / milestones + ASCII、常用中文标点。子集里没有的字（比如以后新写的批注）会回退到系统字体，
改了台词重跑一次就好：

    python3 tools/build-notebook-fonts.py
"""
import json
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
SRC = pathlib.Path.home() / ".cache" / "deskpet-lite-fonts"
OUT = ROOT / "app" / "web" / "fonts" / "notebook"

# 输出名, 源文件, 下载地址（都是 SIL Open Font License 1.1）
# 霞鹜文楷声明了保留字体名（「霞鹜」「LXGW」等）：OFL 不许改过的版本（子集也算）沿用，子集改名 Notebook Kai（RENAME）
RENAME = {"notebook-kai": "Notebook Kai"}
FONTS = [
    ("notebook-kai", "LXGWWenKai-Regular.ttf", "https://github.com/lxgw/LxgwWenKai/releases (LXGWWenKai-Regular.ttf)"),
    ("zcool-kuaile", "ZCOOLKuaiLe-Regular.ttf", "https://github.com/google/fonts/tree/main/ofl/zcoolkuaile"),
    ("zcool-xiaowei", "ZCOOLXiaoWei-Regular.ttf", "https://github.com/google/fonts/tree/main/ofl/zcoolxiaowei"),
    ("zcool-qingke-huangyou", "ZCOOLQingKeHuangYou-Regular.ttf", "https://github.com/google/fonts/tree/main/ofl/zcoolqingkehuangyou"),
    ("ma-shan-zheng", "MaShanZheng-Regular.ttf", "https://github.com/google/fonts/tree/main/ofl/mashanzheng"),
    ("long-cang", "LongCang-Regular.ttf", "https://github.com/google/fonts/tree/main/ofl/longcang"),
    ("zhi-mang-xing", "ZhiMangXing-Regular.ttf", "https://github.com/google/fonts/tree/main/ofl/zhimangxing"),
    ("xiaolai", "Xiaolai-Regular.ttf", "https://github.com/lxgw/kose-font/releases (Xiaolai-Regular.ttf)"),
]

# DeskPet-Lite：繁體（預設）用的字型。上面那組是简体模式用的原字型（子集照舊用简体文字做）。
# 全部改名成 Notebook … TC：其中內海字體、辰宇落雁體聲明了保留字體名，OFL 不許修改版沿用；乾脆每套都改名，一致又安全。
# 輸出名, 源文件, 下載地址, 改名後的字族名, 可變字型要固定的粗細（None = 不是可變字型）
FONTS_TC = [
    ("notebook-kai-tc", "LXGWWenKaiTC-Regular.ttf", "https://github.com/google/fonts/tree/main/ofl/lxgwwenkaitc", "Notebook Kai TC", None),        # Claude
    ("notebook-round-tc", "Huninn-Regular.ttf", "https://github.com/google/fonts/tree/main/ofl/huninn", "Notebook Round TC", None),             # DeepSeek、豆包（jf open 粉圓）
    ("notebook-sung-tc", "ChironSungHK[wght].ttf", "https://github.com/google/fonts/tree/main/ofl/chironsunghk", "Notebook Sung TC", 400),      # GPT（昭源宋體）
    ("notebook-goround-tc", "ChironGoRoundTC[wght].ttf", "https://github.com/google/fonts/tree/main/ofl/chirongoroundtc", "Notebook GoRound TC", 900),  # Gemini（昭源甜圓 粗）
    ("notebook-xiaolai-tc", "Xiaolai-Regular.ttf", "https://github.com/lxgw/kose-font/releases (Xiaolai-Regular.ttf，完整版含繁體)", "Notebook Xiaolai TC", None),  # Kimi
    ("notebook-hand-tc", "NaikaiFont-Regular.ttf", "https://github.com/max32002/naikaifont (tw/NaikaiFont-Regular.ttf)", "Notebook Hand TC", None),  # GLM（內海字體）
    ("notebook-jason-tc", "JasonHandwriting1.ttf", "https://github.com/jasonhandwriting/JasonHandwriting", "Notebook Jason TC", None),         # Grok（清松手寫體 1）
    ("notebook-luoyan-tc", "ChenYuluoyan-2.0-Thin.ttf", "https://github.com/Chenyu-otf/chenyuluoyan_thin/releases", "Notebook Luoyan TC", None),  # 千問（辰宇落雁體）
]


def wanted_text() -> str:
    parts = []
    # 第二页用各人的字写留言、回复和「最近她们聊了什么」（每对台词、群聊、反应），这些文案都要进子集
    for name in ("notebook-themes.js", "notebook.js", "notebook.html", "notebook-lines.js", "notebook-friends.js", "notebook-events.js", "pair-chat.js", "pet-talk.js", "settings.html", "tokens.html", "whats-new.js"):  # DeskPet-Lite：設置、Token 視窗的標題也用各人的字（ui-books.css）
        parts.append((ROOT / "app" / "web" / name).read_text(encoding="utf-8"))
    for cj in sorted((ROOT / "characters").glob("*/character.json")):
        try:
            c = json.loads(cj.read_text(encoding="utf-8"))
        except Exception:
            continue
        parts.append(json.dumps([c.get("name"), c.get("notebook"), c.get("milestones")], ensure_ascii=False))
    parts.append("".join(chr(i) for i in range(0x20, 0x7F)))
    parts.append("，。、；：？！…—～·「」『』（）《》“”‘’　")
    return "".join(parts)


def t2s_map() -> dict:
    """简体模式的對照表（app/web/lang-t2s.js）：程式裡的文字現在是繁體，简体字型的子集要用轉回简体的文字做"""
    text = (ROOT / "app" / "web" / "lang-t2s.js").read_text(encoding="utf-8")
    start = text.index("{", text.index("__deskpetT2S"))   # 註解裡可能有大括號：從變數名後面開始找
    return json.loads(text[start:text.rindex("}") + 1])


def rename(font, family: str) -> None:
    for rec in list(font["name"].names):
        if rec.nameID in (1, 16):
            rec.string = family
        elif rec.nameID in (4,):
            rec.string = family + " Regular"
        elif rec.nameID in (3, 6):
            rec.string = family.replace(" ", "") + "-Regular"
        elif rec.nameID == 17:
            rec.string = "Regular"


def build_tc() -> int:
    """繁體字型：python tools/build-notebook-fonts.py --tc"""
    missing = [(f, url) for _, f, url, _, _ in FONTS_TC if not (SRC / f).exists()]
    if missing:
        print(f"缺源字型，放進 {SRC}/ 後重跑：")
        for f, url in missing:
            print(f"  {f}  ← {url}")
        return 1
    from fontTools import subset
    from fontTools.ttLib import TTFont
    from fontTools.varLib import instancer

    chars = "".join(sorted({ch for ch in wanted_text() if ord(ch) >= 0x20}))
    OUT.mkdir(parents=True, exist_ok=True)
    total = 0
    for out, src, _, family, weight in FONTS_TC:
        opts = subset.Options()
        opts.flavor = "woff2"
        opts.layout_features = ["*"]
        opts.name_IDs = ["*"]
        opts.notdef_outline = True
        font = TTFont(str(SRC / src))
        if weight is not None:   # 可變字型：固定成一個粗細，檔案小很多，CSS 也不用另外指定
            font = instancer.instantiateVariableFont(font, {"wght": weight})
        s = subset.Subsetter(opts)
        s.populate(text=chars)
        s.subset(font)
        rename(font, family)
        dest = OUT / f"{out}.woff2"
        font.flavor = "woff2"
        font.save(str(dest))
        total += dest.stat().st_size
        print(f"{dest.relative_to(ROOT)}  {dest.stat().st_size // 1024} KB")
    print(f"{len(chars)} 個字，一共 {total // 1024} KB")
    return 0


def build_bubble() -> int:
    """DPA 風格對話框的字型（jf open 粉圓）：python tools/build-notebook-fonts.py --bubble
    子集 = 網頁（app/web 的 html、js）和所有 character.json 裡出現的字。改名 Bubble Round TC（和小本子的一樣，避開保留字型名的問題）。
    简体模式不用它，沿用原版對話框的字型（粉圓缺很多简体字，混著字型很難看）"""
    src = SRC / "Huninn-Regular.ttf"
    if not src.exists():
        print(f"缺源字型，放進 {SRC}/ 後重跑：")
        print("  Huninn-Regular.ttf  ← https://github.com/google/fonts/tree/main/ofl/huninn")
        return 1
    from fontTools import subset
    from fontTools.ttLib import TTFont

    web = ROOT / "app" / "web"
    parts = [f.read_text(encoding="utf-8") for f in sorted(web.glob("*.html")) + sorted(web.glob("*.js")) if f.name != "lang-t2s.js"]
    parts += [cj.read_text(encoding="utf-8") for cj in sorted((ROOT / "characters").glob("*/character.json"))]
    parts.append("".join(chr(i) for i in range(0x20, 0x7F)))
    parts.append("，。、；：？！…—～·「」『』（）《》“”‘’　♪♡☆★")
    chars = "".join(sorted({ch for ch in "".join(parts) if ord(ch) >= 0x20}))
    opts = subset.Options()
    opts.flavor = "woff2"
    opts.layout_features = ["*"]
    opts.name_IDs = ["*"]
    opts.notdef_outline = True
    font = TTFont(str(src))
    s = subset.Subsetter(opts)
    s.populate(text=chars)
    s.subset(font)
    rename(font, "Bubble Round TC")
    dest = ROOT / "app" / "web" / "fonts" / "bubble-round-tc.woff2"
    font.flavor = "woff2"
    font.save(str(dest))
    print(f"{dest.relative_to(ROOT)}  {dest.stat().st_size // 1024} KB，{len(chars)} 個字")
    return 0


def main() -> int:
    if "--tc" in sys.argv[1:]:
        return build_tc()
    if "--bubble" in sys.argv[1:]:
        return build_bubble()
    missing = [(f, url) for _, f, url in FONTS if not (SRC / f).exists()]
    if missing:
        print(f"缺源字体，放进 {SRC}/ 后重跑：")
        for f, url in missing:
            print(f"  {f}  ← {url}")
        return 1
    from fontTools import subset

    m = t2s_map()
    text = "".join(m.get(ch, ch) for ch in wanted_text())   # 简体模式顯示的是轉回简体的字
    chars = sorted({ch for ch in text if ord(ch) >= 0x20})
    OUT.mkdir(parents=True, exist_ok=True)
    total = 0
    for out, src, _ in FONTS:
        opts = subset.Options()
        opts.flavor = "woff2"
        opts.layout_features = ["*"]
        opts.name_IDs = ["*"]
        opts.notdef_outline = True
        font = subset.load_font(str(SRC / src), opts)
        s = subset.Subsetter(opts)
        s.populate(text="".join(chars))
        s.subset(font)
        if out in RENAME:
            rename(font, RENAME[out])
        dest = OUT / f"{out}.woff2"
        subset.save_font(font, str(dest), opts)
        total += dest.stat().st_size
        print(f"{dest.relative_to(ROOT)}  {dest.stat().st_size // 1024} KB")
    print(f"{len(chars)} 个字，一共 {total // 1024} KB")
    return 0


if __name__ == "__main__":
    sys.exit(main())
