using AiUsageBar.Core.Quota;

namespace AiUsageBar.Tests;

public class QuotaStatusTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

    static QuotaWindow W(double pct, double resetHours = 24, double ageSeconds = 0) =>
        new("w", pct, Now.AddHours(resetHours), null, Now.AddSeconds(-ageSeconds));

    static BarItem Item(string? error, params QuotaWindow[] w) => QuotaStatus.ToBarItem(Provider.Codex, w, error, Now);

    [Theory]
    [InlineData(79.9, Severity.Normal)]
    [InlineData(80, Severity.Warning)]
    [InlineData(94.9, Severity.Warning)]
    [InlineData(95, Severity.Critical)]
    public void 依百分比決定顏色等級(double pct, Severity expected) => Assert.Equal(expected, Item(null, W(pct)).Severity);

    [Fact]
    public void 取百分比最高的額度() => Assert.Equal(90, Item(null, W(40), W(90)).UsedPercent);

    [Fact]
    public void 同分時取重置較晚的() => Assert.Equal(Now.AddHours(9), Item(null, W(90, 9), W(90, 3)).ResetsAt);

    [Fact]
    public void 過期的額度不參與比較()
    {
        var item = Item(null, W(90, -1), W(40));
        Assert.Equal(40, item.UsedPercent);
        Assert.False(item.AwaitingReset);
    }

    [Fact]
    public void 全部過期時等待更新而不是零()
    {
        var item = Item(null, W(90, 0), W(40, -1));
        Assert.Null(item.UsedPercent);
        Assert.Null(item.ResetsAt);
        Assert.True(item.AwaitingReset);
    }

    [Fact]
    public void 沒有重置日的額度不算過期()
    {
        var item = Item(null, W(40) with { ResetsAt = null }, W(90, -1));
        Assert.Equal((40, null, false, false), (item.UsedPercent, item.ResetsAt, item.AwaitingReset, item.Stale));
    }

    [Fact]
    public void 沒有額度時不是等待重置()
    {
        var item = Item("查詢失敗");
        Assert.Null(item.UsedPercent);
        Assert.False(item.AwaitingReset);
        Assert.True(item.Stale);
    }

    [Theory]
    [InlineData(900, null, false)]
    [InlineData(901, null, true)]
    [InlineData(0, "查詢逾時", true)]
    public void 超過十五分鐘或有錯誤就算過舊(double age, string? error, bool stale) =>
        Assert.Equal(stale, Item(error, W(10, 24, age)).Stale);
}
