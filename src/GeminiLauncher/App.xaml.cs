using System.Windows;
using System.Windows.Threading;
using GeminiLauncher.Services;

namespace GeminiLauncher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        try
        {
            base.OnStartup(e);
            MainWindow = new MainWindow();
            MainWindow.Show();
        }
        catch (Exception exception)
        {
            StartupDiagnostics.TryWrite("Startup failed", exception);
            MessageBox.Show(
                $"Gemini Launcher could not start.\n\n{exception.Message}\n\nDetails were written to:\n{StartupDiagnostics.LogPath}",
                "Gemini Launcher",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        StartupDiagnostics.TryWrite("Unhandled UI exception", e.Exception);
        MessageBox.Show(
            $"Gemini Launcher encountered an unexpected error.\n\n{e.Exception.Message}\n\nDetails were written to:\n{StartupDiagnostics.LogPath}",
            "Gemini Launcher",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
