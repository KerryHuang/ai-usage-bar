using System.Net;
using System.Security.Cryptography;
using AiUsageBar.Core;
using AiUsageBar.Core.Update;
using Microsoft.Extensions.Time.Testing;

namespace AiUsageBar.Tests;

public sealed class UpdateTests : IDisposable
{
    const string Suffix = "-win-x64-setup.exe", Name = "AiUsageBar-0.2.0-win-x64-setup.exe";
    const string Url = "https://github.com/KerryHuang/ai-usage-bar/releases/download/v0.2.0/" + Name;
    static readonly byte[] Content = [1, 2, 3, 4];
    static readonly string Hash = Convert.ToHexStringLower(SHA256.HashData(Content));
    static CancellationToken Ct => TestContext.Current.CancellationToken;

    readonly TempDir _dir = new();
    readonly FakeTimeProvider _time = new(new(2026, 12, 24, 8, 0, 0, TimeSpan.Zero));
    readonly StubHttp _http = new();

    public void Dispose() => _dir.Dispose();

    static string Release(string tag = "v0.2.0", string name = Name, string? digest = null, string url = Url, string extra = "") =>
        $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false{{extra}},"assets":[{"name":"{{name}}","digest":{{(digest is "null" ? "null" : $"\"{digest ?? "sha256:" + Hash}\"")}},"browser_download_url":"{{url}}"}]}""";

    static ReleaseAsset? Parse(string json, string current = "0.1.1") => ReleaseFeed.Parse(json, Version.Parse(current), Suffix);

    [Fact]
    public void 有新版時選出這個平台的檔案() =>
        Assert.Equal(new ReleaseAsset(new(0, 2, 0), Name, new(Url), Hash), Parse(Release()));

    [Theory]
    [InlineData("v0.2.0", "0.2.0", false)]
    [InlineData("v0.2.0", "0.2.0.0", false)]
    [InlineData("v0.2.0", "0.3.0", false)]
    [InlineData("v0.10.0", "0.9.0", true)]
    public void 只接受比目前新的版本(string tag, string current, bool newer) =>
        Assert.Equal(newer, Parse(Release(tag), current) is not null);

    [Fact]
    public void 不能確定的發布一律當作沒有更新()
    {
        Assert.Null(Parse(Release(name: "AiUsageBar-0.2.0-macos-arm64.dmg")));
        Assert.Null(Parse(Release(name: "../x" + Suffix)));
        Assert.Null(Parse(Release(digest: "null")));
        Assert.Null(Parse(Release(digest: "sha256:abc")));
        Assert.Null(Parse(Release(digest: "md5:" + Hash)));
        Assert.Null(Parse(Release(tag: "nightly")));
        Assert.Null(Parse(Release(url: "https://example.com/" + Name)));
        Assert.Null(Parse(Release().Replace("\"prerelease\":false", "\"prerelease\":true")));
        Assert.Null(Parse(Release().Replace("\"draft\":false", "\"draft\":true")));
        Assert.Null(Parse("<html>請先登入</html>"));
        Assert.Null(Parse("{}"));
        Assert.Null(Parse("[]"));
    }

    Updater Create() => new(new(_http), _dir["update"], new(0, 1, 1), Suffix, _time);
    string[] Files() => Directory.Exists(_dir["update"]) ? [.. Directory.GetFiles(_dir["update"]).Select(f => Path.GetFileName(f)!)] : [];

    [Fact]
    public async Task 雜湊相符才交出安裝檔()
    {
        var path = await Create().DownloadAsync(Ct);
        Assert.Equal(Path.Combine(_dir["update"], Name), path);
        Assert.Equal(Content, File.ReadAllBytes(path!));

        _http.File = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent([9]) };
        Assert.Null(await Create().DownloadAsync(Ct));
        Assert.Empty(Files());
    }

    [Fact]
    public async Task 查詢或下載失敗時沒有更新也不留半成品()
    {
        _http.Feed = () => new(HttpStatusCode.Forbidden);
        Assert.Null(await Create().DownloadAsync(Ct));
        _http.Feed = () => throw new HttpRequestException("斷線");
        Assert.Null(await Create().DownloadAsync(Ct));
        _http.Feed = () => throw new TaskCanceledException("逾時");
        Assert.Null(await Create().DownloadAsync(Ct));
        _http.Feed = null;
        _http.File = () => new(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) };
        Assert.Null(await Create().DownloadAsync(Ct));
        Assert.Empty(Files());
    }

    [Fact]
    public async Task 主動取消要拋出() =>
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Create().DownloadAsync(new(true)));

    [Fact]
    public async Task 同一版一天只試一次()
    {
        var updater = Create();
        Assert.NotNull(await updater.DownloadAsync(Ct));
        Assert.True(updater.MarkAttempt());

        _http.Downloads = 0;
        updater = Create(); // 安裝後重開
        updater.Clean();
        Assert.Equal(["attempt.json"], Files());
        _time.Advance(TimeSpan.FromHours(23));
        Assert.Null(await updater.DownloadAsync(Ct));
        Assert.Equal(0, _http.Downloads);
        _http.Feed = () => new(HttpStatusCode.OK) { Content = new StringContent(Release("v0.2.1")) };
        Assert.NotNull(await updater.DownloadAsync(Ct));
        _http.Feed = null;
        _time.Advance(TimeSpan.FromHours(1));
        Assert.NotNull(await updater.DownloadAsync(Ct));
    }

    [Fact]
    public async Task 記不住嘗試時不能安裝()
    {
        var updater = Create();
        Assert.NotNull(await updater.DownloadAsync(Ct));
        Directory.CreateDirectory(_dir["update/attempt.json"]); // 擋住寫入
        Assert.False(updater.MarkAttempt());
    }

    sealed class StubHttp : HttpMessageHandler
    {
        public Func<HttpResponseMessage>? Feed, File;
        public int Downloads;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Assert.Equal("ai-usage-bar", request.Headers.UserAgent.ToString());
            if (request.RequestUri!.Host == "api.github.com")
                return Task.FromResult(Feed?.Invoke() ?? new(HttpStatusCode.OK) { Content = new StringContent(Release()) });
            Downloads++;
            return Task.FromResult(File?.Invoke() ?? new(HttpStatusCode.OK) { Content = new ByteArrayContent(Content) });
        }
    }

    sealed class BrokenStream : MemoryStream
    {
        int _reads;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_reads++ > 0) throw new IOException("斷線");
            buffer.Span[0] = 1;
            return new(1);
        }
    }
}
