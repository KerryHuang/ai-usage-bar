using AiUsageBar.Core.Projects;
using AiUsageBar.Core.Quota;

namespace AiUsageBar.Core;

public sealed record ProviderState(Provider Provider, IReadOnlyList<QuotaWindow> Windows, string? Error);

/// <summary>Projects 為 null 代表還在統計。</summary>
public sealed record UsageSnapshot(IReadOnlyList<ProviderState> Quotas, IReadOnlyList<ProviderUsage>? Projects, bool Refreshing);

/// <summary>定時更新各家額度與專案占比；查詢失敗時保留上次讀數並附上原因。</summary>
public sealed class UsageMonitor(
    IReadOnlyList<IQuotaSource> sources, Func<DateTimeOffset, IReadOnlyList<ProviderUsage>> projects,
    JsonStore<List<ProviderState>> cache, TimeProvider time) : IAsyncDisposable
{
    static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(30);

    readonly Lock _lock = new();
    readonly Dictionary<Provider, SemaphoreSlim> _reading = sources.ToDictionary(s => s.Provider, _ => new SemaphoreSlim(1));
    readonly CancellationTokenSource _stop = new();
    UsageSnapshot _current = new([.. sources.Select(s => new ProviderState(s.Provider, [], null))], null, false);
    Task _refresh = Task.CompletedTask;
    DateTimeOffset _lastRefresh;
    ITimer? _timer;

    public UsageSnapshot Current { get { lock (_lock) return _current; } }

    /// <summary>有新資料，或時間經過而需要重算過期與變灰；可能在任何執行緒觸發。</summary>
    public event Action<UsageSnapshot>? Changed;

    public void Start()
    {
        var saved = cache.Load() ?? [];
        Update(s => s with
        {
            Quotas = [.. s.Quotas.Select(q => q with { Windows = [.. saved.FirstOrDefault(c => c?.Provider == q.Provider)?.Windows?.Where(w => w is { UsedPercent: >= 0 and <= 100 }) ?? []] })],
        });
        foreach (var source in sources.OfType<INotifyingQuotaSource>())
            source.Changed += () => _ = ReadAsync(source);
        _ = RefreshAsync();
        _timer = time.CreateTimer(_ => Tick(), null, CheckEvery, CheckEvery);
    }

    /// <summary>更新全部；已在更新中就等同一次，不重複查詢。</summary>
    public Task RefreshAsync()
    {
        lock (_lock)
        {
            if (!_refresh.IsCompleted) return _refresh;
            _lastRefresh = time.GetUtcNow();
            return _refresh = Task.Run(RefreshCoreAsync);
        }
    }

    // 以時鐘判斷是否到期而不是數次數，電腦睡眠喚醒後才會立刻補一次
    void Tick()
    {
        bool due;
        lock (_lock) due = time.GetUtcNow() - _lastRefresh >= Interval;
        if (due) _ = RefreshAsync();
        Changed?.Invoke(Current); // 上一輪還卡著時不會有新讀數，舊讀數仍要變灰
    }

    async Task RefreshCoreAsync()
    {
        Update(s => s with { Refreshing = true });
        await Task.WhenAll([.. sources.Select(ReadAsync), Task.Run(ReadProjects)]);
        Update(s => s with { Refreshing = false });
    }

    // 同一家一次只讀一個：檔案通知與定時更新重疊時，先開始的舊讀數才不會後到而蓋掉新讀數
    async Task ReadAsync(IQuotaSource source)
    {
        var gate = _reading[source.Provider];
        try { await gate.WaitAsync(_stop.Token); }
        catch (OperationCanceledException) { return; }
        try { await ReadCoreAsync(source); }
        finally { gate.Release(); }
    }

    async Task ReadCoreAsync(IQuotaSource source)
    {
        QuotaResult result;
        try { result = await source.ReadAsync(_stop.Token); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception) { result = new([], "查詢失敗"); } // 邊界：任何一家出錯都不能中斷其他家
        Update(s => s with
        {
            Quotas = [.. s.Quotas.Select(q => q.Provider != source.Provider ? q
                : new ProviderState(q.Provider, result.Error is null ? result.Windows : q.Windows, result.Error))],
        });
        if (result.Error is not null) return;
        lock (cache) cache.Save([.. Current.Quotas]);
    }

    void ReadProjects()
    {
        IReadOnlyList<ProviderUsage>? usage = null;
        try { usage = projects(time.GetUtcNow()); }
        catch (Exception) { } // 邊界：統計失敗不影響額度，保留上次結果
        Update(s => s with { Projects = usage ?? s.Projects ?? [.. sources.Select(x => new ProviderUsage(x.Provider, [], "統計失敗"))] });
    }

    void Update(Func<UsageSnapshot, UsageSnapshot> change)
    {
        UsageSnapshot next;
        lock (_lock) next = _current = change(_current);
        Changed?.Invoke(next);
    }

    public async ValueTask DisposeAsync()
    {
        if (_timer is not null) await _timer.DisposeAsync();
        await _stop.CancelAsync();
        await _refresh;
        foreach (var gate in _reading.Values) await gate.WaitAsync(); // 檔案通知觸發的讀取不在 _refresh 內，也要等它寫完快取
    }
}
