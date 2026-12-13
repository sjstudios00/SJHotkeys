using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace SJHotkeys.Services;

public static class DeviceIdentityService
{
    public static string GetDeviceName()
    {
        try
        {
            var name = Environment.MachineName;
            return string.IsNullOrWhiteSpace(name) ? "Unknown PC" : name.Trim();
        }
        catch
        {
            return "Unknown PC";
        }
    }

    public static string GetHardwareIdHash()
    {
        var machineGuid = ReadRegistryValue(@"SOFTWARE\Microsoft\Cryptography", "MachineGuid") ?? "unknown-machine-guid";
        var cpu = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "";
        var processorCount = Environment.ProcessorCount.ToString();
        var user = Environment.UserName ?? "";
        // Stable per Windows installation/machine; hashed before sending.
        var raw = string.Join("|", machineGuid.Trim(), cpu.Trim(), processorCount, "SJHotkeys.v1");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    private static string? ReadRegistryValue(string path, string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(name)?.ToString();
        }
        catch
        {
            return null;
        }
    }
}
