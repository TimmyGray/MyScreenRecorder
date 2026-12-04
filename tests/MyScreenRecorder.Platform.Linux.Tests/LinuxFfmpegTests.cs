using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxFfmpegTests : IDisposable
{
    private const string GoodDevices = "Devices:\n D. = Demuxing supported\n D  x11grab         X11 screen capture, using XCB";
    private const string GoodProtocols = "Supported file protocols:\nInput:\n  async\n  unix\nOutput:\n  crypto\n  unix";
    private readonly DirectoryInfo _root;

    public LinuxFfmpegTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the fake ffmpeg is a POSIX shell script");
        _root = Directory.CreateTempSubdirectory("msr-ffmpeg-tests-");
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Fact]
    public void Linux_locator_options_disable_embedded_extraction()
    {
        var options = LinuxFfmpeg.LocatorOptions;
        Assert.Equal("ffmpeg", options.ExecutableName);
        Assert.Null(options.ResourceAssembly);
        Assert.Null(options.ResourceName);
        Assert.Equal(string.Empty, options.ExtractDirectory);
    }

    [Fact]
    public void Complete_devices_and_protocols_pass_and_use_the_launcher_contract()
    {
        var ffmpeg = WriteFake(GoodDevices, GoodProtocols);
        var launcher = new RecordingLauncher();

        var error = LinuxFfmpeg.CheckCapabilities(ffmpeg, launcher);

        Assert.Null(error);
        Assert.Equal(2, launcher.StartInfos.Count);
        Assert.Equal(new[] { "-devices", "-protocols" }, launcher.StartInfos.Select(info => info.ArgumentList[1]));
        Assert.All(launcher.StartInfos, info =>
        {
            Assert.Equal(ffmpeg, info.FileName);
            Assert.True(Path.IsPathRooted(info.FileName));
            Assert.False(info.UseShellExecute);
            Assert.Equal(string.Empty, info.Arguments);
            Assert.Equal("-hide_banner", info.ArgumentList[0]);
            Assert.True(info.RedirectStandardOutput);
            Assert.True(info.RedirectStandardError);
        });
    }

    [Fact]
    public void A_complete_device_list_without_x11grab_gives_the_architecture_message()
    {
        var ffmpeg = WriteFake("Devices:\n D  video4linux2,v4l2 Video4Linux2 output device", GoodProtocols);

        Assert.Equal("ERROR: ffmpeg at " + ffmpeg + " lacks x11grab/unix support", LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));
    }

    [Fact]
    public void X11grab_in_a_description_is_not_a_device_name()
    {
        var ffmpeg = WriteFake("Devices:\n D  notx11grab      description mentions x11grab", GoodProtocols);

        Assert.Equal("ERROR: ffmpeg at " + ffmpeg + " lacks x11grab/unix support", LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));
    }

    [Theory]
    [InlineData("output-only")]
    [InlineData("prefix")]
    [InlineData("missing")]
    public void Unix_must_be_an_exact_protocol_under_Input(string kind)
    {
        var protocols = kind switch
        {
            "output-only" => "Supported file protocols:\nInput:\n  async\nOutput:\n  unix",
            "prefix" => "Supported file protocols:\nInput:\n  unix2\nOutput:",
            _ => "Supported file protocols:\nInput:\n  async\nOutput:",
        };
        var ffmpeg = WriteFake(GoodDevices, protocols);

        Assert.Equal("ERROR: ffmpeg at " + ffmpeg + " lacks x11grab/unix support", LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));
    }

    [Fact]
    public void A_failed_devices_query_is_not_evidence_that_support_is_missing()
    {
        var ffmpeg = WriteFake("devices boom", GoodProtocols, devicesExit: 7);

        var error = Assert.Throws<InvalidOperationException>(() => LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));

        Assert.Equal("ffmpeg -hide_banner -devices exited with code 7", error.Message);
    }

    [Fact]
    public void A_failed_protocols_query_is_not_evidence_that_support_is_missing()
    {
        var ffmpeg = WriteFake(GoodDevices, "protocols boom", protocolsExit: 8);

        var error = Assert.Throws<InvalidOperationException>(() => LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));

        Assert.Equal("ffmpeg -hide_banner -protocols exited with code 8", error.Message);
    }

    [Fact]
    public void The_capability_child_reaches_the_real_launcher_with_a_rooted_file_name()
    {
        var ffmpeg = WriteFake(GoodDevices, GoodProtocols);
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, ffmpeg);
        Assert.False(Path.IsPathRooted(relative));

        Assert.Throws<ArgumentException>(() => LinuxFfmpeg.CheckCapabilities(relative, LinuxChildProcessLauncher.Create()));
    }

    private string WriteFake(string devices, string protocols, int devicesExit = 0, int protocolsExit = 0)
    {
        var path = Path.Combine(_root.FullName, "ffmpeg-" + Guid.NewGuid().ToString("N"));
        var script = "#!/bin/sh\n" +
            "if [ \"$2\" = -devices ]; then\n" +
            "cat <<'DEVICES'\n" + devices + "\nDEVICES\nexit " + devicesExit + "\nfi\n" +
            "if [ \"$2\" = -protocols ]; then\n" +
            "cat <<'PROTOCOLS'\n" + protocols + "\nPROTOCOLS\nexit " + protocolsExit + "\nfi\n" +
            "exit 9\n";
        LinuxChildProcessLauncherTests.WriteExecutable(path, script);
        return path;
    }

    private sealed class RecordingLauncher : IChildProcessLauncher
    {
        public List<ProcessStartInfo> StartInfos { get; } = new();

        public void Start(Process process)
        {
            StartInfos.Add(process.StartInfo);
            process.Start();
        }
    }
}
