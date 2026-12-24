using System.Security.Cryptography;

namespace AiUsageBar.Core.Update;

/// <summary>檢查並下載新版。失敗一律當作這次沒有更新，不影響小條。</summary>
public sealed class Updater(HttpClient http, string directory, Version current, string suffix, TimeProvider time)
{
    static readonly TimeSpan RetryAfter = TimeSpan.FromHours(24);
    static readonly TimeSpan Limit = TimeSpan.FromMinutes(15);

    sealed record Attempt(string Version, DateTimeOffset At);

    readonly JsonStore<Attempt> _attempt = new(Path.Combine(directory, "attempt.json"));
    Version? _downloaded;

    /// <summary>回傳雜湊相符的安裝檔路徑；沒有更新、最近試過或失敗時為 null。</summary>
    public async Task<string?> DownloadAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        Clean(); // 啟動時安裝程式可能還沒結束，刪不掉上次的安裝檔
        try
        {
            using var feed = await SendAsync(ReleaseFeed.Latest, limit.Token);
            if (ReleaseFeed.Parse(await feed.Content.ReadAsStringAsync(limit.Token), current, suffix) is not { } asset) return null;
            // 裝完還是舊版代表裝不上；不擋的話會每次檢查都重開小條
            if (_attempt.Load() is { } last && last.Version == asset.Version.ToString() && (time.GetUtcNow() - last.At).Duration() < RetryAfter) return null;

            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, asset.Name);
            var part = path + ".part";
            await using (var file = File.Create(part))
            {
                using var response = await SendAsync(asset.Url, limit.Token);
                await response.Content.CopyToAsync(file, limit.Token);
            }
            string hash;
            await using (var file = File.OpenRead(part)) hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, limit.Token));
            if (hash != asset.Sha256)
            {
                Clean();
                return null;
            }
            File.Move(part, path);
            _downloaded = asset.Version;
            return path;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            Clean();
            return null;
        }
    }

    /// <summary>安裝前記下這次嘗試；記不住就不能安裝，否則裝不上時會一再重開。hidden：重開後不要顯示小條。</summary>
    public bool MarkAttempt(bool hidden = false)
    {
        if (_downloaded is not { } version) return false;
        var attempt = new Attempt(version.ToString(), time.GetUtcNow());
        _attempt.Save(attempt);
        if (_attempt.Load() != attempt) return false;
        try
        {
            if (hidden) File.WriteAllText(HiddenMark, attempt.Version);
            else File.Delete(HiddenMark);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return true;
    }

    /// <summary>這次是更新成功後重開，而且更新前小條是隱藏的。只回報一次。</summary>
    public bool TakeHidden()
    {
        try
        {
            if (!File.Exists(HiddenMark)) return false;
            var version = File.ReadAllText(HiddenMark);
            File.Delete(HiddenMark);
            return version == current.ToString(3); // 沒更新成功時照常顯示
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    string HiddenMark => Path.Combine(directory, "hidden");

    /// <summary>刪除下載檔，保留嘗試記錄。</summary>
    public void Clean()
    {
        try
        {
            if (!Directory.Exists(directory)) return;
            foreach (var file in Directory.EnumerateFiles(directory, "AiUsageBar-*")) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    async Task<HttpResponseMessage> SendAsync(Uri url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("ai-usage-bar");
        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        try { return response.EnsureSuccessStatusCode(); }
        catch
        {
            response.Dispose();
            throw;
        }
    }
}
