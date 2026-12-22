# 小條加上 Copilot：設計

日期：2026-12-22　狀態：使用者已核准（選「小條加一格 Copilot」）
沿用 `2026-12-22-ai-usage-bar-design.md` 的全部界線。

## 目的

使用者想看到更多家 AI 的額度，條件是「有才出現」。

## 研究結果（2026-12-22）

- Copilot：可行。Copilot CLI 1.0.84-8 的 RPC `account.getQuota` 不需 prompt，實測 0.9 秒、使用次數不變。
- Pi：本機記錄全部使用 Claude 的帳號，沒有自己的額度可顯示。
- OpenCode、Cursor：找不到官方的查詢方式，第三方工具要用登入 cookie；兩台電腦也都沒裝。

## 做法比較

| 做法 | 取捨 | 結果 |
|---|---|---|
| Copilot CLI 的 RPC | 官方介面；電腦要裝 CLI | 採用，小條加一格 |
| 同上，但只放面板 | 小條不變寬；要點開才看得到 | 使用者未選 |
| `gh api` 打 GitHub 內部端點 | 不必裝 Copilot CLI；端點未公開 | 違反原設計，不採用 |

## 行為

- 執行 `copilot --headless --no-auto-update --log-level none --stdio`，用 `Content-Length` 標頭加 JSON 的格式送 `account.getQuota`。不加 `--log-level none`，每次查詢都會留下一個記錄檔。
- 取 `quotaSnapshots` 各項：已用 = 100 − `remainingPercentage`，超量時算 100%。`hasQuota` 為 false 或 `isUnlimitedEntitlement` 為 true 的略過。
- 名稱：`chat` 對話、`completions` 程式補全、`premium_interactions` 進階請求；其他用原名。
- 不使用 `resetDate`：實測回傳的是已經過去的時間，也不隨查詢改變。小條與面板顯示「無重置日」，不推算。
- 成功查到過一次才出現在小條與面板，排在 Claude 後面；之後失敗則保留舊讀數並轉灰。原本三家的顯示規則不變。
- 不加專案占比分頁。
- 小條原本完整在畫面內、變寬後才超出右緣時，左移到剛好放得下，並存下新位置。（執行者的決定：否則 ↻ 會跑到畫面外。使用者自己拖到只露出一半的小條，照舊不動。）

## 驗收

1. 自動測試全過，含真實 CLI。
2. Mac 小條出現 Copilot，數字與直接呼叫 RPC 相同；連續查詢不增加 `~/.copilot/logs` 的檔案。
3. Windows 沒有 Copilot CLI，小條維持三格。
