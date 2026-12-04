using System;
using System.Runtime.ExceptionServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
internal sealed class PulseSimpleCapture : IAudioCapture
{
    internal const int FragmentBytes = 3840;
    private readonly string _deviceId;
    private readonly IPulseSimpleNative _native;
    private readonly object _gate = new();
    private volatile bool _running;
    private Thread? _thread;
    private bool _disposed;

    internal PulseSimpleCapture(string deviceId, IPulseSimpleNative native)
    {
        _deviceId = deviceId;
        _native = native;
        Format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
    }

    public WaveFormat Format { get; }

    public event Action<byte[], int>? DataAvailable;

    public event Action? Stopped;

    public void Start()
    {
        Thread thread;
        var started = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(PulseSimpleCapture));
            }
            if (_thread is not null)
            {
                throw new InvalidOperationException("PulseAudio capture is already started.");
            }

            _running = true;
            thread = new Thread(() => Capture(started)) { IsBackground = true, Name = "PulseSimpleCapture" };
            _thread = thread;
            thread.Start();
        }

        var error = started.Task.GetAwaiter().GetResult();
        if (error is not null)
        {
            thread.Join();
            lock (_gate)
            {
                if (ReferenceEquals(_thread, thread))
                {
                    _thread = null;
                }
            }
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }

    public void Stop()
    {
        Thread? thread;
        lock (_gate)
        {
            _running = false;
            thread = _thread;
        }

        if (thread is null || thread == Thread.CurrentThread)
        {
            return;
        }

        thread.Join();
        lock (_gate)
        {
            if (ReferenceEquals(_thread, thread))
            {
                _thread = null;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
        }

        Stop();
        DataAvailable = null;
        Stopped = null;
    }

    private void Capture(TaskCompletionSource<Exception?> started)
    {
        var stream = IntPtr.Zero;
        try
        {
            var sampleSpec = new PaSampleSpec(PulseSimpleNative.SampleFloat32Le, 48000, 2);
            var bufferAttr = new PaBufferAttr(uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue, FragmentBytes);
            stream = _native.New(_deviceId, PulseSimpleNative.StreamRecord, ref sampleSpec, ref bufferAttr, out var error);
            if (stream == IntPtr.Zero)
            {
                started.TrySetResult(new InvalidOperationException("pa_simple_new failed for '" + _deviceId + "': " + _native.ErrorString(error)));
                return;
            }

            started.TrySetResult(null);
            var buffer = new byte[FragmentBytes];
            while (_running)
            {
                if (_native.Read(stream, buffer, (UIntPtr)buffer.Length, out _) < 0 || !_running)
                {
                    break;
                }
                DataAvailable?.Invoke(buffer, buffer.Length);
            }
        }
        catch (Exception error)
        {
            started.TrySetResult(error);
        }
        finally
        {
            if (stream != IntPtr.Zero)
            {
                _native.Free(stream);
            }
            _running = false;
            try
            {
                Stopped?.Invoke();
            }
            catch (Exception)
            {
            }
        }
    }
}
