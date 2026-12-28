using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
public static class X11Pointer
{
    /// <summary>Queries the root pointer using a dedicated display connection; throws when X11 cannot provide coordinates.</summary>
    public static Point Query(string displayName)
    {
        var display = XOpenDisplay(displayName);
        if (display == IntPtr.Zero) throw new InvalidOperationException("Could not open X11 display for pointer query.");
        try
        {
            if (XQueryPointer(display, XDefaultRootWindow(display), out _, out _, out var x, out var y, out _, out _, out _) == 0)
                throw new InvalidOperationException("Could not query X11 pointer position.");
            return new Point(x, y);
        }
        finally { XCloseDisplay(display); }
    }

    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(string displayName);
    [DllImport("libX11.so.6")] private static extern nuint XDefaultRootWindow(IntPtr display);
    [DllImport("libX11.so.6")] private static extern int XQueryPointer(IntPtr display, nuint window, out nuint root, out nuint child, out int rootX, out int rootY, out int winX, out int winY, out uint mask);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr display);
}
