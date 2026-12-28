using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MyScreenRecorder.Platform.Linux;

public sealed record X11OverlayImage(Rectangle Bounds, byte[] Bgra);

[SupportedOSPlatform("linux")]
public sealed class X11OverlayWindows : IDisposable
{
    private IntPtr _display;
    private readonly List<nuint> _windows = new();
    private bool _destroyIssued;
    private readonly nuint _root;
    private readonly IntPtr _visual;
    private readonly int _depth;

    /// <summary>Opens a dedicated X11 connection and requires SHAPE input support. Throws without mapping a window on failure.</summary>
    public X11OverlayWindows(string displayName)
    {
        _display = XOpenDisplay(displayName);
        if (_display == IntPtr.Zero) throw new InvalidOperationException("Could not open X11 display.");
        try
        {
            if (XShapeQueryExtension(_display, out _, out _) == 0 || XShapeQueryVersion(_display, out int major, out int minor) == 0 || major < 1 || (major == 1 && minor < 1))
                throw new InvalidOperationException("X11 SHAPE input support is unavailable.");
            var screen = XDefaultScreen(_display);
            _root = XRootWindow(_display, screen);
            _visual = XDefaultVisual(_display, screen);
            _depth = XDefaultDepth(_display, screen);
        }
        catch { XCloseDisplay(_display); _display = IntPtr.Zero; throw; }
    }

    /// <summary>Replaces owned pieces with click-through windows; pixels are BGRA and bounds use physical root coordinates.</summary>
    public void Present(IReadOnlyList<X11OverlayImage> images)
    {
        ObjectDisposedException.ThrowIf(_display == IntPtr.Zero, this);
        Hide();
        foreach (var image in images) Create(image);
        XSync(_display, false);
    }

    /// <summary>Destroys every owned window and synchronizes with the X server; safe to repeat.</summary>
    public void Hide()
    {
        if (_display == IntPtr.Zero || _windows.Count == 0) return;
        if (!_destroyIssued)
        {
            foreach (var window in _windows) XDestroyWindow(_display, window);
            _destroyIssued = true;
            XSync(_display, false);
        }
        if (XQueryTree(_display, _root, out _, out _, out var children, out var count) == 0)
            throw new InvalidOperationException("Could not confirm X11 overlay removal.");
        try
        {
            for (int i = 0; i < count; i++)
                if (_windows.Contains((nuint)Marshal.ReadIntPtr(children, i * IntPtr.Size)))
                    throw new InvalidOperationException("X11 overlay remains visible.");
        }
        finally { if (children != IntPtr.Zero) XFree(children); }
        _windows.Clear();
        _destroyIssued = false;
    }

