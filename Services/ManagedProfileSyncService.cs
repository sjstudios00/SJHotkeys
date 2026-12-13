using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using SJHotkeys.Models;

namespace SJHotkeys.Services;

public sealed class ManagedSyncResult
{
    public bool Success { get; init; }
    public bool Applied { get; init; }
    public string Message { get; init; } = "";
    public List<HotkeyEntry>? Hotkeys { get; init; }
    public string? Fingerprint { get; init; }
}

public sealed class ManagedProfileSyncService
{
    private static readonly HttpClient Client = CreateClient();

    public async Task<ManagedSyncResult> SyncAsync(AppSettings settings, string? lastFingerprint, CancellationToken cancellationToken = default)
    {
        var source = settings.ManagedProfileSource?.Trim();
        if (string.IsNullOrWhiteSpace(source))
            return new ManagedSyncResult { Success = false, Message = "No managed profile source is configured." };

        string json;
        try
        {
            json = await LoadSourceAsync(source, cancellationToken);
        }
        catch (Exception ex)
        {
            return new ManagedSyncResult { Success = false, Message = $"Could not load managed profile: {ex.Message}" };
        }

        string fingerprint;
        try
        {
            fingerprint = ComputeFingerprint(json);
        }
        catch (Exception ex)
        {
            return new ManagedSyncResult { Success = false, Message = $"Could not read managed profile: {ex.Message}" };
        }

        if (!string.IsNullOrEmpty(lastFingerprint) && string.Equals(lastFingerprint, fingerprint, StringComparison.Ordinal))
            return new ManagedSyncResult { Success = true, Applied = false, Message = "Managed profile is up to date.", Fingerprint = fingerprint };

        try
        {
            var hotkeys = HotkeyProfileService.ImportFromJson(json);
            return new ManagedSyncResult
            {
                Success = true,
                Applied = true,
                Hotkeys = hotkeys,
                Fingerprint = fingerprint,
                Message = $"Loaded {hotkeys.Count} managed hotkey(s)."
            };
        }
        catch (Exception ex)
        {
            return new ManagedSyncResult { Success = false, Message = $"Managed profile is invalid: {ex.Message}", Fingerprint = fingerprint };
        }
    }

    public static bool IsSupportedSource(string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return false;
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            return true;
        // Allow local/UNC paths.
        return Path.IsPathRooted(source) || source.StartsWith("\\\\", StringComparison.Ordinal);
    }

    private static async Task<string> LoadSourceAsync(string source, CancellationToken cancellationToken)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            if (uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("Only HTTPS managed profile URLs are supported.");

            using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (bytes.LongLength > HotkeyProfileService.MaxProfileBytes)
                throw new InvalidDataException("The managed profile is too large.");
            return Encoding.UTF8.GetString(bytes);
        }

        if (!Path.IsPathRooted(source) && !source.StartsWith("\\\\", StringComparison.Ordinal))
            throw new InvalidOperationException("The managed profile source must be an HTTPS URL or a file/UNC path.");

        var file = new FileInfo(source);
        if (!file.Exists) throw new FileNotFoundException("The managed profile file could not be found.", source);
        if (file.Length > HotkeyProfileService.MaxProfileBytes)
            throw new InvalidDataException("The managed profile is too large.");
        return await File.ReadAllTextAsync(source, cancellationToken);
    }

    private static string ComputeFingerprint(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SJ-Hotkeys-ManagedSync/1.0");
        return client;
    }
}
