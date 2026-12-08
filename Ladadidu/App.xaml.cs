using System;
using System.Windows;
using System.Windows.Threading;

namespace Lyrinote;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        this.DispatcherUnhandledException += App_DispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Terjadi kesalahan pada aplikasi:\n\n{e.Exception.Message}\n\nDetail:\n{e.Exception.InnerException?.Message ?? e.Exception.Message}",
            "Lyrinote - Peringatan",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

        e.Handled = true; // Mencegah aplikasi force close secara mendadak
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            MessageBox.Show(
                $"Terjadi kesalahan kritis:\n\n{ex.Message}",
                "Lyrinote - Kesalahan Kritis",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
