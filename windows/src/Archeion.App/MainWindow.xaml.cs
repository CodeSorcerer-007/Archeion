using Archeion_App.Pages;
using Archeion_App.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Archeion_App;

public sealed partial class MainWindow : Window
{
    public new static MainWindow? Current { get; private set; }
    public static nint WindowHandle => Current != null ? WindowNative.GetWindowHandle(Current) : IntPtr.Zero;

    public MainWindow()
    {
        Current = this;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon("Assets/AppIcon.ico");

        AppServices.NavigationRequested += OnNavigationRequested;
        AppServices.SessionStateChanged += UpdateSessionBadge;
        AppServices.ThemeChangeRequested += ApplyTheme;
        Closed += MainWindow_Closed;

        ApplyTheme(AppServices.Settings.ThemeMode);
        UpdateSessionBadge();
    }

    public static async Task<string?> PickFolderAsync()
    {
        if (Current == null) return null;
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowHandle);
        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    public static async Task<string?> PickSaveFileAsync(string suggestedFileName, string extensionLabel, string extension)
    {
        if (Current == null) return null;
        var picker = new FileSavePicker
        {
            SuggestedFileName = suggestedFileName
        };
        picker.FileTypeChoices.Add(extensionLabel, new List<string> { extension });
        InitializeWithWindow.Initialize(picker, WindowHandle);
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    private void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        AppServices.NavigationRequested -= OnNavigationRequested;
        AppServices.SessionStateChanged -= UpdateSessionBadge;
        AppServices.ThemeChangeRequested -= ApplyTheme;
        if (ReferenceEquals(Current, this))
        {
            Current = null;
        }
    }

    private void OnNavigationRequested(string tag)
    {
        DispatcherQueue.TryEnqueue(() => NavigateToTag(tag));
    }

    public void NavigateToTag(string tag)
    {
        if (string.Equals(tag, "settings", StringComparison.OrdinalIgnoreCase))
        {
            NavView.SelectedItem = NavView.SettingsItem;
            return;
        }

        foreach (var item in NavView.MenuItems.OfType<NavigationViewItem>())
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                NavView.SelectedItem = item;
                return;
            }
        }
    }

    private void ApplyTheme(string themeMode)
    {
        RootGrid.RequestedTheme = themeMode switch
        {
            "Dark" => ElementTheme.Dark,
            "Light" => ElementTheme.Light,
            _ => ElementTheme.Default
        };
    }

    private void UpdateSessionBadge()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            var session = AppServices.Service.CurrentSession;
            if (session == null)
            {
                SessionStatusBadge.Text = "Vault Locked / Closed";
            }
            else
            {
                var mode = session.Metadata.EncryptionMode == Archeion.Contracts.EncryptionMode.Aes256Gcm
                    ? "Encrypted AES-256-GCM"
                    : "Unencrypted";
                SessionStatusBadge.Text = $"Open: {session.Metadata.DisplayName} ({mode})";
            }
        });
    }

    private void TitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        NavView.IsPaneOpen = !NavView.IsPaneOpen;
    }

    private void TitleBar_BackRequested(TitleBar sender, object args)
    {
        if (NavFrame.CanGoBack)
        {
            NavFrame.GoBack();
        }
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            NavFrame.Navigate(typeof(SettingsPage));
        }
        else if (args.SelectedItem is NavigationViewItem item)
        {
            switch (item.Tag?.ToString())
            {
                case "home":
                    NavFrame.Navigate(typeof(HomePage));
                    break;
                case "devices":
                    NavFrame.Navigate(typeof(DevicesPage));
                    break;
                case "backup":
                    NavFrame.Navigate(typeof(BackupPage));
                    break;
                case "snapshots":
                    NavFrame.Navigate(typeof(SnapshotsPage));
                    break;
                case "explorer":
                    NavFrame.Navigate(typeof(ExplorerPage));
                    break;
                case "compare":
                    NavFrame.Navigate(typeof(ComparePage));
                    break;
                case "restore":
                    NavFrame.Navigate(typeof(RestorePage));
                    break;
                case "diagnostics":
                    NavFrame.Navigate(typeof(DiagnosticsPage));
                    break;
                default:
                    NavFrame.Navigate(typeof(HomePage));
                    break;
            }
        }
    }
}
