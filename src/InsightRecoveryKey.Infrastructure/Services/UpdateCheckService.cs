using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace InsightRecoveryKey.Infrastructure.Services;

public sealed record UpdateCheckResult(
    bool Success,
    bool IsUpdateAvailable,
    string CurrentVersion,
    string? LatestVersion,
    string DownloadUrl,
    string MessageAr,
    string MessageEn);

public sealed partial class UpdateCheckService
{
    public const string CurrentVersion = "1.4.0";
    public const string OfficialProductUrl = "https://software.insight-ye.com/software/insight-recovery-key";
    public const string OfficialWebsiteRoot = "https://software.insight-ye.com/";
    private static readonly string[] GitHubReleaseApis =
    [
        "https://api.github.com/repos/InsightSoftwareHub/Insight-Recovery-Key/releases/latest",
        "https://api.github.com/repos/alarifi/Insight-Recovery-Key/releases/latest"
    ];

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("InsightRecoveryKey/1.4.0");
        return client;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        // 1. Check official INSIGHT Software Hub product page / version metadata
        try
        {
            using var resp = await Http.GetAsync(OfficialProductUrl, ct);
            if (resp.IsSuccessStatusCode)
            {
                string html = await resp.Content.ReadAsStringAsync(ct);
                var m = VersionRegex().Match(html);
                if (m.Success && Version.TryParse(m.Groups[1].Value, out var remoteVer) && Version.TryParse(CurrentVersion, out var curVer))
                {
                    if (remoteVer > curVer)
                    {
                        return new UpdateCheckResult(
                            true, true, CurrentVersion, remoteVer.ToString(), OfficialProductUrl,
                            $"يتوفر إصدار أحدث ({remoteVer}) على موقع INSIGHT Software.",
                            $"A newer version ({remoteVer}) is available at INSIGHT Software.");
                    }
                    return new UpdateCheckResult(
                        true, false, CurrentVersion, remoteVer.ToString(), OfficialProductUrl,
                        $"أنت تستخدم أحدث إصدار ({CurrentVersion}).",
                        $"You are running the latest version ({CurrentVersion}).");
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { /* Fallback to GitHub Releases API */ }

        // 2. Check GitHub Releases (InsightSoftwareHub / alarifi)
        foreach (string apiUrl in GitHubReleaseApis)
        {
            try
            {
                using var resp = await Http.GetAsync(apiUrl, ct);
                if (!resp.IsSuccessStatusCode) continue;

                string json = await resp.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(json);
                string? tag = doc.RootElement.TryGetProperty("tag_name", out var tProp) ? tProp.GetString() : null;
                string? htmlUrl = doc.RootElement.TryGetProperty("html_url", out var uProp) ? uProp.GetString() : null;
                string cleanTag = tag?.TrimStart('v', 'V').Split('-')[0] ?? string.Empty;

                if (Version.TryParse(cleanTag, out var ghVer) && Version.TryParse(CurrentVersion, out var curVer))
                {
                    string dl = string.IsNullOrWhiteSpace(htmlUrl) ? OfficialProductUrl : htmlUrl;
                    if (ghVer > curVer)
                    {
                        return new UpdateCheckResult(
                            true, true, CurrentVersion, ghVer.ToString(), dl,
                            $"يتوفر إصدار أحدث ({ghVer}) على GitHub.",
                            $"A newer version ({ghVer}) is available on GitHub.");
                    }
                    return new UpdateCheckResult(
                        true, false, CurrentVersion, ghVer.ToString(), dl,
                        $"أنت تستخدم أحدث إصدار ({CurrentVersion}).",
                        $"You are running the latest version ({CurrentVersion}).");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        return new UpdateCheckResult(
            false, false, CurrentVersion, null, OfficialProductUrl,
            $"تعذر التحقق التلقائي حاليًا؛ يمكنك زيارة صفحة المنتج الرسمية: {OfficialProductUrl}",
            $"Could not verify updates automatically right now; visit: {OfficialProductUrl}");
    }

    [GeneratedRegex(@"(?:v|version[\s:""'=]+)([0-9]+\.[0-9]+\.[0-9]+)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRegex();
}
