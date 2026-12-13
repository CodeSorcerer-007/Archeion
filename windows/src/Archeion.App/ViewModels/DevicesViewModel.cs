using System.Collections.ObjectModel;
using Archeion.Contracts;
using Archeion.DeviceDiscovery;
using Archeion.Domain.Entities;
using Archeion_App.Services;

namespace Archeion_App.ViewModels;

public sealed record EndpointDisplayItem(
    DiscoveredEndpointResult Endpoint,
    string Title,
    string Subtitle,
    string CompanionBadge
);

public sealed record CapabilityDisplayItem(
    BackupCategory Category,
    string CategoryName,
    string StatusText,
    string RequiredPermission,
    string Reason,
    string EstimatedInfo
);

public sealed record RegisteredDeviceDisplayItem(
    DeviceRecord Device,
    string Title,
    string Subtitle,
    string NotesText
);

public sealed class DevicesViewModel : BaseViewModel
{
    private string _lanHost = AppServices.Settings.LanBridgeHost;
    private int _lanPort = AppServices.Settings.LanBridgePort;
    private string _pairingPin = string.Empty;
    private string _companionApkPath = string.Empty;
    private string _editDisplayName = string.Empty;
    private string _editNotes = string.Empty;
    private string _identitySummary = "Select or discover a device to inspect hardware & OS identity.";
    private string _statusMessage = "Ready to scan USB ADB and Companion Bridge.";
    private bool _isBusy;
    private EndpointDisplayItem? _selectedEndpointItem;
    private RegisteredDeviceDisplayItem? _selectedRegisteredDevice;
    private DeviceRecord? _activeDevice;

