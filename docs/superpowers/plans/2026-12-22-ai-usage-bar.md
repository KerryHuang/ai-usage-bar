# AI 用量小條 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 做出 Windows／macOS 置頂小條，顯示 Antigravity、Codex、Claude 的帳號額度與重置時間，點開看近 7 天專案占比。

**Architecture:** `Core` 負責讀額度、統計專案與判定狀態，不依賴 UI；`App` 只把 `Core` 的結果畫成小條、面板與系統匣。Claude 額度由 plugharbor 的 `statusline.sh` 寫到本機檔案，`Core` 讀取並合併。

**Tech Stack:** .NET 10、Avalonia 12.2.2、Microsoft.Data.Sqlite 10.x、xunit.v3、Avalonia.Headless.XUnit 12.2.2

**Spec:** `docs/superpowers/specs/2026-12-22-ai-usage-bar-design.md`

## Global Constraints

- `TargetFramework` 為 `net10.0`；`App` 用 `WinExe`；`Nullable` 開啟，警告視為錯誤。
- 不讀取、複製或記錄登入憑證；不送出會消耗額度的 prompt；不記錄 CLI 原始輸出。
- 查不到就顯示 `--`，不顯示 0%。
- 子程序一律 `UseShellExecute=false`、`CreateNoWindow=true`。
- 設定、快取、記錄放 `~/.ai-usage-bar/`；測試一律注入暫存目錄，不碰真的家目錄。
- 時間在內部用 `DateTimeOffset`（UTC），顯示才轉本機時區，格式 `MM/dd HH:mm`。
- 介面文字為繁體中文。
- 除 Task 1 外，在 `feat/first-version` 分支實作；commit 逐檔指名 add。

## Review Focus

- CLI 輸出大量 stderr：不可因管線塞滿而卡到逾時（Task 3）。
- 正在被 CLI 寫入、最後一行不完整的 jsonl：這次略過，下次補上且不重複計算（Task 5）。
- 電腦睡眠後喚醒：立即更新，不把睡前讀數當成即時資料（Task 7）。
- 記住的位置在已拔除的螢幕上：移回主螢幕右下角（Task 8）。
- 快取或設定檔損毀：當成沒有該檔繼續啟動（Task 7）。

## 檔案結構

```text
AiUsageBar.slnx
Directory.Build.props
src/AiUsageBar.Core/
  Quota/      QuotaModels.cs  QuotaStatus.cs  AntigravityQuotaSource.cs
              CodexQuotaSource.cs  ClaudeQuotaSource.cs
  Cli/        CliLocator.cs  CliRunner.cs
  Projects/   ProjectResolver.cs  JsonlTail.cs  UsageScanners.cs  ProjectUsageService.cs
  AppPaths.cs  JsonStore.cs  UsageMonitor.cs
src/AiUsageBar.App/
  Program.cs  App.axaml  BarWindow.axaml  PanelWindow.axaml
  MainViewModel.cs  WindowPlacement.cs  StartupRegistration.cs  SingleInstance.cs
tests/AiUsageBar.Tests/      各單元測試與 Fixtures/
scripts/      publish-windows.ps1  create-macos-app.sh
```

---

### Task 1: Claude 額度落檔（plugharbor）

在 plugharbor 另開 worktree（主 checkout 有別人未提交的改動），位置 `personal/plugins/plugharbor-usage-bar`，分支 `feat/statusline-usage-file`。

**Files:**
- Modify: `setup/config/statusline.sh`（額度變數取得之後）
- Test: `setup/tests/statusline.sh`

**Interfaces:**
- Produces: `~/.ai-usage-bar/claude/<session_id>.json`
  `{"read_at":<Unix 秒>,"api_ms":<數字>,"five_hour":{"used_percentage":7,"resets_at":1798420040}|null,"seven_day":同上|null}`

