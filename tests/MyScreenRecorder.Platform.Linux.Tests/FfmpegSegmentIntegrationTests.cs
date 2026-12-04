using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
public sealed class FfmpegSegmentIntegrationTests
{
    private static string Metadata(string key) => typeof(FfmpegSegmentIntegrationTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!;

    [Fact]
    public async Task AC2_three_seconds_of_sine_through_AudioEngine_make_a_real_segment_with_audio_within_400ms()
    {
        var ffmpeg = FindTool("ffmpeg");
        var ffprobe = FindTool("ffprobe");
        Assert.SkipUnless(ffmpeg is not null && ffprobe is not null, "needs ffmpeg and ffprobe with x11grab/unix (tools/linux or PATH)");
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(LinuxAppProcessTests.OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless((await LinuxAppProcessTests.RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var root = Directory.CreateTempSubdirectory("msr-real-segment-");
        var sessionId = Guid.NewGuid().ToString("N");
        var parts = Path.Combine(root.FullName, "parts");
        var segment = Path.Combine(parts, "seg_000.mkv");
        string? socketPath = null;
        var ffmpegPid = 0;
        Process? host = null;
        try
        {
            host = StartHost("segment", ffmpeg!, parts, Environment.GetEnvironmentVariable("DISPLAY")!, sessionId);
            try
            {
                var started = await ReadLine(host);
                var startedMatch = Regex.Match(started, @"^STARTED (unix:.+) (\d+)$");
                Assert.True(startedMatch.Success, "unexpected STARTED line: " + started);
                socketPath = startedMatch.Groups[1].Value.Substring("unix:".Length);
                var shimPid = int.Parse(startedMatch.Groups[2].Value, CultureInfo.InvariantCulture);
                Assert.Equal("sh", LinuxChildProcessLauncherTests.Comm(shimPid));
                ffmpegPid = LinuxChildProcessLauncherTests.WaitForProcessNamed(shimPid, "ffmpeg");
                Assert.True(File.Exists(socketPath), "the socket named by STARTED does not exist");
                await Task.Delay(3000, TestContext.Current.CancellationToken);
                await host.StandardInput.WriteAsync(Environment.NewLine.AsMemory(), TestContext.Current.CancellationToken);
                var stopped = await ReadLine(host);
                Assert.Equal("STOPPED " + segment, stopped);
                await host.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
                Assert.Equal(0, host.ExitCode);
                Assert.False(File.Exists(socketPath));
                Assert.True(LinuxChildProcessLauncherTests.WaitGone(ffmpegPid, TimeSpan.FromSeconds(1)), "ffmpeg outlived the stopped segment");
            }
            finally
            {
                if (!host.HasExited)
                {
                    host.Kill();
                }

                await host.WaitForExitAsync(TestContext.Current.CancellationToken);
                if (socketPath is not null && File.Exists(socketPath))
                {
                    File.Delete(socketPath);
                }

                if (ffmpegPid != 0)
                {
                    LinuxChildProcessLauncherTests.KillIfNamed(ffmpegPid, "ffmpeg");
                }
            }

            var probe = await Run(ffprobe!, "-v", "error", "-show_entries", "stream=codec_type,codec_name,width,height:stream_tags=DURATION", "-of", "json", segment);
            Assert.Equal(0, probe.ExitCode);
            using var json = JsonDocument.Parse(probe.Output);
            var streams = json.RootElement.GetProperty("streams").EnumerateArray().ToArray();
            var video = streams.Single(stream => stream.GetProperty("codec_type").GetString() == "video");
            var audio = streams.Single(stream => stream.GetProperty("codec_type").GetString() == "audio");
            Assert.Equal("h264", video.GetProperty("codec_name").GetString());
            Assert.Equal(1280, video.GetProperty("width").GetInt32());
            Assert.Equal(720, video.GetProperty("height").GetInt32());
            Assert.Equal("aac", audio.GetProperty("codec_name").GetString());
            var videoDuration = Duration(video);
            var audioDuration = Duration(audio);
            Assert.InRange(videoDuration, 2.8, 4.5);
            Assert.True(audioDuration >= videoDuration - 0.4, $"audio {audioDuration:F3} s ended more than 0.4 s before video {videoDuration:F3} s");
            var decode = await Run(ffmpeg!, "-v", "error", "-i", segment, "-f", "null", "-");
            Assert.Equal(0, decode.ExitCode);
            Assert.Equal(string.Empty, decode.Error);
            var volume = await Run(ffmpeg!, "-hide_banner", "-nostats", "-i", segment, "-map", "0:a:0", "-af", "volumedetect", "-f", "null", "-");
            Assert.Equal(0, volume.ExitCode);
            var match = Regex.Match(volume.Error, @"mean_volume: (-?\d+(?:\.\d+)?) dB");
            Assert.True(match.Success, "volumedetect did not report mean_volume: " + volume.Error);
            var mean = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.InRange(mean, -16.0, -14.0);
        }
        finally
        {
            host?.Dispose();
            root.Delete(recursive: true);
        }
    }

    private static double Duration(JsonElement stream)
    {
        var parts = stream.GetProperty("tags").GetProperty("DURATION").GetString()!.Split(':');
        return int.Parse(parts[0], CultureInfo.InvariantCulture) * 3600 + int.Parse(parts[1], CultureInfo.InvariantCulture) * 60 + double.Parse(parts[2], CultureInfo.InvariantCulture);
    }

    private static Process StartHost(params string[] arguments)
    {
        var executable = Path.Combine(Metadata("TestHostDirectory"), "MyScreenRecorder.Platform.Linux.TestHost");
        Assert.True(File.Exists(executable), "the test host is not built: " + executable);
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Remove("DOTNET_ROOT_X64");
        start.Environment["DOTNET_ROOT"] = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        return Process.Start(start)!;
    }

    private static async Task<string> ReadLine(Process host)
    {
        var line = await host.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        if (line is null)
        {
            await host.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Fail("the test host exited before its protocol line: " + await host.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken));
        }

        return line;
    }

    private static string? FindTool(string name)
    {
        var pinned = Path.Combine(Metadata("RepositoryRoot"), "tools", "linux", name);
        if (File.Exists(pinned))
        {
            return pinned;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted)
            .Select(directory => Path.Combine(directory, name))
            .FirstOrDefault(File.Exists);
    }

    private static async Task<(int ExitCode, string Output, string Error)> Run(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await output, await error);
    }
}
