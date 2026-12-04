using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MyScreenRecorder.Audio;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PactlDeviceCatalogTests
{
    [Fact]
    public void Dev_machine_fixture_has_exact_inputs_outputs_and_defaults()
    {
        var runner = new FakePactlRunner()
            .Reply(Sources, Fixture("pactl-sources.json"))
            .Reply(Sinks, Fixture("pactl-sinks.json"))
            .Reply(DefaultSource, Fixture("default-source.txt"))
            .Reply(DefaultSink, Fixture("default-sink.txt"));
        var catalog = new PactlDeviceCatalog(runner.Run);

        Assert.Equal(new[]
        {
            new AudioDeviceInfo("alsa_input.usb-Generic_FULL_HD_1080P_Webcam_200901010001-02.analog-stereo", "FULL HD 1080P Webcam Analog Stereo"),
            new AudioDeviceInfo("alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo", "UMC204HD 192k Analog Stereo"),
        }, catalog.Inputs());
        Assert.Equal(new[]
        {
            new AudioDeviceInfo("alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40.monitor", "UMC204HD 192k Analog Surround 4.0"),
            new AudioDeviceInfo("Recording.monitor", "Recording"),
            new AudioDeviceInfo("alsa_output.pci-0000_01_00.1.hdmi-stereo.monitor", "HDA NVidia Digital Stereo (HDMI)"),
            new AudioDeviceInfo("combined.monitor", "Combined"),
        }, catalog.Outputs());
        Assert.Equal("alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo", catalog.DefaultInputId());
        Assert.Equal("alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40.monitor", catalog.DefaultOutputId());
        Assert.Null(catalog.LastError);
        Assert.Equal(new[] { Sources, Sinks, DefaultSource, DefaultSink, Sinks }, runner.Calls.Select(Key).ToArray());
    }

    [Theory]
    [InlineData("monitor", "", 0)]
    [InlineData("sound", "sink-name", 0)]
    [InlineData("sound", "", 1)]
    public void Inputs_require_a_nonmonitor_class_and_an_empty_monitor_source(string deviceClass, string monitorSource, int expected)
    {
        var json = "[{\"name\":\"source\",\"description\":\"Source\",\"monitor_source\":\"" + monitorSource + "\",\"properties\":{\"device.class\":\"" + deviceClass + "\"}}]";

        var result = PactlDeviceCatalog.ParseInputs(json);

        Assert.Equal(expected, result.Count);
    }

    [Fact]
    public void Output_id_is_the_sink_monitor_source_not_a_computed_suffix()
    {
        var json = "[{\"name\":\"sink-name\",\"description\":\"Sink\",\"monitor_source\":\"custom-monitor\"}]";

        var output = Assert.Single(PactlDeviceCatalog.ParseOutputs(json));

        Assert.Equal(new AudioDeviceInfo("custom-monitor", "Sink"), output);
    }

    [Theory]
    [InlineData("source-name")]
    [InlineData("source-description")]
    [InlineData("source-monitor")]
    [InlineData("source-class")]
    [InlineData("sink-name")]
    [InlineData("sink-description")]
    [InlineData("sink-monitor")]
    [InlineData("sink-empty-monitor")]
    public void A_single_incomplete_entry_is_omitted_without_a_catalog_error(string kind)
    {
        var source = kind switch
        {
            "source-name" => "{\"description\":\"Bad\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"sound\"}}",
            "source-description" => "{\"name\":\"bad\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"sound\"}}",
            "source-monitor" => "{\"name\":\"bad\",\"description\":\"Bad\",\"properties\":{\"device.class\":\"sound\"}}",
            "source-class" => "{\"name\":\"bad\",\"description\":\"Bad\",\"monitor_source\":\"\",\"properties\":{}}",
            _ => "{\"name\":\"bad\",\"description\":\"Bad\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"monitor\"}}",
        };
        var validSource = "{\"name\":\"good-source\",\"description\":\"Good source\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"sound\"}}";
        var sink = kind switch
        {
            "sink-name" => "{\"description\":\"Bad\",\"monitor_source\":\"bad.monitor\"}",
            "sink-description" => "{\"name\":\"bad\",\"monitor_source\":\"bad.monitor\"}",
            "sink-monitor" => "{\"name\":\"bad\",\"description\":\"Bad\"}",
            "sink-empty-monitor" => "{\"name\":\"bad\",\"description\":\"Bad\",\"monitor_source\":\"\"}",
            _ => "{\"name\":\"bad\",\"description\":\"Bad\",\"monitor_source\":\"bad.monitor\"}",
        };
        var validSink = "{\"name\":\"good-sink\",\"description\":\"Good sink\",\"monitor_source\":\"good.monitor\"}";
        var runner = new FakePactlRunner()
            .Reply(Sources, "[" + source + "," + validSource + "]")
            .Reply(Sinks, kind.StartsWith("sink-", StringComparison.Ordinal) ? "[" + sink + "," + validSink + "]" : "[" + validSink + "]");
        var catalog = new PactlDeviceCatalog(runner.Run);

        Assert.Equal("good-source", Assert.Single(catalog.Inputs()).Id);
        Assert.Equal("good.monitor", Assert.Single(catalog.Outputs()).Id);
        Assert.Null(catalog.LastError);
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("root-object")]
    [InlineData("exit")]
    [InlineData("throw")]
    public void A_failed_list_query_is_empty_and_sets_the_exact_error(string kind)
    {
        var runner = new FakePactlRunner();
        var catalog = new PactlDeviceCatalog(runner.Run);
        IReadOnlyList<AudioDeviceInfo> result;
        if (kind == "throw")
        {
            runner.Exception = new IOException("pactl missing");
            result = catalog.Outputs();
        }
        else
        {
            runner.Reply(Sources, kind == "malformed" ? "{" : kind == "exit" ? "[{\"name\":\"mic\",\"description\":\"Microphone\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"sound\"}}]" : "{}", kind == "exit" ? 7 : 0);
            result = kind == "exit" ? EmptyWithExit(catalog) : catalog.Inputs();
        }

        Assert.Empty(result);
        Assert.Equal(PactlDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Theory]
    [InlineData("input-exit")]
    [InlineData("input-empty")]
    [InlineData("output-query-exit")]
    [InlineData("output-list-exit")]
    [InlineData("output-unknown")]
    [InlineData("output-case")]
    [InlineData("output-malformed")]
    public void Failed_or_inconsistent_defaults_are_null_and_set_the_exact_error(string kind)
    {
        var runner = new FakePactlRunner();
        if (kind == "input-exit")
        {
            runner.Reply(DefaultSource, "mic\n", 1);
        }
        else if (kind == "input-empty")
        {
            runner.Reply(DefaultSource, " \n");
        }
        else if (kind == "output-query-exit")
        {
            runner.Reply(DefaultSink, "sink\n", 1);
            runner.Reply(Sinks, "[{\"name\":\"sink\",\"description\":\"Sink\",\"monitor_source\":\"sink.monitor\"}]");
        }
        else
        {
            runner.Reply(DefaultSink, kind == "output-unknown" ? "missing\n" : kind == "output-case" ? "SINK\n" : "sink\n");
            runner.Reply(Sinks, kind == "output-malformed" ? "{" : "[{\"name\":\"sink\",\"description\":\"Sink\",\"monitor_source\":\"sink.monitor\"}]", kind == "output-list-exit" ? 7 : 0);
        }
        var catalog = new PactlDeviceCatalog(runner.Run);

        var result = kind.StartsWith("input", StringComparison.Ordinal) ? catalog.DefaultInputId() : catalog.DefaultOutputId();

        Assert.Null(result);
        Assert.Equal(PactlDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Fact]
    public void A_later_success_does_not_hide_an_earlier_catalog_failure()
    {
        var runner = new FakePactlRunner().Reply(Sources, "{");
        var catalog = new PactlDeviceCatalog(runner.Run);
        Assert.Empty(catalog.Inputs());
        runner.Reply(Sinks, "[]");

        Assert.Empty(catalog.Outputs());

        Assert.Equal(PactlDeviceCatalog.FailureMessage, catalog.LastError);
    }

    private static IReadOnlyList<AudioDeviceInfo> EmptyWithExit(PactlDeviceCatalog catalog)
    {
        return catalog.Inputs();
    }

    private const string Sources = "--format=json list sources";
    private const string Sinks = "--format=json list sinks";
    private const string DefaultSource = "get-default-source";
    private const string DefaultSink = "get-default-sink";

    private static string Fixture(string name)
    {
        var root = typeof(PactlDeviceCatalogTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepositoryRoot").Value!;
        return File.ReadAllText(Path.Combine(root, "tests", "MyScreenRecorder.Platform.Linux.Tests", "Fixtures", name));
    }

    private static string Key(string[] arguments) => string.Join(' ', arguments);

    private sealed class FakePactlRunner
    {
        private readonly Dictionary<string, PactlResult> _replies = new();
        public List<string[]> Calls { get; } = new();
        public Exception? Exception { get; set; }

        public FakePactlRunner Reply(string arguments, string output, int exitCode = 0)
        {
            _replies[arguments] = new PactlResult(exitCode, output);
            return this;
        }

        public PactlResult Run(string[] arguments)
        {
            Calls.Add(arguments);
            if (Exception is not null)
            {
                throw Exception;
            }
            return _replies.TryGetValue(Key(arguments), out var result) ? result : new PactlResult(99, string.Empty);
        }
    }
}
