using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace MyScreenRecorder.Linux;

internal sealed class PreviewSpec
{
    private const int MaxThumbWidth = 476;
    private const int MaxThumbHeight = 266;

    private PreviewSpec(Rectangle bounds, string display)
    {
        if (string.IsNullOrEmpty(display)) throw new ArgumentException("The X11 display must not be empty.", nameof(display));
        var thumbnail = Thumbnail(bounds);
        Width = thumbnail.Width;
        Height = thumbnail.Height;
        Arguments = new[]
        {
            "-f", "x11grab",
            "-framerate", "4",
            "-draw_mouse", "1",
            "-video_size", bounds.Width.ToString(CultureInfo.InvariantCulture) + "x" + bounds.Height.ToString(CultureInfo.InvariantCulture),
            "-i", display + "+" + bounds.X.ToString(CultureInfo.InvariantCulture) + "," + bounds.Y.ToString(CultureInfo.InvariantCulture),
            "-vf", "scale=" + Width.ToString(CultureInfo.InvariantCulture) + ":" + Height.ToString(CultureInfo.InvariantCulture) + ":flags=fast_bilinear",
            "-f", "rawvideo",
            "-pix_fmt", "bgra",
            "pipe:1",
        };
    }

    internal int Width { get; }

    internal int Height { get; }

    internal int FrameBytes => Width * Height * 4;

    internal IReadOnlyList<string> Arguments { get; }

    internal static PreviewSpec Create(Rectangle bounds, string display) => new(bounds, display);

    internal static Size Thumbnail(Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "Preview bounds must have positive dimensions.");
        }

        double scale = Math.Min(1.0, Math.Min((double)MaxThumbWidth / bounds.Width, (double)MaxThumbHeight / bounds.Height));
        int width = Math.Max(1, (int)Math.Round(bounds.Width * scale));
        int height = Math.Max(1, (int)Math.Round(bounds.Height * scale));
        return new Size(width, height);
    }
}
