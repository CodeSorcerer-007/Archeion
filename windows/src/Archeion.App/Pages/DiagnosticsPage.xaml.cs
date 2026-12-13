using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Archeion_App.Pages;

public sealed partial class DiagnosticsPage : Page
{
    public DiagnosticsViewModel ViewModel { get; } = new();

    public DiagnosticsPage()
    {
        InitializeComponent();
        Loaded += DiagnosticsPage_Loaded;
    }

    private async void DiagnosticsPage_Loaded(object sender, RoutedEventArgs e)
    {
        BundleDirBox.Text = ViewModel.BundleExportDir;
        await ViewModel.RefreshEventsAsync();
        SyncUi();
    }

    private void SyncUi()
    {
        DiagnosticsStatusText.Text = ViewModel.StatusMessage;
        IntegritySummaryText.Text = ViewModel.IntegritySummary;
        ConnectivitySummaryText.Text = ViewModel.ConnectivitySummary;
        DiscrepanciesListView.ItemsSource = ViewModel.Discrepancies;
        JobEventsListView.ItemsSource = ViewModel.JobEvents;
    }

    private async void IntegrityScanButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RunIntegrityScanAsync();
        SyncUi();
    }

    private async void CleanupStagingButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.CleanupStagingAsync();
        SyncUi();
    }

    private async void GarbageCollectButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RunGarbageCollectionAsync();
        SyncUi();
    }

    private async void TestConnectivityButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.TestConnectivityAsync();
        SyncUi();
    }

    private async void BrowseBundleDirButton_Click(object sender, RoutedEventArgs e)
    {
        var path = await MainWindow.PickFolderAsync();
        if (!string.IsNullOrEmpty(path))
        {
            BundleDirBox.Text = path;
            ViewModel.BundleExportDir = path;
        }
    }

    private async void ExportBundleButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.BundleExportDir = BundleDirBox.Text;
        await ViewModel.ExportDiagnosticBundleAsync();
        SyncUi();
    }
}
