using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Platform.Linux.TestHost;

internal static class Program
{
    public static int Main(string[] args)
    {
        var launcher = args[0] switch
        {
            "wrapped" => LinuxChildProcessLauncher.Create(),
            "fallback" => new LinuxChildProcessLauncher(null),
            _ => throw new ArgumentException("first argument: wrapped or fallback"),
        };
        if (args[0] == "wrapped" && !launcher.UsesParentDeathSignal)
        {
            Console.Error.WriteLine("setpriv with --pdeathsig not found");
            return 2;
        }

        // The parent-death signal is re-sent each time the child moves to another exiting host thread; the idle Linux app has 19 threads.
        for (var i = 0; i < 20; i++)
        {
            new Thread(() => Thread.Sleep(Timeout.Infinite)) { IsBackground = true }.Start();
        }

        var start = new ProcessStartInfo(args[1]) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in args.Skip(2))
        {
            start.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = start };
        Task.Run(async () =>
        {
            await Task.Delay(10).ConfigureAwait(false);
            launcher.Start(process);
        }).GetAwaiter().GetResult();

        Drain(process.StandardOutput.BaseStream);
        Drain(process.StandardError.BaseStream);
        Console.WriteLine("CHILD " + process.Id);
        Console.ReadLine();
        return 0;
    }

    private static void Drain(Stream stream)
    {
        new Thread(() =>
        {
            try
            {
                stream.CopyTo(Stream.Null);
            }
            catch (IOException)
            {
            }
        }) { IsBackground = true }.Start();
    }
}
