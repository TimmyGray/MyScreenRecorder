using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
internal enum InspectionKind { Nonmatch, Capture, Pending, Incomplete }

[SupportedOSPlatform("linux")]
internal sealed class OrphanProcessInspection : IDisposable
{
    private readonly int _maximumRecord;
    private readonly SafeFileHandle _proc;
    private readonly string _outputRoot;
    private readonly string _ffmpeg;
    private readonly string? _setpriv;
    private readonly LinuxProcessProbe.Stat _ffmpegIdentity;
    private readonly LinuxProcessProbe.Stat _shellIdentity;
    private readonly LinuxProcessProbe.Stat _setprivIdentity;
    private readonly LinuxProcessProbe.Stat _pidNamespace;
    private readonly LinuxProcessProbe.Stat _networkNamespace;
    private readonly long _uid;

    internal IEnumerable<string> ProcessEntries => Directory.EnumerateDirectories("/proc/self/fd/" + _proc.DangerousGetHandle().ToInt32());

    private OrphanProcessInspection(SafeFileHandle proc, string outputRoot, string ffmpeg, string? setpriv, int maximumRecord,
        LinuxProcessProbe.Stat ffmpegIdentity, LinuxProcessProbe.Stat shellIdentity, LinuxProcessProbe.Stat setprivIdentity,
        LinuxProcessProbe.Stat pidNamespace, LinuxProcessProbe.Stat networkNamespace, long uid)
    {
        _proc = proc; _outputRoot = outputRoot; _ffmpeg = ffmpeg; _setpriv = setpriv; _maximumRecord = maximumRecord;
        _ffmpegIdentity = ffmpegIdentity; _shellIdentity = shellIdentity; _setprivIdentity = setprivIdentity;
        _pidNamespace = pidNamespace; _networkNamespace = networkNamespace; _uid = uid;
    }

    internal static OrphanProcessInspection? Create(string outputRoot, string ffmpeg, string? setpriv)
    {
        var proc = LinuxProcessProbe.OpenDirectory("/proc");
        if (proc is null) return null;
        try
        {
            if (!LinuxProcessProbe.IsProcfs(proc)) return null;
            var inspection = FromProc(proc, outputRoot, ffmpeg, setpriv);
            if (inspection is not null) proc = null;
            return inspection;
        }
        finally { proc?.Dispose(); }
    }

    internal static OrphanProcessInspection? FromProc(SafeFileHandle proc, string outputRoot, string ffmpeg, string? setpriv)
    {
        var maximumRecord = LinuxProcessProbe.ArgumentLimit();
        using var self = LinuxProcessProbe.OpenDirectory(proc, "self", out _);
        if (maximumRecord == 0 || self is null) return null;
        var status = LinuxProcessProbe.Read(self, "status", maximumRecord);
        var stat = LinuxProcessProbe.Read(self, "stat", maximumRecord);
        var mountInfo = LinuxProcessProbe.Read(self, "mountinfo", maximumRecord);
        var statText = stat is null ? "" : System.Text.Encoding.ASCII.GetString(stat);
        var uid = status is null ? -1 : ProcessEvidence.EffectiveUid(status);
        if (uid < 0 || mountInfo is null || !ProcessEvidence.HasVisibleProcMount(mountInfo)
            || !statText.StartsWith(Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + " ", StringComparison.Ordinal)
            || !LinuxProcessProbe.IdentityAt(self, "ns/pid", out var pidNs)
            || !LinuxProcessProbe.IdentityAt(self, "ns/net", out var netNs)
            || !LinuxProcessProbe.IdentityPath(ffmpeg, out var ffmpegIdentity))
        {
            return null;
        }
        var shellIdentity = default(LinuxProcessProbe.Stat);
        var setprivIdentity = default(LinuxProcessProbe.Stat);
        if (setpriv is not null && (!LinuxProcessProbe.IdentityPath(LinuxChildProcessLauncher.ShellPath, out shellIdentity) || !LinuxProcessProbe.IdentityPath(setpriv, out setprivIdentity))) setpriv = null;
        return new OrphanProcessInspection(proc, outputRoot, ffmpeg, setpriv, maximumRecord, ffmpegIdentity, shellIdentity, setprivIdentity, pidNs, netNs, uid);
    }

