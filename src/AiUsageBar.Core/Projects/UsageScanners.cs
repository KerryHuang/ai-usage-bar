using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AiUsageBar.Core.Quota;
using Microsoft.Data.Sqlite;

namespace AiUsageBar.Core.Projects;

public sealed record UsageRecord(Provider Provider, DateTimeOffset At, long Amount, string? Directory);

/// <summary>Records 是區間內的全部記錄；Error 有值代表整家讀不到。</summary>
public sealed record ScanResult(IReadOnlyList<UsageRecord> Records, int SkippedLines, string? Error);

/// <summary>掃描器自行保留進度，第二次起只讀新增內容。</summary>
public interface IUsageScanner
{
    Provider Provider { get; }
    ScanResult Scan(DateTimeOffset since);
}

/// <summary>逐檔增量讀 jsonl；一行壞掉只略過該行。</summary>
public abstract class JsonlUsageScanner(string root) : IUsageScanner
{
    readonly Dictionary<string, FileState> _files = [];

    public abstract Provider Provider { get; }
    public long BytesRead => _files.Values.Sum(f => f.Tail.BytesRead);

    protected abstract bool IsRelevant(ReadOnlySpan<byte> line);
    protected abstract void OnLine(FileState file, JsonElement row);
    protected abstract void OnReset(FileState file);
    protected abstract IEnumerable<UsageRecord> Collect(IEnumerable<FileState> files, DateTimeOffset since);

    public ScanResult Scan(DateTimeOffset since)
    {
        if (!Directory.Exists(root)) return new([], 0, "找不到使用記錄");
        try
        {
            foreach (var gone in _files.Values.Where(f => !File.Exists(f.Path)).ToList())
            {
                OnReset(gone); // 改名的檔會以新路徑重讀，舊的不清掉就重複計算
                _files.Remove(gone.Path);
            }
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (var file in new DirectoryInfo(root).EnumerateFiles("*.jsonl", options)
                         .Select(f => { f.Refresh(); return f; }) // Windows 列目錄時，還開著的檔案大小與時間可能是舊的
                         .Where(f => f.LastWriteTimeUtc >= since.UtcDateTime).OrderBy(f => f.FullName, StringComparer.Ordinal))
            {
                if (!_files.TryGetValue(file.FullName, out var state)) _files[file.FullName] = state = new(file.FullName);
                try { state.Tail.Read(file, () => { state.Skipped = 0; OnReset(state); }, line => Take(state, line)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // 檔案剛被清掉或鎖住：下次再讀
            }
            return new([.. Collect(_files.Values, since)], _files.Values.Sum(f => f.Skipped), null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new([], 0, "讀取使用記錄失敗"); }
    }

    void Take(FileState state, ReadOnlyMemory<byte> line)
    {
        if (!IsRelevant(line.Span)) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            OnLine(state, doc.RootElement);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { state.Skipped++; }
    }

    protected static JsonElement? Get(JsonElement e, params ReadOnlySpan<string> path)
    {
        foreach (var name in path)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out e)) return null;
        return e.ValueKind == JsonValueKind.Null ? null : e;
    }

    protected static long Number(JsonElement e, string name) => Get(e, name)?.GetInt64() ?? 0;

    protected sealed class FileState(string path)
    {
        public string Path { get; } = path;
        public JsonlTail Tail { get; } = new();
        public int Skipped { get; set; }
        public string? Directory { get; set; }
        public long Total { get; set; }
        public List<UsageRecord> Records { get; } = [];
    }
}

/// <summary>輸入＋輸出＋cache 寫入；同一則訊息串流時會寫多行，以 message.id 去重、保留最後一行。</summary>
public sealed class ClaudeUsageScanner(string root) : JsonlUsageScanner(root)
{
    readonly Dictionary<string, (string Path, UsageRecord Record)> _messages = [];

    public override Provider Provider => Provider.Claude;

    protected override bool IsRelevant(ReadOnlySpan<byte> line) => line.IndexOf("\"usage\""u8) >= 0;

