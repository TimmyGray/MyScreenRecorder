using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Collection(typeof(ProcessEnvironmentCollection))]
public sealed class OutputFolderOpenerTests : IDisposable
{
    private readonly DirectoryInfo _root;

    public OutputFolderOpenerTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "xdg-open and the fake opener are POSIX");
        _root = Directory.CreateTempSubdirectory("msr-open-tests-");
    }

    [Fact]
    public async Task Open_passes_the_folder_as_one_verbatim_argument_without_the_launcher()
    {
        var log = Path.Combine(_root.FullName, "arguments.txt");
        var folder = Path.Combine(_root.FullName, "folder with spaces and \"quotes\"");
        WriteOpener("printf '%s\\n' \"$#\" \"$1\" > \"$MSR_OPEN_LOG\"\n");
        using var scope = new EnvironmentScope(("PATH", _root.FullName), ("MSR_OPEN_LOG", log));

        OutputFolderOpener.Open(folder);
        await WaitForFile(log);

        Assert.Equal(new[] { "1", folder }, File.ReadAllLines(log));
    }

    [Fact]
    public async Task A_later_nonzero_opener_exit_is_not_observed_or_reworded()
    {
        var log = Path.Combine(_root.FullName, "started.txt");
        var finished = Path.Combine(_root.FullName, "finished.txt");
        WriteOpener("printf 'started\n' > \"$MSR_OPEN_LOG\"\n/bin/sleep 2\nprintf 'fake opener failure\n' >&2\nprintf 'done\n' > \"$MSR_OPEN_FINISHED\"\nexit 7\n");
        using var scope = new EnvironmentScope(("PATH", _root.FullName), ("MSR_OPEN_LOG", log), ("MSR_OPEN_FINISHED", finished));

        var watch = Stopwatch.StartNew();
        OutputFolderOpener.Open(_root.FullName);
        watch.Stop();
        await WaitForFile(log);
        await WaitForFile(finished);

        Assert.Equal("started\n", File.ReadAllText(log));
        Assert.Equal("done\n", File.ReadAllText(finished));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"Open waited {watch.Elapsed} for xdg-open");
    }

    [Fact]
    public void Missing_xdg_open_throws_the_Process_Start_failure_to_the_view()
    {
        using var scope = new EnvironmentScope(("PATH", _root.FullName));

        var error = Assert.Throws<Win32Exception>(() => OutputFolderOpener.Open(_root.FullName));

        Assert.Contains("xdg-open", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    private void WriteOpener(string body)
    {
        LinuxChildProcessLauncherTests.WriteExecutable(Path.Combine(_root.FullName, "xdg-open"), "#!/bin/sh\n" + body);
    }

    private static async Task WaitForFile(string path)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!File.Exists(path) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        Assert.True(File.Exists(path), "the fake xdg-open did not run within 5 s");
    }
}