    public string LanHost { get => _lanHost; set => SetProperty(ref _lanHost, value); }
    public int LanPort { get => _lanPort; set => SetProperty(ref _lanPort, value); }
    public string PairingPin { get => _pairingPin; set => SetProperty(ref _pairingPin, value); }
    public string CompanionApkPath { get => _companionApkPath; set => SetProperty(ref _companionApkPath, value); }
    public string EditDisplayName { get => _editDisplayName; set => SetProperty(ref _editDisplayName, value); }
    public string EditNotes { get => _editNotes; set => SetProperty(ref _editNotes, value); }
    public string IdentitySummary { get => _identitySummary; set => SetProperty(ref _identitySummary, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }
    public DeviceRecord? ActiveDevice { get => _activeDevice; private set => SetProperty(ref _activeDevice, value); }

    public EndpointDisplayItem? SelectedEndpointItem
    {
        get => _selectedEndpointItem;
        set
        {
            if (SetProperty(ref _selectedEndpointItem, value) && value != null)
            {
                AppServices.SelectedEndpoint = value.Endpoint;
            }
        }
    }

    public RegisteredDeviceDisplayItem? SelectedRegisteredDevice
    {
        get => _selectedRegisteredDevice;
        set => SetProperty(ref _selectedRegisteredDevice, value);
    }

    public ObservableCollection<EndpointDisplayItem> DiscoveredEndpoints { get; } = new();
    public ObservableCollection<RegisteredDeviceDisplayItem> RegisteredDevices { get; } = new();
    public ObservableCollection<CapabilityDisplayItem> CapabilityMatrix { get; } = new();

    public DevicesViewModel()
    {
        var defaultApk = @"e:\Archeion\android\app\build\outputs\apk\debug\app-debug.apk";
        if (File.Exists(defaultApk))
        {
            _companionApkPath = defaultApk;
        }
    }

    public async Task InitializeAsync()
    {
        await LoadRegisteredDevicesAsync();
        await ScanDevicesAsync();
    }

    public async Task LoadRegisteredDevicesAsync()
    {
        RegisteredDevices.Clear();
        if (AppServices.Service.CurrentSession == null) return;

        var devices = await AppServices.Service.GetRegisteredDevicesAsync(includeArchived: false);
        foreach (var d in devices)
        {
            RegisteredDevices.Add(new RegisteredDeviceDisplayItem(
                d,
                d.DisplayName,
                $"{d.Manufacturer} {d.Model} • Android {d.AndroidVersion} (API {d.ApiLevel}) • {d.State}",
                d.Notes ?? string.Empty));
        }

        if (ActiveDevice == null && RegisteredDevices.Count > 0)
        {
            SelectRegisteredDevice(RegisteredDevices[0]);
        }
    }

    public async Task ScanDevicesAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            StatusMessage = "Scanning USB ADB, port forwards, and mDNS Companion endpoints...";
            var found = await AppServices.Service.DiscoverDevicesAsync();

            if (!string.IsNullOrWhiteSpace(LanHost))
            {
                var token = AppServices.GetPairingToken(LanHost.Trim());
                var lanEp = await AppServices.Service.ProbeLanCompanionAsync(
                    LanHost.Trim(), LanPort, AppServices.Settings.ClientId, token);
                if (lanEp != null && !found.Any(f => string.Equals(f.EndpointIdentifier, lanEp.EndpointIdentifier, StringComparison.OrdinalIgnoreCase)))
                {
                    found.Add(lanEp);
                }
            }

            PopulateEndpoints(found);
            StatusMessage = found.Count == 0
                ? "No connected Android devices found. Connect via USB ADB or enter a Companion Wi-Fi IP."
                : $"Discovered {found.Count} endpoint(s). Select one to register & audit capabilities.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Scan error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ProbeLanAsync()
    {
        if (IsBusy) return;
        if (string.IsNullOrWhiteSpace(LanHost))
        {
            StatusMessage = "Enter the Android Companion Wi-Fi IP address shown on the phone's Dashboard tab.";
            return;
        }

        IsBusy = true;
        try
        {
            var host = LanHost.Trim();
            AppServices.Settings.LanBridgeHost = host;
            AppServices.Settings.LanBridgePort = LanPort;
            AppServices.SaveSettings();

            var token = AppServices.GetPairingToken(host);
            var ep = await AppServices.Service.ProbeLanCompanionAsync(host, LanPort, AppServices.Settings.ClientId, token);
            if (ep == null)
            {
                StatusMessage = $"Could not reach ARCHEION Companion at {host}:{LanPort}. Verify Wi-Fi and port.";
                return;
            }

            var current = DiscoveredEndpoints.Select(x => x.Endpoint)
                .Where(e => !string.Equals(e.EndpointIdentifier, ep.EndpointIdentifier, StringComparison.OrdinalIgnoreCase))
                .ToList();
            current.Add(ep);
            PopulateEndpoints(current);
            SelectedEndpointItem = DiscoveredEndpoints.FirstOrDefault(x => x.Endpoint.EndpointIdentifier == ep.EndpointIdentifier);
            StatusMessage = ep.StatusMessage ?? $"Connected to Companion at {host}:{LanPort}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"LAN probe failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ForwardBridgePortAsync()
    {
        var ep = SelectedEndpointItem?.Endpoint;
        if (ep == null || string.IsNullOrWhiteSpace(ep.Serial))
        {
            StatusMessage = "Select a USB ADB device first to forward bridge port 8742.";
            return;
        }

        var ok = await AppServices.Service.ForwardBridgePortAsync(ep.Serial, LanPort);
        StatusMessage = ok
            ? $"Forwarded ADB tcp:{LanPort} -> device tcp:{LanPort} for {ep.Serial}. Rescanning..."
            : $"ADB port forward failed for {ep.Serial}.";

        if (ok)
        {
            await ScanDevicesAsync();
        }
    }

    public async Task InstallOrLaunchCompanionAsync()
    {
        var ep = SelectedEndpointItem?.Endpoint;
        if (ep == null || string.IsNullOrWhiteSpace(ep.Serial))
        {
            StatusMessage = "Select a USB ADB device first.";
            return;
        }

        IsBusy = true;
        try
        {
            var apkPath = CompanionApkPath.Trim();
            var (success, msg) = await AppServices.Service.InstallAndLaunchCompanionAsync(ep.Serial, apkPath);
            StatusMessage = msg;
            if (success)
            {
                await Task.Delay(1200);
                await ScanDevicesAsync();
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task PairSelectedEndpointAsync()
    {
        var ep = SelectedEndpointItem?.Endpoint;
        if (ep == null)
        {
            StatusMessage = "Select an endpoint to pair.";
            return;
        }
        if (string.IsNullOrWhiteSpace(PairingPin))
        {
            StatusMessage = "Enter the 6-digit Pairing PIN generated on the Android Companion Dashboard.";
            return;
        }

        IsBusy = true;
        try
        {
            var host = ep.Host ?? (ep.Transport == TransportType.Adb ? "127.0.0.1" : LanHost.Trim());
            var port = ep.Port > 0 ? ep.Port : LanPort;

            if (ep.Transport == TransportType.Adb && !string.IsNullOrWhiteSpace(ep.Serial))
            {
                await AppServices.Service.ForwardBridgePortAsync(ep.Serial, port);
            }

            var result = await AppServices.Service.PairBridgeAsync(host, port, PairingPin.Trim(), AppServices.Settings.ClientId, "ArcheionDesktop");
            if (result.Accepted && !string.IsNullOrEmpty(result.PairingToken))
            {
                AppServices.SavePairingToken(host, result.PairingToken);
                AppServices.SavePairingToken(ep.EndpointIdentifier, result.PairingToken);
                PairingPin = string.Empty;
                StatusMessage = $"Device paired cleanly with token stored for {host}.";
                await ScanDevicesAsync();
            }
            else
            {
                StatusMessage = $"Pairing rejected: {result.ErrorMessage ?? "Invalid or expired PIN"}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Pairing failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RegisterAndAuditSelectedEndpointAsync()
    {
        if (AppServices.Service.CurrentSession == null)
        {
            StatusMessage = "Open or create a vault on the Overview tab before registering a device.";
            return;
        }

        var ep = SelectedEndpointItem?.Endpoint;
        if (ep == null)
        {
            StatusMessage = "Select a discovered device endpoint first.";
            return;
        }

        IsBusy = true;
        try
        {
            StatusMessage = $"Resolving identity & probing live permissions for {ep.EndpointIdentifier}...";
            var device = await AppServices.Service.RegisterDeviceFromEndpointAsync(ep);
            var hostKey = ep.Host ?? "127.0.0.1";
            var token = AppServices.GetPairingToken(hostKey) ?? AppServices.GetPairingToken(ep.EndpointIdentifier);

            var livePerms = await AppServices.Service.ProbeLivePermissionsAsync(ep, AppServices.Settings.ClientId, token);
            var assessment = await AppServices.Service.AuditDeviceCapabilitiesAsync(device.Id, livePerms);

            ActiveDevice = device;
            AppServices.SelectedDevice = device;
            AppServices.SelectedEndpoint = ep;
            EditDisplayName = device.DisplayName;
            EditNotes = device.Notes ?? string.Empty;

            IdentitySummary =
                $"Name: {device.DisplayName}\n" +
                $"Hardware: {device.Manufacturer} {device.Model} (Codename: {device.Codename}, ModelCode: {device.ModelCode})\n" +
                $"Android: {device.AndroidVersion} (API {device.ApiLevel}) • Security Patch: {device.SecurityPatch}\n" +
                $"Build: {device.BuildFingerprint}\n" +
                $"State: {device.State} • Transport: {ep.Transport}";

            PopulateCapabilities(assessment);
            await LoadRegisteredDevicesAsync();
            AppServices.NotifySessionStateChanged();

            StatusMessage = livePerms.Count > 0
                ? $"Registered & audited {device.DisplayName} with {livePerms.Count} live permission checks."
                : $"Registered {device.DisplayName}. Grant permissions on Companion or probe bridge for live runtime status.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Audit failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SelectRegisteredDevice(RegisteredDeviceDisplayItem? item)
    {
        if (item == null) return;
        SelectedRegisteredDevice = item;
        var d = item.Device;
        ActiveDevice = d;
        AppServices.SelectedDevice = d;
        EditDisplayName = d.DisplayName;
        EditNotes = d.Notes ?? string.Empty;
        IdentitySummary =
            $"Name: {d.DisplayName}\n" +
            $"Hardware: {d.Manufacturer} {d.Model} (Codename: {d.Codename}, Product: {d.Product})\n" +
            $"Android: {d.AndroidVersion} (API {d.ApiLevel}) • Patch: {d.SecurityPatch}\n" +
            $"Build: {d.BuildFingerprint}\n" +
            $"Last Seen: {d.LastSeenUtc.LocalDateTime:yyyy-MM-dd HH:mm}";
    }

    public async Task AuditActiveRegisteredDeviceAsync()
    {
        if (AppServices.Service.CurrentSession == null || ActiveDevice == null)
        {
            StatusMessage = "Select a registered device first.";
            return;
        }

        IsBusy = true;
        try
        {
            Dictionary<string, bool>? livePerms = null;
            if (SelectedEndpointItem != null)
            {
                var hostKey = SelectedEndpointItem.Endpoint.Host ?? "127.0.0.1";
                var token = AppServices.GetPairingToken(hostKey) ?? AppServices.GetPairingToken(SelectedEndpointItem.Endpoint.EndpointIdentifier);
                livePerms = await AppServices.Service.ProbeLivePermissionsAsync(SelectedEndpointItem.Endpoint, AppServices.Settings.ClientId, token);
            }

            var assessment = await AppServices.Service.AuditDeviceCapabilitiesAsync(ActiveDevice.Id, livePerms);
            PopulateCapabilities(assessment);
            StatusMessage = $"Capability matrix refreshed for {ActiveDevice.DisplayName}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Capability audit failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SaveProfileAsync()
    {
        if (AppServices.Service.CurrentSession == null || ActiveDevice == null)
        {
            StatusMessage = "Select a registered device to edit.";
            return;
        }

        var name = string.IsNullOrWhiteSpace(EditDisplayName) ? ActiveDevice.Model : EditDisplayName.Trim();
        var notes = string.IsNullOrWhiteSpace(EditNotes) ? null : EditNotes.Trim();
        await AppServices.Service.UpdateDeviceProfileAsync(ActiveDevice.Id, name, notes);
        ActiveDevice.DisplayName = name;
        ActiveDevice.Notes = notes;
        await LoadRegisteredDevicesAsync();
        StatusMessage = $"Saved profile for {name}.";
    }

    public async Task RemoveDeviceAsync()
    {
        if (AppServices.Service.CurrentSession == null || ActiveDevice == null)
        {
            StatusMessage = "Select a registered device to remove.";
            return;
        }

        var name = ActiveDevice.DisplayName;
        await AppServices.Service.RemoveDeviceFromRegistryAsync(ActiveDevice.Id);
        ActiveDevice = null;
        if (AppServices.SelectedDevice?.Id == SelectedRegisteredDevice?.Device.Id)
        {
            AppServices.SelectedDevice = null;
        }
        CapabilityMatrix.Clear();
        IdentitySummary = "Device archived from active registry (all existing snapshots remain intact).";
        await LoadRegisteredDevicesAsync();
        AppServices.NotifySessionStateChanged();
        StatusMessage = $"Removed {name} from active devices without deleting snapshots.";
    }

    private void PopulateEndpoints(List<DiscoveredEndpointResult> endpoints)
    {
        DiscoveredEndpoints.Clear();
        foreach (var ep in endpoints)
        {
            var title = string.IsNullOrWhiteSpace(ep.Model)
                ? ep.EndpointIdentifier
                : $"{ep.Manufacturer} {ep.Model} ({ep.EndpointIdentifier})".Trim();
            var subtitle = $"{ep.Transport} • {ep.State} • {ep.StatusMessage ?? "Ready"}";
            var badge = ep.CompanionReachable ? "Companion Bridge Ready" : "ADB Direct / Launch Companion";
            DiscoveredEndpoints.Add(new EndpointDisplayItem(ep, title, subtitle, badge));
        }

        if (DiscoveredEndpoints.Count > 0 && SelectedEndpointItem == null)
        {
            SelectedEndpointItem = DiscoveredEndpoints[0];
        }
    }

    private void PopulateCapabilities(CapabilityAssessment assessment)
    {
        CapabilityMatrix.Clear();
        foreach (var item in assessment.CategoryCapabilities.Values.OrderBy(c => c.Category))
        {
            var est = item.EstimatedItemCount > 0 || item.EstimatedSizeBytes > 0
                ? $"Est: {item.EstimatedItemCount} items ({AppServices.FormatBytes(item.EstimatedSizeBytes)})"
                : string.Empty;

            CapabilityMatrix.Add(new CapabilityDisplayItem(
                item.Category,
                item.Category.ToString(),
                item.Status.ToString(),
                item.RequiredPermission,
                item.Reason,
                est));
        }
    }
}
