using System.Diagnostics;

namespace MyScreenRecorder.Linux;

internal static class OutputFolderOpener
{
    internal static void Open(string folder)
    {
        var start = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
        start.ArgumentList.Add(folder);
        Process.Start(start)?.Dispose();
    }
}
