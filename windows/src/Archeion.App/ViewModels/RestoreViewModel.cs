using System.Collections.ObjectModel;
using Archeion.Contracts;
using Archeion.Domain.Entities;
using Archeion.RestoreEngine;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed record RestoreCandidateItem(
    BackupItemRecord Item,
    string LogicalPath,
    string Subtitle
);

public sealed class RestoreViewModel : BaseViewModel
{
    private SnapshotDisplayItem? _selectedSnapshot;
    private CategoryFilterOption? _selectedCategoryFilter;
    private EndpointDisplayItem? _selectedTargetEndpoint;
    private bool _restoreToDevice;
    private RestoreConflictAction _conflictAction = RestoreConflictAction.Skip;
    private string _destinationDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ArcheionRestored");
    private RestorePlan? _currentPlan;
    private string _planPreviewText = "Select a snapshot, choose destination & conflict strategy, and click Preview Restore Plan.";
    private string _statusMessage = "Ready";
    private string _progressText = "Idle";
    private double _progressPercent;
    private string _executionSummaryText = string.Empty;
    private bool _isBusy;

    public SnapshotDisplayItem? SelectedSnapshot
    {
        get => _selectedSnapshot;
        set
        {
            if (SetProperty(ref _selectedSnapshot, value) && value != null)
            {
                AppServices.SelectedSnapshotId = value.Snapshot.Id;
                _currentPlan = null;
            }
        }
    }

