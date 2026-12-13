using Archeion.Contracts;
using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Archeion_App.Pages;

public sealed partial class RestorePage : Page
{
    public RestoreViewModel ViewModel { get; } = new();

    public RestorePage()
    {
        InitializeComponent();
        Loaded += RestorePage_Loaded;
    }

    private async void RestorePage_Loaded(object sender, RoutedEventArgs e)
    {
        DestFolderBox.Text = ViewModel.DestinationDirectory;
        await ViewModel.InitializeAsync();
        RestoreSnapshotComboBox.ItemsSource = ViewModel.Snapshots;
        RestoreSnapshotComboBox.SelectedItem = ViewModel.SelectedSnapshot;
        RestoreCategoryComboBox.ItemsSource = ViewModel.CategoryFilters;
        RestoreCategoryComboBox.SelectedItem = ViewModel.SelectedCategoryFilter;
        TargetEndpointComboBox.ItemsSource = ViewModel.TargetEndpoints;
        TargetEndpointComboBox.SelectedItem = ViewModel.SelectedTargetEndpoint;
        SyncUi();
    }

    private void SyncUi()
    {
        RestoreStatusText.Text = ViewModel.StatusMessage;
        RestoreItemsListView.ItemsSource = ViewModel.CandidateItems;
        RestorePlanPreviewText.Text = ViewModel.PlanPreviewText;
        RestoreProgressBar.Value = ViewModel.ProgressPercent;
        RestoreProgressText.Text = ViewModel.ProgressText;
        RestoreExecutionSummaryText.Text = ViewModel.ExecutionSummaryText;
        ExecuteRestoreButton.IsEnabled = !ViewModel.IsBusy;
    }

    private RestoreConflictAction GetSelectedConflictAction()
    {
        var tag = (ConflictActionComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        return tag switch
        {
            "Rename" => RestoreConflictAction.Rename,
            "Merge" => RestoreConflictAction.Merge,
            "Replace" => RestoreConflictAction.Replace,
            _ => RestoreConflictAction.Skip
        };
    }

    private List<Guid> GetExplicitlySelectedItemIds()
    {
        return RestoreItemsListView.SelectedItems
            .OfType<RestoreCandidateItem>()
            .Select(i => i.Item.Id)
            .ToList();
    }

    private void RestoreModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (LocalDestPanel == null || TargetEndpointComboBox == null) return;
        bool toDevice = ModeDeviceRadio.IsChecked == true;
        ViewModel.RestoreToDevice = toDevice;
        LocalDestPanel.Visibility = toDevice ? Visibility.Collapsed : Visibility.Visible;
        TargetEndpointComboBox.Visibility = toDevice ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void RestoreSnapshotComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RestoreSnapshotComboBox.SelectedItem is SnapshotDisplayItem snap &&
            snap.Snapshot.Id != ViewModel.SelectedSnapshot?.Snapshot.Id)
        {
            ViewModel.SelectedSnapshot = snap;
            await ViewModel.LoadCandidateItemsAsync();
            SyncUi();
        }
    }

    private async void RestoreCategoryComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RestoreCategoryComboBox.SelectedItem is CategoryFilterOption cat &&
            cat.Category != ViewModel.SelectedCategoryFilter?.Category)
        {
            ViewModel.SelectedCategoryFilter = cat;
            await ViewModel.LoadCandidateItemsAsync();
            SyncUi();
        }
    }

    private async void BrowseDestButton_Click(object sender, RoutedEventArgs e)
    {
        var path = await MainWindow.PickFolderAsync();
        if (!string.IsNullOrEmpty(path))
        {
            DestFolderBox.Text = path;
            ViewModel.DestinationDirectory = path;
        }
    }

    private void ClearItemSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        RestoreItemsListView.SelectedItems.Clear();
    }

    private async void PreviewRestoreButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.DestinationDirectory = DestFolderBox.Text;
        ViewModel.ConflictAction = GetSelectedConflictAction();
        ViewModel.SelectedTargetEndpoint = TargetEndpointComboBox.SelectedItem as EndpointDisplayItem;
        await ViewModel.PreviewPlanAsync(GetExplicitlySelectedItemIds());
        SyncUi();
    }

    private bool _dialogOpen;

    private async void ExecuteRestoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen || ViewModel.IsBusy) return;
        ExecuteRestoreButton.IsEnabled = false;
        try
        {
            ViewModel.DestinationDirectory = DestFolderBox.Text;
            ViewModel.ConflictAction = GetSelectedConflictAction();
            ViewModel.SelectedTargetEndpoint = TargetEndpointComboBox.SelectedItem as EndpointDisplayItem;

            if (ViewModel.ConflictAction == RestoreConflictAction.Replace || ViewModel.RestoreToDevice)
            {
                _dialogOpen = true;
                var msg = ViewModel.RestoreToDevice
                    ? $"Proceed with restoring selected items to Android device ({ViewModel.SelectedTargetEndpoint?.Title ?? "target"})?"
                    : $"Conflict policy is Replace Existing. Overwrite conflicting files inside {ViewModel.DestinationDirectory}?";
                var dialog = new ContentDialog
                {
                    Title = "Confirm Restore",
                    Content = msg,
                    PrimaryButtonText = "Execute Restore",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };
                var res = await dialog.ShowAsync();
                _dialogOpen = false;
                if (res != ContentDialogResult.Primary) return;
            }

            await ViewModel.ExecuteRestoreAsync(GetExplicitlySelectedItemIds(), () => DispatcherQueue.TryEnqueue(SyncUi));
            SyncUi();
        }
        catch (Exception ex)
        {
            _dialogOpen = false;
            RestoreStatusText.Text = $"Restore action error: {ex.Message}";
        }
        finally
        {
            _dialogOpen = false;
            ExecuteRestoreButton.IsEnabled = !ViewModel.IsBusy;
        }
    }
}
