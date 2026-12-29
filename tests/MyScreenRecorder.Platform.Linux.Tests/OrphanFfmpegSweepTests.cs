using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class OrphanFfmpegSweepTests : IDisposable
{
    private readonly DirectoryInfo _proc;
    private readonly List<AnonymousPipeServerStream> _pipes = new();
    private readonly string _binary;
    private readonly string _root;
    private readonly string _destination;
    private int _ms;

    public OrphanFfmpegSweepTests()
    {
        Assert.SkipWhen(!OperatingSystem.IsLinux(), "needs Linux procfs");
        _proc = Directory.CreateTempSubdirectory("msr-proc-");
        try
        {
            _root = Path.Combine(_proc.FullName, "Видео 1");
            _destination = Path.Combine(_root, ".parts", "2026-12-29_01-02-03", "seg_1000.mkv");
            _binary = Path.Combine(_proc.FullName, "ffmpeg");
            File.WriteAllText(_binary, "");
            var self = _proc.CreateSubdirectory("self");
            self.CreateSubdirectory("ns");
            File.WriteAllText(Path.Combine(self.FullName, "mountinfo"), "1 0 0:1 / /proc rw - proc proc rw\n");
            File.WriteAllText(Path.Combine(self.FullName, "stat"), $"{Environment.ProcessId} (self) R 0");
            File.WriteAllText(Path.Combine(self.FullName, "status"), "Uid: 5 5 5 5\n");
            foreach (var ns in new[] { "net", "pid" }) File.WriteAllText(Path.Combine(self.FullName, "ns", ns), "");
        }
        catch { _proc.Delete(true); throw; }
    }

    private string Entry(string file, int pid = 123) => Path.Combine(_proc.FullName, pid.ToString(), file);

    private AnonymousPipeServerStream AttachPipe(int pid = 123)
    {
        var pipe = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
        _pipes.Add(pipe);
        File.Delete(Entry("fd/0", pid));
        File.CreateSymbolicLink(Entry("fd/0", pid), "/proc/self/fd/" + pipe.SafePipeHandle.DangerousGetHandle().ToInt32());
        return pipe;
    }

    private AnonymousPipeServerStream Add(int pid = 123, bool wrapper = false)
    {
        Directory.CreateDirectory(Entry("ns", pid));
        Directory.CreateDirectory(Entry("fd", pid));
        Directory.CreateDirectory(Entry("fdinfo", pid));
        File.WriteAllText(Entry("fdinfo/0", pid), "flags:\t00\n");
        File.WriteAllText(Entry("stat", pid), $"{pid} (record) R 0");
        File.WriteAllText(Entry("status", pid), "Uid: 5 5 5 5\n");
        File.WriteAllText(Entry("environ", pid), "MSR_SEGMENT_OWNER=v1:99\0");
        foreach (var ns in new[] { "net", "pid" })
            File.CreateSymbolicLink(Entry("ns/" + ns, pid), Path.Combine(_proc.FullName, "self/ns", ns));
        File.CreateSymbolicLink(Entry("exe", pid), wrapper ? "/bin/sh" : _binary);
        var prefix = wrapper ? $"/bin/sh\0-c\0{LinuxChildProcessLauncher.ShimScript}\0sh\0/usr/bin/setpriv\0" : "";
        File.WriteAllText(Entry("cmdline", pid), prefix + _binary + "\0-y\0" + _destination + "\0");
        return AttachPipe(pid);
    }

    private OrphanSweepResult Run(Action<int>? step = null, Action? afterOpenWriter = null)
    {
        using var root = LinuxProcessProbe.OpenDirectory(_proc.FullName);
        Assert.NotNull(root);
        using var inspection = OrphanProcessInspection.FromProc(root, _root, _binary, "/usr/bin/setpriv");
        Assert.NotNull(inspection);
        var calls = 0;
        return OrphanFfmpegSweep.Run(inspection, () =>
        {
            Assert.True(++calls < 10000, "recovery loop failed to advance its clock");
            return TimeSpan.FromMilliseconds(_ms);
        }, delay =>
        {
            _ms += (int)delay.TotalMilliseconds;
            step?.Invoke(_ms);
        }, afterOpenWriter);
    }

    private static void AssertRequests(AnonymousPipeServerStream pipe, string expected)
    {
        pipe.DisposeLocalCopyOfClientHandle();
        using var reader = new StreamReader(pipe, Encoding.ASCII);
        Assert.Equal(expected, reader.ReadToEnd());
    }

    [Fact]
    public void Complete_empty_scan_returns_immediately()
    {
        Assert.Equal(OrphanSweepResult.Clear, Run());
        Assert.Equal(0, _ms);
    }

    [Fact]
    public void Deadline_before_the_first_scan_is_incomplete()
    {
        _ms = 2000;
        Assert.Equal(OrphanSweepResult.Incomplete, Run());
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("uid")]
    [InlineData("pid")]
    [InlineData("net")]
    [InlineData("exe")]
    [InlineData("marker")]
    [InlineData("output")]
    [InlineData("pipe")]
    [InlineData("replacement")]
    [InlineData("lost")]
    public void Identity_changes_during_grace_never_authorize_a_successor(string change)
    {
        var original = Add();
        AnonymousPipeServerStream? successor = null;
        var result = Run(ms =>
        {
            if (ms != 500) return;
            switch (change)
            {
                case "owner": _proc.CreateSubdirectory("99"); break;
                case "uid": File.WriteAllText(Entry("status"), "Uid: 5 7 5 5\n"); break;
                case "net":
                case "pid":
                    File.Delete(Entry("ns/" + change));
                    File.WriteAllText(Entry("ns/" + change), "different");
                    break;
                case "exe":
                    File.Move(_binary, _binary + ".old");
                    File.WriteAllText(_binary, "new");
                    break;
                case "marker": File.WriteAllText(Entry("environ"), "MSR_SEGMENT_OWNER=v1:98\0"); break;
                case "output": File.WriteAllText(Entry("cmdline"), _binary + "\0-y\0" + _destination.Replace("1000", "1001") + "\0"); break;
                case "pipe": successor = AttachPipe(); break;
                case "replacement":
                    Directory.Move(Entry(""), _proc.FullName + "/gone");
                    File.WriteAllText(_proc.FullName + "/gone/stat", "123 (old) Z 0");
                    successor = Add();
                    break;
                case "lost": File.Delete(Entry("environ")); break;
            }
        });
        Assert.Equal(change == "replacement" ? OrphanSweepResult.Clear : OrphanSweepResult.Blocked, result);
        AssertRequests(original, "");
        if (successor is not null) AssertRequests(successor, "");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("pipe")]
    public void Identity_changes_after_opening_writer_never_receive_quit(string change)
    {
        var original = Add();
        AnonymousPipeServerStream? replacement = null;
        var injected = false;
        var result = Run(afterOpenWriter: () =>
        {
            Assert.False(injected);
            injected = true;
            if (change == "owner") _proc.CreateSubdirectory("99");
            else replacement = AttachPipe();
        });
        Assert.True(injected);
        Assert.Equal(OrphanSweepResult.Blocked, result);
        Assert.Equal(2000, _ms);
        AssertRequests(original, "");
        if (replacement is not null) AssertRequests(replacement, "");
    }

    [Fact]
    public void Mixed_survivor_blocks_despite_exit_and_partial_scan_then_restart_rechecks()
    {
        var stopped = Add();
        var survivor = Add(124);
        var incomplete = Add(125);
        File.Delete(Entry("environ", 125));
        Assert.Equal(OrphanSweepResult.Blocked, Run(ms =>
        {
            if (ms == 1200) File.WriteAllText(Entry("stat"), "123 (finished) Z 0");
        }));
        Assert.Equal(2000, _ms);
        AssertRequests(stopped, "q\n");
        AssertRequests(survivor, "q\n");
        AssertRequests(incomplete, "");
        File.WriteAllText(Entry("stat", 124), "124 (finished) Z 0");
        _ms = 0;
        Assert.Equal(OrphanSweepResult.Incomplete, Run());
        Assert.Equal(0, _ms);
    }

    [Fact]
    public void Wrapper_exit_rechecks_the_new_child_without_writing_to_the_wrapper()
    {
        Assert.SkipUnless(File.Exists("/usr/bin/setpriv"), "requires setpriv");
        var wrapper = Add(wrapper: true);
        AnonymousPipeServerStream? child = null;
        var result = Run(ms =>
        {
            if (ms == 300)
            {
                File.WriteAllText(Entry("stat"), "123 (sh) Z 0");
                child = Add(124);
            }
            if (ms == 1100) File.WriteAllText(Entry("stat", 124), "124 (ffmpeg) Z 0");
        });
        Assert.NotNull(child);
        Assert.Equal(OrphanSweepResult.Clear, result);
        AssertRequests(wrapper, "");
        AssertRequests(child, "q\n");
    }

    [Fact]
    public void A_writer_in_fd_zero_cannot_receive_input_on_behalf_of_a_different_reader()
    {
        var pipe = Add();
        File.Delete(Entry("fd/0"));
        File.CreateSymbolicLink(Entry("fd/0"), "/proc/self/fd/" + pipe.ClientSafePipeHandle.DangerousGetHandle().ToInt32());
        File.WriteAllText(Entry("fdinfo/0"), "flags:\t01\n");
        Assert.Equal(OrphanSweepResult.Blocked, Run());
        AssertRequests(pipe, "");
    }

    [Fact]
    public void Missing_command_for_the_resolved_image_warns_without_contacting_it()
    {
        var pipe = Add();
        File.Delete(Entry("cmdline"));
        Assert.Equal(OrphanSweepResult.Incomplete, Run());
        AssertRequests(pipe, "");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("legacy")]
    [InlineData("exe")]
    [InlineData("wrong-root")]
    public void Nonmatches_do_not_delay_or_warn(string reason)
    {
        var pipe = Add();
        switch (reason)
        {
            case "owner": _proc.CreateSubdirectory("99"); break;
            case "legacy": File.WriteAllText(Entry("environ"), "X=1\0"); break;
            case "exe":
                File.Delete(Entry("exe"));
                File.CreateSymbolicLink(Entry("exe"), "/bin/sh");
                break;
            case "wrong-root": File.WriteAllText(Entry("cmdline"), _binary + "\0-y\0" + _destination.Replace("Видео 1", "Видео 10") + "\0"); break;
        }
        Assert.Equal(OrphanSweepResult.Clear, Run());
        Assert.Equal(0, _ms);
        AssertRequests(pipe, "");
    }

    [Fact]
    public void Fresh_pass_after_interruption_does_not_replay_a_previous_command()
    {
        var pipe = Add();
        Assert.Throws<OperationCanceledException>(() => Run(_ => throw new OperationCanceledException()));
        _proc.CreateSubdirectory("99");
        _ms = 0;
        Assert.Equal(OrphanSweepResult.Clear, Run());
        AssertRequests(pipe, "");
    }

    [Fact]
    public void Exceeding_the_shared_deadline_during_grace_never_starts_a_write()
    {
        var first = Add();
        var second = Add(124);
        Assert.Equal(OrphanSweepResult.Blocked, Run(_ => _ms = 2001));
        AssertRequests(first, "");
        AssertRequests(second, "");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pending_exec_must_preserve_its_destination(bool unchanged)
    {
        Assert.SkipUnless(File.Exists("/usr/bin/setpriv"), "requires setpriv");
        var pipe = Add(wrapper: true);
        var outcome = Run(ms =>
        {
            if (ms != 300) return;
            File.Delete(Entry("exe"));
            File.CreateSymbolicLink(Entry("exe"), _binary);
            var destination = unchanged ? _destination : _destination.Replace("1000", "1001");
            File.WriteAllText(Entry("cmdline"), _binary + "\0-y\0" + destination + "\0");
        });
        Assert.Equal(OrphanSweepResult.Blocked, outcome);
        AssertRequests(pipe, unchanged ? "q\n" : "");
    }

    [Fact]
    public void Natural_exit_before_grace_receives_nothing()
    {
        var pipe = Add();
        Assert.Equal(OrphanSweepResult.Clear, Run(ms =>
        {
            if (ms == 500) File.WriteAllText(Entry("stat"), "123 (finished) Z 0");
        }));
        Assert.Equal(500, _ms);
        AssertRequests(pipe, "");
    }

    public void Dispose()
    {
        foreach (var pipe in _pipes) pipe.Dispose();
        _proc.Delete(true);
    }
}
