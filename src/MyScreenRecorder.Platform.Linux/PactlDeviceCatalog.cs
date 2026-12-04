using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading.Tasks;
using MyScreenRecorder.Audio;

namespace MyScreenRecorder.Platform.Linux;

internal readonly record struct PactlResult(int ExitCode, string Output);

[SupportedOSPlatform("linux")]
public sealed class PactlDeviceCatalog : IAudioDeviceCatalog
{
    public const string FailureMessage = "ERROR: pactl not found (install pulseaudio-utils)";
    private readonly Func<string[], PactlResult> _run;

    public PactlDeviceCatalog()
        : this(RunProcess)
    {
    }

    internal PactlDeviceCatalog(Func<string[], PactlResult> run)
    {
        _run = run;
    }

    public string? LastError { get; private set; }

    public IReadOnlyList<AudioDeviceInfo> Inputs()
    {
        return ReadList(new[] { "--format=json", "list", "sources" }, ParseInputs);
    }

    public IReadOnlyList<AudioDeviceInfo> Outputs()
    {
        return ReadList(new[] { "--format=json", "list", "sinks" }, ParseOutputs);
    }

    public string? DefaultInputId()
    {
        return ReadDefault(new[] { "get-default-source" });
    }

    public string? DefaultOutputId()
    {
        var sink = ReadDefault(new[] { "get-default-sink" });
        if (sink is null)
        {
            return null;
        }

        try
        {
            var result = _run(new[] { "--format=json", "list", "sinks" });
            if (result.ExitCode != 0)
            {
                return Fail<string?>(null);
            }
            var id = FindMonitor(result.Output, sink);
            return id is null ? Fail<string?>(null) : id;
        }
        catch (Exception)
        {
            return Fail<string?>(null);
        }
    }

    internal static IReadOnlyList<AudioDeviceInfo> ParseInputs(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<AudioDeviceInfo>();
        foreach (var source in document.RootElement.EnumerateArray())
        {
            try
            {
                var name = RequiredString(source, "name");
                var description = RequiredString(source, "description");
                var monitorSource = RequiredString(source, "monitor_source", allowEmpty: true);
                var deviceClass = RequiredString(source.GetProperty("properties"), "device.class");
                if (deviceClass != "monitor" && monitorSource! == string.Empty)
                {
                    result.Add(new AudioDeviceInfo(name!, description!));
                }
            }
            catch (Exception)
            {
            }
        }
        return result;
    }

    internal static IReadOnlyList<AudioDeviceInfo> ParseOutputs(string json)
    {
        return ParseSinks(json).Select(sink => new AudioDeviceInfo(sink.MonitorSource, sink.Description)).ToArray();
    }

    private static string? FindMonitor(string json, string sinkName)
    {
        return ParseSinks(json).Where(sink => sink.Name == sinkName).Select(sink => (string?)sink.MonitorSource).SingleOrDefault();
    }

    private static List<(string Name, string Description, string MonitorSource)> ParseSinks(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<(string, string, string)>();
        foreach (var sink in document.RootElement.EnumerateArray())
        {
            try
            {
                var name = RequiredString(sink, "name");
                var description = RequiredString(sink, "description");
                var monitorSource = RequiredString(sink, "monitor_source");
                result.Add((name!, description!, monitorSource!));
            }
            catch (Exception)
            {
            }
        }
        return result;
    }

    private static string RequiredString(JsonElement element, string name, bool allowEmpty = false)
    {
        var value = element.GetProperty(name).GetString();
        if (value is null || !allowEmpty && value.Length == 0)
        {
            throw new JsonException("missing or empty " + name);
        }
        return value;
    }

    private IReadOnlyList<AudioDeviceInfo> ReadList(string[] arguments, Func<string, IReadOnlyList<AudioDeviceInfo>> parse)
    {
        try
        {
            var result = _run(arguments);
            return result.ExitCode == 0 ? parse(result.Output) : Fail<IReadOnlyList<AudioDeviceInfo>>(Array.Empty<AudioDeviceInfo>());
        }
        catch (Exception)
        {
            return Fail<IReadOnlyList<AudioDeviceInfo>>(Array.Empty<AudioDeviceInfo>());
        }
    }

    private string? ReadDefault(string[] arguments)
    {
        try
        {
            var result = _run(arguments);
            var id = result.ExitCode == 0 ? result.Output.Trim() : string.Empty;
            return id.Length == 0 ? Fail<string?>(null) : id;
        }
        catch (Exception)
        {
            return Fail<string?>(null);
        }
    }

    private T Fail<T>(T result)
    {
        LastError = FailureMessage;
        return result;
    }

    private static PactlResult RunProcess(string[] arguments)
    {
        var start = new ProcessStartInfo("pactl")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["LC_ALL"] = "C";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Task.WhenAll(output, error).GetAwaiter().GetResult();
        return new PactlResult(process.ExitCode, output.Result);
    }
}
