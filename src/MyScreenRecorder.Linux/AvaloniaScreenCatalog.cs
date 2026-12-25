using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Platform;

namespace MyScreenRecorder.Linux;

internal sealed class AvaloniaScreenCatalog : IScreenCatalog
{
    private readonly Screens _screens;

    internal AvaloniaScreenCatalog(Screens screens)
    {
        _screens = screens;
    }

    private IReadOnlyList<double> _scales = Array.Empty<double>();

    internal IReadOnlyList<MonitorInfo> Monitors { get; private set; } = Array.Empty<MonitorInfo>();

    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        (Monitors, _scales) = Snapshot(_screens.All.Select(screen => (screen.Bounds, screen.IsPrimary, screen.Scaling)));
        return Monitors;
    }

    internal double ScaleFor(MonitorInfo monitor) => _scales[monitor.Number - 1];

    internal static (IReadOnlyList<MonitorInfo> Monitors, IReadOnlyList<double> Scales) Snapshot(
        IEnumerable<(PixelRect Bounds, bool IsPrimary, double Scale)> screens)
    {
        var ordered = screens.OrderBy(screen => screen.Bounds.X).ThenBy(screen => screen.Bounds.Y).ToArray();
        return (ordered.Select((screen, index) => new MonitorInfo(index + 1,
            new Rectangle(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height), screen.IsPrimary)).ToArray(),
            ordered.Select(screen => screen.Scale).ToArray());
    }

    internal static IReadOnlyList<MonitorInfo> Map(IEnumerable<(PixelRect Bounds, bool IsPrimary)> screens)
    {
        return Snapshot(screens.Select(screen => (screen.Bounds, screen.IsPrimary, 1.0))).Monitors;
    }
}
