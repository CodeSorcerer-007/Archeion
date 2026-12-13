using Archeion.Contracts;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed class SettingsViewModel : BaseViewModel
{
    private string _currentRepoPath = string.Empty;
    private string _relocateDestinationPath = string.Empty;
    private string _recoveryKeyStatus = "No repository open.";
    private string _activeRecoveryKey = string.Empty;
    private bool _hasSessionRecoveryKey;
    private string _customAdbPath = AppServices.Settings.CustomAdbPath ?? string.Empty;
    private string _lanHost = AppServices.Settings.LanBridgeHost;
    private int _lanPort = AppServices.Settings.LanBridgePort;
    private int _retentionMaxSnapshots = AppServices.Settings.RetentionMaxSnapshots;
    private bool _autoBackupOnConnect = AppServices.Settings.AutoBackupOnConnect;
    private string _themeMode = AppServices.Settings.ThemeMode;
    private string _statusMessage = "Settings synchronized locally.";

    public string CurrentRepoPath { get => _currentRepoPath; set => SetProperty(ref _currentRepoPath, value); }
    public string RelocateDestinationPath { get => _relocateDestinationPath; set => SetProperty(ref _relocateDestinationPath, value); }
    public string RecoveryKeyStatus { get => _recoveryKeyStatus; set => SetProperty(ref _recoveryKeyStatus, value); }
    public string ActiveRecoveryKey { get => _activeRecoveryKey; set => SetProperty(ref _activeRecoveryKey, value); }
    public bool HasSessionRecoveryKey { get => _hasSessionRecoveryKey; set => SetProperty(ref _hasSessionRecoveryKey, value); }
    public string CustomAdbPath { get => _customAdbPath; set => SetProperty(ref _customAdbPath, value); }
    public string LanHost { get => _lanHost; set => SetProperty(ref _lanHost, value); }
    public int LanPort { get => _lanPort; set => SetProperty(ref _lanPort, value); }
    public int RetentionMaxSnapshots { get => _retentionMaxSnapshots; set => SetProperty(ref _retentionMaxSnapshots, value); }
    public bool AutoBackupOnConnect { get => _autoBackupOnConnect; set => SetProperty(ref _autoBackupOnConnect, value); }
    public string ThemeMode { get => _themeMode; set => SetProperty(ref _themeMode, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }

    public void Refresh()
    {
        var session = AppServices.Service.CurrentSession;
        if (session == null)
        {
            CurrentRepoPath = AppServices.Settings.LastRepositoryPath;
            RecoveryKeyStatus = "No repository is currently unlocked. Open or create a vault on Overview.";
            ActiveRecoveryKey = string.Empty;
            HasSessionRecoveryKey = false;
        }
        else
        {
            CurrentRepoPath = session.Metadata.RootPath;
            if (session.Metadata.EncryptionMode == EncryptionMode.None)
            {
                RecoveryKeyStatus = "Active vault is unencrypted (EncryptionMode.None).";
                ActiveRecoveryKey = string.Empty;
                HasSessionRecoveryKey = false;
            }
            else if (session.RecoveryKey != null)
            {
                RecoveryKeyStatus = "Recovery key available for this newly created vault session (save offline now).";
                ActiveRecoveryKey = session.RecoveryKey.KeyString;
                HasSessionRecoveryKey = true;
            }
            else
            {
                RecoveryKeyStatus = "AES-256-GCM encrypted vault unlocked. Recovery keys are issued once at vault creation and never persisted in plaintext on disk.";
                ActiveRecoveryKey = string.Empty;
                HasSessionRecoveryKey = false;
            }
        }

        CustomAdbPath = AppServices.Settings.CustomAdbPath ?? string.Empty;
        LanHost = AppServices.Settings.LanBridgeHost;
        LanPort = AppServices.Settings.LanBridgePort;
        RetentionMaxSnapshots = AppServices.Settings.RetentionMaxSnapshots;
        AutoBackupOnConnect = AppServices.Settings.AutoBackupOnConnect;
        ThemeMode = AppServices.Settings.ThemeMode;
    }

    public void SavePreferences()
    {
        AppServices.Settings.CustomAdbPath = string.IsNullOrWhiteSpace(CustomAdbPath) ? null : CustomAdbPath.Trim();
        AppServices.Settings.LanBridgeHost = LanHost.Trim();
        AppServices.Settings.LanBridgePort = LanPort > 0 ? LanPort : ProtocolConstants.DefaultBridgePort;
        AppServices.Settings.RetentionMaxSnapshots = Math.Max(1, RetentionMaxSnapshots);
        AppServices.Settings.AutoBackupOnConnect = AutoBackupOnConnect;
        AppServices.SaveSettings();
        StatusMessage = "Preferences saved to local settings store.";
    }

    public void SetTheme(string mode)
    {
        ThemeMode = mode;
        AppServices.RequestThemeChange(mode);
        StatusMessage = $"Applied theme: {mode}";
    }

    public async Task ApplyRetentionToAllDevicesAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on Overview first.";
            return;
        }

        SavePreferences();
        var devices = await AppServices.Service.GetRegisteredDevicesAsync(includeArchived: false);
        int totalPruned = 0;
        foreach (var d in devices)
        {
            totalPruned += await AppServices.Service.ApplyRetentionPolicyAsync(d.Id, AppServices.Settings.RetentionMaxSnapshots);
        }
        AppServices.NotifySessionStateChanged();
        StatusMessage = $"Retention policy applied across {devices.Count} device(s): pruned {totalPruned} older snapshot(s).";
    }

    public async Task RelocateRepositoryAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open a repository on Overview before relocating it.";
            return;
        }
        if (string.IsNullOrWhiteSpace(RelocateDestinationPath))
        {
            StatusMessage = "Specify the new target repository folder.";
            return;
        }

        var moved = await AppServices.Service.RelocateRepositoryAsync(RelocateDestinationPath.Trim());
        AppServices.Settings.LastRepositoryPath = moved.Metadata.RootPath;
        AppServices.SaveSettings();
        AppServices.NotifySessionStateChanged();
        CurrentRepoPath = moved.Metadata.RootPath;
        RelocateDestinationPath = string.Empty;
        StatusMessage = $"Repository safely relocated to {moved.Metadata.RootPath}.";
    }

    public void ClearPairedTokens()
    {
        AppServices.Settings.PairedTokens.Clear();
        AppServices.SaveSettings();
        StatusMessage = "Cleared all stored Companion pairing tokens.";
    }
}