    protected override void OnLine(FileState file, JsonElement row)
    {
        if (Get(row, "type")?.ValueEquals("assistant") != true || Get(row, "message", "usage") is not { } usage) return;
        var record = new UsageRecord(Provider, row.GetProperty("timestamp"u8).GetDateTimeOffset(),
            Number(usage, "input_tokens") + Number(usage, "output_tokens") + Number(usage, "cache_creation_input_tokens"),
            Get(row, "cwd")?.GetString());
        _messages[Get(row, "message", "id")?.GetString() ?? $"{file.Path}:{file.Total++}"] = (file.Path, record);
    }

    protected override void OnReset(FileState file)
    {
        foreach (var (id, m) in _messages)
            if (m.Path == file.Path) _messages.Remove(id);
    }

    protected override IEnumerable<UsageRecord> Collect(IEnumerable<FileState> files, DateTimeOffset since)
    {
        foreach (var (id, m) in _messages)
            if (m.Record.At < since) _messages.Remove(id);
        return _messages.Values.Select(m => m.Record);
    }
}

/// <summary>total_tokens 是 session 累計值，取相鄰兩筆的差。</summary>
public sealed class CodexUsageScanner(string root) : JsonlUsageScanner(root)
{
    public override Provider Provider => Provider.Codex;

    protected override bool IsRelevant(ReadOnlySpan<byte> line) =>
        line.IndexOf("\"token_count\""u8) >= 0 || line.IndexOf("\"session_meta\""u8) >= 0;

    protected override void OnLine(FileState file, JsonElement row)
    {
        if (Get(row, "type")?.ValueEquals("session_meta") == true)
        {
            file.Directory ??= Get(row, "payload", "cwd")?.GetString();
            return;
        }
        if (Get(row, "type")?.ValueEquals("event_msg") != true || Get(row, "payload", "type")?.ValueEquals("token_count") != true
            || Get(row, "payload", "info", "total_token_usage", "total_tokens")?.GetInt64() is not { } total) return;
        file.Records.Add(new(Provider, row.GetProperty("timestamp"u8).GetDateTimeOffset(), Math.Max(0, total - file.Total), file.Directory));
        file.Total = total;
    }

    protected override void OnReset(FileState file)
    {
        file.Records.Clear();
        (file.Total, file.Directory) = (0, null);
    }

    protected override IEnumerable<UsageRecord> Collect(IEnumerable<FileState> files, DateTimeOffset since) => files.SelectMany(f =>
    {
        f.Records.RemoveAll(r => r.At < since);
        return f.Records;
    });
}

/// <summary>沒有 token 數，以對話步數估算；整段對話算在最後修改時間。</summary>
public sealed partial class AntigravityUsageScanner(string database) : IUsageScanner
{
    public Provider Provider => Provider.Antigravity;

    public ScanResult Scan(DateTimeOffset since)
    {
        if (!File.Exists(database)) return new([], 0, "找不到使用記錄");
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT step_count, last_modified_time, workspace_uris FROM conversation_summaries";
            using var rows = cmd.ExecuteReader();
            var records = new List<UsageRecord>();
            var skipped = 0;
            while (rows.Read())
            {
                if (rows.IsDBNull(0) || rows.IsDBNull(1)
                    || !DateTimeOffset.TryParse(rows.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)) skipped++;
                else if (at >= since)
                    records.Add(new(Provider, at, rows.GetInt64(0), rows.IsDBNull(2) ? null : DirectoryOf(rows.GetString(2))));
            }
            return new(records, skipped, null);
        }
        catch (Exception e) when (e is SqliteException or InvalidCastException) { return new([], 0, "讀取使用記錄失敗"); }
    }

    static string? DirectoryOf(string uris)
    {
        try
        {
            if (JsonSerializer.Deserialize<string[]>(uris) is not [{ } uri, ..] || !uri.StartsWith("file://", StringComparison.Ordinal)) return null;
            var path = Uri.UnescapeDataString(uri["file://".Length..]);
            return WindowsDrive().IsMatch(path) ? path[1..].Replace('/', '\\') : path;
        }
        catch (JsonException) { return null; }
    }

    [GeneratedRegex("^/[A-Za-z]:")]
    private static partial Regex WindowsDrive();
}
