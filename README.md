# AI 用量小條

Windows 與 macOS 的桌面懸浮小條，一眼看到各家 AI 的帳號額度用了多少、何時重置；點開看近 7 天的用量花在哪些專案。

![小條：四家的已用百分比與重置時間](docs/images/bar.png)

- **支援**：Antigravity、Codex、Claude；裝了 Copilot CLI 時也顯示 Copilot。
- **安全**：不讀登入憑證，不送出會消耗額度的 prompt。
- **誠實**：查不到就顯示 `--`，不會寫成 0%；資料舊了會變灰。

操作、畫面說明與疑難排解見[使用手冊](docs/manual.md)。

**製作過程**：[查 AI 額度要跑好幾個平台？我做了一條小條，隨時一眼看完](https://kerry-notes.kh-lab.workers.dev/posts/ai-usage-bar/)

## 快速開始

先安裝並登入要顯示的 CLI，再到 [Releases](https://github.com/KerryHuang/ai-usage-bar/releases/latest) 下載：

| 平台 | 檔案 |
|---|---|
| Windows x64 | `AiUsageBar-<版本>-win-x64-setup.exe` |
| macOS（Apple 晶片） | `AiUsageBar-<版本>-macos-arm64.dmg` |

程式沒有付費簽章，第一次開啟會被系統擋下，放行方法見手冊的「[安裝](docs/manual.md#安裝)」。

Claude 的額度要多做一步，見手冊的「[Claude 額度設定](docs/manual.md#claude-額度設定)」。

## 資料來源

| 家 | 額度 | 專案占比 |
|---|---|---|
| Antigravity | `agy usage --json` | 本機對話的步數（沒有 token 數） |
| Codex | `codex app-server` 的額度查詢 | 本機記錄的 token |
| Claude | Claude Code 的 statusline 寫出的檔案 | 本機記錄的 token，不含 cache 讀取 |
| Copilot | Copilot CLI 的 `account.getQuota` | 不統計 |

專案占比是估算，不等於額度百分比。

## 開發

```
src/AiUsageBar.Core   額度來源、CLI 執行、專案統計；不依賴 UI
src/AiUsageBar.App    Avalonia 小條、面板、系統匣
tests                 測試與假 CLI
installer             Windows 安裝程式（Inno Setup）
scripts               建置與打包
docs                  使用手冊、設計文件與計畫
```

執行測試：`dotnet test`。設環境變數 `AIUSAGEBAR_REAL=1` 會另外查真實 CLI、掃描本機記錄，並開關一次開機啟動設定。

### 建置

需要 .NET 10 以上的 SDK。產出都在 `artifacts/`。

| 平台 | 只要程式 | 安裝檔 |
|---|---|---|
| Windows | `scripts\publish-windows.ps1` | `scripts\package-windows.ps1`（另需 Inno Setup 6） |
| macOS | `scripts/create-macos-app.sh` | `scripts/package-macos.sh` |

### CI 與發布

推送到 main 或開 PR 時，GitHub Actions 會在兩個平台測試並產出安裝檔，可在該次執行的頁面下載；只改文件不會觸發。

發布新版：改 `Directory.Build.props` 的 `<Version>` 並合併到 main，再推送同版號的標籤（例如 `git tag v0.2.0` 後 `git push origin v0.2.0`），安裝檔會自動出現在 Releases。0.2.0 以後的使用者會在幾小時內自動更新到這一版，發布前要確認過。

設計與取捨見 [總設計](docs/superpowers/specs/2026-12-22-ai-usage-bar-design.md)與 [Copilot 設計](docs/superpowers/specs/2026-12-22-copilot-quota-design.md)。

## 授權

[MIT](LICENSE)。`installer/ChineseTraditional.isl` 來自 [Inno Setup](https://github.com/jrsoftware/issrc)，依其原本的授權。
