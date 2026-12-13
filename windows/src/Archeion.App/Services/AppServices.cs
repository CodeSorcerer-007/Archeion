using System.Text.Json;
using Archeion.Adb;
using Archeion.Application;
using Archeion.Contracts;
using Archeion.DeviceDiscovery;
using Archeion.Domain.Entities;

namespace Archeion_App.Services;

public sealed class AppSettingsData
{
    public string LastRepositoryPath { get; set; } = string.Empty;
    public bool AutoBackupOnConnect { get; set; }
    public int RetentionMaxSnapshots { get; set; } = 10;
    public string ThemeMode { get; set; } = "System";
    public string? CustomAdbPath { get; set; }
    public string LanBridgeHost { get; set; } = string.Empty;
    public int LanBridgePort { get; set; } = ProtocolConstants.DefaultBridgePort;
    public string ClientId { get; set; } = Guid.NewGuid().ToString("N");
    public Dictionary<string, string> PairedTokens { get; set; } = new();
}

public static class AppServices
{
    private static IArcheionApplicationService? _applicationService;
    private static AppSettingsData? _settings;
    private static readonly object SettingsLock = new();

    public static IArcheionApplicationService Service
    {
        get
        {
            if (_applicationService == null)
            {
                var customAdb = string.IsNullOrWhiteSpace(Settings.CustomAdbPath) ? null : Settings.CustomAdbPath.Trim();
                _applicationService = new ArcheionApplicationService(new AdbClient(customAdb));
            }
            return _applicationService;
        }
    }

    public static string DefaultRepositoryDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ArcheionRepository");

    private static string SettingsFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".archeion", "settings.json");

    public static AppSettingsData Settings
    {
        get
        {
            lock (SettingsLock)
            {
                if (_settings != null) return _settings;
                _settings = LoadSettings();
                return _settings;
            }
        }
    }

    public static DeviceRecord? SelectedDevice { get; set; }
    public static DiscoveredEndpointResult? SelectedEndpoint { get; set; }
    public static Guid? SelectedSnapshotId { get; set; }
    public static HashSet<string> AutoBackupTriggeredSerials { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static event Action<string>? NavigationRequested;
    public static event Action? SessionStateChanged;
    public static event Action<string>? ThemeChangeRequested;

    public static void RequestNavigation(string tag) => NavigationRequested?.Invoke(tag);

    public static void NotifySessionStateChanged() => SessionStateChanged?.Invoke();

    public static void RequestThemeChange(string themeMode)
    {
        Settings.ThemeMode = themeMode;
        SaveSettings();
        ThemeChangeRequested?.Invoke(themeMode);
    }

    public static void SaveSettings()
    {
        lock (SettingsLock)
        {
            try
            {
                var dir = Path.GetDirectoryName(SettingsFilePath)!;
                Directory.CreateDirectory(dir);
                var json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsFilePath, json);
                ApplyAdbOverride();
            }
            catch
            {
                // Non-fatal if settings path is temporarily locked
            }
        }
    }

    public static void ApplyAdbOverride()
    {
        var customAdb = string.IsNullOrWhiteSpace(Settings.CustomAdbPath) ? null : Settings.CustomAdbPath.Trim();
        if (_applicationService != null &&
            _applicationService.CurrentSession == null &&
            !string.Equals(_applicationService.AdbClient.AdbPath, customAdb, StringComparison.OrdinalIgnoreCase) &&
            customAdb != null)
        {
            _applicationService = new ArcheionApplicationService(new AdbClient(customAdb));
        }
        else if (_applicationService == null)
        {
            _applicationService = new ArcheionApplicationService(new AdbClient(customAdb));
        }
    }

    public static string? GetPairingToken(string? keyOrHost)
    {
        if (string.IsNullOrWhiteSpace(keyOrHost)) return null;
        return Settings.PairedTokens.TryGetValue(keyOrHost, out var tok) ? tok : null;
    }

    public static void SavePairingToken(string keyOrHost, string token)
    {
        if (string.IsNullOrWhiteSpace(keyOrHost) || string.IsNullOrWhiteSpace(token)) return;
        Settings.PairedTokens[keyOrHost] = token;
        SaveSettings();
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes:N0} B" : $"{value:F2} {units[unit]}";
    }

    private static AppSettingsData LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var parsed = JsonSerializer.Deserialize<AppSettingsData>(json);
                if (parsed != null)
                {
                    if (string.IsNullOrWhiteSpace(parsed.LastRepositoryPath))
                    {
                        parsed.LastRepositoryPath = DefaultRepositoryDirectory;
                    }
                    if (string.IsNullOrWhiteSpace(parsed.ClientId))
                    {
                        parsed.ClientId = Guid.NewGuid().ToString("N");
                    }
                    return parsed;
                }
            }
        }
        catch
        {
            // Fall back to defaults cleanly
        }

        return new AppSettingsData
        {
            LastRepositoryPath = DefaultRepositoryDirectory,
            RetentionMaxSnapshots = 10,
            ThemeMode = "System",
            LanBridgePort = ProtocolConstants.DefaultBridgePort,
            ClientId = Guid.NewGuid().ToString("N")
        };
    }
}
