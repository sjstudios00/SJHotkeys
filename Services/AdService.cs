using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;

namespace SJHotkeys.Services;

public sealed record AdConfig(
    bool IsEnabled,
    string TopBannerImageUrl,
    string TopBannerTargetUrl,
    string BottomBannerImageUrl,
    string BottomBannerTargetUrl,
    string TopBannerText,
    string BottomBannerText);

public static class AdService
{
    private const string BaseUrl = "https://s9lab.site/crisphotkeys";
    private const string AdConfigUrl = BaseUrl + "/api/ads/config";
    private const string AnalyticsUrl = BaseUrl + "/api/analytics/ping";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };

    public static AdConfig Default { get; } = new(
        IsEnabled: true,
        TopBannerImageUrl: string.Empty,
        TopBannerTargetUrl: "https://github.com/sjstudios00/SJHotkeys",
        BottomBannerImageUrl: string.Empty,
        BottomBannerTargetUrl: "https://buymeacoffee.com/deinname",
        TopBannerText: "SJ Hotkeys Pro",
        BottomBannerText: "Free Version • Remove ads for €4.49");

    public static async Task<AdConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await Http.GetAsync(AdConfigUrl, cancellationToken);
            if (!response.IsSuccessStatusCode) return Default;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = doc.RootElement;

            return new AdConfig(
                IsEnabled: GetBool(root, "IsEnabled", Default.IsEnabled),
                TopBannerImageUrl: GetString(root, "TopBannerImageUrl") ?? Default.TopBannerImageUrl,
                TopBannerTargetUrl: GetString(root, "TopBannerTargetUrl") ?? Default.TopBannerTargetUrl,
                BottomBannerImageUrl: GetString(root, "BottomBannerImageUrl") ?? Default.BottomBannerImageUrl,
                BottomBannerTargetUrl: GetString(root, "BottomBannerTargetUrl") ?? Default.BottomBannerTargetUrl,
                TopBannerText: GetString(root, "TopBannerText") ?? Default.TopBannerText,
                BottomBannerText: GetString(root, "BottomBannerText") ?? Default.BottomBannerText);
        }
        catch
        {
            // No internet or invalid payload: use local fallback.
            return Default;
        }
    }

    public static void SendStartupPing(bool isAdFree)
    {
        _ = SendPingAsync(isAdFree, topBannerClicks: 0, bottomBannerClicks: 0);
    }

    public static void TrackBannerClick(bool isTopBanner, bool isAdFree)
    {
        _ = SendPingAsync(isAdFree, topBannerClicks: isTopBanner ? 1 : 0, bottomBannerClicks: isTopBanner ? 0 : 1);
    }

    private static async Task SendPingAsync(bool isAdFree, int topBannerClicks, int bottomBannerClicks)
    {
        try
        {
            var version = Assembly.GetEntryAssembly()?.GetName().Version;
            var payload = new
            {
                deviceId = DeviceIdentityService.GetHardwareIdHash(),
                appVersion = version is null ? "unknown" : $"{version.Major}.{version.Minor}.{version.Build}",
                isAdFree,
                topBannerClicks,
                bottomBannerClicks
            };

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            using var response = await Http.PostAsJsonAsync(AnalyticsUrl, payload, cts.Token);
            // Intentionally ignore response body/status; analytics must never block or break the app.
        }
        catch
        {
            // Silent by design.
        }
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
        {
            var s = value.GetString();
            if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
        }
        // Also accept camelCase from our server
        var camel = char.ToLowerInvariant(name[0]) + name[1..];
        if (element.TryGetProperty(camel, out value) && value.ValueKind == JsonValueKind.String)
        {
            var s = value.GetString();
            if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
        }
        return null;
    }

    private static bool GetBool(JsonElement element, string name, bool fallback)
    {
        if (element.TryGetProperty(name, out var value))
        {
            if (value.ValueKind == JsonValueKind.True) return true;
            if (value.ValueKind == JsonValueKind.False) return false;
        }
        var camel = char.ToLowerInvariant(name[0]) + name[1..];
        if (element.TryGetProperty(camel, out value))
        {
            if (value.ValueKind == JsonValueKind.True) return true;
            if (value.ValueKind == JsonValueKind.False) return false;
        }
        return fallback;
    }
}
