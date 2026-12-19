using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BatLedBlinky.Core;

/// <summary>What a check for a new version found.</summary>
public sealed class UpdateResult
{
    /// <summary>False when GitHub couldn't be reached or gave an answer we couldn't use. See Problem.</summary>
    public bool Checked { get; init; }
    /// <summary>Empty when GitHub has no published releases yet.</summary>
    public string LatestVersion { get; init; } = "";
    public string Url { get; init; } = "";
    public bool IsNewer { get; init; }
    /// <summary>Plain-words reason when Checked is false.</summary>
    public string Problem { get; init; } = "";
}

/// <summary>Asks GitHub for the project's releases and compares the newest with this version. Never throws.</summary>
public static class UpdateChecker
{
    // The list of releases, not ".../releases/latest": "latest" skips releases marked pre-release,
    // and a beta is often published that way.
    public static string ApiUrl =>
        AppInfo.RepositoryUrl.Replace("https://github.com/", "https://api.github.com/repos/") + "/releases?per_page=20";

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

    static string SafeUrl(string? url) =>
        // The link gets opened in the browser, so only trust GitHub addresses.
        url != null && url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)
            ? url
            : AppInfo.RepositoryUrl + "/releases";

    /// <summary>
    /// Works out the result from GitHub's JSON: a list of releases (or a single release).
    /// Drafts are skipped and pre-releases count. The highest version wins.
    /// </summary>
    public static UpdateResult ParseReleases(string json, string currentVersion)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string? bestTag = null, bestUrl = null;
            Version? best = null;

            void Consider(JsonElement rel)
            {
                if (rel.ValueKind != JsonValueKind.Object) return;
                if (rel.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return;
                var tag = rel.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                if (!TryParseVersion(tag, out var v)) return;
                if (best == null || v > best)
                {
                    best = v; bestTag = tag;
                    bestUrl = rel.TryGetProperty("html_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
                }
            }

            if (root.ValueKind == JsonValueKind.Array)
                foreach (var rel in root.EnumerateArray()) Consider(rel);
            else if (root.ValueKind == JsonValueKind.Object)
                Consider(root);
            else
                return new UpdateResult { Problem = "GitHub's answer wasn't what I expected." };

            if (best == null)
            {
                // A readable answer with no usable release in it: nothing published yet.
                return new UpdateResult { Checked = true };
            }

            return new UpdateResult
            {
                Checked = true,
                LatestVersion = $"{best.Major}.{best.Minor}.{best.Build}",
                Url = SafeUrl(bestUrl),
                IsNewer = IsNewer(bestTag, currentVersion),
            };
        }
        catch { return new UpdateResult { Problem = "GitHub's answer wasn't what I expected." }; }
    }

    public static async Task<UpdateResult> CheckAsync(string currentVersion, HttpMessageHandler? handler = null,
        CancellationToken cancel = default)
    {
        try
        {
            using var client = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.Name + "/" + currentVersion);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var response = await client.GetAsync(ApiUrl, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                var why = code == 404 ? "GitHub says it can't find the project's releases (404)."
                        : code == 403 || code == 429 ? $"GitHub is limiting requests right now ({code}). Try again later."
                        : $"GitHub replied with an error ({code}).";
                return new UpdateResult { Problem = why };
            }
            var json = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            return ParseReleases(json, currentVersion);
        }
        catch (TaskCanceledException) { return new UpdateResult { Problem = "GitHub took too long to answer." }; }
        catch (Exception ex)
        {
            var msg = ex.InnerException?.Message ?? ex.Message;
            return new UpdateResult { Problem = "Couldn't reach GitHub: " + msg };
        }
    }
}
