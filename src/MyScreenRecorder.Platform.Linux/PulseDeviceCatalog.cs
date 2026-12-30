using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using MyScreenRecorder.Audio;

namespace MyScreenRecorder.Platform.Linux;

internal readonly record struct PulseSource(string? Name, string? Description, string? DeviceClass, uint MonitorOfSink);
internal readonly record struct PulseSink(string? Name, string? Description, string? MonitorSourceName);
internal readonly record struct PulseServer(string? DefaultSourceName, string? DefaultSinkName);

internal interface IPulseIntrospection : IDisposable
{
    IReadOnlyList<PulseSource> Sources();
    IReadOnlyList<PulseSink> Sinks();
    PulseServer ServerInfo();
}

[SupportedOSPlatform("linux")]
public sealed class PulseDeviceCatalog : IAudioDeviceCatalog
{
    public const string FailureMessage = "ERROR: PulseAudio device discovery failed";
    private readonly Func<IPulseIntrospection> _open;

    public PulseDeviceCatalog() : this(() => new PulseIntrospection())
    {
    }

    internal PulseDeviceCatalog(Func<IPulseIntrospection> open) => _open = open;

    public string? LastError { get; private set; }

    public IReadOnlyList<AudioDeviceInfo> Inputs() => Query<IReadOnlyList<AudioDeviceInfo>>(scope =>
        scope.Sources()
            .Where(s => Valid(s.Name) && Valid(s.Description) && Valid(s.DeviceClass)
                && s.DeviceClass != "monitor" && s.MonitorOfSink == uint.MaxValue)
            .Select(s => new AudioDeviceInfo(s.Name!, s.Description!)).ToArray(), Array.Empty<AudioDeviceInfo>());

    public IReadOnlyList<AudioDeviceInfo> Outputs() => Query<IReadOnlyList<AudioDeviceInfo>>(scope =>
        scope.Sinks().Where(Usable).Select(s => new AudioDeviceInfo(s.MonitorSourceName!, s.Description!)).ToArray(), Array.Empty<AudioDeviceInfo>());

    public string? DefaultInputId() => Query<string?>(scope =>
    {
        var name = scope.ServerInfo().DefaultSourceName;
        return !string.IsNullOrWhiteSpace(name) ? name : throw new InvalidOperationException();
    }, null);

    public string? DefaultOutputId() => Query<string?>(scope =>
    {
        var name = scope.ServerInfo().DefaultSinkName;
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException();
        }
        return scope.Sinks()
            .Where(s => Usable(s) && string.Equals(s.Name, name, StringComparison.Ordinal))
            .Select(s => s.MonitorSourceName)
            .SingleOrDefault() ?? throw new InvalidOperationException();
    }, null);

    private static bool Valid(string? value) => !string.IsNullOrEmpty(value);
    private static bool Usable(PulseSink sink) => Valid(sink.Name) && Valid(sink.Description) && Valid(sink.MonitorSourceName);

    private T Query<T>(Func<IPulseIntrospection, T> query, T failure)
    {
        try
        {
            using var scope = _open();
            return query(scope);
        }
        catch (Exception)
        {
            LastError = FailureMessage;
            return failure;
        }
    }
}
