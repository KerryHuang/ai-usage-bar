using System.Diagnostics;

namespace AiUsageBar.Core.Cli;

public interface ICliLocator
{
    Task<string?> FindAsync(string name, CancellationToken ct);
}

/// <summary>依序找：設定檔指定的路徑、PATH、常見安裝位置。</summary>
public sealed class CliLocator(IReadOnlyDictionary<string, string> configured, Func<string?> pathEnv, IReadOnlyList<string> commonDirs) : ICliLocator
{
    static readonly string[] Extensions = OperatingSystem.IsWindows() ? [".exe", ".cmd", ".bat"] : [""];
    static Task? _loginPath;

    public static CliLocator CreateDefault(IReadOnlyDictionary<string, string> configured, string home)
    {
        string[] dirs = OperatingSystem.IsWindows()
            ? [Path.Combine(home, ".local", "bin"), Path.Combine(home, "AppData", "Local", "agy", "bin"), Path.Combine(home, "AppData", "Roaming", "npm")]
            : [Path.Combine(home, ".local", "bin"), "/opt/homebrew/bin", "/usr/local/bin"];
        return new(configured, () => Environment.GetEnvironmentVariable("PATH"), dirs);
    }

    public async Task<string?> FindAsync(string name, CancellationToken ct)
    {
        if (OperatingSystem.IsMacOS()) await (_loginPath ??= MergeLoginShellPathAsync(ct));
        if (configured.TryGetValue(name, out var set) && File.Exists(set)) return set;
        var dirs = (pathEnv() ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Concat(commonDirs);
        return dirs.SelectMany(d => Extensions.Select(e => Path.Combine(d.Trim('"'), name + e))).FirstOrDefault(File.Exists);
    }

    // 從 Finder 啟動時拿不到終端機的 PATH；併進本程序，讓以 node 等直譯器執行的 CLI 也找得到直譯器。
    static async Task MergeLoginShellPathAsync(CancellationToken ct)
    {
        const string mark = "__AIUSAGEBAR__";
        try
        {
            var shell = Environment.GetEnvironmentVariable("SHELL") ?? "/bin/zsh";
            var r = await new CliRunner().RunAsync(shell, ["-lic", $"printf '{mark}%s{mark}' \"$PATH\""], TimeSpan.FromSeconds(5), ct);
            if (r.StdOut.Split(mark) is not [_, var login, _]) return;
            var current = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':');
            Environment.SetEnvironmentVariable("PATH", string.Join(':', current.Union(login.Split(':')).Where(d => d.Length > 0)));
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException or IOException or System.ComponentModel.Win32Exception)
        {
            Debug.WriteLine($"讀不到登入 shell 的 PATH：{e.GetType().Name}");
        }
    }
}
