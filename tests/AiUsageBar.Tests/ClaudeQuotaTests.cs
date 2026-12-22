using AiUsageBar.Core.Quota;
using Microsoft.Extensions.Time.Testing;

namespace AiUsageBar.Tests;

public sealed class ClaudeQuotaTests : IDisposable
{
    const long T = 1_798_000_000;
    readonly TempDir _dir = new();
    readonly ClaudeQuotaSource _source;

    public ClaudeQuotaTests() => _source = new(_dir["claude"], new FakeTimeProvider(DateTimeOffset.UtcNow));
    public void Dispose() { _source.Dispose(); _dir.Dispose(); }

    static string Win(double pct, long reset) => $$"""{"used_percentage":{{pct}},"resets_at":{{reset}}}""";

    string Session(string id, long readAt, string fiveHour = "null", string sevenDay = "null") =>
        _dir.Write($"claude/{id}.json", $$"""{"read_at":{{readAt}},"api_ms":1,"five_hour":{{fiveHour}},"seven_day":{{sevenDay}}}""");

    async Task<QuotaResult> Read() => await _source.ReadAsync(TestContext.Current.CancellationToken);
    async Task<QuotaWindow> One() => Assert.Single((await Read()).Windows);

    [Fact]
    public async Task 採用最近一次回應_即使百分比較低()
    {
        // 實際發生過：早上閒置的 session 留著 92%，額度調整後變 8%，重置時間相同
        Session("idle", T, sevenDay: Win(92, T + 1000));
        Session("active", T + 50, sevenDay: Win(8, T + 1000));
        var w = await One();
        Assert.Equal((8d, DateTimeOffset.FromUnixTimeSeconds(T + 50)), (w.UsedPercent, w.ReadAt));
    }

    [Fact]
    public async Task 只有基準的_session_不算讀數()
    {
        Session("baseline", 0);
        Assert.Equal("尚未收到 Claude Code 的額度", (await Read()).Error);
        Session("a", T, Win(7, T + 1000));
        Assert.Equal(7, (await One()).UsedPercent);
    }

    [Fact]
    public async Task 只有一個額度欄位也接受_都沒有就不取代舊讀數()
    {
        Session("old", T, sevenDay: Win(40, T + 9000));
        _dir.Write("claude/new.json", $$"""{"read_at":{{T + 1}},"seven_day":{{Win(41, T + 9000)}}}""");
        _dir.Write("claude/renamed.json", $$"""{"read_at":{{T + 2}},"weekly":{{Win(42, T + 9000)}}}""");
        Assert.Equal(41, (await One()).UsedPercent);
    }

    [Fact]
    public async Task 五小時與七天取自同一份回應()
    {
        Session("old", T, Win(60, T + 500), Win(40, T + 9000));
        Session("new", T + 1, sevenDay: Win(41, T + 9000)); // 方案已沒有 5 小時額度
        Assert.Equal("7 天", (await One()).Name);
        Session("newest", T + 2, Win(1, T + 800), Win(42, T + 9000));
        Assert.Equal([("5 小時", 1d, TimeSpan.FromHours(5)), ("7 天", 42d, TimeSpan.FromDays(7))],
            (await Read()).Windows.Select(w => (w.Name, w.UsedPercent, w.Length!.Value)));
    }

    [Theory]
    [InlineData("{ 壞掉")]
    [InlineData("""{"read_at":1,"five_hour":{"used_percentage":99}}""")]
    public async Task 損毀的檔案不影響其他檔案(string bad)
    {
        _dir.Write("claude/bad.json", bad);
        Assert.Equal("回應格式不符", (await Read()).Error);
        Session("a", T, Win(7, T + 1000));
        Assert.Equal(7, (await One()).UsedPercent);
        Assert.Null((await Read()).Error);
    }

    [Fact]
    public async Task 還沒有資料時說明原因()
    {
        var r = await Read();
        Assert.Empty(r.Windows);
        Assert.Equal("尚未收到 Claude Code 的額度", r.Error);
    }

    [Fact]
    public async Task 只刪除超過八天的額度檔()
    {
        string old = Session("old", T, Win(1, T)), recent = Session("recent", T, Win(2, T)), other = _dir.Write("claude/keep.txt", "");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-8.1));
        File.SetLastWriteTimeUtc(recent, DateTime.UtcNow.AddDays(-7.9));
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-30));
        await Read();
        Assert.Equal((false, true, true), (File.Exists(old), File.Exists(recent), File.Exists(other)));
    }

    [Fact]
    public async Task 連續變動只通知一次()
    {
        var count = 0;
        using var source = new ClaudeQuotaSource(_dir["claude"], TimeProvider.System);
        source.Changed += () => Interlocked.Increment(ref count);
        for (var i = 0; i < 3; i++) Session("a", T + i, Win(i, T));
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.Equal(1, count);
    }
}
