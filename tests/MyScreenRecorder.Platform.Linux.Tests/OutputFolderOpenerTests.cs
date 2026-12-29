using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Collection(typeof(ProcessEnvironmentCollection))]
public sealed class OutputFolderOpenerTests : IDisposable
{
    private readonly DirectoryInfo _root;

    public OutputFolderOpenerTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "xdg-open and the fake opener are POSIX");
        _root = Directory.CreateTempSubdirectory("msr-open-tests-");
    }

    [Fact]
    public async Task Open_passes_the_folder_as_one_verbatim_argument_without_the_launcher()
    {
        var log = Path.Combine(_root.FullName, "arguments.txt");
        var folder = Path.Combine(_root.FullName, "folder with spaces and \"quotes\"");
        WriteOpener("printf '%s\\n' \"$#\" \"$1\" > \"$MSR_OPEN_LOG\"\n");
        using var scope = new EnvironmentScope(("PATH", _root.FullName), ("MSR_OPEN_LOG", log));

        OutputFolderOpener.Open(folder);
        await WaitForFile(log);

        Assert.Equal(new[] { "1", folder }, File.ReadAllLines(log));
    }

    [Fact]
    public async Task A_later_nonzero_opener_exit_is_not_observed_or_reworded()
    {
        var log = Path.Combine(_root.FullName, "started.txt");
        var finished = Path.Combine(_root.FullName, "finished.txt");
        WriteOpener("printf 'started\n' > \"$MSR_OPEN_LOG\"\n/bin/sleep 2\nprintf 'fake opener failure\n' >&2\nprintf 'done\n' > \"$MSR_OPEN_FINISHED\"\nexit 7\n");
        using var scope = new EnvironmentScope(("PATH", _root.FullName), ("MSR_OPEN_LOG", log), ("MSR_OPEN_FINISHED", finished));

        var watch = Stopwatch.StartNew();
        OutputFolderOpener.Open(_root.FullName);
        watch.Stop();
        await WaitForFile(log);
        await WaitForFile(finished);

        Assert.Equal("started\n", File.ReadAllText(log));
        Assert.Equal("done\n", File.ReadAllText(finished));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"Open waited {watch.Elapsed} for xdg-open");
    }

    [Fact]
    public void Missing_xdg_open_throws_the_Process_Start_failure_to_the_view()
    {
        using var scope = new EnvironmentScope(("PATH", _root.FullName));

        var error = Assert.Throws<Win32Exception>(() => OutputFolderOpener.Open(_root.FullName));

        Assert.Contains("xdg-open", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Selection_uses_the_snapshot_and_skips_folder_on_success()
    {
        string? selected = null;
        int folders = 0;
        var opener = new OpenOperation((path, _) => { selected = path; return Task.CompletedTask; }, _ => folders++, _ => { });
        await opener.RunAsync("/tmp/a %20/Я.mkv", "/recordings");
        Assert.Equal("/tmp/a %20/Я.mkv", selected);
        Assert.Equal(0, folders);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_invalidates_pending_selection_and_does_not_clear_a_new_operation(bool failure)
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0, folders = 0, updates = 0;
        var opener = new OpenOperation((_, _) => ++calls == 1 ? first.Task : second.Task, _ => folders++, _ => { }, () => updates++);
        var old = opener.RunAsync("/old", "/folder");
        opener.Invalidate();
        var current = opener.RunAsync("/new", "/folder");
        if (failure) first.SetException(new Exception("late"));
        else first.SetResult();
        await old;
        Assert.Equal(2, updates);
        Assert.True(opener.Pending);
        second.SetResult();
        await current;
        Assert.False(opener.Pending);
        Assert.Equal(3, updates);
        Assert.Equal(0, folders);
    }

    [Fact]
    public async Task Null_target_opens_folder_without_selection()
    {
        int selected = 0, opened = 0;
        var operation = new OpenOperation((_, _) => { selected++; return Task.CompletedTask; }, folder => { Assert.Equal("/folder", folder); opened++; }, _ => throw new Exception());
        await operation.RunAsync(null, "/folder");
        Assert.Equal(0, selected);
        Assert.Equal(1, opened);
    }

    [Fact]
    public async Task Selection_failure_opens_folder_once_and_reports_start_error()
    {
        int opened = 0;
        Exception? reported = null;
        var operation = new OpenOperation((_, _) => Task.FromException(new Exception("selection")), _ => { opened++; throw new InvalidOperationException("open"); }, error => reported = error);
        await operation.RunAsync("/file", "/folder");
        Assert.Equal(1, opened);
        Assert.Equal("open", reported?.Message);
        Assert.False(operation.Pending);
    }

    [Fact]
    public async Task Duplicate_click_is_ignored_while_selection_is_pending()
    {
        var selection = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0, folders = 0;
        var operation = new OpenOperation((_, _) => { calls++; return selection.Task; }, _ => folders++, _ => { });
        var first = operation.RunAsync("/first", "/folder");
        await operation.RunAsync(null, "/folder").WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        Assert.Equal(1, calls);
        Assert.Equal(0, folders);
        selection.SetResult();
        await first;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deadline_at_each_wait_opens_folder_once_and_ignores_late_failure(bool afterDispatch)
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int sent = 0, opened = 0, errors = 0;
        var operation = new OpenOperation((_, token) => OutputFolderOpener.SelectWithDeadlineAsync(
            () => afterDispatch ? Task.CompletedTask : held.Task,
            () => { sent++; return held.Task; }, token), _ => opened++, _ => errors++);
        var pending = operation.RunAsync("/file", "/folder");
        Assert.Equal(afterDispatch ? 1 : 0, sent);
        await pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(1, opened);
        held.SetException(new Exception("late"));
        await Task.Yield();
        Assert.Equal(1, opened);
        Assert.Equal(0, errors);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_at_each_wait_cancels_without_fallback(bool afterDispatch)
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int sent = 0, opened = 0;
        var operation = new OpenOperation((_, token) => OutputFolderOpener.SelectWithDeadlineAsync(
            () => afterDispatch ? Task.CompletedTask : held.Task,
            () => { sent++; return held.Task; }, token), _ => opened++, _ => throw new Exception());
        var pending = operation.RunAsync("/file", "/folder");
        operation.Invalidate();
        await pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        held.SetResult();
        Assert.Equal(afterDispatch ? 1 : 0, sent);
        Assert.Equal(0, opened);
    }

    [Fact]
    public async Task Cancellation_after_connection_prevents_dispatch()
    {
        using var cancellation = new CancellationTokenSource();
        int sent = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OutputFolderOpener.SelectWithDeadlineAsync(
            () => { cancellation.Cancel(); return Task.CompletedTask; },
            () => { sent++; return Task.CompletedTask; }, cancellation.Token));
        Assert.Equal(0, sent);
    }

    [Fact]
    public void Uri_encodes_raw_path_components_once()
    {
        Assert.Equal("file:///tmp/a%20b/%2520/%252e%252e/%252F/%2541/%D0%AF%27%22%5C%23%3F.mkv", OutputFolderOpener.FileUri("/tmp/a b/%20/%2e%2e/%2F/%41/Я'\"\\#?.mkv"));
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    private void WriteOpener(string body)
    {
        LinuxChildProcessLauncherTests.WriteExecutable(Path.Combine(_root.FullName, "xdg-open"), "#!/bin/sh\n" + body);
    }

    private static async Task WaitForFile(string path)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!File.Exists(path) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        Assert.True(File.Exists(path), "the fake xdg-open did not run within 5 s");
    }
}
