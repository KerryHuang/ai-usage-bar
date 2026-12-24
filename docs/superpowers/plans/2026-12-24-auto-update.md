# 自動更新 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 小條自己從 GitHub Releases 下載並安裝新版，不需使用者操作。

**Architecture:** Core 負責查版本、下載、核對與節流，不碰 UI；App 負責各平台的安裝與重開，以及「面板開著就延後」。Windows 重用 Inno Setup 安裝檔，macOS 由獨立 shell 腳本替換 `.app`。

**Tech Stack:** .NET 10、HttpClient、System.Text.Json、Inno Setup 6、bash、xUnit v3。

**Spec:** docs/superpowers/specs/2026-12-24-auto-update-design.md

## Global Constraints

- 不加 NuGet 套件；Core 不依賴 UI。
- 啟動 1 分鐘後查一次，之後每 6 小時；同一版 24 小時內只試一次。
- 下載到 `~/.ai-usage-bar/update/`；SHA-256 必須等於 API 的 `digest`，缺少或不符就刪除並放棄。
- 只從安裝位置執行時才更新；任何失敗都不打擾使用者、不影響小條。
- 只連 GitHub，不送使用者資料。User-Agent 固定為 `ai-usage-bar`。

## Review Focus

- 公司網路擋 GitHub、回 403 或回登入頁 HTML：視為這次沒有更新，小條照常運作。
- 下載到一半斷線或睡眠：半成品不得被安裝，下次重新下載。
- 新版裝完仍啟動舊版（安裝失敗）：不得每 6 小時內反覆重啟，24 小時才再試。
- 使用者正開著面板：等關閉才裝。
- 發布剛建立、對應平台的檔案還沒上傳：視為沒有更新。

---

### Task 1: 判讀最新版

**Files:** Create `src/AiUsageBar.Core/Update/ReleaseFeed.cs`；Test `tests/AiUsageBar.Tests/UpdateTests.cs`

**Interfaces:** Produces `record ReleaseAsset(Version Version, string Name, Uri Url, string Sha256)`；`static ReleaseAsset? ReleaseFeed.Parse(string json, Version current, string suffix)`

- [ ] **Step 1:** 測試：`tag_name` `v0.2.0`、目前 `0.1.1`、suffix `-win-x64-setup.exe` 回傳該檔，`Sha256` 為去掉 `sha256:` 的小寫 64 位十六進位；同版、舊版回 null；沒有對應檔案、沒有 `digest`、digest 格式不符、`draft`/`prerelease` 為 true、JSON 是 HTML 或缺欄位都回 null；`0.10.0` 大於 `0.9.0`；下載網址不是 `https://github.com/KerryHuang/ai-usage-bar/` 開頭回 null。
- [ ] **Step 2:** 跑 `dotnet test`，確認因型別不存在而失敗。
- [ ] **Step 3:** 實作。版本一律正規化成三段再比較。
- [ ] **Step 4:** `dotnet test` 通過後 commit。

### Task 2: 下載、核對與節流

**Files:** Create `src/AiUsageBar.Core/Update/Updater.cs`；Modify `src/AiUsageBar.Core/AppPaths.cs`；Test `tests/AiUsageBar.Tests/UpdateTests.cs`

**Interfaces:**
- Consumes: Task 1。
- Produces: `AppPaths.Update`（`~/.ai-usage-bar/update`）；`sealed class Updater(HttpClient http, string directory, Version current, string suffix, TimeProvider time)`，方法 `Task<string?> DownloadAsync(CancellationToken)`（核對過的檔案路徑，沒有更新或失敗回 null）、`void MarkAttempt()`（安裝前呼叫，記下最近下載的版本與時間到 `attempt.json`）、`void Clean()`（刪除下載檔，保留 `attempt.json`）。

- [ ] **Step 1:** 用假的 `HttpMessageHandler` 測試：雜湊相符回傳路徑且內容正確；不符回 null 且目錄內沒有安裝檔；403、逾時、斷線回 null 且沒有半成品；`MarkAttempt` 後 24 小時內同版回 null 且不下載，滿 24 小時或出現更新的版本就再下載；`Clean` 後 `attempt.json` 還在。
- [ ] **Step 2:** 確認失敗。
- [ ] **Step 3:** 實作：先寫 `<檔名>.part`，核對後才改名。取消要照常拋出，其他網路與檔案錯誤回 null。
- [ ] **Step 4:** 通過後 commit。

