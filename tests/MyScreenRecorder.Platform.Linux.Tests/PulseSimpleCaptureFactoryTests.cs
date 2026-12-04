using System;
using System.Collections.Generic;
using MyScreenRecorder.Audio;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PulseSimpleCaptureFactoryTests
{
    [Fact]
    public void Unknown_id_throws_the_exact_error_without_touching_libpulse()
    {
        var native = new FakePulseSimpleNative();
        var factory = new PulseSimpleCaptureFactory(new FakeCatalog(), native);

        var error = Assert.Throws<InvalidOperationException>(() => factory.Open("missing", false));

        Assert.Equal("Unknown PulseAudio device id: missing", error.Message);
        Assert.Equal(0, native.NewCalls);
    }

    [Theory]
    [InlineData("mic", false)]
    [InlineData("mic", true)]
    [InlineData("sink.monitor", false)]
    [InlineData("sink.monitor", true)]
    public void Loopback_is_ignored_and_both_catalog_id_kinds_open_without_starting(string id, bool loopback)
    {
        var native = new FakePulseSimpleNative();
        var catalog = new FakeCatalog();
        catalog.InputList.Add(new AudioDeviceInfo("mic", "Microphone"));
        catalog.OutputList.Add(new AudioDeviceInfo("sink.monitor", "Speaker"));
        var factory = new PulseSimpleCaptureFactory(catalog, native);

        using var capture = factory.Open(id, loopback);

        Assert.IsType<PulseSimpleCapture>(capture);
        Assert.Equal(0, native.NewCalls);
    }

    [Fact]
    public void Membership_is_checked_again_on_every_open()
    {
        var catalog = new FakeCatalog();
        catalog.InputList.Add(new AudioDeviceInfo("mic", "Microphone"));
        var factory = new PulseSimpleCaptureFactory(catalog, new FakePulseSimpleNative());
        using (var capture = factory.Open("mic", false))
        {
        }

        catalog.InputList.Clear();
        var error = Assert.Throws<InvalidOperationException>(() => factory.Open("mic", false));

        Assert.Equal("Unknown PulseAudio device id: mic", error.Message);
    }

    private sealed class FakeCatalog : IAudioDeviceCatalog
    {
        public List<AudioDeviceInfo> InputList { get; } = new();
        public List<AudioDeviceInfo> OutputList { get; } = new();
        public IReadOnlyList<AudioDeviceInfo> Inputs() => InputList;
        public IReadOnlyList<AudioDeviceInfo> Outputs() => OutputList;
        public string? DefaultInputId() => null;
        public string? DefaultOutputId() => null;
    }
}
