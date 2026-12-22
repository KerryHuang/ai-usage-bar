using System.Text.Json;
using AiUsageBar.Core.Cli;

namespace AiUsageBar.Core.Quota;

/// <summary>以 CLI 查額度的共同流程：找執行檔、查詢、把失敗轉成中文原因。</summary>
public abstract class CliQuotaSource(ICliLocator locator, string cli) : IQuotaSource
{
    protected static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public abstract Provider Provider { get; }
    protected abstract Task<IReadOnlyList<QuotaWindow>> QueryAsync(string path, CancellationToken ct);

    public async Task<QuotaResult> ReadAsync(CancellationToken ct)
    {
        try
        {
            return await locator.FindAsync(cli, ct) is { } path ? new(await QueryAsync(path, ct), null) : new([], "找不到 CLI");
        }
        catch (TimeoutException) { return new([], "查詢逾時"); }
        catch (FormatException) { return new([], "回應格式不符"); }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { return new([], "查詢失敗"); }
    }
}

static class QuotaJson
{
    /// <summary>缺欄位、型別不符或不是 JSON 一律轉成 FormatException，不補預設值。</summary>
    public static IReadOnlyList<QuotaWindow> Parse(string json, Func<JsonElement, IEnumerable<QuotaWindow>> read)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            QuotaWindow[] windows = [.. read(doc.RootElement)];
            return windows.Length > 0 ? windows : throw new FormatException("沒有任何額度");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            throw new FormatException("額度回應格式不符", e);
        }
    }

    public static double Percent(double value) =>
        value is >= 0 and <= 100 ? value : throw new FormatException("百分比超出範圍");
}
