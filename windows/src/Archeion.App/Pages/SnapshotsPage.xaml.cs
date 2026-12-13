using Archeion_App.Services;
using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Archeion_App.Pages;

public sealed partial class SnapshotsPage : Page
{
    public SnapshotsViewModel ViewModel { get; } = new();

    public SnapshotsPage()
    {
        InitializeComponent();
        Loaded += SnapshotsPage_Loaded;
    }

    private async void SnapshotsPage_Loaded(object sender, RoutedEventArgs e)
    {
        PortableDirBox.Text = ViewModel.PortableDirectory;
        await ViewModel.RefreshAsync();
        SyncUi();
    }

    private void SyncUi()
    {
        SnapshotsStatusText.Text = ViewModel.StatusMessage;
        SnapshotDetailsText.Text = ViewModel.SelectedSnapshotDetails;

        DeviceFilterComboBox.ItemsSource = ViewModel.DeviceFilters;
        if (ViewModel.SelectedDeviceFilter != null)
        {
            DeviceFilterComboBox.SelectedItem = ViewModel.SelectedDeviceFilter;
        }

        SnapshotsListView.ItemsSource = ViewModel.Snapshots;
        if (ViewModel.SelectedSnapshot != null)
        {
            SnapshotsListView.SelectedItem = ViewModel.SelectedSnapshot;
        }
    }

    private async void DeviceFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DeviceFilterComboBox.SelectedItem is DeviceFilterItem item &&
            item.DeviceId != ViewModel.SelectedDeviceFilter?.DeviceId)
        {
            ViewModel.SelectedDeviceFilter = item;
            await ViewModel.LoadSnapshotsForFilterAsync();
            SyncUi();
        }
    }

    private void SnapshotsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectedSnapshot = SnapshotsListView.SelectedItem as SnapshotDisplayItem;
        SnapshotDetailsText.Text = ViewModel.SelectedSnapshotDetails;
    }

    private async void RefreshSnapshotsButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RefreshAsync();
        SyncUi();
    }

    private async void VerifySnapshotButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.VerifySelectedSnapshotAsync();
        SyncUi();
    }

    private void ExploreSnapshotButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedSnapshot != null)
        {
            AppServices.SelectedSnapshotId = ViewModel.SelectedSnapshot.Snapshot.Id;
        }
        AppServices.RequestNavigation("explorer");
    }

    private void RestoreSnapshotButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedSnapshot != null)
        {
            AppServices.SelectedSnapshotId = ViewModel.SelectedSnapshot.Snapshot.Id;
        }
        AppServices.RequestNavigation("restore");
    }

    private async void BrowsePortableDirButton_Click(object sender, RoutedEventArgs e)
    {
        var path = await MainWindow.PickFolderAsync();
        if (!string.IsNullOrEmpty(path))
        {
            PortableDirBox.Text = path;
            ViewModel.PortableDirectory = path;
        }
    }

    private async void ExportPortableButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.PortableDirectory = PortableDirBox.Text;
        await ViewModel.ExportPortableAsync();
        SyncUi();
    }

    private async void ImportPortableButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.PortableDirectory = PortableDirBox.Text;
        await ViewModel.ImportPortableAsync();
        SyncUi();
    }

    private async void ApplyRetentionButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.ApplyRetentionAsync();
        SyncUi();
    }

    private bool _dialogOpen;

    private async void DeleteSnapshotButton_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen) return;
        if (ViewModel.SelectedSnapshot == null)
        {
            SnapshotsStatusText.Text = "Select a snapshot first.";
            return;
        }

        _dialogOpen = true;
        DeleteSnapshotButton.IsEnabled = false;
        try
        {
            var dialog = new ContentDialog
            {
                Title = "Delete Snapshot?",
                Content = $"Permanently delete snapshot {ViewModel.SelectedSnapshot.Title} and garbage-collect unreferenced CAS objects?",
                PrimaryButtonText = "Delete",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = this.XamlRoot
            };

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                await ViewModel.DeleteSelectedSnapshotAsync();
                SyncUi();
            }
        }
        catch (Exception ex)
        {
            SnapshotsStatusText.Text = $"Delete dialog error: {ex.Message}";
        }
        finally
        {
            _dialogOpen = false;
            DeleteSnapshotButton.IsEnabled = true;
        }
    }
}
