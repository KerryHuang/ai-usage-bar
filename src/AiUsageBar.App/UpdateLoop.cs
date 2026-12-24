namespace AiUsageBar.App;

/// <summary>定時檢查新版；下載好後等使用者沒在用時才安裝。</summary>
public sealed class UpdateLoop(Func<CancellationToken, Task<string?>> download, Func<bool> busy, Action<string> install, TimeProvider time) : IAsyncDisposable
{
    static readonly TimeSpan First = TimeSpan.FromMinutes(1);
    static readonly TimeSpan Every = TimeSpan.FromHours(6);
    static readonly TimeSpan Tick = TimeSpan.FromSeconds(30);

    readonly CancellationTokenSource _stop = new();
    Task _loop = Task.CompletedTask;

    // 安裝要跑外部工具，不能佔住 UI 執行緒
    public void Start()
    {
        var first = time.GetUtcNow() + First;
        _loop = Task.Run(() => RunAsync(first));
    }

    // 以時鐘判斷是否到期，電腦睡眠喚醒後才會很快補查
    async Task RunAsync(DateTimeOffset next)
    {
        string? ready = null;
        while (true)
        {
            try
            {
                await Task.Delay(Tick, time, _stop.Token);
                if (ready is null && time.GetUtcNow() >= next)
                {
                    next = time.GetUtcNow() + Every;
                    ready = await download(_stop.Token);
                }
                if (ready is null || busy()) continue;
                var file = ready;
                ready = null;
                install(file);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception) { } // 邊界：更新出錯不影響小條，下次再查
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
    }
}
