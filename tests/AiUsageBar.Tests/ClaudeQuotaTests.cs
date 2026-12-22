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
    public async Task 取重置最晚的視窗()
    {
        Session("a", T, Win(90, T + 1000));
        Session("b", T, Win(5, T + 20000));
        Assert.Equal(5, (await One()).UsedPercent);
    }

    [Fact]
    public async Task 同一視窗取最高百分比與最新讀取時間()
    {
        Session("a", T + 50, Win(30, T + 1000));
        Session("b", T, Win(35, T + 1060));
        var w = await One();
        Assert.Equal(35, w.UsedPercent);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(T + 50), w.ReadAt);
    }

    [Fact]
    public async Task 重置差超過六十秒視為不同視窗()
    {
        Session("a", T, Win(90, T + 1000));
        Session("b", T, Win(5, T + 1061));
        Assert.Equal(5, (await One()).UsedPercent);
    }

    [Fact]
    public async Task 五小時與七天各自合併()
    {
        Session("a", T, Win(7, T + 1000), Win(40, T + 9000));
        Session("b", T, Win(9, T + 1000), Win(38, T + 9000));
        var r = await Read();
        Assert.Null(r.Error);
        Assert.Equal([("5 小時", 9d, TimeSpan.FromHours(5)), ("7 天", 40d, TimeSpan.FromDays(7))],
            r.Windows.Select(w => (w.Name, w.UsedPercent, w.Length!.Value)));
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
