using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using MyScreenRecorder.Capture;
using PixelRect = Avalonia.PixelRect;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class RegionSelectorTests
{
    [Theory]
    [InlineData(4600, 250, 5241, 611, 4600, 250, 641, 361)]
    [InlineData(5241, 611, 4600, 250, 4600, 250, 641, 361)]
    [InlineData(4544, 260, 4400, 360, 4480, 260, 64, 100)]
    [InlineData(4600, 250, 4664, 314, 4600, 250, 64, 64)]
    public void Clips_drag_to_starting_monitor(int x1, int y1, int x2, int y2, int x, int y, int width, int height)
    {
        Assert.Equal(new Rectangle(x, y, width, height), RegionSelector.Clip(new Point(x1, y1), new Point(x2, y2), new Rectangle(4480, 143, 1920, 1080)));
    }

    [Theory]
    [InlineData(4543, 260, 4400, 360)]
    [InlineData(4600, 250, 4664, 313)]
    [InlineData(4600, 250, 4600, 250)]
    public void Rejects_small_or_empty_clipped_drag(int x1, int y1, int x2, int y2)
    {
        Assert.Null(RegionSelector.Clip(new Point(x1, y1), new Point(x2, y2), new Rectangle(4480, 143, 1920, 1080)));
    }

    [Fact]
    public void Supports_negative_monitor_origins()
    {
        Assert.Equal(new Rectangle(-1920, -100, 64, 100), RegionSelector.Clip(new Point(-1856, -100), new Point(-2000, 0), new Rectangle(-1920, -200, 1920, 1080)));
    }
    [Fact]
    public async Task Completion_closes_all_windows_before_publishing_and_ignores_reentry()
    {
        var windows = new List<FakeWindow>();
        var selector = new RegionSelector(_ => new Point(105, 5), (monitor, _, finish) =>
        {
            var window = new FakeWindow(monitor, finish);
            windows.Add(window);
            return window;
        });
        var task = selector.SelectAsync(Monitors(), _ => 1, ":0");
        var completionDuringClose = new List<bool>();
        foreach (var window in windows) window.OnClose = () => completionDuringClose.Add(task.IsCompleted);
        Assert.False(windows[0].Focused);
        Assert.True(windows[1].Focused);
        var result = new RegionResult(new Rectangle(110, 10, 64, 64), 2);
        windows[1].Complete(result);
        Assert.Equal(new[] { false, false }, completionDuringClose);
        Assert.All(windows, window => Assert.Equal(1, window.Closes));
        windows[0].Complete(null);
        Assert.Equal(result, await task);
    }

    [Fact]
    public async Task Gap_focuses_first_monitor_and_repeated_cancel_completes_once()
    {
        var windows = new List<FakeWindow>();
        RegionSelector? selector = null;
        selector = new RegionSelector(_ => new Point(500, 500), (monitor, _, finish) =>
        {
            var window = new FakeWindow(monitor, finish);
            windows.Add(window);
            return window;
        });
        var task = selector.SelectAsync(Monitors(), _ => 1, ":0");
        Assert.True(windows[0].Focused);
        selector.Cancel();
        selector.Cancel();
        Assert.Null(await task);
        Assert.All(windows, window => Assert.Equal(1, window.Closes));
    }

    [Fact]
    public async Task Pointer_failure_and_partial_setup_failure_leave_no_open_window()
    {
        var calls = 0;
        var failure = new RegionSelector(_ => throw new InvalidOperationException("pointer"), (_, _, _) => { calls++; throw new Exception(); });
        await Assert.ThrowsAsync<InvalidOperationException>(() => failure.SelectAsync(Monitors(), _ => 1, ":0"));
        Assert.Equal(0, calls);
        var windows = new List<FakeWindow>();
        var partial = new RegionSelector(_ => Point.Empty, (monitor, _, finish) =>
        {
            var window = new FakeWindow(monitor, finish) { ThrowOnShow = windows.Count == 1 };
            windows.Add(window);
            return window;
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => partial.SelectAsync(Monitors(), _ => 1, ":0"));
        Assert.All(windows, window => Assert.Equal(1, window.Closes));
        windows.Clear();
        var beforeShow = new RegionSelector(_ => Point.Empty, (monitor, _, finish) =>
        {
            if (windows.Count == 1) throw new InvalidOperationException("create");
            var window = new FakeWindow(monitor, finish);
            windows.Add(window);
            return window;
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => beforeShow.SelectAsync(Monitors(), _ => 1, ":0"));
        Assert.Equal(1, windows[0].Closes);
    }

    [Fact]
    public async Task Close_failure_still_closes_siblings_and_faults_completion()
    {
        var windows = new List<FakeWindow>();
        var selector = new RegionSelector(_ => Point.Empty, (monitor, _, finish) =>
        {
            var window = new FakeWindow(monitor, finish) { ThrowOnClose = windows.Count == 0 };
            windows.Add(window);
            return window;
        });
        var task = selector.SelectAsync(Monitors(), _ => 1, ":0");
        selector.Cancel();
        await Assert.ThrowsAsync<InvalidOperationException>(() => task);
        Assert.All(windows, window => Assert.Equal(1, window.Closes));
    }

    [Fact]
    public void Command_guard_blocks_active_and_closing_operations()
    {
        var guard = new RegionSelectionGuard();
        var first = new RegionSelector();
        var second = new RegionSelector();
        Assert.True(guard.AllowsCommands(false));
        Assert.False(guard.AllowsCommands(true));
        Assert.True(guard.TryBegin(first));
        Assert.False(guard.AllowsCommands(false));
        Assert.False(guard.TryBegin(second));
        first.Cancel();
        Assert.False(guard.AllowsCommands(false));
        Assert.False(guard.TryBegin(second));
        guard.Invalidate();
        Assert.True(guard.AllowsCommands(false));
        Assert.False(guard.AllowsCommands(true));
        Assert.True(guard.TryBegin(second));
        guard.End(second);
        Assert.True(guard.AllowsCommands(false));
    }

    [Fact]
    public void Mirrored_monitors_keep_their_own_scale_in_stable_order()
    {
        var snapshot = AvaloniaScreenCatalog.Snapshot(new[]
        {
            (new PixelRect(100, 0, 100, 100), false, 1.0),
            (new PixelRect(0, 0, 100, 100), false, 1.5),
            (new PixelRect(0, 0, 100, 100), true, 2.0),
        });
        Assert.Equal(new[] { 1.5, 2.0, 1.0 }, snapshot.Scales);
        Assert.False(snapshot.Monitors[0].IsPrimary);
        Assert.True(snapshot.Monitors[1].IsPrimary);
        Assert.Equal(snapshot.Monitors[0].Bounds, snapshot.Monitors[1].Bounds);
    }

    [Fact]
    public void Owner_close_invalidates_a_signalled_result_without_releasing_a_later_operation()
    {
        var guard = new RegionSelectionGuard();
        var first = new RegionSelector();
        var second = new RegionSelector();
        Assert.True(guard.TryBegin(first));
        Assert.False(guard.TryBegin(second));
        Assert.Same(first, guard.Invalidate());
        Assert.False(guard.Owns(first));
        Assert.True(guard.TryBegin(second));
        guard.End(first);
        Assert.True(guard.Owns(second));
        guard.End(second);
        Assert.Null(guard.Current);
    }

    [Fact]
    public async Task Signalled_success_cannot_apply_after_owner_close_and_cannot_clear_a_new_operation()
    {
        var guard = new RegionSelectionGuard();
        FakeWindow? window = null;
        var first = new RegionSelector(_ => Point.Empty, (monitor, _, finish) => window = new FakeWindow(monitor, finish));
        var next = new RegionSelector();
        var applied = false;
        Assert.True(guard.TryBegin(first));
        var resultTask = first.SelectAsync(new[] { Monitors()[0] }, _ => 1, ":0");
        window!.Complete(new RegionResult(new Rectangle(0, 0, 64, 64), 1));
        Assert.True(resultTask.IsCompletedSuccessfully);
        Assert.Same(first, guard.Invalidate());
        Assert.True(guard.TryBegin(next));
        var result = await resultTask;
        guard.ApplyIfCurrent(first, result is not null, () => applied = true);
        guard.End(first);
        Assert.False(applied);
        Assert.True(guard.Owns(next));
        guard.ApplyIfCurrent(next, false, () => applied = true);
        Assert.False(applied);
        guard.ApplyIfCurrent(next, true, () => applied = true);
        Assert.True(applied);
    }

    [Fact]
    public async Task Cancellation_during_setup_closes_open_windows_and_stops_creating_more()
    {
        var windows = new List<FakeWindow>();
        RegionSelector? selector = null;
        selector = new RegionSelector(_ => Point.Empty, (monitor, _, finish) =>
        {
            var window = new FakeWindow(monitor, finish) { OnShow = () => selector!.Cancel() };
            windows.Add(window);
            return window;
        });
        Assert.Null(await selector.SelectAsync(Monitors(), _ => 1, ":0"));
        Assert.Single(windows);
        Assert.Equal(1, windows[0].Closes);
    }

    private static MonitorInfo[] Monitors() => new[]
    {
        new MonitorInfo(1, new Rectangle(0, 0, 100, 100), true),
        new MonitorInfo(2, new Rectangle(100, 0, 100, 100), false),
    };

    private sealed class FakeWindow : IRegionWindow
    {
        private readonly Action<RegionResult?> _finish;
        internal FakeWindow(MonitorInfo monitor, Action<RegionResult?> finish) { Monitor = monitor; _finish = finish; }
        public MonitorInfo Monitor { get; }
        internal bool Focused { get; private set; }
        internal bool ThrowOnShow { get; init; }
        internal Action? OnShow { get; init; }
        internal Action? OnClose { get; set; }
        internal bool ThrowOnClose { get; init; }
        internal int Closes { get; private set; }
        public void Show() { if (ThrowOnShow) throw new InvalidOperationException("show"); OnShow?.Invoke(); }
        public void FocusSelector() => Focused = true;
        public void CloseSelector() { Closes++; OnClose?.Invoke(); _finish(null); if (ThrowOnClose) throw new InvalidOperationException("close"); }
        internal void Complete(RegionResult? result) => _finish(result);
    }
}
