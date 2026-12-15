using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed partial class LinuxAppProcessTests
{
    [Fact]
    public async Task Preview_follows_source_stops_on_minimize_and_dies_on_normal_close()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless(OnPath("xprop"), "needs xprop on PATH");
        Assert.SkipUnless(OnPath("wmctrl"), "needs wmctrl on PATH");
        Assert.SkipUnless(X11Input.Available(), "needs libX11.so.6 and libXtst.so.6");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var home = Directory.CreateTempSubdirectory("msr-app-preview-");
        var config = Path.Combine(home.FullName, ".config");
        Directory.CreateDirectory(config);
        Directory.CreateDirectory(Path.Combine(home.FullName, "Videos"));
        var start = CreateStartInfo(environment =>
        {
            Set(environment, "HOME", home.FullName);
            Set(environment, "XDG_CONFIG_HOME", config);
            Set(environment, "XDG_SESSION_TYPE", "x11");
            Set(environment, "WAYLAND_DISPLAY", null);
        });
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            var window = await WaitForOwnWindow(process.Id);
            Assert.Equal(618, window.Height);
            var first = await WaitForPreview(process.Id, MonitorOnePreviewArguments());
            X11Input.Click(window.X + 616, window.Y + 54);
            var second = await WaitForPreview(process.Id, MonitorTwoPreviewArguments(), first.Id);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(first.Id, TimeSpan.FromSeconds(2)), "the MON 1 preview ffmpeg survived the source change");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(first.ParentId, TimeSpan.FromSeconds(2)), "the MON 1 preview shell survived the source change");

            X11Input.Iconify(window.Id);
            await WaitForWmState(window.Id, "Iconic");
            await WaitForNoPreview(process.Id);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(second.Id, TimeSpan.FromSeconds(2)), "the minimized preview ffmpeg remained");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(second.ParentId, TimeSpan.FromSeconds(2)), "the minimized preview shell remained");
            var restored = await RunToolAsync("wmctrl", "-i", "-a", window.Id);
            Assert.Equal(0, restored.ExitCode);
            var third = await WaitForPreview(process.Id, MonitorTwoPreviewArguments(), second.Id);
            Assert.NotEqual(second.Id, third.Id);

            var closed = await RunToolAsync("wmctrl", "-i", "-c", window.Id);
            Assert.Equal(0, closed.ExitCode);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal(0, process.ExitCode);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(third.Id, TimeSpan.FromSeconds(2)), "the preview ffmpeg survived normal close");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(third.ParentId, TimeSpan.FromSeconds(2)), "the preview shell survived normal close");
            Assert.Equal(string.Empty, await stdout);
            Assert.Equal(string.Empty, await stderr);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
            home.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Preview_ffmpeg_dies_within_one_second_when_the_app_is_killed()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless(OnPath("xprop"), "needs xprop on PATH");
        Assert.SkipUnless(OnPath("wmctrl"), "needs wmctrl on PATH");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var home = Directory.CreateTempSubdirectory("msr-app-preview-kill-");
        var config = Path.Combine(home.FullName, ".config");
        Directory.CreateDirectory(config);
        Directory.CreateDirectory(Path.Combine(home.FullName, "Videos"));
        var start = CreateStartInfo(environment =>
        {
            Set(environment, "HOME", home.FullName);
            Set(environment, "XDG_CONFIG_HOME", config);
            Set(environment, "XDG_SESSION_TYPE", "x11");
            Set(environment, "WAYLAND_DISPLAY", null);
        });
        using var process = Process.Start(start)!;
        try
        {
            await WaitForOwnWindow(process.Id);
            var preview = await WaitForPreview(process.Id, MonitorOnePreviewArguments());
            process.Kill();
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(preview.Id, TimeSpan.FromSeconds(1)), "the preview ffmpeg survived SIGKILL of the app");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(preview.ParentId, TimeSpan.FromSeconds(1)), "the preview shell survived SIGKILL of the app");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
            home.Delete(recursive: true);
        }
    }

    private static string[] MonitorOnePreviewArguments()
    {
        return PreviewArguments("1920x1080", ":0+0,116", "scale=473:266:flags=fast_bilinear");
    }

    private static string[] MonitorTwoPreviewArguments()
    {
        return PreviewArguments("2560x1440", ":0+1920,0", "scale=473:266:flags=fast_bilinear");
    }

    private static string[] PreviewArguments(string videoSize, string input, string scale)
    {
        return new[]
        {
            Path.Combine(AppDirectory(), "ffmpeg"),
            "-f", "x11grab",
            "-framerate", "4",
            "-draw_mouse", "1",
            "-video_size", videoSize,
            "-i", input,
            "-vf", scale,
            "-f", "rawvideo",
            "-pix_fmt", "bgra",
            "pipe:1",
        };
    }

    private static async Task<PreviewProcess> WaitForPreview(int appPid, string[] expectedArguments, params int[] excludedPids)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        PreviewProcess[] candidates = Array.Empty<PreviewProcess>();
        while (DateTime.UtcNow < deadline)
        {
            candidates = PreviewProcesses(appPid).Where(preview => !excludedPids.Contains(preview.Id)).ToArray();
            var match = candidates.SingleOrDefault(preview => preview.Arguments.SequenceEqual(expectedArguments));
            if (match is not null) return match;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        var actual = string.Join("\n", candidates.Select(preview => preview.Id + ": " + string.Join(" ", preview.Arguments)));
        Assert.Fail("the owned preview ffmpeg did not appear with the exact arguments; candidates:\n" + actual);
        return null!;
    }

    private static async Task WaitForNoPreview(int appPid)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (PreviewProcesses(appPid).Count == 0) return;
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        Assert.Empty(PreviewProcesses(appPid));
    }

    private static IReadOnlyList<PreviewProcess> PreviewProcesses(int appPid)
    {
        var result = new List<PreviewProcess>();
        foreach (var pid in DescendantIds(appPid))
        {
            try
            {
                if (LinuxChildProcessLauncherTests.Comm(pid) != "ffmpeg") continue;
                var arguments = File.ReadAllText($"/proc/{pid}/cmdline").Split('\0', StringSplitOptions.RemoveEmptyEntries);
                result.Add(new PreviewProcess(pid, ParentPid(pid), arguments));
            }
            catch (IOException)
            {
            }
            catch (ArgumentException)
            {
            }
        }
        return result;
    }

    private static HashSet<int> DescendantIds(int pid)
    {
        var result = new HashSet<int>();
        AddDescendants(pid, result);
        return result;
    }

    private static void AddDescendants(int pid, HashSet<int> result)
    {
        string[] taskDirectories;
        try { taskDirectories = Directory.GetDirectories($"/proc/{pid}/task"); }
        catch (IOException) { return; }
        foreach (var taskDirectory in taskDirectories)
        {
            string text;
            try { text = File.ReadAllText(Path.Combine(taskDirectory, "children")); }
            catch (IOException) { continue; }
            foreach (var child in text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse))
            {
                if (result.Add(child)) AddDescendants(child, result);
            }
        }
    }

    private static int ParentPid(int pid)
    {
        var stat = File.ReadAllText($"/proc/{pid}/stat");
        return int.Parse(stat[(stat.LastIndexOf(')') + 2)..].Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task WaitForWmState(string id, string expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var state = await RunToolAsync("xprop", "-id", id, "WM_STATE");
            if (state.ExitCode == 0 && state.Output.Contains("window state: " + expected, StringComparison.Ordinal)) return;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        var actual = await RunToolAsync("xprop", "-id", id, "WM_STATE");
        Assert.Contains("window state: " + expected, actual.Output, StringComparison.Ordinal);
    }

    private sealed record PreviewProcess(int Id, int ParentId, string[] Arguments);

    /// <summary>Owns short X11 connections for absolute XTest clicks and iconify requests; returns request status to xUnit assertions and closes each connection in finally.</summary>
    private static class X11Input
    {
        internal static bool Available()
        {
            var x11 = NativeLibrary.TryLoad("libX11.so.6", out var x11Handle);
            var xtst = NativeLibrary.TryLoad("libXtst.so.6", out var xtstHandle);
            if (x11) NativeLibrary.Free(x11Handle);
            if (xtst) NativeLibrary.Free(xtstHandle);
            return x11 && xtst;
        }

        internal static void Click(int x, int y)
        {
            var display = XOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            try
            {
                Assert.NotEqual(0, XTestFakeMotionEvent(display, XDefaultScreen(display), x, y, 0));
                Assert.NotEqual(0, XTestFakeButtonEvent(display, 1, true, 0));
                Assert.NotEqual(0, XTestFakeButtonEvent(display, 1, false, 0));
                XFlush(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }

        internal static void Iconify(string id)
        {
            var display = XOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            try
            {
                Assert.NotEqual(0, XIconifyWindow(display, Convert.ToUInt64(id[2..], 16), XDefaultScreen(display)));
                XFlush(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }

        [DllImport("libX11.so.6")]
        private static extern IntPtr XOpenDisplay(string? name);

        [DllImport("libX11.so.6")]
        private static extern int XDefaultScreen(IntPtr display);

        [DllImport("libX11.so.6")]
        private static extern int XIconifyWindow(IntPtr display, ulong window, int screenNumber);

        [DllImport("libX11.so.6")]
        private static extern int XFlush(IntPtr display);

        [DllImport("libX11.so.6")]
        private static extern int XCloseDisplay(IntPtr display);

        [DllImport("libXtst.so.6")]
        private static extern int XTestFakeMotionEvent(IntPtr display, int screenNumber, int x, int y, ulong delay);

        [DllImport("libXtst.so.6")]
        private static extern int XTestFakeButtonEvent(IntPtr display, uint button, bool isPress, ulong delay);
    }
}
