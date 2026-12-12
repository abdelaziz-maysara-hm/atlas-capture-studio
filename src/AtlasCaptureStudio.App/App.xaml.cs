using System.Windows;
using AtlasCaptureStudio.Services;
using AtlasCaptureStudio.ViewModels;

namespace AtlasCaptureStudio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Atlas Capture Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        var dark = ThemeSettings.LoadDark();
        ThemeManager.Apply(dark);
        var dialogs = new WindowsDialogs();
        var runtime = new FfmpegRuntime();
        runtime.Refresh();
        var host = new CaptureHost();
        var shell = new ShellViewModel(runtime, dialogs, host, dark);
        var window = new MainWindow { DataContext = shell };
        host.Attach(window);
        MainWindow = window;
        window.Show();
    }
}
