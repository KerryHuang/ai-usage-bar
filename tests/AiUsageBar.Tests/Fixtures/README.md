# 使用記錄樣本

`claude/`、`codex/`、`agy.sql` 是手寫的假資料，區間起點固定為 `2026-12-15T00:00:00Z`。
以 plugharbor 的 `usage-report` 核對各家總量（在 repo 根目錄執行；`SOURCES` 是 `sources.mjs` 的 file URL）：

```bash
node tests/AiUsageBar.Tests/Fixtures/compare.mjs "$SOURCES"
```

預期：`claude 141`、`codex 250`、`agy 47`，與 `UsageScannerTests` 的期望值相同。
