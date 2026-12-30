using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
public sealed partial class LinuxAppProcessTests : IDisposable
{
    private DirectoryInfo? _defaultHome;

    public void Dispose() => _defaultHome?.Delete(true);

    private const string NoDisplayMessage = "ERROR: DISPLAY is not set. MyScreenRecorder needs an Xorg (X11) session.";
    private const string WindowTitle = "MY SCREEN RECORDER";

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", null, null)]
    [InlineData(null, "wayland", "wayland-0")]
    [InlineData("", "x11", "")]
    public async Task Without_DISPLAY_the_app_prints_the_message_to_stderr_and_exits_with_1(string? display, string? sessionType, string? waylandDisplay)
    {
        var start = CreateStartInfo(environment =>
        {
            Set(environment, "DISPLAY", display);
            Set(environment, "XDG_SESSION_TYPE", sessionType);
            Set(environment, "WAYLAND_DISPLAY", waylandDisplay);
        });

        await AssertExitsWithNoDisplayMessageAsync(start);
    }

    [Fact]
    public async Task Without_DISPLAY_the_app_exits_with_1_even_when_Avalonia_cannot_be_loaded()
    {
        var copy = Path.Combine(Path.GetTempPath(), "msr-no-avalonia-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyFiles(AppDirectory(), copy);
            var removed = Directory.GetFiles(copy, "Avalonia*.dll");
            Assert.NotEmpty(removed);
            foreach (var file in removed)
            {
                File.Delete(file);
            }

            var start = CreateStartInfo(environment => Set(environment, "DISPLAY", null), copy);

            await AssertExitsWithNoDisplayMessageAsync(start);
        }
        finally
        {
            if (Directory.Exists(copy))
            {
                Directory.Delete(copy, recursive: true);
            }
        }
    }

    private static async Task AssertExitsWithNoDisplayMessageAsync(ProcessStartInfo start)
    {
        using var process = Process.Start(start)!;
        bool exited;
        Task<string> stderr;
        Task<string> stdout;
        try
        {
            stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            exited = process.WaitForExit(TimeSpan.FromSeconds(30));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }

        Assert.True(exited, "the app did not exit within 30 s");
        Assert.Equal(1, process.ExitCode);
        Assert.Equal(NoDisplayMessage + "\n", await stderr);
        Assert.Equal(string.Empty, await stdout);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wayland")]
    public async Task On_an_X11_display_the_app_opens_a_window_titled_MY_SCREEN_RECORDER(string? sessionType)
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");

        var start = CreateStartInfo(environment =>
        {
            Set(environment, "XDG_SESSION_TYPE", sessionType);
            Set(environment, "WAYLAND_DISPLAY", null);
        });
        using var process = Process.Start(start)!;
        try
        {
            var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            var deadline = DateTime.UtcNow.AddSeconds(30);
            var found = false;
            while (!found && DateTime.UtcNow < deadline && !process.HasExited)
            {
                found = await XwininfoFindsAsync(WindowTitle);
                if (!found)
                {
                    await Task.Delay(250, TestContext.Current.CancellationToken);
                }
            }

            Assert.True(found, "no window titled '" + WindowTitle + "' appeared; app exited=" + process.HasExited + " stderr=" + (process.HasExited ? await stderr : "<running>"));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            process.WaitForExit();
        }
    }

    [Fact]
    public async Task Unreachable_DISPLAY_prints_the_exact_error_and_exits_with_1()
    {
        var start = CreateStartInfo(environment =>
        {
            Set(environment, "DISPLAY", ":99");
            Set(environment, "XDG_SESSION_TYPE", "x11");
            Set(environment, "WAYLAND_DISPLAY", null);
        });
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var exited = process.WaitForExit(TimeSpan.FromSeconds(30));
        try
        {
            Assert.True(exited, "the app did not exit within 30 s");
            Assert.Equal(1, process.ExitCode);
            Assert.Equal("ERROR: Could not open DISPLAY ':99'. MyScreenRecorder needs a reachable Xorg (X11) session.\n", await stderr);
            Assert.Equal(string.Empty, await stdout);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }
    }

