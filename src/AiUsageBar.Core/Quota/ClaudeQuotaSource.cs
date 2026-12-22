using System.Text.Json;

namespace AiUsageBar.Core.Quota;

/// <summary>讀 Claude Code statusline 寫出的額度檔（每個 session 一檔）並合併成帳號額度。</summary>
public sealed class ClaudeQuotaSource : INotifyingQuotaSource, IDisposable
{
    const long SameWindowSeconds = 60;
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

    QuotaResult Read()
    {
        var fiveHour = new List<Reading>();
        var sevenDay = new List<Reading>();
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
                var root = doc.RootElement;
                // 兩個視窗都讀成功才採用，避免壞檔只被用一半
                Reading? five = ReadWindow(root, "five_hour"), seven = ReadWindow(root, "seven_day");
                if (five is not null) fiveHour.Add(five);
                if (seven is not null) sevenDay.Add(seven);
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                broken = true;
            }
        }
        QuotaWindow[] windows = [.. Merge("5 小時", TimeSpan.FromHours(5), fiveHour), .. Merge("7 天", TimeSpan.FromDays(7), sevenDay)];
        return new(windows, windows.Length > 0 ? null : broken ? "回應格式不符" : "尚未收到 Claude Code 的額度");
    }

    static Reading? ReadWindow(JsonElement root, string name) =>
        root.GetProperty(name) is { ValueKind: not JsonValueKind.Null } w
            ? new(QuotaJson.Percent(w.GetProperty("used_percentage").GetDouble()), (long)w.GetProperty("resets_at").GetDouble(), root.GetProperty("read_at").GetInt64())
            : null;

    // 額度在同一視窗內只增不減，所以取最高值就能排除閒置 session 的舊讀數
    static IEnumerable<QuotaWindow> Merge(string name, TimeSpan length, List<Reading> readings)
    {
        if (readings.Count == 0) yield break;
        var reset = readings.Max(r => r.ResetsAt);
        var same = readings.Where(r => reset - r.ResetsAt <= SameWindowSeconds).ToList();
        yield return new(name, same.Max(r => r.Percent), DateTimeOffset.FromUnixTimeSeconds(reset), length,
            DateTimeOffset.FromUnixTimeSeconds(same.Max(r => r.ReadAt)));
    }

    void OnFile(object sender, FileSystemEventArgs e) => _debounce.Change(Debounce, Timeout.InfiniteTimeSpan);

    public void Dispose()
    {
        _watcher.Dispose();
        _debounce.Dispose();
    }

    sealed record Reading(double Percent, long ResetsAt, long ReadAt);
}
