using System.Text.Json;
using System.Text.RegularExpressions;

namespace AiUsageBar.Core.Update;

public sealed record ReleaseAsset(Version Version, string Name, Uri Url, string Sha256);

/// <summary>從 GitHub 的「最新發布」選出這個平台的安裝檔；有任何不確定都當作沒有更新。</summary>
public static partial class ReleaseFeed
{
    public static readonly Uri Latest = new("https://api.github.com/repos/KerryHuang/ai-usage-bar/releases/latest");
    const string Downloads = "https://github.com/KerryHuang/ai-usage-bar/releases/download/";

    public static ReleaseAsset? Parse(string json, Version current, string suffix)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean()) return null;
            if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version)) return null;
            version = ThreeParts(version);
            if (version <= ThreeParts(current)) return null;
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                if (!name.EndsWith(suffix, StringComparison.Ordinal)) continue;
                var url = asset.GetProperty("browser_download_url").GetString() ?? "";
                var digest = Digest().Match(asset.GetProperty("digest").GetString() ?? "");
                return FileName().IsMatch(name) && digest.Success && url.StartsWith(Downloads, StringComparison.Ordinal)
                    ? new(version, name, new(url), digest.Groups[1].Value.ToLowerInvariant()) : null;
            }
            return null; // 剛發布、檔案還沒上傳完
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or UriFormatException) { return null; }
    }

    static Version ThreeParts(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    [GeneratedRegex(@"^sha256:([0-9a-fA-F]{64})\z")]
    private static partial Regex Digest();

    // 會當成本機檔名使用，不接受路徑
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.\-]*\z")]
    private static partial Regex FileName();
}
