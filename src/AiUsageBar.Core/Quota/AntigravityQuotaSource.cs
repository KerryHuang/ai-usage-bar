using AiUsageBar.Core.Cli;

namespace AiUsageBar.Core.Quota;

public sealed class AntigravityQuotaSource(ICliLocator locator, ICliRunner runner, TimeProvider time) : CliQuotaSource(locator, "agy")
{
    public override Provider Provider => Provider.Antigravity;

    protected override async Task<IReadOnlyList<QuotaWindow>> QueryAsync(string path, CancellationToken ct)
    {
        var asked = time.GetUtcNow(); // 查詢途中可能睡眠，所以不用收到的時間
        var r = await runner.RunAsync(path, ["usage", "--json"], Timeout, ct);
        if (r.ExitCode != 0) throw new IOException($"agy 結束碼 {r.ExitCode}");
        return AntigravityQuotaParser.Parse(r.StdOut, asked);
    }
}

public static class AntigravityQuotaParser
{
    public static IReadOnlyList<QuotaWindow> Parse(string json, DateTimeOffset readAt) => QuotaJson.Parse(json, root =>
    {
        if (root.GetProperty("status").GetString() != "SUCCESS") throw new FormatException("agy 回報失敗");
        return from g in root.GetProperty("command").GetProperty("data").GetProperty("groups").EnumerateArray()
               from b in g.GetProperty("buckets").EnumerateArray()
               let weekly = b.GetProperty("window").GetString() == "weekly"
               select new QuotaWindow(
                   $"{g.GetProperty("name").GetString()} {(weekly ? "週額度" : b.GetProperty("name").GetString())}",
                   QuotaJson.Percent((1 - b.GetProperty("remaining_fraction").GetDouble()) * 100),
                   b.GetProperty("reset_time").GetDateTimeOffset(),
                   weekly ? TimeSpan.FromDays(7) : null, readAt);
    });
}
