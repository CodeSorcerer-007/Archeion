using Archeion_App.Services;
using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Archeion_App.Pages;

public sealed partial class DevicesPage : Page
{
    public DevicesViewModel ViewModel { get; } = new();

    public DevicesPage()
    {
        InitializeComponent();
        Loaded += DevicesPage_Loaded;
    }

    private async void DevicesPage_Loaded(object sender, RoutedEventArgs e)
    {
        LanHostBox.Text = ViewModel.LanHost;
        LanPortBox.Text = ViewModel.LanPort.ToString();
        ApkPathBox.Text = ViewModel.CompanionApkPath;
        await ViewModel.InitializeAsync();
        SyncUi();
    }

    private void SyncUi()
    {
        DevicesStatusText.Text = ViewModel.StatusMessage;
        DeviceIdentitySummaryText.Text = ViewModel.IdentitySummary;
        EditDeviceNameBox.Text = ViewModel.EditDisplayName;
        EditDeviceNotesBox.Text = ViewModel.EditNotes;

        DiscoveredEndpointsListView.ItemsSource = ViewModel.DiscoveredEndpoints;
        if (ViewModel.SelectedEndpointItem != null)
        {
            DiscoveredEndpointsListView.SelectedItem = ViewModel.SelectedEndpointItem;
        }

        RegisteredDevicesListView.ItemsSource = ViewModel.RegisteredDevices;
        if (ViewModel.SelectedRegisteredDevice != null)
        {
            RegisteredDevicesListView.SelectedItem = ViewModel.SelectedRegisteredDevice;
        }

        CapabilityMatrixListView.ItemsSource = ViewModel.CapabilityMatrix;
    }

    private void DiscoveredEndpointsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectedEndpointItem = DiscoveredEndpointsListView.SelectedItem as EndpointDisplayItem;
    }

    private void RegisteredDevicesListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RegisteredDevicesListView.SelectedItem is RegisteredDeviceDisplayItem item)
        {
            ViewModel.SelectRegisteredDevice(item);
            DeviceIdentitySummaryText.Text = ViewModel.IdentitySummary;
            EditDeviceNameBox.Text = ViewModel.EditDisplayName;
            EditDeviceNotesBox.Text = ViewModel.EditNotes;
        }
    }

    private async void ScanDevicesButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.LanHost = LanHostBox.Text;
        if (int.TryParse(LanPortBox.Text, out var p)) ViewModel.LanPort = p;
        await ViewModel.ScanDevicesAsync();
        SyncUi();
    }

    private async void ProbeLanButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.LanHost = LanHostBox.Text;
        if (int.TryParse(LanPortBox.Text, out var p)) ViewModel.LanPort = p;
        await ViewModel.ProbeLanAsync();
        SyncUi();
    }

    private async void ForwardPortButton_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(LanPortBox.Text, out var p)) ViewModel.LanPort = p;
        await ViewModel.ForwardBridgePortAsync();
        SyncUi();
    }

    private async void LaunchCompanionButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CompanionApkPath = ApkPathBox.Text;
        await ViewModel.InstallOrLaunchCompanionAsync();
        SyncUi();
    }

    private async void PairDeviceButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.LanHost = LanHostBox.Text;
        if (int.TryParse(LanPortBox.Text, out var p)) ViewModel.LanPort = p;
        ViewModel.PairingPin = PairingPinBox.Text;
        await ViewModel.PairSelectedEndpointAsync();
        PairingPinBox.Text = ViewModel.PairingPin;
        SyncUi();
    }

    private async void RegisterAuditButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RegisterAndAuditSelectedEndpointAsync();
        SyncUi();
    }

    private async void ReAuditDeviceButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.AuditActiveRegisteredDeviceAsync();
        SyncUi();
    }

    private async void SaveProfileButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.EditDisplayName = EditDeviceNameBox.Text;
        ViewModel.EditNotes = EditDeviceNotesBox.Text;
        await ViewModel.SaveProfileAsync();
        SyncUi();
    }

    private async void RemoveDeviceButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RemoveDeviceAsync();
        SyncUi();
    }

    private void StartBackupForDeviceButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.ActiveDevice != null)
        {
            AppServices.SelectedDevice = ViewModel.ActiveDevice;
        }
        if (ViewModel.SelectedEndpointItem != null)
        {
            AppServices.SelectedEndpoint = ViewModel.SelectedEndpointItem.Endpoint;
        }
        AppServices.RequestNavigation("backup");
    }
}
