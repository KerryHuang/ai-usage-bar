using AiUsageBar.Core.Quota;

namespace AiUsageBar.Core.Projects;

public sealed record ProjectShare(string Name, double Percent);
public sealed record ProviderUsage(Provider Provider, IReadOnlyList<ProjectShare> Projects, string? Error);

/// <summary>近 7 天各專案占比；只在同一家之內比較，因為各家單位不同。</summary>
public sealed class ProjectUsageService(IReadOnlyList<IUsageScanner> scanners, JsonStore<Dictionary<string, string>> store)
{
    const int Shown = 8;
    static readonly TimeSpan Range = TimeSpan.FromHours(168);

    public IReadOnlyList<ProviderUsage> Refresh(DateTimeOffset now)
    {
        var scans = scanners.AsParallel().AsOrdered().Select(s => (s.Provider, Result: Scan(s, now - Range))).ToList();
        var resolver = new ProjectResolver(store.Load());
        var before = resolver.Known.Count;
        ProviderUsage[] usage = [.. scans.Select(s => new ProviderUsage(s.Provider, Shares(s.Result.Records, resolver), s.Result.Error))];
        if (resolver.Known.Count != before) store.Save(new(resolver.Known));
        return usage;
    }

    static ScanResult Scan(IUsageScanner scanner, DateTimeOffset since)
    {
        try { return scanner.Scan(since); }
        catch (Exception) { return new([], 0, "統計失敗"); } // 邊界：一家的記錄格式改了不能拖累其他家
    }

    static List<ProjectShare> Shares(IReadOnlyList<UsageRecord> records, ProjectResolver resolver)
    {
        var projects = records.GroupBy(r => resolver.Resolve(r.Directory) ?? "", StringComparer.OrdinalIgnoreCase)
            .Select(g => (Path: g.Key, Amount: g.Sum(r => r.Amount)))
            .Where(p => p.Amount > 0).OrderByDescending(p => p.Amount).ToList();
        double total = projects.Sum(p => p.Amount);
        var repeated = projects.GroupBy(p => LastSegment(p.Path), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var shares = projects.Take(Shown).Select(p => new ProjectShare(NameOf(p.Path, repeated), p.Amount * 100 / total)).ToList();
        if (projects.Count > Shown) shares.Add(new("其他", projects.Skip(Shown).Sum(p => p.Amount) * 100 / total));
        return shares;
    }

    static string NameOf(string path, HashSet<string> repeated)
    {
        if (path.Length == 0) return "未知";
        var name = LastSegment(path);
        return repeated.Contains(name) && Path.GetDirectoryName(path) is { Length: > 0 } parent ? $"{LastSegment(parent)}/{name}" : name;
    }

    static string LastSegment(string path) => Path.GetFileName(path) is { Length: > 0 } name ? name : path;
}
