namespace AiUsageBar.Core.Projects;

/// <summary>工作目錄 → 所屬 repo 根目錄；worktree 歸到母 repo。直接讀 .git，不呼叫 git。</summary>
public sealed class ProjectResolver(IReadOnlyDictionary<string, string>? known = null)
{
    readonly Dictionary<string, string> _known = new(known ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> _resolved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>曾在目錄還存在時確認過的對應，供 worktree 刪除後使用。</summary>
    public IReadOnlyDictionary<string, string> Known => _known;

    public string? Resolve(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return null;
        var dir = Path.TrimEndingDirectorySeparator(directory);
        if (_resolved.TryGetValue(dir, out var hit)) return hit;
        return _resolved[dir] = Directory.Exists(dir) ? ResolveExisting(dir) : ResolveMissing(dir);
    }

    string ResolveExisting(string dir)
    {
        if (FindRepo(dir) is not { } repo) return dir;
        return _known[dir] = repo;
    }

    string ResolveMissing(string dir)
    {
        if (_known.TryGetValue(dir, out var saved)) return saved;

        var missing = dir; // 最上層的不存在目錄
        while (Path.GetDirectoryName(missing) is { Length: > 0 } up && !Directory.Exists(up)) missing = up;
        if (Path.GetDirectoryName(missing) is not { Length: > 0 } parent) return dir;
        if (FindRepo(parent) is { } container) return container;

        // worktree 慣例是同層的「<repo>-<名稱>」
        var name = Path.GetFileName(missing);
        try
        {
            return Directory.EnumerateDirectories(parent)
                .Where(d => name.StartsWith(Path.GetFileName(d) + "-", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(d, ".git")))
                .MaxBy(d => d.Length) ?? dir;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return dir; }
    }

    static string? FindRepo(string dir)
    {
        for (string? d = dir; d is { Length: > 0 }; d = Path.GetDirectoryName(d))
        {
            var git = Path.Combine(d, ".git");
            if (Directory.Exists(git)) return d;
            if (File.Exists(git)) return MainRepo(d, git);
        }
        return null;
    }

    // .git 是檔案：worktree 指向 <母 repo>/.git/worktrees/<名稱>；submodule 指向 .git/modules，算自己
    static string MainRepo(string dir, string gitFile)
    {
        try
        {
            const string prefix = "gitdir:";
            var line = File.ReadLines(gitFile).FirstOrDefault();
            if (line?.StartsWith(prefix, StringComparison.Ordinal) != true) return dir;
            var worktrees = Path.GetDirectoryName(Path.GetFullPath(line[prefix.Length..].Trim(), dir));
            if (Path.GetFileName(worktrees) != "worktrees" || Path.GetDirectoryName(worktrees) is not { } common) return dir;
            return Path.GetFileName(common) == ".git" ? Path.GetDirectoryName(common)! : common;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return dir; }
    }
}
