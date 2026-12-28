using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Linux;

internal sealed class LinuxOverlayRenderer : IOverlayWindows
{
    private readonly X11OverlayWindows _native;
    internal LinuxOverlayRenderer(string display) => _native = new X11OverlayWindows(display);
    public void Present(IReadOnlyList<OverlayPiece> pieces)
    {
        var images = new List<X11OverlayImage>();
        foreach (var piece in pieces)
        {
            var bytes = piece.Number == 0 ? Solid(piece) : Badge(piece.Number);
            images.Add(new X11OverlayImage(piece.Bounds, bytes));
        }
        _native.Present(images);
    }
    public void Hide() => _native.Hide();
    public void Dispose() => _native.Dispose();

    private static byte[] Solid(OverlayPiece piece)
    {
        var bytes = new byte[checked(piece.Bounds.Width * piece.Bounds.Height * 4)];
        for (int i = 0; i < bytes.Length; i += 4)
        {
            bytes[i] = (byte)piece.Color;
            bytes[i + 1] = (byte)(piece.Color >> 8);
            bytes[i + 2] = (byte)(piece.Color >> 16);
            bytes[i + 3] = 255;
        }
        return bytes;
    }

    private static byte[] Badge(int number)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(88, 88), new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            var resources = Application.Current!.Resources;
            context.FillRectangle((IBrush)resources["GreenBrush"]!, new Rect(0, 0, 88, 88));
            context.FillRectangle((IBrush)resources["BgBrush"]!, new Rect(4, 4, 80, 80));
            var typeface = new Typeface((FontFamily)resources["PixelFont"]!);
            double size = 40;
            FormattedText text;
            do
            {
                text = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, (IBrush)resources["FgBrush"]!);
                size -= 1;
            } while ((text.Width > 76 || text.Height > 76) && size > 1);
            context.DrawText(text, new Point((88 - text.Width) / 2, (88 - text.Height) / 2));
        }
        using var writable = new WriteableBitmap(new PixelSize(88, 88), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var locked = writable.Lock();
        bitmap.CopyPixels(locked);
        var bytes = new byte[88 * 88 * 4];
        for (int y = 0; y < 88; y++) Marshal.Copy(IntPtr.Add(locked.Address, y * locked.RowBytes), bytes, y * 88 * 4, 88 * 4);
        return bytes;
    }
}
