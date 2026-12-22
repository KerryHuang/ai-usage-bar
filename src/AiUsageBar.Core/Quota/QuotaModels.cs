namespace AiUsageBar.Core.Quota;

public enum Provider { Antigravity, Codex, Claude, Copilot } // 快取以數字儲存，只能往後加

/// <summary>一個額度視窗；已用百分比為 0～100。ResetsAt 為 null 代表來源沒有提供重置時間。</summary>
public sealed record QuotaWindow(string Name, double UsedPercent, DateTimeOffset? ResetsAt, TimeSpan? Length, DateTimeOffset ReadAt);

/// <summary>失敗時 Windows 為空、Error 為給使用者看的原因。</summary>
public sealed record QuotaResult(IReadOnlyList<QuotaWindow> Windows, string? Error);

public interface IQuotaSource
{
    Provider Provider { get; }
    Task<QuotaResult> ReadAsync(CancellationToken ct);
}

/// <summary>資料變動時會主動通知的來源。</summary>
public interface INotifyingQuotaSource : IQuotaSource
{
    event Action? Changed;
}

public enum Severity { Normal, Warning, Critical }

public sealed record BarItem(Provider Provider, double? UsedPercent, DateTimeOffset? ResetsAt, bool AwaitingReset, bool Stale, Severity Severity);
