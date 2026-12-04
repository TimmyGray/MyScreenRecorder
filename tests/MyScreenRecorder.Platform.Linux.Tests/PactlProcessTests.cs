using System;
using System.IO;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Collection(typeof(ProcessEnvironmentCollection))]
public sealed class PactlProcessTests : IDisposable
{
    private readonly DirectoryInfo _root;

    public PactlProcessTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the fake pactl is a POSIX shell script");
        _root = Directory.CreateTempSubdirectory("msr-pactl-tests-");
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Fact]
    public void Missing_pactl_returns_an_empty_list_and_the_exact_error()
    {
        using var scope = new EnvironmentScope(("PATH", _root.FullName));
        var catalog = new PactlDeviceCatalog();

        Assert.Empty(catalog.Inputs());
        Assert.Equal(PactlDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Fact]
    public void Real_process_uses_json_list_sources_and_C_locale()
    {
        var log = Path.Combine(_root.FullName, "arguments.txt");
        var pactl = Path.Combine(_root.FullName, "pactl");
        var script = "#!/bin/sh\n" +
            "printf '%s\\n' \"$LC_ALL\" \"$@\" > \"$MSR_PACTL_LOG\"\n" +
            "printf '[]'\n";
        LinuxChildProcessLauncherTests.WriteExecutable(pactl, script);
        using var scope = new EnvironmentScope(("PATH", _root.FullName), ("MSR_PACTL_LOG", log));
        var catalog = new PactlDeviceCatalog();

        Assert.Empty(catalog.Inputs());
        Assert.Null(catalog.LastError);
        Assert.Equal(new[] { "C", "--format=json", "list", "sources" }, File.ReadAllLines(log));
    }
}
