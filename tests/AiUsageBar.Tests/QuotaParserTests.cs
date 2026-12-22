using AiUsageBar.Core.Quota;

namespace AiUsageBar.Tests;

public class QuotaParserTests
{
    static readonly DateTimeOffset ReadAt = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
    static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public void 解析_Antigravity_實際回應()
    {
        var w = Assert.Single(AntigravityQuotaParser.Parse(Fixture("agy-usage.json"), ReadAt));
        Assert.Equal(new QuotaWindow("Gemini Models 週額度", 100, new(2026, 12, 28, 0, 55, 22, TimeSpan.Zero), TimeSpan.FromDays(7), ReadAt), w);
    }

    [Theory]
    [InlineData("\"SUCCESS\"", "\"ERROR\"")]
    [InlineData("\"remaining_fraction\":0,", "")]
    [InlineData("\"remaining_fraction\":0,", "\"remaining_fraction\":null,")]
    [InlineData("\"remaining_fraction\":0,", "\"remaining_fraction\":1.5,")]
    [InlineData(",\"reset_time\":\"2026-12-28T00:55:22Z\"", "")]
    [InlineData("\"buckets\":[", "\"other\":[")]
    [InlineData("{\"conversation_id\"", "oops")]
    public void Antigravity_格式不符要拋錯(string from, string to)
    {
        var json = Fixture("agy-usage.json");
        Assert.Contains(from, json);
        Assert.Throws<FormatException>(() => AntigravityQuotaParser.Parse(json.Replace(from, to), ReadAt));
    }

    [Fact]
    public void Antigravity_沒有任何額度要拋錯() => Assert.Throws<FormatException>(() =>
        AntigravityQuotaParser.Parse("""{"status":"SUCCESS","command":{"data":{"groups":[{"name":"g","buckets":[]}]}}}""", ReadAt));

    [Fact]
    public void 解析_Codex_實際回應()
    {
        var w = Assert.Single(CodexQuotaParser.Parse(Fixture("codex-rate-limits.json"), ReadAt));
        Assert.Equal(new QuotaWindow("週額度", 76, DateTimeOffset.FromUnixTimeSeconds(1798420040), TimeSpan.FromMinutes(10080), ReadAt), w);
    }

    [Fact]
    public void Codex_兩個額度都解析()
    {
        var json = Fixture("codex-rate-limits.json")
            .Replace("\"secondary\":null", "\"secondary\":{\"usedPercent\":12.5,\"windowDurationMins\":300,\"resetsAt\":1798000000}");
        var w = CodexQuotaParser.Parse(json, ReadAt);
        Assert.Equal(["週額度", "5 小時"], w.Select(x => x.Name));
        Assert.Equal(12.5, w[1].UsedPercent);
    }

    [Theory]
    [InlineData("""{"id":2,"result":{"rateLimits":{"primary":null,"secondary":null}}}""")]
    [InlineData("""{"id":2,"error":{"code":-1,"message":"x"}}""")]
    [InlineData("""{"id":2,"result":{"rateLimits":{"primary":{"windowDurationMins":300,"resetsAt":1}}}}""")]
    [InlineData("""{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":5,"windowDurationMins":300}}}}""")]
    [InlineData("not json")]
    public void Codex_格式不符要拋錯(string json) =>
        Assert.Throws<FormatException>(() => CodexQuotaParser.Parse(json, ReadAt));

    [Fact]
    public void 解析_Copilot_實際回應_略過沒有額度的項目()
    {
        var w = CopilotQuotaParser.Parse(Fixture("copilot-quota.json"), ReadAt);
        Assert.Equal(["對話", "程式補全"], w.Select(x => x.Name));
        Assert.Equal([29.9, 0], w.Select(x => Math.Round(x.UsedPercent, 6)));
        Assert.All(w, x => Assert.Equal((null, ReadAt), (x.ResetsAt, x.ReadAt))); // 回應裡的 resetDate 已過期，不可採用
    }

    [Theory]
    [InlineData("-12.5", 100)] // 超量使用
    [InlineData("0", 100)]
    public void Copilot_用完或超量算百分之百(string remaining, double used) =>
        Assert.Equal(used, CopilotQuotaParser.Parse(Fixture("copilot-quota.json").Replace("70.1", remaining), ReadAt)[0].UsedPercent);

    [Fact]
    public void Copilot_略過無限額度_未知項目用原名()
    {
        const string json = """{"id":1,"result":{"quotaSnapshots":{"chat":{"hasQuota":true,"isUnlimitedEntitlement":true,"remainingPercentage":100},"new_kind":{"hasQuota":true,"isUnlimitedEntitlement":false,"remainingPercentage":40}}}}""";
        var w = Assert.Single(CopilotQuotaParser.Parse(json, ReadAt));
        Assert.Equal(("new_kind", 60d), (w.Name, w.UsedPercent));
    }

    [Theory]
    [InlineData("""{"id":1,"error":{"code":-32603,"message":"Not authenticated."}}""")]
    [InlineData("""{"id":1,"result":{"quotaSnapshots":{}}}""")]
    [InlineData("""{"id":1,"result":{"quotaSnapshots":{"chat":{"hasQuota":true,"isUnlimitedEntitlement":false}}}}""")]
    [InlineData("""{"id":1,"result":{"quotaSnapshots":{"chat":{"hasQuota":true,"isUnlimitedEntitlement":false,"remainingPercentage":101}}}}""")]
    [InlineData("""{"id":1,"result":{"quotaSnapshots":{"chat":{"hasQuota":false,"isUnlimitedEntitlement":false,"remainingPercentage":0}}}}""")]
    public void Copilot_格式不符或沒有額度要拋錯(string json) =>
        Assert.Throws<FormatException>(() => CopilotQuotaParser.Parse(json, ReadAt));
}
