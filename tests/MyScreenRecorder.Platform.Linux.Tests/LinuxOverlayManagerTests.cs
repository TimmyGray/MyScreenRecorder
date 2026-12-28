using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using MyScreenRecorder.Platform.Linux;
using MyScreenRecorder.Controller;
using MyScreenRecorder.Recording;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxOverlayManagerTests
{
    [Fact]
    public void Interior_region_has_four_outside_strips()
    {
        var monitor = new Rectangle(4480, 143, 1920, 1080);
        var target = CaptureTarget.ForRegion(new Rectangle(4600, 250, 641, 361), new[] { new MonitorInfo(3, monitor, false) }, 3);
        var strips = LinuxOverlayManager.RegionStrips(target.Bounds, monitor);
        Assert.Equal(new[] { new Rectangle(4594, 244, 652, 6), new Rectangle(4594, 610, 652, 6), new Rectangle(4594, 250, 6, 360), new Rectangle(5240, 250, 6, 360) }, strips);
        Assert.All(strips, strip => { Assert.True(monitor.Contains(strip)); Assert.False(strip.IntersectsWith(target.Bounds)); });
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void Every_edge_is_omitted_at_five_and_included_at_six(int edge)
    {
        var monitor = new Rectangle(-200, -100, 200, 200);
        foreach (int gap in new[] { 0, 1, 2, 3, 4, 5, 6, 7 })
        {
            var target = edge switch
            {
                0 => new Rectangle(monitor.Left + gap, -60, 80, 80),
                1 => new Rectangle(monitor.Right - gap - 80, -60, 80, 80),
                2 => new Rectangle(-160, monitor.Top + gap, 80, 80),
                _ => new Rectangle(-160, monitor.Bottom - gap - 80, 80, 80)
            };
            var strips = LinuxOverlayManager.RegionStrips(target, monitor);
            Assert.Equal(gap >= 6 ? 4 : 3, strips.Length);
            Assert.All(strips, strip => { Assert.True(monitor.Contains(strip)); Assert.False(strip.IntersectsWith(target)); });
        }
    }

    [Fact]
    public void Full_monitor_and_odd_trim_have_no_strips()
    {
        var monitor = new Rectangle(0, 0, 101, 101);
        Assert.Empty(LinuxOverlayManager.RegionStrips(new Rectangle(0, 0, 100, 100), monitor));
    }

    [Fact]
    public void Hidden_owner_and_non_region_active_states_show_no_pieces()
    {
        var native = new FakeWindows();
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        var target = CaptureTarget.ForMonitor(monitors[0]);
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        manager.Update(false, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        Assert.Empty(native.Pieces);
        manager.Update(true, RecordingState.Recording, OverlayMode.Recording, target, monitors);
        Assert.Empty(native.Pieces);
        manager.Update(true, RecordingState.Paused, OverlayMode.Paused, CaptureTarget.ForAll(monitors), monitors);
        Assert.Empty(native.Pieces);
    }
    [Fact]
    public void Start_and_finalization_keep_badges_hidden_until_both_states_are_idle()
    {
        var native = new FakeWindows();
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        var target = CaptureTarget.ForRegion(new Rectangle(100, 100, 640, 360), monitors, 1);
        void Update(RecordingState state, OverlayMode mode) => manager.Update(true, state, mode, target, monitors);
        Update(RecordingState.Idle, OverlayMode.Idle);
        Assert.Single(native.Pieces);
        Assert.True(manager.PrepareStart());
        Assert.Empty(native.Pieces);
        Update(RecordingState.Idle, OverlayMode.Recording);
        Assert.Empty(native.Pieces);
        Update(RecordingState.Recording, OverlayMode.Recording);
        Assert.Equal(4, native.Pieces.Count);
        Update(RecordingState.Paused, OverlayMode.Paused);
        Assert.All(native.Pieces, p => Assert.Equal(0xffcc00u, p.Color));
        Update(RecordingState.Finalizing, OverlayMode.Idle);
        Assert.Empty(native.Pieces);
        Update(RecordingState.Idle, OverlayMode.Idle);
        Assert.Single(native.Pieces);
        int calls = native.PresentCount;
        Update(RecordingState.Idle, OverlayMode.Idle);
        Assert.Equal(calls, native.PresentCount);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Failed_update_allows_start_only_if_cleanup_succeeds(bool failHide)
    {
        var native = new FakeWindows();
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        var target = CaptureTarget.ForMonitor(monitors[0]);
        native.FailPresent = true;
        native.FailHide = failHide;
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        Assert.True(manager.Unavailable);
        Assert.Equal(failHide, manager.Unsafe);
        Assert.Equal(!failHide, manager.PrepareStart());
    }

    [Fact]
    public void Partial_presentation_is_cleared_and_setup_is_not_retried()
    {
        var native = new FakeWindows { FailPresent = true, PublishBeforeFailure = true };
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        var target = CaptureTarget.ForMonitor(monitors[0]);
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        Assert.Empty(native.Pieces);
        Assert.True(manager.Unavailable);
        Assert.False(manager.Unsafe);
        Assert.True(native.Disposed);
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        Assert.Equal(1, native.PresentCount);
        Assert.True(manager.PrepareStart());
        manager.Dispose();
        manager.Dispose();
        Assert.Equal(1, native.DisposeCount);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void Corner_gaps_independently_control_adjacent_sides(int corner)
    {
        var monitor = new Rectangle(0, 0, 100, 100);
        foreach (int xGap in new[] { 0, 5, 6 })
        foreach (int yGap in new[] { 0, 5, 6 })
        {
            int x = (corner & 1) == 0 ? xGap : 50 - xGap;
            int y = (corner & 2) == 0 ? yGap : 50 - yGap;
            var bounds = new Rectangle(x, y, 50, 50);
            var strips = LinuxOverlayManager.RegionStrips(bounds, monitor);
            Assert.Equal(2 + (xGap >= 6 ? 1 : 0) + (yGap >= 6 ? 1 : 0), strips.Length);
            Assert.All(strips, strip => { Assert.True(monitor.Contains(strip)); Assert.False(strip.IntersectsWith(bounds)); });
        }
    }

    [Theory]
    [InlineData(true, false)] [InlineData(false, true)]
    public async Task Rec_command_checks_prerequisites_before_cleanup_or_start(bool allowed, bool controllerEnabled)
    {
        var native = new FakeWindows();
        using var manager = new LinuxOverlayManager(native);
        var gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), null, true);
        int starts = 0;
        bool started = await StartRecordingAsync(gate, allowed, controllerEnabled, manager, () => { starts++; return Task.CompletedTask; });
        Assert.False(started);
        Assert.Equal(0, starts);
        Assert.Equal(0, native.HideCount);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Rec_command_allows_safe_unavailable_overlays_and_blocks_unsafe_cleanup(bool unsafeHide)
    {
        var native = new FakeWindows { FailPresent = true, FailHide = unsafeHide };
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, CaptureTarget.ForMonitor(monitors[0]), monitors);
        var gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), null, true);
        int starts = 0;
        bool started = await StartRecordingAsync(gate, true, true, manager, () => { starts++; return Task.CompletedTask; });
        Assert.Equal(!unsafeHide, started);
        Assert.Equal(unsafeHide ? 0 : 1, starts);
    }

    [Fact]
    public async Task Pending_start_reentry_is_rejected_and_failed_start_restores_badge()
    {
        var native = new FakeWindows();
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        var target = CaptureTarget.ForMonitor(monitors[0]);
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        var gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), null, true);
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool canStart = true;
        int calls = 0;
        Task Start()
        {
            calls++;
            if (calls > 1) throw new InvalidOperationException("reentrant start reached the session");
            canStart = false;
            manager.Update(true, RecordingState.Idle, OverlayMode.Recording, target, monitors);
            return pending.Task;
        }
        var first = StartRecordingAsync(gate, true, canStart, manager, Start);
        Assert.Empty(native.Pieces);
        Assert.False(await StartRecordingAsync(gate, true, canStart, manager, Start));
        Assert.Equal(1, calls);
        pending.SetException(new InvalidOperationException("failed start"));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await first);
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        Assert.Single(native.Pieces);
    }

    [Fact]
    public void Close_veto_during_finalization_does_not_restore_badges()
    {
        var native = new FakeWindows();
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        var target = CaptureTarget.ForMonitor(monitors[0]);
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        manager.Update(false, RecordingState.Finalizing, OverlayMode.Idle, target, monitors);
        Assert.Empty(native.Pieces);
        manager.Update(true, RecordingState.Finalizing, OverlayMode.Idle, target, monitors);
        Assert.Empty(native.Pieces);
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, target, monitors);
        Assert.Single(native.Pieces);
    }

    [Fact]
    public async Task Rec_command_refuses_when_visible_badges_cannot_be_cleared()
    {
        var native = new FakeWindows();
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, CaptureTarget.ForMonitor(monitors[0]), monitors);
        Assert.Single(native.Pieces);
        native.FailHide = true;
        var gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), null, true);
        bool called = false;
        Assert.False(await StartRecordingAsync(gate, true, true, manager, () => { called = true; return Task.CompletedTask; }));
        Assert.True(manager.Unsafe);
        Assert.False(called);
        Assert.False(await StartRecordingAsync(gate, true, true, manager, () => { called = true; return Task.CompletedTask; }));
        Assert.False(called);
    }

    [Fact]
    public async Task Safe_overlay_warning_does_not_override_a_failed_recording_prerequisite()
    {
        var native = new FakeWindows { FailPresent = true };
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, CaptureTarget.ForMonitor(monitors[0]), monitors);
        Assert.True(manager.Unavailable);
        var gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), "ERROR: ffmpeg unavailable", true);
        bool called = false;
        Assert.False(await StartRecordingAsync(gate, true, true, manager, () => { called = true; return Task.CompletedTask; }));
        Assert.False(called);
    }

    [Fact]
    public void Invalid_display_fails_before_mapping_any_native_window()
    {
        Assert.Throws<InvalidOperationException>(() => new X11OverlayWindows("not a display"));
    }

    [Fact]
    public void Disposal_failure_marks_the_failed_renderer_unsafe_and_is_not_repeated()
    {
        var native = new FakeWindows { FailPresent = true, FailDispose = true };
        using var manager = new LinuxOverlayManager(native);
        var monitors = new[] { new MonitorInfo(1, new Rectangle(0, 0, 1000, 800), true) };
        manager.Update(true, RecordingState.Idle, OverlayMode.Idle, CaptureTarget.ForMonitor(monitors[0]), monitors);
        Assert.True(manager.Unavailable);
        Assert.True(manager.Unsafe);
        Assert.False(manager.PrepareStart());
        manager.Dispose();
        Assert.Equal(1, native.DisposeCount);
    }

    private static Task<bool> StartRecordingAsync(LinuxStartupGate gate, bool allowed, bool controllerCanStart,
        LinuxOverlayManager? overlays, Func<Task> start)
    {
        return new PreviewStartTransition().RunAsync(
            () => MainWindow.CanStartRecording(gate, allowed, controllerCanStart),
            () => overlays?.PrepareStart() ?? true,
            () => false, () => Task.CompletedTask, start, () => { });
    }

    private sealed class FakeWindows : IOverlayWindows
    {
        internal IReadOnlyList<OverlayPiece> Pieces = Array.Empty<OverlayPiece>();
        internal bool FailPresent, FailHide, PublishBeforeFailure, Disposed, FailDispose;
        internal int PresentCount, DisposeCount, HideCount;
        public void Present(IReadOnlyList<OverlayPiece> pieces)
        {
            PresentCount++;
            if (FailPresent)
            {
                if (PublishBeforeFailure) Pieces = pieces;
                throw new InvalidOperationException();
            }
            Pieces = pieces;
        }
        public void Hide() { HideCount++; if (FailHide) throw new InvalidOperationException(); Pieces = Array.Empty<OverlayPiece>(); }
        public void Dispose() { Disposed = true; DisposeCount++; if (FailDispose) throw new InvalidOperationException(); }
    }
}