    [Fact]
    public async Task X11_window_is_full_size_starts_two_idle_default_captures_and_closes_cleanly()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless(OnPath("xprop"), "needs xprop on PATH");
        Assert.SkipUnless(OnPath("wmctrl"), "needs wmctrl on PATH");
        Assert.SkipUnless(OnPath("pactl"), "needs pactl 16 or later on PATH with --format=json");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var home = Directory.CreateTempSubdirectory("msr-app-ready-");
        try
        {
            var config = Path.Combine(home.FullName, ".config");
            var helpers = home.CreateSubdirectory("helpers");
            var marker = Path.Combine(home.FullName, "pactl-called");
            LinuxChildProcessLauncherTests.WriteExecutable(Path.Combine(helpers.FullName, "pactl"),
                "#!/bin/sh\nprintf called > \"$MSR_PACTL_MARKER\"\nexit 97\n");
            var trapPath = helpers.FullName + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
            var control = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
            control.ArgumentList.Add("-c");
            control.ArgumentList.Add("pactl");
            control.Environment["PATH"] = trapPath;
            control.Environment["MSR_PACTL_MARKER"] = marker;
            using (var probe = Process.Start(control)!)
            {
                await probe.WaitForExitAsync(TestContext.Current.CancellationToken);
                Assert.Equal(97, probe.ExitCode);
                Assert.True(File.Exists(marker));
            }
            File.Delete(marker);
            Directory.CreateDirectory(config);
            Directory.CreateDirectory(Path.Combine(home.FullName, "Videos"));
            var start = CreateStartInfo(environment =>
            {
                Set(environment, "HOME", home.FullName);
                Set(environment, "XDG_CONFIG_HOME", config);
                Set(environment, "PATH", trapPath);
                Set(environment, "MSR_PACTL_MARKER", marker);
                Set(environment, "XDG_SESSION_TYPE", "x11");
                Set(environment, "WAYLAND_DISPLAY", null);
            });
            using var process = Process.Start(start)!;
            var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            try
            {
                var window = await WaitForOwnWindow(process.Id);
                Assert.Equal(640, window.Width);
                Assert.Equal(618, window.Height);
                Assert.Equal(1, SpawnThreadCount(process.Id));
                Assert.False(File.Exists(Path.Combine(config, "MyScreenRecorder", "settings.json")), "startup must not save settings");
                var expectedSources = await DefaultCaptureSources();
                var actualSources = await WaitForAppCaptureSources(process.Id, expectedSources.Count);
                Assert.Equal(expectedSources, actualSources);

                var closed = await RunToolAsync("wmctrl", "-i", "-c", window.Id);
                Assert.Equal(0, closed.ExitCode);
                await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
                Assert.Equal(0, process.ExitCode);
                Assert.Equal(string.Empty, await stdout);
                Assert.Equal(string.Empty, await stderr);
                await WaitForNoAppCaptureSources();
                Assert.False(File.Exists(marker), "the recorder invoked pactl");
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit();
                }
            }
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    private static string AppDirectory()
    {
        return typeof(LinuxAppProcessTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "LinuxAppDirectory").Value!;
    }

    private static void CopyFiles(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
    }

    private ProcessStartInfo CreateStartInfo(Action<IDictionary<string, string?>> edit, string? directory = null)
    {
        directory ??= AppDirectory();
        var executable = Path.Combine(directory, "MyScreenRecorder");
        Assert.True(File.Exists(executable), "the Linux app is not built: " + executable);

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        var dotnetRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        start.Environment.Remove("DOTNET_ROOT_X64");
        start.Environment["DOTNET_ROOT"] = dotnetRoot;
        edit(start.Environment);
        // Even a display expected to be unreachable could start a real window and run recovery.
        if (!start.Environment.TryGetValue("HOME", out var home) || string.IsNullOrEmpty(home) || home == Environment.GetEnvironmentVariable("HOME"))
        {
            _defaultHome ??= Directory.CreateTempSubdirectory("msr-app-");
            _defaultHome.CreateSubdirectory("Videos");
            start.Environment["HOME"] = _defaultHome.FullName;
            start.Environment["XDG_CONFIG_HOME"] = _defaultHome.CreateSubdirectory(".config").FullName;
        }
        start.Environment.Remove("XDG_VIDEOS_DIR");
        return start;
    }

    private static void Set(IDictionary<string, string?> environment, string name, string? value)
    {
        if (value is null)
        {
            environment.Remove(name);
        }
        else
        {
            environment[name] = value;
        }
    }

