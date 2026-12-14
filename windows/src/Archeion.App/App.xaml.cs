using Microsoft.UI.Xaml;

namespace Archeion_App;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += App_UnhandledException;
    }

    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".archeion");
            Directory.CreateDirectory(dir);
            File.WriteAllText(
                Path.Combine(dir, "last_unhandled.log"),
                $"{DateTimeOffset.UtcNow:o}\n{e.Message}\n{e.Exception}");
        }
        catch { }
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }
}
