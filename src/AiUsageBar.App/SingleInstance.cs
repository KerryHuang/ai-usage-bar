using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace AiUsageBar.App;

/// <summary>以鎖檔確保只有一個執行個體；再次啟動時經 named pipe 請既有的那個現身。</summary>
public sealed class SingleInstance : IDisposable
{
    readonly FileStream _lock;
    readonly CancellationTokenSource _stop = new();

    SingleInstance(FileStream file, string pipe)
    {
        _lock = file;
        _ = ListenAsync(pipe);
    }

    public event Action? Activated;

    /// <summary>已有執行個體時回傳 null。</summary>
    public static SingleInstance? TryAcquire(string lockPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
        try { return new(new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), PipeName(lockPath)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static bool NotifyExisting(string lockPath)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName(lockPath), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(2000);
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return false; }
    }

    async Task ListenAsync(string pipe)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_stop.Token);
                Activated?.Invoke();
            }
            catch (OperationCanceledException) { return; }
            catch (IOException) { await Task.Delay(200); }
        }
    }

    // macOS 的 pipe 是 /tmp 下的 socket，路徑長度有限，所以用短雜湊
    static string PipeName(string lockPath) =>
        "aiusagebar-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(lockPath))))[..12];

    public void Dispose()
    {
        _stop.Cancel();
        _lock.Dispose();
    }
}
