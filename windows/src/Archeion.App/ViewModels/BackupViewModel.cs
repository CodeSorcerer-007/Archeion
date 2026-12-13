using System.Collections.ObjectModel;
using System.Diagnostics;
using Archeion.Application;
using Archeion.BackupEngine;
using Archeion.Contracts;
using Archeion.DeviceDiscovery;
using Archeion.Domain.Entities;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed record CategoryOptionItem(
    BackupCategory Category,
    string DisplayName,
    string ScopeNote
);

public sealed class BackupViewModel : BaseViewModel
{
    private CancellationTokenSource? _backupCts;
    private EndpointDisplayItem? _selectedEndpointItem;
    private BackupTransportMode _transportMode = BackupTransportMode.Auto;
    private string _customFoldersText = string.Empty;
    private string _exclusionsText = "*.tmp, */.thumbnails/*";
    private string _planSummaryText = "Select backup categories and click Build Plan Preview.";
    private string _capabilityWarningText = "Tip: Audit permissions on the Devices tab or click Probe Permissions to verify live category availability.";
    private string _progressStageText = "Idle";
    private string _progressDetailText = "No transfer active";
    private double _progressPercent;
    private string _throughputText = string.Empty;
    private string _statusMessage = "Ready";
    private string _resultSummaryText = string.Empty;
    private Guid? _lastCreatedSnapshotId;
    private bool _isBackupRunning;

    public EndpointDisplayItem? SelectedEndpointItem { get => _selectedEndpointItem; set => SetProperty(ref _selectedEndpointItem, value); }
    public BackupTransportMode TransportMode { get => _transportMode; set => SetProperty(ref _transportMode, value); }
    public string CustomFoldersText { get => _customFoldersText; set => SetProperty(ref _customFoldersText, value); }
    public string ExclusionsText { get => _exclusionsText; set => SetProperty(ref _exclusionsText, value); }
    public string PlanSummaryText { get => _planSummaryText; set => SetProperty(ref _planSummaryText, value); }
    public string CapabilityWarningText { get => _capabilityWarningText; set => SetProperty(ref _capabilityWarningText, value); }
    public string ProgressStageText { get => _progressStageText; set => SetProperty(ref _progressStageText, value); }
    public string ProgressDetailText { get => _progressDetailText; set => SetProperty(ref _progressDetailText, value); }
    public double ProgressPercent { get => _progressPercent; set => SetProperty(ref _progressPercent, value); }
    public string ThroughputText { get => _throughputText; set => SetProperty(ref _throughputText, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public string ResultSummaryText { get => _resultSummaryText; set => SetProperty(ref _resultSummaryText, value); }
    public Guid? LastCreatedSnapshotId { get => _lastCreatedSnapshotId; private set => SetProperty(ref _lastCreatedSnapshotId, value); }
    public bool IsBackupRunning { get => _isBackupRunning; set => SetProperty(ref _isBackupRunning, value); }

    public ObservableCollection<EndpointDisplayItem> Endpoints { get; } = new();
    public ObservableCollection<string> Warnings { get; } = new();

    public async Task InitializeAsync()
    {
        Endpoints.Clear();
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
            Endpoints.Add(new EndpointDisplayItem(
                ep,
                $"{ep.Manufacturer} {ep.Model} ({ep.EndpointIdentifier})".Trim(),
                $"{ep.Transport} • {ep.State}",
                ep.CompanionReachable ? "Companion Ready" : "ADB Fallback"));
        }

        if (AppServices.SelectedEndpoint != null)
        {
            SelectedEndpointItem = Endpoints.FirstOrDefault(e => e.Endpoint.EndpointIdentifier == AppServices.SelectedEndpoint.EndpointIdentifier);
        }
        SelectedEndpointItem ??= Endpoints.FirstOrDefault();

        // Auto-backup on connect if enabled & not already triggered for this serial
        if (AppServices.Settings.AutoBackupOnConnect &&
            AppServices.Service.CurrentSession != null &&
            SelectedEndpointItem?.Endpoint is { State: DeviceState.Connected, Serial: not null } connectedEp &&
            !AppServices.AutoBackupTriggeredSerials.Contains(connectedEp.Serial))
        {
            AppServices.AutoBackupTriggeredSerials.Add(connectedEp.Serial);
            StatusMessage = $"Auto-backup on connect ready for {connectedEp.Model}.";
        }
    }

    public async Task ProbePermissionsAsync(List<BackupCategory> selectedCategories)
    {
        var ep = SelectedEndpointItem?.Endpoint;
        if (ep == null)
        {
            CapabilityWarningText = "No endpoint selected. Scan Devices first.";
            return;
        }

        if (AppServices.Service.CurrentSession == null)
        {
            CapabilityWarningText = "Open or create a vault on Overview first.";
            return;
        }

        var device = await AppServices.Service.RegisterDeviceFromEndpointAsync(ep);
        var hostKey = ep.Host ?? "127.0.0.1";
        var token = AppServices.GetPairingToken(hostKey) ?? AppServices.GetPairingToken(ep.EndpointIdentifier);
        var perms = await AppServices.Service.ProbeLivePermissionsAsync(ep, AppServices.Settings.ClientId, token);
        var assessment = await AppServices.Service.AuditDeviceCapabilitiesAsync(device.Id, perms);

        var blockedOrMissing = selectedCategories
            .Select(c => assessment.CategoryCapabilities.TryGetValue(c, out var r) ? r : null)
            .Where(r => r != null && (r.Status == CapabilityStatus.PermissionDenied || r.Status == CapabilityStatus.NotTested || r.Status == CapabilityStatus.BlockedByOS || r.Status == CapabilityStatus.NotInstalled))
            .Select(r => $"{r!.Category}: {r.Status} ({r.Reason})")
            .ToList();

        CapabilityWarningText = blockedOrMissing.Count == 0
            ? $"All {selectedCategories.Count} selected category(ies) are ready for backup."
            : "Attention: " + string.Join("; ", blockedOrMissing);
    }

    public async Task BuildPlanPreviewAsync(List<BackupCategory> categories)
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on the Overview tab first.";
            return;
        }

