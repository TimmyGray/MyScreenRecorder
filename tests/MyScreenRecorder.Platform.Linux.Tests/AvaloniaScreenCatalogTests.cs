using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Avalonia;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class AvaloniaScreenCatalogTests
{
    [Fact]
    public void Dev_machine_screens_are_sorted_numbered_and_form_the_expected_targets()
    {
        var monitors = AvaloniaScreenCatalog.Map(new[]
        {
            (new PixelRect(1920, 0, 2560, 1440), true),
            (new PixelRect(4480, 143, 1920, 1080), false),
            (new PixelRect(0, 116, 1920, 1080), false),
        });

        Assert.Equal(new[]
        {
            new MonitorInfo(1, new Rectangle(0, 116, 1920, 1080), false),
            new MonitorInfo(2, new Rectangle(1920, 0, 2560, 1440), true),
            new MonitorInfo(3, new Rectangle(4480, 143, 1920, 1080), false),
        }, monitors);
        var targets = monitors.Select(CaptureTarget.ForMonitor).Concat(new[] { CaptureTarget.ForAll(monitors) }).ToArray();
        Assert.Equal(new[] { "MON 1 1920x1080", "MON 2 2560x1440", "MON 3 1920x1080", "ALL 6400x1440" }, targets.Select(target => target.Label));
        Assert.Equal(new Rectangle(0, 0, 6400, 1440), targets[^1].Bounds);
    }

    [Fact]
    public void Left_then_top_order_is_stable_and_numbers_are_reassigned()
    {
        var monitors = AvaloniaScreenCatalog.Map(new[]
        {
            (new PixelRect(10, 50, 800, 600), false),
            (new PixelRect(-20, 40, 801, 601), true),
            (new PixelRect(10, 10, 1024, 768), false),
        });

        Assert.Equal(new[] { -20, 10, 10 }, monitors.Select(monitor => monitor.Bounds.X));
        Assert.Equal(new[] { 40, 10, 50 }, monitors.Select(monitor => monitor.Bounds.Y));
        Assert.Equal(new[] { 1, 2, 3 }, monitors.Select(monitor => monitor.Number));
        Assert.Equal(new[] { true, false, false }, monitors.Select(monitor => monitor.IsPrimary));
        Assert.Equal(new Rectangle(-20, 40, 801, 601), monitors[0].Bounds);
    }

    [Fact]
    public void Empty_screen_input_stays_empty_for_the_controller_to_reject()
    {
        Assert.Empty(AvaloniaScreenCatalog.Map(new List<(PixelRect Bounds, bool IsPrimary)>()));
    }

    [Fact]
    public void Pixel_bounds_are_copied_without_scaling_or_even_dimension_adjustment()
    {
        var monitor = Assert.Single(AvaloniaScreenCatalog.Map(new[] { (new PixelRect(-1921, 117, 1919, 1079), false) }));

        Assert.Equal(new Rectangle(-1921, 117, 1919, 1079), monitor.Bounds);
    }
}
