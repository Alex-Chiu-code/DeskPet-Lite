# UI 改版前的樣子（基準）

2026-12-08 拍的，UI 美術改版之前的樣子，給改版後比較用。

## 怎麼還原

程式碼的備份是 git 標籤 `ui-baseline`（這份文件所在的那次提交）。改版後想退回，或只想拿回某一個頁面：

- 看某個檔案當時的樣子：`git show ui-baseline:app/web/settings.html`
- 只把某個檔案還原回去：`git checkout ui-baseline -- app/web/settings.html`

介面相關的檔案：`app/web/settings.html`（設置）、`characters.html`（換角色）、`notebook.html`（小本子）、`tokens.html`（Token）、
`index.html`（桌寵本身、對話框）、`app/windows/src/Pet.Menu.cs`（右鍵選單）。

## 截圖

| 檔案 | 是什麼 |
|---|---|
| settings-look.png、settings-look-dark.png | 設置「外觀」頁（淺色、深色） |
| settings-character / quota / ai / links / general / news.png | 設置的其他分頁 |
| characters.png | 換角色視窗 |
| notebook.png | 小本子（GPT 的冰晶匣） |
| tokens-wallet / gacha / book.png | Token 視窗（測試資料） |
| pet-bubble.png | 桌寵和對話框 |

截圖是用看不見的瀏覽器開頁面拍的（資料是測試用的資料夾），排版和配色跟實際一樣；視窗外框是 Windows 的，沒拍進去。

## 右鍵選單（文字，選單是 Windows 原生的，拍不到）

```
主桌寵（活潑模式）：
  我們的小本子
  Token…
  互動 ▸ 摸摸頭 / 戳一下 / 召喚彩蛋
  夥伴 ▸ 叫她出來 ▸ / 集合！/ 解散
  玩 ▸ 擺出器材 ▸ / 丟一顆球下來 / 收起球
  換角色 ▸ / 看圖選…
  讓她先回去
  ──────
  模式 ▸ 陪伴 / 活潑
  顯示 ▸ 顯示層級 ▸ / 回到右下角 / 暫時隱藏
  設置…
  退出 DeskPet-Lite
```
