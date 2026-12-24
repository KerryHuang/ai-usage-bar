# AI 用量小條：設計

日期：2026-12-22　狀態：待使用者核准

## 目的

不用開 Orca，也能隨時看到 Antigravity、Codex、Claude 的帳號額度用了多少、何時重置；點開可看近 7 天的用量花在哪些專案。
使用者只有本人，在 Windows 11 與 macOS 使用。

## 目標與界線

目標：

- 一眼看到三家的已用百分比與重置日期時間。
- 點開看全部額度與各專案占比。
- Windows 與 macOS 的外觀和行為一致。

第一版不做：超量通知、歷史趨勢圖、多帳號切換、跨機器彙總、pi 的用量、Linux。

絕對不能發生：

- 把查不到顯示成 0%，或把舊資料當成即時資料。
- 讀取、複製或記錄登入憑證。
- 查詢時跳出主控台視窗或搶走輸入焦點。
- 為了查額度而送出會消耗額度的 prompt。

## 做法比較

| 做法 | 取捨 | 結果 |
|---|---|---|
| Avalonia（.NET） | 與既有的 .NET 專案同一套，打包與發布可參考；專案統計需用 C# 重寫 | 採用 |
| Electron | 可沿用 usage-report 的 JS；安裝檔與記憶體偏大 | 不採用 |
| Tauri | 體積最小；本機沒有 Rust，也沒有可沿用的專案 | 不採用 |

使用者把技術選型交給執行者。使用者自己決定的有：帳號額度加專案明細、懸浮小條加系統匣、重置日期放在百分比下方。

## 畫面

### 小條

```text
┌────────────────────────────────────────────┐
│  [A] 100%        [C] 76%        [*] 7%    ↻ │
│  12/28 08:55     12/28 09:07    12/22 18:00 │
└────────────────────────────────────────────┘
```

- 無邊框、置頂、深色半透明，可拖曳；記住位置。螢幕配置改變而跑到畫面外時，移回主螢幕右下角。首次啟動也在該處。
- 不出現在工作列與 Dock，出現時不搶焦點。
- 順序固定為 Antigravity、Codex、Claude。時間用本機時區，格式 `MM/dd HH:mm`。
- 某家有多個額度時，只從重置時間未到的額度中，顯示已用百分比最高的一個；同分時取重置較晚的。全部都過了重置時間才顯示 `--`。
- 顏色：低於 80% 一般色，80% 起黃色，95% 起紅色。
- 點小條（非拖曳）開關面板；點 ↻ 立即更新額度與專案統計。

### 面板

- 貼著小條展開，空間不足時往另一側開；點面板外或按 Esc 關閉。
- 上半部列出各家的全部額度：名稱、已用百分比、重置日期時間、剩餘時間、資料更新時間；有錯誤時列出原因。
- 下半部是近 7 天專案占比，分 Claude、Codex、Antigravity 三個分頁，各列前 8 名，其餘合併為「其他」。
- 占比只在同一家之內計算。Antigravity 分頁註明「依步數估算」，另兩家註明「依 token 估算，不等於額度百分比」。

### 系統匣／選單列

選單：顯示或隱藏小條、立即更新、開機時啟動、結束。Windows 左鍵點圖示等同顯示或隱藏；macOS 點圖示會開選單。
「開機時啟動」預設關閉。只允許一個執行個體；再次啟動時叫出既有小條。

## 額度來源

三家統一成「額度項目」：名稱、已用百分比、重置時間、視窗長度、讀取時間。

| 家 | 來源 | 2026-12-22 實測 |
|---|---|---|
| Antigravity | `agy usage --json`，取 `command.data.groups[].buckets[]`；已用 = (1 − `remaining_fraction`) × 100，重置 = `reset_time`（ISO 8601） | 成功，約 3 秒，100%，12/28 08:55 |
| Codex | `codex app-server` 以 stdin／stdout 傳 JSON 行：`initialize` → `initialized` → `account/rateLimits/read`；取 `primary`、`secondary` 的 `usedPercent`、`resetsAt`（Unix 秒）、`windowDurationMins` | 成功，76%，12/28 09:07；`secondary` 為 null |
| Claude | Claude Code 傳給 statusline 的 `rate_limits.five_hour`、`seven_day` 的 `used_percentage`、`resets_at`（Unix 秒） | 既有 statusline 已讀這些欄位；尚未驗證存檔流程 |

### Claude 的接法

- 在 `statusline.sh` 加一段：輸入含 `rate_limits` 時，寫到 `~/.ai-usage-bar/claude/<session_id>.json`，每個 session 一個檔。不含時不寫，保留舊檔。
- 只寫額度欄位、`cost.total_api_duration_ms` 與讀取時間，不寫對話、路徑或帳號資料。先寫暫存檔再改名。寫入失敗不得影響 statusline 原本的輸出。
- 閒置的 session 重繪時會帶著舊額度，所以第一次看到某個 session 只記基準（讀取時間為 0），`total_api_duration_ms` 改變才寫入額度，讀取時間因此代表最後一次 API 回應。
- `Core` 採用讀取時間最新的那個檔，5 小時與 7 天取自同一份。超過 8 天的檔由 `Core` 刪除，只限這個目錄。
- 2026-12-22 實測修正：原本採「同一視窗取最高百分比」，但同一重置週期內百分比會下降（當天由 92% 降到 8%，重置時間不變），閒置 session 的舊值會被選中，因此改為採用最近一次回應。
- `claude -p` 等非互動用量不會觸發 statusline（未驗證），但額度以帳號計，下次任一互動 session 收到回應時會補上。
- 正本在 `personal/plugins/plugharbor/setup/config/statusline.sh`，改正本並補該 repo 的 statusline 測試，再套用到兩台機器的 `~/.claude/statusline.sh`。屬於另一個 repo 的改動，分開提交。
- 沒開 Claude Code 時不會更新，這是接受的限制，以「N 分鐘前更新」標明。不改用未公開的網路端點。

