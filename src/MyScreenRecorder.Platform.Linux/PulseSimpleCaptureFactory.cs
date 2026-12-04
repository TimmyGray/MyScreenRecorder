using System;
using System.Linq;
using System.Runtime.Versioning;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
public sealed class PulseSimpleCaptureFactory : IAudioCaptureFactory
{
    private readonly IAudioDeviceCatalog _catalog;
    private readonly IPulseSimpleNative _native;

    public PulseSimpleCaptureFactory()
        : this(new PactlDeviceCatalog())
    {
    }

    public PulseSimpleCaptureFactory(IAudioDeviceCatalog catalog)
        : this(catalog, new PulseSimpleNative())
    {
    }

    internal PulseSimpleCaptureFactory(IAudioDeviceCatalog catalog, IPulseSimpleNative native)
    {
        _catalog = catalog;
        _native = native;
    }

    public IAudioCapture Open(string deviceId, bool loopback)
    {
        _ = loopback;
        if (!_catalog.Inputs().Concat(_catalog.Outputs()).Any(device => device.Id == deviceId))
        {
            throw new InvalidOperationException("Unknown PulseAudio device id: " + deviceId);
        }

        return new PulseSimpleCapture(deviceId, _native);
    }
}
