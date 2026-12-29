using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxProcessProbeTests
{
    [Fact]
    public void PinsOnlyAnonymousPipeAndWritesQuitToIt()
    {
        Assert.SkipWhen(!OperatingSystem.IsLinux(), "requires Linux procfs");
        using var pipe = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
        var fd = pipe.ClientSafePipeHandle.DangerousGetHandle().ToInt32();
        using var pinned = LinuxProcessProbe.PinPipe($"/proc/self/fd/{fd}");
        Assert.NotNull(pinned);
        using var writer = pinned.OpenWriter();
        Assert.NotNull(writer);
        Assert.True(writer.WriteQuit());
        Assert.Equal((int)'q', pipe.ReadByte());
        Assert.Equal((int)'\n', pipe.ReadByte());
        using var file = new FileStream(Path.GetTempFileName(), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.DeleteOnClose);
        Assert.Null(LinuxProcessProbe.PinPipe($"/proc/self/fd/{file.SafeFileHandle.DangerousGetHandle().ToInt32()}"));
    }

    [Fact]
    public void Full_pipe_returns_failure_without_waiting_for_a_reader()
    {
        Assert.SkipWhen(!OperatingSystem.IsLinux(), "requires Linux procfs");
        using var pipe = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None, 4096);
        using var pinned = LinuxProcessProbe.PinPipe("/proc/self/fd/" + pipe.SafePipeHandle.DangerousGetHandle().ToInt32());
        Assert.NotNull(pinned);
        using var writer = pinned.OpenWriter();
        Assert.NotNull(writer);
        var writes = 0;
        while (writes < 1 << 20 && writer.WriteQuit()) writes++;
        Assert.InRange(writes, 1, (1 << 20) - 1);
        Assert.False(writer.WriteQuit());
    }

    [Fact]
    public void OpenedProcDirectoryReadsCurrentProcessAndRejectsAbsentPid()
    {
        Assert.SkipWhen(!OperatingSystem.IsLinux(), "requires Linux procfs");
        using var root = LinuxProcessProbe.OpenDirectory("/proc");
        Assert.NotNull(root);
        using var process = LinuxProcessProbe.OpenDirectory(root, Environment.ProcessId.ToString(), out var error);
        Assert.Equal(0, error);
        Assert.NotNull(process);
        Assert.NotNull(LinuxProcessProbe.Read(process, "cmdline", 1024 * 1024));
        Assert.Null(LinuxProcessProbe.Read(process, "cmdline", 1));
        Assert.True(LinuxProcessProbe.IdentityAt(process, "exe", out _));
        Assert.Null(LinuxProcessProbe.OpenDirectory(root, "2147483647", out error));
        Assert.Equal(2, error);
    }

    [Fact]
    public async Task InspectorRequiresMissingOwnerAndExactDestinationForOwnedFixture()
    {
        Assert.SkipWhen(!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/setpriv"), "requires Linux and setpriv");
        var target = "/tmp/private-output/.parts/2026-12-29_01-02-03/seg_000.mkv";
        var start = new ProcessStartInfo("/bin/sh")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            ArgumentList = { "-c", "printf 'READY\\n'; read x", "sh", target },
        };
        start.Environment[SegmentOwnership.Marker] = "v1:2147483647";
        using var child = Process.Start(start)!;
        try
        {
            var token = TestContext.Current.CancellationToken;
            var ready = await child.StandardOutput.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal("READY", ready);
            using var inspector = OrphanProcessInspection.Create("/tmp/private-output", "/bin/sh", "/usr/bin/setpriv");
            Assert.NotNull(inspector);
            var kind = inspector.Inspect(child.Id, out var pinned, out var owner, out var command);
            using (pinned)
            {
                Assert.Equal(InspectionKind.Capture, kind);
                Assert.Equal(2147483647, owner);
                Assert.NotNull(pinned);
                Assert.NotNull(command);
                Assert.True(inspector.StillCapture(pinned, owner, command));
                Assert.False(inspector.StillCapture(pinned, Environment.ProcessId, command));
            }
        }
        finally
        {
            if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
        }
    }
}
