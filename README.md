# AI 用量小條

Windows 與 macOS 的桌面懸浮小條，顯示 Antigravity、Codex、Claude 的帳號額度與重置時間，查得到 Copilot 時也會顯示；點開看近 7 天各專案占比。

## 使用

- 拖曳小條可移動，位置會記住；點一下開關明細，點 ↻ 立即更新。
- 系統匣（macOS 為選單列）圖示可顯示／隱藏小條、設定開機啟動、結束程式。
- 每 5 分鐘自動更新。80% 起變黃，95% 起變紅。

| 畫面 | 意思 |
|---|---|
| 變灰 | 查詢失敗，或超過 15 分鐘沒有新資料 |
| `--` 待更新 | 重置時間已過，還沒有新讀數 |
| 無重置日 | 來源沒有提供可信的重置時間（Copilot） |
| `--` 無資料 | 從未成功取得，原因看明細 |

## 資料來源

| 家 | 額度 | 專案占比 |
|---|---|---|
| Antigravity | `agy usage --json` | 本機對話的步數（沒有 token 數） |
| Codex | `codex app-server` 的額度查詢 | 本機記錄的 token |
| Claude | Claude Code 的 statusline 寫出的檔案 | 本機記錄的 token，不含 cache 讀取 |
| Copilot | Copilot CLI 的 `account.getQuota` | 不統計 |

程式不讀登入憑證，也不送出 prompt。專案占比是估算，不等於額度百分比。

Copilot 要裝 Copilot CLI 並登入，成功查到過一次才會出現；VS Code 附的啟動器不算。

Claude 的額度需要 plugharbor 的 `setup/config/statusline.sh`（含 `write_usage_file`）裝在 `~/.claude/statusline.sh`。只有互動式的 Claude Code 會更新它；安裝後，既有 session 下一次收到回應才會開始有數字。

## 建置

需要 .NET 10 以上的 SDK。

- Windows：`scripts\publish-windows.ps1`，產出 `artifacts\win-x64\AiUsageBar.exe`。
- macOS（Apple 晶片）：`scripts/create-macos-app.sh`，產出 `artifacts/AiUsageBar.app`。沒有 Apple 公證，若第一次開啟被擋下，到「系統設定 → 隱私權與安全性」允許。

## 設定

資料都在 `~/.ai-usage-bar/`。找不到 CLI 時，在 `settings.json` 指定完整路徑後重開：

```json
{ "CliPaths": { "agy": "/path/to/agy", "codex": "/path/to/codex", "copilot": "/path/to/copilot" } }
```
