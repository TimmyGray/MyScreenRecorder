using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MyScreenRecorder.Platform.Linux;

[StructLayout(LayoutKind.Sequential)]
internal struct PaSampleSpec
{
    public PaSampleSpec(int format, uint rate, byte channels)
    {
        Format = format;
        Rate = rate;
        Channels = channels;
    }

    public int Format;
    public uint Rate;
    public byte Channels;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PaBufferAttr
{
    public PaBufferAttr(uint maxLength, uint tLength, uint preBuf, uint minReq, uint fragSize)
    {
        MaxLength = maxLength;
        TLength = tLength;
        PreBuf = preBuf;
        MinReq = minReq;
        FragSize = fragSize;
    }

    public uint MaxLength;
    public uint TLength;
    public uint PreBuf;
    public uint MinReq;
    public uint FragSize;
}

internal interface IPulseSimpleNative
{
    IntPtr New(string deviceId, int direction, ref PaSampleSpec sampleSpec, ref PaBufferAttr bufferAttr, out int error);

    int Read(IntPtr stream, byte[] data, UIntPtr bytes, out int error);

    void Free(IntPtr stream);

    string ErrorString(int error);
}

/// <summary>
/// Native libpulse-simple calls for one record stream. The requested sample specification and fragment size are
/// supplied by the caller; opening returns a null handle and reading returns a negative result on a PulseAudio
/// failure. Callers keep every method for one stream on its capture thread and free that handle on the same thread.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class PulseSimpleNative : IPulseSimpleNative
{
    internal const int StreamRecord = 2;
    internal const int SampleFloat32Le = 5;

    public IntPtr New(string deviceId, int direction, ref PaSampleSpec sampleSpec, ref PaBufferAttr bufferAttr, out int error)
    {
        return pa_simple_new(null, "MyScreenRecorder", direction, deviceId, "MyScreenRecorder capture", ref sampleSpec, IntPtr.Zero, ref bufferAttr, out error);
    }

    public int Read(IntPtr stream, byte[] data, UIntPtr bytes, out int error) => pa_simple_read(stream, data, bytes, out error);

    public void Free(IntPtr stream) => pa_simple_free(stream);

    public string ErrorString(int error) => Marshal.PtrToStringUTF8(pa_strerror(error)) ?? "Unknown PulseAudio error";

    [DllImport("libpulse-simple.so.0", EntryPoint = "pa_simple_new", CharSet = CharSet.Ansi)]
    private static extern IntPtr pa_simple_new(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? server,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        int direction,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? device,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string streamName,
        ref PaSampleSpec sampleSpec,
        IntPtr channelMap,
        ref PaBufferAttr bufferAttr,
        out int error);

    [DllImport("libpulse-simple.so.0", EntryPoint = "pa_simple_read")]
    private static extern int pa_simple_read(IntPtr stream, [Out] byte[] data, UIntPtr bytes, out int error);

    [DllImport("libpulse-simple.so.0", EntryPoint = "pa_simple_free")]
    private static extern void pa_simple_free(IntPtr stream);

    [DllImport("libpulse.so.0", EntryPoint = "pa_strerror")]
    private static extern IntPtr pa_strerror(int error);
}
