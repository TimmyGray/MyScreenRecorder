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

    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        return Map(_screens.All.Select(screen => (screen.Bounds, screen.IsPrimary)));
    }

    internal static IReadOnlyList<MonitorInfo> Map(IEnumerable<(PixelRect Bounds, bool IsPrimary)> screens)
    {
        return screens
            .OrderBy(screen => screen.Bounds.X)
            .ThenBy(screen => screen.Bounds.Y)
            .Select((screen, index) => new MonitorInfo(
                index + 1,
                new Rectangle(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height),
                screen.IsPrimary))
            .ToArray();
    }
}
