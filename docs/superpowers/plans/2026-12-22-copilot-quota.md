# Copilot 額度 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** 小條在查得到 Copilot 額度時多顯示一格。
**Architecture:** 新增 `CopilotQuotaSource`；`ICliRunner` 加一個 `Content-Length` 訊息格式的對話方法；重置時間改為可為 null；畫面層決定是否顯示。
**Tech Stack:** .NET 10、Avalonia、xunit.v3
**Spec:** `docs/superpowers/specs/2026-12-22-copilot-quota-design.md`

## Global Constraints

- 不讀登入憑證、不送 prompt、不記錄 CLI 原始輸出、查不到不顯示 0%。
- `Provider.Copilot` 加在列舉最後：快取以數字存 provider。

## Review Focus

- VS Code 的 Copilot 啟動器存在但沒裝 CLI → 不顯示 Copilot（Task 1、2）
- 未登入時回傳 error → 視為失敗，不顯示 0%（Task 1）
- 回應含多位元組字元 → 長度以位元組計算（Task 1）
- 小條貼右緣時變寬 → 整條仍在畫面內（Task 2）
- 查到過之後失敗 → 保留讀數並轉灰（Task 2）

### Task 1: Copilot 額度來源

**Files:** Create `src/AiUsageBar.Core/Quota/CopilotQuotaSource.cs`、`tests/AiUsageBar.Tests/Fixtures/copilot-quota.json`；Modify `QuotaModels.cs`、`QuotaStatus.cs`、`CliRunner.cs`、`tests/FakeCli/Program.cs`；Test `CliTests.cs`、`QuotaParserTests.cs`、`QuotaStatusTests.cs`、`RealCliTests.cs`

**Interfaces — Produces:**
- `QuotaWindow.ResetsAt` 為 `DateTimeOffset?`；null 不算過期，同分時排在最後
- `ICliRunner.RequestAsync(string path, IReadOnlyList<string> args, string message, TimeSpan timeout, CancellationToken ct) → Task<string>`：送一則、回傳第一則 `id` 為 1 的回應，略過通知
- `CopilotQuotaParser.Parse(string json, DateTimeOffset readAt) → IReadOnlyList<QuotaWindow>`

- [ ] 寫測試：實際回應解析出「對話 29.9%」「程式補全 0%」且無重置日；error、缺欄位、全無額度拋 `FormatException`；超量算 100%；無限額度略過；FakeCli `rpc` 模式先送通知再回中文答案；沒回答就結束拋錯；無重置日不算過期
- [ ] 確認失敗 → 實作 → `dotnet test` 全過 → commit

### Task 2: 畫面與組裝

**Files:** Modify `MainViewModel.cs`、`App.axaml.cs`、`WindowPlacement.cs`、`ShellController.cs`、`README.md`；Test `MainViewModelTests.cs`、`ShellTests.cs`

**Interfaces — Consumes:** Task 1 的 `CopilotQuotaSource(ICliLocator, ICliRunner, TimeProvider)` 與可為 null 的 `ResetsAt`
**Interfaces — Produces:** `WindowPlacement.AfterResize(PixelPoint position, PixelSize before, PixelSize after, IReadOnlyList<PixelRect> workAreas) → PixelPoint`

- [ ] 寫測試：沒讀數時小條與面板都沒有 Copilot；有讀數時排第四、顯示 `30%`／`無重置日`；失敗後仍在且變灰；`WindowPlacement.AfterResize` 把變寬後才超出右緣的小條左移，原本就部分在外的不動
- [ ] 確認失敗 → 實作 → `dotnet test` 全過 → commit

### Task 3: 實機驗收

- [ ] Windows `AIUSAGEBAR_REAL=1` 測試、發布、確認小條三格
- [ ] Mac 建置並重開小條，讀 `~/.ai-usage-bar` 的快取與 RPC 比對，確認 `~/.copilot/logs` 檔數不變
