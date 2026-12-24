# AGENTS.md

- 資料來源與建置見 `README.md`，操作與疑難排解見 `docs/manual.md`；畫面或行為改了要一起更新；設計與取捨見 `docs/superpowers/specs/`。
- 發布流程見 `README.md` 的「CI 與發布」；`scripts/test-windows-installer.ps1` 只給 CI 跑，會動到使用者的安裝與開機啟動。
- `src/AiUsageBar.Core` 不依賴 UI；`src/AiUsageBar.App` 只負責畫面。
- 測試：`dotnet test`。設 `AIUSAGEBAR_REAL=1` 會另外查真實 CLI、掃描本機記錄，並開關一次開機啟動設定。
- 絕對不做：讀登入憑證、送出會消耗額度的 prompt、把查不到顯示成 0%、記錄 CLI 原始輸出。
- Claude 的額度不能取各 session 的最高值：同一重置週期內百分比會下降，要採最近一次 API 回應。
- 自動更新：已安裝的 0.2.0 以上版本靠下列約定更新，改了就會讓它們永遠停在舊版：repo 位置；檔名結尾 `-win-x64-setup.exe`、`-macos-arm64.dmg`，且只用英數、`.`、`-`；dmg 根目錄的 `AiUsageBar.app` 且簽章驗證通過；Inno 的 `AppId`、安裝位置與 `/RELAUNCH=1`。
- 專案占比的計算規則與 plugharbor 的 `usage-report` 相同，改動時用 `tests/AiUsageBar.Tests/Fixtures/README.md` 的方式核對。