- [ ] **Step 1: 實測前提。** 用暫時的 statusline 指令（`claude --settings` 帶入，不改全域設定）記下兩個 session 的 `session_id`、`cost.total_api_duration_ms`、`rate_limits`。A 收到一次回應後閒置，B 持續使用，再讓 A 重繪。
  通過條件：三個欄位都存在，且 A 重繪時 `total_api_duration_ms` 不變。不成立就停止本計畫，回來改設計。測完刪掉記錄。
- [ ] **Step 2: 寫會失敗的測試**，加在 `echo "PASS` 之前，並把項數改為 8：

```bash
UF="$H/.ai-usage-bar/claude/s1.json"
sl() { (cd "$TMP" && echo "$1" | HOME="$H" bash "$SL"); }
IN='{"session_id":"s1","model":{"display_name":"Opus"},"cost":{"total_api_duration_ms":100},"rate_limits":{"five_hour":{"used_percentage":7.5,"resets_at":1798420040}}}'
sl "$IN" >/dev/null
grep -q '"api_ms":100,"five_hour":{"used_percentage":7.5,"resets_at":1798420040},"seven_day":null' "$UF" || fail "應寫出額度檔"
echo '{"read_at":1,"api_ms":100}' > "$UF"; sl "$IN" >/dev/null
grep -q '"read_at":1,' "$UF" || fail "api_ms 沒變不應重寫"
sl '{"session_id":"s2","model":{"display_name":"Opus"}}' >/dev/null
[ ! -e "$H/.ai-usage-bar/claude/s2.json" ] || fail "沒有 rate_limits 不應寫檔"
rm -rf "$H/.ai-usage-bar"; : > "$H/.ai-usage-bar"
sl "$IN" | grep -q 'Opus' || fail "寫檔失敗不應影響輸出"
```

- [ ] **Step 3:** 執行 `bash setup/tests/statusline.sh`，預期 `FAIL: 應寫出額度檔`。
- [ ] **Step 4: 實作 `write_usage_file`。** `session_id` 只接受 `[A-Za-z0-9-]`，否則不寫；暫存檔與目標同目錄，寫完 `mv -f`；所有錯誤導向 `/dev/null`，函式固定回傳 0。
- [ ] **Step 5:** 重跑測試，預期 `PASS: statusline（8 項）`；commit `feat(setup): statusline 寫出 Claude 額度供用量小條讀取`。
- [ ] **Step 6:** 把正本套用到本機 `~/.claude/statusline.sh`，先備份並確認兩者原本相同；用一次真實回應確認檔案產生。

---

### Task 2: 專案骨架與額度狀態

**Files:**
- Create: `AiUsageBar.slnx`、`Directory.Build.props`、`.gitignore`、三個 csproj、`Quota/QuotaModels.cs`、`Quota/QuotaStatus.cs`
- Test: `tests/AiUsageBar.Tests/QuotaStatusTests.cs`

**Interfaces（Produces）:**

```csharp
public enum Provider { Antigravity, Codex, Claude }
public sealed record QuotaWindow(string Name, double UsedPercent, DateTimeOffset ResetsAt, TimeSpan? Length, DateTimeOffset ReadAt);
public sealed record QuotaResult(IReadOnlyList<QuotaWindow> Windows, string? Error);   // 失敗時 Windows 為空
public interface IQuotaSource { Provider Provider { get; } Task<QuotaResult> ReadAsync(CancellationToken ct); }
public enum Severity { Normal, Warning, Critical }
public sealed record BarItem(Provider Provider, double? UsedPercent, DateTimeOffset? ResetsAt, bool AwaitingReset, bool Stale, Severity Severity);
public static class QuotaStatus {
  public static BarItem ToBarItem(Provider p, IReadOnlyList<QuotaWindow> windows, string? error, DateTimeOffset now);
  public static bool IsExpired(QuotaWindow w, DateTimeOffset now);   // ResetsAt <= now
}
```

