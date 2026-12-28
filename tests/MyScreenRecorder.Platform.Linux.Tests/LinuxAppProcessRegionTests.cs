using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed partial class LinuxAppProcessTests
{
    [Theory]
    [InlineData("HDMI-0=1;HDMI-1=1;DP-1=1", 4600, 250, 5241, 611, ":0+4600,250")]
    [InlineData("HDMI-0=1;HDMI-1=1.5;DP-1=1", 6399, 1222, 5758, 861, ":0+5758,861")]
    [InlineData("HDMI-0=1;HDMI-1=1.25;DP-1=1", 6399, 1222, 5758, 861, ":0+5758,861")]
    [InlineData("HDMI-0=1;HDMI-1=1.5;DP-1=1.25", 6399, 1222, 5758, 861, ":0+5758,861")]
    public async Task Region_retry_acceptance_and_cancel_preserve_preview_and_settings(string scales, int startX, int startY, int endX, int endY, string offset)
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo") && OnPath("xprop") && OnPath("wmctrl"), "needs xwininfo, xprop and wmctrl");
        Assert.SkipUnless(X11Input.Available(), "needs libX11.so.6 and libXtst.so.6");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var home = Directory.CreateTempSubdirectory("msr-region-");
        var config = Path.Combine(home.FullName, ".config");
        Process? process = null;
        try
        {
            Directory.CreateDirectory(config);
            Directory.CreateDirectory(Path.Combine(home.FullName, "Videos"));
            process = Process.Start(CreateStartInfo(environment =>
            {
                Set(environment, "AVALONIA_SCREEN_SCALE_FACTORS", scales);
                Set(environment, "HOME", home.FullName);
                Set(environment, "XDG_CONFIG_HOME", config);
                Set(environment, "XDG_SESSION_TYPE", "x11");
                Set(environment, "WAYLAND_DISPLAY", null);
            }))!;
            var main = await WaitForOwnWindow(process.Id);
            Assert.Equal(618, main.Height);
            var first = await WaitForPreview(process.Id, MonitorOnePreviewArguments());
            await AssertOwnedWindow(main.Id, process.Id);
            X11Input.Click(main.Id, main.X + 590, main.Y + 54);
            var selectors = await RegionWindows(process.Id);
            var selector = selectors[2];
            await AssertOwnedWindow(selector, process.Id);
            X11Input.Drag(selector, 4600, 250, 4664, 313);
            Assert.Contains(PreviewProcesses(process.Id), item => item.Id == first.Id);
            Assert.False(File.Exists(Path.Combine(config, "MyScreenRecorder", "settings.json")));
            await AssertOwnedWindow(selector, process.Id);
            X11Input.Drag(selector, startX, startY, endX, endY);
            foreach (var id in selectors) await WaitForWindowGone(id);
            var region = await WaitForPreview(process.Id, PreviewArguments("640x360", offset, "scale=473:266:flags=fast_bilinear"), first.Id);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(first.Id, TimeSpan.FromSeconds(2)));
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(first.ParentId, TimeSpan.FromSeconds(2)));
            var settingsPath = Path.Combine(config, "MyScreenRecorder", "settings.json");
            var settings = File.ReadAllText(settingsPath);
            await AssertOwnedWindow(main.Id, process.Id);
            X11Input.Click(main.Id, main.X + 590, main.Y + 54);
            selectors = await RegionWindows(process.Id);
            selector = selectors[2];
            await AssertOwnedWindow(selector, process.Id);
            X11Input.RightClick(selector, 4600, 250);
            foreach (var id in selectors) await WaitForWindowGone(id);
            Assert.Contains(PreviewProcesses(process.Id), item => item.Id == region.Id);
            Assert.Equal(settings, File.ReadAllText(settingsPath));
            await AssertOwnedWindow(main.Id, process.Id);
            X11Input.Click(main.Id, main.X + 590, main.Y + 54);
            selectors = await RegionWindows(process.Id);
            var focused = X11Input.FocusedWindow();
            Assert.Contains(selectors, id => Convert.ToUInt64(id[2..], 16) == Convert.ToUInt64(focused[2..], 16));
            await AssertOwnedWindow(focused, process.Id);
            X11Input.Escape(focused);
            foreach (var id in selectors) await WaitForWindowGone(id);
            Assert.Contains(PreviewProcesses(process.Id), item => item.Id == region.Id);
            Assert.Equal(settings, File.ReadAllText(settingsPath));
            await AssertOwnedWindow(main.Id, process.Id);
            X11Input.Click(main.Id, main.X + 590, main.Y + 54);
            selectors = await RegionWindows(process.Id);
            await AssertOwnedWindow(main.Id, process.Id);
            var close = await RunToolAsync("wmctrl", "-i", "-c", main.Id);
            Assert.Equal(0, close.ExitCode);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal(0, process.ExitCode);
            foreach (var id in selectors) await WaitForWindowGone(id);
        }
        finally
        {
            if (process is not null)
            {
                if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(); }
                process.Dispose();
            }
            home.Delete(recursive: true);
        }
    }

    private static async Task AssertOwnedWindow(string id, int pid)
    {
        var owner = await RunToolAsync("xprop", "-id", id, "_NET_WM_PID");
        Assert.True(owner.ExitCode == 0 && owner.Output.Trim().EndsWith("= " + pid, StringComparison.Ordinal));
        Assert.True(await IsViewable(id));
    }

    private static async Task WaitForWindowGone(string id)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var result = await RunToolAsync("xwininfo", "-id", id);
            if (result.ExitCode != 0 && result.Error.Contains("No such window with id", StringComparison.Ordinal)) return;
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        Assert.Fail("Selector XID still exists: " + id);
    }

    private static async Task<bool> IsViewable(string id)
    {
        var result = await RunXwininfoAsync("-id", id);
        return result.ExitCode == 0 && result.Output.Contains("Map State: IsViewable", StringComparison.Ordinal);
    }

    private static async Task<IReadOnlyList<string>> RegionWindows(int pid)
    {
        return new[]
        {
            await WaitForRegionWindow(pid, 0, 116, 1920, 1080),
            await WaitForRegionWindow(pid, 1920, 0, 2560, 1440),
            await WaitForRegionWindow(pid, 4480, 143, 1920, 1080),
        };
    }

    private static async Task<string> WaitForRegionWindow(int pid, int x, int y, int width, int height)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        string? lastListingFailure = null;
        while (DateTime.UtcNow < deadline)
        {
            var listing = await RunToolAsync("wmctrl", "-lp");
            if (listing.ExitCode != 0)
            {
                lastListingFailure = $"wmctrl -lp exited {listing.ExitCode}: {listing.Error}";
                await Task.Delay(100, TestContext.Current.CancellationToken);
                continue;
            }
            var ownedWindows = listing.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Where(fields => fields.Length >= 3 && fields[2] == pid.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Select(fields => fields[0]);
            foreach (var id in ownedWindows)
            {
                var info = await RunXwininfoAsync("-id", id);
                if (info.ExitCode == 0 && info.Output.Contains("Map State: IsViewable", StringComparison.Ordinal) &&
                    ReadDimension(info.Output, "Absolute upper-left X:") == x && ReadDimension(info.Output, "Absolute upper-left Y:") == y &&
                    ReadDimension(info.Output, "Width:") == width && ReadDimension(info.Output, "Height:") == height) return id;
            }
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        throw new TimeoutException("No owned region selector appeared at the expected monitor bounds. " + lastListingFailure);
    }
}
