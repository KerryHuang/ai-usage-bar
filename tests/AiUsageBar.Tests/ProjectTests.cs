using AiUsageBar.Core;
using AiUsageBar.Core.Projects;
using AiUsageBar.Core.Quota;

namespace AiUsageBar.Tests;

public sealed class ProjectTests : IDisposable
{
    static readonly DateTimeOffset Now = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
    readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    string Dir(string relative) => Directory.CreateDirectory(_dir[relative]).FullName;
    string Repo(string relative) { Dir(relative + "/.git"); return _dir[relative]; }

    // 比照 git worktree add：.git 是指向母 repo 的檔案
    string Worktree(string relative, string main)
    {
        Dir($"{main}/.git/worktrees/w");
        _dir.Write(relative + "/.git", $"gitdir: {_dir[main].Replace('\\', '/')}/.git/worktrees/w\n");
        return _dir[relative];
    }

    [Fact]
    public void 子目錄歸到_repo_根目錄()
    {
        var repo = Repo("app");
        Assert.Equal(repo, new ProjectResolver().Resolve(Dir("app/src/deep")));
    }

    [Fact]
    public void Worktree_歸到母_repo()
    {
        var repo = Repo("app");
        Worktree("elsewhere", "app");
        Assert.Equal(repo, new ProjectResolver().Resolve(Dir("elsewhere/src")));
    }

    [Fact]
    public void 相對路徑的_worktree_也歸到母_repo()
    {
        var repo = Repo("app");
        _dir.Write("wt/.git", "gitdir: ../app/.git/worktrees/w\n");
        Assert.Equal(repo, new ProjectResolver().Resolve(_dir["wt"]));
    }

    [Fact]
    public void Submodule_算自己()
    {
        Repo("app");
        _dir.Write("app/lib/.git", "gitdir: ../.git/modules/lib\n");
        Assert.Equal(_dir["app/lib"], new ProjectResolver().Resolve(_dir["app/lib"]));
    }

    [Fact]
    public void 已刪除的_worktree_用存檔的對應()
    {
        var repo = Repo("app");
        var wt = Worktree("other-name", "app");
        var first = new ProjectResolver();
        first.Resolve(wt);
        Directory.Delete(wt, true);
        Assert.Equal(repo, new ProjectResolver(first.Known).Resolve(wt));
    }

    [Fact]
    public void 沒有對應時依同層名稱推斷且取最長()
    {
        Repo("plugharbor");
        var longest = Repo("plugharbor-tickets");
        Dir("plugharbor-tickets-b"); // 不是 repo，不列入
        Assert.Equal(longest, new ProjectResolver().Resolve(_dir["plugharbor-tickets-boards"]));
        Assert.Equal(longest, new ProjectResolver().Resolve(_dir["plugharbor-tickets-boards/src"]));
        Assert.Equal(_dir["plugharborx"], new ProjectResolver().Resolve(_dir["plugharborx"]));
    }

    [Fact]
    public void 仍存在的_repo_不會因名稱被併走()
    {
        Repo("app");
        var other = Repo("app-other");
        Assert.Equal(other, new ProjectResolver().Resolve(other));
    }

    [Fact]
    public void 不是_repo_就用該目錄且未知為_null()
    {
        Assert.Equal(Dir("plain"), new ProjectResolver().Resolve(_dir["plain"]));
        Assert.Null(new ProjectResolver().Resolve(null));
        Assert.Null(new ProjectResolver().Resolve(""));
    }

    IReadOnlyList<ProjectShare> Shares(params (string? Directory, long Amount, double HoursAgo)[] records)
    {
        var scanner = new StubScanner([.. records.Select(r => new UsageRecord(Provider.Codex, Now.AddHours(-r.HoursAgo), r.Amount, r.Directory))]);
        return Assert.Single(new ProjectUsageService([scanner], new(_dir["map.json"])).Refresh(Now)).Projects;
    }

    [Fact]
    public void 路徑大小寫不同視為同一專案()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "只適用 Windows");
        var d = Dir("App");
        Assert.Equal([new("App", 100)], Shares((d, 1, 0), (d.ToLowerInvariant(), 1, 0)));
    }

    [Fact]
    public void 同名不同路徑時加上一層目錄名() => Assert.Equal(
        [new("company/app", 75), new("personal/app", 25)],
        Shares((Dir("company/app"), 3, 0), (Dir("personal/app"), 1, 0)));

    [Fact]
    public void 前八名之外合併為其他()
    {
        var shares = Shares([.. Enumerable.Range(1, 10).Select(i => ((string?)Dir($"p{i}"), (long)i, 0d))]);
        Assert.Equal(["p10", "p9", "p8", "p7", "p6", "p5", "p4", "p3", "其他"], shares.Select(s => s.Name));
        Assert.Equal(100, shares.Sum(s => s.Percent), 6);
    }

    [Fact]
    public void 沒有用量時為空清單() => Assert.Empty(Shares((Dir("a"), 0, 0)));

    [Fact]
    public void 只算七天內且沒有目錄歸未知() =>
        Assert.Equal([new("未知", 100)], Shares((null, 5, 167.9), (Dir("a"), 50, 168.1)));

    [Fact]
    public void 整家失敗時帶出原因()
    {
        var r = Assert.Single(new ProjectUsageService([new StubScanner([], "找不到使用記錄")], new(_dir["map.json"])).Refresh(Now));
        Assert.Equal((0, "找不到使用記錄"), (r.Projects.Count, r.Error));
    }

    [Fact]
    public void 一家掃描出錯不影響其他家()
    {
        var r = new ProjectUsageService([new BrokenScanner(), new StubScanner([])], new(_dir["map.json"])).Refresh(Now);
        Assert.Equal(["統計失敗", null], r.Select(x => x.Error));
    }

    sealed class BrokenScanner : IUsageScanner
    {
        public Provider Provider => Provider.Codex;
        public ScanResult Scan(DateTimeOffset since) => throw new InvalidOperationException();
    }

    [Fact]
    public void 存檔可還原且損毀當作沒有()
    {
        var store = new JsonStore<Dictionary<string, string>>(_dir["sub/x.json"]);
        Assert.Null(store.Load());
        store.Save(new() { ["a"] = "中文" });
        Assert.Equal("中文", store.Load()!["a"]);
        Assert.Single(Directory.GetFiles(_dir["sub"]));
        _dir.Write("sub/x.json", "{ 壞掉");
        Assert.Null(store.Load());
    }

    sealed class StubScanner(IReadOnlyList<UsageRecord> records, string? error = null) : IUsageScanner
    {
        public Provider Provider => Provider.Codex;
        public ScanResult Scan(DateTimeOffset since) => new([.. records.Where(r => r.At >= since)], 0, error);
    }
}
