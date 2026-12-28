using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Controller;
using MyScreenRecorder.Recording;

namespace MyScreenRecorder.Linux;

internal sealed record OverlayPiece(Rectangle Bounds, int Number, uint Color);

internal interface IOverlayWindows : IDisposable
{
    void Present(IReadOnlyList<OverlayPiece> pieces);
    void Hide();
}

internal sealed class LinuxOverlayManager : IDisposable
{
    private readonly IOverlayWindows _windows;
    private OverlayPiece[] _pieces = Array.Empty<OverlayPiece>();
    private bool _disposed;
    private bool _windowsDisposed;
    internal bool Unavailable { get; private set; }
    internal bool Unsafe { get; private set; }

    internal LinuxOverlayManager(IOverlayWindows windows) => _windows = windows;

    internal void Update(bool visible, RecordingState state, OverlayMode mode, CaptureTarget target, IReadOnlyList<MonitorInfo> monitors)
    {
        if (_disposed || Unavailable) return;
        var next = new List<OverlayPiece>();
        if (visible && state != RecordingState.Finalizing)
        {
            if (state == RecordingState.Idle && mode == OverlayMode.Idle)
            {
                foreach (var m in monitors) next.Add(new OverlayPiece(new Rectangle(m.Bounds.X + 14, m.Bounds.Y + 14, 88, 88), m.Number, 0));
            }
            else if (state != RecordingState.Idle && mode != OverlayMode.Idle && target.Kind == TargetKind.Region)
            {
                var monitor = monitors.FirstOrDefault(m => m.Number == target.MonitorNumbers[0]);
                if (monitor is not null)
                    foreach (var bounds in RegionStrips(target.Bounds, monitor.Bounds)) next.Add(new OverlayPiece(bounds, 0, mode == OverlayMode.Paused ? 0xffcc00u : 0xff2244u));
            }
        }
        if (_pieces.SequenceEqual(next)) return;
        try
        {
            _windows.Present(next);
            _pieces = next.ToArray();
        }
        catch { Fail(); }
    }

    internal bool PrepareStart()
    {
        if (_disposed || Unsafe) return false;
        if (Unavailable) return true;
        try { _windows.Hide(); _pieces = Array.Empty<OverlayPiece>(); return true; }
        catch { Fail(); return !Unsafe; }
    }

    private void Fail()
    {
        Unavailable = true;
        try { _windows.Hide(); _pieces = Array.Empty<OverlayPiece>(); }
        catch { Unsafe = true; }
        try { DisposeWindows(); }
        catch { Unsafe = true; }
    }

    private void DisposeWindows()
    {
        if (_windowsDisposed) return;
        _windowsDisposed = true;
        _windows.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { DisposeWindows(); }
        catch { }
    }

    internal static Rectangle[] RegionStrips(Rectangle bounds, Rectangle monitor)
    {
        const int width = 6;
        bool left = bounds.Left - monitor.Left >= width;
        bool right = monitor.Right - bounds.Right >= width;
        bool top = bounds.Top - monitor.Top >= width;
        bool bottom = monitor.Bottom - bounds.Bottom >= width;
        var result = new List<Rectangle>();
        int x = bounds.Left - (left ? width : 0);
        int horizontalWidth = bounds.Width + (left ? width : 0) + (right ? width : 0);
        if (top) result.Add(new Rectangle(x, bounds.Top - width, horizontalWidth, width));
        if (bottom) result.Add(new Rectangle(x, bounds.Bottom, horizontalWidth, width));
        if (left) result.Add(new Rectangle(bounds.Left - width, bounds.Top, width, bounds.Height));
        if (right) result.Add(new Rectangle(bounds.Right, bounds.Top, width, bounds.Height));
        return result.ToArray();
    }
}
