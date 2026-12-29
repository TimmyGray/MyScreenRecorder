using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace MyScreenRecorder.Platform.Linux;

internal static class SegmentOwnership
{
    internal const string Marker = "MSR_SEGMENT_OWNER";

    internal static bool IsSegmentDestination(string root, string path)
    {
        if (!Path.IsPathFullyQualified(root) || !Path.IsPathFullyQualified(path)) return false;
        var prefix = Path.TrimEndingDirectorySeparator(root) + "/.parts/";
        if (!path.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var rest = path[prefix.Length..];
        var slash = rest.IndexOf('/');
        if (slash < 0 || rest.IndexOf('/', slash + 1) >= 0) return false;
        if (!DateTime.TryParseExact(rest[..slash], "yyyy-MM-dd_HH-mm-ss", CultureInfo.CurrentCulture,
                DateTimeStyles.None, out _)) return false;
        var name = rest[(slash + 1)..];
        if (!name.StartsWith("seg_", StringComparison.Ordinal) || !name.EndsWith(".mkv", StringComparison.Ordinal)) return false;
        var index = name[4..^4];
        return int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value >= 0 && index == value.ToString("D3", CultureInfo.InvariantCulture);
    }

    internal static void Mark(ProcessStartInfo start, string root, string ffmpeg)
    {
        start.Environment.Remove(Marker);
        if (start.RedirectStandardInput && start.FileName == ffmpeg && start.ArgumentList.Count > 0
            && (start.ArgumentList.Count < 2 || start.ArgumentList[^2] != "-i")
            && IsSegmentDestination(root, start.ArgumentList[^1]))
        {
            start.Environment[Marker] = "v1:" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        }
    }
}
