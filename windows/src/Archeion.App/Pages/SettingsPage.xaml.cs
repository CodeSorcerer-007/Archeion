using Archeion_App.Services;
using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Archeion_App.Pages;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; } = new();
    private bool _suppressThemeChange;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += SettingsPage_Loaded;
        ActualThemeChanged += (_, _) => UpdateWordmarkForTheme();
    }

    private void UpdateWordmarkForTheme()
    {
        var uri = ActualTheme == ElementTheme.Light
            ? "ms-appx:///Assets/ArcheionWordmarkLight.png"
            : "ms-appx:///Assets/ArcheionWordmarkDark.png";
        AboutWordmarkImage.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(uri));
    }

    private void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateWordmarkForTheme();
        ViewModel.Refresh();
        SyncUi();
    }

    private void SyncUi()
    {
        SettingsStatusText.Text = ViewModel.StatusMessage;
        CurrentRepoText.Text = $"Active Vault Path: {ViewModel.CurrentRepoPath}";
        RecoveryKeyStatusText.Text = ViewModel.RecoveryKeyStatus;
        RecoveryKeyPanel.Visibility = ViewModel.HasSessionRecoveryKey ? Visibility.Visible : Visibility.Collapsed;
        SessionRecoveryKeyBox.Text = ViewModel.ActiveRecoveryKey;

        RetentionCountBox.Text = ViewModel.RetentionMaxSnapshots.ToString();
        AutoBackupToggle.IsChecked = ViewModel.AutoBackupOnConnect;
        CustomAdbPathBox.Text = ViewModel.CustomAdbPath;
        DefaultLanHostBox.Text = ViewModel.LanHost;
        DefaultLanPortBox.Text = ViewModel.LanPort.ToString();

        _suppressThemeChange = true;
        foreach (var item in ThemeComboBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag?.ToString(), ViewModel.ThemeMode, StringComparison.OrdinalIgnoreCase))
            {
                ThemeComboBox.SelectedItem = item;
                break;
            }
        }
        _suppressThemeChange = false;
    }

    private void CopyKeyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(ViewModel.ActiveRecoveryKey))
        {
            var pkg = new DataPackage();
            pkg.SetText(ViewModel.ActiveRecoveryKey);
            Clipboard.SetContent(pkg);
            SettingsStatusText.Text = "Recovery key copied to clipboard.";
        }
    }

    private async void BrowseRelocateButton_Click(object sender, RoutedEventArgs e)
    {
        var path = await MainWindow.PickFolderAsync();
        if (!string.IsNullOrEmpty(path))
        {
            RelocatePathBox.Text = path;
            ViewModel.RelocateDestinationPath = path;
        }
    }

    private async void RelocateRepoButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.RelocateDestinationPath = RelocatePathBox.Text;
        await ViewModel.RelocateRepositoryAsync();
        RelocatePathBox.Text = ViewModel.RelocateDestinationPath;
        SyncUi();
    }

    private void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(RetentionCountBox.Text, out var retention)) ViewModel.RetentionMaxSnapshots = retention;
        if (int.TryParse(DefaultLanPortBox.Text, out var port)) ViewModel.LanPort = port;
        ViewModel.AutoBackupOnConnect = AutoBackupToggle.IsChecked == true;
        ViewModel.CustomAdbPath = CustomAdbPathBox.Text;
        ViewModel.LanHost = DefaultLanHostBox.Text;
        ViewModel.SavePreferences();
        SettingsStatusText.Text = ViewModel.StatusMessage;
    }

    private async void ApplyRetentionAllButton_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(RetentionCountBox.Text, out var retention)) ViewModel.RetentionMaxSnapshots = retention;
        await ViewModel.ApplyRetentionToAllDevicesAsync();
        SettingsStatusText.Text = ViewModel.StatusMessage;
    }

    private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressThemeChange) return;
        var tag = (ThemeComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (!string.IsNullOrEmpty(tag))
        {
            ViewModel.SetTheme(tag);
            SettingsStatusText.Text = ViewModel.StatusMessage;
        }
    }

    private void ClearPairingTokensButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ClearPairedTokens();
        SettingsStatusText.Text = ViewModel.StatusMessage;
    }
}
