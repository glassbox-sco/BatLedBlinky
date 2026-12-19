using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BatLedBlinky.Core;

/// <summary>What a check for a new version found.</summary>
public sealed class UpdateResult
{
    /// <summary>False when GitHub couldn't be reached or gave an answer we couldn't read.</summary>
    public bool Checked { get; init; }
    public string LatestVersion { get; init; } = "";
    public string Url { get; init; } = "";
    public bool IsNewer { get; init; }
}

/// <summary>Asks GitHub for the latest release and compares it with this version. Never throws.</summary>
public static class UpdateChecker
{
    public static string ApiUrl =>
        AppInfo.RepositoryUrl.Replace("https://github.com/", "https://api.github.com/repos/") + "/releases/latest";

    /// <summary>Reads "v1.2.3", "1.2.3" or "1.2.3-beta" as a version. False if it isn't one.</summary>
    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.StartsWith("v", StringComparison.OrdinalIgnoreCase)) t = t.Substring(1);
        var cut = t.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) t = t.Substring(0, cut);
        if (!Version.TryParse(t, out var v) || v.Major < 0 || v.Minor < 0) return false;
        version = new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        return true;
    }

    public static bool IsNewer(string? latest, string? current) =>
        TryParseVersion(latest, out var l) && TryParseVersion(current, out var c) && l > c;

    /// <summary>Works out the result from GitHub's "latest release" JSON.</summary>
    public static UpdateResult ParseRelease(string json, string currentVersion)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            if (!TryParseVersion(tag, out var latest)) return new UpdateResult();

            var url = root.TryGetProperty("html_url", out var u) ? u.GetString() : null;
            // The link gets opened in the browser, so only trust GitHub addresses.
            if (url == null || !url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                url = AppInfo.RepositoryUrl + "/releases/latest";

            return new UpdateResult
            {
                Checked = true,
                LatestVersion = $"{latest.Major}.{latest.Minor}.{latest.Build}",
                Url = url,
                IsNewer = IsNewer(tag, currentVersion),
            };
        }
        catch { return new UpdateResult(); }
    }

    public static async Task<UpdateResult> CheckAsync(string currentVersion, HttpMessageHandler? handler = null,
        CancellationToken cancel = default)
    {
        try
        {
            using var client = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            client.Timeout = TimeSpan.FromSeconds(8);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.Name + "/" + currentVersion);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var response = await client.GetAsync(ApiUrl, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return new UpdateResult();
            var json = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            return ParseRelease(json, currentVersion);
        }
        catch { return new UpdateResult(); }
    }
}
