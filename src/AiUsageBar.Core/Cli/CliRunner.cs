using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace AiUsageBar.Core.Cli;

public sealed record CliResult(int ExitCode, string StdOut);

public interface ICliRunner
{
    Task<CliResult> RunAsync(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct);

    /// <summary>逐行送出 input，讀到符合 isAnswer 的行就回傳並結束子程序。</summary>
    Task<string> ExchangeAsync(string path, IReadOnlyList<string> args, IReadOnlyList<string> input, Func<string, bool> isAnswer, TimeSpan timeout, CancellationToken ct);

    /// <summary>以 Content-Length 標頭格式送出一則 id 為 1 的 JSON-RPC 要求，回傳它的回應並結束子程序。</summary>
    Task<string> RequestAsync(string path, IReadOnlyList<string> args, string message, TimeSpan timeout, CancellationToken ct);
}

/// <summary>在背景執行 CLI：不開視窗，離開時一定結束整個程序樹。</summary>
public sealed class CliRunner : ICliRunner
{
    static readonly UTF8Encoding Utf8 = new(false);
    static readonly TimeSpan Grace = TimeSpan.FromSeconds(2);
    const int MaxHeader = 1024, MaxBody = 1 << 20;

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
                if (isAnswer(line))
                {
                    await LetFinishAsync(p, token);
                    return line;
                }
            throw new FormatException("CLI 沒有回答就結束");
        });

    public Task<string> RequestAsync(string path, IReadOnlyList<string> args, string message, TimeSpan timeout, CancellationToken ct) =>
        WithProcess(path, args, timeout, ct, async (p, token) =>
        {
            try
            {
                await p.StandardInput.WriteAsync($"Content-Length: {Utf8.GetByteCount(message)}\r\n\r\n{message}".AsMemory(), token);
                await p.StandardInput.FlushAsync(token);
            }
            catch (IOException) { } // 對方已結束：讓下面的讀取回報沒有答案
            while (true)
            {
                var body = await ReadMessageAsync(p.StandardOutput.BaseStream, token);
                if (!IsResponse(body)) continue;
                await LetFinishAsync(p, token);
                return body;
            }
        });

    // 長度以位元組計，所以直接讀底層串流，不經過會先解碼的 StreamReader
    static async Task<string> ReadMessageAsync(Stream output, CancellationToken ct)
    {
        const string name = "Content-Length:";
        var header = new StringBuilder();
        var one = new byte[1];
        while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            if (header.Length > MaxHeader || await output.ReadAsync(one, ct) == 0) throw new FormatException("CLI 沒有回答就結束");
            header.Append((char)one[0]);
        }
        var line = header.ToString().Split("\r\n").FirstOrDefault(l => l.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        if (!int.TryParse(line?[name.Length..], out var length) || length is <= 0 or > MaxBody) throw new FormatException("訊息長度不符");
        var body = new byte[length];
        try { await output.ReadExactlyAsync(body, ct); }
        catch (EndOfStreamException) { throw new FormatException("訊息不完整"); }
        return Utf8.GetString(body);
    }

    static bool IsResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement is { ValueKind: JsonValueKind.Object } o && !o.TryGetProperty("method", out _)
                && o.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.GetInt64() == 1;
        }
        catch (JsonException e) { throw new FormatException("訊息不是 JSON", e); }
    }

    // 關閉輸入讓 CLI 自行收尾；直接強制結束 codex，它啟動的 git 會對整個程序群組（含本程式）送 SIGHUP
    static async Task LetFinishAsync(Process p, CancellationToken ct)
    {
        using var grace = CancellationTokenSource.CreateLinkedTokenSource(ct);
        grace.CancelAfter(Grace);
        try
        {
            p.StandardInput.Close();
            await p.StandardOutput.ReadToEndAsync(grace.Token); // 不讀完，對方可能卡在寫入
            await p.WaitForExitAsync(grace.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException) { } // 已有答案，沒收尾完就強制結束
    }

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
        // agy 會在背景留下更新程序，結束程序樹時會把它砍在半路，可能留下損壞的 agy.exe；其他 CLI 不認得這個變數
        info.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";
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
