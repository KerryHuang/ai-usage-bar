using System.Text.Json;

namespace AiUsageBar.Core.Quota;

/// <summary>讀 Claude Code statusline 寫出的額度檔（每個 session 一檔），採用最近一次 API 回應的那份。</summary>
public sealed class ClaudeQuotaSource : INotifyingQuotaSource, IDisposable
{
    static readonly TimeSpan KeepFiles = TimeSpan.FromDays(8);
    static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);

    readonly string _directory;
    readonly TimeProvider _time;
    readonly FileSystemWatcher _watcher;
    readonly ITimer _debounce;

    public ClaudeQuotaSource(string directory, TimeProvider time)
    {
        (_directory, _time) = (directory, time);
        Directory.CreateDirectory(directory);
        _debounce = time.CreateTimer(_ => Changed?.Invoke(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _watcher = new FileSystemWatcher(directory, "*.json");
        _watcher.Created += OnFile;
        _watcher.Changed += OnFile;
        _watcher.Renamed += OnFile;
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>額度檔有變動；短時間內的多次變動只通知一次。</summary>
    public event Action? Changed;

    public Provider Provider => Provider.Claude;

    public Task<QuotaResult> ReadAsync(CancellationToken ct)
    {
        try { return Task.FromResult(Read()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Task.FromResult(new QuotaResult([], "查詢失敗")); }
    }

    // 不能挑百分比最高的：同一個重置週期內額度可能調整而下降，閒置 session 卻還留著舊的高值
    QuotaResult Read()
    {
        (long ReadAt, QuotaWindow[] Windows) latest = (0, []);
        var broken = false;
        foreach (var file in new DirectoryInfo(_directory).EnumerateFiles("*.json"))
        {
            if (_time.GetUtcNow() - file.LastWriteTimeUtc > KeepFiles)
            {
                file.Delete();
                continue;
            }
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file.FullName));
                var readAt = doc.RootElement.GetProperty("read_at").GetInt64(); // 0 是還沒有新回應的基準
                if (readAt <= latest.ReadAt) continue;
                QuotaWindow[] windows = [.. ReadWindow(doc.RootElement, "five_hour", "5 小時", TimeSpan.FromHours(5), readAt),
                    .. ReadWindow(doc.RootElement, "seven_day", "7 天", TimeSpan.FromDays(7), readAt)];
                if (windows.Length > 0) latest = (readAt, windows);
                else broken = true;
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                broken = true;
            }
        }
        return new(latest.Windows, latest.Windows.Length > 0 ? null : broken ? "回應格式不符" : "尚未收到 Claude Code 的額度");
    }

    static IEnumerable<QuotaWindow> ReadWindow(JsonElement root, string key, string name, TimeSpan length, long readAt)
    {
        if (root.TryGetProperty(key, out var w) && w.ValueKind != JsonValueKind.Null)
            yield return new(name, QuotaJson.Percent(w.GetProperty("used_percentage").GetDouble()),
                DateTimeOffset.FromUnixTimeSeconds((long)w.GetProperty("resets_at").GetDouble()), length, DateTimeOffset.FromUnixTimeSeconds(readAt));
    }

    void OnFile(object sender, FileSystemEventArgs e) => _debounce.Change(Debounce, Timeout.InfiniteTimeSpan);

    public void Dispose()
    {
        _watcher.Dispose();
        _debounce.Dispose();
    }
}
