using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
public sealed class LauncherHostProcessTests
{
    private static string Metadata(string key) => typeof(LauncherHostProcessTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!;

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

    private static string? FindFfmpeg()
    {
        var pinned = Path.Combine(Metadata("RepositoryRoot"), "tools", "linux", "ffmpeg");
        if (File.Exists(pinned))
        {
            return pinned;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted)
            .Select(directory => Path.Combine(directory, "ffmpeg"))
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
        var ffmpeg = FindFfmpeg();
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
                var (_, probe) = Run(ffmpeg!, "-hide_banner", "-i", output);
                Assert.Matches(new Regex(@"Duration: \d\d:\d\d:\d\d\.\d\d"), probe);
                var (decodeCode, decodeErr) = Run(ffmpeg!, "-v", "error", "-i", output, "-f", "null", "-");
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

    private static (int ExitCode, string Error) Run(string file, params string[] arguments)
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
        return (process.ExitCode, error.Result);
    }
}
