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
        IntPtr display = IntPtr.Zero;
        ulong markerOne = 0, markerTwo = 0;
        try
        {
            display = OverlayXOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            var root = OverlayXDefaultRootWindow(display);
            markerOne = OverlayXCreateSimpleWindow(display, root, 1436, 232, 200, 200, 0, 0, 0xff0000);
            markerTwo = OverlayXCreateSimpleWindow(display, root, 3868, 188, 200, 200, 0, 0, 0x00ff00);
            var attributes = new OverlayAttributes { OverrideRedirect = 1 };
            OverlayXChangeWindowAttributes(display, markerOne, (nuint)(1 << 9), ref attributes);
            OverlayXChangeWindowAttributes(display, markerTwo, (nuint)(1 << 9), ref attributes);
            OverlayXMapRaised(display, markerOne);
            OverlayXMapRaised(display, markerTwo);
            OverlayXSync(display, false);
            var window = await WaitForOwnWindow(process.Id);
            Assert.Equal(618, window.Height);
            var first = await WaitForPreview(process.Id, MonitorOnePreviewArguments());
            await WaitForPreviewPixel(display, window.Id, 0xff0000);
            await AssertOwnedWindow(window.Id, process.Id);
            X11Input.Click(window.Id, window.X + 530, window.Y + 54);
            var second = await WaitForPreview(process.Id, MonitorTwoPreviewArguments(), first.Id);
            await WaitForPreviewPixel(display, window.Id, 0x00ff00);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(first.Id, TimeSpan.FromSeconds(2)), "the MON 1 preview ffmpeg survived the source change");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(first.ParentId, TimeSpan.FromSeconds(2)), "the MON 1 preview shell survived the source change");

            OverlayXDestroyWindow(display, markerTwo);
            markerTwo = OverlayXCreateSimpleWindow(display, root, 3868, 188, 200, 200, 0, 0, 0x0000ff);
            OverlayXChangeWindowAttributes(display, markerTwo, (nuint)(1 << 9), ref attributes);
            OverlayXMapRaised(display, markerTwo);
            OverlayXSync(display, false);
            await WaitForPreviewPixel(display, window.Id, 0x0000ff);
            Assert.Equal(second.Id, Assert.Single(PreviewProcesses(process.Id)).Id);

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
            if (markerOne != 0) OverlayXDestroyWindow(display, markerOne);
            if (markerTwo != 0) OverlayXDestroyWindow(display, markerTwo);
            if (display != IntPtr.Zero) OverlayXCloseDisplay(display);
            home.Delete(recursive: true);
        }
    }

    private static async Task WaitForPreviewPixel(IntPtr display, string windowId, ulong expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        ulong actual = 0;
        do
        {
            OverlayXSync(display, false);
            var image = OverlayXGetImage(display, Convert.ToUInt64(windowId[2..], 16), 461, 117, 1, 1, ulong.MaxValue, 2);
            Assert.NotEqual(IntPtr.Zero, image);
            try { actual = OverlayXGetPixel(image, 0, 0) & 0xffffff; }
            finally { OverlayXDestroyImage(image); }
            if (actual == expected) return;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        } while (DateTime.UtcNow < deadline);
        Assert.Equal(expected, actual);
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

        internal static void Click(string id, int x, int y) => ClickButton(id, x, y, 1);
        internal static void RightClick(string id, int x, int y) => ClickButton(id, x, y, 3);

        private static void ClickButton(string id, int x, int y, uint button)
        {
            var display = XOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            try
            {
                MoveToOwnedWindow(display, id, x, y);
                Assert.NotEqual(0, XTestFakeButtonEvent(display, button, true, 0));
                Assert.NotEqual(0, XTestFakeButtonEvent(display, button, false, 0));
                XFlush(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }

        internal static void Drag(string id, int x1, int y1, int x2, int y2)
        {
            var display = XOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            var pressed = false;
            try
            {
                MoveToOwnedWindow(display, id, x1, y1);
                Assert.NotEqual(0, XTestFakeButtonEvent(display, 1, true, 0));
                pressed = true;
                AssertPointerState(display, x1, y1, true);
                Assert.NotEqual(0, XTestFakeMotionEvent(display, XDefaultScreen(display), x2, y2, 0));
                AssertPointerState(display, x2, y2, true);
                Assert.NotEqual(0, XTestFakeButtonEvent(display, 1, false, 0));
                pressed = false;
                AssertPointerState(display, x2, y2, false);
            }
            finally
            {
                if (pressed) { XTestFakeButtonEvent(display, 1, false, 0); XSync(display, false); }
                XCloseDisplay(display);
            }
        }

        private static void AssertPointerState(IntPtr display, int x, int y, bool pressed)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            (int X, int Y, bool Pressed) actual;
            do
            {
                XSync(display, false);
                Assert.NotEqual(0, XQueryPointer(display, XDefaultRootWindow(display), out _, out _,
                    out var actualX, out var actualY, out _, out _, out var mask));
                actual = (actualX, actualY, (mask & (1u << 8)) != 0);
                if (actual == (x, y, pressed)) return;
                System.Threading.Thread.Sleep(1);
            } while (DateTime.UtcNow < deadline);
            Assert.Equal((x, y, pressed), actual);
        }

        internal static string FocusedWindow()
        {
            var display = XOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            try
            {
                XGetInputFocus(display, out var focus, out _);
                return "0x" + focus.ToString("x", System.Globalization.CultureInfo.InvariantCulture);
            }
            finally { XCloseDisplay(display); }
        }

        internal static void Escape(string expectedId)
        {
            var display = XOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            try
            {
                XGetInputFocus(display, out var focus, out _);
                Assert.Equal(Convert.ToUInt64(expectedId[2..], 16), focus);
                var keycode = XKeysymToKeycode(display, 0xff1b);
                Assert.NotEqual(0, keycode);
                Assert.NotEqual(0, XTestFakeKeyEvent(display, keycode, true, 0));
                Assert.NotEqual(0, XTestFakeKeyEvent(display, keycode, false, 0));
                XFlush(display);
            }
            finally { XCloseDisplay(display); }
        }

        private static void MoveToOwnedWindow(IntPtr display, string id, int x, int y)
        {
            Assert.NotEqual(0, XTestFakeMotionEvent(display, XDefaultScreen(display), x, y, 0));
            XSync(display, false);
            var expected = Convert.ToUInt64(id[2..], 16);
            var window = XDefaultRootWindow(display);
            var found = false;
            while (window != 0 && XQueryPointer(display, window, out _, out var child, out _, out _, out _, out _, out _) != 0)
            {
                if (window == expected) { found = true; break; }
                window = child;
            }
            Assert.True(found, "the pointer target is not the expected owned window");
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
        private static extern int XGetInputFocus(IntPtr display, out ulong focus, out int revertTo);

        [DllImport("libX11.so.6")]
        private static extern byte XKeysymToKeycode(IntPtr display, ulong keysym);

        [DllImport("libXtst.so.6")]
        private static extern int XTestFakeKeyEvent(IntPtr display, uint keycode, bool isPress, ulong delay);

        [DllImport("libX11.so.6")]
        private static extern ulong XDefaultRootWindow(IntPtr display);

        [DllImport("libX11.so.6")]
        private static extern int XQueryPointer(IntPtr display, ulong window, out ulong root, out ulong child, out int rootX, out int rootY, out int winX, out int winY, out uint mask);

        [DllImport("libX11.so.6")]
        private static extern int XSync(IntPtr display, bool discard);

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