- [ ] **Step 1:** 建立骨架，`dotnet build` 成功。
- [ ] **Step 2: 寫會失敗的測試**，`now` 固定：
  - `79.9 → Normal`、`80 → Warning`、`94.9 → Warning`、`95 → Critical`
  - 40% 與 90% 都有效 → 取 90%；同為 90% → 取重置較晚者
  - 90% 已過期、40% 有效 → 取 40%，`AwaitingReset=false`
  - 全部過期 → `UsedPercent=null`、`AwaitingReset=true`
  - 沒有任何額度 → `UsedPercent=null`、`AwaitingReset=false`
  - `ReadAt` 為 15 分鐘整 → `Stale=false`；15 分 1 秒 → `true`；有 `error` → `true`
- [ ] **Step 3:** `dotnet test` 確認失敗，實作後確認全過。
- [ ] **Step 4:** commit `feat(core): 建立專案與額度狀態判定`。

---

### Task 3: Antigravity 與 Codex 額度

**Files:**
- Create: `Cli/CliLocator.cs`、`Cli/CliRunner.cs`、`Quota/AntigravityQuotaSource.cs`、`Quota/CodexQuotaSource.cs`
- Test: `CliTests.cs`、`AntigravityQuotaTests.cs`、`CodexQuotaTests.cs`、`Fixtures/agy-usage.json`、`Fixtures/codex-rate-limits.json`（移除帳號 ID）

**Interfaces（Produces）:**

```csharp
public interface ICliLocator { Task<string?> FindAsync(string name, CancellationToken ct); }
public sealed record CliResult(int ExitCode, string StdOut);
public interface ICliRunner {
  Task<CliResult> RunAsync(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct);
  // 逐行送出 input，讀到符合 isAnswer 的行就回傳並結束子程序
  Task<string> ExchangeAsync(string path, IReadOnlyList<string> args, IReadOnlyList<string> input, Func<string, bool> isAnswer, TimeSpan timeout, CancellationToken ct);
}
public static class AntigravityQuotaParser { public static IReadOnlyList<QuotaWindow> Parse(string json, DateTimeOffset readAt); }
public static class CodexQuotaParser { public static IReadOnlyList<QuotaWindow> Parse(string json, DateTimeOffset readAt); }
```

解析器遇到格式不符丟 `FormatException`；`ReadAsync` 把例外轉成中文 `Error`：找不到為「找不到 CLI」，逾時為「查詢逾時」，格式不符為「回應格式不符」，其餘為「查詢失敗」。

- [ ] **Step 1: 寫會失敗的解析測試：**
  - agy 樣本 → 1 筆，100%，`2026-12-28T00:55:22Z`，名稱 `Gemini Models 週額度`
  - `status` 不是 `SUCCESS`、缺 `remaining_fraction`、`buckets` 全空 → `FormatException`
  - Codex 樣本 → 1 筆，76%，Unix `1798420040`，長度 10080 分鐘，名稱「週額度」；300 分鐘為「5 小時」
  - `secondary: null` 正常；`primary` 與 `secondary` 都是 null、或有 `error` → `FormatException`
- [ ] **Step 2: 寫會失敗的 CLI 測試**（以測試專案附的小型 console 程式當假 CLI）：
  - stderr 寫 1 MB 後才輸出答案 → 5 秒內成功
  - 永不回應 → 逾時丟 `TimeoutException`，子程序及其子孫已結束
  - 尋找順序：設定路徑 → PATH → 常見位置 → macOS 登入 shell；設定路徑不存在時繼續往下找
  - Windows 可執行含空白路徑的 `.cmd`
- [ ] **Step 3:** 確認失敗後實作。Codex 依序送出：

```json
{"id":1,"method":"initialize","params":{"clientInfo":{"name":"ai-usage-bar","version":"0.1.0"}}}
{"method":"initialized"}
{"id":2,"method":"account/rateLimits/read","params":{}}
```

  收到 `id` 為 2 的行才關閉 stdin 並結束子程序。兩家逾時都是 30 秒。
