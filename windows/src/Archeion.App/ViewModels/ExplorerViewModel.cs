using System.Collections.ObjectModel;
using System.Text;
using Archeion.Contracts;
using Archeion.Domain.Entities;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed record ExplorerItemDisplay(
    BackupItemRecord Item,
    string LogicalPath,
    string Subtitle,
    string HashShort
);

public sealed record CategoryFilterOption(
    BackupCategory? Category,
    string Label
);

public sealed class ExplorerViewModel : BaseViewModel
{
    private SnapshotDisplayItem? _selectedSnapshot;
    private CategoryFilterOption? _selectedCategoryFilter;
    private ExplorerItemDisplay? _selectedItem;
    private string _searchQuery = string.Empty;
    private string _exportDestinationPath = string.Empty;
    private string _inspectorText = "Select any snapshot item to inspect SHA-256 provenance and preview contents.";
    private string _previewText = string.Empty;
    private byte[]? _previewImageBytes;
    private string _statusMessage = "Ready";

    public SnapshotDisplayItem? SelectedSnapshot
    {
        get => _selectedSnapshot;
        set
        {
            if (SetProperty(ref _selectedSnapshot, value) && value != null)
            {
                AppServices.SelectedSnapshotId = value.Snapshot.Id;
            }
        }
    }

    public CategoryFilterOption? SelectedCategoryFilter { get => _selectedCategoryFilter; set => SetProperty(ref _selectedCategoryFilter, value); }
    public ExplorerItemDisplay? SelectedItem { get => _selectedItem; set => SetProperty(ref _selectedItem, value); }
    public string SearchQuery { get => _searchQuery; set => SetProperty(ref _searchQuery, value); }
    public string ExportDestinationPath { get => _exportDestinationPath; set => SetProperty(ref _exportDestinationPath, value); }
    public string InspectorText { get => _inspectorText; set => SetProperty(ref _inspectorText, value); }
    public string PreviewText { get => _previewText; set => SetProperty(ref _previewText, value); }
    public byte[]? PreviewImageBytes { get => _previewImageBytes; set => SetProperty(ref _previewImageBytes, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }

    public ObservableCollection<SnapshotDisplayItem> Snapshots { get; } = new();
    public ObservableCollection<CategoryFilterOption> CategoryFilters { get; } = new();
    public ObservableCollection<ExplorerItemDisplay> Items { get; } = new();

    public ExplorerViewModel()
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
        Items.Clear();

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

        if (SelectedSnapshot != null)
        {
            await LoadItemsAsync();
        }
        else
        {
            StatusMessage = "No snapshots found in vault yet. Run a backup in Backup Studio first.";
        }
    }

    public async Task LoadItemsAsync()
    {
        Items.Clear();
        PreviewText = string.Empty;
        PreviewImageBytes = null;
        InspectorText = "Select any snapshot item to inspect SHA-256 provenance and preview contents.";

        if (SelectedSnapshot == null || AppServices.Service.CurrentSession == null) return;

        var items = await AppServices.Service.BrowseSnapshotItemsAsync(
            SelectedSnapshot.Snapshot.Id,
            SelectedCategoryFilter?.Category,
            string.IsNullOrWhiteSpace(SearchQuery) ? null : SearchQuery.Trim());

        foreach (var item in items)
        {
            var hashShort = item.Sha256.Length > 12 ? item.Sha256[..12] + "..." : item.Sha256;
            Items.Add(new ExplorerItemDisplay(
                item,
                item.LogicalPath,
                $"{item.Category} • {AppServices.FormatBytes(item.SizeBytes)} • {item.SourceProvider}",
                hashShort));
        }

        StatusMessage = $"Showing {Items.Count} item(s) in offline Backup Explorer.";
        if (Items.Count > 0)
        {
            await SelectAndPreviewItemAsync(Items[0]);
        }
    }

    public async Task SelectAndPreviewItemAsync(ExplorerItemDisplay? itemDisplay)
    {
        SelectedItem = itemDisplay;
        PreviewText = string.Empty;
        PreviewImageBytes = null;

        if (itemDisplay == null || SelectedSnapshot == null)
        {
            InspectorText = "Select an item to inspect provenance.";
            return;
        }

        var item = itemDisplay.Item;
        InspectorText =
            $"Logical Path: {item.LogicalPath}\n" +
            $"Category: {item.Category}\n" +
            $"Exact Size: {item.SizeBytes:N0} bytes ({AppServices.FormatBytes(item.SizeBytes)})\n" +
            $"SHA-256: {item.Sha256}\n" +
            $"CAS Object ID: {item.ObjectId}\n" +
            $"Source Provider: {item.SourceProvider}\n" +
            $"Modified UTC: {(item.LastModifiedUtc.HasValue ? item.LastModifiedUtc.Value.ToString("yyyy-MM-dd HH:mm:ss 'UTC'") : "Unknown")}";

        var defaultName = Path.GetFileName(item.LogicalPath.Replace('/', Path.DirectorySeparatorChar));
        ExportDestinationPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            string.IsNullOrWhiteSpace(defaultName) ? "exported_item.bin" : defaultName);

        try
        {
            var bytes = await AppServices.Service.ReadItemPreviewBytesAsync(SelectedSnapshot.Snapshot.Id, item.Id, 262144);
            var ext = Path.GetExtension(item.LogicalPath).ToLowerInvariant();
            if (IsImageExtension(ext))
            {
                PreviewImageBytes = bytes;
                PreviewText = $"Image preview loaded ({AppServices.FormatBytes(bytes.Length)}).";
            }
            else if (IsTextExtension(ext) || LooksLikeUtf8Text(bytes))
            {
                PreviewText = Encoding.UTF8.GetString(bytes);
            }
            else
            {
                var hexPrefix = BitConverter.ToString(bytes.Take(64).ToArray()).Replace("-", " ");
                PreviewText = $"Binary CAS payload ({item.SizeBytes:N0} bytes).\nFirst 64 bytes (hex):\n{hexPrefix}\n\nUse Export Selected Item to extract the full file.";
            }
        }
        catch (Exception ex)
        {
            PreviewText = $"Preview unavailable: {ex.Message}";
        }
    }

    public async Task ExportSelectedItemAsync()
    {
        if (SelectedSnapshot == null || SelectedItem == null)
        {
            StatusMessage = "Select an item to export first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(ExportDestinationPath))
        {
            StatusMessage = "Specify a valid export destination file path.";
            return;
        }

        try
        {
            var ok = await AppServices.Service.ExportItemToFileAsync(
                SelectedSnapshot.Snapshot.Id,
                SelectedItem.Item.Id,
                ExportDestinationPath.Trim());
            StatusMessage = ok
                ? $"Exported and SHA-256 verified to {ExportDestinationPath.Trim()}"
                : "Export failed.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Export error: {ex.Message}";
        }
    }

    private static bool IsImageExtension(string ext) =>
        ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp";

    private static bool IsTextExtension(string ext) =>
        ext is ".json" or ".txt" or ".vcf" or ".ics" or ".xml" or ".csv" or ".md" or ".log" or ".yaml" or ".yml";

    private static bool LooksLikeUtf8Text(byte[] bytes)
    {
        if (bytes.Length == 0) return true;
        int controlCount = 0;
        var sampleLen = Math.Min(bytes.Length, 512);
        for (int i = 0; i < sampleLen; i++)
        {
            byte b = bytes[i];
            if (b == 0) return false;
            if (b < 0x09 || (b > 0x0D && b < 0x20)) controlCount++;
        }
        return controlCount <= sampleLen / 20;
    }
}
