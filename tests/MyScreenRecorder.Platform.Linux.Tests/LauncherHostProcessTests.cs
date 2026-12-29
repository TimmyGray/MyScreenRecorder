using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
public sealed class LauncherHostProcessTests
{
    [Fact]
    public void BrokenPipeDoesNotTerminateHost()
    {
        using var host = StartHost("pipe-broken");
        try
        {
            Assert.True(host.WaitForExit(5000));
            Assert.Equal(0, host.ExitCode);
        }
        finally { KillHost(host); }
    }

    [Fact]
    public void ReplacingStdinDuringGraceNeverWritesToReplacement()
    {
        var executable = Path.Combine(Metadata("TestHostDirectory"), "MyScreenRecorder.Platform.Linux.TestHost");
        var root = Path.Combine(Path.GetTempPath(), "msr-sweep-" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(root, ".parts", "2026-12-29_01-02-03", "seg_000.mkv");
        using var host = StartProbeHost("pipe-swap", target, true);
        try
        {
            Assert.Equal("READY", ReadProbeLine(host));
            var swapped = false;
            using var inspection = OrphanProcessInspection.Create(root, executable, null);
            Assert.NotNull(inspection);
            var clock = Stopwatch.StartNew();
            var result = OrphanFfmpegSweep.Run(inspection, () => clock.Elapsed, delay =>
            {
                if (!swapped)
                {
                    swapped = true;
                    host.StandardInput.WriteLine("swap");
                    host.StandardInput.Flush();
                    Assert.Equal("SWAPPED", ReadProbeLine(host));
                }
                Thread.Sleep(delay);
            });
            Assert.True(swapped);
            Assert.Equal(OrphanSweepResult.Blocked, result);
            Assert.True(host.WaitForExit(5000));
            Assert.Equal("EMPTY", ReadProbeLine(host));
            Assert.Equal(0, host.ExitCode);
        }
        finally
        {
            if (!host.HasExited) { host.Kill(); host.WaitForExit(); }
        }
    }

    [Fact]
    public void SweepQuitsOnlyMarkedFixtureAndPreservesFiles()
    {
        var executable = Path.Combine(Metadata("TestHostDirectory"), "MyScreenRecorder.Platform.Linux.TestHost");
        var root = Directory.CreateTempSubdirectory("msr-sweep-");
        Process? candidate = null;
        Process? unrelated = null;
        try
        {
            var parts = root.CreateSubdirectory(".parts/2026-12-29_01-02-03");
            var segment = Path.Combine(parts.FullName, "seg_000.mkv");
            var files = new[] { segment, Path.Combine(parts.FullName, "ffmpeg.log"), Path.Combine(parts.FullName, "list.txt"),
                Path.Combine(root.FullName, "REC_completed.mp4") };
            foreach (var path in files) File.WriteAllText(path, "fixture");
            candidate = StartProbeHost("pipe-quit", segment, true);
            unrelated = StartProbeHost("pipe-quit", segment, false);
            Assert.Equal("READY", ReadProbeLine(candidate));
            Assert.Equal("READY", ReadProbeLine(unrelated));
            Assert.Equal(OrphanSweepResult.Clear, OrphanFfmpegSweep.Run(executable, root.FullName, null));
            Assert.True(candidate.WaitForExit(5000));
            Assert.Equal("QUIT", ReadProbeLine(candidate));
            Assert.Equal(0, candidate.ExitCode);
            Assert.False(unrelated.HasExited);
            foreach (var path in files) Assert.Equal("fixture", File.ReadAllText(path));
        }
        finally
        {
            foreach (var child in new[] { candidate, unrelated })
            {
                if (child is null) continue;
                using (child) KillHost(child);
            }
            root.Delete(true);
        }
    }

    private static string? ReadProbeLine(Process host) =>
        host.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();

    private static Process StartProbeHost(string mode, string target, bool marked)
    {
        var start = HostStartInfo(mode, target);
        if (marked) start.Environment[SegmentOwnership.Marker] = "v1:2147483647";
        else start.Environment.Remove(SegmentOwnership.Marker);
        return Process.Start(start)!;
    }

    [Theory]
    [InlineData("video")]
    [InlineData("audio")]
    [InlineData("stalled")]
    public async Task Recover_real_segment_after_the_fallback_host_dies(string input)
    {
        var ffmpeg = FindTool("ffmpeg");
        var ffprobe = FindTool("ffprobe");
        Assert.SkipUnless(ffmpeg is not null && ffprobe is not null, "needs ffmpeg with lavfi, unix and libx264, and ffprobe");
        var root = Directory.CreateTempSubdirectory("msr-orphan-");
        var pid = 0;
        try
        {
            var parts = root.CreateSubdirectory(".parts/2026-12-29_01-02-03");
            var segment = Path.Combine(parts.FullName, "seg_000.mkv");
            var token = TestContext.Current.CancellationToken;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var audio = input == "video" ? null : new UnixSocketPipeFactory(root.FullName).Create("fixture", 0);
            var args = new List<string> { "fallback-marked", ffmpeg, root.FullName, "-hide_banner", "-loglevel", "error", "-y" };
            if (audio is not null)
                args.AddRange(["-f", "f32le", "-ar", "48000", "-ac", "2", "-thread_queue_size", "1024", "-i", audio.FfmpegInput]);
            args.AddRange(["-re", "-f", "lavfi", "-i", "testsrc2=size=128x72:rate=15", "-t", "15",
                "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-flush_packets", "1", segment]);
            using var host = StartHost(args.ToArray());
            try
            {
                pid = ReadChild(host);
                if (audio is not null)
                {
                    await audio.WaitForConnectionAsync(timeout.Token);
                    if (input == "audio")
                        await audio.Stream.WriteAsync(new byte[48000 * 2 * sizeof(float) * 3], timeout.Token);
                }
                if (input != "stalled")
                {
                    while (!File.Exists(segment) || new FileInfo(segment).Length == 0) await Task.Delay(20, timeout.Token);
                    await Task.Delay(1000, timeout.Token);
                }

                using var proc = LinuxProcessProbe.OpenDirectory("/proc");
                Assert.NotNull(proc);
                using var childDir = LinuxProcessProbe.OpenDirectory(proc, pid.ToString(), out _);
                Assert.NotNull(childDir);
                Assert.True(LinuxProcessProbe.IdentityPath(ffmpeg, out var expected));
                Assert.True(LinuxProcessProbe.IdentityAt(childDir, "exe", out var actual));
                Assert.True(LinuxProcessProbe.Same(expected, actual));
                var argv = LinuxProcessProbe.Read(childDir, "cmdline", 16384);
                Assert.NotNull(argv);
                Assert.True(ProcessEvidence.HasSegmentDestination(argv, root.FullName));
                using var original = LinuxProcessProbe.PinPipe(childDir.DangerousGetHandle().ToInt32());
                Assert.NotNull(original);
                KillHost(host);
                if (input == "audio") audio!.Dispose();
                Assert.True(LinuxChildProcessLauncherTests.Alive(pid));
                Assert.True(original.Matches(childDir));
                var result = OrphanFfmpegSweep.Run(ffmpeg, root.FullName, null);
                if (input == "stalled")
                {
                    Assert.Equal(OrphanSweepResult.Blocked, result);
                    Assert.True(LinuxChildProcessLauncherTests.Alive(pid));
                    audio!.Dispose();
                    Assert.True(LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(5)));
                    Assert.Equal(OrphanSweepResult.Clear, OrphanFfmpegSweep.Run(ffmpeg, root.FullName, null));
                    return;
                }
                Assert.Equal(OrphanSweepResult.Clear, result);
                Assert.True(LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(2)));
                var probe = Run(ffprobe, "-v", "error", "-show_entries", "stream=codec_name", "-of", "csv=p=0", segment);
                Assert.Equal(0, probe.ExitCode);
                Assert.Contains("h264", probe.Output);
                Assert.Equal(input == "audio", probe.Output.Contains("aac", StringComparison.Ordinal));
                var decode = Run(ffmpeg, "-nostdin", "-v", "error", "-xerror", "-i", segment, "-f", "null", "-");
                Assert.True(decode.ExitCode == 0, decode.Error);
            }
            finally { KillHost(host); }
        }
        finally
        {
            if (pid == 0 || LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(18))) root.Delete(true);
        }
    }

    private static string Metadata(string key) => typeof(LauncherHostProcessTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!;

    private static Process StartHost(params string[] arguments) => Process.Start(HostStartInfo(arguments))!;

    private static ProcessStartInfo HostStartInfo(params string[] arguments)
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
        return start;
    }

    private static int ReadChild(Process host)
    {
        var line = host.StandardOutput.ReadLine();
        if (line is null || !line.StartsWith("CHILD ", StringComparison.Ordinal))
        {
            Assert.Fail("host said: " + line + " stderr: " + (host.WaitForExit(5000) ? host.StandardError.ReadToEnd() : "<running>"));
        }

        return int.Parse(line.Substring(6));
    }

    private static void KillHost(Process host)
    {
        if (!host.HasExited)
        {
            host.Kill();
        }

        host.WaitForExit();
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

    [Fact]
    public void AC1_a_child_started_from_a_pool_thread_is_alive_after_30_seconds()
    {
        using var host = StartHost("wrapped", "/bin/sleep", "120");
        var sleep = 0;
        try
        {
            var shim = ReadChild(host);
            sleep = LinuxChildProcessLauncherTests.WaitForProcessNamed(shim, "sleep");
            Assert.NotEqual(shim, sleep);
            Thread.Sleep(30_000);
            Assert.True(LinuxChildProcessLauncherTests.Alive(shim), "shim died");
            Assert.True(LinuxChildProcessLauncherTests.Alive(sleep), "sleep died");
            host.StandardInput.WriteLine();
            Assert.True(host.WaitForExit(5000), "the host did not exit within 5 s");
            Assert.Equal(0, host.ExitCode);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(sleep, TimeSpan.FromSeconds(1)), "sleep outlived a normal host exit");
        }
        finally
        {
            KillHost(host);
            if (sleep != 0)
            {
                LinuxChildProcessLauncherTests.KillIfNamed(sleep, "sleep");
            }
        }
    }

    [Fact]
    public void AC2_ffmpeg_dies_within_1s_of_SIGKILL_of_the_host_and_leaves_a_valid_mkv()
    {
        var ffmpeg = FindTool("ffmpeg");
        Assert.SkipUnless(ffmpeg is not null, "needs an ffmpeg with lavfi and libx264 (tools/linux/ffmpeg or PATH)");
        var dir = Directory.CreateTempSubdirectory("msr-launcher-");
        try
        {
            var output = Path.Combine(dir.FullName, "seg_000.mkv");
            using var host = StartHost("wrapped", ffmpeg!, "-hide_banner", "-loglevel", "error", "-y", "-re", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=15", "-map", "0:v", "-vf", "scale=-2:'min(720,ih)':flags=bicubic,format=yuv420p", "-c:v", "libx264", "-preset", "veryfast", "-crf", "28", "-g", "30", "-x264-params", "sliced-threads=1", "-progress", "pipe:1", "-nostats", output);
            var child = 0;
            try
            {
                var shim = ReadChild(host);
                child = LinuxChildProcessLauncherTests.WaitForProcessNamed(shim, "ffmpeg");
                Thread.Sleep(3000);
                host.Kill();
                Assert.True(LinuxChildProcessLauncherTests.WaitGone(child, TimeSpan.FromSeconds(1)), "ffmpeg alive 1 s after SIGKILL of the host");
                var (_, probe, _) = Run(ffmpeg!, "-hide_banner", "-i", output);
                Assert.Matches(new Regex(@"Duration: \d\d:\d\d:\d\d\.\d\d"), probe);
                var (decodeCode, decodeErr, _) = Run(ffmpeg!, "-v", "error", "-i", output, "-f", "null", "-");
                Assert.Equal(0, decodeCode);
                Assert.Equal(string.Empty, decodeErr);
            }
            finally
            {
                KillHost(host);
                if (child != 0)
                {
                    LinuxChildProcessLauncherTests.KillIfNamed(child, "ffmpeg");
                    LinuxChildProcessLauncherTests.WaitGone(child, TimeSpan.FromSeconds(5));
                }
            }
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void AC3_fallback_children_are_unwrapped_and_die_on_normal_host_exit()
    {
        using var host = StartHost("fallback", "/bin/sleep", "120");
        var child = 0;
        try
        {
            child = ReadChild(host);
            Assert.Equal("sleep", LinuxChildProcessLauncherTests.Comm(child));
            host.StandardInput.WriteLine();
            Assert.True(host.WaitForExit(5000), "the host did not exit within 5 s");
            Assert.Equal(0, host.ExitCode);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(child, TimeSpan.FromSeconds(1)), "unwrapped child outlived ProcessExit");
        }
        finally
        {
            KillHost(host);
            if (child != 0)
            {
                LinuxChildProcessLauncherTests.KillIfNamed(child, "sleep");
            }
        }
    }

    private static (int ExitCode, string Error, string Output) Run(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        process.WaitForExit();
        output.Wait(TestContext.Current.CancellationToken);
        return (process.ExitCode, error.Result, output.Result);
    }
}
