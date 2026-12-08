# DeskPet-Lite · 星月遊樂園桌寵

![DeskPet-Lite：AI 娘們在星月公主風的遊樂園裡玩溜滑梯、鞦韆、彈跳床、蹺蹺板、籃框和足球門](docs/images/lite-playground.webp)

![Windows 10+](https://img.shields.io/badge/Windows-10%2B-lightgrey)
[![程式碼 MIT](https://img.shields.io/badge/%E7%A8%8B%E5%BC%8F%E7%A2%BC-MIT-blue)](LICENSE)
[![立繪與美術 CC BY-NC-SA 4.0](https://img.shields.io/badge/%E7%AB%8B%E7%B9%AA%E8%88%87%E7%BE%8E%E8%A1%93-CC%20BY--NC--SA%204.0-orange)](characters/LICENSE.md)

一隻住在 Windows 桌面上的 AI 娘桌寵，介面是繁體中文。**你切到哪個 AI，她就變成哪個 AI 娘；AI 在做什麼，她就跟著演。** 她閒下來會在桌面上走動、站到視窗上面，也會和其他桌寵一起玩遊樂器材，還能掛機賺 Token、抽卡收集圖鑑。

DeskPet-Lite 以 **[CrossPet](https://github.com/lokicorvus/crosspet) 1.4.1** 為底，參考 **[AIchanDesk](https://github.com/jyunnnnnn/AIchanDesk)** 和 **[DeskPet](https://github.com/Alex-Chiu-code/DeskPet)（HD／HD FULL）** 的功能，在功能和美術上再做優化。三個專案各自參考了什麼，見下面的[參考專案](#參考專案)。

> **非官方同人作品**，與 Anthropic、OpenAI、DeepSeek、Google、智譜、騰訊、阿里巴巴、字節跳動、月之暗面、xAI、NVIDIA 都沒有關係。角色形象來自社群二創和 CrossPet 的設定，詳見[致謝與授權](#致謝與授權)。

## 她會做什麼

### 從 CrossPet 來的
- **跟著 AI 工作**：思考、讀檔、寫程式、跑指令、查資料、畫圖、出錯、完成，每個狀態都有對應的立繪和小動畫。支援 Claude Code、Codex、DeepSeek Harness、Antigravity、ZCode 等，接法見[接入教學](docs/接入教程.md)。
- **看著額度**：名牌下面顯示 Claude、Codex、Antigravity 的額度和 DeepSeek 的餘額。
- **我們的小本子**：記著你們相處的事、朋友們的留言和小成就。每個角色有自己風格的本子，字型改成繁體字型。
- 貼邊、甩到紅溫、依時段打招呼、過節換裝、九個角色和她們的換裝與彩蛋。

### DeskPet-Lite 新增或改過的
- **繁體中文介面**：預設是繁體，設定裡一鍵就能切回簡體。
- **丟出去**：抓著她甩出去，她會在地板上滑行、撞牆反彈，也會撞到別的桌寵。地板材質有冰面、木地板、地毯三種。
- **角色風格對話框**：每個角色有自己的顏色、形狀和小裝飾；碰到螢幕邊會自己縮進來。
- **陪伴／活潑兩種模式**（右鍵「模式」）：
  - **陪伴**：安安靜靜待在角落陪你。
  - **活潑**：會自己走來走去、跳上視窗、站在視窗上面，去找在場的朋友。摸她的頭，旁邊的桌寵會吃醋；她偶爾也會跑到滑鼠旁邊撒嬌。
- **遊樂器材**（活潑模式，右鍵「玩 ▸」）：溜滑梯、鞦韆、蹺蹺板、彈跳床、籃框、足球門。她們會自己去玩，也會邀朋友一起玩。投籃、射門都有真的物理，可能進、也可能沒進。你也可以丟一顆球下來給她們踢。
- **Token**（右鍵「Token…」）：
  - 掛機賺 Token，可以升級、超頻顯卡（顯卡名稱是虛構的）。
  - 秘書在演 AI 工作時，產出變兩倍。
  - Token 可以拿來抽卡、翻卡，收集角色圖鑑。
  - 錢包加密存在你自己的電腦上。
- **跟著角色配色**：設定、換角色、Token 視窗和右鍵選單會換成目前角色的顏色，也可以換回原本的暖色。右鍵選單重新分類，並加上圖示和圓角。
- **讓她先回去**：主桌寵也能先回家，點托盤圖示就能叫回來。
- **打遊戲不卡**：沒在動的時候幾乎不吃資源；有程式全螢幕時，那塊螢幕上的桌寵會先收起來。

## 安裝

**需求**：Windows 10 或 11。WebView2 執行階段 Windows 11 已內建，Windows 10 一般也有。

1. 到本專案的 [Releases](../../releases/latest) 下載 `DeskPet-Lite-Windows.zip`。
2. 解壓縮後，點兩下 `DeskPet-Lite.exe` 就能直接用；想裝進系統、開機自動啟動，就點兩下 `install.cmd`。
3. 要讓她跟著 AI 工作：右鍵她 →「設置…」→「接入 AI」，選要接的 AI。

- **隱藏／叫出來**的快捷鍵是 `Ctrl + Alt + L`。
- **卸載**：點兩下安裝資料夾裡的 `uninstall.cmd`。
- **和原版 CrossPet 共存**：DeskPet-Lite 有自己的程式名稱、資料夾和設定，兩個可以同時開著，互不影響。
- macOS：原版 CrossPet 的 mac 程式碼還在 repo 裡，但 DeskPet-Lite 只在 Windows 上開發和測試，**目前不提供 mac 版**。

## 隱私

- 設定、小本子、好感度、Token 錢包都只存在你的電腦上（`%LOCALAPPDATA%\DeskPet-Lite`）。
- 和 CrossPet 原版相比，DeskPet-Lite **拿掉了三條對外連線**：
  - 寄給原作者的意見回饋
  - 自動下載安裝更新
  - 向第三方網站查 Codex 重置預告
- 接入 AI 的鉤子只讀事件名稱、工具名稱和模型名稱，不讀也不傳你的對話內容。各家 AI 讀了什麼，細節見[原版說明的隱私段落](docs/CrossPet-README.md)。

## 參考專案

| 專案 | 作者 | 授權 | DeskPet-Lite 參考／沿用了什麼 |
|---|---|---|---|
| [CrossPet · 跨 AI 桌宠](https://github.com/lokicorvus/crosspet) | lokicorvus 與 CrossPet contributors | 程式碼 MIT；立繪與設定 CC BY-NC-SA 4.0 | **程式的底層**：從 1.4.1 版分出來改寫。角色立繪、台詞、小本子、跟著 AI 工作、額度顯示，都沿用 CrossPet。 |
| [AIchanDesk](https://github.com/jyunnnnnn/AIchanDesk) | jyunnnnnn | MIT | **活潑模式的互動設計**，例如走動、跳、找朋友、對滑鼠有反應、遊樂器材的點子。程式是照著想法重新做的；沿用的只有餵食的食物圖示（web/food/）和玩器材時說的短句（web/play-lines.js）。 |
| [DeskPet](https://github.com/Alex-Chiu-code/DeskPet)（HD／HD FULL） | Alex-Chiu-code（本專案作者自己的動畫版桌寵） | 程式碼 MIT | **Token 經濟的設計**：顯卡掛機、超頻、抽卡、虛構的顯卡名稱。DeskPet-Lite 不包含 DeskPet 的任何動畫素材。HD FULL 是作者的私人版本，沒有公開。 |

原版 CrossPet 的完整說明（簡體，含所有 AI 的接入方式）保留在 [docs/CrossPet-README.md](docs/CrossPet-README.md)。

## 致謝與授權

### 角色立繪與設定

全部來自 [CrossPet](https://github.com/lokicorvus/crosspet)，依 **CC BY-NC-SA 4.0** 使用。CrossPet 的立繪是依下列社群設定，用 AI 生圖工具重新繪製的：

- **DeepSeek 娘**：原型「溟月」由**上善無形**創作（2025-06，CC BY-NC-SA 4.0）；深藍女僕鯨魚娘（社群暱稱「大肥魚」）由 B 站 **ZipZipPipe** 二創。
- **GPT 娘（白龍）**、**GLM 娘（黑狐狸女僕）**、**千問娘（國風千金）**、**Kimi 娘（月亮音樂小女僕）**、**Grok 娘（哥德小惡魔女王）**、**豆包娘（抱頭套的生活小幫手）**：形象出自 B 站 **ZipZipPipe**。角色的性格和專屬動作是 CrossPet 的二創。
- **Gemini 娘**、**Claude 娘（小克）**：參考社群流行的 AI 娘設定，例如 [ai-school-op](https://github.com/lshhhhhhh/ai-school-op)、[openpet-ai-girls](https://github.com/AwesomeHou/openpet-ai-girls)。
- 各套換裝和彩蛋情節是 CrossPet 在上述角色基礎上的二創，同樣依 CC BY-NC-SA 4.0 授權。

完整的來源表見 [characters/LICENSE.md](characters/LICENSE.md)。

### DeskPet-Lite 新增的美術

- **遊樂器材**（`app/web/gear/`，原圖在 `art/equipment/output/`）：由本專案作者用 Google Gemini 生成，畫風參考 CrossPet 的角色立繪，再經過去背和裁切。
- **首頁配圖**（`docs/images/lite-playground.webp`）：用上面的器材圖和 CrossPet 的立繪合成。

這兩項都用了 CC BY-NC-SA 4.0 的立繪當參考，所以同樣依 **CC BY-NC-SA 4.0** 發佈，**僅限非商業使用**。

### 字型

小本子用的字型都依 **SIL Open Font License 1.1** 發佈。DeskPet-Lite 做成子集，並依 OFL 的規定把字族改名。用到的字型有：

- 霞鶩文楷 TC
- jf open 粉圓
- 昭源宋體、昭源甜圓
- 小賴字體
- 內海字體
- 清松手寫體
- 辰宇落雁體
- 簡體模式另外沿用 CrossPet 原本的站酷等字型

作者和連結見 [app/web/fonts/notebook/LICENSE.md](app/web/fonts/notebook/LICENSE.md)。

### 隨附的第三方元件

- **Microsoft Edge WebView2 SDK**：依 Microsoft 的授權條款隨附。
- **Python 3.13 embeddable**：只給 AI 工具的鉤子腳本用，依 PSF License 隨附。

### 商標

「Claude」「GPT」「ChatGPT」「Codex」「DeepSeek」「Gemini」「Antigravity」「GLM」「ZCode」「WorkBuddy」「Hermes」「Qwen」「千問」「Grok」「xAI」「Kimi」「豆包」「TRAE」「Cursor」是各自公司的商標，本專案只用來指稱對應的產品。Token 裡的顯卡名稱（Gefork、TYTAN、Hoppa、Blakwel 等）是虛構的戲仿名稱，與 NVIDIA 無關。

### 授權

- **程式碼**：[MIT](LICENSE)，包括 CrossPet 原本的程式碼和 DeskPet-Lite 的修改。
- **角色立繪、設定、提示詞**（`characters/`、`docs/prompts/`、`docs/images/`）和 **DeskPet-Lite 新增的美術**（`app/web/gear/`、`art/`）：[CC BY-NC-SA 4.0](characters/LICENSE.md)。可以轉載、改編，但要**署名**（CrossPet、上面列出的原作者和本專案）、**不能商用**；公開分享改編的素材時，要**用同樣的授權**。
- 社群既有設定和第三方作品的權利，以各自的來源為準。

如果你是原作者，對使用方式有疑慮，請開 Issue，我會儘快修改或移除。
