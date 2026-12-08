# 陽台美術

給 Gemini 生圖用，一張圖：`gemini-pack/01-balcony.txt`。

## 怎麼用

1. 開一個新的 Gemini 對話。
2. 照 `01-balcony.txt` 的「Attach」順序上傳圖：
   - `style-theme.png` 是器材那套的星月公主風範本。
   - `style-*-idle.png` 是角色立繪，用來對線條粗細和大小。
   - `layout-balcony.png` 是程式現在畫的暫代陽台，也是構圖草稿。
3. 把「copy everything below this line」底下那整段英文貼上，一字不改。
4. 存成 `01-balcony.png`，放進 `output/`。不滿意可以多畫幾版，存成 `01-balcony-v2.png` 這樣，最後挑一張。

## 一定要對的地方

- 正面看，左右對稱。
- 中間的瓶形欄杆柱一模一樣、等距排。程式會把中段切下來重複鋪，所以陽台能拉寬拉窄。
- 石板頂面（她們站的地方）是一條水平直線。
- 沒有牆、門、天空、植物、影子、文字。
- 背景透明。不能透明的話，用洋紅色 #FF00FF 純色底，洋紅色我會去掉。畫出灰白格子（假透明）的那張不能用，請重畫。

## 接進遊戲

畫好之後我會做這幾件事：

1. 把圖切成三段：左端、可重複的中段、右端。
2. 量出站的那條線。
3. 寫進 `app/web/balcony/`（`balcony.json` 和三張圖）。

有 `balcony.json` 的話程式就用新圖，沒有就用程式畫的暫代圖，程式不用改。

## 授權

`style-*.png` 是 CC BY-NC-SA 4.0（見 `gemini-pack/LICENSE.md`），拿它當參考畫的陽台圖也只用在非商業用途。
