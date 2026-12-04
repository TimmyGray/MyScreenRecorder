using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using MyScreenRecorder.Recording;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
public static class LinuxFfmpeg
{
    public static FfmpegLocatorOptions LocatorOptions { get; } = new("ffmpeg", null, null, string.Empty);

    public static string? CheckCapabilities(string ffmpegPath, IChildProcessLauncher launcher)
    {
        var devices = Run(ffmpegPath, launcher, "-devices");
        if (!HasX11Grab(devices))
        {
            return UnsupportedMessage(ffmpegPath);
        }

        var protocols = Run(ffmpegPath, launcher, "-protocols");
        return HasUnixInput(protocols) ? null : UnsupportedMessage(ffmpegPath);
    }

    private static string UnsupportedMessage(string ffmpegPath) => $"ERROR: ffmpeg at {ffmpegPath} lacks x11grab/unix support";

    private static bool HasX11Grab(string devices)
    {
        return devices.Split('\n').Any(line =>
        {
            var fields = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return fields.Length >= 2 && fields[1] == "x11grab";
        });
    }

    private static bool HasUnixInput(string protocols)
    {
        var input = false;
        foreach (var line in protocols.Split('\n'))
        {
            var heading = line.TrimEnd('\r');
            if (heading == "Input:")
            {
                input = true;
            }
            else if (heading == "Output:")
            {
                input = false;
            }
            else if (input && heading.Trim() == "unix")
            {
                return true;
            }
        }

        return false;
    }

    private static string Run(string ffmpegPath, IChildProcessLauncher launcher, string query)
    {
        var start = new ProcessStartInfo(ffmpegPath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-hide_banner");
        start.ArgumentList.Add(query);
        using var process = new Process { StartInfo = start };
        launcher.Start(process);
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Task.WhenAll(output, error).GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffmpeg -hide_banner {query} exited with code {process.ExitCode}");
        }

        return output.Result;
    }
}
