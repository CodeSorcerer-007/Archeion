using System.Collections.ObjectModel;
using Archeion.Contracts;
using Archeion.SnapshotComparison;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed record DiffDisplayItem(
    SnapshotItemDiff Diff,
    string ChangeLabel,
    string LogicalPath,
    string DetailText
);

public sealed record ChangeTypeFilterOption(
    ChangeType? Type,
    string Label
);

public sealed class CompareViewModel : BaseViewModel
{
    private SnapshotDisplayItem? _baseSnapshot;
    private SnapshotDisplayItem? _targetSnapshot;
    private ChangeTypeFilterOption? _selectedChangeFilter;
    private DiffDisplayItem? _selectedDiffItem;
    private SnapshotDiffResult? _lastDiffResult;
    private string _summaryText = "Select a baseline snapshot and a target snapshot, then click Compare Snapshots.";
    private string _statusMessage = "Ready";

    public SnapshotDisplayItem? BaseSnapshot { get => _baseSnapshot; set => SetProperty(ref _baseSnapshot, value); }
    public SnapshotDisplayItem? TargetSnapshot { get => _targetSnapshot; set => SetProperty(ref _targetSnapshot, value); }
    public ChangeTypeFilterOption? SelectedChangeFilter { get => _selectedChangeFilter; set => SetProperty(ref _selectedChangeFilter, value); }
    public DiffDisplayItem? SelectedDiffItem { get => _selectedDiffItem; set => SetProperty(ref _selectedDiffItem, value); }
    public string SummaryText { get => _summaryText; set => SetProperty(ref _summaryText, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }

    public ObservableCollection<SnapshotDisplayItem> Snapshots { get; } = new();
    public ObservableCollection<ChangeTypeFilterOption> ChangeFilters { get; } = new();
    public ObservableCollection<DiffDisplayItem> DiffItems { get; } = new();

    public CompareViewModel()
    {
        ChangeFilters.Add(new ChangeTypeFilterOption(null, "All Changes"));
        ChangeFilters.Add(new ChangeTypeFilterOption(ChangeType.Added, "Added"));
        ChangeFilters.Add(new ChangeTypeFilterOption(ChangeType.Modified, "Modified"));
        ChangeFilters.Add(new ChangeTypeFilterOption(ChangeType.RemovedFromSource, "Removed"));
        ChangeFilters.Add(new ChangeTypeFilterOption(ChangeType.Renamed, "Renamed"));
        ChangeFilters.Add(new ChangeTypeFilterOption(ChangeType.Unchanged, "Unchanged"));
        _selectedChangeFilter = ChangeFilters[0];
    }

    public async Task InitializeAsync()
    {
        Snapshots.Clear();
        DiffItems.Clear();
        _lastDiffResult = null;

        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on Overview first.";
            return;
        }

        var devices = await AppServices.Service.GetRegisteredDevicesAsync(includeArchived: true);
        var deviceLookup = devices.ToDictionary(d => d.Id, d => d.DisplayName);
        var list = await AppServices.Service.GetAllSnapshotsAsync();

        foreach (var s in list)
        {
            var devName = deviceLookup.TryGetValue(s.DeviceId, out var dn) ? dn : s.DeviceId.ToString()[..8];
            Snapshots.Add(new SnapshotDisplayItem(
                s,
                devName,
                $"{devName} • {s.CreatedAtUtc.LocalDateTime:yyyy-MM-dd HH:mm:ss} ({s.TotalItems} items)",
                AppServices.FormatBytes(s.TotalBytes),
                s.VerificationStatus.ToString(),
                string.Empty));
        }

        if (Snapshots.Count >= 2)
        {
            TargetSnapshot = Snapshots[0];
            BaseSnapshot = Snapshots[1];
            await CompareAsync();
        }
        else if (Snapshots.Count == 1)
        {
            TargetSnapshot = Snapshots[0];
            BaseSnapshot = Snapshots[0];
            StatusMessage = "Create at least 2 snapshots to see changes across backups.";
        }
        else
        {
            StatusMessage = "No snapshots found yet.";
        }
    }

    public async Task CompareAsync()
    {
        if (BaseSnapshot == null || TargetSnapshot == null)
        {
            StatusMessage = "Select both a baseline snapshot and a target snapshot.";
            return;
        }

        _lastDiffResult = await AppServices.Service.CompareSnapshotsAsync(BaseSnapshot.Snapshot.Id, TargetSnapshot.Snapshot.Id);
        SummaryText =
            $"Added: {_lastDiffResult.AddedCount} ({AppServices.FormatBytes(_lastDiffResult.AddedBytes)})  •  " +
            $"Modified: {_lastDiffResult.ModifiedCount} ({AppServices.FormatBytes(_lastDiffResult.ModifiedBytes)})  •  " +
            $"Removed: {_lastDiffResult.RemovedCount} ({AppServices.FormatBytes(_lastDiffResult.RemovedBytes)})  •  " +
            $"Renamed: {_lastDiffResult.RenamedCount}  •  Unchanged: {_lastDiffResult.UnchangedCount}";

        ApplyDiffFilter();
        StatusMessage = $"Compared {BaseSnapshot.Title} -> {TargetSnapshot.Title}.";
    }

    public void ApplyDiffFilter()
    {
        DiffItems.Clear();
        if (_lastDiffResult == null) return;

        var filter = SelectedChangeFilter?.Type;
        var filtered = _lastDiffResult.ItemDifferences
            .Where(d => !filter.HasValue || d.ChangeType == filter.Value)
            .OrderBy(d => d.ChangeType == ChangeType.Unchanged ? 99 : (int)d.ChangeType)
            .ThenBy(d => d.LogicalPath);

        foreach (var d in filtered)
        {
            var baseSize = d.BaseItem != null ? AppServices.FormatBytes(d.BaseItem.SizeBytes) : "—";
            var targetSize = d.TargetItem != null ? AppServices.FormatBytes(d.TargetItem.SizeBytes) : "—";
            var extra = d.ChangeType == ChangeType.Renamed && d.BaseItem != null
                ? $"From {d.BaseItem.LogicalPath} • "
                : string.Empty;

            DiffItems.Add(new DiffDisplayItem(
                d,
                d.ChangeType.ToString(),
                d.LogicalPath,
                $"{extra}{d.Category} • Base: {baseSize} -> Target: {targetSize}"));
        }
    }

    public async Task ExportSelectedDiffVersionAsync(bool fromTarget)
    {
        if (SelectedDiffItem == null)
        {
            StatusMessage = "Select a diff item row first.";
            return;
        }

        var item = fromTarget ? SelectedDiffItem.Diff.TargetItem : SelectedDiffItem.Diff.BaseItem;
        var snapId = fromTarget ? TargetSnapshot?.Snapshot.Id : BaseSnapshot?.Snapshot.Id;

        if (item == null || !snapId.HasValue)
        {
            StatusMessage = fromTarget
                ? "Target snapshot does not contain this item (it was removed)."
                : "Baseline snapshot does not contain this item (it was newly added).";
            return;
        }

        var fileName = Path.GetFileName(item.LogicalPath.Replace('/', Path.DirectorySeparatorChar));
        var dest = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            $"{(fromTarget ? "target" : "base")}_{fileName}");

        await AppServices.Service.ExportItemToFileAsync(snapId.Value, item.Id, dest);
        StatusMessage = $"Exported {(fromTarget ? "target" : "baseline")} version to {dest}";
    }
}