- [ ] **Step 4:** 測試全過；再以真實 CLI 各查一次，和 `agy usage`、Codex RPC 結果比對。
- [ ] **Step 5:** commit `feat(core): 讀取 Antigravity 與 Codex 額度`。

---

### Task 4: Claude 額度合併

**Files:**
- Create: `Quota/ClaudeQuotaSource.cs`
- Test: `ClaudeQuotaTests.cs`

**Interfaces:**
- Consumes: Task 1 的檔案格式、Task 2 的 `QuotaWindow`
- Produces: `ClaudeQuotaSource(string directory, TimeProvider time) : IQuotaSource`、`event Action? Changed`（檔案變動，500 毫秒內合併成一次）

- [ ] **Step 1: 寫會失敗的測試：**
  - A 重置 1000、90%；B 重置 20000、5% → 取 B
  - 重置差 60 秒內：30%（較新）與 35%（較舊）→ 35%，`ReadAt` 取較新；差 61 秒 → 視為不同視窗
  - 5 小時與 7 天各自合併；只有其中一個時正常回傳
  - 一個檔損毀、另一個正常 → 用正常的；全部損毀 →「回應格式不符」
  - 目錄不存在或沒有檔案 →「尚未收到 Claude Code 的額度」
  - 超過 8 天的 `.json` 被刪除；同目錄其他副檔名不動
- [ ] **Step 2:** 確認失敗，實作後全過；commit `feat(core): 合併 Claude Code 額度`。

---

### Task 5: 記錄檔增量掃描

**Files:**
- Create: `Projects/JsonlTail.cs`、`Projects/UsageScanners.cs`
- Test: `UsageScannerTests.cs`、`Fixtures/claude/`、`Fixtures/codex/`、`Fixtures/agy.db`

**Interfaces（Produces）:**

```csharp
public sealed record UsageRecord(Provider Provider, DateTimeOffset At, long Amount, string? Directory);
public sealed record ScanResult(IReadOnlyList<UsageRecord> Records, int SkippedLines, string? Error);
public interface IUsageScanner { Provider Provider { get; } ScanResult Scan(DateTimeOffset since); }  // 回傳區間內全部記錄；物件自行保留進度
```

- [ ] **Step 1: 寫會失敗的測試：**
  - Claude：同一 `message.id` 出現兩行（跨檔、跨兩次掃描也算）→ 只計最後一行；cache 讀取不計
  - Codex：累計 100、250、200 → 100、150、0；`since` 前的累計值只當基準
  - Antigravity：讀 `step_count`、`last_modified_time`、`workspace_uris` 第一項；Windows 的 `file:///c%3A/x` 還原為 `c:\x`；資料庫以唯讀開啟
  - 最後一行不完整 → 不計也不算略過；補完後第二次掃描剛好計一次
  - 檔案變短、或同長度但開頭 256 bytes 不同 → 整檔重讀，不重複計算
  - 第二次掃描只讀新增 bytes（由 `JsonlTail.BytesRead` 驗證）
  - 目錄不存在 → `Error` 為「找不到使用記錄」；壞行 → `SkippedLines=1`
- [ ] **Step 2:** 確認失敗，實作後全過。檔案以 `FileShare.ReadWrite | Delete` 開啟；先用字串比對篩行再解析 JSON。
- [ ] **Step 3:** 用同一批樣本跑 `usage-report` 的 `sources.mjs`，三家總量須與測試期望值相同，把指令寫進 `Fixtures/README.md`。
- [ ] **Step 4:** commit `feat(core): 增量掃描三家使用記錄`。

---

### Task 6: 專案歸屬與占比

**Files:**
- Create: `Projects/ProjectResolver.cs`、`Projects/ProjectUsageService.cs`、`JsonStore.cs`、`AppPaths.cs`
- Test: `ProjectResolverTests.cs`、`ProjectUsageTests.cs`、`JsonStoreTests.cs`

