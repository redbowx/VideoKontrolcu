using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VideoKontrolcu.Core;

/// <summary>
/// Kurulu surumu GitHub Releases'teki en son etiketle karsilastirir.
/// Tusu yutmaz, oynaticiya dokunmaz; yalnizca HTTPS GET yapar.
/// </summary>
public static class UpdateChecker
{
    public const string RepoOwner = "redbowx";
    public const string RepoName = "VideoKontrolcu";

    public static string ReleasesApiUrl { get; } =
        $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    public static string ReleasesPageUrl { get; } =
        $"https://github.com/{RepoOwner}/{RepoName}/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("VideoKontrolcu", CurrentVersionString));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static string CurrentVersionString
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v is null) return "0.0.0";
            return $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
        }
    }

    public static Version CurrentVersion => Normalize(new Version(CurrentVersionString));

    /// <summary>Otomatik denetim: en fazla gunde bir kez.</summary>
    public static bool IsDue(DateTime? lastCheckUtc)
    {
        if (lastCheckUtc is null) return true;
        return DateTime.UtcNow - lastCheckUtc.Value >= TimeSpan.FromHours(24);
    }

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await Http.GetAsync(ReleasesApiUrl, cancellationToken)
                .ConfigureAwait(false);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return UpdateCheckResult.Ok(
                    available: false,
                    latest: null,
                    pageUrl: ReleasesPageUrl,
                    setupUrl: null);
            }

            if (!response.IsSuccessStatusCode)
            {
                return UpdateCheckResult.Fail(
                    $"GitHub yanıtı {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken)
                .ConfigureAwait(false);
            var release = JsonSerializer.Deserialize<GitHubRelease>(json);
            if (release is null || string.IsNullOrWhiteSpace(release.TagName))
            {
                return UpdateCheckResult.Fail("GitHub sürüm bilgisi okunamadı.");
            }

            if (!TryParseTag(release.TagName, out var latest))
            {
                return UpdateCheckResult.Fail("Sürüm etiketi anlaşılamadı: " + release.TagName);
            }

            string? setupUrl = null;
            if (release.Assets is not null)
            {
                foreach (var asset in release.Assets)
                {
                    var name = asset.Name ?? "";
                    if (name.Contains("Kurulum", StringComparison.OrdinalIgnoreCase)
                        && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        setupUrl = asset.BrowserDownloadUrl;
                        break;
                    }
                }
            }

            bool available = latest > CurrentVersion;
            return UpdateCheckResult.Ok(
                available,
                latest.ToString(),
                string.IsNullOrWhiteSpace(release.HtmlUrl) ? ReleasesPageUrl : release.HtmlUrl,
                setupUrl);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return UpdateCheckResult.Fail(ex.Message);
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Write("Indirme sayfasi acilamadi: " + ex.Message);
        }
    }

    private static bool TryParseTag(string tag, out Version version)
    {
        var s = tag.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        if (Version.TryParse(s, out var parsed))
        {
            version = Normalize(parsed);
            return true;
        }

        version = new Version(0, 0, 0, 0);
        return false;
    }

    private static Version Normalize(Version v) => new(
        v.Major,
        v.Minor,
        Math.Max(v.Build, 0),
        Math.Max(v.Revision, 0));

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("assets")]
        public GitHubAsset[]? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }
    }
}

public sealed class UpdateCheckResult
{
    public bool Succeeded { get; init; }
    public bool UpdateAvailable { get; init; }
    public string Current { get; init; } = UpdateChecker.CurrentVersionString;
    public string? Latest { get; init; }
    public string? PageUrl { get; init; }
    public string? SetupUrl { get; init; }
    public string? Error { get; init; }

    public string OpenUrl =>
        !string.IsNullOrEmpty(SetupUrl) ? SetupUrl! :
        !string.IsNullOrEmpty(PageUrl) ? PageUrl! :
        UpdateChecker.ReleasesPageUrl;

    public static UpdateCheckResult Ok(
        bool available, string? latest, string? pageUrl, string? setupUrl) => new()
    {
        Succeeded = true,
        UpdateAvailable = available,
        Latest = latest,
        PageUrl = pageUrl,
        SetupUrl = setupUrl
    };

    public static UpdateCheckResult Fail(string error) => new()
    {
        Succeeded = false,
        Error = error
    };
}
