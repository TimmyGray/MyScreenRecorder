using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Platform;

namespace MyScreenRecorder.Linux;

internal sealed class FfmpegPreview : IDisposable
{
    private readonly IChildProcessLauncher _launcher;
    private readonly string _ffmpegPath;
    private readonly string _display;
    private readonly Action<Action> _marshal;
    private readonly Action<PreviewSpec, byte[]> _onFrame;
    private CaptureTarget? _target;
    private Process? _process;
    private bool _enabled;
    private bool _disposed;
    private int _generation;

    internal FfmpegPreview(
        IChildProcessLauncher launcher,
        string ffmpegPath,
        string display,
        Action<Action> marshal,
        Action<PreviewSpec, byte[]> onFrame)
    {
        _launcher = launcher;
        _ffmpegPath = ffmpegPath;
        _display = display;
        _marshal = marshal;
        _onFrame = onFrame;
    }

    internal void Update(CaptureTarget? target, bool enabled)
    {
        if (_disposed) return;
        var changed = !ReferenceEquals(_target, target);
        _target = target;
        _enabled = enabled && target is not null;
        if (changed || !_enabled) StopChild();
        if (_enabled) StartChild();
    }

    internal void Tick()
    {
        if (!_disposed && _enabled) StartChild();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _enabled = false;
        _target = null;
        StopChild();
    }

    private void StartChild()
    {
        if (_process is not null || _target is null) return;
        PreviewSpec spec;
        try
        {
            spec = PreviewSpec.Create(_target.Bounds, _display);
        }
        catch
        {
            return;
        }

        var start = new ProcessStartInfo(_ffmpegPath)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in spec.Arguments) start.ArgumentList.Add(argument);
        var process = new Process { StartInfo = start };
        try
        {
            _launcher.Start(process);
        }
        catch
        {
            process.Dispose();
            return;
        }

        _process = process;
        var generation = ++_generation;
        _ = RunAsync(process, spec, generation);
    }

    private async Task RunAsync(Process process, PreviewSpec spec, int generation)
    {
        try
        {
            var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            var buffer = new byte[spec.FrameBytes];
            while (await PreviewFrameReader.ReadAsync(process.StandardOutput.BaseStream, buffer, default).ConfigureAwait(false))
            {
                var frame = buffer;
                buffer = new byte[spec.FrameBytes];
                try
                {
                    _marshal(() =>
                    {
                        if (IsCurrent(process, generation))
                        {
                            try { _onFrame(spec, frame); }
                            catch { }
                        }
                    });
                }
                catch
                {
                    break;
                }
            }

            await stderr.ConfigureAwait(false);
        }
        catch
        {
        }

        try
        {
            _marshal(() =>
            {
                if (IsCurrent(process, generation)) StopChild();
            });
        }
        catch
        {
        }
    }

    private bool IsCurrent(Process process, int generation)
    {
        return !_disposed && _generation == generation && ReferenceEquals(_process, process);
    }

    private void StopChild()
    {
        ++_generation;
        var process = _process;
        _process = null;
        if (process is null) return;
        try
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (Exception error) when ((error is InvalidOperationException or Win32Exception) && HasExited(process))
            {
            }

            try { process.WaitForExit(); }
            catch (InvalidOperationException) { }
        }
        finally
        {
            process.Dispose();
        }
    }

    private static bool HasExited(Process process)
    {
        try { return process.HasExited; }
        catch (InvalidOperationException) { return true; }
    }
}