**Interfaces（Produces）:**

```csharp
public sealed class ProjectResolver { public string? Resolve(string? directory); }  // repo 根目錄完整路徑；null 為未知
public sealed record ProjectShare(string Name, double Percent);
public sealed record ProviderUsage(Provider Provider, IReadOnlyList<ProjectShare> Projects, string? Error);
public sealed class ProjectUsageService { public IReadOnlyList<ProviderUsage> Refresh(DateTimeOffset now); }
public sealed class JsonStore<T> { public T? Load(); public void Save(T value); }  // 損毀回 null；寫入用暫存檔再改名
```

- [ ] **Step 1: 寫會失敗的測試：**
  - repo 子目錄 → repo 根；`.git` 為檔案的 worktree → 母 repo；submodule → submodule 自己
  - worktree 解析過後刪除 → 用存檔對應仍歸母 repo
  - 沒有對應、目錄已刪：`plugharbor-tickets-boards` 且同層有 repo `plugharbor`、`plugharbor-tickets` → 歸後者
  - 目錄仍在但不是 repo → 用該目錄；`null` →「未知」
  - Windows 路徑大小寫不同視為同一專案
  - 同名不同路徑 → `company/app`、`personal/app`
  - 10 個專案 → 前 8 名加「其他」，合計 100%；總量 0 → 空清單
  - 只算 `now` 往前 168 小時；損毀的 JSON 載入為 `null`
- [ ] **Step 2:** 確認失敗，實作後全過。直接讀 `.git`，不呼叫 git 程式。
- [ ] **Step 3:** 對本機真實記錄跑一次，記下首次與第二次耗時及前 5 名；首次目標 15 秒內，第二次 2 秒內。
- [ ] **Step 4:** commit `feat(core): 依專案統計用量占比`。

---

### Task 7: 更新排程

**Files:**
- Create: `UsageMonitor.cs`
- Test: `UsageMonitorTests.cs`

**Interfaces（Produces）:**

```csharp
public sealed record ProviderState(Provider Provider, IReadOnlyList<QuotaWindow> Windows, string? Error);
public sealed record UsageSnapshot(IReadOnlyList<ProviderState> Quotas, IReadOnlyList<ProviderUsage>? Projects, bool Refreshing);
public sealed class UsageMonitor : IAsyncDisposable {
  public UsageSnapshot Current { get; }
  public event Action<UsageSnapshot>? Changed;
  public void Start();
  public Task RefreshAsync();
}
```

- [ ] **Step 1: 寫會失敗的測試**（假來源加 `FakeTimeProvider`）：
  - 啟動先發出快取讀數，再發出新讀數；`Projects` 為 null 代表統計中
  - 失敗時保留舊讀數並帶 `Error`；下次成功清除 `Error`
  - 三家順序固定；一家卡住時另外兩家照樣更新
  - 更新中再呼叫 `RefreshAsync` → 每家仍只執行一次
  - 每 5 分鐘更新；時鐘一次跳 2 小時 → 1 分鐘內更新一次，不補跑
  - Claude 的 `Changed` 只觸發重讀 Claude
  - 快取損毀 → 正常啟動
- [ ] **Step 2:** 確認失敗，實作後全過。每 30 秒檢查一次是否到期，以涵蓋睡眠喚醒；專案掃描放背景執行緒。
- [ ] **Step 3:** commit `feat(core): 定時更新與快取`。

---

### Task 8: 小條、面板與系統匣

**Files:**
- Create: `App` 專案內全部檔案與三家自繪的簡單圖示
- Test: `MainViewModelTests.cs`、`WindowPlacementTests.cs`、`SingleInstanceTests.cs`、`WindowTests.cs`（headless）

