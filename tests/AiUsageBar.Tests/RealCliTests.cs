using AiUsageBar.Core.Cli;
using AiUsageBar.Core.Quota;

namespace AiUsageBar.Tests;

/// <summary>對真實 CLI 查一次額度；設 AIUSAGEBAR_REAL=1 才跑。不消耗額度。</summary>
public class RealCliTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(Provider.Antigravity)]
    [InlineData(Provider.Codex)]
    public async Task 真實查詢(Provider provider)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("AIUSAGEBAR_REAL") == "1", "未設 AIUSAGEBAR_REAL=1");
        var locator = CliLocator.CreateDefault(new Dictionary<string, string>(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var runner = new CliRunner();
        IQuotaSource source = provider == Provider.Codex
            ? new CodexQuotaSource(locator, runner, TimeProvider.System)
            : new AntigravityQuotaSource(locator, runner, TimeProvider.System);
        var r = await source.ReadAsync(TestContext.Current.CancellationToken);
        Assert.Null(r.Error);
        foreach (var w in r.Windows) output.WriteLine($"{provider} {w.Name} {w.UsedPercent}% {w.ResetsAt.ToLocalTime():MM/dd HH:mm}");
        Assert.NotEmpty(r.Windows);
    }
}
