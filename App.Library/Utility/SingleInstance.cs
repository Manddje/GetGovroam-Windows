using Microsoft.Extensions.Logging;

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace App.Library.Utility;

/// <summary>
/// One window of the application per user. A second start (the user clicks the icon again, a notification
/// is clicked, the application is started at logon while the user already opened it) shows the window
/// that is there, instead of a second one that works on the same configuration.
/// </summary>
public static class SingleInstance
{
    private static readonly object Sync = new();
    private static EventWaitHandle? handle;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    private const int SW_RESTORE = 9;

    // Local: per logon session, two users on one computer each have their own window
    private static string Name => $"Local\\{Settings.Settings.ApplicationName}-window";

    /// <summary>
    /// Claims the window for this process
    /// </summary>
    /// <returns>False when another process of this user already shows the window; that window is brought to the front</returns>
    public static bool TryClaim()
    {
        try
        {
            if (Claim())
            {
                return true;
            }

            if (ShowOther())
            {
                AppLog.Logger.LogInformation("The application is already running, its window is shown");
                return false;
            }

            // The other process has no window: it is starting, or it is stopping after it started this one
            // (an update, or the first installation, restarts the application). Give it a moment.
            for (var i = 0; i < 40; i++)
            {
                Thread.Sleep(250);
                if (Claim())
                {
                    return true;
                }
            }

            ShowOther();
            AppLog.Logger.LogInformation("The application is already running");
            return false;
        }
        catch (Exception e)
        {
            // Rather two windows than none
            AppLog.Logger.LogWarning(e, "Cannot determine if the application is already running");
            return true;
        }
    }

    /// <summary>
    /// Gives the window up, for the process that is started to take over from this one
    /// </summary>
    public static void Release()
    {
        lock (Sync)
        {
            handle?.Dispose();
            handle = null;
        }
    }

    private static bool Claim()
    {
        lock (Sync)
        {
            // Exists as long as a process holds it, so it never has to be cleaned up after a crash
            var created = new EventWaitHandle(false, EventResetMode.ManualReset, Name, out var createdNew);
            if (createdNew)
            {
                handle = created;
                return true;
            }

            created.Dispose();
            return false;
        }
    }

    private static bool ShowOther()
    {
        using var current = Process.GetCurrentProcess();

        foreach (var process in Process.GetProcessesByName(current.ProcessName))
        {
            using (process)
            {
                try
                {
                    if (process.Id == current.Id || process.SessionId != current.SessionId)
                    {
                        continue;
                    }

                    var window = process.MainWindowHandle;
                    if (window == IntPtr.Zero)
                    {
                        continue;
                    }

                    if (IsIconic(window))
                    {
                        ShowWindow(window, SW_RESTORE);
                    }

                    SetForegroundWindow(window);
                    return true;
                }
                catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception)
                {
                    // The process ended meanwhile, or is not ours to look at
                }
            }
        }

        return false;
    }
}
