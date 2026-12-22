using AiUsageBar.Core;
using AiUsageBar.Core.Projects;
using AiUsageBar.Core.Quota;
using Microsoft.Extensions.Time.Testing;

namespace AiUsageBar.Tests;

public sealed class UsageMonitorTests : IAsyncDisposable
{
    static readonly DateTimeOffset T0 = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
    readonly TempDir _dir = new();
    readonly FakeTimeProvider _time = new(T0);
    readonly StubSource _agy = new(Provider.Antigravity), _codex = new(Provider.Codex), _claude = new(Provider.Claude);
    readonly JsonStore<List<ProviderState>> _cache;
    readonly List<UsageSnapshot> _seen = [];
    Func<DateTimeOffset, IReadOnlyList<ProviderUsage>> _projects = _ => [];
    UsageMonitor? _monitor;

    public UsageMonitorTests() => _cache = new(_dir["quota.json"]);

    public async ValueTask DisposeAsync()
    {
        if (_monitor is not null) await _monitor.DisposeAsync();
        _dir.Dispose();
    }

    UsageMonitor Start()
    {
        _monitor = new([_agy, _codex, _claude], now => _projects(now), _cache, _time);
        _monitor.Changed += s => { lock (_seen) _seen.Add(s); };
        _monitor.Start();
        return _monitor;
    }

    static QuotaWindow W(double pct) => new("週額度", pct, T0.AddDays(5), TimeSpan.FromDays(7), T0);
    static double? Pct(UsageSnapshot s, Provider p) => s.Quotas.Single(q => q.Provider == p).Windows.SingleOrDefault()?.UsedPercent;
    static string? Error(UsageSnapshot s, Provider p) => s.Quotas.Single(q => q.Provider == p).Error;

