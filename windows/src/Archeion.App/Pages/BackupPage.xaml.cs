using Archeion.Application;
using Archeion.Contracts;
using Archeion_App.Services;
using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Archeion_App.Pages;

public sealed partial class BackupPage : Page
{
    public BackupViewModel ViewModel { get; } = new();

    public BackupPage()
    {
        InitializeComponent();
        Loaded += BackupPage_Loaded;
    }

    private async void BackupPage_Loaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync();
        EndpointComboBox.ItemsSource = ViewModel.Endpoints;
        EndpointComboBox.SelectedItem = ViewModel.SelectedEndpointItem;
        ExclusionsBox.Text = ViewModel.ExclusionsText;
        SyncUi();
    }

    private void SyncUi()
    {
        BackupStatusText.Text = ViewModel.StatusMessage;
        CapabilityWarningText.Text = ViewModel.CapabilityWarningText;
        PlanSummaryText.Text = ViewModel.PlanSummaryText;
        ProgressStageText.Text = ViewModel.ProgressStageText;
        ProgressDetailText.Text = ViewModel.ProgressDetailText;
        ThroughputText.Text = ViewModel.ThroughputText;
        BackupProgressBar.Value = ViewModel.ProgressPercent;
        ResultSummaryText.Text = ViewModel.ResultSummaryText;

        StartBackupButton.IsEnabled = !ViewModel.IsBackupRunning;
        CancelBackupButton.IsEnabled = ViewModel.IsBackupRunning;

        var hasResult = ViewModel.LastCreatedSnapshotId.HasValue;
        ExploreResultButton.Visibility = hasResult ? Visibility.Visible : Visibility.Collapsed;
        SnapshotsResultButton.Visibility = hasResult ? Visibility.Visible : Visibility.Collapsed;
    }

    private List<BackupCategory> CollectSelectedCategories()
    {
        var list = new List<BackupCategory>();
        if (CatDeviceIdentityCheck.IsChecked == true) list.Add(BackupCategory.DeviceIdentity);
        if (CatContactsCheck.IsChecked == true) list.Add(BackupCategory.Contacts);
        if (CatCalendarCheck.IsChecked == true) list.Add(BackupCategory.Calendar);
        if (CatAppInventoryCheck.IsChecked == true) list.Add(BackupCategory.AppInventory);
        if (CatDocumentsCheck.IsChecked == true) list.Add(BackupCategory.Documents);
        if (CatDownloadsCheck.IsChecked == true) list.Add(BackupCategory.Downloads);
        if (CatAudioCheck.IsChecked == true) list.Add(BackupCategory.Audio);
        if (CatPhotosCheck.IsChecked == true) list.Add(BackupCategory.Photos);
        if (CatVideosCheck.IsChecked == true) list.Add(BackupCategory.Videos);
        if (CatUserFoldersCheck.IsChecked == true) list.Add(BackupCategory.UserFolders);
        if (CatApksCheck.IsChecked == true) list.Add(BackupCategory.Apks);
        return list;
    }

    private BackupTransportMode GetSelectedTransportMode()
    {
        var tag = (TransportComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        return tag switch
        {
            "CompanionBridgeOnly" => BackupTransportMode.CompanionBridgeOnly,
            "AdbDirectOnly" => BackupTransportMode.AdbDirectOnly,
            _ => BackupTransportMode.Auto
        };
    }

    private void EndpointComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectedEndpointItem = EndpointComboBox.SelectedItem as EndpointDisplayItem;
    }

    private async void RefreshEndpointsButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync();
        EndpointComboBox.ItemsSource = ViewModel.Endpoints;
        EndpointComboBox.SelectedItem = ViewModel.SelectedEndpointItem;
        SyncUi();
    }

    private async void ProbePermissionsButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.ProbePermissionsAsync(CollectSelectedCategories());
        SyncUi();
    }

    private void PresetSafeButton_Click(object sender, RoutedEventArgs e)
    {
        CatDeviceIdentityCheck.IsChecked = true;
        CatContactsCheck.IsChecked = true;
        CatCalendarCheck.IsChecked = true;
        CatAppInventoryCheck.IsChecked = true;
        CatDocumentsCheck.IsChecked = true;
        CatDownloadsCheck.IsChecked = false;
        CatAudioCheck.IsChecked = false;
        CatPhotosCheck.IsChecked = false;
        CatVideosCheck.IsChecked = false;
        CatUserFoldersCheck.IsChecked = false;
        CatApksCheck.IsChecked = false;
    }

    private void PresetAllButton_Click(object sender, RoutedEventArgs e)
    {
        CatDeviceIdentityCheck.IsChecked = true;
        CatContactsCheck.IsChecked = true;
        CatCalendarCheck.IsChecked = true;
        CatAppInventoryCheck.IsChecked = true;
        CatDocumentsCheck.IsChecked = true;
        CatDownloadsCheck.IsChecked = true;
        CatAudioCheck.IsChecked = true;
        CatPhotosCheck.IsChecked = true;
        CatVideosCheck.IsChecked = true;
        CatUserFoldersCheck.IsChecked = true;
        CatApksCheck.IsChecked = true;
    }

    private void PresetClearButton_Click(object sender, RoutedEventArgs e)
    {
        CatDeviceIdentityCheck.IsChecked = false;
        CatContactsCheck.IsChecked = false;
        CatCalendarCheck.IsChecked = false;
        CatAppInventoryCheck.IsChecked = false;
        CatDocumentsCheck.IsChecked = false;
        CatDownloadsCheck.IsChecked = false;
        CatAudioCheck.IsChecked = false;
        CatPhotosCheck.IsChecked = false;
        CatVideosCheck.IsChecked = false;
        CatUserFoldersCheck.IsChecked = false;
        CatApksCheck.IsChecked = false;
    }

    private async void BuildPlanButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CustomFoldersText = CustomFoldersBox.Text;
        ViewModel.ExclusionsText = ExclusionsBox.Text;
        ViewModel.TransportMode = GetSelectedTransportMode();
        await ViewModel.BuildPlanPreviewAsync(CollectSelectedCategories());
        SyncUi();
    }

    private async void StartBackupButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CustomFoldersText = CustomFoldersBox.Text;
        ViewModel.ExclusionsText = ExclusionsBox.Text;
        ViewModel.TransportMode = GetSelectedTransportMode();
        StartBackupButton.IsEnabled = false;
        CancelBackupButton.IsEnabled = true;

        await ViewModel.StartBackupAsync(CollectSelectedCategories(), () => DispatcherQueue.TryEnqueue(SyncUi));
        SyncUi();
    }

    private async void CancelBackupButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.CancelBackupAsync();
        SyncUi();
    }

    private void ExploreResultButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.LastCreatedSnapshotId.HasValue)
        {
            AppServices.SelectedSnapshotId = ViewModel.LastCreatedSnapshotId;
        }
        AppServices.RequestNavigation("explorer");
    }

    private void SnapshotsResultButton_Click(object sender, RoutedEventArgs e)
    {
        AppServices.RequestNavigation("snapshots");
    }
}
