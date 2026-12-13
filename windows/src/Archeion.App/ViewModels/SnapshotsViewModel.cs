using System.Collections.ObjectModel;
using Archeion.Contracts;
using Archeion.Domain.Entities;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed record SnapshotDisplayItem(
    SnapshotRecord Snapshot,
    string DeviceName,
    string Title,
    string Subtitle,
    string VerificationText,
    string DetailsText
);

public sealed record DeviceFilterItem(
    Guid? DeviceId,
    string DisplayName
);

public sealed class SnapshotsViewModel : BaseViewModel
{
    private DeviceFilterItem? _selectedDeviceFilter;
    private SnapshotDisplayItem? _selectedSnapshot;
    private string _portableDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ArcheionPortable");
    private string _statusMessage = "Ready";
    private string _selectedSnapshotDetails = "Select a snapshot to verify, export, explore, or delete.";
    private bool _isBusy;

    public DeviceFilterItem? SelectedDeviceFilter { get => _selectedDeviceFilter; set => SetProperty(ref _selectedDeviceFilter, value); }
    public SnapshotDisplayItem? SelectedSnapshot
    {
        get => _selectedSnapshot;
        set
        {
            if (SetProperty(ref _selectedSnapshot, value))
            {
                SelectedSnapshotDetails = value?.DetailsText ?? "Select a snapshot to verify, export, explore, or delete.";
                if (value != null)
                {
                    AppServices.SelectedSnapshotId = value.Snapshot.Id;
                }
            }
        }
    }
    public string PortableDirectory { get => _portableDirectory; set => SetProperty(ref _portableDirectory, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public string SelectedSnapshotDetails { get => _selectedSnapshotDetails; set => SetProperty(ref _selectedSnapshotDetails, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public ObservableCollection<DeviceFilterItem> DeviceFilters { get; } = new();
    public ObservableCollection<SnapshotDisplayItem> Snapshots { get; } = new();

    public async Task RefreshAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            DeviceFilters.Clear();
            Snapshots.Clear();
            StatusMessage = "Open or create a vault on Overview first.";
            return;
        }

        var devices = await AppServices.Service.GetRegisteredDevicesAsync(includeArchived: true);
        var deviceLookup = devices.ToDictionary(d => d.Id, d => d.DisplayName);

        var prevFilterId = SelectedDeviceFilter?.DeviceId;
        DeviceFilters.Clear();
        DeviceFilters.Add(new DeviceFilterItem(null, "All Devices"));
        foreach (var d in devices)
        {
            DeviceFilters.Add(new DeviceFilterItem(d.Id, d.DisplayName));
        }
        SelectedDeviceFilter = DeviceFilters.FirstOrDefault(f => f.DeviceId == prevFilterId) ?? DeviceFilters[0];

        await LoadSnapshotsForFilterAsync(deviceLookup);
    }

    public async Task LoadSnapshotsForFilterAsync(Dictionary<Guid, string>? deviceLookup = null)
    {
        if (AppServices.Service.CurrentSession == null) return;
        IsBusy = true;
        try
        {
            deviceLookup ??= (await AppServices.Service.GetRegisteredDevicesAsync(includeArchived: true))
                .ToDictionary(d => d.Id, d => d.DisplayName);

            var list = SelectedDeviceFilter?.DeviceId is { } filterDevId
                ? await AppServices.Service.GetSnapshotsAsync(filterDevId)
                : await AppServices.Service.GetAllSnapshotsAsync();

            var prevId = SelectedSnapshot?.Snapshot.Id ?? AppServices.SelectedSnapshotId;
            Snapshots.Clear();

            foreach (var s in list)
            {
                var devName = deviceLookup.TryGetValue(s.DeviceId, out var dn) ? dn : s.DeviceId.ToString()[..8];
                var title = $"{devName} • {s.CreatedAtUtc.LocalDateTime:yyyy-MM-dd HH:mm:ss}";
                var subtitle = $"{s.TotalItems} items • {AppServices.FormatBytes(s.TotalBytes)} • State: {s.State} • Verification: {s.VerificationStatus}";
                var warnings = s.Warnings.Count > 0 ? $"\nWarnings ({s.Warnings.Count}): {string.Join(" | ", s.Warnings.Take(5))}" : string.Empty;
                var details =
                    $"Snapshot ID: {s.Id}\n" +
                    $"Device: {devName} ({s.DeviceId})\n" +
                    $"Created: {s.CreatedAtUtc.LocalDateTime:yyyy-MM-dd HH:mm:ss}\n" +
                    $"State: {s.State} • Verification: {s.VerificationStatus}\n" +
                    $"Parent Baseline: {(s.ParentSnapshotId.HasValue ? s.ParentSnapshotId.Value.ToString() : "None")}\n" +
                    $"Categories: {string.Join(", ", s.IncludedCategories)}\n" +
                    $"Manifest Object: {s.ManifestObjectId}{warnings}";

                Snapshots.Add(new SnapshotDisplayItem(s, devName, title, subtitle, s.VerificationStatus.ToString(), details));
            }

            SelectedSnapshot = Snapshots.FirstOrDefault(x => x.Snapshot.Id == prevId) ?? Snapshots.FirstOrDefault();
            StatusMessage = $"Loaded {Snapshots.Count} snapshot(s).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load snapshots: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task VerifySelectedSnapshotAsync()
    {
        if (SelectedSnapshot == null)
        {
            StatusMessage = "Select a snapshot first.";
            return;
        }

        IsBusy = true;
        try
        {
            var id = SelectedSnapshot.Snapshot.Id;
            StatusMessage = $"Verifying all CAS objects & manifest for snapshot {id.ToString()[..8]}...";
            var ok = await AppServices.Service.VerifySnapshotAsync(id);
            StatusMessage = ok
                ? $"Verification PASSED: all objects and SHA-256 digests intact for {id.ToString()[..8]}."
                : $"Verification FAILED: corrupted or missing object detected in {id.ToString()[..8]}!";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Verification error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ExportPortableAsync()
    {
        if (SelectedSnapshot == null)
        {
            StatusMessage = "Select a snapshot to export first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(PortableDirectory))
        {
            StatusMessage = "Enter a destination folder for the portable snapshot bundle.";
            return;
        }

        IsBusy = true;
        try
        {
            var res = await AppServices.Service.ExportPortableSnapshotAsync(SelectedSnapshot.Snapshot.Id, PortableDirectory.Trim());
            PortableDirectory = res.ExportDirectory;
            StatusMessage = $"Portable bundle exported to {res.ExportDirectory}: {res.ExportedItemsCount} items ({AppServices.FormatBytes(res.ExportedBytes)}).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Export failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ImportPortableAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on Overview first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(PortableDirectory))
        {
            StatusMessage = "Specify the portable snapshot folder to import.";
            return;
        }

        IsBusy = true;
        try
        {
            var res = await AppServices.Service.ImportPortableSnapshotAsync(PortableDirectory.Trim());
            AppServices.NotifySessionStateChanged();
            StatusMessage = $"Imported snapshot {res.SnapshotId.ToString()[..8]}: {res.ImportedItemsCount} items verified ({AppServices.FormatBytes(res.ImportedBytes)}).";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Import failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task DeleteSelectedSnapshotAsync()
    {
        if (SelectedSnapshot == null)
        {
            StatusMessage = "Select a snapshot to delete.";
            return;
        }

        IsBusy = true;
        try
        {
            var id = SelectedSnapshot.Snapshot.Id;
            var gcCount = await AppServices.Service.DeleteSnapshotAsync(id, collectGarbage: true);
            AppServices.NotifySessionStateChanged();
            StatusMessage = $"Deleted snapshot {id.ToString()[..8]} and reclaimed {gcCount} unreferenced CAS object(s).";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Delete failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ApplyRetentionAsync()
    {
        var devId = SelectedSnapshot?.Snapshot.DeviceId ?? SelectedDeviceFilter?.DeviceId;
        if (!devId.HasValue)
        {
            StatusMessage = "Select a device filter or snapshot to apply retention policy to its device.";
            return;
        }

        IsBusy = true;
        try
        {
            var keep = Math.Max(1, AppServices.Settings.RetentionMaxSnapshots);
            var pruned = await AppServices.Service.ApplyRetentionPolicyAsync(devId.Value, keep);
            AppServices.NotifySessionStateChanged();
            StatusMessage = pruned > 0
                ? $"Retention policy (keep {keep}) pruned {pruned} older snapshot(s) and garbage-collected orphan objects."
                : $"Retention policy (keep {keep}): nothing to prune.";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Retention failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
