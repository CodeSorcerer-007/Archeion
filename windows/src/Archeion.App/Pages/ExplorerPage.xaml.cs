using System.Runtime.InteropServices.WindowsRuntime;
using Archeion_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace Archeion_App.Pages;

public sealed partial class ExplorerPage : Page
{
    public ExplorerViewModel ViewModel { get; } = new();

    public ExplorerPage()
    {
        InitializeComponent();
        Loaded += ExplorerPage_Loaded;
    }

    private async void ExplorerPage_Loaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync();
        SnapshotComboBox.ItemsSource = ViewModel.Snapshots;
        SnapshotComboBox.SelectedItem = ViewModel.SelectedSnapshot;
        CategoryComboBox.ItemsSource = ViewModel.CategoryFilters;
        CategoryComboBox.SelectedItem = ViewModel.SelectedCategoryFilter;
        await SyncPreviewAndListAsync();
    }

    private async Task SyncPreviewAndListAsync()
    {
        ExplorerStatusText.Text = ViewModel.StatusMessage;
        ExplorerItemsListView.ItemsSource = ViewModel.Items;
        if (ViewModel.SelectedItem != null)
        {
            ExplorerItemsListView.SelectedItem = ViewModel.SelectedItem;
        }
        InspectorDetailsText.Text = ViewModel.InspectorText;
        PreviewContentBox.Text = ViewModel.PreviewText;
        ExportPathBox.Text = ViewModel.ExportDestinationPath;

        if (ViewModel.PreviewImageBytes is { Length: > 0 } imgBytes)
        {
            try
            {
                using var stream = new InMemoryRandomAccessStream();
                await stream.WriteAsync(imgBytes.AsBuffer());
                stream.Seek(0);
                var bmp = new BitmapImage();
                await bmp.SetSourceAsync(stream);
                PreviewImage.Source = bmp;
                PreviewImage.Visibility = Visibility.Visible;
            }
            catch
            {
                PreviewImage.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            PreviewImage.Source = null;
            PreviewImage.Visibility = Visibility.Collapsed;
        }
    }

    private async void SnapshotComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SnapshotComboBox.SelectedItem is SnapshotDisplayItem snap &&
            snap.Snapshot.Id != ViewModel.SelectedSnapshot?.Snapshot.Id)
        {
            ViewModel.SelectedSnapshot = snap;
            await ViewModel.LoadItemsAsync();
            await SyncPreviewAndListAsync();
        }
    }

    private async void CategoryComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryComboBox.SelectedItem is CategoryFilterOption cat &&
            cat.Category != ViewModel.SelectedCategoryFilter?.Category)
        {
            ViewModel.SelectedCategoryFilter = cat;
            await ViewModel.LoadItemsAsync();
            await SyncPreviewAndListAsync();
        }
    }

    private async void ApplyFilterButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SearchQuery = SearchBox.Text;
        await ViewModel.LoadItemsAsync();
        await SyncPreviewAndListAsync();
    }

    private async void ExplorerItemsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ExplorerItemsListView.SelectedItem is ExplorerItemDisplay item &&
            item.Item.Id != ViewModel.SelectedItem?.Item.Id)
        {
            await ViewModel.SelectAndPreviewItemAsync(item);
            await SyncPreviewAndListAsync();
        }
    }

    private async void ExportItemButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ExportDestinationPath = ExportPathBox.Text;
        if (string.IsNullOrWhiteSpace(ViewModel.ExportDestinationPath) && ViewModel.SelectedItem != null)
        {
            var ext = Path.GetExtension(ViewModel.SelectedItem.LogicalPath);
            if (string.IsNullOrEmpty(ext)) ext = ".bin";
            var picked = await MainWindow.PickSaveFileAsync(Path.GetFileNameWithoutExtension(ViewModel.SelectedItem.LogicalPath), "Exported File", ext);
            if (!string.IsNullOrEmpty(picked))
            {
                ViewModel.ExportDestinationPath = picked;
                ExportPathBox.Text = picked;
            }
        }
        await ViewModel.ExportSelectedItemAsync();
        ExplorerStatusText.Text = ViewModel.StatusMessage;
    }
}
