# 使用手冊

- [安裝](#安裝)
- [Claude 額度設定](#claude-額度設定)
- [小條](#小條)
- [明細面板](#明細面板)
- [系統匣與選單列](#系統匣與選單列)
- [更新時機](#更新時機)
- [設定檔](#設定檔)
- [疑難排解](#疑難排解)
- [升級與移除](#升級與移除)
- [隱私](#隱私)

## 安裝

到 [Releases](https://github.com/KerryHuang/ai-usage-bar/releases/latest) 下載。

**Windows**：執行 `AiUsageBar-<版本>-win-x64-setup.exe`。只裝給目前的使用者，不需要系統管理員權限。若出現「Windows 已保護您的電腦」，點「其他資訊 → 仍要執行」。

**macOS**（Apple 晶片）：打開 `AiUsageBar-<版本>-macos-arm64.dmg`，把 AiUsageBar 拖進「應用程式」，再從那裡開啟。第一次會被擋下，到「系統設定 → 隱私權與安全性」選擇仍要打開。

會被擋下是因為程式沒有付費的簽章與 Apple 公證。

各家要先裝好並登入：

| 家 | 需要 |
|---|---|
| Antigravity | `agy` |
| Codex | `codex` |
| Claude | Claude Code，加上下一節的設定 |
| Copilot | `copilot`（Copilot CLI）；VS Code 附的啟動器不算 |

沒有裝的家：Antigravity、Codex、Claude 會顯示 `--`，Copilot 則不出現。

## Claude 額度設定

Claude Code 只把額度交給 statusline，所以要由 statusline 腳本把它存成檔案給小條讀。

1. Windows 要先裝 [Git for Windows](https://git-scm.com/download/win)，腳本靠它附的 Git Bash 執行。
2. 下載 [statusline.sh](https://raw.githubusercontent.com/KerryHuang/plugharbor/main/setup/config/statusline.sh)，存成家目錄下的 `.claude/statusline.sh`（Windows 是 `C:\Users\<你的帳號>\.claude\statusline.sh`，注意副檔名不要變成 `.sh.txt`）。
3. 在同資料夾的 `settings.json` 加上這段，其他設定保留。Windows、macOS 都照抄，不用改路徑：

   ```json
   {
     "statusLine": { "type": "command", "command": "bash ~/.claude/statusline.sh" }
   }
   ```

   要自己寫完整路徑的話，Windows 也用 `/`，不要用 `\`；路徑有空格要加引號。否則會出現 `No such file or directory`，或狀態列沒有任何顯示。
4. 開啟或繼續一個 Claude Code 對話，收到回應後數字就會出現。安裝前就開著的 session，要等下一次收到回應。

已經有 `statusline.sh` 的人，先用文字編輯器打開它搜尋 `write_usage_file`。找不到就是舊版：狀態列看起來正常，小條卻會一直顯示「無資料」，照第 2 步下載覆蓋即可。改過內容的話先備份。

只有互動式的 Claude Code 會更新額度檔。沒開 Claude Code 時數字不會更新，超過 15 分鐘會變灰。

## 小條

![小條](images/bar.png)

由左至右是 Antigravity、Codex、Claude、Copilot。上排是已用百分比，下排是重置時間（本機時區）。一家有多個額度時，只顯示還沒重置的額度中用最多的那個。

| 操作 | 效果 |
|---|---|
| 拖曳 | 移動小條，位置會記住 |
| 點一下 | 開關明細面板 |
| 點 ↻ | 立即更新 |

小條一直在最上層，點別的視窗也不會關；不想看到時從系統匣隱藏。

| 畫面 | 意思 |
|---|---|
| 黃色數字 | 已用 80% 以上 |
| 紅色數字 | 已用 95% 以上 |
| 整格變灰 | 查詢失敗，或超過 15 分鐘沒有新資料 |
| `--` 讀取中 | 剛啟動，還沒查到 |
| `--` 待更新 | 重置時間已過，還沒有新讀數 |
| `--` 無資料 | 從未成功取得，原因看明細 |
| 無重置日 | 來源沒有提供可信的重置時間（Copilot） |

## 明細面板

![明細面板](images/panel.png)

上半部列出每家的全部額度、重置時間、剩餘時間與更新時間；查詢失敗時也會寫出原因。

下半部是近 7 天的專案占比，分 Claude、Codex、Antigravity 三頁，各列前 8 名，其餘併為「其他」。

- 占比只在同一家之內計算，是依 token（Antigravity 依步數）估算，**不等於額度百分比**。
- 只統計這台電腦的記錄；額度則是整個帳號的。
- git worktree 併入原本的 repo。

點面板以外的地方或按 Esc 會關閉面板。

## 系統匣與選單列

Windows 在工作列右側的系統匣，macOS 在螢幕上方的選單列。

- **顯示／隱藏小條**：Windows 左鍵點圖示也有同樣效果。
- **立即更新**
- **開機時啟動**：預設關閉。它記住的是程式目前的位置，搬動程式後要重新勾選。
- **結束**

程式只會執行一份。Windows 再開一次會叫出原本的小條；macOS 請從選單列顯示。

## 更新時機

- Antigravity、Codex、Copilot：啟動時、每 5 分鐘、按 ↻ 時。
- Claude：Claude Code 每次收到回應後，幾秒內反映。
- 查額度不會觸發 `agy` 自動更新；它會在你自己執行 `agy` 時更新，也可以執行 `agy update`。
- 電腦喚醒後會自動補查，最多約 1 分鐘。

## 設定檔

資料都在家目錄的 `.ai-usage-bar` 資料夾：

| 檔案 | 內容 |
|---|---|
| `settings.json` | 小條位置、CLI 路徑 |
| `quota.json` | 上次查到的額度，重開時先顯示 |
| `projects.json` | 工作目錄與專案的對應 |
| `claude/` | statusline 寫出的 Claude 額度，超過 8 天自動刪除 |

找不到 CLI 時可以指定完整路徑。**先結束程式再改**，否則移動小條時會被蓋掉：

```json
{ "CliPaths": { "agy": "/path/to/agy", "codex": "/path/to/codex", "copilot": "/path/to/copilot" } }
```

只需要寫找不到的那幾個。Windows 路徑的反斜線要寫兩個，例如 `"C:\\Tools\\codex.exe"`。已有 `X`、`Y` 時保留它們，那是小條的位置。

## 疑難排解

先點開明細面板看原因。

| 原因 | 處理 |
|---|---|
| 找不到 CLI | 確認終端機能執行該指令；可以的話，在設定檔指定完整路徑 |
| 查詢逾時 | 30 秒內沒有回應；檢查網路，再按 ↻ |
| 查詢失敗 | 在終端機執行該 CLI，確認已登入 |
| 回應格式不符 | Copilot 多半是登入失效，重新登入；其他家可能是 CLI 改版 |
| 尚未收到 Claude Code 的額度 | 先看 Claude Code 下方有沒有狀態列：沒有，照「[Claude 額度設定](#claude-額度設定)」檢查，或用 `claude --debug` 看錯誤；有，先讓 Claude Code 回應一次，還是沒有就代表 `statusline.sh` 是舊版（裡面找不到 `write_usage_file`），重新下載覆蓋 |

**跳出「agy.exe - Application Error」**：`agy.exe` 損壞。同資料夾還有 `agy.exe.<數字>.old` 就用它換回，沒有就重新安裝 Antigravity CLI；並把本程式升級到最新版，舊版查額度時可能中斷 `agy` 的自動更新。

**Copilot 沒出現**：成功查到過一次才會出現。確認 `copilot` 能執行且已登入，再按 ↻。

**小條不見了**：從系統匣選「顯示／隱藏小條」。仍找不到時，結束程式、刪除 `settings.json` 再開，會回到主螢幕右下角；自訂的 CLI 路徑要重填。

**macOS 開機後沒馬上出現**：螢幕休眠時會等螢幕亮起才顯示。

## 升級與移除

**升級**：0.2.0 起會自動更新，不用操作。啟動 1 分鐘後及每 6 小時檢查一次，有新版就在背景安裝，小條消失幾秒後回到原位；明細面板開著時會等你關閉。目前版本寫在系統匣選單最上方。更新失敗會繼續用舊版，隔天再試。

`statusline.sh` 不屬於小條，自動或手動升級都不會動到它。Claude 顯示「無資料」時，要自己[更新那個檔案](#claude-額度設定)。

更早的版本，或自動更新一直沒成功時，手動升級。設定都會保留。

- Windows：執行新版安裝程式即可，會自動關閉執行中的小條。
- macOS：先從選單列結束程式，再把新版拖進「應用程式」取代舊的。app 所在的資料夾不能寫入時（例如直接從 dmg 執行），不會自動更新。

**移除**：

1. 結束程式並移除：
   - Windows：到「設定 → 應用程式」解除安裝，會一併移除開機啟動設定。
   - macOS：先取消勾選「開機時啟動」並結束程式，再把 AiUsageBar 丟到垃圾桶。
2. 刪除家目錄的 `.ai-usage-bar` 資料夾。
3. 若用了上面的 statusline 腳本，它會繼續寫出額度檔；不想要的話，移除腳本裡的 `write_usage_file`。

## 隱私

- 不讀取、不複製登入憑證；查詢都交給各家自己的 CLI。
- 不送出 prompt，查詢不消耗額度。
- 為了自動更新，會連到 GitHub 查詢與下載新版，不附帶任何使用資料；GitHub 看得到你的 IP 位址。
- 統計專案時會讀本機的對話記錄檔，只取用量、時間與工作目錄，不保存對話內容，也不上傳。
- `projects.json` 會存下工作目錄路徑，分享這個資料夾前請留意。
