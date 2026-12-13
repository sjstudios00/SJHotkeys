using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using SJHotkeys.Models;

namespace SJHotkeys.Services;

public sealed class LicenseService
{
    private const string BaseUrl = "https://s9lab.site/crisphotkeys";
    private static readonly HttpClient Http = CreateClient();

    public async Task<(bool Success, string Message)> ActivateAsync(string? code, AppSettings settings, Action save)
    {
        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
            return (false, "Bitte gib einen Lizenz-Key ein.");

        try
        {
            var payload = new
            {
                licenseKey = normalized,
                hardwareId = DeviceIdentityService.GetHardwareIdHash(),
                deviceName = DeviceIdentityService.GetDeviceName()
            };

            using var response = await Http.PostAsJsonAsync($"{BaseUrl}/api/license/activate", payload);
            var body = await ReadJsonAsync(response);

            if (response.IsSuccessStatusCode && body.Ok)
            {
                settings.IsAdFree = true;
                settings.LicenseKey = normalized;
                try { save(); }
                catch (Exception ex) { return (false, $"Lizenz wurde aktiviert, konnte aber nicht lokal gespeichert werden: {ex.Message}"); }
                return (true, body.Message ?? "Lizenz aktiviert. Werbung entfernt.");
            }

            var error = body.Error ?? body.Message ?? $"Aktivierung fehlgeschlagen ({(int)response.StatusCode}).";
            return (false, MapFriendlyError(error));
        }
        catch (TaskCanceledException)
        {
            return (false, "Server nicht erreichbar (Timeout). Bitte später erneut versuchen.");
        }
        catch (Exception ex)
        {
            return (false, $"Server nicht erreichbar: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Message)> DeactivateAsync(AppSettings settings, Action save)
    {
        var key = (settings.LicenseKey ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            settings.IsAdFree = false;
            settings.LicenseKey = string.Empty;
            save();
            return (true, "Keine Lizenz auf diesem Gerät aktiv.");
        }

        try
        {
            var payload = new
            {
                licenseKey = key,
                hardwareId = DeviceIdentityService.GetHardwareIdHash(),
                deviceName = DeviceIdentityService.GetDeviceName()
            };

            using var response = await Http.PostAsJsonAsync($"{BaseUrl}/api/license/deactivate", payload);
            var body = await ReadJsonAsync(response);

            // Always remove local license to free the device UX even if server already doesn't have it.
            settings.IsAdFree = false;
            settings.LicenseKey = string.Empty;
            try { save(); }
            catch (Exception ex) { return (false, $"Lizenz lokal geändert, aber Speichern fehlgeschlagen: {ex.Message}"); }

            if (response.IsSuccessStatusCode && body.Ok)
                return (true, body.Message ?? "Lizenz auf diesem Gerät deaktiviert. Slot wurde freigegeben.");

            return (true, body.Message ?? "Lizenz lokal deaktiviert. Server-Antwort war nicht eindeutig.");
        }
        catch (Exception ex)
        {
            // Server unreachable: still deactivate locally so ads come back / slot can be retried later.
            settings.IsAdFree = false;
            settings.LicenseKey = string.Empty;
            try { save(); } catch { }
            return (true, $"Lizenz lokal deaktiviert. Server konnte nicht erreicht werden: {ex.Message}");
        }
    }

    public async Task<bool> VerifyOnStartupAsync(AppSettings settings, Action save, CancellationToken cancellationToken = default)
    {
        var key = (settings.LicenseKey ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(key) || !settings.IsAdFree)
            return settings.IsAdFree;

        try
        {
            var payload = new
            {
                licenseKey = key,
                hardwareId = DeviceIdentityService.GetHardwareIdHash(),
                deviceName = DeviceIdentityService.GetDeviceName()
            };

            using var response = await Http.PostAsJsonAsync($"{BaseUrl}/api/license/verify", payload, cancellationToken);
            var body = await ReadJsonAsync(response, cancellationToken);

            if (response.IsSuccessStatusCode && body.Ok && body.Valid)
            {
                return true;
            }

            // Server explicitly says invalid/not active/disabled.
            if (response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.Forbidden || response.StatusCode == System.Net.HttpStatusCode.NotFound || response.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                if (!body.Valid)
                {
                    settings.IsAdFree = false;
                    settings.LicenseKey = string.Empty;
                    try { save(); } catch (Exception ex) { StartupLogger.Write("Could not save license deactivation after verify", ex); }
                    return false;
                }
            }

            // Unknown server response: keep current local state.
            return settings.IsAdFree;
        }
        catch
        {
            // Offline/server error: do not block app and do not remove local license.
            return settings.IsAdFree;
        }
    }

    private static string MapFriendlyError(string error)
    {
        if (error.Contains("Limit reached", StringComparison.OrdinalIgnoreCase))
            return "Gerätelimit erreicht: max. 10/10 Geräte für diesen Key aktiv. Bitte zuerst ein Gerät deaktivieren.";
        if (error.Contains("invalid", StringComparison.OrdinalIgnoreCase) || error.Contains("disabled", StringComparison.OrdinalIgnoreCase))
            return "Ungültiger oder gesperrter Lizenz-Key.";
        return error;
    }

    private static async Task<ApiResponse> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = doc.RootElement;
            return new ApiResponse(
                Ok: GetBool(root, "ok"),
                Valid: GetBool(root, "valid"),
                Error: GetString(root, "error"),
                Message: GetString(root, "message"));
        }
        catch
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            return new ApiResponse(false, false, text, null);
        }
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            return value.GetString();
        return null;
    }

    private static bool GetBool(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out var value))
        {
            if (value.ValueKind == JsonValueKind.True) return true;
            if (value.ValueKind == JsonValueKind.False) return false;
        }
        return false;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SJ-Hotkeys-Client/1.0");
        return client;
    }

    private sealed record ApiResponse(bool Ok, bool Valid, string? Error, string? Message);
}
