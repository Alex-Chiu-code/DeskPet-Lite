<p align="center"><img src="docs/images/icon.png" width="160" alt="DeskPet-Lite 圖示"></p>

<h1 align="center">DeskPet-Lite</h1>

<p align="center">住在 Windows 桌面上的 AI 娘桌寵・繁體中文</p>

<p align="center">
<img src="https://img.shields.io/badge/Windows-10%2B-lightgrey" alt="Windows 10+">
<a href="LICENSE"><img src="https://img.shields.io/badge/%E7%A8%8B%E5%BC%8F%E7%A2%BC-MIT-blue" alt="程式碼 MIT"></a>
<a href="characters/LICENSE.md"><img src="https://img.shields.io/badge/%E7%AB%8B%E7%B9%AA%E8%88%87%E7%BE%8E%E8%A1%93-CC%20BY--NC--SA%204.0-orange" alt="立繪與美術 CC BY-NC-SA 4.0"></a>
</p>

你切到哪個 AI，她就變成哪個 AI 娘；AI 在做什麼，她就跟著演。閒下來她會在桌面上走動、和朋友一起玩。

DeskPet-Lite 以 [CrossPet](https://github.com/lokicorvus/crosspet) 1.4.1 為底，大部分玩法的點子來自 [AIchanDesk](https://github.com/jyunnnnnn/AIchanDesk)，Token 經濟來自 [DeskPet](https://github.com/Alex-Chiu-code/DeskPet)，見[參考專案](#參考專案)。

> **非官方同人作品**，與 Anthropic、OpenAI、DeepSeek、Google、智譜、騰訊、阿里巴巴、字節跳動、月之暗面、xAI、NVIDIA 都沒有關係。

## 原有功能（CrossPet）

- **跟著 AI 工作**：思考、讀檔、寫程式、跑指令、出錯、完成都有對應的立繪。支援 Claude Code、Codex、DeepSeek Harness、Antigravity、ZCode 等，見[接入教學](docs/接入教程.md)。
- **額度**：顯示 Claude、Codex、Antigravity 的額度和 DeepSeek 的餘額。
- **多桌寵**：幾個 AI 各來一隻，處久了有友誼，偶爾會聊天。
- **我們的小本子**、貼邊、甩到紅溫、迷你小幫手、按時段打招呼、過節換裝、九個角色的換裝和彩蛋。

## 相較 CrossPet 優化了什麼

| 項目 | CrossPet 原本 | DeskPet-Lite |
|---|---|---|
| **多桌寵** | 有一隻主桌寵，旁邊那幾隻只有精簡的右鍵選單 | 大家平級：每一隻都能拖、丟、開完整的右鍵選單。下次打開時，上次在畫面上的都回到原位 |
| **甩她** | 只能原地甩到暈、甩到紅溫 | 放手會照力道丟出去：滑行、撞牆反彈、撞開別隻，地板可選冰面、木地板、地毯。拎起來晃、往上甩、空中接住的點子來自 AIchanDesk（見下面） |
| **擺放** | 拖到螢幕邊就貼邊 | 可以放在任何角落，拖出螢幕會滑回來；腳能踩在工作列上；「拉多外面才貼邊」有四檔 |
| **對話框** | 一種樣式 | 每個角色自己的顏色、形狀和裝飾（樣式照作者的 DeskPet 動畫版）；碰到螢幕邊會縮進來；可換回原版 |
| **跟著 AI 工作** | 誰演哪家 AI，要改 `character.json` | 設定「角色」頁直接選每個角色演哪幾家、要不要當秘書。工作道具只在工作時出現；工作中滾滾輪也有反應 |
| **介面** | 簡體，設定和選單一長串 | 預設繁體（可切回簡體），小本子換成繁體字型；設定、選單重新分類（見下面） |
| **資源** | 待機換圖會透明閃一下 | 待機換圖改成瞬間切換；沒在動時幾乎不吃資源，打遊戲不卡 |
| **隱私** | 有意見回饋、自動更新、查 Codex 重置預告 | 這三條對外連線都拿掉了 |

## 美術

DeskPet-Lite 新增的美術都是同一套畫風「星月公主風」：象牙白和奶油色配金邊、深藍和淡紫面板、小彎月和星星，深咖啡色外框加柔和上色，跟 CrossPet 的立繪放在一起不突兀。每張都經過作者挑版本、去背、裁切和多次重畫，才放進程式。

- **遊樂器材**：溜滑梯、鞦韆、蹺蹺板、彈跳床、籃框、足球門和兩顆球，整套重新設計；鞦韆和蹺蹺板拆成可動的零件。
- **陽台**：石頭陽台切成左、中、右三段，中段可以重複鋪，拉多寬都不變形。
- **Token 視窗**：六張不同造型的顯卡和抽卡卡背。
- **每個角色自己的對話框**：顏色、形狀、角落的小裝飾都照她的個性設計。
- **設定和 Token 視窗像她的書**：照小本子九套主題（皮面手帳、潮汐日誌、冰晶匣、星夜…）換紙、框、字和卡片；頁首放她穿著當下衣服的立繪，底色鋪她專屬的淡紋理。
- **立繪修整**：例如 GPT 群星的眨眼幀，只重畫眼睛那一塊，其餘和待機圖逐像素一致，眨眼時頭不會跳動。
- **程式圖示**：用角色形象重新做。

## 介面布置與分類

功能變多以後，重點是讓人找得到、又不被塞滿：

- **設定分五頁**：外觀、角色、AI、通用、更新紀錄。每一頁只放同一類的東西，說明文字收進「?」，要看再點開。
- **角色相關的都在「角色」頁**：誰在畫面上、誰演哪家 AI、誰當秘書，一頁看完、直接勾選，不用改設定檔。
- **右鍵選單照用途分段**：最上面是 Token、工具和秘書模式；「互動」再分成「跟她／大家一起／玩」；接著是換衣服、叫朋友、換角色；最後是模式和設定。每項有圖示，子選單往左開、不蓋住上一層，滑過去也不會收起來。
- **換角色**：一個角色一行，換過去穿她上次的衣服；畫面上已經有的會灰掉，不會選到重複的。
- **音樂台**：平常只露出播放器，滑鼠靠近才展開歌單（可以釘住），視窗可以拉大小。
- **待辦**：分頁圖示改成跟著主題色的線條圖示；時間用星盤挑，也能打字或滾滾輪。
- **抽卡和圖鑑**：卡片點一下放大，看去背後的完整立繪。

## 從 AIchanDesk 來的玩法

下面這些玩法的點子都來自 [AIchanDesk](https://github.com/jyunnnnnn/AIchanDesk)（jyunnnnnn，MIT），感謝原作者。DeskPet-Lite 在 CrossPet 的架構上重新實作，程式沒有直接複製，直接沿用的只有食物圖示和部分台詞。重寫時把手感和細節磨了一遍，見下一節。

| | |
|---|---|
| 🎈 **陪伴／活潑模式** | 活潑模式下她會自己走動、跳上視窗、找朋友、吃醋、撒嬌；陪伴模式安靜待在角落。 |
| 🤾 **拎起來、丟出去** | 拎著會晃，轉太快會暈，往上甩會飛高高，在空中可以接住她；丟出去會撞牆反彈，還能疊高高。 |
| 🛝 **遊樂器材** | 溜滑梯、鞦韆、蹺蹺板、彈跳床、籃框、足球門，兩隻還能在籃框下鬥牛。 |
| 🎉 **大家一起** | 集合、排排站、開派對、一起睡、賽跑、鬼抓人。 |
| 🪶 **跟她玩** | 餵點心、她們互相請客、逗貓棒、在她身上滾滾輪運球、小遊戲、陪讀。 |
| 🃏 **抽卡、圖鑑、成就** | 抽卡收集圖鑑，達成成就有獎勵。 |
| 🎵 **請她放音樂** | 播本機音樂，她當 DJ 報歌名，大家跟著跳。 |
| 📝 **待辦與提醒** | 待辦、時間到由她提醒；吃飯提醒，深夜催你睡覺。 |
| 📦 **設定搬家** | 設定、好感度、小本子和錢包打包成一個檔，換電腦時匯入。 |

### 同樣的玩法，細節改了什麼

| 項目 | AIchanDesk 原本 | DeskPet-Lite |
|---|---|---|
| **拎著、丟出去的順暢度** | Python 程式每一格都在 CPU 重畫整隻角色，拎著時每格還要把整張圖轉一次；幾隻一起動時容易卡頓 | 畫面交給 WebView2 用顯示卡畫，拎著晃只轉圖層；丟出去的物理每 10 毫秒算一次（原本約 33 毫秒），滑行、反彈比較順 |
| **空中接住** | 只有往上甩、她飛起來的時候接得到 | 只要她還在半空（被丟出去、彈起來、往下掉），隨時都能一把抓住 |
| **待辦的時間** | 要用打字寫時間（「9:30」「下午3點」），寫法看不懂就要重打 | 用星盤轉盤點選時間，也可以直接打字或滾滾輪調整；另有倒數計時 |
| **跟 AI 工作一起** | 定位是純陪伴，不接 AI 工具 | 兩邊合在一起：她在演 AI 工作時被抓、被撞、被滾滾輪，會先反應再回去工作；鬼抓人、鬥牛不會找正在工作的她 |

## DeskPet-Lite 自己加的

- **Token 與顯卡**：掛機賺 Token、升級和超頻顯卡（設計來自作者自己的 [DeskPet](https://github.com/Alex-Chiu-code/DeskPet)）。抽卡、小遊戲都用 Token；她在演 AI 工作時產出兩倍。
- **秘書模式與連線**：在設定裡選每個角色演哪幾家 AI、要不要當秘書；工作到一半關掉或拿掉連線，她會馬上收手。
- **工作中的互動**：她在演 AI 工作時被抓、被撞、被滾滾輪，會先反應，再回到手上的工作；鬼抓人、鬥牛不會找正在工作的她。
- **音樂台連動**：除了本機音樂，也能跟 Spotify、YouTube 等「正在播放」連動。
- **待辦用星盤挑時間**，另有倒數計時。
- **陽台**：可以擺石頭陽台讓她站上去。
- **台詞與配音獨立成檔**：每個角色的台詞、配音、互聊和小本子留言都在自己資料夾的 `dialogue.json`，可以按鐘點說話、配上語音、接著說下一句；寫了聊天話題的角色會偶爾找你聊天、讓你選話題。寫法見 [characters/對話資料說明.md](characters/對話資料說明.md)。

完整的更新紀錄在設定的「更新紀錄」頁。

## 安裝

需要 Windows 10 或 11。不用另外裝 Python 或其他套件，需要的都在壓縮檔裡。畫面用的是系統的「Microsoft Edge WebView2 執行環境」：Windows 11 內建，大多數 Windows 10 也已經有；如果缺，打開時會提示並帶你到微軟官網下載，裝完再開就好。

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
| [AIchanDesk](https://github.com/jyunnnnnn/AIchanDesk)（jyunnnnnn） | MIT | 大部分玩法的點子：活潑模式、拎起來和丟出去、遊樂器材和鬥牛、大家一起（派對、一起睡、賽跑、鬼抓人）、餵食和請客、逗貓棒、滾輪運球、疊高高、抽卡圖鑑、成就、音樂、待辦和提醒、設定搬家（見[從 AIchanDesk 來的玩法](#從-aichandesk-來的玩法)）。程式是重新寫的，只沿用了食物圖示（`web/food/`）和部分短句（`characters/_default/dialogue.json` 裡的玩耍短句、被抓起來的反應台詞）。 |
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

- **遊樂器材、陽台、顯卡和卡背**（`app/web/gear/`、`app/web/balcony/`、`app/web/token/`）：作者用 Google Gemini 生成並挑選、修整，畫風參考 CrossPet 的立繪。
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
