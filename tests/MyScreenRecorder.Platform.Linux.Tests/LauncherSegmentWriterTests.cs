using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using MyScreenRecorder.Audio;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Recording;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LauncherSegmentWriterTests : IDisposable
{
    private const string FakeFfmpeg = """
        #!/bin/sh
        for last; do :; done
        echo "segment warning" >&2
        printf 'seg' > "$last"
        echo total_size=1234
        while read -r line; do
          if [ "$line" = q ]; then break; fi
        done
        exit 0
        """;

    private readonly DirectoryInfo _root;

    public LauncherSegmentWriterTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the fake ffmpeg is a POSIX shell script");
        _root = Directory.CreateTempSubdirectory("msr-launcher-segment-");
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    private sealed class NoCaptures : IAudioCaptureFactory
    {
        public IAudioCapture Open(string deviceId, bool loopback) => throw new InvalidOperationException("no audio in this test");
    }

    [Fact]
    public async Task A_segment_started_from_a_pool_thread_stops_by_q_through_the_shim()
    {
        var ffmpeg = Path.Combine(_root.FullName, "ffmpeg");
        LinuxChildProcessLauncherTests.WriteExecutable(ffmpeg, FakeFfmpeg.Replace("\r\n", "\n") + "\n");
        var parts = Path.Combine(_root.FullName, "parts");
        var launcher = LinuxChildProcessLauncher.Create();
        Assert.True(launcher.UsesParentDeathSignal);
        using var audio = new AudioEngine(new NoCaptures());
        var target = new CaptureTarget(TargetKind.Region, new System.Drawing.Rectangle(0, 0, 640, 480), "x", new[] { 1 });
        var writer = new SegmentWriter(ffmpeg, parts, 0, target, VideoQuality.P480, AudioQuality.Aac128, audio, Guid.NewGuid().ToString("N"), launcher, null!, new X11Grab(":0"));
        string? fault = null;
        writer.Faulted += f => fault = f;

        await Task.Run(writer.StartAsync, TestContext.Current.CancellationToken);
        var stop = new Stopwatch();
        try
        {
            await Task.Delay(500, TestContext.Current.CancellationToken);
            stop.Start();
            await writer.StopAsync();
            stop.Stop();
        }
        finally
        {
            await writer.StopAsync();
        }

        Assert.True(stop.Elapsed < TimeSpan.FromSeconds(5), "stop took " + stop.Elapsed + " (q did not reach the fake, the 15 s kill fallback ran)");

        Assert.Null(fault);
        Assert.Equal(3, writer.FinalBytes);
        Assert.Equal("seg", File.ReadAllText(Path.Combine(parts, "seg_000.mkv")));
        Assert.Contains("[seg_000] segment warning", File.ReadAllText(Path.Combine(parts, "ffmpeg.log")));
    }
}
