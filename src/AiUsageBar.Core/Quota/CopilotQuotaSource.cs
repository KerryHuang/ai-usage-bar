using AiUsageBar.Core.Cli;

namespace AiUsageBar.Core.Quota;

public sealed class CopilotQuotaSource(ICliLocator locator, ICliRunner runner, TimeProvider time) : CliQuotaSource(locator, "copilot")
{
    // 不關記錄的話，每次查詢都會在 ~/.copilot/logs 留下一個檔
    static readonly string[] Args = ["--headless", "--no-auto-update", "--log-level", "none", "--stdio"];
    const string Request = """{"jsonrpc":"2.0","id":1,"method":"account.getQuota","params":{}}""";

    public override Provider Provider => Provider.Copilot;

    protected override async Task<IReadOnlyList<QuotaWindow>> QueryAsync(string path, CancellationToken ct)
    {
        var asked = time.GetUtcNow(); // 查詢途中可能睡眠，所以不用收到的時間
        return CopilotQuotaParser.Parse(await runner.RequestAsync(path, Args, Request, Timeout, ct), asked);
    }
}

public static class CopilotQuotaParser
{
    // 不採用 resetDate：實測（CLI 1.0.84）回傳的是已經過去的時間
    public static IReadOnlyList<QuotaWindow> Parse(string json, DateTimeOffset readAt) => QuotaJson.Parse(json, root =>
        from q in root.GetProperty("result").GetProperty("quotaSnapshots").EnumerateObject()
        where q.Value.GetProperty("hasQuota").GetBoolean() && !q.Value.GetProperty("isUnlimitedEntitlement").GetBoolean()
        let used = 100 - q.Value.GetProperty("remainingPercentage").GetDouble()
        select new QuotaWindow(NameOf(q.Name), QuotaJson.Percent(Math.Min(100, used)), null, null, readAt)); // 超量時剩餘為負

    static string NameOf(string key) => key switch
    {
        "chat" => "對話", "completions" => "程式補全", "premium_interactions" => "進階請求", _ => key,
    };
}
