<p align="center"><img src="docs/images/icon.png" width="160" alt="DeskPet-Lite 圖示"></p>

<h1 align="center">DeskPet-Lite</h1>

<p align="center">住在 Windows 桌面上的 AI 娘桌寵・繁體中文</p>

<p align="center">
<img src="https://img.shields.io/badge/Windows-10%2B-lightgrey" alt="Windows 10+">
<a href="LICENSE"><img src="https://img.shields.io/badge/%E7%A8%8B%E5%BC%8F%E7%A2%BC-MIT-blue" alt="程式碼 MIT"></a>
<a href="characters/LICENSE.md"><img src="https://img.shields.io/badge/%E7%AB%8B%E7%B9%AA%E8%88%87%E7%BE%8E%E8%A1%93-CC%20BY--NC--SA%204.0-orange" alt="立繪與美術 CC BY-NC-SA 4.0"></a>
</p>

你切到哪個 AI，她就變成哪個 AI 娘；AI 在做什麼，她就跟著演。閒下來她會在桌面上走動、和朋友一起玩。

DeskPet-Lite 以 [CrossPet](https://github.com/lokicorvus/crosspet) 1.4.1 為底，參考 [AIchanDesk](https://github.com/jyunnnnnn/AIchanDesk) 和 [DeskPet](https://github.com/Alex-Chiu-code/DeskPet) 改寫，見[參考專案](#參考專案)。

> **非官方同人作品**，與 Anthropic、OpenAI、DeepSeek、Google、智譜、騰訊、阿里巴巴、字節跳動、月之暗面、xAI、NVIDIA 都沒有關係。

## 原有功能（CrossPet）

- **跟著 AI 工作**：思考、讀檔、寫程式、跑指令、出錯、完成都有對應的立繪。支援 Claude Code、Codex、DeepSeek Harness、Antigravity、ZCode 等，見[接入教學](docs/接入教程.md)。
- **額度**：顯示 Claude、Codex、Antigravity 的額度和 DeepSeek 的餘額。
- **我們的小本子**：記錄你們相處的事和朋友們的留言。
- 九個角色，有換裝、彩蛋、節日立繪。

## 優化

- **繁體中文**：介面預設繁體，字型也換成繁體字型。設定裡可以切回簡體。
- **打遊戲不卡**：沒在動時幾乎不吃資源。有程式全螢幕時，那塊螢幕上的桌寵會先收起來。
- **大家平級**：畫面上每一隻都能拖、丟、右鍵。下次打開時，大家回到原位。
- **右鍵選單重新分類**：分成「工具／跟她／設定」三段，加上圖示，配色跟著角色。
- **角色風格對話框**：每個角色有自己的顏色、形狀和裝飾，碰到螢幕邊會縮進來。
- **工作道具只在工作時出現**：被摸、玩遊戲時不會冒出主控台、清單這些道具。
- **更安靜**：拿掉了意見回饋、自動更新、查 Codex 重置預告這三條對外連線。

## 新功能

| | |
|---|---|
| 🎈 **陪伴／活潑模式** | 陪伴：安靜待在角落。活潑：自己走動、跳上視窗、找朋友、吃醋、撒嬌。 |
| 🤾 **丟出去、抓起來** | 甩出去會滑行、撞牆反彈。抓著她會晃，轉太快會暈，拋太高會尖叫，在空中可以接住她。 |
| 🛝 **遊樂器材** | 溜滑梯、鞦韆、蹺蹺板、彈跳床、籃框、足球門。投籃、射門都是真的物理。 |
| 🎉 **大家一起** | 排排站、開派對、一起睡、鬼抓人、1 對 1 鬥牛。 |
| 🪙 **Token 與圖鑑** | 掛機賺 Token、升級顯卡、抽卡收集圖鑑，還有小遊戲和成就。 |
| 🎵 **音樂台** | 播本機音樂，也能跟 Spotify、YouTube 的「正在播放」連動。大家會跟著跳。 |
| 📝 **待辦與提醒** | 待辦、倒數、吃飯提醒，深夜還會催你睡覺。 |
| 📦 **設定搬家** | 設定、好感度、小本子和錢包打包成一個檔，換電腦時匯入就好。 |

完整的更新紀錄在設定的「更新紀錄」頁。

## 安裝

需要 Windows 10 或 11。

1. 到 [Releases](../../releases/latest) 下載 `DeskPet-Lite-Windows.zip`，解壓縮。
2. 點兩下 `DeskPet-Lite.exe` 就能用。想開機自動啟動，就點兩下 `install.cmd`。
3. 想讓她跟著 AI 工作，右鍵她 →「設置…」→「接入 AI」。

- **隱藏／叫出來**：`Ctrl + Alt + L`
- **卸載**：點兩下 `uninstall.cmd`
- 可以和原版 CrossPet 同時開著，互不影響。
- 目前只提供 Windows 版。

## 隱私

- 設定、小本子、好感度、Token 錢包都只存在你的電腦上（`%LOCALAPPDATA%\DeskPet-Lite`）。
- 接入 AI 的鉤子只讀事件名稱、工具名稱和模型名稱，不讀也不傳你的對話內容。細節見[原版說明](docs/CrossPet-README.md)。

## 參考專案

| 專案 | 授權 | 參考了什麼 |
|---|---|---|
| [CrossPet](https://github.com/lokicorvus/crosspet)（lokicorvus 與 contributors） | 程式碼 MIT；立繪與設定 CC BY-NC-SA 4.0 | 程式底層（從 1.4.1 分出改寫），以及角色立繪、台詞、小本子、跟著 AI 工作、額度顯示。 |
| [AIchanDesk](https://github.com/jyunnnnnn/AIchanDesk)（jyunnnnnn） | MIT | 活潑模式的互動點子。程式是重新寫的，只沿用了食物圖示（`web/food/`）和部分短句（`web/play-lines.js`、被抓起來的反應台詞）。 |
| [DeskPet](https://github.com/Alex-Chiu-code/DeskPet)（Alex-Chiu-code，本專案作者） | MIT | Token 經濟的設計。不包含 DeskPet 的動畫素材。 |

原版 CrossPet 的完整說明保留在 [docs/CrossPet-README.md](docs/CrossPet-README.md)。

## 致謝與授權

### 角色立繪與設定

全部來自 [CrossPet](https://github.com/lokicorvus/crosspet)，依 **CC BY-NC-SA 4.0** 使用。CrossPet 依下列社群設定，用 AI 生圖工具重新繪製：

- **DeepSeek 娘**：原型「溟月」由**上善無形**創作（2025-06，CC BY-NC-SA 4.0）；深藍女僕鯨魚娘由 B 站 **ZipZipPipe** 二創。
- **GPT 娘**、**GLM 娘**、**千問娘**、**Kimi 娘**、**Grok 娘**、**豆包娘**：形象出自 B 站 **ZipZipPipe**，性格和專屬動作是 CrossPet 的二創。
- **Gemini 娘**、**Claude 娘**：參考社群流行的 AI 娘設定，例如 [ai-school-op](https://github.com/lshhhhhhh/ai-school-op)、[openpet-ai-girls](https://github.com/AwesomeHou/openpet-ai-girls)。
- 換裝和彩蛋情節是 CrossPet 的二創。

完整來源表見 [characters/LICENSE.md](characters/LICENSE.md)。

### DeskPet-Lite 新增的美術

- **遊樂器材**（`app/web/gear/`）：作者用 Google Gemini 生成，畫風參考 CrossPet 的立繪。
- **程式圖示**（`app/icon/`、`docs/images/icon.png`）：以 CrossPet 的角色形象製作。

這些都以 CC BY-NC-SA 4.0 的立繪為參考，所以同樣依 **CC BY-NC-SA 4.0** 發佈，**僅限非商業使用**。

### 字型

小本子和對話框的字型都依 **SIL Open Font License 1.1** 發佈，做成子集並依規定改名：霞鶩文楷 TC、jf open 粉圓、昭源宋體、昭源甜圓、小賴字體、內海字體、清松手寫體、辰宇落雁體。作者和連結見 [app/web/fonts/notebook/LICENSE.md](app/web/fonts/notebook/LICENSE.md)。

### 隨附的第三方元件

- **Microsoft Edge WebView2 SDK**：依 Microsoft 的授權條款隨附。
- **Python 3.13 embeddable**：只給 AI 工具的鉤子腳本用，依 PSF License 隨附。

### 商標

「Claude」「GPT」「ChatGPT」「Codex」「DeepSeek」「Gemini」「Antigravity」「GLM」「ZCode」「WorkBuddy」「Hermes」「Qwen」「千問」「Grok」「xAI」「Kimi」「豆包」「TRAE」「Cursor」是各自公司的商標，本專案只用來指稱對應的產品。Token 裡的顯卡名稱（Gefork、TYTAN、Hoppa、Blakwel 等）是虛構的戲仿名稱，與 NVIDIA 無關。

### 授權

- **程式碼**：[MIT](LICENSE)，包括 CrossPet 原本的程式碼和 DeskPet-Lite 的修改。
- **角色立繪、設定、提示詞**（`characters/`、`docs/prompts/`、`docs/images/`）和 **新增的美術**（`app/web/gear/`、`app/icon/`、`art/`）：[CC BY-NC-SA 4.0](characters/LICENSE.md)。轉載、改編要**署名**（CrossPet、上面列出的原作者和本專案）、**不能商用**，公開分享改編的素材時要**用同樣的授權**。
- 社群既有設定和第三方作品的權利，以各自的來源為準。

如果你是原作者，對使用方式有疑慮，請開 Issue，我會儘快修改或移除。
