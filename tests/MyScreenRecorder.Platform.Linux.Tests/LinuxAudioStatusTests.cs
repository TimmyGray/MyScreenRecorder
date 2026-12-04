using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxAudioStatusTests
{
    [Fact]
    public void Catalog_error_is_verbatim_and_wins_over_capture_error()
    {
        Assert.Equal(
            "ERROR: pactl not found (install pulseaudio-utils)",
            LinuxAudioStatus.Text("ERROR: pactl not found (install pulseaudio-utils)", "Unknown PulseAudio device id: mic"));
    }

    [Fact]
    public void Per_open_capture_error_is_reported_with_the_error_prefix()
    {
        Assert.Equal("ERROR: Unknown PulseAudio device id: mic", LinuxAudioStatus.Text(null, "Unknown PulseAudio device id: mic"));
    }

    [Fact]
    public void No_catalog_or_capture_error_has_no_audio_status()
    {
        Assert.Null(LinuxAudioStatus.Text(null, null));
    }
}
