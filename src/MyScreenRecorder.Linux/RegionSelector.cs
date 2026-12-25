using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Linux;

internal sealed class RegionSelector
{
    private readonly List<IRegionWindow> _windows = new();
    private readonly Func<string, Point> _queryPointer;
    private readonly Func<MonitorInfo, double, Action<RegionResult?>, IRegionWindow> _createWindow;

    internal RegionSelector() : this(X11Pointer.Query, (monitor, scale, finish) => new RegionSelectWindow(monitor, scale, finish)) { }

    internal RegionSelector(Func<string, Point> queryPointer, Func<MonitorInfo, double, Action<RegionResult?>, IRegionWindow> createWindow)
    {
        _queryPointer = queryPointer;
        _createWindow = createWindow;
    }
    private readonly TaskCompletionSource<RegionResult?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _finished;

    internal Task<RegionResult?> SelectAsync(IReadOnlyList<MonitorInfo> monitors, Func<MonitorInfo, double> scale, string display)
    {
        try
        {
            if (monitors.Count == 0) throw new InvalidOperationException("No monitors available for region selection.");
            var pointer = _queryPointer(display);
            foreach (var monitor in monitors)
            {
                var window = _createWindow(monitor, scale(monitor), Finish);
                _windows.Add(window);
                window.Show();
                if (_finished) return _completion.Task;
            }
            var active = _windows.FirstOrDefault(window => window.Monitor.Bounds.Contains(pointer)) ?? _windows[0];
            active.FocusSelector();
        }
        catch
        {
            Finish(null);
            throw;
        }
        return _completion.Task;
    }

    internal void Cancel() => Finish(null);

    private void Finish(RegionResult? result)
    {
        if (_finished) return;
        _finished = true;
        Exception? error = null;
        foreach (var window in _windows)
        {
            try { window.CloseSelector(); }
            catch (Exception closeError) { error ??= closeError; }
        }
        _windows.Clear();
        if (error is null) _completion.TrySetResult(result);
        else _completion.TrySetException(error);
    }

    internal static Rectangle? Clip(Point start, Point end, Rectangle monitor)
    {
        var left = Math.Max(Math.Min(start.X, end.X), monitor.Left);
        var top = Math.Max(Math.Min(start.Y, end.Y), monitor.Top);
        var right = Math.Min(Math.Max(start.X, end.X), monitor.Right);
        var bottom = Math.Min(Math.Max(start.Y, end.Y), monitor.Bottom);
        return right - left >= 64 && bottom - top >= 64
            ? Rectangle.FromLTRB(left, top, right, bottom)
            : null;
    }
}

internal sealed record RegionResult(Rectangle Bounds, int MonitorNumber);

internal interface IRegionWindow
{
    MonitorInfo Monitor { get; }
    void Show();
    void FocusSelector();
    void CloseSelector();
}

internal sealed class RegionSelectionGuard
{
    internal RegionSelector? Current { get; private set; }
    internal bool TryBegin(RegionSelector operation)
    {
        if (Current is not null) return false;
        Current = operation;
        return true;
    }
    internal bool AllowsCommands(bool closing) => Current is null && !closing;
    internal bool Owns(RegionSelector operation) => ReferenceEquals(Current, operation);
    internal void ApplyIfCurrent(RegionSelector operation, bool eligible, Action apply)
    {
        if (Owns(operation) && eligible) apply();
    }
    internal void End(RegionSelector operation)
    {
        if (Owns(operation)) Current = null;
    }
    internal RegionSelector? Invalidate()
    {
        var operation = Current;
        Current = null;
        return operation;
    }
}