    private static async Task<(string Id, int Width, int Height, int X, int Y)> WaitForOwnWindow(int pid)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var result = await RunXwininfoAsync("-name", WindowTitle);
            if (result.ExitCode == 0 && result.Output.Contains("Map State: IsViewable", StringComparison.Ordinal))
            {
                var id = result.Output.Split('\n').Single(line => line.Contains("Window id:", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries)[3];
                var owner = await RunToolAsync("xprop", "-id", id, "_NET_WM_PID");
                if (owner.ExitCode == 0 && owner.Output.Trim().EndsWith("= " + pid, StringComparison.Ordinal))
                {
                    await RunToolAsync("wmctrl", "-i", "-a", id);
                    await Task.Delay(250, TestContext.Current.CancellationToken);
                    var settled = await RunXwininfoAsync("-id", id);
                    return (
                        id,
                        ReadDimension(settled.Output, "Width:"),
                        ReadDimension(settled.Output, "Height:"),
                        ReadDimension(settled.Output, "Absolute upper-left X:"),
                        ReadDimension(settled.Output, "Absolute upper-left Y:"));
                }
            }
            await Task.Delay(250, TestContext.Current.CancellationToken);
        }
        throw new TimeoutException("no viewable main window owned by PID " + pid + " appeared within 30 s");
    }

    private static int ReadDimension(string output, string name)
    {
        var line = output.Split('\n').Single(line => line.TrimStart().StartsWith(name, StringComparison.Ordinal));
        return int.Parse(line.Split(':')[1].Trim(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<HashSet<int>> DefaultCaptureSources()
    {
        var defaultSource = (await RunToolAsync("pactl", "get-default-source")).Output.Trim();
        var defaultSink = (await RunToolAsync("pactl", "get-default-sink")).Output.Trim();
        var sinks = await RunToolAsync("pactl", "--format=json", "list", "sinks");
        Assert.Equal(0, sinks.ExitCode);
        string? monitor;
        using (var document = JsonDocument.Parse(sinks.Output))
        {
            monitor = document.RootElement.EnumerateArray()
                .Where(sink => sink.GetProperty("name").GetString() == defaultSink)
                .Select(sink => sink.GetProperty("monitor_source").GetString())
                .SingleOrDefault();
        }
        Assert.NotNull(monitor);
        var sources = await RunToolAsync("pactl", "--format=json", "list", "sources");
        Assert.Equal(0, sources.ExitCode);
        using var sourcesDocument = JsonDocument.Parse(sources.Output);
        return sourcesDocument.RootElement.EnumerateArray()
            .Where(source => source.GetProperty("name").GetString() == defaultSource || source.GetProperty("name").GetString() == monitor)
            .Select(source => source.GetProperty("index").GetInt32())
            .ToHashSet();
    }

    private static async Task<HashSet<int>> WaitForAppCaptureSources(int pid, int expectedCount)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        HashSet<int> sources = new();
        while (DateTime.UtcNow < deadline)
        {
            sources = await AppCaptureSources();
            if (sources.Count == expectedCount)
            {
                return sources;
            }
            bool alive;
            try
            {
                using var app = Process.GetProcessById(pid);
                alive = !app.HasExited;
            }
            catch (ArgumentException)
            {
                alive = false;
            }
            Assert.True(alive, "the app exited before its idle captures appeared");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        return sources;
    }

    private static async Task<HashSet<int>> AppCaptureSources()
    {
        var result = await RunToolAsync("pactl", "--format=json", "list", "source-outputs");
        Assert.Equal(0, result.ExitCode);
        using var document = JsonDocument.Parse(result.Output);
        return document.RootElement.EnumerateArray()
            .Where(output => output.GetProperty("properties").TryGetProperty("application.name", out var name) && name.GetString() == "MyScreenRecorder")
            .Select(output => output.GetProperty("source").GetInt32())
            .ToHashSet();
    }

    private static int SpawnThreadCount(int pid)
    {
        // Linux comm is limited to 15 bytes, so the launcher's msr-process-spawn name is truncated.
        return Directory.GetDirectories($"/proc/{pid}/task")
            .Count(directory => File.ReadAllText(Path.Combine(directory, "comm")).Trim() == "msr-process-spa");
    }

    private static async Task WaitForNoAppCaptureSources()
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        HashSet<int> sources;
        do
        {
            sources = await AppCaptureSources();
            if (sources.Count == 0)
            {
                return;
            }
            await Task.Delay(100, TestContext.Current.CancellationToken);
        } while (DateTime.UtcNow < deadline);
        Assert.Empty(sources);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunToolAsync(string fileName, params string[] arguments)
    {
        var start = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        start.Environment["LC_ALL"] = "C";
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        await Task.WhenAll(output, error);
        return (process.ExitCode, output.Result, error.Result);
    }

    internal static bool OnPath(string name)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Any(d => File.Exists(Path.Combine(d, name)));
    }

    private static async Task<bool> XwininfoFindsAsync(string title)
    {
        var (exitCode, output) = await RunXwininfoAsync("-name", title);
        return exitCode == 0 && output.Contains("Map State: IsViewable", StringComparison.Ordinal);
    }

    internal static async Task<(int ExitCode, string Output)> RunXwininfoAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo("xwininfo") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var process = Process.Start(start)!;
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(output, error);
            return (process.ExitCode, await output);
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            return (-1, string.Empty);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit();
            }
        }
    }
}
