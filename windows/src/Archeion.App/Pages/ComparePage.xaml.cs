using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Archeion_App.Pages;

public sealed partial class ComparePage : Page
{
    public CompareViewModel ViewModel { get; } = new();

    public ComparePage()
    {
        InitializeComponent();
        Loaded += ComparePage_Loaded;
    }

    private async void ComparePage_Loaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync();
        BaseSnapshotComboBox.ItemsSource = ViewModel.Snapshots;
        TargetSnapshotComboBox.ItemsSource = ViewModel.Snapshots;
        ChangeFilterComboBox.ItemsSource = ViewModel.ChangeFilters;
        BaseSnapshotComboBox.SelectedItem = ViewModel.BaseSnapshot;
        TargetSnapshotComboBox.SelectedItem = ViewModel.TargetSnapshot;
        ChangeFilterComboBox.SelectedItem = ViewModel.SelectedChangeFilter;
        SyncUi();
    }

    private void SyncUi()
    {
        CompareStatusText.Text = ViewModel.StatusMessage;
        CompareSummaryText.Text = ViewModel.SummaryText;
        DiffListView.ItemsSource = ViewModel.DiffItems;
    }

    private void BaseSnapshotComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.BaseSnapshot = BaseSnapshotComboBox.SelectedItem as SnapshotDisplayItem;
    }

    private void TargetSnapshotComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.TargetSnapshot = TargetSnapshotComboBox.SelectedItem as SnapshotDisplayItem;
    }

    private void ChangeFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectedChangeFilter = ChangeFilterComboBox.SelectedItem as ChangeTypeFilterOption;
        ViewModel.ApplyDiffFilter();
        SyncUi();
    }

    private async void CompareRunButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.CompareAsync();
        SyncUi();
    }

    private void DiffListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectedDiffItem = DiffListView.SelectedItem as DiffDisplayItem;
    }

    private async void ExportBaseVersionButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.ExportSelectedDiffVersionAsync(fromTarget: false);
        CompareStatusText.Text = ViewModel.StatusMessage;
    }

    private async void ExportTargetVersionButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.ExportSelectedDiffVersionAsync(fromTarget: true);
        CompareStatusText.Text = ViewModel.StatusMessage;
    }
}
