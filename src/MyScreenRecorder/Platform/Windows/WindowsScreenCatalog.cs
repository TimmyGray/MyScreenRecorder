using System.Collections.Generic;
using MyScreenRecorder.Capture;

namespace MyScreenRecorder.Platform.Windows;

internal sealed class WindowsScreenCatalog : IScreenCatalog
{
    public IReadOnlyList<MonitorInfo> GetMonitors() => ScreenInfo.GetMonitors();
}
