using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Linux;
using MyScreenRecorder.Platform;
using MyScreenRecorder.Platform.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class FfmpegPreviewTests : IDisposable
{
    private const int StartLines = 19;
    private DirectoryInfo? _root;
    private LinuxChildProcessLauncher? _launcher;

    public FfmpegPreviewTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the preview child uses the POSIX launcher and shell");
        _root = Directory.CreateTempSubdirectory("msr-preview-tests-");
        _launcher = LinuxChildProcessLauncher.Create();
        Assert.True(_launcher.UsesParentDeathSignal, "setpriv with --pdeathsig not found on PATH");
    }

    [Fact]
    public async Task Start_passes_the_spec_verbatim_delivers_a_whole_frame_and_dispose_kills_the_tree()
    {
        var script = Script("frame.sh", out var log, "/usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010'\n/bin/sleep 30\n");
        var target = Target(2, 1);
        var completed = new TaskCompletionSource<(PreviewSpec Spec, byte[] Bytes)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var preview = Preview(script, (spec, bytes) => completed.TrySetResult((spec, bytes)));
        int[] pids;
        try
        {
            preview.Update(target, true);
            var frame = await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await WaitForLines(log, StartLines);

            Assert.Equal(2, frame.Spec.Width);
            Assert.Equal(1, frame.Spec.Height);
            Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, frame.Bytes);
            var lines = File.ReadAllLines(log);
            Assert.Equal(PreviewSpec.Create(target.Bounds, ":0").Arguments, lines.Skip(2).Take(StartLines - 2));
            pids = lines.Take(2).Select(int.Parse).ToArray();
        }
        finally
        {
            preview.Dispose();
        }

        foreach (var pid in pids) Assert.True(LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(2)), "preview PID remained: " + pid);
    }

    [Fact]
    public async Task Target_change_kills_the_old_tree_while_an_unchanged_target_does_not_restart()
    {
        var script = Script("target.sh", out var log, "/bin/sleep 30\n");
        var preview = Preview(script, (_, _) => { });
        var first = Target(2, 1);
        try
        {
            preview.Update(first, true);
            await WaitForLines(log, StartLines);
            preview.Update(first, true);
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Assert.Equal(StartLines, File.ReadAllLines(log).Length);
            var oldPids = File.ReadAllLines(log).Take(2).Select(int.Parse).ToArray();

            preview.Update(Target(4, 2), true);
            await WaitForLines(log, StartLines * 2);
            foreach (var pid in oldPids) Assert.True(LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(2)), "old preview PID remained: " + pid);
            var all = File.ReadAllLines(log);
            Assert.Equal("4x2", all[StartLines + 2 + 7]);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task Disabling_stops_and_reenabling_starts_a_new_process()
    {
        var script = Script("enable.sh", out var log, "/bin/sleep 30\n");
        var preview = Preview(script, (_, _) => { });
        var target = Target(2, 1);
        try
        {
            preview.Update(target, true);
            await WaitForLines(log, StartLines);
            var oldPids = File.ReadAllLines(log).Take(2).Select(int.Parse).ToArray();
            preview.Update(target, false);
            foreach (var pid in oldPids) Assert.True(LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(2)), "disabled preview PID remained: " + pid);

            preview.Update(target, true);
            await WaitForLines(log, StartLines * 2);
            var current = File.ReadAllLines(log).Skip(StartLines).Take(2).Select(int.Parse).ToArray();
            Assert.True(current.All(LinuxChildProcessLauncherTests.Alive), "the resumed preview tree is not alive");
            Assert.NotEqual(oldPids[0], current[0]);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task Unexpected_exit_is_quiet_until_Tick_retries_with_a_new_process()
    {
        var script = Script("exit.sh", out var log, "exit 0\n");
        var actions = new ConcurrentQueue<Action>();
        var preview = new FfmpegPreview(_launcher!, script, ":0", actions.Enqueue, (_, _) => { });
        try
        {
            preview.Update(Target(2, 1), true);
            await WaitForLines(log, StartLines);
            await WaitUntil(() => actions.Count >= 1);
            while (actions.TryDequeue(out var action)) action();
            Assert.Equal(StartLines, File.ReadAllLines(log).Length);

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (File.ReadAllLines(log).Length < StartLines * 2 && DateTime.UtcNow < deadline)
            {
                preview.Tick();
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
            Assert.Equal(StartLines * 2, File.ReadAllLines(log).Length);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task A_failed_start_does_not_reuse_the_rewritten_process()
    {
        var script = Script("retry.sh", out _, "/usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010'\n/bin/sleep 30\n");
        var launcher = new FailOnceLauncher();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preview = new FfmpegPreview(launcher, script, ":0", action => action(), (_, _) => completed.TrySetResult());
        try
        {
            preview.Update(Target(2, 1), true);
            Assert.Single(launcher.Starts);
            preview.Tick();
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            Assert.Equal(2, launcher.Starts.Count);
            Assert.NotSame(launcher.Starts[0], launcher.Starts[1]);
            Assert.Equal(script, launcher.Starts[1].StartInfo.FileName);
            Assert.True(launcher.Starts[1].StartInfo.RedirectStandardInput);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview()
    {
        var script = Script(
            "stale.sh",
            out var log,
            "case \"$8\" in\n2x1) /usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010' ;;\nesac\n/bin/sleep 30\n");
        var actions = new ConcurrentQueue<Action>();
        var delivered = 0;
        var preview = new FfmpegPreview(_launcher!, script, ":0", actions.Enqueue, (_, _) => ++delivered);
        try
        {
            preview.Update(Target(2, 1), true);
            await WaitForLines(log, StartLines);
            await WaitUntil(() => actions.Count >= 1);
            preview.Update(Target(4, 2), true);
            await WaitForLines(log, StartLines * 2);
            await WaitUntil(() => actions.Count >= 2);
            while (actions.TryDequeue(out var action)) action();

            Assert.Equal(0, delivered);
            var currentPids = File.ReadAllLines(log).Skip(StartLines).Take(2).Select(int.Parse);
            Assert.All(currentPids, pid => Assert.True(LinuxChildProcessLauncherTests.Alive(pid), "a stale exit stopped the new preview"));
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task Each_queued_frame_owns_a_distinct_buffer()
    {
        var script = Script(
            "buffers.sh",
            out _,
            "/usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010'\n/usr/bin/printf '\\010\\007\\006\\005\\004\\003\\002\\001'\n/bin/sleep 30\n");
        var actions = new ConcurrentQueue<Action>();
        var frames = new List<byte[]>();
        var preview = new FfmpegPreview(_launcher!, script, ":0", actions.Enqueue, (_, bytes) => frames.Add(bytes));
        try
        {
            preview.Update(Target(2, 1), true);
            await WaitUntil(() => actions.Count >= 2);
            Assert.True(actions.TryDequeue(out var first));
            Assert.True(actions.TryDequeue(out var second));
            first();
            second();

            Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, frames[0]);
            Assert.Equal(new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 }, frames[1]);
            Assert.NotSame(frames[0], frames[1]);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task More_than_a_pipe_of_stderr_is_drained_before_the_frame()
    {
        var script = Script(
            "stderr.sh",
            out _,
            "/bin/dd if=/dev/zero bs=1048576 count=1 status=none 1>&2\n/usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010'\n/bin/sleep 30\n");
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preview = Preview(script, (_, _) => completed.TrySetResult());
        try
        {
            preview.Update(Target(2, 1), true);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        finally
        {
            preview.Dispose();
        }
    }

    public void Dispose()
    {
        _root?.Delete(recursive: true);
    }

    private FfmpegPreview Preview(string script, Action<PreviewSpec, byte[]> onFrame)
    {
        return new FfmpegPreview(_launcher!, script, ":0", action => action(), onFrame);
    }

    private string Script(string name, out string log, string body)
    {
        var path = Path.Combine(_root!.FullName, name);
        log = path + ".log";
        LinuxChildProcessLauncherTests.WriteExecutable(
            path,
            "#!/bin/sh\ntrap '' TERM\nprintf '%s\\n' \"$$\" \"$PPID\" \"$@\" >> '" + log + "'\n" + body);
        return path;
    }

    private static CaptureTarget Target(int width, int height)
    {
        return new CaptureTarget(TargetKind.Monitor, new System.Drawing.Rectangle(1920, 0, width, height), "test", new[] { 1 });
    }

    private static async Task WaitForLines(string path, int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path) && File.ReadAllLines(path).Length >= count) return;
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        Assert.True(File.Exists(path) && File.ReadAllLines(path).Length >= count, "the fake preview did not log " + count + " lines");
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        Assert.True(condition(), "the asynchronous preview condition was not reached within 5 s");
    }

    private sealed class FailOnceLauncher : IChildProcessLauncher
    {
        internal List<Process> Starts { get; } = new();

        public void Start(Process process)
        {
            Starts.Add(process);
            if (Starts.Count == 1)
            {
                process.StartInfo.FileName = "/usr/bin/setpriv";
                throw new Win32Exception("planned start failure");
            }
            process.Start();
        }
    }
}
