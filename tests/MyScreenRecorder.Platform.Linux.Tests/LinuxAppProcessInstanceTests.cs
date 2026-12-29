using System;
using System.Net.Sockets;
using System.IO;
using System.Diagnostics;
using System.Linq;
using MyScreenRecorder.Linux;
using MyScreenRecorder.Platform.Linux;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed partial class LinuxAppProcessTests
{
    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    [Fact]
    public async Task Occupied_instance_address_rejects_before_opening_display()
    {
        using var owner = OccupyInstanceAddress();
        var start = CreateStartInfo(environment => Set(environment, "DISPLAY", ":99"));
        using var process = System.Diagnostics.Process.Start(start)!;
        await AssertOccupiedExitAsync(process);
    }

    [Fact]
    public async Task Missing_display_takes_precedence_over_occupied_instance()
    {
        using var owner = OccupyInstanceAddress();
        await AssertExitsWithNoDisplayMessageAsync(CreateStartInfo(environment => Set(environment, "DISPLAY", null)));
    }

    [Fact]
    public async Task Occupied_instance_is_rejected_without_Avalonia_assemblies()
    {
        var copy = Path.Combine(Path.GetTempPath(), "msr-lock-no-avalonia-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyFiles(AppDirectory(), copy);
            foreach (var file in Directory.GetFiles(copy, "Avalonia*.dll")) File.Delete(file);
            using var owner = OccupyInstanceAddress();
            using var process = System.Diagnostics.Process.Start(CreateStartInfo(environment => Set(environment, "DISPLAY", ":99"), copy))!;
            await AssertOccupiedExitAsync(process);
        }
        finally { if (Directory.Exists(copy)) Directory.Delete(copy, true); }
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Real_owner_rejects_another_profile_and_releases_lock_after_exit(bool normalClose)
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo") && (!normalClose || OnPath("wmctrl")), "needs xwininfo and wmctrl for normal close");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var firstHome = Directory.CreateTempSubdirectory("msr-owner-");
        var secondHome = Directory.CreateTempSubdirectory("msr-contender-");
        Directory.CreateDirectory(Path.Combine(firstHome.FullName, ".config"));
        Directory.CreateDirectory(Path.Combine(firstHome.FullName, "Videos"));
        Directory.CreateDirectory(Path.Combine(secondHome.FullName, ".config"));
        Directory.CreateDirectory(Path.Combine(secondHome.FullName, "runtime"));
        using var owner = Process.Start(CreateStartInfo(e =>
        {
            Set(e, "HOME", firstHome.FullName);
            Set(e, "XDG_CONFIG_HOME", Path.Combine(firstHome.FullName, ".config"));
            Set(e, "XDG_SESSION_TYPE", "x11");
            Set(e, "WAYLAND_DISPLAY", null);
        }))!;
        try
        {
            var window = await WaitForOwnWindow(owner.Id);
            using var contender = Process.Start(CreateStartInfo(e =>
            {
                Set(e, "DISPLAY", ":99");
                Set(e, "HOME", secondHome.FullName);
                Set(e, "XDG_CONFIG_HOME", Path.Combine(secondHome.FullName, ".config"));
                Set(e, "XDG_RUNTIME_DIR", Path.Combine(secondHome.FullName, "runtime"));
            }))!;
            await AssertOccupiedExitAsync(contender);
            Assert.False(owner.HasExited);
            await AssertOwnedWindow(window.Id, owner.Id);
            using var runtimeOnly = Process.Start(CreateStartInfo(e =>
            {
                Set(e, "HOME", firstHome.FullName);
                Set(e, "XDG_CONFIG_HOME", Path.Combine(firstHome.FullName, ".config"));
                Set(e, "XDG_RUNTIME_DIR", Path.Combine(secondHome.FullName, "runtime"));
                Set(e, "XDG_SESSION_TYPE", "x11");
                Set(e, "WAYLAND_DISPLAY", null);
            }))!;
            await AssertOccupiedExitAsync(runtimeOnly);
            Assert.False(File.Exists(Path.Combine(firstHome.FullName, ".config", "MyScreenRecorder", "settings.json")));
            Assert.False(owner.HasExited);
            if (normalClose)
            {
                var close = await RunToolAsync("wmctrl", "-i", "-c", window.Id);
                Assert.Equal(0, close.ExitCode);
            }
            else owner.Kill();
            await owner.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            using var replacement = Process.Start(CreateStartInfo(e => Set(e, "DISPLAY", ":99")))!;
            var replacementError = replacement.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            WaitForOwnedExit(replacement);
            Assert.Contains("Could not open DISPLAY", await replacementError);
        }
        finally
        {
            if (!owner.HasExited) { owner.Kill(entireProcessTree: true); owner.WaitForExit(); }
            firstHome.Delete(true);
            secondHome.Delete(true);
        }
    }

    [Fact]
    public async Task Startup_recovers_a_marked_segment_under_the_lock_before_the_first_ffmpeg_query()
    {
        var binary = Path.Combine(AppDirectory(), "ffmpeg");
        Assert.SkipUnless(File.Exists(binary) && File.Exists("/usr/bin/setpriv"), "needs the bundled ffmpeg and /usr/bin/setpriv");
        Assert.SkipUnless(OnPath("xwininfo") && OnPath("xprop") && OnPath("wmctrl") &&
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) && (await RunXwininfoAsync("-root")).ExitCode == 0,
            "needs a reachable X11 display, xwininfo, xprop and wmctrl");
        var start = CreateStartInfo(e =>
        {
            Set(e, "XDG_SESSION_TYPE", "x11");
            Set(e, "WAYLAND_DISPLAY", null);
        });
        var home = start.Environment["HOME"]!;
        var parts = Directory.CreateDirectory(Path.Combine(home, "Videos/MyScreenRecorder/.parts/2026-12-29_01-02-03"));
        var segment = Path.Combine(parts.FullName, "seg_000.mkv");
        var log = Path.Combine(home, "launches");
        LinuxChildProcessLauncherTests.WriteExecutable(Path.Combine(home, "setpriv"), """
            #!/bin/sh
            if [ "$2" = KILL ]; then
                state=exited
                if [ -e "/proc/$FIXTURE_PID/status" ]; then state=running; fi
                for arg do last=$arg; done
                echo "$last $state" >> "$HOME/launches"
            fi
            exec /usr/bin/setpriv "$@"
            """ + "\n");
        start.Environment["PATH"] = home + ":" + start.Environment["PATH"];
        using var owner = Process.Start(new ProcessStartInfo("/bin/true") { UseShellExecute = false })!;
        owner.WaitForExit();
        var source = new ProcessStartInfo(binary)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            ArgumentList = { "-loglevel", "error", "-re", "-f", "lavfi", "-i", "testsrc2=size=128x72:rate=10", "-t", "30",
                "-c:v", "libx264", segment },
        };
        source.Environment[SegmentOwnership.Marker] = "v1:" + owner.Id;
        using var child = Process.Start(source)!;
        try
        {
            var token = TestContext.Current.CancellationToken;
            var exit = child.WaitForExitAsync(token);
            for (var i = 0; i < 100 && !child.HasExited && !File.Exists(segment); i++) await Task.Delay(50, token);
            Assert.True(File.Exists(segment));
            Assert.False(child.HasExited);
            start.Environment["FIXTURE_PID"] = child.Id.ToString();
            using (var occupied = OccupyInstanceAddress())
            using (var rejected = Process.Start(start)!) await AssertOccupiedExitAsync(rejected);
            Assert.False(child.HasExited);
            Assert.False(File.Exists(log));
            using var app = Process.Start(start)!;
            try
            {
                var window = await WaitForOwnWindow(app.Id);
                Assert.Equal(new[] { "-devices exited", "-protocols exited" }, File.ReadLines(log).Take(2));
                await exit.WaitAsync(TimeSpan.FromSeconds(2), token);
                Assert.Equal(0, child.ExitCode);
                Assert.True(new FileInfo(segment).Length > 0);
                Assert.Equal(0, (await RunToolAsync("wmctrl", "-i", "-c", window.Id)).ExitCode);
                await app.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(10), token);
                Assert.Equal(0, app.ExitCode);
            }
            finally { if (!app.HasExited) { app.Kill(entireProcessTree: true); app.WaitForExit(); } }
        }
        finally { if (!child.HasExited) { child.Kill(); child.WaitForExit(); } }
    }

    [Fact]
    public async Task Simultaneous_launches_have_exactly_one_owner()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var homes = new[] { Directory.CreateTempSubdirectory("msr-race-a-"), Directory.CreateTempSubdirectory("msr-race-b-") };
        foreach (var home in homes)
        {
            Directory.CreateDirectory(Path.Combine(home.FullName, ".config"));
            Directory.CreateDirectory(Path.Combine(home.FullName, "Videos"));
            Directory.CreateDirectory(Path.Combine(home.FullName, "runtime"));
        }
        var processes = new Process?[2];
        try
        {
            for (int i = 0; i < processes.Length; i++)
            {
                var home = homes[i];
                processes[i] = Process.Start(CreateStartInfo(e =>
                {
                    Set(e, "HOME", home.FullName);
                    Set(e, "XDG_CONFIG_HOME", Path.Combine(home.FullName, ".config"));
                    Set(e, "XDG_RUNTIME_DIR", Path.Combine(home.FullName, "runtime"));
                    Set(e, "XDG_SESSION_TYPE", "x11");
                    Set(e, "WAYLAND_DISPLAY", null);
                }))!;
            }
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < deadline && processes.Count(p => p!.HasExited) == 0)
                await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.Equal(1, processes.Count(p => p!.HasExited));
            var loser = processes.Single(p => p!.HasExited)!;
            var winner = processes.Single(p => !p!.HasExited)!;
            await AssertOccupiedExitAsync(loser);
            var window = await WaitForOwnWindow(winner.Id);
            await AssertOwnedWindow(window.Id, winner.Id);
            Assert.False(winner.HasExited);
        }
        finally
        {
            foreach (var process in processes)
            {
                if (process is null) continue;
                if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(); }
                process.Dispose();
            }
            foreach (var home in homes) home.Delete(true);
        }
    }

    [Fact]
    public void Exec_child_does_not_inherit_the_instance_socket()
    {
        Assert.SkipUnless(File.Exists("/bin/sleep"), "needs /bin/sleep");
        using var owner = MyScreenRecorder.Platform.Linux.LinuxInstanceLock.Acquire();
        using var child = Process.Start(new ProcessStartInfo("/bin/sleep", "30") { UseShellExecute = false })!;
        try
        {
            owner.Dispose();
            using var replacement = MyScreenRecorder.Platform.Linux.LinuxInstanceLock.Acquire();
            Assert.False(child.HasExited);
        }
        finally
        {
            if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
        }
    }

    [Fact]
    public void Operational_acquisition_failure_reports_cause_and_never_starts_ui()
    {
        using var stderr = new StringWriter();
        bool started = false;
        int result = Program.Run(new SessionCheckResult(SessionKind.X11, null), Array.Empty<string>(),
            () => throw new InvalidOperationException("bind denied"),
            (_, _) => { started = true; return 0; }, stderr);
        Assert.Equal(1, result);
        Assert.Equal("ERROR: Could not acquire MyScreenRecorder instance lock: bind denied" + Environment.NewLine, stderr.ToString());
        Assert.False(started);
    }

    [Fact]
    public async Task Separate_process_session_and_runtime_directory_do_not_bypass_owner()
    {
        Assert.SkipUnless(OnPath("setsid"), "needs setsid on PATH");
        var runtime = Directory.CreateTempSubdirectory("msr-lock-runtime-");
        try
        {
            using var owner = OccupyInstanceAddress();
            var start = CreateStartInfo(environment =>
            {
                Set(environment, "DISPLAY", ":99");
                Set(environment, "XDG_RUNTIME_DIR", runtime.FullName);
            });
            var app = start.FileName;
            start.FileName = "setsid";
            start.ArgumentList.Insert(0, app);
            start.ArgumentList.Insert(0, "--wait");
            using var contender = Process.Start(start)!;
            try
            {
                await AssertOccupiedExitAsync(contender);
            }
            finally { if (!contender.HasExited) { contender.Kill(entireProcessTree: true); contender.WaitForExit(); } }
        }
        finally { runtime.Delete(true); }
    }

    private static Socket OccupyInstanceAddress()
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
        try
        {
            var uid = GetEffectiveUserId().ToString(System.Globalization.CultureInfo.InvariantCulture);
            socket.Bind(new UnixDomainSocketEndPoint("\0MyScreenRecorder." + uid));
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task AssertOccupiedExitAsync(Process process)
    {
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        WaitForOwnedExit(process);
        Assert.Equal(1, process.ExitCode);
        Assert.Equal("ERROR: MyScreenRecorder instance lock is already in use.\n", await stderr);
        Assert.Equal(string.Empty, await stdout);
    }

    private static void WaitForOwnedExit(Process process)
    {
        bool exited = process.WaitForExit(TimeSpan.FromSeconds(30));
        if (!exited)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            process.WaitForExit();
        }
        Assert.True(exited, "the owned process did not exit within 30 seconds");
    }
}