    private void Create(X11OverlayImage image)
    {
        var b = image.Bounds;
        if (b.Width <= 0 || b.Height <= 0 || image.Bgra.Length != checked(b.Width * b.Height * 4)) throw new ArgumentException("Invalid overlay image.");
        var attributes = new XSetWindowAttributes { override_redirect = 1 };
        nuint window = XCreateWindow(_display, _root, b.X, b.Y, (uint)b.Width, (uint)b.Height, 0, 0, 1, IntPtr.Zero, (nuint)(1 << 9), ref attributes);
        if (window == 0) throw new InvalidOperationException("Could not create X11 window.");
        _windows.Add(window);
        if (XGetWindowAttributes(_display, window, out _) == 0)
            throw new InvalidOperationException("Could not confirm X11 window creation.");
        XShapeCombineRectangles(_display, window, 2, 0, 0, IntPtr.Zero, 0, 0, 0);
        var shape = XShapeGetRectangles(_display, window, 2, out int rectangleCount, out _);
        if (shape != IntPtr.Zero) XFree(shape);
        if (rectangleCount != 0) throw new InvalidOperationException("X11 input region is not empty.");
        var hint = new XClassHint { res_name = "MyScreenRecorderOverlay", res_class = "MyScreenRecorderOverlay" };
        XSetClassHint(_display, window, ref hint);
        nuint pidAtom = XInternAtom(_display, "_NET_WM_PID", false);
        nuint cardinal = XInternAtom(_display, "CARDINAL", false);
        var pid = new nuint[] { (nuint)Environment.ProcessId };
        XChangeProperty(_display, window, pidAtom, cardinal, 32, 0, pid, 1);
        IntPtr ximage = XCreateImage(_display, _visual, (uint)_depth, 2, 0, IntPtr.Zero, (uint)b.Width, (uint)b.Height, 32, 0);
        if (ximage == IntPtr.Zero) throw new InvalidOperationException("Could not create X11 image.");
        nuint pixmap = 0;
        IntPtr gc = IntPtr.Zero;
        try
        {
            var info = Marshal.PtrToStructure<XImageHeader>(ximage);
            if (_depth != 24 || info.depth != 24 || (info.byte_order != 0 && info.byte_order != 1) ||
                info.bits_per_pixel != 32 || info.red_mask != 0xff0000 || info.green_mask != 0xff00 ||
                info.blue_mask != 0xff || info.bytes_per_line < b.Width * 4)
                throw new InvalidOperationException("Unsupported X11 image layout.");
            info.data = malloc((nuint)checked(info.bytes_per_line * b.Height));
            if (info.data == IntPtr.Zero) throw new OutOfMemoryException();
            Marshal.StructureToPtr(info, ximage, false);
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    int i = (y * b.Width + x) * 4;
                    XPutPixel(ximage, x, y, RgbPixel(image.Bgra, i));
                }
            pixmap = XCreatePixmap(_display, window, (uint)b.Width, (uint)b.Height, (uint)_depth);
            if (pixmap == 0) throw new InvalidOperationException("Could not create X11 pixmap.");
            gc = XCreateGC(_display, pixmap, 0, IntPtr.Zero);
            if (gc == IntPtr.Zero) throw new InvalidOperationException("Could not create X11 graphics context.");
            XPutImage(_display, pixmap, gc, ximage, 0, 0, 0, 0, (uint)b.Width, (uint)b.Height);
            // XCreatePixmap returns a local XID even when the server rejects the request.
            VerifyPixmap(pixmap, image);
            XSetWindowBackgroundPixmap(_display, window, pixmap);
            XMapRaised(_display, window);
            if (XGetWindowAttributes(_display, window, out var mapped) == 0 || mapped.map_state != 2)
                throw new InvalidOperationException("Could not confirm X11 overlay mapping.");
        }
        finally
        {
            if (gc != IntPtr.Zero) XFreeGC(_display, gc);
            if (pixmap != 0) XFreePixmap(_display, pixmap);
            XDestroyImage(ximage);
        }
    }

    private void VerifyPixmap(nuint pixmap, X11OverlayImage image)
    {
        var bounds = image.Bounds;
        var actual = XGetImage(_display, pixmap, 0, 0, (uint)bounds.Width, (uint)bounds.Height, nuint.MaxValue, 2);
        if (actual == IntPtr.Zero) throw new InvalidOperationException("Could not read X11 overlay pixmap.");
        try
        {
            for (int y = 0; y < bounds.Height; y++)
                for (int x = 0; x < bounds.Width; x++)
                {
                    int i = (y * bounds.Width + x) * 4;
                    if (XGetPixel(actual, x, y) != RgbPixel(image.Bgra, i))
                        throw new InvalidOperationException("X11 overlay pixmap did not retain its pixels.");
                }
        }
        finally { XDestroyImage(actual); }
    }

    private static nuint RgbPixel(byte[] bgra, int index) =>
        (nuint)((bgra[index + 2] << 16) | (bgra[index + 1] << 8) | bgra[index]);

    public void Dispose()
    {
        if (_display == IntPtr.Zero) return;
        try { Hide(); }
        finally { XCloseDisplay(_display); _display = IntPtr.Zero; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XSetWindowAttributes
    {
        public nuint background_pixmap, background_pixel, border_pixmap, border_pixel;
        public int bit_gravity, win_gravity, backing_store;
        public nuint backing_planes, backing_pixel;
        public int save_under;
        public nint event_mask, do_not_propagate_mask;
        public int override_redirect;
        public nuint colormap, cursor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XWindowAttributes
    {
        public int x, y, width, height, border_width, depth;
        public IntPtr visual;
        public nuint root;
        public int @class, bit_gravity, win_gravity, backing_store;
        public nuint backing_planes, backing_pixel;
        public int save_under;
        public nuint colormap;
        public int map_installed, map_state;
        public nint all_event_masks, your_event_mask, do_not_propagate_mask;
        public int override_redirect;
        public IntPtr screen;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XImageHeader
    {
        public int width, height, xoffset, format;
        public IntPtr data;
        public int byte_order, bitmap_unit, bitmap_bit_order, bitmap_pad, depth, bytes_per_line, bits_per_pixel;
        public nuint red_mask, green_mask, blue_mask;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] private struct XClassHint { public string res_name, res_class; }
    [DllImport("libc")] private static extern IntPtr malloc(nuint size);
    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(string name);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr d);
    [DllImport("libX11.so.6")] private static extern int XDefaultScreen(IntPtr d);
    [DllImport("libX11.so.6")] private static extern nuint XRootWindow(IntPtr d, int s);
    [DllImport("libX11.so.6")] private static extern IntPtr XDefaultVisual(IntPtr d, int s);
    [DllImport("libX11.so.6")] private static extern int XDefaultDepth(IntPtr d, int s);
    [DllImport("libX11.so.6")] private static extern nuint XCreateWindow(IntPtr d, nuint parent, int x, int y, uint w, uint h, uint border, int depth, uint @class, IntPtr visual, nuint mask, ref XSetWindowAttributes attributes);
    [DllImport("libX11.so.6")] private static extern int XQueryTree(IntPtr d, nuint w, out nuint root, out nuint parent, out IntPtr children, out uint count);
    [DllImport("libX11.so.6")] private static extern int XFree(IntPtr data);
    [DllImport("libX11.so.6")] private static extern int XGetWindowAttributes(IntPtr d, nuint w, out XWindowAttributes attributes);
    [DllImport("libX11.so.6")] private static extern int XDestroyWindow(IntPtr d, nuint w);
    [DllImport("libX11.so.6")] private static extern int XMapRaised(IntPtr d, nuint w);
    [DllImport("libX11.so.6")] private static extern int XSync(IntPtr d, [MarshalAs(UnmanagedType.Bool)] bool discard);
    [DllImport("libX11.so.6")] private static extern int XSetClassHint(IntPtr d, nuint w, ref XClassHint hint);
    [DllImport("libX11.so.6")] private static extern nuint XInternAtom(IntPtr d, string name, [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);
    [DllImport("libX11.so.6")] private static extern int XChangeProperty(IntPtr d, nuint w, nuint property, nuint type, int format, int mode, nuint[] data, int count);
    [DllImport("libX11.so.6")] private static extern IntPtr XCreateImage(IntPtr d, IntPtr visual, uint depth, int format, int offset, IntPtr data, uint width, uint height, int pad, int stride);
    [DllImport("libX11.so.6")] private static extern int XDestroyImage(IntPtr image);
    [DllImport("libX11.so.6")] private static extern IntPtr XGetImage(IntPtr d, nuint drawable, int x, int y, uint width, uint height, nuint planeMask, int format);
    [DllImport("libX11.so.6")] private static extern nuint XGetPixel(IntPtr image, int x, int y);
    [DllImport("libX11.so.6")] private static extern int XPutPixel(IntPtr image, int x, int y, nuint pixel);
    [DllImport("libX11.so.6")] private static extern nuint XCreatePixmap(IntPtr d, nuint drawable, uint width, uint height, uint depth);
    [DllImport("libX11.so.6")] private static extern int XFreePixmap(IntPtr d, nuint pixmap);
    [DllImport("libX11.so.6")] private static extern IntPtr XCreateGC(IntPtr d, nuint drawable, nuint mask, IntPtr values);
    [DllImport("libX11.so.6")] private static extern int XFreeGC(IntPtr d, IntPtr gc);
    [DllImport("libX11.so.6")] private static extern int XPutImage(IntPtr d, nuint drawable, IntPtr gc, IntPtr image, int sx, int sy, int dx, int dy, uint width, uint height);
    [DllImport("libX11.so.6")] private static extern int XSetWindowBackgroundPixmap(IntPtr d, nuint w, nuint pixmap);
    [DllImport("libXext.so.6")] private static extern int XShapeQueryExtension(IntPtr d, out int ev, out int error);
    [DllImport("libXext.so.6")] private static extern int XShapeQueryVersion(IntPtr d, out int major, out int minor);
    [DllImport("libXext.so.6")] private static extern IntPtr XShapeGetRectangles(IntPtr d, nuint w, int kind, out int count, out int ordering);
    [DllImport("libXext.so.6")] private static extern void XShapeCombineRectangles(IntPtr d, nuint w, int kind, int x, int y, IntPtr rectangles, int count, int op, int ordering);
}
