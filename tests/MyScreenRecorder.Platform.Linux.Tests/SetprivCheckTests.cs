using System;
using System.Diagnostics;
using System.IO;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class SetprivCheckTests : IDisposable
{
    private const string PdeathsigLine = "echo ' --pdeathsig keep|clear|<signame>'";
    private const string OtherLine = "echo ' --reuid <id>'";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly DirectoryInfo _dirA;
    private readonly DirectoryInfo _dirB;
    private string? _relativeDir;

    public SetprivCheckTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the setpriv check runs POSIX shell scripts");
        _dirA = Directory.CreateTempSubdirectory("msr-launcher-check-a-");
        _dirB = Directory.CreateTempSubdirectory("msr-launcher-check-b-");
    }

    public void Dispose()
    {
        _dirA.Delete(recursive: true);
        _dirB.Delete(recursive: true);
        if (_relativeDir is not null && Directory.Exists(_relativeDir))
        {
            Directory.Delete(_relativeDir, recursive: true);
        }
    }

    private static string WriteFake(string directory, string body)
    {
        var path = Path.Combine(directory, "setpriv");
        LinuxChildProcessLauncherTests.WriteExecutable(path, "#!/bin/sh\n" + body + "\n");
        return path;
    }

    private static string? Find(string? path, string shell = "/bin/sh")
    {
        return LinuxChildProcessLauncher.FindSetprivWithPdeathsig(path, shell, Timeout);
    }

    [Fact]
    public void The_real_PATH_finds_setpriv_on_this_machine()
    {
        var found = Find(Environment.GetEnvironmentVariable("PATH"));

        Assert.NotNull(found);
        Assert.True(File.Exists(found));
        Assert.Equal("setpriv", Path.GetFileName(found));
    }

    [Fact]
    public void A_setpriv_whose_help_lists_pdeathsig_and_exits_0_qualifies()
    {
        var fake = WriteFake(_dirA.FullName, PdeathsigLine + "; exit 0");

        Assert.Equal(fake, Find(_dirA.FullName));
    }

    [Fact]
    public void A_setpriv_whose_help_lacks_pdeathsig_does_not_qualify()
    {
        WriteFake(_dirA.FullName, OtherLine + "; exit 0");

        Assert.Null(Find(_dirA.FullName));
    }

    [Fact]
    public void A_setpriv_whose_help_exits_1_does_not_qualify()
    {
        WriteFake(_dirA.FullName, PdeathsigLine + "; exit 1");

        Assert.Null(Find(_dirA.FullName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/nonexistent-msr-dir")]
    public void A_PATH_without_setpriv_gives_null(string? path)
    {
        Assert.Null(Find(path));
    }

    [Fact]
    public void A_missing_shell_gives_null_even_with_setpriv_on_PATH()
    {
        Assert.Null(Find(Environment.GetEnvironmentVariable("PATH"), "/nonexistent/sh"));
    }

    [Fact]
    public void A_relative_PATH_entry_is_skipped()
    {
        var relative = "msr-rel-" + Guid.NewGuid().ToString("N");
        _relativeDir = Path.Combine(Environment.CurrentDirectory, relative);
        Directory.CreateDirectory(_relativeDir);
        WriteFake(_relativeDir, PdeathsigLine + "; exit 0");
        var fake = WriteFake(_dirA.FullName, PdeathsigLine + "; exit 0");

        Assert.Equal(fake, Find(relative + Path.PathSeparator + _dirA.FullName));
    }

    [Fact]
    public void A_help_run_that_times_out_is_killed_and_does_not_qualify()
    {
        var pidFile = Path.Combine(_dirA.FullName, "pid");
        WriteFake(_dirA.FullName, "echo $$ > '" + pidFile + "'; exec sleep 10");
        var pid = 0;
        try
        {
            var watch = Stopwatch.StartNew();
            var found = LinuxChildProcessLauncher.FindSetprivWithPdeathsig(_dirA.FullName, "/bin/sh", TimeSpan.FromMilliseconds(500));
            watch.Stop();

            Assert.Null(found);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), "the check took " + watch.Elapsed);
            Assert.True(File.Exists(pidFile), "the fake did not write its PID");
            pid = int.Parse(File.ReadAllText(pidFile).Trim());
            Assert.False(LinuxChildProcessLauncherTests.Alive(pid), "the timed-out help run " + pid + " is still alive");
        }
        finally
        {
            if (pid != 0)
            {
                LinuxChildProcessLauncherTests.KillIfNamed(pid, "sleep");
            }
        }
    }

    [Fact]
    public void The_first_qualifying_PATH_entry_wins_over_an_earlier_one_that_does_not()
    {
        WriteFake(_dirB.FullName, OtherLine + "; exit 0");
        var fake = WriteFake(_dirA.FullName, PdeathsigLine + "; exit 0");

        Assert.Equal(fake, Find(_dirB.FullName + Path.PathSeparator + _dirA.FullName));
    }

    [Fact]
    public void A_setpriv_without_execute_permission_does_not_qualify()
    {
        var fake = WriteFake(_dirA.FullName, PdeathsigLine + "; exit 0");
        File.SetUnixFileMode(fake, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        Assert.Null(Find(_dirA.FullName));
    }

    [Fact]
    public void The_help_runs_with_LC_ALL_C()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable("LC_ALL") == "C", "the test process already runs with LC_ALL=C");
        var fake = WriteFake(_dirA.FullName, "if [ \"$LC_ALL\" = C ]; then " + PdeathsigLine + "; else " + OtherLine + "; fi; exit 0");

        Assert.Equal(fake, Find(_dirA.FullName));
    }
}
