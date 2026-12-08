using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace PzMapWizard.Core.Wizard;

/// <summary>A newer release than the one running.</summary>
public sealed record UpdateInfo(Version Latest, string Url);

/// <summary>
/// Asks GitHub for the newest numbered release of the wizard. Sends nothing about
/// the user or their maps: it is one anonymous request for public release details.
/// Any failure (offline, GitHub down, rate limit) just means "no update to show".
/// </summary>
public static class UpdateCheck
{
    public const string Repository = "abwatjohnson/pz-map-wizard";
    public const string ReleasesPage = $"https://github.com/{Repository}/releases/latest";
    private const string LatestReleaseApi = $"https://api.github.com/repos/{Repository}/releases/latest";

    /// <summary>The running wizard's version, as major.minor.patch.</summary>
    public static Version CurrentVersion
    {
        get
        {
            var v = typeof(UpdateCheck).Assembly.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
    }

    public static string CurrentVersionText => CurrentVersion.ToString(3);

    public static async Task<UpdateInfo?> FindNewerAsync(CancellationToken cancel = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PzMapWizard", CurrentVersionText));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            var json = await http.GetStringAsync(LatestReleaseApi, cancel);
            return Newer(CurrentVersion, json);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a GitHub "latest release" answer and returns it if it is newer than
    /// <paramref name="current"/>. Drafts, pre-releases (such as the rolling
    /// development build) and tags that aren't a version number are ignored.
    /// </summary>
    public static UpdateInfo? Newer(Version current, string releaseJson)
    {
        using var doc = JsonDocument.Parse(releaseJson);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (IsTrue(root, "draft") || IsTrue(root, "prerelease")) return null;
        if (!root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String) return null;
        var latest = ParseTag(tag.GetString()!);
        if (latest is null || latest <= Normalise(current)) return null;
        var url = root.TryGetProperty("html_url", out var html) && html.ValueKind == JsonValueKind.String
            && html.GetString()!.StartsWith($"https://github.com/{Repository}/", StringComparison.Ordinal)
            ? html.GetString()!
            : ReleasesPage;
        return new UpdateInfo(latest, url);
    }

    /// <summary>"v1.2.3" or "1.2" to a version; null for anything else (like "latest").</summary>
    public static Version? ParseTag(string tag)
    {
        var text = tag.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
        if (!Version.TryParse(text, out var v) || text.Contains('-')) return null;
        return Normalise(v);
    }

    private static Version Normalise(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    private static bool IsTrue(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
