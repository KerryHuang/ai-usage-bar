using AiUsageBar.Core.Cli;
using AiUsageBar.Core.Quota;

namespace AiUsageBar.Tests;

/// <summary>對真實 CLI 查一次額度；設 AIUSAGEBAR_REAL=1 才跑。不消耗額度。</summary>
public class RealCliTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(Provider.Antigravity)]
    [InlineData(Provider.Codex)]
    [InlineData(Provider.Copilot)]
    public async Task 真實查詢(Provider provider)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("AIUSAGEBAR_REAL") == "1", "未設 AIUSAGEBAR_REAL=1");
        var locator = CliLocator.CreateDefault(new Dictionary<string, string>(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var runner = new CliRunner();
        IQuotaSource source = provider switch
        {
            Provider.Codex => new CodexQuotaSource(locator, runner, TimeProvider.System),
            Provider.Copilot => new CopilotQuotaSource(locator, runner, TimeProvider.System),
            _ => new AntigravityQuotaSource(locator, runner, TimeProvider.System),
        };
        var r = await source.ReadAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(provider == Provider.Copilot && r.Error is not null, $"這台查不到 Copilot：{r.Error}"); // 選用，不是每台都有
        Assert.Null(r.Error);
        foreach (var w in r.Windows) output.WriteLine($"{provider} {w.Name} {w.UsedPercent}% {w.ResetsAt?.ToLocalTime():MM/dd HH:mm}");
        Assert.NotEmpty(r.Windows);
    }
}
