namespace AiUsageBar.Tests;

/// <summary>測試專用暫存目錄，結束時刪除。</summary>
public sealed class TempDir : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("aiusagebar-").FullName;
    public string this[string relative] => Path.GetFullPath(Path.Combine(Root, relative));

    public string Write(string relative, string content)
    {
        var path = this[relative];
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose()
    {
        foreach (var f in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(Root, true);
    }
}
