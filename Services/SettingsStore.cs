using System.Text.Json;
using System.IO;
using SJHotkeys.Models;

namespace SJHotkeys.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public string FilePath { get; }

    public SettingsStore(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SJ Studios", "SJ Hotkeys", "settings.json");
    }

    public AppSettings Load(out bool isFirstRun, out string? loadWarning)
    {
        isFirstRun = !File.Exists(FilePath);
        loadWarning = null;
        try
        {
            if (isFirstRun) return new AppSettings { StartWithWindows = true };

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
            if (settings is null) throw new InvalidDataException("The settings file was empty or invalid.");
            settings.Hotkeys ??= [];
            settings.ManagedProfileSource = string.IsNullOrWhiteSpace(settings.ManagedProfileSource) ? null : settings.ManagedProfileSource.Trim();
            settings.ManagedSyncIntervalMinutes = Math.Clamp(settings.ManagedSyncIntervalMinutes <= 0 ? 5 : settings.ManagedSyncIntervalMinutes, 1, 1440);
            settings.LastManagedSyncStatus = string.IsNullOrWhiteSpace(settings.LastManagedSyncStatus) ? null : settings.LastManagedSyncStatus.Trim();
            return settings;
        }
        catch (Exception ex)
        {
            StartupLogger.Write("Could not read local settings", ex);
            if (!isFirstRun && File.Exists(FilePath))
            {
                try
                {
                    var backupPath = FilePath + ".corrupt-" + DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss");
                    File.Copy(FilePath, backupPath, overwrite: false);
                    loadWarning = $"Your settings file could not be read. A backup was saved to:\n{backupPath}";
                }
                catch (Exception backupEx)
                {
                    StartupLogger.Write("Could not back up corrupt settings file", backupEx);
                    loadWarning = "Your settings file could not be read. Default settings were loaded.";
                }
            }
            else
            {
                loadWarning = "Settings could not be read. Default settings were loaded.";
            }
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, Options));
        File.Move(tempPath, FilePath, true);
    }
}