    static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 1000 && !done(); i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(done(), "等候逾時");
    }

    [Fact]
    public async Task 啟動先給快取再給新讀數且順序固定()
    {
        _cache.Save([new(Provider.Codex, [W(11)], null)]);
        _codex.Next = new([W(22)], null);
        var m = Start();
        Assert.Equal(11, Pct(_seen[0], Provider.Codex));
        Assert.Null(_seen[0].Projects);
        await Until(() => Pct(m.Current, Provider.Codex) == 22 && m.Current.Projects is not null);
        Assert.Equal([Provider.Antigravity, Provider.Codex, Provider.Claude], m.Current.Quotas.Select(q => q.Provider));
        await Until(() => _cache.Load()?.Single(q => q.Provider == Provider.Codex).Windows[0].UsedPercent == 22);
    }

    [Fact]
    public async Task 失敗保留舊讀數_成功後清除錯誤()
    {
        _codex.Next = new([W(22)], null);
        var m = Start();
        await Until(() => Pct(m.Current, Provider.Codex) == 22 && !m.Current.Refreshing);
        _codex.Next = new([], "查詢逾時");
        await m.RefreshAsync();
        Assert.Equal((22d, "查詢逾時"), (Pct(m.Current, Provider.Codex), Error(m.Current, Provider.Codex)));
        _codex.Next = new([W(23)], null);
        await m.RefreshAsync();
        Assert.Equal((23d, null), (Pct(m.Current, Provider.Codex), Error(m.Current, Provider.Codex)));
    }

    [Fact]
    public async Task 一家卡住不影響另外兩家()
    {
        _agy.Gate = new();
        _codex.Next = new([W(22)], null);
        var m = Start();
        await Until(() => Pct(m.Current, Provider.Codex) == 22);
        Assert.True(m.Current.Refreshing);
        _agy.Gate.SetResult();
        await Until(() => !m.Current.Refreshing);
    }

    [Fact]
    public async Task 更新中再按更新不會重複查詢()
    {
        _agy.Gate = new();
        var m = Start();
        var again = m.RefreshAsync();
        _agy.Gate.SetResult();
        await again;
        Assert.Equal((1, 1), (_agy.Calls, _codex.Calls));
    }

    [Fact]
    public async Task 每五分鐘更新()
    {
        var m = Start();
        await Until(() => !m.Current.Refreshing && _codex.Calls == 1);
        _time.Advance(TimeSpan.FromSeconds(270));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(1, _codex.Calls);
        _time.Advance(TimeSpan.FromSeconds(30));
        await Until(() => _codex.Calls == 2);
    }

    [Fact]
    public async Task 睡眠喚醒後只補更新一次()
    {
        var m = Start();
        await Until(() => !m.Current.Refreshing && _codex.Calls == 1);
        _time.AdjustTime(T0.AddHours(2)); // 時鐘跳了，計時器沒有觸發
        _time.Advance(TimeSpan.FromSeconds(30));
        await Until(() => _codex.Calls == 2 && !m.Current.Refreshing);
        _time.Advance(TimeSpan.FromSeconds(30));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(2, _codex.Calls);
    }

    [Fact]
    public async Task 沒有新讀數時仍定時通知畫面重算()
    {
        var m = Start();
        await Until(() => !m.Current.Refreshing);
        int before; lock (_seen) before = _seen.Count;
        _time.Advance(TimeSpan.FromSeconds(30));
        await Until(() => { lock (_seen) return _seen.Count > before; });
    }

    [Fact]
    public async Task Claude_檔案變動只重讀_Claude()
    {
        var m = Start();
        await Until(() => !m.Current.Refreshing && _claude.Calls == 1);
        _claude.Next = new([W(8)], null);
        _claude.Notify();
        await Until(() => Pct(m.Current, Provider.Claude) == 8);
        Assert.Equal((2, 1), (_claude.Calls, _codex.Calls));
    }

    [Theory]
    [InlineData("{ 壞掉")]
    [InlineData("[null]")]
    [InlineData("""[{"Provider":1,"Windows":null}]""")]
    [InlineData("""[{"Provider":1,"Windows":[null],"Error":null}]""")]
    [InlineData("""[{"Provider":1,"Windows":[{"Name":"週額度","ResetsAt":"2026-12-28T00:00:00+00:00","Length":null,"ReadAt":"2026-12-22T00:00:00+00:00"}],"Error":null}]""")]
    [InlineData("""[{"Provider":1,"Windows":[{"Name":"週額度","UsedPercent":150,"ResetsAt":"2026-12-28T00:00:00+00:00","Length":null,"ReadAt":"2026-12-22T00:00:00+00:00"}],"Error":null}]""")]
    public async Task 快取損毀仍正常啟動(string content)
    {
        _dir.Write("quota.json", content);
        _codex.Next = new([W(22)], null);
        var m = Start();
        Assert.All(_seen[0].Quotas, q => Assert.Empty(q.Windows)); // 不可把缺少的百分比補成 0
        await Until(() => Pct(m.Current, Provider.Codex) == 22);
    }

    [Fact]
    public async Task 同一家的讀取不重疊_避免舊讀數蓋掉新讀數()
    {
        _claude.Gate = new();
        var m = Start();
        await Until(() => _claude.Calls == 1);
        _claude.Notify();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(1, _claude.Calls);
        _claude.Next = new([W(8)], null);
        _claude.Gate.SetResult();
        await Until(() => _claude.Calls == 2 && Pct(m.Current, Provider.Claude) == 8);
    }

    [Fact]
    public async Task 上一輪卡住時仍通知畫面重算()
    {
        _agy.Gate = new();
        var m = Start();
        await Until(() => m.Current.Projects is not null);
        _time.AdjustTime(T0.AddHours(2));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        int before; lock (_seen) before = _seen.Count;
        _time.Advance(TimeSpan.FromSeconds(30));
        await Until(() => { lock (_seen) return _seen.Count > before; });
        _agy.Gate.SetResult();
    }

    [Fact]
    public async Task 來源或統計拋出例外不會中斷更新()
    {
        _codex.Throw = true;
        _projects = _ => throw new InvalidOperationException();
        _agy.Next = new([W(5)], null);
        var m = Start();
        await Until(() => !m.Current.Refreshing && m.Current.Projects is not null);
        Assert.Equal((5d, "查詢失敗"), (Pct(m.Current, Provider.Antigravity), Error(m.Current, Provider.Codex)));
        Assert.All(m.Current.Projects!, p => Assert.Equal("統計失敗", p.Error));
        Assert.Equal(3, m.Current.Projects!.Count);
    }

    sealed class StubSource(Provider provider) : INotifyingQuotaSource
    {
        int _calls;
        public Provider Provider => provider;
        public QuotaResult Next = new([], "尚無資料");
        public TaskCompletionSource? Gate;
        public bool Throw;
        public int Calls => _calls;
        public event Action? Changed;
        public void Notify() => Changed?.Invoke();
        public async Task<QuotaResult> ReadAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            if (Gate is not null) await Gate.Task.WaitAsync(ct);
            return Throw ? throw new InvalidOperationException() : Next;
        }
    }
}
