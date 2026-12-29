using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxChildProcessLauncherTests
{
    private const string Script = "p=$1; shift; \"$p\" --pdeathsig TERM -- \"$@\"; exit $?";

    public LinuxChildProcessLauncherTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the launcher starts setpriv and /bin/sh");
    }

    private static Process Sleep(string seconds = "30")
    {
        var start = new ProcessStartInfo("/bin/sleep") { UseShellExecute = false };
        start.ArgumentList.Add(seconds);
        return new Process { StartInfo = start };
    }

    [Fact]
    public void OptedInLauncherMarksOnlySegmentWithoutChangingArguments()
    {
        var launcher = new LinuxChildProcessLauncher(null);
        launcher.EnableSegmentOwnership("/tmp/output", "/bin/sh");
        var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
        start.Environment[SegmentOwnership.Marker] = "old";
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("printf '%s\\n%s' \"$MSR_SEGMENT_OWNER\" \"$1\"");
        start.ArgumentList.Add("sh");
        start.ArgumentList.Add("/tmp/output/.parts/2026-12-29_01-02-03/seg_000.mkv");
        using var process = new Process { StartInfo = start };
        launcher.Start(process);
        var output = process.StandardOutput.ReadToEnd().Split('\n');
        Assert.True(process.WaitForExit(5000));
        Assert.Equal("v1:" + Environment.ProcessId, output[0]);
        Assert.Equal("/tmp/output/.parts/2026-12-29_01-02-03/seg_000.mkv", output[1]);
    }

    private static Process Shell(string script)
    {
        var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(script);
        return new Process { StartInfo = start };
    }

    private static LinuxChildProcessLauncher Wrapped()
    {
        var launcher = LinuxChildProcessLauncher.Create();
        Assert.True(launcher.UsesParentDeathSignal, "setpriv with --pdeathsig not found on PATH");
        return launcher;
    }

    internal static bool Alive(int pid)
    {
        try
        {
            var stat = File.ReadAllText($"/proc/{pid}/stat");
            var state = stat[stat.LastIndexOf(')') + 2];
            return state != 'Z' && state != 'X';
        }
        catch (IOException)
        {
            return false;
        }
    }

    internal static int[] Children(int pid)
    {
        return File.ReadAllText($"/proc/{pid}/task/{pid}/children").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
    }

    internal static string Comm(int pid)
    {
        return File.ReadAllText($"/proc/{pid}/comm").Trim();
    }

    internal static bool WaitGone(int pid, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            if (!Alive(pid))
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return !Alive(pid);
    }

    internal static int WaitForProcessNamed(int pid, string comm)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            try
            {
                if (Comm(pid) == comm)
                {
                    return pid;
                }

                foreach (var child in Children(pid))
                {
                    if (Comm(child) == comm)
                    {
                        return child;
                    }
                }
            }
            catch (IOException)
            {
            }

            Thread.Sleep(10);
        }

        Assert.Fail($"no process named {comm} at or below {pid} within 5 s");
        return 0;
    }

    internal static void WriteExecutable(string path, string text)
    {
        // A child forked by a parallel test inherits this process's open write handle until it execs, and exec of the script then fails with ETXTBSY; cp keeps the write handle in its own process.
        var source = path + ".src";
        File.WriteAllText(source, text);
        using (var copy = Process.Start(new ProcessStartInfo("/bin/cp") { UseShellExecute = false, ArgumentList = { source, path } })!)
        {
            copy.WaitForExit();
            Assert.Equal(0, copy.ExitCode);
        }

        File.Delete(source);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    internal static void KillIfNamed(int pid, string comm)
    {
        try
        {
            if (Alive(pid) && Comm(pid) == comm)
            {
                using var process = Process.GetProcessById(pid);
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or InvalidOperationException or Win32Exception)
        {
        }
    }

    private static void KillAndWait(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }
        catch (InvalidOperationException)
        {
        }
    }

    [Fact]
    public void Wrapped_start_rewrites_the_start_info_to_the_setpriv_shell_shim()
    {
        var setpriv = LinuxChildProcessLauncher.FindSetprivWithPdeathsig(Environment.GetEnvironmentVariable("PATH"), "/bin/sh", TimeSpan.FromSeconds(5));
        Assert.NotNull(setpriv);
        var launcher = new LinuxChildProcessLauncher(setpriv);
        using var process = Sleep();
        process.StartInfo.Environment.Remove("LC_ALL");
        try
        {
            launcher.Start(process);
            Assert.Equal(setpriv, process.StartInfo.FileName);
            Assert.Equal(new[] { "--pdeathsig", "KILL", "--", "/bin/sh", "-c", Script, "sh", setpriv!, "/bin/sleep", "30" }, process.StartInfo.ArgumentList.ToArray());
            Assert.False(process.StartInfo.Environment.ContainsKey("LC_ALL"), "the launcher set LC_ALL in the child's environment");
        }
        finally
        {
            KillAndWait(process);
        }
    }

    [Fact]
    public void A_child_started_from_a_thread_that_ends_stays_alive()
    {
        var launcher = Wrapped();
        using var process = Sleep();
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                launcher.Start(process);
                Thread.Sleep(500);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        thread.Start();
        thread.Join();
        try
        {
            Assert.Null(error);
            Thread.Sleep(2000);
            Assert.True(Alive(process.Id), "shim died");
            var children = Children(process.Id);
            Assert.Single(children);
            Assert.Equal("sleep", Comm(children[0]));
            Assert.True(Alive(children[0]), "sleep died");
        }
        finally
        {
            KillAndWait(process);
        }
    }

    [Fact]
    public void The_wrapped_process_is_the_shell_and_Kill_of_the_tree_ends_its_child()
    {
        var launcher = Wrapped();
        using var process = Sleep();
        var sleep = 0;
        try
        {
            launcher.Start(process);
            sleep = WaitForProcessNamed(process.Id, "sleep");
            Assert.Equal("sh", Comm(process.Id));
            Assert.Equal(new[] { sleep }, Children(process.Id));

            process.Kill(entireProcessTree: true);

            Assert.True(process.WaitForExit(2000), "the shell is alive 2 s after Kill");
            Assert.True(WaitGone(sleep, TimeSpan.FromSeconds(2)), "sleep is alive 2 s after Kill");
        }
        finally
        {
            KillAndWait(process);
            if (sleep != 0)
            {
                KillIfNamed(sleep, "sleep");
            }
        }
    }

    [Fact]
    public void Standard_input_reaches_the_child_and_its_exit_code_is_the_process_exit_code()
    {
        var launcher = Wrapped();
        using var process = Shell("read -r line; [ \"$line\" = q ] && exit 7; exit 1");
        process.StartInfo.RedirectStandardInput = true;
        try
        {
            launcher.Start(process);
            process.StandardInput.Write("q\n");
            process.StandardInput.Flush();

            Assert.True(process.WaitForExit(5000), "the child did not exit within 5 s after q");
            Assert.Equal(7, process.ExitCode);
        }
        finally
        {
            KillAndWait(process);
        }
    }

    [Fact]
    public void A_missing_rooted_file_starts_setpriv_which_exits_127_with_its_message()
    {
        var launcher = Wrapped();
        using var process = new Process { StartInfo = new ProcessStartInfo("/nonexistent/ffmpeg") { UseShellExecute = false, RedirectStandardError = true } };
        process.StartInfo.Environment["LC_ALL"] = "C";
        try
        {
            launcher.Start(process);
            var stderr = process.StandardError.ReadToEnd();

            Assert.True(process.WaitForExit(5000), "setpriv did not exit within 5 s");
            Assert.Equal(127, process.ExitCode);
            Assert.Equal("setpriv: failed to execute /nonexistent/ffmpeg: No such file or directory\n", stderr);
        }
        finally
        {
            KillAndWait(process);
        }
    }

    [Fact]
    public void Fallback_starts_unwrapped_and_KillUnwrapped_kills_the_tree()
    {
        var launcher = new LinuxChildProcessLauncher(null);
        using var process = Shell("/bin/sleep 30 & wait");
        var grandchild = 0;
        try
        {
            launcher.Start(process);
            Assert.Equal("/bin/sh", process.StartInfo.FileName);
            Assert.Equal(new[] { "-c", "/bin/sleep 30 & wait" }, process.StartInfo.ArgumentList.ToArray());
            grandchild = WaitForProcessNamed(process.Id, "sleep");
            Assert.NotEqual(process.Id, grandchild);

            launcher.KillUnwrapped();

            Assert.True(process.WaitForExit(2000), "the shell is alive 2 s after KillUnwrapped");
            Assert.True(WaitGone(grandchild, TimeSpan.FromSeconds(2)), "the grandchild sleep is alive 2 s after KillUnwrapped");
        }
        finally
        {
            KillAndWait(process);
            if (grandchild != 0)
            {
                KillIfNamed(grandchild, "sleep");
            }
        }
    }

    [Fact]
    public void Arguments_reach_the_wrapped_child_verbatim_with_an_empty_PATH()
    {
        var arguments = new[] { "a b", "", "q'\"", "$HOME", "x\ny", "-x", "--", "*", "back\\slash", "ünï€😀", "  lead", "tab\there", "--pdeathsig", ";exit 3", "`id`", "$(id)" };
        var launcher = Wrapped();
        var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("printf '%s\\0' \"$@\"");
        start.ArgumentList.Add("sh");
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["PATH"] = string.Empty;
        using var process = new Process { StartInfo = start };
        try
        {
            launcher.Start(process);
            var output = process.StandardOutput.ReadToEnd();

            Assert.True(process.WaitForExit(5000), "the child did not exit within 5 s");
            Assert.Equal(0, process.ExitCode);
            Assert.EndsWith("\0", output);
            Assert.Equal(arguments, output.Split('\0')[..^1]);
        }
        finally
        {
            KillAndWait(process);
        }
    }

    [Fact]
    public void Fallback_prunes_exited_and_disposed_entries_on_each_start()
    {
        var launcher = new LinuxChildProcessLauncher(null);
        using var exited = Sleep("0.1");
        var disposed = Sleep();
        using var running = Sleep();
        try
        {
            launcher.Start(exited);
            Assert.True(exited.WaitForExit(5000));
            launcher.Start(disposed);
            disposed.Kill();
            disposed.WaitForExit();
            disposed.Dispose();

            launcher.Start(running);

            Assert.Equal(1, launcher.TrackedCount);
        }
        finally
        {
            KillAndWait(running);
            disposed.Dispose();
        }
    }

    [Fact]
    public void A_start_that_fails_throws_the_Process_Start_exception_and_the_next_start_works()
    {
        var launcher = new LinuxChildProcessLauncher("/nonexistent/setpriv");
        using var first = Sleep();
        var error = Assert.Throws<Win32Exception>(() => launcher.Start(first));
        Assert.Equal(2, error.NativeErrorCode);
        var fallback = new LinuxChildProcessLauncher(null);
        using var missing = new Process { StartInfo = new ProcessStartInfo("/nonexistent/x") { UseShellExecute = false } };
        Assert.Equal(2, Assert.Throws<Win32Exception>(() => fallback.Start(missing)).NativeErrorCode);
        Assert.Equal(0, fallback.TrackedCount);
        using var second = Sleep();
        try
        {
            fallback.Start(second);
            Assert.True(Alive(second.Id));
        }
        finally
        {
            KillAndWait(second);
        }
    }

    [Theory]
    [InlineData("shell")]
    [InlineData("arguments")]
    [InlineData("bare")]
    [InlineData("relative")]
    public void Start_infos_that_cannot_be_wrapped_throw_before_anything_starts(string kind)
    {
        foreach (var launcher in new[] { LinuxChildProcessLauncher.Create(), new LinuxChildProcessLauncher(null) })
        {
            var start = new ProcessStartInfo("/bin/sleep") { UseShellExecute = false };
            switch (kind)
            {
                case "shell": start.UseShellExecute = true; start.ArgumentList.Add("30"); break;
                case "arguments": start.Arguments = "30"; break;
                case "bare": start.FileName = "sleep"; start.ArgumentList.Add("30"); break;
                case "relative": start.FileName = "./sleep"; start.ArgumentList.Add("30"); break;
            }

            var before = start.FileName;
            using var process = new Process { StartInfo = start };
            try
            {
                Assert.Throws<ArgumentException>(() => launcher.Start(process));
                Assert.Throws<InvalidOperationException>(() => process.Id);
                Assert.Equal(before, process.StartInfo.FileName);
            }
            finally
            {
                KillAndWait(process);
            }
        }
    }

    [Fact]
    public void Eight_threads_that_start_at_once_each_get_a_started_process()
    {
        var launcher = Wrapped();
        const int count = 8;
        var processes = Enumerable.Range(0, count).Select(_ => Sleep()).ToArray();
        var aliveAfterStart = new ConcurrentBag<(int Id, bool Alive)>();
        var errors = new ConcurrentBag<Exception>();
        using var barrier = new Barrier(count);
        var threads = processes.Select(process => new Thread(() =>
        {
            try
            {
                barrier.SignalAndWait();
                launcher.Start(process);
                aliveAfterStart.Add((process.Id, Alive(process.Id)));
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        })).ToArray();
        try
        {
            foreach (var thread in threads)
            {
                thread.Start();
            }

            foreach (var thread in threads)
            {
                Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "a Start did not return within 30 s");
            }

            Assert.Empty(errors);
            Assert.Equal(count, aliveAfterStart.Select(entry => entry.Id).Distinct().Count());
            Assert.All(aliveAfterStart, entry => Assert.True(entry.Alive, "process " + entry.Id + " was not alive right after Start"));
        }
        finally
        {
            foreach (var process in processes)
            {
                KillAndWait(process);
                process.Dispose();
            }
        }
    }

    [Fact]
    public void UsesParentDeathSignal_is_true_on_this_machine_and_false_for_the_fallback()
    {
        Assert.True(LinuxChildProcessLauncher.Create().UsesParentDeathSignal);
        Assert.False(new LinuxChildProcessLauncher(null).UsesParentDeathSignal);
    }

    [Fact]
    public void SetprivMissingWarning_is_the_architecture_text()
    {
        Assert.Equal("WARNING: setpriv not found; ffmpeg may outlive a crash", LinuxChildProcessLauncher.SetprivMissingWarning);
    }
}
