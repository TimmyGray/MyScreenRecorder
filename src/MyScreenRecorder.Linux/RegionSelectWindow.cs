using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using MyScreenRecorder.Capture;

namespace MyScreenRecorder.Linux;

internal sealed class RegionSelectWindow : Window, IRegionWindow
{
    private readonly Action<RegionResult?> _finish;
    private readonly SelectionSurface _surface = new();
    private IPointer? _pointer;
    private Point _start;
    private System.Drawing.Point _startPixels;
    private bool _closed;
    public MonitorInfo Monitor { get; }

    internal RegionSelectWindow(MonitorInfo monitor, double scale, Action<RegionResult?> finish)
    {
        Monitor = monitor;
        _finish = finish;
        Position = new PixelPoint(monitor.Bounds.X, monitor.Bounds.Y);
        Width = monitor.Bounds.Width / scale;
        Height = monitor.Bounds.Height / scale;
        WindowStartupLocation = WindowStartupLocation.Manual;
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Cursor = new Cursor(StandardCursorType.Cross);
        Content = _surface;
        Opened += (_, _) => ApplyWindowScale();
        ScalingChanged += (_, _) => ApplyWindowScale();
        Closed += (_, _) =>
        {
            _closed = true;
            _finish(null);
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; _finish(null); } };
        PointerPressed += Pressed;
        PointerMoved += Moved;
        PointerReleased += Released;
        PointerCaptureLost += (_, e) => { if (_pointer == e.Pointer) { _pointer = null; _finish(null); } };
    }

    private void ApplyWindowScale()
    {
        Width = Monitor.Bounds.Width / RenderScaling;
        Height = Monitor.Bounds.Height / RenderScaling;
    }

    public void FocusSelector()
    {
        Activate();
        Focus();
    }

    public void CloseSelector()
    {
        var pointer = _pointer;
        _pointer = null;
        try { pointer?.Capture(null); }
        finally { if (!_closed) Close(); }
    }

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsRightButtonPressed) { _finish(null); return; }
        if (!props.IsLeftButtonPressed || _pointer is not null) return;
        _pointer = e.Pointer;
        _start = e.GetPosition(this);
        var pixel = this.PointToScreen(_start);
        _startPixels = new System.Drawing.Point(pixel.X, pixel.Y);
        _pointer.Capture(this);
        _surface.Selection = new Rect(_start, _start);
        e.Handled = true;
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        if (_pointer != e.Pointer) return;
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            _finish(null);
            return;
        }
        var point = e.GetPosition(this);
        _surface.Selection = new Rect(_start, point).Normalize();
    }

    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (_pointer != e.Pointer || e.InitialPressMouseButton != MouseButton.Left) return;
        var pixel = this.PointToScreen(e.GetPosition(this));
        var rect = RegionSelector.Clip(_startPixels, new System.Drawing.Point(pixel.X, pixel.Y), Monitor.Bounds);
        if (rect is { } bounds)
        {
            _finish(new RegionResult(bounds, Monitor.Number));
            return;
        }
        var pointer = _pointer;
        _pointer = null;
        pointer.Capture(null);
        _surface.Selection = null;
        e.Handled = true;
    }

    private sealed class SelectionSurface : Control
    {
        private static readonly IBrush Dim = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0));
        private static readonly Pen Outline = new(Brushes.White, 2, dashStyle: new DashStyle(new double[] { 4, 3 }, 0));
        private Rect? _selection;
        internal Rect? Selection { set { _selection = value; InvalidateVisual(); } }
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            if (_selection is not { } hole) { context.FillRectangle(Dim, Bounds); return; }
            hole = hole.Intersect(Bounds);
            context.FillRectangle(Dim, new Rect(0, 0, Bounds.Width, hole.Top));
            context.FillRectangle(Dim, new Rect(0, hole.Bottom, Bounds.Width, Bounds.Height - hole.Bottom));
            context.FillRectangle(Dim, new Rect(0, hole.Top, hole.Left, hole.Height));
            context.FillRectangle(Dim, new Rect(hole.Right, hole.Top, Bounds.Width - hole.Right, hole.Height));
            context.DrawRectangle(null, Outline, hole);
        }
    }
}
