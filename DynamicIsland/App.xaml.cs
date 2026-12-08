using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace DynamicIsland;

public partial class App : Application
{
    private static Mutex? _singleInstanceMutex;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

    // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
    private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = (IntPtr)(-4);

    protected override void OnStartup(StartupEventArgs e)
    {
        const string mutexName = "DynamicIsland_SingleInstance_App_Mutex";
        _singleInstanceMutex = new Mutex(true, mutexName, out bool isNewInstance);
        if (!isNewInstance)
        {
            // Instance lain sudah berjalan! Tutup instance kedua agar tidak terjadi konflik
            Shutdown();
            return;
        }

        try
        {
            SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        }
        catch { }

        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "err.log");
            File.WriteAllText(logPath, args.ExceptionObject?.ToString());
        };

        DispatcherUnhandledException += (s, args) =>
        {
            var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "err.log");
            File.WriteAllText(logPath, args.Exception?.ToString());
        };

        base.OnStartup(e);
    }
}
