using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using MyScreenRecorder.Audio;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PulseDeviceCatalogTests
{
    [Fact]
    public void Fixtures_preserve_order_labels_and_defaults()
    {
        var fake = new Fake
        {
            SourceRows = Sources(),
            SinkRows = Sinks(),
            Server = new(Fixture("default-source.txt").Trim(), Fixture("default-sink.txt").Trim())
        };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Equal(new[] {
            new AudioDeviceInfo("alsa_input.usb-Generic_FULL_HD_1080P_Webcam_200901010001-02.analog-stereo", "FULL HD 1080P Webcam Analog Stereo"),
            new AudioDeviceInfo("alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo", "UMC204HD 192k Analog Stereo") }, catalog.Inputs());
        Assert.Equal(new[] {
            new AudioDeviceInfo("alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40.monitor", "UMC204HD 192k Analog Surround 4.0"),
            new AudioDeviceInfo("Recording.monitor", "Recording"),
            new AudioDeviceInfo("alsa_output.pci-0000_01_00.1.hdmi-stereo.monitor", "HDA NVidia Digital Stereo (HDMI)"),
            new AudioDeviceInfo("combined.monitor", "Combined") }, catalog.Outputs());
        Assert.Equal("alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo", catalog.DefaultInputId());
        Assert.Equal("alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40.monitor", catalog.DefaultOutputId());
        Assert.Null(catalog.LastError);
        Assert.Equal(4, fake.Disposals);
    }

    [Fact]
    public void Mapping_skips_incomplete_and_monitor_sources_and_preserves_custom_monitor()
    {
        var fake = new Fake
        {
            SourceRows = new[]
            {
                new PulseSource("a", "A", "sound", uint.MaxValue),
                new PulseSource("b", "B", "sound", 0),
                new PulseSource("c", "C", "monitor", uint.MaxValue),
                new PulseSource(null, "D", "sound", uint.MaxValue)
            },
            SinkRows = new[]
            {
                new PulseSink("sink", "Sink", "custom"),
                new PulseSink("bad", "Bad", null)
            },
            Server = new("a", "sink")
        };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Equal(new[] { new AudioDeviceInfo("a", "A") }, catalog.Inputs());
        Assert.Equal(new[] { new AudioDeviceInfo("custom", "Sink") }, catalog.Outputs());
        Assert.Equal("custom", catalog.DefaultOutputId());
        Assert.Null(catalog.LastError);
    }

    [Fact]
    public void Failed_query_sets_sticky_error_and_later_empty_success_is_valid()
    {
        var fake = new Fake { Fail = true };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Empty(catalog.Inputs());
        Assert.Equal("ERROR: PulseAudio device discovery failed", catalog.LastError);
        fake.Fail = false;
        Assert.Empty(catalog.Outputs());
        Assert.Equal(PulseDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("SINK")]
    [InlineData("missing")]
    public void Missing_or_unmatched_default_sink_fails(string? name)
    {
        var fake = new Fake
        {
            Server = new(null, name),
            SinkRows = new[] { new PulseSink("sink", "Sink", "monitor") }
        };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Null(catalog.DefaultOutputId());
        Assert.Equal(PulseDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Fact]
    public void Ambiguous_default_sink_fails()
    {
        var fake = new Fake
        {
            Server = new("", "sink"),
            SinkRows = new[] { new PulseSink("sink", "A", "one"), new PulseSink("sink", "B", "two") }
        };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Null(catalog.DefaultOutputId());
        Assert.Equal(PulseDeviceCatalog.FailureMessage, catalog.LastError);
        Assert.Null(catalog.DefaultInputId());
    }

    [Theory]
    [InlineData(null, "description", "sound")]
    [InlineData("", "description", "sound")]
    [InlineData("name", null, "sound")]
    [InlineData("name", "", "sound")]
    [InlineData("name", "description", null)]
    [InlineData("name", "description", "")]
    public void Incomplete_source_is_omitted(string? name, string? description, string? deviceClass)
    {
        var fake = new Fake
        {
            SourceRows = new[]
            {
                new PulseSource(name, description, deviceClass, uint.MaxValue),
                new PulseSource("valid", "Valid", "sound", uint.MaxValue)
            }
        };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Equal("valid", Assert.Single(catalog.Inputs()).Id);
        Assert.Null(catalog.LastError);
    }

    [Theory]
    [InlineData(null, "description", "monitor")]
    [InlineData("", "description", "monitor")]
    [InlineData("sink", null, "monitor")]
    [InlineData("sink", "", "monitor")]
    [InlineData("sink", "description", null)]
    [InlineData("sink", "description", "")]
    public void Incomplete_sink_is_omitted(string? name, string? description, string? monitor)
    {
        var fake = new Fake
        {
            SinkRows = new[]
            {
                new PulseSink(name, description, monitor),
                new PulseSink("valid", "Valid label", "custom.monitor")
            }
        };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Equal(new AudioDeviceInfo("custom.monitor", "Valid label"), Assert.Single(catalog.Outputs()));
        Assert.Null(catalog.LastError);
    }

    [Fact]
    public void Empty_results_are_successful_and_default_source_need_not_be_in_list()
    {
        var fake = new Fake { Server = new("monitor.source", "sink") };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Empty(catalog.Inputs());
        Assert.Empty(catalog.Outputs());
        Assert.Equal("monitor.source", catalog.DefaultInputId());
        Assert.Null(catalog.LastError);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Blank_default_input_is_a_failure(string? name)
    {
        var catalog = new PulseDeviceCatalog(() => new Fake { Server = new(name, "sink") });
        Assert.Null(catalog.DefaultInputId());
        Assert.Equal(PulseDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Fact]
    public void Sink_failure_after_server_and_later_nonempty_success_keeps_error()
    {
        var fake = new Fake { Server = new("mic", "sink"), FailSinks = true };
        var catalog = new PulseDeviceCatalog(() => fake);
        Assert.Null(catalog.DefaultOutputId());
        fake.FailSinks = false;
        fake.SinkRows = new[] { new PulseSink("sink", "Sink", "custom") };
        Assert.Equal("custom", catalog.DefaultOutputId());
        Assert.Equal(PulseDeviceCatalog.FailureMessage, catalog.LastError);
    }

    private static string Fixture(string name)
    {
        var root = typeof(PulseDeviceCatalogTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepositoryRoot").Value!;
        return File.ReadAllText(Path.Combine(root, "tests", "MyScreenRecorder.Platform.Linux.Tests", "Fixtures", name));
    }
    private static string? Field(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static PulseSource[] Sources()
    {
        using var document = JsonDocument.Parse(Fixture("pactl-sources.json"));
        return document.RootElement.EnumerateArray().Select(source => new PulseSource(
            Field(source, "name"),
            Field(source, "description"),
            source.TryGetProperty("properties", out var properties) ? Field(properties, "device.class") : null,
            string.IsNullOrEmpty(Field(source, "monitor_source")) ? uint.MaxValue : 0)).ToArray();
    }

    private static PulseSink[] Sinks()
    {
        using var document = JsonDocument.Parse(Fixture("pactl-sinks.json"));
        return document.RootElement.EnumerateArray().Select(sink => new PulseSink(
            Field(sink, "name"), Field(sink, "description"), Field(sink, "monitor_source"))).ToArray();
    }
    private sealed class Fake : IPulseIntrospection
    {
        public IReadOnlyList<PulseSource> SourceRows = Array.Empty<PulseSource>();
        public IReadOnlyList<PulseSink> SinkRows = Array.Empty<PulseSink>();
        public PulseServer Server = new(null, null);
        public bool Fail;
        public bool FailSinks;
        public int Disposals;
        public IReadOnlyList<PulseSource> Sources() => Fail ? throw new IOException() : SourceRows;
        public IReadOnlyList<PulseSink> Sinks() => Fail || FailSinks ? throw new IOException() : SinkRows;
        public PulseServer ServerInfo() => Fail ? throw new IOException() : Server;
        public void Dispose() => Disposals++;
    }
}
