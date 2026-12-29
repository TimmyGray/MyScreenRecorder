using System;
using System.Text;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class ProcessEvidenceTests
{
    private static byte[] Bytes(string value) => Encoding.UTF8.GetBytes(value);

    [Fact]
    public void CompleteArgvRequiresExactFinalDestination()
    {
        var path = "/tmp/out/.parts/2026-12-29_01-02-03/seg_000.mkv";
        Assert.True(ProcessEvidence.HasSegmentDestination(Bytes("ffmpeg\0-i\0source\0" + path + "\0"), "/tmp/out"));
        Assert.False(ProcessEvidence.HasSegmentDestination(Bytes("ffmpeg\0-i\0" + path + "\0other\0"), "/tmp/out"));
        Assert.False(ProcessEvidence.HasSegmentDestination(Bytes("ffmpeg\0-i\0" + path + "\0"), "/tmp/out"));
        Assert.False(ProcessEvidence.HasSegmentDestination(Bytes("ffmpeg\0" + path), "/tmp/out"));
        Assert.False(ProcessEvidence.HasSegmentDestination(new byte[] { 0xff, 0 }, "/tmp/out"));
    }

    [Theory]
    [InlineData("MSR_SEGMENT_OWNER=v1:123\0", 123)]
    [InlineData("x=y\0MSR_SEGMENT_OWNER=v1:123\0other=z\0", 123)]
    [InlineData("MSR_SEGMENT_OWNER=v1:0123\0", 0)]
    [InlineData("MSR_SEGMENT_OWNER=v1:123\0MSR_SEGMENT_OWNER=v1:123\0", 0)]
    [InlineData("MSR_SEGMENT_OWNER=v1:123", 0)]
    [InlineData("MSR_SEGMENT_OWNER=v1:2147483648\0", 0)]
    public void MarkerMustBeUniqueCompleteAndCanonical(string environment, int expected)
    {
        Assert.Equal(expected, ProcessEvidence.OwnerPid(Bytes(environment)));
    }

    [Theory]
    [InlineData("Name:\tffmpeg\nUid:\t10\t20\t30\t40\n", 20)]
    [InlineData("Uid:\t1\t2\t3\t4\nUid:\t1\t2\t3\t4\n", -1)]
    [InlineData("Uid:\t1\t-2\t3\t4\n", -1)]
    [InlineData("Name:\tffmpeg\n", -1)]
    public void ReadsOnlyCompleteUniqueEffectiveUid(string status, int expected)
    {
        Assert.Equal(expected, ProcessEvidence.EffectiveUid(Bytes(status)));
    }

    [Fact]
    public void WrapperRequiresTheExactLauncherArgumentPrefix()
    {
        var target = "/tmp/out/.parts/2026-12-29_01-02-03/seg_000.mkv";
        var shell = "/bin/sh\0-c\0" + LinuxChildProcessLauncher.ShimScript + "\0sh\0/usr/bin/setpriv\0/opt/ffmpeg\0-i\0source\0" + target + "\0";
        Assert.True(ProcessEvidence.IsPendingWrapper(Bytes(shell), "/bin/sh", "/usr/bin/setpriv", "/opt/ffmpeg", "/tmp/out"));
        Assert.False(ProcessEvidence.IsPendingWrapper(Bytes(shell.Replace(LinuxChildProcessLauncher.ShimScript, "different")), "/bin/sh", "/usr/bin/setpriv", "/opt/ffmpeg", "/tmp/out"));
        Assert.False(ProcessEvidence.IsPendingWrapper(Bytes(shell), "/bin/sh", "/usr/bin/setpriv", "/opt/other", "/tmp/out"));
    }

    [Theory]
    [InlineData("1 0 0:1 / /proc rw - proc proc rw\n", true)]
    [InlineData("1 0 0:1 / /proc rw - proc proc rw,hidepid=2\n", false)]
    [InlineData("1 0 0:1 /other /proc rw - proc proc rw\n", false)]
    [InlineData("1 0 0:1 / /proc rw - proc proc rw", false)]
    public void ProcViewMustExposeTheFullPidNamespace(string mountInfo, bool expected)
    {
        Assert.Equal(expected, ProcessEvidence.HasVisibleProcMount(Bytes(mountInfo)));
    }
}
