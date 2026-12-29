using System;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
internal static class ProcessEvidence
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static bool HasVisibleProcMount(byte[] mountInfo)
    {
        if (mountInfo.Length == 0 || mountInfo[^1] != (byte)'\n') return false;
        var found = false;
        foreach (var line in Encoding.ASCII.GetString(mountInfo).Split('\n'))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 10 || fields[4] != "/proc") continue;
            var separator = Array.IndexOf(fields, "-");
            if (separator < 6 || separator + 3 >= fields.Length || fields[separator + 1] != "proc" || fields[3] != "/") return false;
            var options = fields[5] + "," + fields[separator + 3];
            foreach (var option in options.Split(','))
                if (option.StartsWith("hidepid=", StringComparison.Ordinal) && option != "hidepid=0" && option != "hidepid=off") return false;
            found = true;
        }
        return found;
    }

    internal static long EffectiveUid(byte[] status)
    {
        if (status.Length == 0 || status[^1] != (byte)'\n') return -1;
        var text = Encoding.ASCII.GetString(status);
        long result = -1;
        foreach (var line in text.Split('\n'))
        {
            if (!line.StartsWith("Uid:", StringComparison.Ordinal)) continue;
            if (result != -1) return -1;
            var fields = line[4..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 4) return -1;
            foreach (var field in fields)
                if (!uint.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return -1;
            result = uint.Parse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture);
        }
        return result;
    }

    internal static bool HasSegmentDestination(byte[] argv, string root)
    {
        if (argv.Length == 0 || argv[^1] != 0) return false;
        try
        {
            var fields = StrictUtf8.GetString(argv).Split('\0');
            return fields.Length >= 3 && fields[^2].Length != 0 && fields[^3] != "-i" && SegmentOwnership.IsSegmentDestination(root, fields[^2]);
        }
        catch (DecoderFallbackException) { return false; }
    }

    internal static bool IsPendingWrapper(byte[] argv, string shell, string setpriv, string ffmpeg, string root)
    {
        if (!HasSegmentDestination(argv, root)) return false;
        try
        {
            var args = StrictUtf8.GetString(argv).Split('\0');
            bool Prefix(params string[] prefix)
            {
                if (args.Length < prefix.Length + 2) return false;
                for (var i = 0; i < prefix.Length; i++)
                    if (!string.Equals(args[i], prefix[i], StringComparison.Ordinal)) return false;
                return true;
            }
            return Prefix(shell, "-c", LinuxChildProcessLauncher.ShimScript, "sh", setpriv, ffmpeg)
                || Prefix(setpriv, "--pdeathsig", "KILL", "--", shell, "-c", LinuxChildProcessLauncher.ShimScript, "sh", setpriv, ffmpeg)
                || Prefix(setpriv, "--pdeathsig", "TERM", "--", ffmpeg);
        }
        catch (DecoderFallbackException) { return false; }
    }

    internal static bool StartsWithArgument(byte[] argv, string argument)
    {
        var prefix = Encoding.UTF8.GetBytes(argument);
        return argv.Length > prefix.Length && argv.AsSpan(0, prefix.Length).SequenceEqual(prefix) && argv[prefix.Length] == 0;
    }

    internal static bool SameDestination(byte[] first, byte[] second)
    {
        if (first.Length < 2 || second.Length < 2 || first[^1] != 0 || second[^1] != 0) return false;
        var firstStart = Array.LastIndexOf(first, (byte)0, first.Length - 2) + 1;
        var secondStart = Array.LastIndexOf(second, (byte)0, second.Length - 2) + 1;
        return first.AsSpan(firstStart).SequenceEqual(second.AsSpan(secondStart));
    }

    internal static int OwnerPid(byte[] environment)
    {
        if (environment.Length == 0 || environment[^1] != 0) return 0;
        var prefix = Encoding.ASCII.GetBytes(SegmentOwnership.Marker + "=");
        var found = false;
        var owner = 0;
        var start = 0;
        for (var i = 0; i < environment.Length; i++)
        {
            if (environment[i] != 0) continue;
            var field = environment.AsSpan(start, i - start);
            start = i + 1;
            if (!field.StartsWith(prefix)) continue;
            if (found) return 0;
            found = true;
            var value = field[prefix.Length..];
            if (value.Length < 4 || value[0] != (byte)'v' || value[1] != (byte)'1' || value[2] != (byte)':') return 0;
            value = value[3..];
            if (value.Length == 0 || value[0] < (byte)'1' || value[0] > (byte)'9') return 0;
            foreach (var b in value)
            {
                if (b < (byte)'0' || b > (byte)'9' || owner > (int.MaxValue - (b - '0')) / 10) return 0;
                owner = owner * 10 + b - '0';
            }
        }
        return owner;
    }
}
