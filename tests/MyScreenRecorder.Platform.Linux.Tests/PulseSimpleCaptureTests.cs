using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PulseSimpleCaptureTests
{
    [Fact]
    public void Format_is_float32_48khz_stereo()
    {
        using var capture = new PulseSimpleCapture("mic", new FakePulseSimpleNative());

        Assert.Equal(WaveFormatEncoding.IeeeFloat, capture.Format.Encoding);
        Assert.Equal(48000, capture.Format.SampleRate);
        Assert.Equal(32, capture.Format.BitsPerSample);
        Assert.Equal(2, capture.Format.Channels);
        Assert.Equal(8, capture.Format.BlockAlign);
    }


    [Fact]
    public void Native_struct_layout_matches_the_pulse_c_abi()
    {
        Assert.Equal(12, Marshal.SizeOf<PaSampleSpec>());
        Assert.Equal(0, (int)Marshal.OffsetOf<PaSampleSpec>("Format"));
        Assert.Equal(4, (int)Marshal.OffsetOf<PaSampleSpec>("Rate"));
        Assert.Equal(8, (int)Marshal.OffsetOf<PaSampleSpec>("Channels"));
        Assert.Equal(20, Marshal.SizeOf<PaBufferAttr>());
        Assert.Equal(0, (int)Marshal.OffsetOf<PaBufferAttr>("MaxLength"));
        Assert.Equal(4, (int)Marshal.OffsetOf<PaBufferAttr>("TLength"));
        Assert.Equal(8, (int)Marshal.OffsetOf<PaBufferAttr>("PreBuf"));
        Assert.Equal(12, (int)Marshal.OffsetOf<PaBufferAttr>("MinReq"));
        Assert.Equal(16, (int)Marshal.OffsetOf<PaBufferAttr>("FragSize"));
    }

    [Fact]
    public async Task A_data_handler_exception_frees_and_stops_the_capture()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        capture.DataAvailable += (_, _) => throw new InvalidOperationException("handler failed");
        capture.Stopped += () => stopped.TrySetResult();

        capture.Start();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(1, native.FreeCalls);
    }

    [Fact]
    public async Task Stop_requested_during_a_read_suppresses_that_buffer()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var data = 0;
        native.ReadCallback = capture.Stop;
        capture.DataAvailable += (_, _) => data++;
        capture.Stopped += () => stopped.TrySetResult();

        capture.Start();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(0, data);
        Assert.Equal(1, native.FreeCalls);
    }

    [Fact]
    public async Task Capture_uses_record_spec_and_fragment_on_one_native_thread()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var callerThread = Environment.CurrentManagedThreadId;
        var data = new TaskCompletionSource<(byte[] Buffer, int Bytes)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = 0;
        capture.DataAvailable += (buffer, bytes) => data.TrySetResult(((byte[])buffer.Clone(), bytes));
        capture.Stopped += () => stopped++;

        capture.Start();
        var first = await data.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(1, native.NewCalls);
        Assert.Equal("mic", native.DeviceId);
        Assert.Equal(2, native.Direction);
        Assert.Equal(new PaSampleSpec(5, 48000, 2), native.SampleSpec);
        Assert.Equal(uint.MaxValue, native.BufferAttr.MaxLength);
        Assert.Equal(uint.MaxValue, native.BufferAttr.TLength);
        Assert.Equal(uint.MaxValue, native.BufferAttr.PreBuf);
        Assert.Equal(uint.MaxValue, native.BufferAttr.MinReq);
        Assert.Equal(3840u, native.BufferAttr.FragSize);
        Assert.Equal((UIntPtr)3840, native.LastReadSize);
        Assert.Equal(3840, first.Bytes);
        Assert.Equal(0.25f, BitConverter.ToSingle(first.Buffer, 0));
        Assert.NotEqual(callerThread, native.NewThreadId);
        Assert.All(native.ReadThreadIds, id => Assert.Equal(native.NewThreadId, id));
        Assert.Equal(native.NewThreadId, native.FreeThreadId);
        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(1, stopped);
    }

    [Fact]
    public void Stop_is_idempotent_and_a_capture_can_restart()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = 0;
        capture.Stopped += () => stopped++;

        capture.Start();
        capture.Stop();
        capture.Stop();
        capture.Start();
        capture.Stop();

        Assert.Equal(2, native.NewCalls);
        Assert.Equal(2, native.FreeCalls);
        Assert.Equal(2, stopped);
    }

    [Fact]
    public void Open_failure_has_an_exact_error_and_never_reads_or_frees()
    {
        var native = new FakePulseSimpleNative { ReturnNullStream = true, NewError = -6 };
        using var capture = new PulseSimpleCapture("missing", native);
        var stopped = 0;
        capture.Stopped += () => stopped++;

        var error = Assert.Throws<InvalidOperationException>(capture.Start);

        Assert.Equal("pa_simple_new failed for 'missing': pulse error -6", error.Message);
        Assert.Equal(0, native.ReadCalls);
        Assert.Equal(0, native.FreeCalls);
        Assert.Equal(1, stopped);

        native.ReturnNullStream = false;
        capture.Start();
        capture.Stop();
        Assert.Equal(2, native.NewCalls);
        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(2, stopped);
    }

    [Fact]
    public async Task Read_failure_frees_and_raises_stopped_once()
    {
        var native = new FakePulseSimpleNative { SuccessfulReadsBeforeFailure = 1 };
        using var capture = new PulseSimpleCapture("mic", native);
        var data = 0;
        var stopped = 0;
        var stoppedEvent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        capture.DataAvailable += (_, _) => data++;
        capture.Stopped += () => { stopped++; stoppedEvent.TrySetResult(); };

        capture.Start();
        await stoppedEvent.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(1, data);
        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(1, stopped);
    }

    [Fact]
    public void Second_start_while_running_throws()
    {
        using var capture = new PulseSimpleCapture("mic", new FakePulseSimpleNative());
        capture.Start();
        try
        {
            var error = Assert.Throws<InvalidOperationException>(capture.Start);
            Assert.Equal("PulseAudio capture is already started.", error.Message);
        }
        finally
        {
            capture.Stop();
        }
    }

    [Fact]
    public void Dispose_stops_clears_events_and_rejects_start()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = 0;
        capture.DataAvailable += (_, _) => { };
        capture.Stopped += () => stopped++;
        capture.Start();

        capture.Dispose();
        capture.Dispose();

        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(1, stopped);
        Assert.Null(EventField(capture, "DataAvailable"));
        Assert.Null(EventField(capture, "Stopped"));
        Assert.Throws<ObjectDisposedException>(capture.Start);
    }

    private static object? EventField(PulseSimpleCapture capture, string name)
    {
        return typeof(PulseSimpleCapture).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture);
    }

    [Fact]
    public async Task Stop_from_a_data_callback_does_not_join_its_own_thread()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var data = 0;
        capture.DataAvailable += (_, _) => { data++; capture.Stop(); };
        capture.Stopped += () => stopped.TrySetResult();

        capture.Start();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(1, data);
        Assert.Equal(1, native.FreeCalls);
    }

    [Fact]
    public async Task A_stopped_handler_exception_is_contained()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        capture.Stopped += () => { called.TrySetResult(); throw new InvalidOperationException("stopped handler failed"); };

        capture.Start();
        capture.Stop();

        await called.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        Assert.Equal(1, native.FreeCalls);
    }

    [Fact]
    public void Native_load_failure_propagates_and_raises_stopped()
    {
        var native = new FakePulseSimpleNative { NewException = new DllNotFoundException("libpulse-simple.so.0") };
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = 0;
        capture.Stopped += () => stopped++;

        Assert.Throws<DllNotFoundException>(capture.Start);
        Assert.Equal(1, stopped);
        Assert.Equal(0, native.FreeCalls);
    }
}
