namespace AiUsageBar.Core.Quota;

public enum Provider { Antigravity, Codex, Claude }

/// <summary>一個額度視窗；已用百分比為 0～100。</summary>
public sealed record QuotaWindow(string Name, double UsedPercent, DateTimeOffset ResetsAt, TimeSpan? Length, DateTimeOffset ReadAt);

/// <summary>失敗時 Windows 為空、Error 為給使用者看的原因。</summary>
public sealed record QuotaResult(IReadOnlyList<QuotaWindow> Windows, string? Error);

public interface IQuotaSource
{
    Provider Provider { get; }
    Task<QuotaResult> ReadAsync(CancellationToken ct);
}

public enum Severity { Normal, Warning, Critical }

public sealed record BarItem(Provider Provider, double? UsedPercent, DateTimeOffset? ResetsAt, bool AwaitingReset, bool Stale, Severity Severity);
