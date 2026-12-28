using System;
using System.IO;
using Avalonia;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Linux;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var session = SessionCheck.Evaluate(SessionCheck.ReadProcessEnvironment());
        return Run(session, args, () => LinuxInstanceLock.Acquire(), StartAvalonia, Console.Error);
    }

    internal static int Run(SessionCheckResult session, string[] args, Func<IDisposable> acquire, Func<SessionCheckResult, string[], int> start, TextWriter errorOutput)
    {
        if (session.Kind == SessionKind.NoDisplay)
        {
            errorOutput.WriteLine(session.Message);
            return 1;
        }

        IDisposable instanceLock;
        try
        {
            instanceLock = acquire();
        }
        catch (LinuxInstanceOccupiedException)
        {
            errorOutput.WriteLine("ERROR: MyScreenRecorder instance lock is already in use.");
            return 1;
        }
        catch (Exception error)
        {
            errorOutput.WriteLine("ERROR: Could not acquire MyScreenRecorder instance lock: " + error.Message);
            return 1;
        }

        using (instanceLock)
        try
        {
            return start(session, args);
        }
        catch (Exception error) when (error.Message == "XOpenDisplay failed")
        {
            errorOutput.WriteLine("ERROR: Could not open DISPLAY '" + Environment.GetEnvironmentVariable(SessionCheck.DisplayVariable) + "'. MyScreenRecorder needs a reachable Xorg (X11) session.");
            return 1;
        }
    }

    // Kept out of Main: compiling a method loads the assemblies it references, and the NoDisplay exit must not depend on Avalonia loading.
    private static int StartAvalonia(SessionCheckResult session, string[] args)
    {
        return AppBuilder.Configure(() => new App { Session = session })
            .UsePlatformDetect()
            .StartWithClassicDesktopLifetime(args);
    }
}
