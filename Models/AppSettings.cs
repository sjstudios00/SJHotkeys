namespace SJHotkeys.Models;

public sealed class AppSettings
{
    public List<HotkeyEntry> Hotkeys { get; set; } = [];
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool LaunchMinimized { get; set; }
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }
    public bool IsAdFree { get; set; }
    public string LicenseKey { get; set; } = string.Empty;

    // Optional central/managed profile sync (off by default for private/local use)
    public bool ManagedSyncEnabled { get; set; }
    public string? ManagedProfileSource { get; set; }
    public int ManagedSyncIntervalMinutes { get; set; } = 5;
    public DateTimeOffset? LastManagedSyncUtc { get; set; }
    public string? LastManagedSyncStatus { get; set; }
}
