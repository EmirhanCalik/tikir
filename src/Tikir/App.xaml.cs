using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Tikir.Core;
using Tikir.Native;

namespace Tikir;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Two copies would both react to the trigger and double the rate.
        _singleInstance = new Mutex(initiallyOwned: true, "Local\\Tikir.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            ShowRunningInstance();
            Shutdown();
            return;
        }

        var defaults = AppSettings.CreateDefault(CultureInfo.CurrentUICulture, SystemUsesLightTheme());
        var settings = AppSettings.Load(AppSettings.DefaultPath, defaults);
        MainWindow = new MainWindow(settings, AppSettings.DefaultPath);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private static bool SystemUsesLightTheme() => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not 0;

    private static void ShowRunningInstance()
    {
        using var current = Process.GetCurrentProcess();
        foreach (var process in Process.GetProcessesByName(current.ProcessName))
        {
            using (process)
            {
                if (process.Id != current.Id && process.MainWindowHandle != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(process.MainWindowHandle, NativeMethods.SW_RESTORE);
                    NativeMethods.SetForegroundWindow(process.MainWindowHandle);
                }
            }
        }
    }
}
