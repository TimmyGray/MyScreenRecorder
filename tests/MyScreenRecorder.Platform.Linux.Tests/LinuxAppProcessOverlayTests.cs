using System;
using System.Diagnostics;
using System.Drawing;
using MyScreenRecorder.Platform.Linux;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed partial class LinuxAppProcessTests
{
    [Theory]
    [InlineData("HDMI-0=1;HDMI-1=1;DP-1=1")]
    [InlineData("HDMI-0=1;HDMI-1=1.5;DP-1=1.25")]
    public async Task Reference_desktop_badges_are_owned_and_preserve_physical_positions(string scales)
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(Environment.GetEnvironmentVariable("DISPLAY") == ":0", "needs reference DISPLAY :0 with the three documented monitors");
        Assert.SkipUnless(OnPath("xwininfo") && OnPath("xprop") && OnPath("xrandr"), "needs xwininfo, xprop and xrandr on PATH");
        Assert.SkipUnless(X11Input.Available(), "needs libX11.so.6 and libXtst.so.6");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var monitors = await RunToolAsync("xrandr", "--listmonitors");
        Assert.SkipUnless(monitors.ExitCode == 0 &&
            Regex.IsMatch(monitors.Output, @"1920/\d+x1080/\d+\+0\+116\b") &&
            Regex.IsMatch(monitors.Output, @"2560/\d+x1440/\d+\+1920\+0\b") &&
            Regex.IsMatch(monitors.Output, @"1920/\d+x1080/\d+\+4480\+143\b"),
            "needs reference :0 layout: 1920x1080+0+116, 2560x1440+1920+0, 1920x1080+4480+143");
        var home = Directory.CreateTempSubdirectory("msr-overlay-process-");
        Directory.CreateDirectory(Path.Combine(home.FullName, ".config"));
        Directory.CreateDirectory(Path.Combine(home.FullName, "Videos"));
        using var process = Process.Start(CreateStartInfo(e =>
        {
            Set(e, "AVALONIA_SCREEN_SCALE_FACTORS", scales);
            Set(e, "HOME", home.FullName);
            Set(e, "XDG_CONFIG_HOME", Path.Combine(home.FullName, ".config"));
            Set(e, "XDG_SESSION_TYPE", "x11");
            Set(e, "WAYLAND_DISPLAY", null);
        }))!;
        try
        {
            var main = await WaitForOwnWindow(process.Id);
            var matches = await OwnedBadges(process.Id);
            AssertReferenceBadgePositions(matches);
            foreach (Match match in matches)
            {
                var id = match.Groups[1].Value;
                await AssertOwnedWindow(id, process.Id);
                var display = OverlayXOpenDisplay(null);
                Assert.NotEqual(IntPtr.Zero, display);
                try
                {
                    var rects = OverlayXShapeGetRectangles(display, Convert.ToUInt64(id[2..], 16), 2, out int count, out _);
                    if (rects != IntPtr.Zero) OverlayXFree(rects);
                    Assert.Equal(0, count);
                }
                finally { OverlayXCloseDisplay(display); }
            }
            var badge = matches[0];
            var badgeId = Convert.ToUInt64(badge.Groups[1].Value[2..], 16);
            var x = int.Parse(badge.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            var y = int.Parse(badge.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
            var connection = OverlayXOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, connection);
            ulong receiver = 0;
            try
            {
                var root = OverlayXDefaultRootWindow(connection);
                receiver = OverlayXCreateSimpleWindow(connection, root, x, y, 88, 88, 0, 0, 0);
                var attributes = new OverlayAttributes { OverrideRedirect = 1 };
                OverlayXChangeWindowAttributes(connection, receiver, (nuint)(1 << 9), ref attributes);
                OverlayXSelectInput(connection, receiver, (1L << 2) | (1L << 3));
                OverlayXMapRaised(connection, receiver);
                OverlayXRaiseWindow(connection, badgeId);
                OverlayXSync(connection, false);
                var focusBefore = X11Input.FocusedWindow();
                X11Input.Click("0x" + receiver.ToString("x", System.Globalization.CultureInfo.InvariantCulture), x + 2, y + 2);
                OverlayXSync(connection, false);
                Assert.Equal(focusBefore, X11Input.FocusedWindow());
                var eventBuffer = Marshal.AllocHGlobal(192);
                try
                {
                    Assert.NotEqual(0, OverlayXCheckTypedWindowEvent(connection, receiver, 4, eventBuffer));
                    Assert.NotEqual(0, OverlayXCheckTypedWindowEvent(connection, receiver, 5, eventBuffer));
                    Assert.Equal(0, OverlayXCheckTypedWindowEvent(connection, receiver, 4, eventBuffer));
                    Assert.Equal(0, OverlayXCheckTypedWindowEvent(connection, receiver, 5, eventBuffer));
                }
                finally { Marshal.FreeHGlobal(eventBuffer); }
            }
            finally
            {
                if (receiver != 0) OverlayXDestroyWindow(connection, receiver);
                OverlayXCloseDisplay(connection);
            }
            var paintConnection = OverlayXOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, paintConnection);
            try
            {
                var image = OverlayXGetImage(paintConnection, badgeId, 0, 0, 88, 88, ulong.MaxValue, 2);
                Assert.NotEqual(IntPtr.Zero, image);
                try
                {
                    Assert.Equal(0x00ff66UL, OverlayXGetPixel(image, 1, 1));
                    Assert.Equal(0UL, OverlayXGetPixel(image, 5, 5));
                    bool hasNumeral = false;
                    for (int row = 4; row < 84 && !hasNumeral; row++)
                        for (int col = 4; col < 84; col++)
                        {
                            var pixel = OverlayXGetPixel(image, col, row);
                            if (((pixel >> 16) & 255) >= 200 && ((pixel >> 8) & 255) >= 200 && (pixel & 255) >= 200) { hasNumeral = true; break; }
                        }
                    Assert.True(hasNumeral, "the badge numeral did not survive covering and revealing");
                }
                finally { OverlayXDestroyImage(image); }
            }
            finally { OverlayXCloseDisplay(paintConnection); }
            var ids = matches.Select(m => m.Groups[1].Value).ToArray();
            await AssertOwnedWindow(main.Id, process.Id);
            X11Input.Click(main.Id, main.X + 530, main.Y + 54);
            var unchanged = await OwnedBadges(process.Id);
            AssertReferenceBadgePositions(unchanged);
            Assert.Equal(ids.OrderBy(id => id), unchanged.Select(m => m.Groups[1].Value).OrderBy(id => id));
            await AssertOwnedWindow(main.Id, process.Id);
            X11Input.Click(main.Id, main.X + 590, main.Y + 54);
            var selectors = await RegionWindows(process.Id);
            Assert.Empty(await OwnedBadges(process.Id));
            await AssertOwnedWindow(selectors[2], process.Id);
            X11Input.RightClick(selectors[2], 4600, 250);
            foreach (var selector in selectors) await WaitForWindowGone(selector);
            var restored = await OwnedBadges(process.Id);
            AssertReferenceBadgePositions(restored);
            var restoredIds = restored.Select(m => m.Groups[1].Value).ToArray();
            process.Kill();
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            foreach (var id in ids.Concat(restoredIds)) await WaitForWindowGone(id);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(); }
            home.Delete(true);
        }
    }


    private static async Task<Match[]> OwnedBadges(int pid)
    {
        var tree = await RunXwininfoAsync("-root", "-tree");
        Assert.Equal(0, tree.ExitCode);
        var matches = Regex.Matches(tree.Output, @"(0x[0-9a-f]+).*\(\""MyScreenRecorderOverlay\"" \""MyScreenRecorderOverlay\""\)\s+88x88\+(-?\d+)\+(-?\d+)");
        var owned = new System.Collections.Generic.List<Match>();
        foreach (Match match in matches)
        {
            var property = await RunToolAsync("xprop", "-id", match.Groups[1].Value, "_NET_WM_PID");
            if (property.ExitCode == 0 && property.Output.Trim().EndsWith("= " + pid, StringComparison.Ordinal)) owned.Add(match);
        }
        return owned.ToArray();
    }

    private static void AssertReferenceBadgePositions(Match[] matches)
    {
        var positions = matches.Select(m => (
            int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
            int.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture)))
            .OrderBy(p => p.Item1).ToArray();
        Assert.Equal(new[] { (14, 130), (1934, 14), (4494, 157) }, positions);
    }

    [Fact]
    public async Task Four_native_border_sides_deliver_clicks_and_repaint_after_remap()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo") && OnPath("xprop") && X11Input.Available(), "needs xwininfo, xprop and XTest");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var connection = OverlayXOpenDisplay(null);
        Assert.NotEqual(IntPtr.Zero, connection);
        ulong receiver = 0;
        try
        {
            receiver = OverlayXCreateSimpleWindow(connection, OverlayXDefaultRootWindow(connection), 100, 100, 160, 160, 0, 0, 0);
            var attributes = new OverlayAttributes { OverrideRedirect = 1 };
            OverlayXChangeWindowAttributes(connection, receiver, (nuint)(1 << 9), ref attributes);
            OverlayXSelectInput(connection, receiver, (1L << 2) | (1L << 3));
            OverlayXMapRaised(connection, receiver);
            OverlayXSync(connection, false);
            using var overlays = new X11OverlayWindows(Environment.GetEnvironmentVariable("DISPLAY")!);
            var rectangles = new[] { new Rectangle(134, 134, 92, 6), new Rectangle(134, 220, 92, 6), new Rectangle(134, 140, 6, 80), new Rectangle(220, 140, 6, 80) };
            X11OverlayImage[] Images(byte red, byte green, byte blue) => rectangles.Select(rect =>
            {
                var bytes = new byte[rect.Width * rect.Height * 4];
                for (int i = 0; i < bytes.Length; i += 4) { bytes[i] = blue; bytes[i + 1] = green; bytes[i + 2] = red; bytes[i + 3] = 255; }
                return new X11OverlayImage(rect, bytes);
            }).ToArray();
            var focus = X11Input.FocusedWindow();
            overlays.Present(Images(255, 34, 68));
            Assert.Equal(focus, X11Input.FocusedWindow());
            var eventBuffer = Marshal.AllocHGlobal(192);
            try
            {
                foreach (var rect in rectangles)
                {
                    X11Input.Click("0x" + receiver.ToString("x", System.Globalization.CultureInfo.InvariantCulture), rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
                    OverlayXSync(connection, false);
                    Assert.NotEqual(0, OverlayXCheckTypedWindowEvent(connection, receiver, 4, eventBuffer));
                    Assert.NotEqual(0, OverlayXCheckTypedWindowEvent(connection, receiver, 5, eventBuffer));
                    Assert.Equal(0, OverlayXCheckTypedWindowEvent(connection, receiver, 4, eventBuffer));
                    Assert.Equal(0, OverlayXCheckTypedWindowEvent(connection, receiver, 5, eventBuffer));
                }
                Assert.Equal(focus, X11Input.FocusedWindow());
            }
            finally { Marshal.FreeHGlobal(eventBuffer); }
            overlays.Hide();
            overlays.Present(Images(255, 204, 0));
            var tree = await RunXwininfoAsync("-root", "-tree");
            var matches = Regex.Matches(tree.Output, @"(0x[0-9a-f]+).*\(\""MyScreenRecorderOverlay\"" \""MyScreenRecorderOverlay\""\)");
            var owned = 0;
            foreach (Match match in matches)
            {
                var property = await RunToolAsync("xprop", "-id", match.Groups[1].Value, "_NET_WM_PID");
                if (property.ExitCode != 0 || !property.Output.Trim().EndsWith("= " + Environment.ProcessId, StringComparison.Ordinal)) continue;
                owned++;
                var image = OverlayXGetImage(connection, Convert.ToUInt64(match.Groups[1].Value[2..], 16), 0, 0, 1, 1, ulong.MaxValue, 2);
                Assert.NotEqual(IntPtr.Zero, image);
                try { Assert.Equal(0xffcc00UL, OverlayXGetPixel(image, 0, 0)); }
                finally { OverlayXDestroyImage(image); }
            }
            Assert.Equal(4, owned);
            overlays.Dispose();
            Assert.Throws<ObjectDisposedException>(() => overlays.Present(Images(255, 204, 0)));
        }
        finally
        {
            if (receiver != 0) OverlayXDestroyWindow(connection, receiver);
            OverlayXCloseDisplay(connection);
        }
    }

    [DllImport("libX11.so.6", EntryPoint = "XGetImage")] private static extern IntPtr OverlayXGetImage(IntPtr d, ulong drawable, int x, int y, uint w, uint h, ulong planeMask, int format);
    [DllImport("libX11.so.6", EntryPoint = "XGetPixel")] private static extern ulong OverlayXGetPixel(IntPtr image, int x, int y);
    [DllImport("libX11.so.6", EntryPoint = "XDestroyImage")] private static extern int OverlayXDestroyImage(IntPtr image);
    [StructLayout(LayoutKind.Sequential)]
    private struct OverlayAttributes
    {
        public nuint A, B, C, D;
        public int E, F, G;
        public nuint H, I;
        public int J;
        public nint K, L;
        public int OverrideRedirect;
        public nuint M, N;
    }
    [DllImport("libX11.so.6", EntryPoint = "XDefaultRootWindow")] private static extern ulong OverlayXDefaultRootWindow(IntPtr d);
    [DllImport("libX11.so.6", EntryPoint = "XCreateSimpleWindow")] private static extern ulong OverlayXCreateSimpleWindow(IntPtr d, ulong parent, int x, int y, uint w, uint h, uint border, ulong borderPixel, ulong background);
    [DllImport("libX11.so.6", EntryPoint = "XChangeWindowAttributes")] private static extern int OverlayXChangeWindowAttributes(IntPtr d, ulong w, nuint mask, ref OverlayAttributes attributes);
    [DllImport("libX11.so.6", EntryPoint = "XSelectInput")] private static extern int OverlayXSelectInput(IntPtr d, ulong w, long mask);
    [DllImport("libX11.so.6", EntryPoint = "XMapRaised")] private static extern int OverlayXMapRaised(IntPtr d, ulong w);
    [DllImport("libX11.so.6", EntryPoint = "XRaiseWindow")] private static extern int OverlayXRaiseWindow(IntPtr d, ulong w);
    [DllImport("libX11.so.6", EntryPoint = "XSync")] private static extern int OverlayXSync(IntPtr d, [MarshalAs(UnmanagedType.Bool)] bool discard);
    [DllImport("libX11.so.6", EntryPoint = "XCheckTypedWindowEvent")] private static extern int OverlayXCheckTypedWindowEvent(IntPtr d, ulong w, int type, IntPtr eventReturn);
    [DllImport("libX11.so.6", EntryPoint = "XDestroyWindow")] private static extern int OverlayXDestroyWindow(IntPtr d, ulong w);
    [DllImport("libX11.so.6", EntryPoint = "XOpenDisplay")] private static extern IntPtr OverlayXOpenDisplay(string? display);
    [DllImport("libX11.so.6", EntryPoint = "XCloseDisplay")] private static extern int OverlayXCloseDisplay(IntPtr display);
    [DllImport("libX11.so.6", EntryPoint = "XFree")] private static extern int OverlayXFree(IntPtr data);
    [DllImport("libXext.so.6", EntryPoint = "XShapeGetRectangles")] private static extern IntPtr OverlayXShapeGetRectangles(IntPtr display, ulong window, int kind, out int count, out int ordering);
}