        var ep = SelectedEndpointItem?.Endpoint;
        if (ep == null)
        {
            StatusMessage = "Select a connected Android endpoint first.";
            return;
        }

        if (categories.Count == 0)
        {
            StatusMessage = "Select at least one backup category.";
            return;
        }

        var device = await AppServices.Service.RegisterDeviceFromEndpointAsync(ep);
        AppServices.SelectedDevice = device;

        var customFolders = ParseCommaSeparated(CustomFoldersText);
        var exclusions = ParseCommaSeparated(ExclusionsText);
        var plan = await AppServices.Service.CreateBackupPlanAsync(device.Id, categories, customFolders, exclusions);

        PlanSummaryText =
            $"Plan ID: {plan.PlanId.ToString()[..8]} • Target Device: {device.DisplayName}\n" +
            $"Categories ({plan.SelectedCategories.Count}): {string.Join(", ", plan.SelectedCategories)}\n" +
            $"Baseline Parent Snapshot: {(plan.ParentSnapshotId.HasValue ? plan.ParentSnapshotId.Value.ToString()[..8] : "None (First Snapshot)")}\n" +
            $"Custom Folders: {(customFolders.Count == 0 ? "None" : string.Join(", ", customFolders))}\n" +
            $"Exclusions: {(exclusions.Count == 0 ? "None" : string.Join(", ", exclusions))}";

