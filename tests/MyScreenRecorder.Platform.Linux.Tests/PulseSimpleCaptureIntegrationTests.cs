using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
public sealed class PulseSimpleCaptureIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC3_default_source_and_sink_monitor_deliver_float32_48khz_stereo_within_100ms(bool loopback)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "PulseAudio capture needs Linux");
        Assert.SkipUnless(LinuxAppProcessTests.OnPath("pactl"), "needs pactl 16 or later on PATH with --format=json");
        Assert.SkipUnless(PulseSimpleLoaded(), "needs libpulse-simple.so.0");
        var info = await RunPactl("info");
        Assert.SkipUnless(info.ExitCode == 0, "needs a running PulseAudio/PipeWire server");
        var sources = await RunPactl("--format=json", "list", "sources");
        var sinks = await RunPactl("--format=json", "list", "sinks");
        Assert.SkipUnless(sources.ExitCode == 0 && sinks.ExitCode == 0, "needs pactl 16 or later on PATH with --format=json");
        var defaultSource = await RunPactl("get-default-source");
        var defaultSink = await RunPactl("get-default-sink");
        var sourceName = defaultSource.Output.Trim();
        var sinkName = defaultSink.Output.Trim();
        Assert.SkipUnless(defaultSource.ExitCode == 0 && defaultSink.ExitCode == 0 && sourceName.Length > 0 && sinkName.Length > 0, "needs a default source and a default sink monitor");
        var sourcePresent = JsonDocument.Parse(sources.Output).RootElement.EnumerateArray().Any(source => source.GetProperty("name").GetString() == sourceName);
        string? monitor = null;
        using (var document = JsonDocument.Parse(sinks.Output))
        {
            monitor = document.RootElement.EnumerateArray()
                .Where(sink => sink.GetProperty("name").GetString() == sinkName)
                .Select(sink => sink.GetProperty("monitor_source").GetString())
                .SingleOrDefault();
        }
        Assert.SkipUnless(sourcePresent && !string.IsNullOrEmpty(monitor), "needs a default source and a default sink monitor");

        var catalog = new PactlDeviceCatalog();
        var id = loopback ? catalog.DefaultOutputId() : catalog.DefaultInputId();
        Assert.Equal(loopback ? monitor : sourceName, id);
        Assert.Null(catalog.LastError);
        var factory = new PulseSimpleCaptureFactory(catalog);
        using var capture = factory.Open(id!, loopback);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, capture.Format.Encoding);
        Assert.Equal(48000, capture.Format.SampleRate);
        Assert.Equal(32, capture.Format.BitsPerSample);
        Assert.Equal(2, capture.Format.Channels);
        Assert.Equal(8, capture.Format.BlockAlign);

        var watch = Stopwatch.StartNew();
        var first = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        long totalBytes = 0;
        var invalidChunks = 0;
        var stopped = 0;
        capture.DataAvailable += (_, bytes) =>
        {
            if (bytes == 0 || bytes % 8 != 0)
            {
                invalidChunks++;
            }
            Interlocked.Add(ref totalBytes, bytes);
            first.TrySetResult(watch.ElapsedMilliseconds);
        };
        capture.Stopped += () => stopped++;
        long firstMilliseconds;
        try
        {
            capture.Start();
            firstMilliseconds = await first.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            var remaining = Math.Max(0, 1000 - (int)watch.ElapsedMilliseconds);
            await Task.Delay(remaining, TestContext.Current.CancellationToken);
        }
        finally
        {
            capture.Stop();
        }

        Assert.InRange(firstMilliseconds, 0, 100);
        Assert.True(totalBytes >= 300000, $"only {totalBytes} audio bytes arrived during the 1 s capture");
        Assert.Equal(0, invalidChunks);
        Assert.Equal(1, stopped);
    }

    private static bool PulseSimpleLoaded()
    {
        if (!NativeLibrary.TryLoad("libpulse-simple.so.0", out var library))
        {
            return false;
        }

        NativeLibrary.Free(library);
        return true;
    }

    private static async Task<(int ExitCode, string Output)> RunPactl(params string[] arguments)
    {
        var start = new ProcessStartInfo("pactl")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["LC_ALL"] = "C";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        await Task.WhenAll(output, error);
        return (process.ExitCode, output.Result);
    }
}
