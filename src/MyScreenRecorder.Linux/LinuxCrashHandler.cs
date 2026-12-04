using System;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Threading;

namespace MyScreenRecorder.Linux;

internal static class LinuxCrashHandler
{
    internal static void Register(Func<Window?> mainWindow)
    {
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            args.Handled = true;
            ShowRecoverable(mainWindow(), Text(args.Exception));
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => ShowFatal(mainWindow, Text(args.ExceptionObject));
    }

    internal static string Text(object? error) => error?.ToString() ?? "Unknown error";

    private static void ShowRecoverable(Window? owner, string text)
    {
        var dialog = new CrashWindow(text);
        if (owner is null)
        {
            dialog.Show();
        }
        else
        {
            _ = dialog.ShowDialog(owner);
        }
    }

    private static void ShowFatal(Func<Window?> mainWindow, string text)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            ShowRecoverable(mainWindow(), text);
            return;
        }

        using var closed = new ManualResetEventSlim();
        try
        {
            Dispatcher.UIThread.Post(() =>
            {
                var dialog = new CrashWindow(text);
                dialog.Closed += (_, _) => closed.Set();
                var owner = mainWindow();
                if (owner is null)
                {
                    dialog.Show();
                }
                else
                {
                    _ = dialog.ShowDialog(owner);
                }
            });
            // A blocked UI thread must not hang the process forever; the runtime exits after the bound.
            closed.Wait(TimeSpan.FromMinutes(2));
        }
        catch
        {
            Console.Error.WriteLine(text);
        }
    }
}
