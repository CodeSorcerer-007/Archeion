using Archeion_App.Services;
using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Archeion_App.Pages;

public sealed partial class HomePage : Page
{
    public OverviewViewModel ViewModel { get; } = new();

    public HomePage()
    {
        InitializeComponent();
        Loaded += HomePage_Loaded;
    }

    private async void HomePage_Loaded(object sender, RoutedEventArgs e)
    {
        RepoPathBox.Text = ViewModel.RepositoryPath;
        await ViewModel.InitializeAsync();
        SyncUiFromViewModel();
    }

    private void SyncUiFromViewModel()
    {
        RepoPathBox.Text = ViewModel.RepositoryPath;
        RepoDisplayNameBox.Text = ViewModel.RepositoryDisplayName;
        VaultStatusHeader.Text = $"{ViewModel.RepositoryStateText} — {ViewModel.EncryptionSummary}";
        VaultStatusMessage.Text = ViewModel.StatusMessage;
        AdbReadyStatusText.Text = ViewModel.AdbStatusText;

        DeviceCountValue.Text = ViewModel.DeviceCountText;
        SnapshotCountValue.Text = ViewModel.SnapshotCountText;
        LogicalSizeValue.Text = ViewModel.LogicalProtectedText;
        DedupSavingsValue.Text = ViewModel.DedupSavingsText;
        UniqueStoredValue.Text = ViewModel.UniqueStoredText;
        DiskFreeValue.Text = ViewModel.DiskFreeSpaceText;

        LockRepoButton.Visibility = ViewModel.IsRepositoryOpen ? Visibility.Visible : Visibility.Collapsed;
        RecoveryKeyBanner.Visibility = ViewModel.HasCreatedRecoveryKey ? Visibility.Visible : Visibility.Collapsed;
        CreatedRecoveryKeyBox.Text = ViewModel.CreatedRecoveryKey;

        RecentSnapshotsListView.ItemsSource = ViewModel.RecentSnapshots;
        RecentEventsListView.ItemsSource = ViewModel.RecentEvents;
    }

    private async void BrowseRepoButton_Click(object sender, RoutedEventArgs e)
    {
        var path = await MainWindow.PickFolderAsync();
        if (!string.IsNullOrEmpty(path))
        {
            RepoPathBox.Text = path;
            ViewModel.RepositoryPath = path;
        }
    }

    private async void CreateVaultButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.RepositoryPath = RepoPathBox.Text;
        ViewModel.RepositoryDisplayName = RepoDisplayNameBox.Text;
        ViewModel.PasswordInput = RepoPasswordBox.Password;
        ViewModel.CreateUnencrypted = CreateUnencryptedCheck.IsChecked == true;
        await ViewModel.CreateRepositoryAsync();
        RepoPasswordBox.Password = string.Empty;
        SyncUiFromViewModel();
    }

    private async void OpenVaultButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.RepositoryPath = RepoPathBox.Text;
        ViewModel.PasswordInput = RepoPasswordBox.Password;
        ViewModel.RecoveryKeyInput = RepoRecoveryKeyBox.Text;
        await ViewModel.OpenRepositoryAsync();
        RepoPasswordBox.Password = string.Empty;
        RepoRecoveryKeyBox.Text = string.Empty;
        SyncUiFromViewModel();
    }

    private async void LockRepoButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.LockRepositoryAsync();
        SyncUiFromViewModel();
    }

    private async void RefreshHomeButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RefreshDashboardAsync();
        SyncUiFromViewModel();
    }

    private void CopyRecoveryKeyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(ViewModel.CreatedRecoveryKey))
        {
            var pkg = new DataPackage();
            pkg.SetText(ViewModel.CreatedRecoveryKey);
            Clipboard.SetContent(pkg);
            VaultStatusMessage.Text = "Recovery key copied to clipboard.";
        }
    }

    private void GoDevicesButton_Click(object sender, RoutedEventArgs e) => AppServices.RequestNavigation("devices");
    private void GoBackupButton_Click(object sender, RoutedEventArgs e) => AppServices.RequestNavigation("backup");
    private void GoSnapshotsButton_Click(object sender, RoutedEventArgs e) => AppServices.RequestNavigation("snapshots");
    private void GoDiagnosticsButton_Click(object sender, RoutedEventArgs e) => AppServices.RequestNavigation("diagnostics");
}
