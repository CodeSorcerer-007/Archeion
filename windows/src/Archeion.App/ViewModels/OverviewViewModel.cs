using System.Collections.ObjectModel;
using System.Text.Json;
using Archeion.Contracts;
using Archeion.Domain.Entities;
using Archeion.Domain.ValueObjects;
using Archeion.Persistence;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed record RecentSnapshotSummary(
    Guid SnapshotId,
    string Title,
    string Subtitle,
    string VerificationText
);

public sealed class OverviewViewModel : BaseViewModel
{
    private string _repositoryPath = AppServices.Settings.LastRepositoryPath;
    private string _repositoryDisplayName = "ARCHEION Personal Library";
    private string _passwordInput = string.Empty;
    private string _recoveryKeyInput = string.Empty;
    private bool _createUnencrypted;
    private bool _isRepositoryOpen;
    private string _repositoryStateText = "No repository open";
    private string _encryptionSummary = "Create or unlock a local vault to begin";
    private string _createdRecoveryKey = string.Empty;
    private bool _hasCreatedRecoveryKey;
    private string _deviceCountText = "0";
    private string _snapshotCountText = "0";
    private string _logicalProtectedText = "0 B";
    private string _uniqueStoredText = "0 B";
    private string _dedupSavingsText = "0%";
    private string _diskFreeSpaceText = "Unknown";
    private string _adbStatusText = "Checking ADB...";
    private string _statusMessage = "Ready";
    private bool _isBusy;

