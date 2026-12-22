using System.Diagnostics;
using System.Text;

namespace AiUsageBar.Core.Cli;

public sealed record CliResult(int ExitCode, string StdOut);

public interface ICliRunner
{
    Task<CliResult> RunAsync(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct);

    /// <summary>逐行送出 input，讀到符合 isAnswer 的行就回傳並結束子程序。</summary>
    Task<string> ExchangeAsync(string path, IReadOnlyList<string> args, IReadOnlyList<string> input, Func<string, bool> isAnswer, TimeSpan timeout, CancellationToken ct);
}

/// <summary>在背景執行 CLI：不開視窗，離開時一定結束整個程序樹。</summary>
public sealed class CliRunner : ICliRunner
{
    static readonly UTF8Encoding Utf8 = new(false);

    public Task<CliResult> RunAsync(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct) =>
        WithProcess(path, args, timeout, ct, async (p, token) =>
        {
            p.StandardInput.Close();
            var output = await p.StandardOutput.ReadToEndAsync(token);
            await p.WaitForExitAsync(token);
            return new CliResult(p.ExitCode, output);
        });

    public Task<string> ExchangeAsync(string path, IReadOnlyList<string> args, IReadOnlyList<string> input, Func<string, bool> isAnswer, TimeSpan timeout, CancellationToken ct) =>
        WithProcess(path, args, timeout, ct, async (p, token) =>
        {
            try
            {
                foreach (var line in input) await p.StandardInput.WriteAsync($"{line}\n".AsMemory(), token);
                await p.StandardInput.FlushAsync(token);
            }
            catch (IOException) { } // 對方已結束：讓下面的讀取回報沒有答案
            while (await p.StandardOutput.ReadLineAsync(token) is { } line)
                if (isAnswer(line)) return line;
            throw new FormatException("CLI 沒有回答就結束");
        });

    static async Task<T> WithProcess<T>(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct, Func<Process, CancellationToken, Task<T>> body)
    {
        ct.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        using var p = new Process { StartInfo = StartInfo(path, args) };
        p.ErrorDataReceived += static (_, _) => { }; // 只為了排空管線，內容不保留
        p.Start();
        try
        {
            p.BeginErrorReadLine();
            return await body(p, limit.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException();
        }
        finally
        {
            try { p.Kill(entireProcessTree: true); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
        }
    }

    static ProcessStartInfo StartInfo(string path, IReadOnlyList<string> args)
    {
        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = Utf8, StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (Path.GetExtension(path).ToLowerInvariant() is ".cmd" or ".bat")
        {
            // cmd /s 會去掉最外層引號；參數都是程式內固定的字串，不含使用者輸入
            info.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            info.Arguments = $"/d /s /c \"\"{path}\"{string.Concat(args.Select(a => $" \"{a}\""))}\"";
        }
        else
        {
            foreach (var a in args) info.ArgumentList.Add(a);
        }
        return info;
    }
}
