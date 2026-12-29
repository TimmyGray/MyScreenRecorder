using System;
using System.Diagnostics;
using System.Globalization;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class SegmentOwnershipTests
{
    [Theory]
    [InlineData("/tmp/Видеo/.parts/2026-12-29_01-02-03/seg_000.mkv", true)]
    [InlineData("/tmp/Видеo/.parts/2026-12-29_01-02-03/seg_999.mkv", true)]
    [InlineData("/tmp/Видеo/.parts/2026-12-29_01-02-03/seg_1000.mkv", true)]
    [InlineData("/tmp/Видеo-sibling/.parts/2026-12-29_01-02-03/seg_000.mkv", false)]
    [InlineData("/tmp/Видеo/.parts/2026-02-30_01-02-03/seg_000.mkv", false)]
    [InlineData("/tmp/Видеo/.parts/2026-12-29_01-02-03/seg_0000.mkv", false)]
    [InlineData("/tmp/Видеo/.parts/2026-12-29_01-02-03/seg_000.mkv/extra", false)]
    public void SegmentPathRequiresExactProducerShape(string path, bool expected)
    {
        Assert.Equal(expected, SegmentOwnership.IsSegmentDestination("/tmp/Видеo", path));
    }

    [Fact]
    public void Segment_dates_follow_the_calendar_used_by_RecordingSession()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
            var date = new PersianCalendar().ToDateTime(1405, 4, 31, 12, 0, 0, 0);
            var stamp = date.ToString("yyyy-MM-dd_HH-mm-ss");
            Assert.True(SegmentOwnership.IsSegmentDestination("/tmp/Видео 1", $"/tmp/Видео 1/.parts/{stamp}/seg_000.mkv"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Theory]
    [InlineData(true, "/tmp/ffmpeg", "-i")]
    [InlineData(true, "/tmp/other", "-y")]
    [InlineData(false, "/tmp/ffmpeg", "-y")]
    public void Other_launches_do_not_inherit_the_marker(bool redirect, string binary, string option)
    {
        var start = new ProcessStartInfo(binary) { RedirectStandardInput = redirect };
        start.Environment[SegmentOwnership.Marker] = "inherited";
        start.ArgumentList.Add(option);
        start.ArgumentList.Add("/tmp/output/.parts/2026-12-29_01-02-03/seg_000.mkv");
        SegmentOwnership.Mark(start, "/tmp/output", "/tmp/ffmpeg");
        Assert.False(start.Environment.ContainsKey(SegmentOwnership.Marker));
    }

    [Fact]
    public void MarkerIsSetOnlyForSegmentAndClearedForOtherLaunches()
    {
        var start = new ProcessStartInfo("/tmp/ffmpeg") { RedirectStandardInput = true };
        start.Environment[SegmentOwnership.Marker] = "inherited";
        start.ArgumentList.Add("/tmp/output/.parts/2026-12-29_01-02-03/seg_000.mkv");
        SegmentOwnership.Mark(start, "/tmp/output", "/tmp/ffmpeg");
        Assert.True(start.Environment.TryGetValue(SegmentOwnership.Marker, out var owner));
        Assert.Equal($"v1:{Environment.ProcessId}", owner);
        start.ArgumentList.Add("different-output");
        SegmentOwnership.Mark(start, "/tmp/output", "/tmp/ffmpeg");
        Assert.False(start.Environment.ContainsKey(SegmentOwnership.Marker));
    }
}