    public CategoryFilterOption? SelectedCategoryFilter { get => _selectedCategoryFilter; set => SetProperty(ref _selectedCategoryFilter, value); }
    public EndpointDisplayItem? SelectedTargetEndpoint { get => _selectedTargetEndpoint; set => SetProperty(ref _selectedTargetEndpoint, value); }
    public bool RestoreToDevice { get => _restoreToDevice; set => SetProperty(ref _restoreToDevice, value); }
    public RestoreConflictAction ConflictAction { get => _conflictAction; set => SetProperty(ref _conflictAction, value); }
    public string DestinationDirectory { get => _destinationDirectory; set => SetProperty(ref _destinationDirectory, value); }
    public string PlanPreviewText { get => _planPreviewText; set => SetProperty(ref _planPreviewText, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public string ProgressText { get => _progressText; set => SetProperty(ref _progressText, value); }
    public double ProgressPercent { get => _progressPercent; set => SetProperty(ref _progressPercent, value); }
    public string ExecutionSummaryText { get => _executionSummaryText; set => SetProperty(ref _executionSummaryText, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public ObservableCollection<SnapshotDisplayItem> Snapshots { get; } = new();
    public ObservableCollection<CategoryFilterOption> CategoryFilters { get; } = new();
    public ObservableCollection<RestoreCandidateItem> CandidateItems { get; } = new();
    public ObservableCollection<EndpointDisplayItem> TargetEndpoints { get; } = new();

    public RestoreViewModel()
    {
        CategoryFilters.Add(new CategoryFilterOption(null, "All Categories"));
        foreach (BackupCategory cat in Enum.GetValues<BackupCategory>())
        {
            CategoryFilters.Add(new CategoryFilterOption(cat, cat.ToString()));
        }
        _selectedCategoryFilter = CategoryFilters[0];
    }

    public async Task InitializeAsync()
    {
        Snapshots.Clear();
        CandidateItems.Clear();
        TargetEndpoints.Clear();
        _currentPlan = null;

        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on Overview first.";
            return;
        }

        var devices = await AppServices.Service.GetRegisteredDevicesAsync(includeArchived: true);
        var deviceLookup = devices.ToDictionary(d => d.Id, d => d.DisplayName);
        var snaps = await AppServices.Service.GetAllSnapshotsAsync();

        foreach (var s in snaps)
        {
            var devName = deviceLookup.TryGetValue(s.DeviceId, out var dn) ? dn : s.DeviceId.ToString()[..8];
            Snapshots.Add(new SnapshotDisplayItem(
                s,
                devName,
                $"{devName} • {s.CreatedAtUtc.LocalDateTime:yyyy-MM-dd HH:mm} ({s.TotalItems} items)",
                AppServices.FormatBytes(s.TotalBytes),
                s.VerificationStatus.ToString(),
                string.Empty));
        }

        var targetId = AppServices.SelectedSnapshotId;
        SelectedSnapshot = Snapshots.FirstOrDefault(x => x.Snapshot.Id == targetId) ?? Snapshots.FirstOrDefault();

        var discovered = await AppServices.Service.DiscoverDevicesAsync();
        if (!string.IsNullOrWhiteSpace(AppServices.Settings.LanBridgeHost))
        {
            var lanEp = await AppServices.Service.ProbeLanCompanionAsync(
                AppServices.Settings.LanBridgeHost,
                AppServices.Settings.LanBridgePort,
                AppServices.Settings.ClientId,
                AppServices.GetPairingToken(AppServices.Settings.LanBridgeHost));
            if (lanEp != null && !discovered.Any(d => d.EndpointIdentifier == lanEp.EndpointIdentifier))
            {
                discovered.Add(lanEp);
            }
        }

        foreach (var ep in discovered)
        {
            TargetEndpoints.Add(new EndpointDisplayItem(
                ep,
                $"{ep.Manufacturer} {ep.Model} ({ep.EndpointIdentifier})".Trim(),
                $"{ep.Transport} • {ep.State}",
                ep.CompanionReachable ? "Companion Ready" : "ADB Push Only"));
        }
        SelectedTargetEndpoint = TargetEndpoints.FirstOrDefault();

        await LoadCandidateItemsAsync();
    }

    public async Task LoadCandidateItemsAsync()
    {
        CandidateItems.Clear();
        if (SelectedSnapshot == null || AppServices.Service.CurrentSession == null) return;

        var items = await AppServices.Service.BrowseSnapshotItemsAsync(
            SelectedSnapshot.Snapshot.Id,
            SelectedCategoryFilter?.Category);

        foreach (var item in items)
        {
            CandidateItems.Add(new RestoreCandidateItem(
                item,
                item.LogicalPath,
                $"{item.Category} • {AppServices.FormatBytes(item.SizeBytes)} • {item.SourceProvider}"));
        }

        StatusMessage = $"Loaded {CandidateItems.Count} restorable item(s) from snapshot.";
    }

    public async Task PreviewPlanAsync(List<Guid> explicitlySelectedIds)
    {
        if (SelectedSnapshot == null)
        {
            StatusMessage = "Select a source snapshot first.";
            return;
        }

        var effectiveIds = ResolveTargetItemIds(explicitlySelectedIds);
        if (effectiveIds.Count == 0)
        {
            StatusMessage = "No items match the current selection/filter.";
            return;
        }

        if (RestoreToDevice)
        {
            if (SelectedTargetEndpoint == null)
            {
                StatusMessage = "No connected Android target endpoint found.";
                return;
            }

            PlanPreviewText =
                $"Target Mode: Restore to Connected Android Device ({SelectedTargetEndpoint.Title})\n" +
                $"Items Selected: {effectiveIds.Count}\n" +
                $"Conflict Policy: {ConflictAction}\n" +
                $"Behavior:\n" +
                $"• Contacts (.vcf) & Calendar (.ics): imported directly into Android Contacts/Calendar (duplicate-aware).\n" +
                $"• Photos, Documents, Downloads, Audio, Videos, SAF Files: restored safely to /sdcard/Download/Archeion_Restored/ via Companion MediaStore or ADB push (never overwriting private app sandboxes).";
            StatusMessage = $"Device restore preview ready for {effectiveIds.Count} item(s).";
            return;
        }

        if (string.IsNullOrWhiteSpace(DestinationDirectory))
        {
            StatusMessage = "Enter a valid local Windows destination directory.";
            return;
        }

        _currentPlan = await AppServices.Service.BuildRestorePlanAsync(
            SelectedSnapshot.Snapshot.Id,
            effectiveIds,
            DestinationDirectory.Trim(),
            ConflictAction);

        var conflicts = _currentPlan.Items.Count(i => i.ExistsAtDestination);
        var fresh = _currentPlan.Items.Count - conflicts;
        var totalBytes = _currentPlan.Items.Sum(i => i.Item.SizeBytes);

        PlanPreviewText =
            $"Target Mode: Local Windows Folder ({_currentPlan.DestinationDirectory})\n" +
            $"Total Items: {_currentPlan.Items.Count} ({AppServices.FormatBytes(totalBytes)})\n" +
            $"New Files: {fresh} • Existing Destination Conflicts: {conflicts}\n" +
            $"Conflict Policy: {_currentPlan.ConflictAction}";

        StatusMessage = $"Local restore plan built: {_currentPlan.Items.Count} items ({conflicts} existing conflict(s)).";
    }

    public async Task ExecuteRestoreAsync(List<Guid> explicitlySelectedIds, Action onProgressTick)
    {
        if (IsBusy || SelectedSnapshot == null) return;
        IsBusy = true;
        ExecutionSummaryText = string.Empty;
        ProgressPercent = 0;

        try
        {
            var effectiveIds = ResolveTargetItemIds(explicitlySelectedIds);
            if (effectiveIds.Count == 0)
            {
                StatusMessage = "No items selected to restore.";
                return;
            }

            if (RestoreToDevice)
            {
                if (SelectedTargetEndpoint == null)
                {
                    StatusMessage = "Select a connected Android target device.";
                    return;
                }

                var ep = SelectedTargetEndpoint.Endpoint;
                var hostKey = ep.Host ?? "127.0.0.1";
                var token = AppServices.GetPairingToken(hostKey) ?? AppServices.GetPairingToken(ep.EndpointIdentifier);

                var progress = new Progress<RestoreProgressReport>(p =>
                {
                    ProgressText = $"{p.CurrentItemName} ({p.ProcessedItems}/{Math.Max(1, p.TotalItems)})";
                    ProgressPercent = p.TotalItems > 0 ? Math.Min(100.0, (p.ProcessedItems * 100.0) / p.TotalItems) : 0;
                    onProgressTick();
                });

                var res = await AppServices.Service.ExecuteDeviceRestoreAsync(
                    SelectedSnapshot.Snapshot.Id,
                    effectiveIds,
                    ep,
                    ConflictAction,
                    AppServices.Settings.ClientId,
                    token,
                    progress);

                ProgressPercent = 100;
                ProgressText = res.Success ? "Completed" : "Completed with warnings";
                ExecutionSummaryText =
                    $"Device Restore Summary:\n" +
                    $"Restored: {res.RestoredItems} • Skipped: {res.SkippedItems} • Failed: {res.FailedItems}\n" +
                    $"{res.Message}";
                StatusMessage = res.Message;
            }
            else
            {
                if (_currentPlan == null ||
                    _currentPlan.SourceSnapshotId != SelectedSnapshot.Snapshot.Id ||
                    !string.Equals(_currentPlan.DestinationDirectory, DestinationDirectory.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    _currentPlan.ConflictAction != ConflictAction)
                {
                    _currentPlan = await AppServices.Service.BuildRestorePlanAsync(
                        SelectedSnapshot.Snapshot.Id,
                        effectiveIds,
                        DestinationDirectory.Trim(),
                        ConflictAction);
                }

                var progress = new Progress<RestoreProgressReport>(p =>
                {
                    ProgressText = $"{p.CurrentItemName} ({p.ProcessedItems}/{Math.Max(1, p.TotalItems)})";
                    ProgressPercent = p.TotalItems > 0 ? Math.Min(100.0, (p.ProcessedItems * 100.0) / p.TotalItems) : 0;
                    onProgressTick();
                });

                var result = await AppServices.Service.ExecuteRestoreAsync(_currentPlan, progress);
                ProgressPercent = 100;
                ProgressText = result.FailedCount == 0 ? "Completed" : "Completed with errors";
                ExecutionSummaryText =
                    $"Local Restore Summary ({_currentPlan.DestinationDirectory}):\n" +
                    $"Total: {result.TotalItems} • Restored: {result.RestoredCount} • Skipped: {result.SkippedCount} • Failed: {result.FailedCount}\n" +
                    $"Bytes Written: {AppServices.FormatBytes(result.RestoredBytes)}" +
                    (result.Errors.Count > 0 ? $"\nErrors: {string.Join(" | ", result.Errors.Take(5))}" : string.Empty);

                StatusMessage = $"Restored {result.RestoredCount} file(s), skipped {result.SkippedCount}, failed {result.FailedCount}.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Restore failed: {ex.Message}";
            ProgressText = "Error";
        }
        finally
        {
            IsBusy = false;
            onProgressTick();
        }
    }

    private List<Guid> ResolveTargetItemIds(List<Guid> explicitlySelectedIds)
    {
        if (explicitlySelectedIds.Count > 0) return explicitlySelectedIds;
        return CandidateItems.Select(c => c.Item.Id).ToList();
    }
}