        await ProbePermissionsAsync(categories);
        StatusMessage = "Backup plan ready. Click Start Backup Now to stream & verify.";
    }

    public async Task StartBackupAsync(List<BackupCategory> categories, Action onProgressTick)
    {
        if (IsBackupRunning) return;
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on Overview first.";
            return;
        }

        var ep = SelectedEndpointItem?.Endpoint;
        if (ep == null)
        {
            StatusMessage = "Select a connected Android endpoint first.";
            return;
        }

        if (categories.Count == 0)
        {
            StatusMessage = "Select at least one backup category.";
            return;
        }

        IsBackupRunning = true;
        Warnings.Clear();
        ResultSummaryText = string.Empty;
        ProgressPercent = 0;
        ThroughputText = "Starting...";
        StatusMessage = "Resolving device & initiating backup pipeline...";

        _backupCts?.Dispose();
        _backupCts = new CancellationTokenSource();
        var sw = Stopwatch.StartNew();

        try
        {
            var device = await AppServices.Service.RegisterDeviceFromEndpointAsync(ep, _backupCts.Token);
            AppServices.SelectedDevice = device;

            var customFolders = ParseCommaSeparated(CustomFoldersText);
            var exclusions = ParseCommaSeparated(ExclusionsText);
            var hostKey = ep.Host ?? "127.0.0.1";
            var token = AppServices.GetPairingToken(hostKey) ?? AppServices.GetPairingToken(ep.EndpointIdentifier);

            var progress = new Progress<BackupProgressReport>(report =>
            {
                ProgressStageText = $"{report.CurrentStage} ({report.CurrentCategory})";
                ProgressDetailText = $"{report.CurrentItemName} • Item {report.ProcessedItems}/{Math.Max(1, report.TotalItems)}";
                ProgressPercent = report.TotalItems > 0 ? Math.Min(100.0, (report.ProcessedItems * 100.0) / report.TotalItems) : 0;
                var sec = Math.Max(0.1, sw.Elapsed.TotalSeconds);
                var mbPerSec = (report.ProcessedBytes / (1024.0 * 1024.0)) / sec;
                ThroughputText = $"{AppServices.FormatBytes(report.ProcessedBytes)} transferred ({mbPerSec:F2} MB/s)";
                onProgressTick();
            });

            var snapshot = await AppServices.Service.ExecuteDeviceBackupAsync(
                device.Id,
                ep,
                categories,
                TransportMode,
                customFolders,
                exclusions,
                AppServices.Settings.ClientId,
                token,
                progress,
                _backupCts.Token);

            sw.Stop();
            LastCreatedSnapshotId = snapshot.Id;
            AppServices.SelectedSnapshotId = snapshot.Id;
            ProgressPercent = 100;
            ProgressStageText = snapshot.State.ToString();

            var mbpsFinal = (snapshot.TotalBytes / (1024.0 * 1024.0)) / Math.Max(0.1, sw.Elapsed.TotalSeconds);
            ThroughputText = $"{AppServices.FormatBytes(snapshot.TotalBytes)} total in {sw.Elapsed.TotalSeconds:F1}s ({mbpsFinal:F2} MB/s)";
            StatusMessage = $"Backup {snapshot.State}: {snapshot.TotalItems} item(s), verification: {snapshot.VerificationStatus}.";

            ResultSummaryText =
                $"Snapshot ID: {snapshot.Id}\n" +
                $"State: {snapshot.State} • Verification: {snapshot.VerificationStatus}\n" +
                $"Items Captured: {snapshot.TotalItems} • Logical Size: {AppServices.FormatBytes(snapshot.TotalBytes)}\n" +
                $"Categories: {string.Join(", ", snapshot.IncludedCategories)}";

            foreach (var w in snapshot.Warnings)
            {
                Warnings.Add(w);
            }

            AppServices.NotifySessionStateChanged();
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Backup cancelled cleanly by user. Partial staging objects will be cleaned up.";
            await AppServices.Service.CleanupStagingAsync("*");
            ProgressStageText = "Cancelled";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Backup error: {ex.Message}";
            ProgressStageText = "Error";
        }
        finally
        {
            IsBackupRunning = false;
            onProgressTick();
        }
    }

    public async Task CancelBackupAsync()
    {
        if (!IsBackupRunning || _backupCts == null) return;
        StatusMessage = "Cancelling active backup stream...";
        _backupCts.Cancel();
        await Task.CompletedTask;
    }

    private static List<string> ParseCommaSeparated(string raw) =>
        raw.Split(new[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
           .Distinct(StringComparer.OrdinalIgnoreCase)
           .ToList();
}
