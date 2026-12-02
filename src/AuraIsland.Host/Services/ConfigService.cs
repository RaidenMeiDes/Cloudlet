using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text.Json;
using AuraIsland.Host.Models;
using Microsoft.Win32;

namespace AuraIsland.Host.Services;

public sealed class ConfigService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRunValueName = "Cloudlet";
    private const string LegacyRunValueName = "AuraIsland";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string AppDataDir { get; }
    public string LocalCacheDir { get; }
    public string ConfigPath { get; }
    public AppConfig Current { get; private set; }

    public event Action<AppConfig>? ConfigChanged;

    public ConfigService()
    {
        AppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cloudlet");
        LocalCacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cloudlet");
        Directory.CreateDirectory(AppDataDir);
        Directory.CreateDirectory(LocalCacheDir);

        MigrateLegacyDataIfNeeded();

        ConfigPath = Path.Combine(AppDataDir, "config.json");
        Current = Load();
        ApplyAutostart(Current.Autostart);
    }

    private void MigrateLegacyDataIfNeeded()
    {
        try
        {
            var legacyDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AuraIsland");
            if (!Directory.Exists(legacyDir)) return;

            foreach (var name in new[] { "config.json", "notes.json", "shelf.json" })
            {
                var src = Path.Combine(legacyDir, name);
                var dst = Path.Combine(AppDataDir, name);
                if (File.Exists(src) && !File.Exists(dst))
                {
                    File.Copy(src, dst, overwrite: false);
                }
            }
        }
        catch { }
    }

    private static readonly Lazy<bool> CachedIsElevated = new(() =>
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    });

    public static bool IsElevated() => CachedIsElevated.Value;

    public static bool RestartAsAdmin(string arguments = "--restart-wait")
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath)) return false;

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private AppConfig Load()
    {
        var cfg = AtomicFileStore.ReadJsonWithFallback<AppConfig>(ConfigPath, JsonOptions);
        return (cfg ?? new AppConfig()).Sanitize();
    }

    public void Update(AppConfig updated)
    {
        bool prevAutostart = Current.Autostart;
        Current = updated.Sanitize();
        Save();
        if (Current.Autostart != prevAutostart)
        {
            ApplyAutostart(Current.Autostart);
        }
        ConfigChanged?.Invoke(Current);
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(Current, JsonOptions);
            AtomicFileStore.WriteTextAtomic(ConfigPath, json);
        }
        catch { }
    }

    private static void ApplyAutostart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key == null) return;

            // Always remove legacy AuraIsland autostart entry if present
            if (key.GetValue(LegacyRunValueName) != null)
            {
                key.DeleteValue(LegacyRunValueName, throwOnMissingValue: false);
            }

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                {
                    string expected = $"\"{exePath}\"";
                    if (!string.Equals(key.GetValue(AppRunValueName) as string, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        key.SetValue(AppRunValueName, expected);
                    }
                }
            }
            else if (key.GetValue(AppRunValueName) != null)
            {
                key.DeleteValue(AppRunValueName, throwOnMissingValue: false);
            }
        }
        catch { }
    }
}
