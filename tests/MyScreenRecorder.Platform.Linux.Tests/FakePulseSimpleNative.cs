using System;
using System.Collections.Generic;
using System.Threading;

namespace MyScreenRecorder.Platform.Linux.Tests;

internal sealed class FakePulseSimpleNative : IPulseSimpleNative
{
    public string? DeviceId { get; private set; }
    public int Direction { get; private set; }
    public PaSampleSpec SampleSpec { get; private set; }
    public PaBufferAttr BufferAttr { get; private set; }
    public int NewThreadId { get; private set; }
    public int FreeThreadId { get; private set; }
    public int NewCalls { get; private set; }
    public int ReadCalls { get; private set; }
    public int FreeCalls { get; private set; }
    public int NewError { get; set; } = -6;
    public int ReadError { get; set; } = -7;
    public int SuccessfulReadsBeforeFailure { get; set; } = -1;
    public bool ReturnNullStream { get; set; }
    public Exception? NewException { get; set; }
    public Action? ReadCallback { get; set; }
    public UIntPtr LastReadSize { get; private set; }
    public List<int> ReadThreadIds { get; } = new();

    public IntPtr New(string deviceId, int direction, ref PaSampleSpec sampleSpec, ref PaBufferAttr bufferAttr, out int error)
    {
        NewCalls++;
        NewThreadId = Environment.CurrentManagedThreadId;
        DeviceId = deviceId;
        Direction = direction;
        SampleSpec = sampleSpec;
        BufferAttr = bufferAttr;
        if (NewException is not null)
        {
            throw NewException;
        }
        error = NewError;
        return ReturnNullStream ? IntPtr.Zero : new IntPtr(123);
    }

    public int Read(IntPtr stream, byte[] data, UIntPtr bytes, out int error)
    {
        ReadCalls++;
        ReadThreadIds.Add(Environment.CurrentManagedThreadId);
        LastReadSize = bytes;
        ReadCallback?.Invoke();
        if (SuccessfulReadsBeforeFailure >= 0 && ReadCalls > SuccessfulReadsBeforeFailure)
        {
            error = ReadError;
            return -1;
        }

        for (var offset = 0; offset < data.Length; offset += sizeof(float))
        {
            BitConverter.TryWriteBytes(data.AsSpan(offset, sizeof(float)), offset == 0 ? 0.25f : 0f);
        }
        error = 0;
        Thread.Sleep(1);
        return 0;
    }

    public void Free(IntPtr stream)
    {
        FreeCalls++;
        FreeThreadId = Environment.CurrentManagedThreadId;
    }

    public string ErrorString(int error) => "pulse error " + error;
}
