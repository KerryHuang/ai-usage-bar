using System.Text.Json;

namespace AiUsageBar.Core;

/// <summary>一個小 JSON 檔。讀不到或損毀當作沒有；寫不進去也不影響程式執行。</summary>
public sealed class JsonStore<T>(string path) where T : class
{
    public T? Load()
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllBytes(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { return null; }
    }

    public void Save(T value)
    {
        var temp = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(value));
            File.Move(temp, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
