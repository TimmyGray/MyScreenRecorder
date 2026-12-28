using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PreviewStartTransitionTests
{
    [Fact]
    public async Task Held_render_blocks_reentry_and_session_until_cleared_batch_renders()
    {
        var transition = new PreviewStartTransition();
        var log = new List<string>();
        var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var startPending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task Start() { log.Add("start"); return startPending.Task; }
        void Refresh() { log.Add("render"); if (!transition.Pending) released.TrySetResult(); }
        var first = transition.RunAsync(() => true, () => { log.Add("hide"); return true; },
            () => { log.Add("clear"); return true; }, () => rendered.Task, Start, Refresh);
        Assert.True(transition.Pending);
        Assert.Equal(new[] { "hide", "clear", "render" }, log);
        Assert.False(await transition.RunAsync(() => true, () => true, () => false, () => Task.CompletedTask,
            () => throw new InvalidOperationException("reentrant start reached"), () => { }));
        Assert.DoesNotContain("start", log);
        rendered.SetResult();
        await released.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Contains("start", log);
        Assert.False(transition.Pending);
        Assert.False(first.IsCompleted);
        startPending.SetResult();
        Assert.True(await first);
    }

    [Fact]
    public async Task Earlier_session_completion_does_not_release_a_later_transition()
    {
        var transition = new PreviewStartTransition();
        var session = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = transition.RunAsync(() => true, () => true, () => false, () => Task.CompletedTask,
            () => session.Task, () => { });
        Assert.False(transition.Pending);
        var second = transition.RunAsync(() => true, () => true, () => true, () => rendered.Task,
            () => Task.CompletedTask, () => { });
        Assert.True(transition.Pending);
        session.SetResult();
        Assert.True(await first);
        Assert.True(transition.Pending);
        rendered.SetResult();
        Assert.True(await second);
        Assert.False(transition.Pending);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Eligibility_change_or_invalidation_aborts_after_render(bool invalidate)
    {
        var transition = new PreviewStartTransition();
        var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool eligible = true, started = false;
        var task = transition.RunAsync(() => eligible, () => true, () => true, () => rendered.Task,
            () => { started = true; return Task.CompletedTask; }, () => { });
        if (invalidate) transition.Invalidate(); else eligible = false;
        rendered.SetResult();
        Assert.False(await task);
        Assert.False(started);
        Assert.False(transition.Pending);
    }

    [Fact]
    public async Task Clear_failure_releases_guard_and_restores_presentation()
    {
        var transition = new PreviewStartTransition();
        int renders = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => transition.RunAsync(() => true, () => true,
            () => throw new InvalidOperationException("clear"), () => Task.CompletedTask, () => Task.CompletedTask, () => renders++));
        Assert.False(transition.Pending);
        Assert.Equal(1, renders);
    }

    [Fact]
    public async Task Without_a_frame_no_render_wait_is_required()
    {
        var transition = new PreviewStartTransition();
        bool waited = false, started = false;
        Assert.True(await transition.RunAsync(() => true, () => true, () => false,
            () => { waited = true; return Task.CompletedTask; }, () => { started = true; return Task.CompletedTask; }, () => { }));
        Assert.False(waited);
        Assert.True(started);
    }
}