**Interfaces:**
- Consumes: `UsageMonitor`、`UsageSnapshot`、`QuotaStatus`、`JsonStore<T>`
- Produces: `WindowPlacement.Restore(PixelPoint? saved, PixelSize size, IReadOnlyList<PixelRect> workAreas) : PixelPoint`，第一個工作區為主螢幕，預設距右下角 16 px；`WindowPlacement.PanelPosition(PixelRect bar, PixelSize panel, PixelRect workArea) : PixelPoint`

- [ ] **Step 1: 寫會失敗的測試：**
  - 76% → `76%` 與 `12/28 09:07`（測試固定 UTC+8）；無讀數 → `--`；待重置 → `--` 與「待更新」
  - 面板：剩餘時間 `5 天後`、`3 小時後`、`12 分鐘後`；更新時間 `剛剛更新`、`3 分鐘前更新`
  - Antigravity 註明「依步數估算」，其他兩家「依 token 估算，不等於額度百分比」；掃描前顯示「統計中」
  - 位置：在畫面內保留；螢幕已拔除、或露出不足一半 → 主螢幕右下角
  - 面板在小條上方放不下時改到下方，左右不超出工作區
  - 第二個執行個體通知第一個後結束；第一個收到後顯示小條
  - headless：移動未滿 4 px 才算點擊並開關面板；Esc 與失去焦點會關閉
- [ ] **Step 2:** 確認失敗後實作。小條設定 `Topmost=True`、`ShowInTaskbar=False`、`ShowActivated=False`、無邊框、透明背景；macOS 設 `ShowInDock=false`；`ShutdownMode=OnExplicitShutdown`。
- [ ] **Step 3: 系統匣選單**：「顯示／隱藏小條」「立即更新」「開機時啟動」「結束」。開機啟動預設關閉：Windows 寫 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 的 `AiUsageBar`，macOS 寫 `~/Library/LaunchAgents/local.ai-usage-bar.plist`；關閉時移除。寫入邏輯以注入的介面測試，不改真實設定。
- [ ] **Step 4:** 測試全過；在 Windows 實際執行並截圖，與設計的示意圖比對。
- [ ] **Step 5:** commit `feat(app): 懸浮小條、用量面板與系統匣`。

---

### Task 9: 發布與實機驗收

**Files:**
- Create: `scripts/publish-windows.ps1`、`scripts/create-macos-app.sh`、`README.md`、`AGENTS.md`、`CLAUDE.md`（內容為 `@AGENTS.md`）

- [ ] **Step 1:** Windows 腳本以 `dotnet publish -c Release -r win-x64 --self-contained` 輸出到 `artifacts/win-x64/`；在 PowerShell 5.1 驗證語法，任何失敗回傳非 0。
- [ ] **Step 2:** macOS 腳本參考既有專案的 `scripts/create-macos-bundle.sh`，只做 `osx-arm64` 發布、`Info.plist`（`LSUIElement=true`）、ad-hoc 簽章；簽章失敗即停止，最後跑 `codesign --verify --deep --strict`。
- [ ] **Step 3:** `README.md` 寫安裝、三家資料來源、Claude 需要的 statusline 版本、灰色與 `--` 的意思。
- [ ] **Step 4: Windows 驗收。** 執行發布版，逐項記錄設計「驗收」1 至 5。跳窗與焦點以連續更新 10 次、同時記錄前景視窗與新視窗驗證。「開機時啟動」實際開關一次並確認登錄值，最後還原為關閉。
- [ ] **Step 5: macOS 驗收。** 在 Mac 套用 Task 1 的 `statusline.sh`，建置 `.app`，從 Finder 啟動，確認找得到兩個 CLI，再驗拖曳、位置、置頂、面板、選單列與重開。無法連到 Mac 就標「未驗證」，並列出使用者要做的步驟。
- [ ] **Step 6:** commit `build: 新增發布腳本與使用說明`；更新 `C:\Work\projects\README.md` 的專案狀態。