    public string RepositoryPath { get => _repositoryPath; set => SetProperty(ref _repositoryPath, value); }
    public string RepositoryDisplayName { get => _repositoryDisplayName; set => SetProperty(ref _repositoryDisplayName, value); }
    public string PasswordInput { get => _passwordInput; set => SetProperty(ref _passwordInput, value); }
    public string RecoveryKeyInput { get => _recoveryKeyInput; set => SetProperty(ref _recoveryKeyInput, value); }
    public bool CreateUnencrypted { get => _createUnencrypted; set => SetProperty(ref _createUnencrypted, value); }
    public bool IsRepositoryOpen { get => _isRepositoryOpen; set => SetProperty(ref _isRepositoryOpen, value); }
    public string RepositoryStateText { get => _repositoryStateText; set => SetProperty(ref _repositoryStateText, value); }
    public string EncryptionSummary { get => _encryptionSummary; set => SetProperty(ref _encryptionSummary, value); }
    public string CreatedRecoveryKey { get => _createdRecoveryKey; set => SetProperty(ref _createdRecoveryKey, value); }
    public bool HasCreatedRecoveryKey { get => _hasCreatedRecoveryKey; set => SetProperty(ref _hasCreatedRecoveryKey, value); }
    public string DeviceCountText { get => _deviceCountText; set => SetProperty(ref _deviceCountText, value); }
    public string SnapshotCountText { get => _snapshotCountText; set => SetProperty(ref _snapshotCountText, value); }
    public string LogicalProtectedText { get => _logicalProtectedText; set => SetProperty(ref _logicalProtectedText, value); }
    public string UniqueStoredText { get => _uniqueStoredText; set => SetProperty(ref _uniqueStoredText, value); }
    public string DedupSavingsText { get => _dedupSavingsText; set => SetProperty(ref _dedupSavingsText, value); }
    public string DiskFreeSpaceText { get => _diskFreeSpaceText; set => SetProperty(ref _diskFreeSpaceText, value); }
    public string AdbStatusText { get => _adbStatusText; set => SetProperty(ref _adbStatusText, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public ObservableCollection<DeviceRecord> RegisteredDevices { get; } = new();
    public ObservableCollection<RecentSnapshotSummary> RecentSnapshots { get; } = new();
    public ObservableCollection<JobEventRecord> RecentEvents { get; } = new();

    public async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            AppServices.ApplyAdbOverride();
            var adbPath = AppServices.Service.AdbClient.AdbPath;
            AdbStatusText = !AppServices.Service.AdbClient.IsAdbAvailable()
                ? "ADB not found (Companion LAN mode & custom ADB path still supported)"
                : $"ADB ready: {adbPath}";

            if (AppServices.Service.CurrentSession == null && Directory.Exists(RepositoryPath))
            {
                var repoJsonPath = Path.Combine(RepositoryPath, "repository.json");
                if (File.Exists(repoJsonPath))
                {
                    var encrypted = DetectIfEncrypted(repoJsonPath);
                    if (!encrypted)
                    {
                        await AppServices.Service.OpenRepositoryAsync(RepositoryPath);
                        AppServices.NotifySessionStateChanged();
                    }
                    else
                    {
                        RepositoryStateText = "Vault Locked (Password or Recovery Key required)";
                        EncryptionSummary = $"Existing encrypted vault found at {RepositoryPath}";
                        StatusMessage = "Enter your vault password or recovery key and click Open / Unlock Vault.";
                    }
                }
            }

            await RefreshDashboardAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Initialization notice: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CreateRepositoryAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        HasCreatedRecoveryKey = false;
        CreatedRecoveryKey = string.Empty;

        try
        {
            if (string.IsNullOrWhiteSpace(RepositoryPath))
            {
                StatusMessage = "Please specify a repository directory path.";
                return;
            }

            if (!CreateUnencrypted && string.IsNullOrWhiteSpace(PasswordInput))
            {
                StatusMessage = "Enter a vault password to create an AES-256-GCM encrypted repository, or check Unencrypted.";
                return;
            }

            var password = CreateUnencrypted ? null : PasswordInput;
            var name = string.IsNullOrWhiteSpace(RepositoryDisplayName) ? "ARCHEION Personal Library" : RepositoryDisplayName.Trim();
            var session = await AppServices.Service.CreateRepositoryAsync(RepositoryPath.Trim(), password, name);

            AppServices.Settings.LastRepositoryPath = session.Metadata.RootPath;
            AppServices.SaveSettings();
            AppServices.NotifySessionStateChanged();

            if (session.RecoveryKey != null)
            {
                CreatedRecoveryKey = session.RecoveryKey.KeyString;
                HasCreatedRecoveryKey = true;
                StatusMessage = "Encrypted vault created! Copy and store your recovery key safely.";
            }
            else
            {
                StatusMessage = $"Unencrypted vault created at {session.Metadata.RootPath}.";
            }

            PasswordInput = string.Empty;
            await RefreshDashboardAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Create failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task OpenRepositoryAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            if (string.IsNullOrWhiteSpace(RepositoryPath))
            {
                StatusMessage = "Please specify a repository folder path.";
                return;
            }

            RecoveryKey? recoveryKey = null;
            if (!string.IsNullOrWhiteSpace(RecoveryKeyInput))
            {
                recoveryKey = new RecoveryKey(RecoveryKeyInput.Trim());
            }

            var pwd = string.IsNullOrEmpty(PasswordInput) ? null : PasswordInput;
            var session = await AppServices.Service.OpenRepositoryAsync(RepositoryPath.Trim(), pwd, recoveryKey);

            AppServices.Settings.LastRepositoryPath = session.Metadata.RootPath;
            AppServices.SaveSettings();
            AppServices.NotifySessionStateChanged();

            PasswordInput = string.Empty;
            RecoveryKeyInput = string.Empty;
            HasCreatedRecoveryKey = false;
            StatusMessage = $"Unlocked vault: {session.Metadata.DisplayName}";
            await RefreshDashboardAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Unlock failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task LockRepositoryAsync()
    {
        AppServices.Service.CloseRepository();
        AppServices.SelectedDevice = null;
        AppServices.SelectedSnapshotId = null;
        HasCreatedRecoveryKey = false;
        CreatedRecoveryKey = string.Empty;
        AppServices.NotifySessionStateChanged();
        StatusMessage = "Vault locked and closed cleanly.";
        await RefreshDashboardAsync();
    }

    public async Task RefreshDashboardAsync()
    {
        var session = AppServices.Service.CurrentSession;
        IsRepositoryOpen = session != null;

        if (session == null)
        {
            if (File.Exists(Path.Combine(RepositoryPath, "repository.json")))
            {
                RepositoryStateText = "Vault Locked";
                EncryptionSummary = $"Ready to unlock: {RepositoryPath}";
            }
            else
            {
                RepositoryStateText = "No Vault Open";
                EncryptionSummary = "Create an encrypted AES-256-GCM vault or open an existing directory";
            }

            DeviceCountText = "0";
            SnapshotCountText = "0";
            LogicalProtectedText = "0 B";
            UniqueStoredText = "0 B";
            DedupSavingsText = "0%";
            UpdateDiskFreeSpace(RepositoryPath);
            RegisteredDevices.Clear();
            RecentSnapshots.Clear();
            RecentEvents.Clear();
            return;
        }

        RepositoryPath = session.Metadata.RootPath;
        RepositoryDisplayName = session.Metadata.DisplayName;
        RepositoryStateText = $"Open: {session.Metadata.DisplayName}";
        EncryptionSummary = session.Metadata.EncryptionMode == EncryptionMode.Aes256Gcm
            ? "AES-256-GCM chunked object encryption active"
            : "Unencrypted local vault (objects protected by SHA-256 verification)";

        UpdateDiskFreeSpace(session.Metadata.RootPath);

        var stats = await AppServices.Service.GetRepositoryStatsAsync();
        DeviceCountText = stats.DeviceCount.ToString();
        SnapshotCountText = stats.SnapshotCount.ToString();
        LogicalProtectedText = AppServices.FormatBytes(stats.TotalLogicalBytes);
        UniqueStoredText = AppServices.FormatBytes(stats.UniqueStoredBytes);

        if (stats.TotalLogicalBytes > 0 && stats.UniqueStoredBytes <= stats.TotalLogicalBytes)
        {
            var savedPct = (1.0 - ((double)stats.UniqueStoredBytes / stats.TotalLogicalBytes)) * 100.0;
            DedupSavingsText = $"{Math.Max(0, savedPct):F1}% saved";
        }
        else
        {
            DedupSavingsText = "0.0% saved";
        }

        var devices = await AppServices.Service.GetRegisteredDevicesAsync();
        RegisteredDevices.Clear();
        foreach (var d in devices)
        {
            RegisteredDevices.Add(d);
        }

        var deviceNames = devices.ToDictionary(d => d.Id, d => d.DisplayName);
        var snapshots = await AppServices.Service.GetAllSnapshotsAsync();
        RecentSnapshots.Clear();
        foreach (var s in snapshots.Take(6))
        {
            var devName = deviceNames.TryGetValue(s.DeviceId, out var dn) ? dn : s.DeviceId.ToString()[..8];
            RecentSnapshots.Add(new RecentSnapshotSummary(
                s.Id,
                $"{devName} — {s.CreatedAtUtc.LocalDateTime:yyyy-MM-dd HH:mm}",
                $"{s.TotalItems} items • {AppServices.FormatBytes(s.TotalBytes)} • {s.State}",
                s.VerificationStatus.ToString()));
        }

        var events = await AppServices.Service.GetJobEventsAsync(8);
        RecentEvents.Clear();
        foreach (var ev in events)
        {
            RecentEvents.Add(ev);
        }
    }

    private void UpdateDiskFreeSpace(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(root))
            {
                var drive = new DriveInfo(root);
                DiskFreeSpaceText = $"{AppServices.FormatBytes(drive.AvailableFreeSpace)} free on {drive.Name.TrimEnd('\\')}";
            }
        }
        catch
        {
            DiskFreeSpaceText = "Unavailable";
        }
    }

    private static bool DetectIfEncrypted(string repositoryJsonPath)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(repositoryJsonPath));
            if (doc.RootElement.TryGetProperty("EncryptionMode", out var prop))
            {
                if (prop.ValueKind == JsonValueKind.Number)
                {
                    return prop.GetInt32() == (int)EncryptionMode.Aes256Gcm;
                }
                if (prop.ValueKind == JsonValueKind.String)
                {
                    return string.Equals(prop.GetString(), "Aes256Gcm", StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        catch
        {
            // Assume encrypted if readable metadata is unclear
        }
        return false;
    }
}
