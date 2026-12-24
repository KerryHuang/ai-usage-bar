using System.Diagnostics;
using AiUsageBar.Core.Cli;
using AiUsageBar.Core.Quota;

namespace AiUsageBar.Tests;

public class CliTests
{
    static readonly string Exe = OperatingSystem.IsWindows() ? ".exe" : "";
    static readonly string Fake = Path.Combine(AppContext.BaseDirectory, "FakeCli" + Exe);
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);
    static CancellationToken Ct => TestContext.Current.CancellationToken;
    readonly CliRunner _runner = new();

    [Fact]
    public async Task 回傳輸出與結束碼()
    {
        Assert.Equal(new CliResult(0, "a b|中文"), Trim(await _runner.RunAsync(Fake, ["echo", "a b", "中文"], Limit, Ct)));
        Assert.Equal(3, (await _runner.RunAsync(Fake, ["fail"], Limit, Ct)).ExitCode);
    }

    [Fact]
    public async Task 查額度時不讓_agy_自動更新() =>
        Assert.Equal("true", (await _runner.RunAsync(Fake, ["env", "AGY_CLI_DISABLE_AUTO_UPDATE"], Limit, Ct)).StdOut.Trim());

    [Fact]
    public async Task 大量錯誤輸出不會卡住() =>
        Assert.Equal("answer", (await _runner.RunAsync(Fake, ["noisy"], Limit, Ct)).StdOut.Trim());

    [Fact]
    public async Task 逐行對話讀到答案就回傳() =>
        Assert.Equal("answer:2", await _runner.ExchangeAsync(Fake, ["serve"], ["1", "2"], l => l.StartsWith("answer"), Limit, Ct));

    [Fact]
    public async Task 拿到答案後讓_CLI_自行收尾()
    {
        // 強制結束 codex 時，它啟動的 git 會對整個程序群組送 SIGHUP，在 macOS 會連小條一起結束
        using var dir = new TempDir();
        Assert.Equal("answer", await _runner.ExchangeAsync(Fake, ["tidy", dir["done"]], ["1"], _ => true, Limit, Ct));
        Assert.True(File.Exists(dir["done"]));
    }

    [Fact]
    public async Task 沒回答就結束要拋錯() => await Assert.ThrowsAsync<FormatException>(() =>
        _runner.ExchangeAsync(Fake, ["quit"], ["1"], _ => true, Limit, Ct));

    [Fact]
    public async Task 標頭格式的對話略過通知並回傳答案() =>
        Assert.Equal("""{"id":1,"result":"中文答案"}""", await _runner.RequestAsync(Fake, ["rpc"], """{"id":1,"method":"問"}""", Limit, Ct));

    [Fact]
    public async Task 標頭格式沒回答就結束要拋錯() => await Assert.ThrowsAsync<FormatException>(() =>
        _runner.RequestAsync(Fake, ["quit"], "{}", Limit, Ct));

    [Fact]
    public async Task 逾時會拋錯並結束所有子孫程序()
    {
        using var dir = new TempDir();
        var pids = dir["pids"];
        await Assert.ThrowsAsync<TimeoutException>(() => _runner.RunAsync(Fake, ["hang", pids], TimeSpan.FromSeconds(3), Ct));
        var ids = File.ReadAllText(pids).Split(',').Select(int.Parse).ToArray();
        for (var i = 0; i < 50 && ids.Any(Alive); i++) await Task.Delay(100, Ct);
        Assert.DoesNotContain(ids, Alive);
    }

    [Fact]
    public async Task 可執行含空白路徑的_cmd()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "只適用 Windows");
        using var dir = new TempDir();
        var cmd = dir.Write("有 空白/tool.cmd", $"@echo off\r\n\"{Fake}\" %*\r\n");
        Assert.Equal("x y|z", (await _runner.RunAsync(cmd, ["echo", "x y", "z"], Limit, Ct)).StdOut.Trim());
    }

    [Fact]
    public async Task 依序尋找設定路徑_PATH_常見位置()
    {
        using var dir = new TempDir();
        string set = dir.Write("set/mytool" + Exe, ""), path = dir.Write("path/mytool" + Exe, ""), common = dir.Write("common/mytool" + Exe, "");
        foreach (var f in new[] { set, path, common }) MakeExecutable(f);
        CliLocator Locator(string configured, string pathEnv) =>
            new(new Dictionary<string, string> { ["mytool"] = configured }, () => pathEnv, [dir["common"]]);

        Assert.Equal(set, await Locator(set, dir["path"]).FindAsync("mytool", Ct));
        Assert.Equal(path, await Locator(dir["gone"], dir["path"]).FindAsync("mytool", Ct));
        Assert.Equal(common, await Locator(dir["gone"], dir["none"]).FindAsync("mytool", Ct));
        Assert.Null(await Locator(dir["gone"], "").FindAsync("other", Ct));
    }

    [Fact]
    public async Task Windows_略過沒有副檔名的_shell_腳本()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "只適用 Windows");
        using var dir = new TempDir();
        dir.Write("bin/tool", "#!/bin/sh");
        var cmd = dir.Write("bin/tool.cmd", "");
        Assert.Equal(cmd, await new CliLocator(new Dictionary<string, string>(), () => dir["bin"], []).FindAsync("tool", Ct));
    }

    [Theory]
    [InlineData("missing", "找不到 CLI")]
    [InlineData("timeout", "查詢逾時")]
    [InlineData("format", "回應格式不符")]
    [InlineData("io", "查詢失敗")]
    [InlineData("exit", "查詢失敗")]
    public async Task 失敗轉成中文原因(string mode, string expected)
    {
        var runner = new StubRunner(mode);
        IQuotaSource[] sources = [new AntigravityQuotaSource(runner, runner, TimeProvider.System), new CodexQuotaSource(runner, runner, TimeProvider.System), new CopilotQuotaSource(runner, runner, TimeProvider.System)];
        foreach (var s in sources.Where(s => mode != "exit" || s.Provider == Provider.Antigravity))
        {
            var r = await s.ReadAsync(Ct);
            Assert.Empty(r.Windows);
            Assert.Equal(expected, r.Error);
        }
    }

    [Fact]
    public async Task 讀取時間以送出查詢時為準()
    {
        // 查詢途中電腦睡眠：醒來才收到的是睡前的數字，不能標成剛更新
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var asked = time.GetUtcNow();
        var runner = new SleepingRunner(() => time.Advance(TimeSpan.FromHours(2)));
        foreach (IQuotaSource s in new IQuotaSource[] { new AntigravityQuotaSource(runner, runner, time), new CodexQuotaSource(runner, runner, time), new CopilotQuotaSource(runner, runner, time) })
        {
            asked = time.GetUtcNow();
            var r = await s.ReadAsync(Ct);
            Assert.NotEmpty(r.Windows);
            Assert.All(r.Windows, w => Assert.Equal(asked, w.ReadAt));
        }
    }

    [Fact]
    public async Task 已取消就不啟動程序()
    {
        using var dir = new TempDir();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _runner.RunAsync(dir["不存在的程式"], [], Limit, new(true)));
    }

    sealed class SleepingRunner(Action sleep) : ICliRunner, ICliLocator
    {
        static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        public Task<string?> FindAsync(string name, CancellationToken ct) => Task.FromResult<string?>(name);
        public Task<CliResult> RunAsync(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct)
        {
            sleep();
            return Task.FromResult(new CliResult(0, Fixture("agy-usage.json")));
        }
        public Task<string> ExchangeAsync(string path, IReadOnlyList<string> args, IReadOnlyList<string> input, Func<string, bool> isAnswer, TimeSpan timeout, CancellationToken ct)
        {
            sleep();
            return Task.FromResult(Fixture("codex-rate-limits.json"));
        }
        public Task<string> RequestAsync(string path, IReadOnlyList<string> args, string message, TimeSpan timeout, CancellationToken ct)
        {
            sleep();
            return Task.FromResult(Fixture("copilot-quota.json"));
        }
    }

    sealed class StubRunner(string mode) : ICliRunner, ICliLocator
    {
        public Task<string?> FindAsync(string name, CancellationToken ct) => Task.FromResult(mode == "missing" ? null : name);
        public Task<CliResult> RunAsync(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct) =>
            mode == "exit" ? Task.FromResult(new CliResult(1, "")) : Task.FromResult(new CliResult(0, Answer()));
        public Task<string> ExchangeAsync(string path, IReadOnlyList<string> args, IReadOnlyList<string> input, Func<string, bool> isAnswer, TimeSpan timeout, CancellationToken ct) =>
            Task.FromResult(Answer());
        public Task<string> RequestAsync(string path, IReadOnlyList<string> args, string message, TimeSpan timeout, CancellationToken ct) => Task.FromResult(Answer());
        string Answer() => mode switch
        {
            "timeout" => throw new TimeoutException(),
            "io" => throw new System.ComponentModel.Win32Exception(5),
            _ => "{}",
        };
    }

    static CliResult Trim(CliResult r) => r with { StdOut = r.StdOut.Trim() };

    static bool Alive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch (ArgumentException) { return false; }
    }

    static void MakeExecutable(string f)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