### Task 3: 各平台安裝

**Files:** Create `src/AiUsageBar.App/UpdateInstaller.cs`、`src/AiUsageBar.App/macOS/replace-app.sh`；Modify `src/AiUsageBar.App/AiUsageBar.App.csproj`（腳本設為 EmbeddedResource）、`installer/ai-usage-bar.iss`；Test `tests/AiUsageBar.Tests/UpdateTests.cs`

**Interfaces:**
- Produces: `sealed record UpdateInstaller(string Suffix, Func<string, bool> Start)`；`static UpdateInstaller? UpdateInstaller.ForCurrentInstall(string baseDirectory)`，不是安裝位置就回 null。`Start(file)` 回 true 代表安裝已交給獨立程序。
- `replace-app.sh <pid> <新 app> <目標 app>`：等 pid 結束（最多 30 秒，逾時就放棄且不動目標），把目標改名為 `<目標>.old`、搬入新 app、`open -g` 開啟、刪除 `.old`；搬入失敗就把 `.old` 改回並重開。

- [ ] **Step 1:** 測試 `ForCurrentInstall`：Windows 目錄有 `unins000.exe` 才算安裝；macOS 路徑要以 `.app/Contents/MacOS` 結尾且上層可寫；其餘回 null。
- [ ] **Step 2:** 確認失敗後實作。Windows 執行 `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1`；iss 加 `[Run]` 項目 `Flags: nowait; Check: ShouldRelaunch`，`ShouldRelaunch` 判斷 `{param:RELAUNCH|0}` 為 `1`。
- [ ] **Step 3:** macOS `Start`：`hdiutil attach -nobrowse -readonly`、`codesign --verify --deep --strict`、`ditto` 到目標旁的 `.AiUsageBar.app.new`、卸載，再以 `nohup` 啟動腳本並結束本程式。
- [ ] **Step 4:** 通過後 commit。

### Task 4: 接上小條

**Files:** Create `src/AiUsageBar.App/UpdateLoop.cs`；Modify `src/AiUsageBar.App/App.axaml.cs`、`src/AiUsageBar.App/ShellController.cs`；Test `tests/AiUsageBar.Tests/UpdateTests.cs`

**Interfaces:** Consumes Task 2、3。Produces `sealed class UpdateLoop(Func<CancellationToken, Task<string?>> download, Func<bool> busy, Action<string> install, TimeProvider time) : IAsyncDisposable`，方法 `Start()`。

- [ ] **Step 1:** 用 `FakeTimeProvider` 同等的既有測試做法驗證：59 秒不查、60 秒查；沒有更新時 6 小時後再查；`busy` 為 true 不安裝，變 false 後 30 秒內安裝；下載拋例外不影響下一次。
- [ ] **Step 2:** 確認失敗後實作，並在 App 啟動時 `Clean()`、選單最上方加停用的「AI 用量 <版本>」項目。
- [ ] **Step 3:** 通過後 commit。

### Task 5: CI 實測、文件與版號

**Files:** Modify `scripts/test-windows-installer.ps1`、`.github/workflows/build.yml`、`Directory.Build.props`（0.2.0）、`README.md`、`docs/manual.md`、總設計第 129 行；Create `scripts/test-macos-update.sh`

- [ ] **Step 1:** Windows：程式執行中以 `/RELAUNCH=1` 覆蓋安裝，斷言舊程序結束、30 秒內出現新的程序；不帶參數時不重開。
- [ ] **Step 2:** macOS：對暫存目錄的 app 跑 `replace-app.sh`，斷言換成新版且能執行；新 app 不存在時斷言舊版還原。
- [ ] **Step 3:** 手冊「升級與移除」「隱私」、README、總設計同步。
- [ ] **Step 4:** push、開 PR、CI 全綠；獨立審查整條分支。
- [ ] **Step 5:** 合併並發布 v0.2.0，裝到兩台 Windows；下一個修訂版發布時確認自動更新。
