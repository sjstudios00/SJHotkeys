using Microsoft.Win32;
using System.IO;

namespace SJHotkeys.Services;

public sealed class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SJHotkeys";

    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey, true);
        if (enabled) key.SetValue(ValueName, BuildCommand());
        else key.DeleteValue(ValueName, false);
    }

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
        if (key?.GetValue(ValueName) is not string command || string.IsNullOrWhiteSpace(command))
            return false;

        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath)) return false;

        var normalizedCommand = command.Trim();
        var expected = BuildCommand();
        if (string.Equals(normalizedCommand, expected, StringComparison.OrdinalIgnoreCase))
            return true;

        // Legacy/alternate format: accept if command points to current executable path.
        var normalizedProcessPath = Path.GetFullPath(processPath);
        var quotedProcessPath = $"\"{normalizedProcessPath}\"";
        if (normalizedCommand.StartsWith(quotedProcessPath, StringComparison.OrdinalIgnoreCase))
            return true;

        return normalizedCommand.StartsWith(normalizedProcessPath, StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildCommand()
    {
        var processPath = Environment.ProcessPath ?? throw new InvalidOperationException("The application path is unavailable.");
        return $"\"{processPath}\" --minimized";
    }
}
