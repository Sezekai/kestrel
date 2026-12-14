using System.Net.Http;
using System.Text.Json;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// Asks GitHub for Kestrel's latest release (Sezekai/kestrel). Kestrel never downloads or installs anything itself: when a
/// newer one is out, its button opens the release page so the owner can download it.
/// </summary>
public static class Updates
{
    public const string ReleasesPage = "https://github.com/Sezekai/kestrel/releases/latest";
    private const string Api = "https://api.github.com/repos/Sezekai/kestrel/releases/latest";

    public sealed record Release(Version Version, string Tag, string Page);

    public static Version Current => typeof(Updates).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(0, 0, 0);

    /// <summary>The latest release, or null when it can't be reached (no internet, GitHub busy).</summary>
    public static async Task<Release?> Latest()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Kestrel/" + Current);
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var doc = JsonDocument.Parse(await http.GetStringAsync(Api));
            string tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            string page = doc.RootElement.TryGetProperty("html_url", out var u) ? u.GetString() ?? ReleasesPage : ReleasesPage;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;
            return new Release(new Version(v.Major, v.Minor, Math.Max(0, v.Build)), tag, page);
        }
        catch (Exception e)
        {
            AppLog.Info("Couldn't check for a new version (" + e.Message + "). It checks again next time Kestrel starts.");
            return null;
        }
    }

    public static bool IsNewer(Release r) => r.Version > Current;
}
