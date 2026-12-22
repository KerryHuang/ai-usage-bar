namespace AiUsageBar.Core.Quota;

public static class QuotaStatus
{
    static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    /// <summary>小條只放一個數字：未過期額度中用最多的那個；全部過期時不推定為 0%。</summary>
    public static BarItem ToBarItem(Provider p, IReadOnlyList<QuotaWindow> windows, string? error, DateTimeOffset now)
    {
        var top = windows.Where(w => !IsExpired(w, now))
            .OrderByDescending(w => w.UsedPercent).ThenByDescending(w => w.ResetsAt)
            .FirstOrDefault();
        if (top is null)
            return new(p, null, null, windows.Count > 0, true, Severity.Normal);

        var stale = error is not null || now - top.ReadAt > StaleAfter;
        return new(p, top.UsedPercent, top.ResetsAt, false, stale, SeverityOf(top.UsedPercent));
    }

    public static bool IsExpired(QuotaWindow w, DateTimeOffset now) => w.ResetsAt <= now;

    public static Severity SeverityOf(double percent) =>
        percent >= 95 ? Severity.Critical : percent >= 80 ? Severity.Warning : Severity.Normal;
}
