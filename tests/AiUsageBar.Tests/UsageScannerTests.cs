using AiUsageBar.Core.Projects;
using Microsoft.Data.Sqlite;

namespace AiUsageBar.Tests;

public sealed class UsageScannerTests : IDisposable
{
    static readonly DateTimeOffset Since = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
    readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    static string Claude(string id, long output, string cwd = "/work/a", string at = "2026-12-20T00:00:00Z") =>
        $$$$"""{"type":"assistant","timestamp":"{{{{at}}}}","cwd":"{{{{cwd}}}}","message":{"id":"{{{{id}}}}","usage":{"input_tokens":0,"output_tokens":{{{{output}}}}}}}""" + "\n";

    static long Sum(ScanResult r) => r.Records.Sum(x => x.Amount);
    ClaudeUsageScanner Scanner() => new(_dir["c"]);

    [Fact]
    public void Claude_總量與_usage_report_相同()
    {
        var r = new ClaudeUsageScanner(Path.Combine(Fixtures, "claude")).Scan(Since);
        Assert.Equal((141, 1, null), (Sum(r), r.SkippedLines, r.Error));
    }

    [Fact]
    public void Codex_累計值換算成增量()
    {
        var r = new CodexUsageScanner(Path.Combine(Fixtures, "codex")).Scan(Since);
        Assert.Equal([100, 150, 0], r.Records.Select(x => x.Amount));
        Assert.All(r.Records, x => Assert.Equal("/work/c", x.Directory));
    }

    [Fact]
    public void Antigravity_步數與工作目錄()
    {
        var path = _dir["agy.db"];
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = File.ReadAllText(Path.Combine(Fixtures, "agy.sql"));
            cmd.ExecuteNonQuery();
        }
        File.SetAttributes(path, FileAttributes.ReadOnly);
        var r = new AntigravityUsageScanner(path).Scan(Since);
        Assert.Null(r.Error);
        Assert.Equal([(12, @"c:\work\專案"), (30, "/Users/me/work/d"), (5, null)], r.Records.Select(x => (x.Amount, x.Directory)));
    }

    [Fact]
    public void 缺少時間的行只略過該行()
    {
        _dir.Write("c/s.jsonl", """{"type":"assistant","message":{"id":"x","usage":{"output_tokens":10}}}""" + "\n" + Claude("m1", 5));
        var r = Scanner().Scan(Since);
        Assert.Equal((5, 1), (Sum(r), r.SkippedLines));
    }

    [Fact]
    public void 檔案改名不重複計算_刪除後不再計入()
    {
        var f = _dir.Write("x/r1.jsonl", File.ReadAllText(Directory.EnumerateFiles(Path.Combine(Fixtures, "codex"), "*.jsonl", SearchOption.AllDirectories).Single()));
        var s = new CodexUsageScanner(_dir["x"]);
        Assert.Equal(250, Sum(s.Scan(Since)));
        File.Move(f, _dir["x/r2.jsonl"]);
        Assert.Equal(250, Sum(s.Scan(Since)));
        File.Delete(_dir["x/r2.jsonl"]);
        Assert.Equal(0, Sum(s.Scan(Since)));
    }

    [Fact]
    public void 同一訊息後來的值取代先前的值()
    {
        var f = _dir.Write("c/s.jsonl", Claude("m1", 10));
        var s = Scanner();
        Assert.Equal(10, Sum(s.Scan(Since)));
        File.AppendAllText(f, Claude("m1", 25));
        Assert.Equal(25, Sum(s.Scan(Since)));
    }

    [Fact]
    public void 寫到一半的行下次才計且只計一次()
    {
        var line = Claude("m2", 7);
        var f = _dir.Write("c/s.jsonl", Claude("m1", 10) + line[..40]);
        var s = Scanner();
        var first = s.Scan(Since);
        Assert.Equal((10, 0), (Sum(first), first.SkippedLines));
        File.AppendAllText(f, line[40..]);
        Assert.Equal(17, Sum(s.Scan(Since)));
        Assert.Equal(17, Sum(s.Scan(Since)));
    }

    [Fact]
    public void 第二次只讀新增內容()
    {
        var f = _dir.Write("c/s.jsonl", string.Concat(Enumerable.Range(0, 200).Select(i => Claude($"m{i}", 1))));
        var s = Scanner();
        s.Scan(Since);
        var before = s.BytesRead;
        Assert.Equal(new FileInfo(f).Length, before);
        s.Scan(Since);
        Assert.Equal(before, s.BytesRead);
        var extra = Claude("new", 1);
        File.AppendAllText(f, extra);
        Assert.Equal(201, Sum(s.Scan(Since)));
        Assert.InRange(s.BytesRead - before, extra.Length, extra.Length + 256);
    }

    [Theory]
    [InlineData("變短")]
    [InlineData("同長度但內容不同")]
    public void 檔案被換掉時整檔重讀(string how)
    {
        var f = _dir.Write("c/s.jsonl", Claude("m1", 10) + Claude("m2", 20));
        var s = Scanner();
        Assert.Equal(30, Sum(s.Scan(Since)));
        File.WriteAllText(f, how == "變短" ? Claude("m3", 40) : Claude("n1", 11) + Claude("n2", 22));
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(5));
        Assert.Equal(how == "變短" ? 40 : 33, Sum(s.Scan(Since)));
    }

    [Fact]
    public void 超過讀取緩衝區的長行也能解析()
    {
        var big = Claude("m1", 9).Replace("\"cwd\"", $"\"pad\":\"{new string('x', 3_000_000)}\",\"cwd\"");
        _dir.Write("c/s.jsonl", big + Claude("m2", 1));
        Assert.Equal(10, Sum(Scanner().Scan(Since)));
    }

    [Fact]
    public void 正在被寫入的檔案也能讀()
    {
        var f = _dir.Write("c/s.jsonl", Claude("m1", 10));
        using var writer = new FileStream(f, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        Assert.Equal(10, Sum(Scanner().Scan(Since)));
    }

    [Fact]
    public void 區間往前移時舊記錄會退出()
    {
        _dir.Write("c/s.jsonl", Claude("m1", 10) + Claude("m2", 5, at: "2026-12-21T00:00:00Z"));
        var s = Scanner();
        Assert.Equal(15, Sum(s.Scan(Since)));
        Assert.Equal(5, Sum(s.Scan(Since.AddDays(5.5))));
    }

    [Fact]
    public void 找不到記錄時說明原因()
    {
        IUsageScanner[] all = [new ClaudeUsageScanner(_dir["x"]), new CodexUsageScanner(_dir["x"]), new AntigravityUsageScanner(_dir["x.db"])];
        Assert.All(all, s => Assert.Equal("找不到使用記錄", s.Scan(Since).Error));
    }
}
