using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MyScreenRecorder.Platform.Linux;

public enum OrphanSweepResult { Clear, Incomplete, Blocked }

[SupportedOSPlatform("linux")]
internal sealed class OrphanFfmpegSweep
{
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(20);

    private readonly OrphanProcessInspection _inspection;
    private readonly Func<TimeSpan> _elapsed;
    private readonly Action? _afterOpenWriter;
    private readonly List<Tracked> _items = new();
    private bool _incomplete;

    private OrphanFfmpegSweep(OrphanProcessInspection inspection, Func<TimeSpan> elapsed, Action? afterOpenWriter)
    {
        _inspection = inspection;
        _elapsed = elapsed;
        _afterOpenWriter = afterOpenWriter;
    }

    internal static OrphanSweepResult Run(string ffmpegPath, string outputRoot, string? setprivPath)
    {
        var clock = Stopwatch.StartNew();
        using var inspection = OrphanProcessInspection.Create(outputRoot, ffmpegPath, setprivPath);
        return inspection is null ? OrphanSweepResult.Incomplete : Run(inspection, () => clock.Elapsed, Thread.Sleep);
    }

    internal static OrphanSweepResult Run(OrphanProcessInspection inspection, Func<TimeSpan> elapsed, Action<TimeSpan> delay, Action? afterOpenWriter = null)
    {
        var sweep = new OrphanFfmpegSweep(inspection, elapsed, afterOpenWriter);
        try { return sweep.Observe(delay); }
        finally
        {
            foreach (var item in sweep._items) item.Dispose();
        }
    }

    private OrphanSweepResult Observe(Action<TimeSpan> delay)
    {
        var needScan = true;
        while (true)
        {
            if (needScan)
            {
                if (_elapsed() >= Deadline) _incomplete = true;
                else Scan();
            }
            // A dying shim can leave a newly spawned child outside the last enumeration.
            if (RemoveExited())
            {
                if (_elapsed() >= Deadline) return OrphanSweepResult.Blocked;
                needScan = true;
                continue;
            }
            if (_items.Count == 0) return _incomplete ? OrphanSweepResult.Incomplete : OrphanSweepResult.Clear;
            if (_elapsed() >= Deadline) return OrphanSweepResult.Blocked;
            if (_elapsed() >= Grace) RequestCaptures();
            needScan = _items.Any(item => item.Kind == InspectionKind.Pending);
            var remaining = Deadline - _elapsed();
            if (remaining > TimeSpan.Zero) delay(remaining < PollInterval ? remaining : PollInterval);
        }
    }

    private sealed class Tracked : IDisposable
    {
        internal required SafeFileHandle Process;
        internal required LinuxProcessProbe.Stat Identity;
        internal required InspectionKind Kind;
        internal required int Owner;
        internal required byte[] Command;
        internal LinuxProcessProbe.PinnedPipe? Pipe;
        internal bool Requested;
        public void Dispose() { Pipe?.Dispose(); Process.Dispose(); }
    }

    private void Scan()
    {
        try
        {
            foreach (var entry in _inspection.ProcessEntries)
            {
                if (_elapsed() >= Deadline) { _incomplete = true; break; }
                var name = Path.GetFileName(entry);
                if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) || pid <= 0 || name != pid.ToString(CultureInfo.InvariantCulture)) continue;
                var kind = _inspection.Inspect(pid, out var process, out var owner, out var command);
                if (kind == InspectionKind.Incomplete) _incomplete = true;
                if (process is null) continue;
                if (!LinuxProcessProbe.Identity(process, out var identity) || command is null)
                {
                    // This process already passed ownership checks. Only a pinned exit can clear it.
                    _items.Add(new Tracked { Process = process, Identity = default, Kind = kind, Owner = owner, Command = [], Requested = true });
                    continue;
                }
                var previous = _items.FirstOrDefault(item => LinuxProcessProbe.Same(item.Identity, identity));
                if (previous is null)
                {
                    var item = new Tracked { Process = process, Identity = identity, Kind = kind, Owner = owner, Command = command };
                    if (kind == InspectionKind.Capture) item.Pipe = PinInitialPipe(item);
                    _items.Add(item);
                }
                else
                {
                    process.Dispose();
                    if (previous.Kind == InspectionKind.Pending && kind == InspectionKind.Capture
                        && previous.Owner == owner && ProcessEvidence.SameDestination(previous.Command, command))
                    {
                        previous.Kind = kind;
                        previous.Command = command;
                        previous.Pipe = PinInitialPipe(previous);
                    }
                }
            }
        }
        catch (IOException) { _incomplete = true; }
        catch (UnauthorizedAccessException) { _incomplete = true; }
    }

    private bool RemoveExited()
    {
        var pendingExited = false;
        for (var i = _items.Count - 1; i >= 0; i--)
        {
            if (_elapsed() >= Deadline) break;
            if (!_inspection.HasExited(_items[i].Process)) continue;
            pendingExited |= _items[i].Kind == InspectionKind.Pending;
            _items[i].Dispose();
            _items.RemoveAt(i);
        }
        return pendingExited;
    }

    private void RequestCaptures()
    {
        foreach (var item in _items)
        {
            if (_elapsed() >= Deadline) break;
            if (item.Kind != InspectionKind.Capture || item.Requested || _inspection.HasExited(item.Process)) continue;
            item.Requested = true;
            if (!_inspection.StillCapture(item.Process, item.Owner, item.Command)) continue;
            if (item.Pipe is null || !item.Pipe.Matches(item.Process)) continue;
            using var writer = item.Pipe.OpenWriter();
            if (writer is null) continue;
            _afterOpenWriter?.Invoke();
            if (!_inspection.StillCapture(item.Process, item.Owner, item.Command) || !item.Pipe.Matches(item.Process)) continue;
            if (_elapsed() < Deadline) writer.WriteQuit();
        }
    }

    private LinuxProcessProbe.PinnedPipe? PinInitialPipe(Tracked item)
    {
        var pin = LinuxProcessProbe.PinPipe(item.Process.DangerousGetHandle().ToInt32());
        if (pin is null) return null;
        if (_inspection.StillCapture(item.Process, item.Owner, item.Command) && pin.Matches(item.Process)) return pin;
        pin.Dispose();
        return null;
    }

}
