using System;
using System.Drawing;
using System.Linq;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PreviewSpecTests
{
    [Fact]
    public void Monitor_two_uses_the_exact_architecture_arguments_and_bgra_frame_size()
    {
        var spec = PreviewSpec.Create(new Rectangle(1920, 0, 2560, 1440), ":0");

        Assert.Equal(473, spec.Width);
        Assert.Equal(266, spec.Height);
        Assert.Equal(503272, spec.FrameBytes);
        Assert.Equal(new[]
        {
            "-f", "x11grab",
            "-framerate", "4",
            "-draw_mouse", "1",
            "-video_size", "2560x1440",
            "-i", ":0+1920,0",
            "-vf", "scale=473:266:flags=fast_bilinear",
            "-f", "rawvideo",
            "-pix_fmt", "bgra",
            "pipe:1",
        }, spec.Arguments);
    }

    [Fact]
    public void All_monitors_fit_width_without_upscaling_or_changing_the_aspect_ratio()
    {
        var spec = PreviewSpec.Create(new Rectangle(0, 0, 6400, 1440), ":0");

        Assert.Equal(new Size(476, 107), new Size(spec.Width, spec.Height));
        Assert.Equal("scale=476:107:flags=fast_bilinear", spec.Arguments[11]);
        Assert.Equal(203728, spec.FrameBytes);
    }

    [Fact]
    public void Small_and_odd_sources_are_never_upscaled()
    {
        Assert.Equal(new Size(3, 5), PreviewSpec.Thumbnail(new Rectangle(0, 0, 3, 5)));
        Assert.Equal(new Size(476, 266), PreviewSpec.Thumbnail(new Rectangle(0, 0, 476, 266)));
    }

    [Fact]
    public void Thumbnail_rounding_is_midpoint_to_even_like_the_WPF_owner()
    {
        Assert.Equal(new Size(476, 100), PreviewSpec.Thumbnail(new Rectangle(0, 0, 952, 201)));
    }

    [Fact]
    public void Negative_offsets_and_dimensions_are_formatted_invariantly()
    {
        var spec = PreviewSpec.Create(new Rectangle(-1921, 117, 1920, 1080), ":0");

        Assert.Equal("1920x1080", spec.Arguments[7]);
        Assert.Equal(":0+-1921,117", spec.Arguments[9]);
        Assert.Equal("scale=473:266:flags=fast_bilinear", spec.Arguments[11]);
    }

    [Fact]
    public void Non_positive_capture_dimensions_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PreviewSpec.Create(new Rectangle(0, 0, 0, 1080), ":0"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PreviewSpec.Create(new Rectangle(0, 0, -2, 1080), ":0"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PreviewSpec.Create(new Rectangle(0, 0, 1920, 0), ":0"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PreviewSpec.Create(new Rectangle(0, 0, 1920, -2), ":0"));
    }

    [Fact]
    public void Empty_display_is_rejected_like_X11Grab()
    {
        Assert.Throws<ArgumentException>(() => PreviewSpec.Create(new Rectangle(0, 0, 1920, 1080), string.Empty));
        Assert.Throws<ArgumentException>(() => PreviewSpec.Create(new Rectangle(0, 0, 1920, 1080), null!));
    }

    [Fact]
    public void Arguments_are_an_independent_snapshot()
    {
        var spec = PreviewSpec.Create(new Rectangle(0, 0, 1920, 1080), ":0");

        Assert.Equal(17, spec.Arguments.Count);
        Assert.NotSame(spec.Arguments, PreviewSpec.Create(new Rectangle(0, 0, 1920, 1080), ":0").Arguments);
        Assert.Equal("pipe:1", spec.Arguments.Last());
        Assert.Equal(spec.FrameBytes, spec.Width * spec.Height * 4);
    }
}
