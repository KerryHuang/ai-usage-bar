using System.Diagnostics;
using AiUsageBar.Core;
using AiUsageBar.Core.Projects;

namespace AiUsageBar.Tests;

/// <summary>對本機真實記錄量耗時與占比；設 AIUSAGEBAR_REAL=1 才跑。對應表寫在暫存目錄。</summary>
public class RealLogTests(ITestOutputHelper output)
{
    [Fact]
    public void 真實記錄的耗時與占比()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("AIUSAGEBAR_REAL") == "1", "未設 AIUSAGEBAR_REAL=1");
        using var dir = new TempDir();
        var p = AppPaths.Default;
        var service = new ProjectUsageService([new AntigravityUsageScanner(p.AntigravityDatabase), new CodexUsageScanner(p.CodexLogs), new ClaudeUsageScanner(p.ClaudeLogs)], new(dir["map.json"]));
        for (var i = 1; i <= 2; i++)
        {
            var clock = Stopwatch.StartNew();
            var usage = service.Refresh(DateTimeOffset.UtcNow);
            output.WriteLine($"第 {i} 次 {clock.ElapsedMilliseconds} ms");
            if (i == 1)
                foreach (var u in usage)
                    output.WriteLine($"{u.Provider} {u.Error} {string.Join("、", u.Projects.Select(s => $"{s.Name} {s.Percent:0.0}%"))}");
            Assert.InRange(clock.ElapsedMilliseconds, 0, i == 1 ? 15_000 : 2_000);
        }
    }
}
