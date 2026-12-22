using System.Text.Json;
using AiUsageBar.Core.Cli;

namespace AiUsageBar.Core.Quota;

public sealed class CodexQuotaSource(ICliLocator locator, ICliRunner runner, TimeProvider time) : CliQuotaSource(locator, "codex")
{
    static readonly string[] Requests =
    [
        """{"id":1,"method":"initialize","params":{"clientInfo":{"name":"ai-usage-bar","version":"0.1.0"}}}""",
        """{"method":"initialized"}""",
        """{"id":2,"method":"account/rateLimits/read","params":{}}""",
    ];

    public override Provider Provider => Provider.Codex;

    protected override async Task<IReadOnlyList<QuotaWindow>> QueryAsync(string path, CancellationToken ct)
    {
        var asked = time.GetUtcNow(); // 查詢途中可能睡眠，所以不用收到的時間
        return CodexQuotaParser.Parse(await runner.ExchangeAsync(path, ["app-server"], Requests, IsAnswer, Timeout, ct), asked);
    }

    static bool IsAnswer(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement is { ValueKind: JsonValueKind.Object } o
                && o.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.GetInt64() == 2;
        }
        catch (JsonException) { return false; }
    }
}

public static class CodexQuotaParser
{
    public static IReadOnlyList<QuotaWindow> Parse(string json, DateTimeOffset readAt) => QuotaJson.Parse(json, root =>
    {
        var limits = root.GetProperty("result").GetProperty("rateLimits");
        return from key in new[] { "primary", "secondary" }
               where limits.TryGetProperty(key, out var x) && x.ValueKind != JsonValueKind.Null
               let w = limits.GetProperty(key)
               let length = TimeSpan.FromMinutes(w.GetProperty("windowDurationMins").GetInt64())
               select new QuotaWindow(NameOf(length), QuotaJson.Percent(w.GetProperty("usedPercent").GetDouble()),
                   DateTimeOffset.FromUnixTimeSeconds(w.GetProperty("resetsAt").GetInt64()), length, readAt);
    });

    static string NameOf(TimeSpan length) => length.TotalDays == 7 ? "週額度"
        : length.TotalDays >= 1 ? $"{length.TotalDays:0.#} 天" : $"{length.TotalHours:0.#} 小時";
}