### 更新與失敗

- 啟動時與每 5 分鐘查一次 Antigravity、Codex；兩家平行，各自逾時 30 秒，同一家不重疊執行。Claude 監看檔案變動，並在每輪更新時重讀。
- 執行 CLI 時設 `AGY_CLI_DISABLE_AUTO_UPDATE=true`：查完會結束整個程序樹，不能讓 `agy` 在底下啟動背景更新，否則可能更新到一半被中斷。
- 成功讀數存到本機，重開時先顯示上次結果。
- 查詢失敗：保留上次讀數並轉灰，面板顯示原因；從未成功過則顯示 `--`。
- 讀數超過 15 分鐘未更新：轉灰，面板標示更新時間。
- 重置時間已過、還沒有新讀數：該額度在面板的百分比改顯示 `--`，日期處顯示「待更新」，不自行推定為 0%。小條改用其他仍有效的額度。
- 整個額度視窗不存在或為 null（例如 Codex 的 `secondary`）是正常情況，略過即可；一個視窗都沒有才算失敗。視窗存在但欄位缺少或格式不符，視為失敗，不補預設值。

### 找到 CLI

macOS 從 Finder 啟動的程式拿不到終端機的 PATH，所以依序找：設定檔指定的路徑、程序的 PATH、常見安裝位置（`~/.local/bin`、Homebrew、Windows 的 `%LOCALAPPDATA%\agy\bin`）、macOS 登入 shell 的 PATH。
Windows 的 `codex` 可能是 `.cmd`，要能執行且不開視窗。找不到時面板顯示「找不到 CLI」。

## 專案統計

計算規則沿用 plugharbor 的 `usage-report`（`scripts/sources.mjs` 與 `references/sources.md`），用 C# 重寫：

| 家 | 路徑 | 計算 |
|---|---|---|
| Claude | `~/.claude/projects/**/*.jsonl` | input + output + cache 寫入，不含 cache 讀取；以 `message.id` 去重並保留最後一行 |
| Codex | `~/.codex/sessions/**/*.jsonl` | `total_token_usage.total_tokens` 是累計值，取相鄰兩筆的差，負值算 0 |
| Antigravity | `~/.gemini/antigravity-cli/conversation_summaries.db`，唯讀開啟 | `step_count`，整段對話算在最後修改時間 |

- 區間是現在往前 168 小時。
- 專案歸屬：由工作目錄往上找 git repo 根目錄；worktree 歸到母 repo，並把「工作目錄 → repo」的對應存檔。目錄已不存在時依序：查存檔的對應；同層若有 repo 的名稱加 `-` 是該目錄名的開頭，歸給名稱最長的那個；都沒有才用路徑最後一層當名稱。沒有工作目錄則歸「未知」。不同路徑但同名的 repo 分開計算，顯示時加上一層目錄名。
- 首次完整掃描 Claude 記錄實測約 11 秒（JS 版），所以在背景執行，面板顯示「統計中」。之後記住每個檔案讀到的位置，只讀新增內容；檔案變短或被換掉時重讀該檔。
- 啟動時掃一次，之後每 5 分鐘及手動更新時增量掃描。
- 單行解析失敗就略過並計數；整家失敗只影響該分頁。

## 程式結構

- `Core`：額度來源、CLI 執行、專案統計、狀態判定；不依賴 UI。
- `App`：Avalonia 小條、面板、系統匣、設定。
- `Tests`：用去識別化的樣本檔測試 `Core`。

使用 .NET 10（LTS）與 Avalonia，發布為自帶執行環境的版本。設定、快取與記錄檔放在 `~/.ai-usage-bar/`。記錄檔不寫 CLI 原始輸出，因為 Codex 回應含帳號 ID。

## 發布

Windows x64 與 macOS arm64。Windows 版在 Windows 建置；macOS `.app` 在 Mac 上用腳本建置並做本機（ad-hoc）簽章，Mac 需安裝 .NET 10 SDK。第一版不建遠端 repo、不做 Apple 公證；自動更新見 [自動更新設計](2026-12-24-auto-update-design.md)；未公證的 app 在 Mac 首次開啟需手動允許。

## 驗收

1. 三家的百分比與重置時間，和同一時間 `agy usage`、Codex RPC、Claude Code statusline 的數字一致。
2. 專案占比與 `usage-report` 用同一批固定樣本比對，各家總量相同；歸屬規則另以測試驗證，含現存與已刪除的 worktree。
3. 模擬 CLI 不存在、逾時、格式錯誤、過期讀數，都不會顯示 0%；閒置 Claude session 重繪不會蓋掉較新的額度，也不會更新讀取時間。
4. Windows 連續更新 10 次，沒有主控台視窗閃現或搶焦點。
5. Windows 與 macOS 各自實機驗證：拖曳、記住位置、置頂、面板、系統匣、重開。macOS 未實測前標「未驗證」。

## 交給實作者決定

套件版本、類別切分、圖示繪製方式（不得直接複製 Orca 的圖檔）、面板尺寸與間距、快取檔格式。
