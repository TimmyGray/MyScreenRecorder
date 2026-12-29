using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace MyScreenRecorder.Platform.Linux;

/// <summary>
/// Starts every child process on one dedicated background thread that lives until the app exits, so the child's
/// parent-death signal is tied to the app, not to a short-lived caller thread. With <c>setpriv</c> available the
/// child runs as <c>setpriv --pdeathsig KILL -- /bin/sh -c '...' sh &lt;setpriv&gt; &lt;file&gt; &lt;args&gt;</c>: the single-threaded
/// shell dies with the app and its death sends exactly one SIGTERM to the real child, which lets ffmpeg finish its
/// file. <see cref="Process.Id"/> is then the shell's PID; <c>Kill(entireProcessTree: true)</c> reaches the child.
/// Without <c>setpriv</c> (or <c>/bin/sh</c>) children start unwrapped and are killed on
/// <see cref="AppDomain.ProcessExit"/>, which does not run on a crash or a signal.
/// <see cref="Start"/> throws <see cref="ArgumentException"/> before starting anything when the start info cannot be
/// wrapped (shell execute, an <c>Arguments</c> string, a file name that is not rooted), and otherwise only what reading
/// <see cref="Process.StartInfo"/> and <see cref="Process.Start()"/> throw. In wrapped mode a file that does not exist
/// or has no execute permission is not detected at start: the child exits with 127 or 126 (a file the kernel refuses
/// with ENOEXEC is run by <c>/bin/sh</c> instead); unwrapped, <see cref="Process.Start()"/> throws a
/// <see cref="System.ComponentModel.Win32Exception"/> for these.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxChildProcessLauncher : IChildProcessLauncher
{
    public const string SetprivMissingWarning = "WARNING: setpriv not found; ffmpeg may outlive a crash";

    internal const string ShellPath = "/bin/sh";
    internal const string ShimScript = "p=$1; shift; \"$p\" --pdeathsig TERM -- \"$@\"; exit $?";

    private readonly BlockingCollection<(Process Process, TaskCompletionSource Started)> _queue = new();
    private readonly List<Process> _unwrapped = new();
    private readonly object _gate = new();
    private readonly string? _setprivPath;
    private string? _segmentRoot;
    private string? _segmentFfmpeg;

    internal LinuxChildProcessLauncher(string? setprivPath)
    {
        _setprivPath = setprivPath;
        var thread = new Thread(SpawnLoop) { IsBackground = true, Name = "msr-process-spawn" };
        thread.Start();
        if (setprivPath is null)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => KillUnwrapped();
        }
    }

    public bool UsesParentDeathSignal => _setprivPath is not null;

    internal void EnableSegmentOwnership(string outputRoot, string ffmpegPath)
    {
        _segmentRoot = outputRoot;
        _segmentFfmpeg = ffmpegPath;
    }

    public OrphanSweepResult RecoverSegments(string ffmpegPath, string outputRoot)
    {
        EnableSegmentOwnership(outputRoot, ffmpegPath);
        return OrphanFfmpegSweep.Run(ffmpegPath, outputRoot, _setprivPath);
    }

    public static LinuxChildProcessLauncher Create()
    {
        return new LinuxChildProcessLauncher(FindSetprivWithPdeathsig(Environment.GetEnvironmentVariable("PATH"), ShellPath, TimeSpan.FromSeconds(5)));
    }

    public void Start(Process process)
    {
        var start = process.StartInfo;
        if (start.UseShellExecute)
        {
            throw new ArgumentException("UseShellExecute is not supported.", nameof(process));
        }

        if (!string.IsNullOrEmpty(start.Arguments))
        {
            throw new ArgumentException("Pass arguments through ArgumentList.", nameof(process));
        }

        if (!Path.IsPathRooted(start.FileName))
        {
            throw new ArgumentException("FileName must be an absolute path: " + start.FileName, nameof(process));
        }

        if (_segmentRoot is not null && _segmentFfmpeg is not null)
        {
            SegmentOwnership.Mark(start, _segmentRoot, _segmentFfmpeg);
        }

        if (_setprivPath is not null)
        {
            Wrap(start, _setprivPath);
        }

        var started = new TaskCompletionSource();
        _queue.Add((process, started));
        started.Task.GetAwaiter().GetResult();

        if (_setprivPath is null)
        {
            Track(process);
        }
    }

    internal static string? FindSetprivWithPdeathsig(string? pathVariable, string shellPath, TimeSpan timeout)
    {
        if (!File.Exists(shellPath) || string.IsNullOrEmpty(pathVariable))
        {
            return null;
        }

        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Path.IsPathRooted(directory))
            {
                continue;
            }

            var candidate = Path.Combine(directory, "setpriv");
            if (File.Exists(candidate) && HelpListsPdeathsig(candidate, timeout))
            {
                return candidate;
            }
        }

        return null;
    }

    internal void KillUnwrapped()
    {
        lock (_gate)
        {
            foreach (var process in _unwrapped)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                }
            }
        }
    }

    internal int TrackedCount
    {
        get
        {
            lock (_gate)
            {
                return _unwrapped.Count;
            }
        }
    }

    private static void Wrap(ProcessStartInfo start, string setpriv)
    {
        var file = start.FileName;
        var arguments = start.ArgumentList.ToArray();
        start.FileName = setpriv;
        start.ArgumentList.Clear();
        foreach (var argument in new[] { "--pdeathsig", "KILL", "--", ShellPath, "-c", ShimScript, "sh", setpriv, file })
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
    }

    private static bool HelpListsPdeathsig(string setpriv, TimeSpan timeout)
    {
        try
        {
            var start = new ProcessStartInfo(setpriv) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("--help");
            start.Environment["LC_ALL"] = "C";
            using var process = Process.Start(start)!;
            try
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeout))
                {
                    return false;
                }

                return process.ExitCode == 0 && output.Wait(timeout) && output.Result.Contains("--pdeathsig", StringComparison.Ordinal);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit();
                }
            }
        }
        catch
        {
            return false;
        }
    }

    private void Track(Process process)
    {
        lock (_gate)
        {
            _unwrapped.RemoveAll(HasEnded);
            _unwrapped.Add(process);
        }
    }

    private static bool HasEnded(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch
        {
            return true;
        }
    }

    private void SpawnLoop()
    {
        foreach (var (process, started) in _queue.GetConsumingEnumerable())
        {
            try
            {
                process.Start();
                started.SetResult();
            }
            catch (Exception exception)
            {
                started.SetException(exception);
            }
        }
    }
}