    internal InspectionKind Inspect(int pid, out SafeFileHandle? process, out int owner, out byte[]? command)
    {
        process = LinuxProcessProbe.OpenDirectory(_proc, pid.ToString(CultureInfo.InvariantCulture), out var error);
        owner = 0;
        command = null;
        if (process is null)
        {
            // Disappearing entries and inaccessible unrelated users are normal during a system-wide scan.
            return error is 2 or 3 or 13 or 1 ? InspectionKind.Nonmatch : InspectionKind.Incomplete;
        }
        var kind = InspectOpen(process, out owner, out command);
        if (kind != InspectionKind.Nonmatch && HasExited(process)) kind = InspectionKind.Nonmatch;
        if (kind != InspectionKind.Capture && kind != InspectionKind.Pending) { process.Dispose(); process = null; }
        return kind;
    }

    private InspectionKind InspectOpen(SafeFileHandle process, out int owner, out byte[]? command)
    {
        owner = 0;
        command = null;
        var argv = LinuxProcessProbe.Read(process, "cmdline", _maximumRecord, out var readError);
        if (argv is null)
        {
            if (readError is 23 or 24) return InspectionKind.Incomplete;
            return LinuxProcessProbe.IdentityAt(process, "exe", out var image) && LinuxProcessProbe.Same(image, _ffmpegIdentity)
                ? InspectionKind.Incomplete : InspectionKind.Nonmatch;
        }
        if (!ProcessEvidence.HasSegmentDestination(argv, _outputRoot)) return InspectionKind.Nonmatch;
        if (!LinuxProcessProbe.IdentityPath(_ffmpeg, out var currentFfmpeg) || !LinuxProcessProbe.Same(currentFfmpeg, _ffmpegIdentity)) return InspectionKind.Incomplete;
        if (!LinuxProcessProbe.IdentityAt(process, "exe", out var executable)) return InspectionKind.Incomplete;
        var capture = LinuxProcessProbe.Same(executable, _ffmpegIdentity);
        var wrapper = _setpriv is not null && ((LinuxProcessProbe.Same(executable, _shellIdentity) && ProcessEvidence.StartsWithArgument(argv, LinuxChildProcessLauncher.ShellPath))
            || (LinuxProcessProbe.Same(executable, _setprivIdentity) && ProcessEvidence.StartsWithArgument(argv, _setpriv)))
            && ProcessEvidence.IsPendingWrapper(argv, LinuxChildProcessLauncher.ShellPath, _setpriv, _ffmpeg, _outputRoot);
        if (!capture && !wrapper) return InspectionKind.Nonmatch;
        var status = LinuxProcessProbe.Read(process, "status", _maximumRecord);
        if (status is null || !LinuxProcessProbe.IdentityAt(process, "ns/pid", out var pidNs) || !LinuxProcessProbe.IdentityAt(process, "ns/net", out var netNs)) return InspectionKind.Incomplete;
        var uid = ProcessEvidence.EffectiveUid(status);
        if (uid < 0) return InspectionKind.Incomplete;
        if (uid != _uid || !LinuxProcessProbe.Same(pidNs, _pidNamespace) || !LinuxProcessProbe.Same(netNs, _networkNamespace)) return InspectionKind.Nonmatch;
        var environment = LinuxProcessProbe.Read(process, "environ", _maximumRecord);
        if (environment is null || (environment.Length != 0 && environment[^1] != 0)) return InspectionKind.Incomplete;
        owner = ProcessEvidence.OwnerPid(environment);
        if (owner == 0) return InspectionKind.Nonmatch;
        using var ownerProcess = LinuxProcessProbe.OpenDirectory(_proc, owner.ToString(CultureInfo.InvariantCulture), out var error);
        if (ownerProcess is not null) return InspectionKind.Nonmatch;
        if (error != 2) return InspectionKind.Incomplete;
        command = argv;
        return wrapper ? InspectionKind.Pending : InspectionKind.Capture;
    }

    internal bool StillCapture(SafeFileHandle process, int expectedOwner, byte[] expectedCommand)
    {
        return InspectOpen(process, out var owner, out var command) == InspectionKind.Capture && owner == expectedOwner
            && command is not null && command.SequenceEqual(expectedCommand);
    }

    internal bool HasExited(SafeFileHandle process)
    {
        var bytes = LinuxProcessProbe.Read(process, "stat", _maximumRecord, out var error);
        if (bytes is null) return error == 2 || error == 3;
        var text = System.Text.Encoding.ASCII.GetString(bytes);
        var end = text.LastIndexOf(')');
        return end >= 0 && end + 2 < text.Length && (text[end + 2] == 'Z' || text[end + 2] == 'X');
    }

    public void Dispose() => _proc.Dispose();
}
