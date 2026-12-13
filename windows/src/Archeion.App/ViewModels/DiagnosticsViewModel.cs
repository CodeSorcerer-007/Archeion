using System.Collections.ObjectModel;
using Archeion.Persistence;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed record JobEventDisplayItem(
    string Header,
    string Detail
);

public sealed class DiagnosticsViewModel : BaseViewModel
{
    private string _integritySummary = "Run an Integrity Scan to verify every CAS object stored in this vault.";
    private string _connectivitySummary = "Click Test ADB & Bridge to verify live platform-tools and Android Companion reachability.";
    private string _statusMessage = "Ready";
    private string _bundleExportDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    public string IntegritySummary { get => _integritySummary; set => SetProperty(ref _integritySummary, value); }
    public string ConnectivitySummary { get => _connectivitySummary; set => SetProperty(ref _connectivitySummary, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public string BundleExportDir { get => _bundleExportDir; set => SetProperty(ref _bundleExportDir, value); }

    public ObservableCollection<string> Discrepancies { get; } = new();
    public ObservableCollection<JobEventDisplayItem> JobEvents { get; } = new();

    public async Task RefreshEventsAsync()
    {
        JobEvents.Clear();
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on Overview to inspect vault job history and run integrity scans.";
            return;
        }

        var events = await AppServices.Service.GetJobEventsAsync(100);
        foreach (var ev in events)
        {
            JobEvents.Add(new JobEventDisplayItem(
                $"{ev.CreatedAtUtc.LocalDateTime:yyyy-MM-dd HH:mm:ss} • {ev.JobType} [{ev.Status}]",
                $"{ev.Message} ({ev.TotalItems} items, {AppServices.FormatBytes(ev.TotalBytes)})"));
        }
    }

    public async Task RunIntegrityScanAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on Overview first.";
            return;
        }

        Discrepancies.Clear();
        StatusMessage = "Running full SHA-256 & AEAD integrity scan across tracked CAS objects...";
        var scan = await AppServices.Service.RunIntegrityScanAsync();

        IntegritySummary =
            $"Scanned at {scan.ScannedAtUtc.LocalDateTime:yyyy-MM-dd HH:mm:ss}\n" +
            $"Total Checked: {scan.TotalObjectsChecked} • Intact: {scan.IntactObjectsCount} • " +
            $"Corrupted: {scan.CorruptedObjectsCount} • Missing: {scan.MissingObjectsCount}";

        foreach (var d in scan.Discrepancies)
        {
            Discrepancies.Add(d);
        }

        StatusMessage = scan.CorruptedObjectsCount == 0 && scan.MissingObjectsCount == 0
            ? $"Integrity scan passed cleanly ({scan.IntactObjectsCount} objects intact)."
            : $"Integrity issues detected: {scan.CorruptedObjectsCount} corrupted, {scan.MissingObjectsCount} missing.";
        await RefreshEventsAsync();
    }

    public async Task CleanupStagingAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open a vault first.";
            return;
        }

        var count = await AppServices.Service.CleanupStagingAsync("*");
        StatusMessage = $"Cleaned up {count} orphan staging file(s)/folder(s).";
        await RefreshEventsAsync();
    }

    public async Task RunGarbageCollectionAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open a vault first.";
            return;
        }

        var count = await AppServices.Service.CleanupGarbageObjectsAsync();
        AppServices.NotifySessionStateChanged();
        StatusMessage = $"Garbage collection deleted {count} unreferenced CAS object(s).";
        await RefreshEventsAsync();
    }

    public async Task TestConnectivityAsync()
    {
        AppServices.ApplyAdbOverride();
        var adb = AppServices.Service.AdbClient;
        var adbPath = adb.AdbPath;
        var endpoints = await AppServices.Service.DiscoverDevicesAsync();

        ConnectivitySummary =
            $"ADB Binary: {adbPath ?? "Not Found"}\n" +
            $"ADB Available: {(adb.IsAdbAvailable() ? "Yes" : "No")}\n" +
            $"Live Discovered Endpoints: {endpoints.Count}\n" +
            string.Join("\n", endpoints.Select(e => $"• {e.EndpointIdentifier} [{e.State}] Companion={(e.CompanionReachable ? "Reachable" : "Unavailable")} — {e.StatusMessage}"));

        StatusMessage = $"Connectivity probe complete ({endpoints.Count} endpoint(s)).";
    }

    public async Task ExportDiagnosticBundleAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open a vault first before exporting diagnostic bundle.";
            return;
        }

        var path = await AppServices.Service.ExportDiagnosticBundleAsync(BundleExportDir.Trim());
        StatusMessage = $"Sanitized diagnostic bundle exported to: {path}";
    }
}
