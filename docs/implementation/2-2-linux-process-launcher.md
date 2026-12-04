# Story 2.2: Linux process launcher

Status: done

## Story

As the maintainer of MyScreenRecorder,
I want a `LinuxChildProcessLauncher` in `MyScreenRecorder.Platform.Linux` that starts every child process on one long-lived thread under a parent-death signal (and falls back to a kill on normal exit when `setpriv` is missing),
so that no ffmpeg outlives the Linux app (NFR2) while a segment that was recording when the app was killed still ends as a valid MKV, and the recording pipeline in Core can use the launcher through `IChildProcessLauncher` unchanged.

<!-- Track: Linux — Covers: NFR2 (NFR4 for the new code) — Decisions: D7, D9, D10; architecture §3.2, §5.1 (amended 2026-11-18 and 2026-11-19 by this planning step) — Windows smoke: NOT required (no file under src/MyScreenRecorder/ or src/MyScreenRecorder.Core/ changes) — Linux smoke: none of L1-L13 applies yet (L7/L8 need the 3-1 window; AC2 is the automated L8) -->

## Decision Record

Decisions D1–D11 of the architecture document are not reopened here. The entries below are the decisions this story adds; the reviewer may challenge any of them before development starts. Every probe named here was run during planning on the dev machine (Mint 22.3, kernel 6.8.0-149, glibc 2.39, X11 `DISPLAY=:0`, .NET SDK 10.0.403 in `~/.dotnet`, runtime 10.0.14, util-linux 2.39.3 `setpriv`, dash 0.5.12 as `/bin/sh`, ffmpeg 7.0.2 johnvansickle static) in the session scratchpad: a probe console app, a C signal counter and a copy of the repository with a reference implementation (51 Linux tests pass, solution 342 non-integration tests at the time of the probe, 0 warnings). The repository was not modified except the documents listed in the File List.

- 2026-11-18: 1-2 and 2-1 are done and merged (`4cf04a1`, merge of PR #6), so 2-2 is unblocked (epic: needs 1-2, 2-1). The branch `feat/linux-2-2-linux-process-launcher` exists, created with `--no-track` from `origin/main` at `4cf04a1` (no upstream). Two uncommitted edits exist before this story starts and are not part of it: `docs/implementation/2-1-linux-projects-skeleton.md` (status done) and `docs/implementation/sprint-status.yaml` (2-1 done). Keep them.
- 2026-11-18: **No Windows smoke, no Core change.** The launcher implements the existing Core interface `IChildProcessLauncher` (`src/MyScreenRecorder.Core/Platform/IChildProcessLauncher.cs`) without changing it; `SegmentWriter`, `RecordingSession` and `PlatformServices` are not touched. Nothing under `src/MyScreenRecorder/`, `src/MyScreenRecorder.Core/`, `tests/MyScreenRecorder.Core.Tests/` or `src/MyScreenRecorder.Linux/` changes (AC7). If a Core change turns out to be needed: stop and ask (it would need the user's Windows smoke).
- 2026-11-19 (**decided by the user**, asked by the orchestrator): **Wrap form = the `/bin/sh` shim:** `setpriv --pdeathsig KILL -- /bin/sh -c 'p=$1; shift; "$p" --pdeathsig TERM -- "$@"; exit $?' sh <setpriv path> <file> <args>`. Reason: architecture §5.1's direct form `setpriv --pdeathsig TERM -- <file> <args>` does not leave a valid MKV after `kill -9` of the app: the dying multithreaded app sends the parent-death signal again each time the child is reparented to another of its threads (1–9 `SIGTERM`s in 32 runs, 28 with two or more, probe log 7), and ffmpeg aborts its trailer at the second signal and hard-exits at the fourth (probe log 8); with a 32-thread host the segment was 0 bytes in 5 of 5 runs (the idle Linux app has 19 threads, probe log 9). The single-threaded shell is killed with the app and its one death sends exactly one `SIGTERM` to ffmpeg (16 of 16 counter runs; valid MKV 11 of 11; ffmpeg gone 186–236 ms after the `SIGKILL`). Accepted costs: `Process.Id` is the shell's PID (no caller reads it; `Kill(entireProcessTree: true)` reaches ffmpeg, probe log 12); one extra `sh` per child; `/bin/sh` is a runtime dependency (checked at startup like `setpriv`; README list in 4-1). Rejected: keep the direct form and weaken AC2/Linux smoke L8 to "no ffmpeg left within 1 s" (the segment being recorded is lost, often 0 bytes, while L8 says it plays); `--pdeathsig KILL` directly (never a valid segment; already rejected in §5.1, measured 0 bytes). Architecture §5.1 now states this form (amendment 2026-11-19).
- 2026-11-19 (**decided by the user**): **A fourth Linux project, `tests/MyScreenRecorder.Platform.Linux.TestHost`** (console, `net10.0`, references Platform.Linux only; built by the Linux test project through `<ProjectReference … ReferenceOutputAssembly="false" />`, the 2-1 pattern for the Linux app; never published). Reason: AC1–AC3 need a process that owns a launcher and can be killed or can exit while the test watches its children; the xunit host cannot be killed, and its own thread pool keeps threads busy, so a 30 s pool-retirement test inside it lets the bug survive (probe log 3). 2-1 rejected a fourth project only because there the app itself was the black box; the launcher has no host before 3-1. Rejected: a hidden test switch in the shipped Linux app (test code in the product); a file-based `dotnet run app.cs` per test (a nested build per test, 5–10 s, rejected in 2-1 for the same reason, and `dotnet` is not on the test host's `PATH`). Architecture §3.2 has the row (amendment 2026-11-19).
- 2026-11-19 (**decided by the user**, download approved): **ffmpeg for the tests = the BtbN `linux64-gpl` build, pinned and checksum-verified, in `tools/linux/` (gitignored, `.gitignore:4`).** Pin: release tag `autobuild-2026-10-31-12-59` (month-end autobuild, published 2026-10-31T12:59:47Z, not a prerelease; BtbN keeps month-end tags two years, architecture §5.10), asset `ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz` (153 175 100 bytes; FFmpeg release branch 9.0, the same family as architecture §6's probed `n9.0.2-37-gae19868753-20261028`), sha256 `73e29a56974ae5a651133a04584c7483b21afe941e17dc91d79814a758b608d3`. Task 1 has the commands. This pin is for the 2-2 tests only (H2 needs `lavfi`, `testsrc2`, `libx264`, matroska); story 4-1 owns the build pin and may reuse this one. Rejected: a symlink to the ffmpeg-static 7.0.2 binary in the user's `video-converter` project (another project's `node_modules`; not the binary family the app ships); `sudo apt install ffmpeg` (changes the machine; distro build, not the shipped family).
- 2026-11-18: **Contract kept from 1-2 (architecture §4, interface docstring):** `Start` throws only when nothing was started; after the start nothing is thrown. In this launcher everything that can fail before the start (validation, the rewrite) happens before `Process.Start`, and the only work after it is adding the process to the fallback list, which cannot throw (`HasEnded` catches what `HasExited` throws on a disposed `Process`). So the after-start part needs no `try`: a `try` there would be a guard no input reaches (global rule). `SegmentWriter.StartAsync` (`SegmentWriter.cs:95-106`) and `RecordingSession.FinalizeAsync` (`RecordingSession.cs:371-373`) dispose without killing when `Start` throws.
- 2026-11-18: **The dedicated spawn thread (architecture §5.1).** One background thread per launcher instance (`Name = "msr-process-spawn"`, `IsBackground = true`), started in the constructor, never stopped: the launcher has no `Dispose`, because a spawn thread that ends sends the parent-death signal to every child it started. A `BlockingCollection<(Process, TaskCompletionSource)>` carries the work; the caller blocks on the task (`GetAwaiter().GetResult()` rethrows the original exception object with its type and `NativeErrorCode`); the loop catches every exception of `Process.Start` and hands it to the caller, so the thread never ends. `Start` therefore returns only after `Process.Start` has returned (`Process.Id` is available). Probe log 2: `Process.Start` forks with `vfork()` on the calling thread (`strace`), so the spawn thread is the parent thread of every child. Per-process limit: one spawn thread per launcher; the composition root (3-1) creates exactly one launcher at startup. Rejected: starting on the calling thread (a pool thread retires after 20 s idle and takes the child with it, probe log 3); `Task.Factory.StartNew(LongRunning)` per call (a new thread per start, which ends).
- 2026-11-18: **Wrap form details** (form decided 2026-11-19, above): `FileName = <setpriv path>`, `ArgumentList = --pdeathsig, KILL, --, /bin/sh, -c, p=$1; shift; "$p" --pdeathsig TERM -- "$@"; exit $?, sh, <setpriv path>, <original FileName>, <original arguments...>`. The inner `setpriv` is called by its absolute path (`$1`), so the child's `PATH` does not matter. `; exit $?` keeps the shell alive as the parent: without it bash 5.2 (`/bin/sh` on distros that use bash) execs the last command and the shim disappears (probe log 11: `bash -c` without `exit $?` → the process is `sleep`, no shell; with it → `bash` with one child; dash 0.5.12 keeps the shell either way). `KILL` for the shell: it must die at the first signal whatever its signal dispositions; `TERM` for ffmpeg: one `TERM` gives a valid MKV (probe log 8). Environment, working directory, stdin/stdout/stderr pass through `setpriv`, `sh` and `setpriv` to ffmpeg; the exit code of ffmpeg is the exit code of the process (probe log 12: `q` → 0, bad option → 8, the `Exited` event fires, `-progress pipe:1` output arrives). Arguments arrive verbatim (spaces, quotes, `$`, newline, empty string, leading `-`, `*`; probe log 16). Two shell side effects (probe log 16): the shell adds `PWD` to the child's environment (bash also `SHLVL` and `_`), and dash drops variables whose names are not shell identifiers (`B-C=2`); every variable ffmpeg and the platform use (`PATH`, `DISPLAY`, `XDG_*`, `PULSE_*`) is a valid identifier. When the child dies from a signal while the shell lives, dash writes the signal name (`Terminated`, `Segmentation fault (core dumped)`) to the child's stderr, i.e. into `ffmpeg.log`.
- 2026-11-18: **What the wrap changes for callers (failure mode; global rule on changed failure behaviour).** With the wrap, a `FileName` that does not exist or is not executable no longer makes `Start` throw: `setpriv` starts, prints `setpriv: failed to execute <file>: No such file or directory` (or `Permission denied`) to the child's stderr and exits 127 (or 126) (probe log 5). Where it ends: `SegmentWriter.StartAsync` without audio → `StartAsync` succeeds, the `Exited` handler raises `Faulted("ERROR: see ffmpeg.log")` → `RecordingSession.OnSegmentFaulted` sets `LastError = "ERROR: see ffmpeg.log"` and raises its `Faulted` (`RecordingSession.cs:298-312`) → `RecorderController` status = that text (`_onFaulted`, `RecorderController.cs:103-108`); the setpriv line is in `ffmpeg.log`. (`OnSegmentFaulted` drops a fault raised before the session state is `Recording` (`RecordingSession.cs:300`; `SegmentWriter.cs:147` raises synchronously inside `StartAsync`); the failed wrapped start's `Exited` event arrives about 1.5 ms after `Start` returns (probe log 16), after the synchronous no-audio start path has set `Recording`; this pre-existing Core race applies to every early ffmpeg exit and is out of scope.) With audio → `InvalidOperationException("ffmpeg exited before the audio pipe was connected. See ffmpeg.log in <parts>")` → `RecordingSession.StartAsync` deletes the parts folder (with that `ffmpeg.log`) and rethrows (`:113-127`; `ResumeAsync` sets `LastError` and rethrows, `:165-168`) → `RecorderController` status `ERROR: <message>` (`:225-227`), so the setpriv text is lost on a first segment; `RecordingSession.FinalizeAsync` (concat) → exit 127 ≠ 0 → `[concat] setpriv: failed ...` appended to `ffmpeg.log`, `LastError = "Could not assemble the final file. Parts kept in <parts>"` (`:405-430`). Unwrapped (and on Windows) the same cases throw `Win32Exception` from `Start`, and the status shows `ERROR: An error occurred trying to start process '<file>' ... No such file or directory`. Every path still ends in a visible error; `FfmpegLocator.Resolve` checks `File.Exists` right before (`FfmpegLocator.cs:28-36`), so only a deleted or non-executable file reaches it. Accepted; L5 pins the exit code and the text. Rejected: pre-checking existence and execute permission in the launcher (a second resolver that can disagree with `execve`; the race stays).
- 2026-11-18: **Start infos the launcher refuses (decided outcome, before anything starts): `ArgumentException`** when `UseShellExecute` is true, when `Arguments` (the single string) is non-empty, or when `FileName` is not rooted (`Path.IsPathRooted` false: `sleep`, `./sleep`). Reasons: shell execute cannot be wrapped; `Arguments` and `ArgumentList` cannot both be set (`Process.Start` throws `InvalidOperationException`), and splitting a string is a parser the project does not need (every caller uses `ArgumentList`: `SegmentWriter.cs:178`, `RecordingSession.cs:355-367`); a relative or bare name would be resolved by `setpriv`'s `execvp` against the child's `PATH` and working directory, not by .NET's rule (executable directory, current directory, `PATH`), so the same input would start a different file wrapped and unwrapped. The same checks apply in fallback mode (one contract on every machine). Callers: `FfmpegLocator` returns `Path.Combine(<dir>, "ffmpeg")`, rooted for the beside-the-exe directory (`AppContext.BaseDirectory`) and for every absolute `PATH` entry; only a relative `PATH` entry gives a relative path, which now ends as `ArgumentException` → `RecordingSession.StartAsync` deletes the parts folder and rethrows (`RecordingSession.cs:113-127`; it does not set `LastError`) → `RecorderController` status `ERROR: FileName must be an absolute path: <path> (Parameter 'process')` (`RecorderController.cs:225-227`); on `ResumeAsync` `LastError` gets the same message (`:165-168`). Hand-off to 2-3 (Linux locator options): skip relative `PATH` entries or make the result absolute (that is a Core `FfmpegLocator` change, out of scope here).
- 2026-11-18: **Availability check.** `LinuxChildProcessLauncher.Create()` reads `PATH` once and calls `FindSetprivWithPdeathsig(path, "/bin/sh", 5 s)`: `null` when `/bin/sh` does not exist or `PATH` is null/empty; otherwise, for each **rooted** `PATH` entry in order, `<entry>/setpriv` qualifies when the file exists and `<it> --help` exits 0 within the timeout with stdout containing `--pdeathsig` (ordinal); the first that qualifies is returned (its absolute path is used for both `setpriv` calls); a `--help` run that times out is killed and does not qualify; any exception means "does not qualify". The original §5.1 said only "checks `setpriv --help` output contains `--pdeathsig`"; this story added (and §5.1 states since the 2026-11-19 amendment): exit code 0, the shell check (the shim needs `/bin/sh`), relative entries skipped (same reason as the rooted rule), first qualifying entry wins (a broken `setpriv` earlier in `PATH` does not disable the protection). `--pdeathsig` exists in util-linux since 2.33; the dev machine has 2.39.3 (probe log 1: `setpriv --help` line 24 is ` --pdeathsig keep|clear|<signame>`, exit 0). Translation of the help text is **not** verified: the `LC_ALL=de_DE.UTF-8` run of probe log 1 proves nothing, because the dev machine has no `de_*`/`ru_*` locale and no util-linux message catalogs (`locale -a` lists only `C` and `en_*`; no `util-linux.mo` under `/usr/share/locale`, probe log 16).
- 2026-11-18: **Fallback mode (no `setpriv` with `--pdeathsig`, or no `/bin/sh`).** Start infos are not rewritten; after a successful start the `Process` is added to a list (exited or disposed entries are pruned on each add); a handler on `AppDomain.CurrentDomain.ProcessExit`, registered in the constructor of a fallback launcher only, calls `Kill(entireProcessTree: true)` on each entry and ignores every exception. The list holds `Process` objects, not PIDs: `Kill` on a `Process` that has exited does not signal a reused PID (global rule: kill only what the step started). Probe log 10: `ProcessExit` runs when `Main` returns and on `Environment.Exit`; it does **not** run on `SIGTERM`, `SIGINT`, `SIGHUP`, `SIGQUIT`, `SIGKILL` or an unhandled exception (exit 134) — the unwrapped child survives all of those. That is what `SetprivMissingWarning` (`WARNING: setpriv not found; ffmpeg may outlive a crash`, architecture §5.1 text verbatim) tells the user; 3-1 shows it when `UsesParentDeathSignal` is false. Wrapped mode registers nothing: on a normal exit the app's threads end and the shim dies too (H1 checks the child is gone within 1 s). Rejected: `PosixSignalRegistration` for `SIGTERM`/`SIGINT` (not in §5.1; the setpriv path covers signals; can be a later story).
- 2026-11-18: **Public surface** (`MyScreenRecorder.Platform.Linux`): `public sealed class LinuxChildProcessLauncher : IChildProcessLauncher` with `public const string SetprivMissingWarning`, `public static LinuxChildProcessLauncher Create()`, `public bool UsesParentDeathSignal { get; }`, `public void Start(Process process)`. Internal for tests (existing `InternalsVisibleTo`): the constructor `(string? setprivPath)` (`null` = fallback), `FindSetprivWithPdeathsig(string? pathVariable, string shellPath, TimeSpan timeout)`, `KillUnwrapped()`, `TrackedCount`, constants `ShellPath`, `ShimScript`. A second `InternalsVisibleTo` for `MyScreenRecorder.Platform.Linux.TestHost` (it builds a fallback launcher). Rejected: an `ISetprivProbe` interface (one injected string does the same).
- 2026-11-18: **`[SupportedOSPlatform("linux")]` (hand-off from 2-1).** The launcher class carries it (architecture §3.3; it starts Linux-only tools). Probe log 13: its call sites in the tests gave 18 `CA1416` warnings; an assembly-level attribute added to the test project and the test host through the csproj item `<AssemblyAttribute Include="System.Runtime.Versioning.SupportedOSPlatformAttribute"><_Parameter1>linux</_Parameter1></AssemblyAttribute>` removes all of them (0 warnings), and the SDK writes `[assembly: System.Runtime.Versioning.SupportedOSPlatformAttribute("linux")]` into the generated `AssemblyInfo.cs`. `SessionCheck` stays without the attribute (2-1 decision). Hand-off to 3-1: the Linux app needs the same csproj item (or an `OperatingSystem.IsLinux()` guard) when it first calls the launcher.
- 2026-11-18: **Docstring (D7: the process launcher is listed as a native wrapper).** One `/// <summary>` on the class: thread, wrap form, PID, fallback and its limit, what `Start` throws. No other comments in `src/`. One comment in the test host (the reason for the 20 idle threads; non-obvious, allowed by D7).
- 2026-11-18: **Tests (D10).** In-process tests (`LinuxChildProcessLauncherTests`, `SetprivCheckTests`, `LauncherSegmentWriterTests`) start only `/bin/sleep`, `/bin/sh` and temp-dir scripts; they need util-linux `setpriv` and run in the normal (non-Integration) run, like Core's `SegmentWriterTests` and `RecordingSessionTests`, which also start real processes; like those (`SegmentWriterTests.cs:29`, `RecordingSessionTests.cs:34`), each of the three classes calls `Assert.SkipWhen(OperatingSystem.IsWindows(), …)` as the first statement of its constructor, before any temp directory or fake is created (added after the QA review 2026-11-20; without it `dotnet test --solution` fails on Windows). `LauncherHostProcessTests` start the test host as a child (`[Trait("Category", "Integration")]`); H1 takes 30 s (epic AC1). The test host makes its own launcher, starts its child from a `Task.Run` continuation while `Main` blocks synchronously, so the pool thread goes idle and retires after 20 s (probe log 3: an `async Main` that awaits keeps the continuation on the same pool thread busy and the child survived 45 s even with the bug — trap 2), and starts 20 idle threads so its thread count (about 33) is above the idle Linux app's 19 (probe log 9). Rejected: a 30 s test inside the xunit host (its pool never idles; the mutant "start on the calling thread" survives there).
- 2026-11-18: **What is not automated, and why.** The real composition (one launcher in the Linux app, the warning in the status line) and Linux smoke L7/L8 belong to 3-1. The `PR_SET_PDEATHSIG` start race (the app dies within milliseconds of a `Start`, before `setpriv` has set the signal) cannot be produced reliably and is not tested; the long-lived spawn thread makes it an app-death-during-spawn case only (architecture §5.1, amended).
- 2026-11-19 (**decided by the orchestrator after the architecture review**, within the user's delegation; the user's three decisions above are not reopened): **H2 reproduces production I/O.** The test host redirects the child's stdin, stdout and stderr like `SegmentWriter` (stdin an open pipe owned by the host, never written; stdout/stderr drained on two dedicated threads), and H2 passes the production tail of `SegmentWriter.BuildStartInfo` for `X11Grab`/`P720`/no audio (`-map 0:v`, `Quality.VideoArgList`, `-x264-params sliced-threads=1`, `-progress pipe:1 -nostats`; source lines in AC2) with only the x11grab input replaced by `lavfi`. Reason: AC2 is the automated L8; in production the app holds the child's pipes, so they close with it, and the planning H2 let the child inherit pipes the test kept open. Probe log 16 a and k: valid MKV 3 of 3 with this setup (ffmpeg 7.0.2), and G1 still fails H1 with dedicated drain threads. Rejected: keeping the inherited stdio and relying on L8 in 3-1 (a regression would show only in a manual smoke); draining on pool threads (can keep the `Start` pool thread busy, Trap 2).
- 2026-11-19 (**decided by the orchestrator after the architecture review**): **Known residual: a signal sent to the whole process group or cgroup loses the segment being recorded.** Terminal Ctrl+C during `dotnet run`, `kill -- -<pgid>`, or a stop of the systemd scope at logout signals ffmpeg directly *and* kills the shell, whose death sends the shim's `SIGTERM`: two signals, so ffmpeg aborts its trailer (Trap 1). Measured (probe log 16 i; host in its own session, production I/O and args, default signal dispositions): group `SIGINT` 2 of 2 and group `SIGTERM` 3 of 3 → 0-byte segment, ffmpeg gone after about 218 ms; group `SIGHUP` → 0 bytes in 9 ms. A single `SIGTERM` to an unwrapped ffmpeg leaves a valid file, and a single `SIGHUP` kills an unwrapped ffmpeg too (exit 129, 0 bytes; ffmpeg has no `SIGHUP` handler). NFR2 still holds (no ffmpeg outlives the app), and L8 (`kill -9` of the app alone) is not affected. Accepted and recorded in architecture §5.1. Follow-up: backlog story `5-9-own-session-for-ffmpeg-chain` (start the chain in its own session with `setsid`; this covers terminal Ctrl+C and hangup, but not a cgroup kill). Rejected: changing the decided wrap form in this story (it reopens the user's decision, and `setsid` does not cover the cgroup case); leaving the residual undocumented.
- 2026-11-19 (**decided by the orchestrator after the architecture review**): **Locale.** `HelpListsPdeathsig` runs `setpriv --help` with `LC_ALL=C` in that probe's own start info, so a translated help text cannot hide `--pdeathsig`. L5 sets `LC_ALL=C` in its start info because it compares setpriv's English message. The launcher itself never changes a child's environment: ffmpeg keeps the caller's locale (L1 asserts this, G23). C10 holds the check's `LC_ALL=C`: a fake that prints `--pdeathsig` only under `LC_ALL=C` (G22). What this machine cannot prove: that `LC_ALL=C` defeats a real translation. No util-linux catalogs and no non-English locale are installed (probe log 16 d); the guarantee rests on glibc gettext behaviour (the `C` locale is never translated, and `LANGUAGE` is ignored for it), which is not probed here. Rejected: setting `LC_ALL=C` for every launched child (it changes ffmpeg's environment); leaving the check locale-dependent.
- 2026-11-19 (**decided by the orchestrator after the architecture review**): **Hand-offs go into the epics document as well.** One line each in epic stories 2-3 (relative `PATH` entry → `ArgumentException`; the fix is a Core `FfmpegLocator` change and needs the Windows smoke), 3-1 (one `Create()` at startup, `SetprivMissingWarning`, the CA1416 `AssemblyAttribute`) and 3-2 (the shell PID; stop with `Kill(true)`). Reason: later planners read the epic entry (the existing convention, e.g. 1-2's hand-off in epic 2-3). Rejected: hand-offs only in this story's "Contract with later stories".
- 2026-11-20 (**decided by the orchestrator**, after development; the developer's recommendations): **C11 holds the check's catch.** A `setpriv` candidate that exists but cannot be executed (mode 0600) makes `Process.Start` throw `Win32Exception` inside `HelpListsPdeathsig`; the catch turns it into "does not qualify". New row C11 in group C; without it the narrowed catch (mutant X4) survived, and a removed catch would make `Create()` throw for such a candidate (at app start once story 3-1 calls it). Counts: 362 non-Integration (333 + 29), 71 in the Linux project (39 + 32). Rejected: accepting the guard as untested.
- 2026-11-20 (**decided by the orchestrator**): **Architecture wording.** The seven §5.1 and amendment-note sentences the doc-claims check rated partial are corrected in `docs/planning/linux-build-architecture.md` (fallback keeps `Process` objects, the UI is 3-1; `ENOEXEC` files run under `/bin/sh`; children keep the caller's locale, the environment passes through apart from the shell side effects; `KILL` leaves no trailer; the direct wrap "does not reliably" leave a valid MKV; `Process.Id` of a *wrapped* child; the risk row notes that a missing `/bin/sh` gives the same `UsesParentDeathSignal == false` as a missing `setpriv`, so the warning planned for 3-1 names only `setpriv`), with an amendment note 2026-11-20.
- 2026-11-20 (**decided by the orchestrator**): **Known residual: a `/bin/sh` that exists but cannot run.** `FindSetprivWithPdeathsig` checks `/bin/sh` with `File.Exists`, which is true for a dangling symlink and for a file without execute permission; the launcher then wraps, and every child exits 127 (`setpriv: failed to execute …: No such file or directory`) or 126 (`… Permission denied`), measured with `setpriv --pdeathsig KILL -- <dangling or mode-0600 shell> -c 'exit 0' sh`. Accepted: such a machine cannot run most software (dash is `Essential` on Debian-family systems); every path still ends in a visible error (failure mode above). Rejected: an execute-bit check on the resolved target (more code for a broken system).
- 2026-11-20 (**decided by the orchestrator**): **Interface docstring.** `IChildProcessLauncher` (Core) stays unchanged in this story (a Core change needs the Windows smoke). The precondition (rooted `FileName`, `ArgumentList`, no shell execute) is added to the 2-3 hand-off in `docs/planning/epics-linux-build.md`, to be written into the interface docstring with 2-3; the same hand-off names the latent `ETXTBSY` race in `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs` (the fake is written by the test process and executed at once; this story's fakes use a `cp` child for that reason).
- 2026-11-20 (**decided by the orchestrator**): **CLAUDE.md `DOTNET_ROOT` sentence (from 2-1)** names both registration files. Probe: `COREHOST_TRACE=1` of the test host apphost (host 10.0.14) with `DOTNET_ROOT`/`DOTNET_ROOT_X64` unset logs `Looking for architecture-specific install_location file in '/etc/dotnet/install_location_x64'`, then `Looking for install_location file in '/etc/dotnet/install_location'`, then `Using global install location [/usr/share/dotnet]`; its error text lists the application directory, `DOTNET_ROOT_X64`, `DOTNET_ROOT`, the registered location and the default location. The doc-claims verifier (user mount namespace over `/etc`) found that when `install_location_x64` exists, `install_location` is not read at all, so CLAUDE.md says "or, only when that file is absent".
- 2026-11-20 (**decided by the orchestrator after the QA review**): **QA findings.** (1) The three normal-run classes skip on Windows (Tests entry above); `SetprivCheckTests` and `LauncherSegmentWriterTests` create their temp directories in the constructor after the skip (CLAUDE.md test rule). (2) The Contract Guardrail shows the class docstring as it is in the code. (3) New L13: a wrapped child whose start-info `PATH` is empty receives 16 edge arguments verbatim (source: §5.1 "arguments (verbatim)" and the inner `setpriv` called by its absolute path); it also holds the inner absolute path, which only L1's literal list held before. (4) L6 also asserts that fallback leaves `ArgumentList` unchanged (AC3). (5) **Accepted, no code change:** a wrapped `Start` whose `Process.Start` fails leaves `StartInfo` rewritten (`FileName` = setpriv, the shim arguments) and the `Win32Exception` message names the setpriv path, not the original file; no caller reuses a `Process` after a failed `Start` (`SegmentWriter.cs:99-104` disposes it; `RecordingSession.FinalizeAsync` builds a new `Process` for each concat, `RecordingSession.cs:371-373`); hand-offs 3-1 and 3-2 say so. (6) Pre-existing, not 2-2: Core `ControllerFixture.cs:86` leaves two `/tmp/srec-ctl-*` directories per run (one empty, one holding a zero-byte `ffmpeg`); backlog 5-10. Counts: 363 non-Integration (333 + 30), 72 in the Linux project (39 + 33).
- 2026-11-18: Acceptance-criteria numbering: story AC1–AC3 = epic AC1–AC3 (exact inputs added; AC2 adds the definition of "valid"); AC4 (the `Start` contract), AC5 (the wrapped start info and pass-through), AC6 (availability check) and AC7 (projects, build, counts, boundaries) are added.

## Acceptance Criteria

1. **A child started from a pool thread survives (epic AC1)**
   **Given** the test host (`wrapped /bin/sleep 120`) starts the child through `LinuxChildProcessLauncher.Create()` from a `Task.Run` continuation while its `Main` waits synchronously (pool thread idle afterwards)
   **When** 30 s pass
   **Then** the process the launcher started (the shell) and its child `sleep` are both alive (H1); after the host is told to exit normally (exit code 0), the `sleep` is gone within 1 s (H1). In-process, a child started from a thread that ends 0.5 s after `Start` is alive 2 s later, with one child whose `comm` is `sleep` (L2).

2. **SIGKILL of the owner: ffmpeg gone within 1 s, MKV valid (epic AC2)**
   **Given** the test host (`wrapped <ffmpeg> -hide_banner -loglevel error -y -re -f lavfi -i testsrc2=size=320x240:rate=15 -map 0:v -vf scale=-2:'min(720,ih)':flags=bicubic,format=yuv420p -c:v libx264 -preset veryfast -crf 28 -g 30 -x264-params sliced-threads=1 -progress pipe:1 -nostats <tmp>/seg_000.mkv`), which redirects the child's stdin, stdout and stderr and drains stdout and stderr like `SegmentWriter`, has recorded for 3 s. The arguments are what `SegmentWriter.BuildStartInfo` (`SegmentWriter.cs:165-218`) builds for `X11Grab`, `VideoQuality.P720`, no audio: `-hide_banner -loglevel error -y` (`:179-182`), `-map 0:v` (`:200-201`), `Quality.VideoArgList(P720)` (`Quality.cs:42-53`), `X11Grab.EncoderArgs()` (`X11Grab.cs:32`), `-progress pipe:1 -nostats` (`:215-217`), the output file (`:218`); only the x11grab input (`:198`) is replaced by `-re -f lavfi -i testsrc2=…` (no display needed)
   **When** the test kills the host with `Process.Kill()` (`SIGKILL`, probe log 14)
   **Then** the process whose `comm` is `ffmpeg` is gone within 1 s, and `<tmp>/seg_000.mkv` is valid: `ffmpeg -hide_banner -i <file>` prints `Duration: dd:dd:dd.dd` (a trailer was written; a trailer-less file prints `Duration: N/A`, probe log 8) and `ffmpeg -v error -i <file> -f null -` exits 0 with empty stderr (H2). The test skips only when no ffmpeg is found (`tools/linux/ffmpeg`, then `PATH`; skip text `needs an ffmpeg with lavfi and libx264 (tools/linux/ffmpeg or PATH)`); on the dev machine the pinned BtbN binary is in `tools/linux/` (Task 1), so the handover must show it ran, not skipped.

3. **Fallback without `setpriv` (epic AC3)**
   **Given** a launcher built with an injected "not available" result (`new LinuxChildProcessLauncher(null)`)
   **Then** `UsesParentDeathSignal` is false; `Start` leaves `FileName` and `ArgumentList` unchanged and the started process is the target itself (`comm` `sleep`, L6, H3); `KillUnwrapped()` kills the whole tree of each tracked child (L6: `/bin/sh -c "/bin/sleep 30 & wait"` → shell and grandchild gone); exited or disposed entries are pruned (L7); in the test host (`fallback /bin/sleep 120`), a normal exit (code 0) runs `ProcessExit` and the `sleep` is gone within 1 s (H3). `SetprivMissingWarning` equals `WARNING: setpriv not found; ffmpeg may outlive a crash` (L12).

4. **The `Start` contract**
   **Given** each start info of group L9 (shell execute, `Arguments` string, bare name, relative name), in wrapped and in fallback mode
   **Then** `Start` throws `ArgumentException`, nothing starts (`Process.Id` throws `InvalidOperationException`) and `StartInfo.FileName` is unchanged (L9).
   **Given** `Process.Start` itself fails (wrapped with a `setpriv` path that does not exist; fallback with `/nonexistent/x`)
   **Then** `Start` throws `Win32Exception` with `NativeErrorCode` 2, the fallback list stays empty, and the next `Start` on the same launcher works (L8).
   **Given** 8 threads call `Start` at once **Then** all 8 start, with 8 distinct PIDs, each alive right after `Start` returns (L10).

5. **Wrapped start info and pass-through**
   **Given** `setpriv` with `--pdeathsig` and `/bin/sh` exist
   **Then** `Start` rewrites `/bin/sleep 30` to `FileName = <setpriv>` and `ArgumentList = --pdeathsig, KILL, --, /bin/sh, -c, p=$1; shift; "$p" --pdeathsig TERM -- "$@"; exit $?, sh, <setpriv>, /bin/sleep, 30` (L1); `Process.Id` is the shell (`comm` `sh`) with one child (`comm` `sleep`) and `Kill(entireProcessTree: true)` ends both within 2 s (L3); `q` on stdin reaches the child and its exit code 7 is the process exit code (L4); a missing rooted file gives exit code 127 and stderr `setpriv: failed to execute /nonexistent/ffmpeg: No such file or directory` (L5); a `SegmentWriter` (Core, unchanged) started from a pool thread through the launcher with a fake ffmpeg script stops by `q` within 5 s, `FinalBytes` 3, no `Faulted`, `ffmpeg.log` has `[seg_000] segment warning` (E1); with an empty `PATH` in the child's start-info environment, 16 edge arguments (spaces, empty, quotes, `$HOME`, newline, leading `-`, `--`, `*`, backslash, non-ASCII, tab, `--pdeathsig`, `;exit 3`, backticks, `$(id)`) reach the child verbatim (L13).

6. **Availability check**
   **Given** each input of group C (C1–C11) **Then** `FindSetprivWithPdeathsig` returns the expected path or `null`; `Create()` on this machine gives `UsesParentDeathSignal == true` (L11).

7. **Projects, build, counts, boundaries**
   **Given** the files of Contract Guardrail
   **Then** `MyScreenRecorder.sln` lists `tests/MyScreenRecorder.Platform.Linux.TestHost` under the `tests` solution folder; `dotnet build MyScreenRecorder.sln -c Debug` has 0 errors and 0 warnings; `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` passes with **363** tests (333 existing + 30 new: L 16, C 13, E 1); `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` passes with **72** tests (39 existing + 33 new; 10 Integration; 0 skipped on the dev machine with the pinned ffmpeg in `tools/linux/` and an X11 display); `git diff --stat -- src/MyScreenRecorder src/MyScreenRecorder.Core tests/MyScreenRecorder.Core.Tests src/MyScreenRecorder.Linux .github build.ps1` prints nothing.

## Tasks / Subtasks

- [x] Task 1: Branch, prerequisites, baseline (AC: all)
  - [x] `git branch --show-current` → `feat/linux-2-2-linux-process-launcher`; `git log --oneline -1` shows `4cf04a1` or a descendant; `git config branch.feat/linux-2-2-linux-process-launcher.merge` prints nothing; `git branch -vv` shows no upstream. If not, stop and ask.
  - [x] `git status --short` shows only ` M docs/implementation/2-1-linux-projects-skeleton.md`, ` M docs/implementation/sprint-status.yaml` (pre-existing), ` M docs/planning/linux-build-architecture.md`, ` M docs/planning/epics-linux-build.md` and `?? docs/implementation/2-2-linux-process-launcher.md` (this planning step). Leave them.
  - [x] `setpriv --version` (util-linux ≥ 2.33) and `setpriv --help | grep -- --pdeathsig`; `readlink -f /bin/sh`. If either is missing, stop and ask.
  - [x] Pinned test ffmpeg (Decision Record 2026-11-19; the user approved the download of about 153 MB). From the repository root, exactly:
    ```bash
    mkdir -p tools/linux
    T=autobuild-2026-10-31-12-59
    A=ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz
    curl -fL --retry 3 -o "tools/linux/$A" "https://github.com/BtbN/FFmpeg-Builds/releases/download/$T/$A"
    echo "73e29a56974ae5a651133a04584c7483b21afe941e17dc91d79814a758b608d3  tools/linux/$A" | sha256sum -c -
    tar -xJf "tools/linux/$A" -C tools/linux --strip-components=2 "${A%.tar.xz}/bin/ffmpeg" "${A%.tar.xz}/bin/ffprobe"
    rm "tools/linux/$A"
    ```
    `sha256sum -c` must print `tools/linux/ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz: OK`. If it prints `FAILED` (or `curl` fails, or the tag/asset is gone): delete the downloaded file with `rm "tools/linux/$A"`, do not extract, stop and ask. (The GitHub URL answers `301` to `github.com/FFmpeg-Builds/FFmpeg-Builds/...` and then `302` to the asset host; `curl -L` follows both.)
  - [x] Check the result: `ls -l tools/linux` shows `ffmpeg` (173 534 088 bytes) and `ffprobe` (173 300 552 bytes), both `-rwxr-xr-x`; `tools/linux/ffmpeg -hide_banner -version | head -1` starts with `ffmpeg version n9.0.2-39-g7adfbe40dc`; `tools/linux/ffmpeg -hide_banner -filters | grep -w testsrc2` and `tools/linux/ffmpeg -hide_banner -encoders | grep -E '^ \S+ libx264 '` each print one line (corrected in development: `grep -w libx264` also prints the `libx264rgb` line, whose description contains the word `libx264`); `git status --short tools` prints nothing (`tools/` is ignored). Any mismatch: stop and ask.
  - [x] Baseline: `dotnet build MyScreenRecorder.sln -c Debug` → 0 warnings, 0 errors (planning: 0/0); `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` → `total: 333`; `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` → `total: 39`, 0 failed (planning: 39/0/0).
- [x] Task 2: Test host project and solution (AC: 7)
  - [x] CREATE `tests/MyScreenRecorder.Platform.Linux.TestHost/MyScreenRecorder.Platform.Linux.TestHost.csproj` and `Program.cs` (text in Contract Guardrail).
  - [x] `dotnet sln MyScreenRecorder.sln add --solution-folder tests tests/MyScreenRecorder.Platform.Linux.TestHost`: `git diff MyScreenRecorder.sln` shows one `Project`/`EndProject` pair, 12 configuration lines and one `NestedProjects` line (planning probe: exactly that), nothing else.
  - [x] UPDATE `tests/MyScreenRecorder.Platform.Linux.Tests/MyScreenRecorder.Platform.Linux.Tests.csproj` and `src/MyScreenRecorder.Platform.Linux/MyScreenRecorder.Platform.Linux.csproj` (Contract Guardrail: build-order reference to the test host, `AssemblyAttribute`, two `AssemblyMetadata` items; second `InternalsVisibleTo`).
- [x] Task 3: Tests first (AC: 1–6) — they do not compile until Task 4 exists.
  - [x] CREATE in `tests/MyScreenRecorder.Platform.Linux.Tests/`: `LinuxChildProcessLauncherTests.cs` (L1–L13), `SetprivCheckTests.cs` (C1–C11), `LauncherSegmentWriterTests.cs` (E1), `LauncherHostProcessTests.cs` (H1–H3, `[Trait("Category", "Integration")]`). Reference texts for L1, L2, L6, L8, L9, E1, H1–H3 are in Contract Guardrail (compiled and run during planning); write L3–L5, L7, L10–L12 and C1–C10 from the tables of Testing Requirements.
  - [x] Red step: hold back `LinuxChildProcessLauncher.cs` and build the tests: `CS0246` for `LinuxChildProcessLauncher` (record the error count).
- [x] Task 4: `LinuxChildProcessLauncher` (AC: 1–6) — CREATE `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs` with the Contract Guardrail text. No change to any Core file.
- [x] Task 5: Make the tests green, then the guard checks (AC: 1–6)
  - [x] `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` after each change; fix the code, never the expectation, unless the expectation contradicts its named source (then stop and ask).
  - [x] Guard checks (Testing Requirements → Guard checks) on a copy of the repository, one mutant at a time, `dotnet build --no-incremental` then the named tests (plus the whole project once per mutant), wrapped in `timeout 900` (G13/G14 hang or crash the host by design); record test name and failure message of each in the Dev Agent Record. A mutant whose build fails does not count.
- [x] Task 6: Leftover-process check (AC: 1–3): after the full Linux test run, `pgrep -af 'MyScreenRecorder.Platform.Linux.TestHost'` and `pgrep -af 'testsrc2'` print nothing, and no `msr-launcher-*` or `msr-rel-*` directory is left under `${TMPDIR:-/tmp}` (where `Directory.CreateTempSubdirectory` puts them) or in the test process's current directory (C7's relative fake; record which directory that was). Kill only PIDs your own run started (by PID, never by name).
- [x] Task 7: Docs (AC: 7)
  - [x] `CLAUDE.md` (UPDATE; keep every existing sentence that stays true):
    - Commands: `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` comment also says the Integration tests start the test host (built by the test build) and that one of them needs `tools/linux/ffmpeg` (or ffmpeg on `PATH`).
    - Tests bullets: the Linux test project now has `LinuxChildProcessLauncherTests`, `SetprivCheckTests`, `LauncherSegmentWriterTests` (normal run; they start `/bin/sleep`, `/bin/sh` and temp-dir scripts and need util-linux `setpriv` with `--pdeathsig`) and `LauncherHostProcessTests` (`Integration`; they start `tests/MyScreenRecorder.Platform.Linux.TestHost`; H1 takes 30 s; H2 skips with `needs an ffmpeg with lavfi and libx264 (tools/linux/ffmpeg or PATH)` when no ffmpeg is found). The test ffmpeg is the pinned BtbN build placed by hand in `tools/linux/` (gitignored; tag, asset, sha256 and commands in story 2-2 Task 1; `build.sh` of 4-1 replaces the manual step). Both Linux test projects carry an assembly-level `SupportedOSPlatform("linux")` through a csproj `AssemblyAttribute` item (avoids `CA1416`).
    - Architecture paragraph on the Linux build: **four** projects (add `tests/MyScreenRecorder.Platform.Linux.TestHost`: test-only console owner of a launcher, references Platform.Linux, never published); `Platform.Linux` also holds `LinuxChildProcessLauncher` (`[SupportedOSPlatform("linux")]`; one long-lived spawn thread runs every `Process.Start`; wraps each child as `setpriv --pdeathsig KILL -- /bin/sh -c '…' sh <setpriv> <file> <args>` so exactly one `SIGTERM` reaches it when the app dies; `Process.Id` is the shell's PID; refuses shell execute, an `Arguments` string and a non-rooted `FileName` with `ArgumentException`; without `setpriv --pdeathsig` or `/bin/sh` it starts children unwrapped and kills them on `ProcessExit`, which does not run on a crash or a signal, and exposes `SetprivMissingWarning`). Runtime dependencies of the Linux build so far: `setpriv` (util-linux ≥ 2.33) and `/bin/sh`.
    - "Process hygiene" bullet: name the Linux launcher next to `JobObjectProcessLauncher` (the Linux app wires it in 3-1).
  - [x] Architecture document: nothing left to do (the planning step already wrote §3.2's test-host row, the decided §5.1 form and the 2026-11-19 amendment note). If the implementation departs from §5.1, stop and ask before editing it.
  - [x] Do not touch `README.md` (nothing user-facing ships; the Linux README section with runtime dependencies is 4-1; `docs/planning/epics-linux-build.md` story 4-1 already lists `/bin/sh` since this planning step).
- [x] Task 8: Verification and handover (AC: 7)
  - [x] `dotnet build MyScreenRecorder.sln -c Debug --no-incremental` and `-c Release --no-incremental` → 0 warnings, 0 errors.
  - [x] `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` three times → `total: 363, failed: 0`.
  - [x] `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` three times → `total: 72, failed: 0, skipped: 0`; `--filter-trait "Category=Integration"` → `total: 10`.
  - [x] `git diff --stat -- src/MyScreenRecorder src/MyScreenRecorder.Core tests/MyScreenRecorder.Core.Tests src/MyScreenRecorder.Linux .github build.ps1` prints nothing (AC7).
  - [x] Comment check: `git diff -U0 | grep -E '^\+\s*(#|//|--)'` and `grep -rnE '^\s*//' src/MyScreenRecorder.Platform.Linux tests/MyScreenRecorder.Platform.Linux.Tests tests/MyScreenRecorder.Platform.Linux.TestHost --include=*.cs --exclude-dir=obj`: expected only the class docstring (`///`), the one test-host comment and the ETXTBSY comment on `WriteExecutable` in `LinuxChildProcessLauncherTests.cs` (added in development; D7: a non-obvious reason).
  - [x] Walk the Definition of Done (`docs/planning/epics-linux-build.md` §3) item by item in the handover: 1 ACs with test names; 2 build; 3 both test commands with counts; 4 guard checks; 5 comments; 6 `CLAUDE.md`; 7 not applicable (no WPF/Core file changed, empty diff stat); 8 not applicable (no §5 item is reachable before 3-1; AC2 is the automated L8); 9 nothing committed.
  - [x] `doc-claims-check` skill on the sentences added to `CLAUDE.md`, the architecture document and the class docstring; `pre-handover-review` skill (members, premises, edges); give each finding an outcome.
  - [x] Error log: every error found while implementing becomes an entry via `python3 /home/timmy/.agents/skills/learn-from-review/scripts/error_log.py add '<JSON>'` (global rule).
  - [x] Nothing is staged, committed or pushed without the user's explicit permission; no `Co-Authored-By` or "Generated with Claude Code" line in any commit or PR text.

## Dev Notes

### Boundaries (documented: architecture §3.2, §3.3, D9; one test-only project added, decided by the user 2026-11-19; nothing moves)

| Boundary | Status | Holds for this story |
|---|---|---|
| `src/MyScreenRecorder.Core` (`net10.0`, BCL + `NAudio.Core`) | documented | **Unchanged.** Owns `IChildProcessLauncher` (the contract) and its two callers `SegmentWriter`, `RecordingSession`. If a Core member must change: stop and ask (Windows smoke). |
| `src/MyScreenRecorder` (WPF) | documented | **Unchanged.** `JobObjectProcessLauncher` is the reference implementation (reference map below), read only. |
| `src/MyScreenRecorder.Platform.Linux` (`net10.0`, no RID, no Avalonia) | documented | **Gains `LinuxChildProcessLauncher`** (public, `[SupportedOSPlatform("linux")]`, namespace `MyScreenRecorder.Platform.Linux`) and a second `InternalsVisibleTo`. Uses only BCL + Core's interface (`Platform.Linux → Core`, existing edge). |
| `src/MyScreenRecorder.Linux` (Avalonia app, composition root) | documented | **Unchanged.** Creating the launcher once at startup, putting it into `PlatformServices` and showing `SetprivMissingWarning` is 3-1. |
| `tests/MyScreenRecorder.Platform.Linux.Tests` | documented | New test classes; compile reference to Platform.Linux (existing); build-order reference to the test host (new, `ReferenceOutputAssembly="false"`, no code dependency); compile use of Core types (`SegmentWriter`, `AudioEngine`, `CaptureTarget`, `X11Grab`) through the existing transitive Core reference (§3.3: "tests reference only the project they test (plus Core)"). |
| `tests/MyScreenRecorder.Platform.Linux.TestHost` (`net10.0`, console) | documented (§3.2 row added 2026-11-19), new | A black-box owner process for a launcher; references Platform.Linux only. Never shipped (4-1 publishes only `src/MyScreenRecorder.Linux`). |

Dependency direction after the story: `Platform.Linux → Core` (unchanged); `TestHost → Platform.Linux (→ Core)`; `Platform.Linux.Tests → Platform.Linux (→ Core)` plus build order after the Linux app and the test host. Nothing references the WPF project; Core gains nothing; no cycle; Avalonia stays in the Linux app only.

### Technical Requirements
- `net10.0`, `Nullable enable`, `ImplicitUsings disable` (explicit `using`s) in both new/changed projects. No new package. `xunit.v3` 4.0.2 as before.
- xUnit analyzer `xUnit1051`: pass `TestContext.Current.CancellationToken` to every call that takes a `CancellationToken` (`Task.Delay`, `Task.Run`, `ReadToEndAsync`); the reference texts do.
- Linux-only facts the code relies on (all probed): `/proc/<pid>/comm`, `/proc/<pid>/stat` (state letter after the last `)`), `/proc/<pid>/task/<pid>/children` (kernel `CONFIG_PROC_CHILDREN`, present: probe log 12); `Process.Kill()` sends `SIGKILL` (probe log 14); `setpriv` exits 127/126 when its exec fails (probe log 5).
- Linux smoke and real ffmpeg: AC2 uses `lavfi testsrc2` instead of `x11grab` so it needs no display and no capture permission; the process-hygiene property does not depend on the input device. `-re` keeps it real-time like a capture; `-x264-params sliced-threads=1` is the production X11 encoder flag (D8).

### ⚠️ Trap 1 — The parent-death signal arrives more than once
A `SIGKILL`ed .NET app sends `PR_SET_PDEATHSIG` again for each of its threads the child is reparented to while they exit (probe log 7: 1–9 deliveries). ffmpeg's handler counts them: 2 → `Error writing trailer: Immediate exit requested`, 4 → `Received > 3 system signals, hard exiting`, exit 123 (probe log 8). That is why the shim exists (Decision Record 2026-11-19). Do not "simplify" the wrap to the direct form: guard G2 must fail H2 on the `Duration` assertion.

### ⚠️ Trap 2 — A 30 s test that does not test anything
The pool-thread trap needs the pool thread that ran `Start` to go **idle** for 20 s. An `async Main` that awaits the `Task.Run` continues on that same pool thread and keeps it busy, so even the buggy launcher passed 45 s (probe log 3). The test host's `Main` is synchronous (`GetAwaiter().GetResult()`) and then blocks on `Console.ReadLine()` on the main thread. Do not run H1's logic inside the xunit host. Guard G1 must fail H1 with `shim died` after about 20 s. The host drains the child's stdout/stderr on two **dedicated** threads: a blocking `CopyTo` queued with `Task.Run` could land on the very pool thread that ran `Start` and keep it from retiring, so G1 would survive H1 (probe log 16 k: with dedicated drain threads the wrapped child is alive after 30 s and the "start on the calling thread" variant dies at 20 s).

### ⚠️ Trap 3 — A thread that ends at once makes L2 pass for the wrong reason
If the starting thread ends before `setpriv` has called `prctl(PR_SET_PDEATHSIG)`, no signal is ever armed and the child runs on even with the bug (planning run: the first L2 version survived G1). L2's thread sleeps 0.5 s after `Start` before it ends; keep that.

### ⚠️ Trap 4 — `; exit $?` is not decoration
bash (5.1+) execs the last command of a `-c` string; without `; exit $?` the shell is replaced on bash-as-`/bin/sh` distros and Trap 1 is back (probe log 11). dash keeps the shell either way, so no test on this machine fails without it except L1's exact argument list (G21).

### ⚠️ Trap 5 — Process tests and leftovers
Every test that starts a child kills it (and the host) in `finally` and waits for it; the host's grandchildren are killed by PID (`KillQuietly(pid)` uses `Process.GetProcessById(pid).Kill(true)` on a PID the test read from the host). The `CLAUDE.md` busy-flag/resource rule applies to the host tests: every call after `StartHost` that can throw (`ReadChild`, `/proc` reads, the waits, the ffmpeg runs) is inside the `try` whose `finally` kills the host. Temp directories are created in the test body after `Assert.SkipUnless` and deleted in `finally` (CLAUDE.md test rule); no test changes the process environment (C rows pass `PATH` as an argument), so `ProcessEnvironmentCollection` is not needed.

### ⚠️ Trap 6 — The test host must be built and found
The host's apphost needs `DOTNET_ROOT` like the Linux app (2-1 Trap 1): `StartHost` removes `DOTNET_ROOT_X64` and sets `DOTNET_ROOT` from `RuntimeEnvironment.GetRuntimeDirectory()` (same derivation as `LinuxAppProcessTests.CreateStartInfo`). `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` builds the host first through the build-order reference (planning probe: yes).

### ⚠️ Trap 7 — Do not widen the surface
No `PlatformServices` construction, no change in `src/MyScreenRecorder.Linux`, no Unix-socket pipe, no locator options, no capability check (2-3), no status line (3-1), no orphan sweep (backlog 5-2), no `KillOnParentExit` (backlog 5-7), no `PosixSignalRegistration`.

### Reference map: `JobObjectProcessLauncher.Start` (WPF, `src/MyScreenRecorder/Platform/Windows/JobObjectProcessLauncher.cs:14-24`) step by step

| Reference step | 2-2 | Reason |
|---|---|---|
| `process.Start()` on the calling thread | changed: on the dedicated spawn thread, caller blocks until it returned | §5.1 trap (Linux forks on the calling thread; probe log 2–3) |
| exceptions of `process.Start()` propagate to the caller | kept (same exception object, via the task) | interface contract |
| `KillOnCloseJob.Assign(process)` after the start, failures swallowed | replaced: parent-death signal set **before** exec by the wrap (nothing to fail after the start); fallback: add to the `ProcessExit` list, which cannot throw | no job objects on Linux; contract "never throw after start" |
| no start-info validation | added: `ArgumentException` for shell execute, `Arguments` string, non-rooted `FileName` | the wrap needs `ArgumentList` and an absolute file (Decision Record) |
| `Process.Id` is the child | changed in wrapped mode: the shell's PID | wrap form decided 2026-11-19; no caller reads it (grep: `\.Id\b` in `src/MyScreenRecorder.Core` finds no use on a launcher-started process) |

Callers of `IChildProcessLauncher.Start` (grep `_launcher.Start\|ProcessLauncher` in `src/`): `SegmentWriter.StartAsync` (`SegmentWriter.cs:97`), `RecordingSession.FinalizeAsync` (`RecordingSession.cs:373`); composition: `MainWindow.xaml.cs:29` (Windows only). Both callers use `ArgumentList`, a rooted `FileName` from `FfmpegLocator`, `UseShellExecute = false`, and read stdout/stderr, write stdin (`q\n`, `SegmentWriter.cs:292`), wait for exit and call `Kill(true)` (`SegmentWriter.cs:133`, `:319`; `RecordingSession.cs:394`). Each of these is covered through the wrap by L3, L4, E1 and probe log 12. Later callers (2-3 capability check, 3-2 preview, 3-1 `xdg-open` is **not** a launcher caller per §5.12) must use `ArgumentList` and absolute paths.

### Contract Guardrail

Public shape (members and texts are the contract; a member that seems missing: stop and ask):

```csharp
// src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs — reference implementation (compiled, 0 warnings, all planning tests green; class docstring updated 2026-11-20 to the code's text after the doc-claims check)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace MyScreenRecorder.Platform.Linux;

/// <summary>
/// Starts every child process on one dedicated background thread that lives until the app exits, so the child's
/// parent-death signal is tied to the app, not to a short-lived caller thread. With <c>setpriv</c> available the
/// child runs as <c>setpriv --pdeathsig KILL -- /bin/sh -c '...' sh &lt;setpriv&gt; &lt;file&gt; &lt;args&gt;</c>: the single-threaded
/// shell dies with the app and its death sends exactly one SIGTERM to the real child, which lets ffmpeg finish its
/// file. <see cref="Process.Id"/> is then the shell's PID; <c>Kill(entireProcessTree: true)</c> reaches the child.
/// Without <c>setpriv</c> (or <c>/bin/sh</c>) children start unwrapped and are killed on
/// <see cref="AppDomain.ProcessExit"/>, which does not run on a crash or a signal.
/// <see cref="Start"/> throws <see cref="ArgumentException"/> before starting anything when the start info cannot be
/// wrapped (shell execute, an <c>Arguments</c> string, a file name that is not rooted), and otherwise only what reading
/// <see cref="Process.StartInfo"/> and <see cref="Process.Start()"/> throw. In wrapped mode a file that does not exist
/// or has no execute permission is not detected at start: the child exits with 127 or 126 (a file the kernel refuses
/// with ENOEXEC is run by <c>/bin/sh</c> instead); unwrapped, <see cref="Process.Start()"/> throws a
/// <see cref="System.ComponentModel.Win32Exception"/> for these.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxChildProcessLauncher : IChildProcessLauncher
{
    public const string SetprivMissingWarning = "WARNING: setpriv not found; ffmpeg may outlive a crash";

    internal const string ShellPath = "/bin/sh";
    internal const string ShimScript = "p=$1; shift; \"$p\" --pdeathsig TERM -- \"$@\"; exit $?";

    private readonly BlockingCollection<(Process Process, TaskCompletionSource Started)> _queue = new();
    private readonly List<Process> _unwrapped = new();
    private readonly object _gate = new();
    private readonly string? _setprivPath;

    internal LinuxChildProcessLauncher(string? setprivPath)
    {
        _setprivPath = setprivPath;
        var thread = new Thread(SpawnLoop) { IsBackground = true, Name = "msr-process-spawn" };
        thread.Start();
        if (setprivPath is null)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => KillUnwrapped();
        }
    }

    public bool UsesParentDeathSignal => _setprivPath is not null;

    public static LinuxChildProcessLauncher Create()
    {
        return new LinuxChildProcessLauncher(FindSetprivWithPdeathsig(Environment.GetEnvironmentVariable("PATH"), ShellPath, TimeSpan.FromSeconds(5)));
    }

    public void Start(Process process)
    {
        var start = process.StartInfo;
        if (start.UseShellExecute)
        {
            throw new ArgumentException("UseShellExecute is not supported.", nameof(process));
        }

        if (!string.IsNullOrEmpty(start.Arguments))
        {
            throw new ArgumentException("Pass arguments through ArgumentList.", nameof(process));
        }

        if (!Path.IsPathRooted(start.FileName))
        {
            throw new ArgumentException("FileName must be an absolute path: " + start.FileName, nameof(process));
        }

        if (_setprivPath is not null)
        {
            Wrap(start, _setprivPath);
        }

        var started = new TaskCompletionSource();
        _queue.Add((process, started));
        started.Task.GetAwaiter().GetResult();

        if (_setprivPath is null)
        {
            Track(process);
        }
    }

    internal static string? FindSetprivWithPdeathsig(string? pathVariable, string shellPath, TimeSpan timeout)
    {
        if (!File.Exists(shellPath) || string.IsNullOrEmpty(pathVariable))
        {
            return null;
        }

        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Path.IsPathRooted(directory))
            {
                continue;
            }

            var candidate = Path.Combine(directory, "setpriv");
            if (File.Exists(candidate) && HelpListsPdeathsig(candidate, timeout))
            {
                return candidate;
            }
        }

        return null;
    }

    internal void KillUnwrapped()
    {
        lock (_gate)
        {
            foreach (var process in _unwrapped)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                }
            }
        }
    }

    internal int TrackedCount
    {
        get
        {
            lock (_gate)
            {
                return _unwrapped.Count;
            }
        }
    }

    private static void Wrap(ProcessStartInfo start, string setpriv)
    {
        var file = start.FileName;
        var arguments = start.ArgumentList.ToArray();
        start.FileName = setpriv;
        start.ArgumentList.Clear();
        foreach (var argument in new[] { "--pdeathsig", "KILL", "--", ShellPath, "-c", ShimScript, "sh", setpriv, file })
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
    }

    private static bool HelpListsPdeathsig(string setpriv, TimeSpan timeout)
    {
        try
        {
            var start = new ProcessStartInfo(setpriv) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("--help");
            start.Environment["LC_ALL"] = "C";
            using var process = Process.Start(start)!;
            try
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeout))
                {
                    return false;
                }

                return process.ExitCode == 0 && output.Wait(timeout) && output.Result.Contains("--pdeathsig", StringComparison.Ordinal);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit();
                }
            }
        }
        catch
        {
            return false;
        }
    }

    private void Track(Process process)
    {
        lock (_gate)
        {
            _unwrapped.RemoveAll(HasEnded);
            _unwrapped.Add(process);
        }
    }

    private static bool HasEnded(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch
        {
            return true;
        }
    }

    private void SpawnLoop()
    {
        foreach (var (process, started) in _queue.GetConsumingEnumerable())
        {
            try
            {
                process.Start();
                started.SetResult();
            }
            catch (Exception exception)
            {
                started.SetException(exception);
            }
        }
    }
}
```

`src/MyScreenRecorder.Platform.Linux/MyScreenRecorder.Platform.Linux.csproj` — add one line after the existing `InternalsVisibleTo`:

```xml
    <InternalsVisibleTo Include="MyScreenRecorder.Platform.Linux.TestHost" />
```

`tests/MyScreenRecorder.Platform.Linux.TestHost/MyScreenRecorder.Platform.Linux.TestHost.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <IsPackable>false</IsPackable>
  </PropertyGroup>

  <ItemGroup>
    <AssemblyAttribute Include="System.Runtime.Versioning.SupportedOSPlatformAttribute">
      <_Parameter1>linux</_Parameter1>
    </AssemblyAttribute>
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\MyScreenRecorder.Platform.Linux\MyScreenRecorder.Platform.Linux.csproj" />
  </ItemGroup>

</Project>
```

`tests/MyScreenRecorder.Platform.Linux.TestHost/Program.cs` (protocol: `<wrapped|fallback> <absolute file> <args...>`; prints `CHILD <pid>` on stdout after the start; exits 0 after one line on stdin; exits 2 with `setpriv with --pdeathsig not found` on stderr when `wrapped` is asked but not available). Like `SegmentWriter` (`SegmentWriter.cs:171-173`, readers `:237-279`) it redirects the child's stdin, stdout and stderr: stdin stays an open pipe owned by the host and is never written; stdout and stderr are drained to `Stream.Null` on two dedicated background threads (not pool threads: Trap 2), so when the host dies the child loses its readers and its stdin writer exactly as ffmpeg does when the app dies (decided 2026-11-19 after architecture review):

```csharp
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Platform.Linux.TestHost;

internal static class Program
{
    public static int Main(string[] args)
    {
        var launcher = args[0] switch
        {
            "wrapped" => LinuxChildProcessLauncher.Create(),
            "fallback" => new LinuxChildProcessLauncher(null),
            _ => throw new ArgumentException("first argument: wrapped or fallback"),
        };
        if (args[0] == "wrapped" && !launcher.UsesParentDeathSignal)
        {
            Console.Error.WriteLine("setpriv with --pdeathsig not found");
            return 2;
        }

        // The parent-death signal is re-sent each time the child moves to another exiting host thread; the idle Linux app has 19 threads.
        for (var i = 0; i < 20; i++)
        {
            new Thread(() => Thread.Sleep(Timeout.Infinite)) { IsBackground = true }.Start();
        }

        var start = new ProcessStartInfo(args[1]) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in args.Skip(2))
        {
            start.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = start };
        Task.Run(async () =>
        {
            await Task.Delay(10).ConfigureAwait(false);
            launcher.Start(process);
        }).GetAwaiter().GetResult();

        Drain(process.StandardOutput.BaseStream);
        Drain(process.StandardError.BaseStream);
        Console.WriteLine("CHILD " + process.Id);
        Console.ReadLine();
        return 0;
    }

    private static void Drain(Stream stream)
    {
        new Thread(() =>
        {
            try
            {
                stream.CopyTo(Stream.Null);
            }
            catch (IOException)
            {
            }
        }) { IsBackground = true }.Start();
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/MyScreenRecorder.Platform.Linux.Tests.csproj` after the change (whole file):

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <IsPackable>false</IsPackable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="xunit.v3" Version="4.0.2" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\MyScreenRecorder.Platform.Linux\MyScreenRecorder.Platform.Linux.csproj" />
    <ProjectReference Include="..\..\src\MyScreenRecorder.Linux\MyScreenRecorder.Linux.csproj" ReferenceOutputAssembly="false" />
    <ProjectReference Include="..\MyScreenRecorder.Platform.Linux.TestHost\MyScreenRecorder.Platform.Linux.TestHost.csproj" ReferenceOutputAssembly="false" />
  </ItemGroup>

  <ItemGroup>
    <AssemblyAttribute Include="System.Runtime.Versioning.SupportedOSPlatformAttribute">
      <_Parameter1>linux</_Parameter1>
    </AssemblyAttribute>
    <AssemblyMetadata Include="LinuxAppDirectory" Value="$([MSBuild]::NormalizeDirectory('$(MSBuildThisFileDirectory)', '..', '..', 'src', 'MyScreenRecorder.Linux', 'bin', '$(Configuration)', '$(TargetFramework)', 'linux-x64'))" />
    <AssemblyMetadata Include="TestHostDirectory" Value="$([MSBuild]::NormalizeDirectory('$(MSBuildThisFileDirectory)', '..', 'MyScreenRecorder.Platform.Linux.TestHost', 'bin', '$(Configuration)', '$(TargetFramework)'))" />
    <AssemblyMetadata Include="RepositoryRoot" Value="$([MSBuild]::NormalizeDirectory('$(MSBuildThisFileDirectory)', '..', '..'))" />
  </ItemGroup>

</Project>
```

Reference tests (compiled and run during planning; the developer completes the classes with the remaining rows of Testing Requirements). H2's ffmpeg lookup in the reference reads only `tools/linux/ffmpeg`; the final test must also search `PATH` and use the skip text `needs an ffmpeg with lavfi and libx264 (tools/linux/ffmpeg or PATH)`. H2's argument list and the test host's stdio redirection were changed after the planning run (architecture review 2026-11-19); that exact combination was run in the review's scratchpad copy with ffmpeg 7.0.2 (probe log 16 k), not through the xunit class. L1's last assertion (the launcher leaves the child's `LC_ALL` as the caller set it; Decision Record 2026-11-19, locale) was also added after the planning run.

```csharp
using System;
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

    private static Process Sleep(string seconds = "30")
    {
        var start = new ProcessStartInfo("/bin/sleep") { UseShellExecute = false };
        start.ArgumentList.Add(seconds);
        return new Process { StartInfo = start };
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

    [Fact]
    public void Wrapped_start_rewrites_the_start_info_to_the_setpriv_shell_shim()
    {
        var setpriv = LinuxChildProcessLauncher.FindSetprivWithPdeathsig(Environment.GetEnvironmentVariable("PATH"), "/bin/sh", TimeSpan.FromSeconds(5));
        Assert.NotNull(setpriv);
        var launcher = new LinuxChildProcessLauncher(setpriv);
        using var process = Sleep();
        try
        {
            launcher.Start(process);
            Assert.Equal(setpriv, process.StartInfo.FileName);
            Assert.Equal(new[] { "--pdeathsig", "KILL", "--", "/bin/sh", "-c", Script, "sh", setpriv!, "/bin/sleep", "30" }, process.StartInfo.ArgumentList.ToArray());
            Assert.Equal(Environment.GetEnvironmentVariable("LC_ALL"), process.StartInfo.Environment.TryGetValue("LC_ALL", out var lcAll) ? lcAll : null);
        }
        finally
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }
    }

    [Fact]
    public void A_child_started_from_a_thread_that_ends_stays_alive()
    {
        var launcher = LinuxChildProcessLauncher.Create();
        Assert.True(launcher.UsesParentDeathSignal);
        using var process = Sleep();
        var thread = new Thread(() =>
        {
            launcher.Start(process);
            Thread.Sleep(500);
        });
        thread.Start();
        thread.Join();
        try
        {
            Thread.Sleep(2000);
            Assert.True(Alive(process.Id), "shim died");
            var children = Children(process.Id);
            Assert.Single(children);
            Assert.Equal("sleep", File.ReadAllText($"/proc/{children[0]}/comm").Trim());
            Assert.True(Alive(children[0]), "sleep died");
        }
        finally
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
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
        fallback.Start(second);
        Assert.True(Alive(second.Id));
        second.Kill();
        second.WaitForExit();
    }

    [Fact]
    public void Fallback_starts_unwrapped_and_KillUnwrapped_kills_the_tree()
    {
        var launcher = new LinuxChildProcessLauncher(null);
        var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("/bin/sleep 30 & wait");
        using var process = new Process { StartInfo = start };
        launcher.Start(process);
        try
        {
            Assert.Equal("/bin/sh", process.StartInfo.FileName);
            Thread.Sleep(300);
            var grandchild = Children(process.Id).Single();
            launcher.KillUnwrapped();
            Assert.True(process.WaitForExit(2000));
            Thread.Sleep(200);
            Assert.False(Alive(grandchild));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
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
            Assert.Throws<ArgumentException>(() => launcher.Start(process));
            Assert.Throws<InvalidOperationException>(() => process.Id);
            Assert.Equal(before, process.StartInfo.FileName);
        }
    }
}
```

```csharp
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using MyScreenRecorder.Audio;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Recording;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LauncherSegmentWriterTests : IDisposable
{
    private const string FakeFfmpeg = """
        #!/bin/sh
        for last; do :; done
        echo "segment warning" >&2
        printf 'seg' > "$last"
        echo total_size=1234
        while read -r line; do
          if [ "$line" = q ]; then break; fi
        done
        exit 0
        """;

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("msr-launcher-segment-");

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    private sealed class NoCaptures : IAudioCaptureFactory
    {
        public IAudioCapture Open(string deviceId, bool loopback) => throw new InvalidOperationException("no audio in this test");
    }

    [Fact]
    public async Task A_segment_started_from_a_pool_thread_stops_by_q_through_the_shim()
    {
        var ffmpeg = Path.Combine(_root.FullName, "ffmpeg");
        File.WriteAllText(ffmpeg, FakeFfmpeg.Replace("\r\n", "\n") + "\n");
        File.SetUnixFileMode(ffmpeg, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var parts = Path.Combine(_root.FullName, "parts");
        var launcher = LinuxChildProcessLauncher.Create();
        Assert.True(launcher.UsesParentDeathSignal);
        using var audio = new AudioEngine(new NoCaptures());
        var target = new CaptureTarget(TargetKind.Region, new System.Drawing.Rectangle(0, 0, 640, 480), "x", new[] { 1 });
        var writer = new SegmentWriter(ffmpeg, parts, 0, target, VideoQuality.P480, AudioQuality.Aac128, audio, Guid.NewGuid().ToString("N"), launcher, null!, new X11Grab(":0"));
        string? fault = null;
        writer.Faulted += f => fault = f;

        await Task.Run(writer.StartAsync, TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        var stop = Stopwatch.StartNew();
        await writer.StopAsync();
        stop.Stop();

        Assert.True(stop.Elapsed < TimeSpan.FromSeconds(5), "stop took " + stop.Elapsed + " (q did not reach the fake, the 15 s kill fallback ran)");

        Assert.Null(fault);
        Assert.Equal(3, writer.FinalBytes);
        Assert.Equal("seg", File.ReadAllText(Path.Combine(parts, "seg_000.mkv")));
        Assert.Contains("[seg_000] segment warning", File.ReadAllText(Path.Combine(parts, "ffmpeg.log")));
    }
}
```

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
public sealed class LauncherHostProcessTests
{
    private static string Metadata(string key) => typeof(LauncherHostProcessTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!;

    private static Process StartHost(params string[] arguments)
    {
        var executable = Path.Combine(Metadata("TestHostDirectory"), "MyScreenRecorder.Platform.Linux.TestHost");
        Assert.True(File.Exists(executable), "the test host is not built: " + executable);
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Remove("DOTNET_ROOT_X64");
        start.Environment["DOTNET_ROOT"] = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        return Process.Start(start)!;
    }

    private static int ReadChild(Process host)
    {
        var line = host.StandardOutput.ReadLine();
        Assert.True(line is not null && line.StartsWith("CHILD ", StringComparison.Ordinal), "host said: " + line + " stderr: " + (host.HasExited ? host.StandardError.ReadToEnd() : ""));
        return int.Parse(line!.Substring(6));
    }

    private static bool WaitGone(int pid, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            if (!LinuxChildProcessLauncherTests.Alive(pid)) return true;
            Thread.Sleep(10);
        }

        return !LinuxChildProcessLauncherTests.Alive(pid);
    }

    private static void KillQuietly(int pid)
    {
        try { using var p = Process.GetProcessById(pid); p.Kill(true); } catch { }
    }

    [Fact]
    public void AC1_a_child_started_from_a_pool_thread_is_alive_after_30_seconds()
    {
        using var host = StartHost("wrapped", "/bin/sleep", "120");
        var shim = 0; var sleep = 0;
        try
        {
            shim = ReadChild(host);
            Thread.Sleep(300);
            sleep = LinuxChildProcessLauncherTests.Children(shim).Single();
            Thread.Sleep(30_000);
            Assert.True(LinuxChildProcessLauncherTests.Alive(shim), "shim died");
            Assert.True(LinuxChildProcessLauncherTests.Alive(sleep), "sleep died");
            host.StandardInput.WriteLine();
            Assert.True(host.WaitForExit(5000));
            Assert.Equal(0, host.ExitCode);
            Assert.True(WaitGone(sleep, TimeSpan.FromSeconds(1)), "sleep outlived a normal host exit");
        }
        finally
        {
            if (!host.HasExited) { host.Kill(); host.WaitForExit(); }
            if (sleep != 0) KillQuietly(sleep);
        }
    }

    [Fact]
    public void AC2_ffmpeg_dies_within_1s_of_SIGKILL_of_the_host_and_leaves_a_valid_mkv()
    {
        var ffmpeg = Path.Combine(Metadata("RepositoryRoot"), "tools", "linux", "ffmpeg");
        Assert.SkipUnless(File.Exists(ffmpeg), "needs tools/linux/ffmpeg");
        var dir = Directory.CreateTempSubdirectory("msr-launcher-");
        var output = Path.Combine(dir.FullName, "seg_000.mkv");
        using var host = StartHost("wrapped", ffmpeg, "-hide_banner", "-loglevel", "error", "-y", "-re", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=15", "-map", "0:v", "-vf", "scale=-2:'min(720,ih)':flags=bicubic,format=yuv420p", "-c:v", "libx264", "-preset", "veryfast", "-crf", "28", "-g", "30", "-x264-params", "sliced-threads=1", "-progress", "pipe:1", "-nostats", output);
        var child = 0;
        try
        {
            var shim = ReadChild(host);
            Thread.Sleep(300);
            child = File.ReadAllText($"/proc/{shim}/comm").Trim() == "ffmpeg" ? shim : LinuxChildProcessLauncherTests.Children(shim).Single();
            Assert.Equal("ffmpeg", File.ReadAllText($"/proc/{child}/comm").Trim());
            Thread.Sleep(3000);
            host.Kill();
            var watch = Stopwatch.StartNew();
            Assert.True(WaitGone(child, TimeSpan.FromSeconds(1)), "ffmpeg alive 1 s after SIGKILL of the host");
            var (code, err) = Run(ffmpeg, "-hide_banner", "-i", output);
            Assert.Matches(new Regex(@"Duration: \d\d:\d\d:\d\d\.\d\d"), err);
            var (decodeCode, decodeErr) = Run(ffmpeg, "-v", "error", "-i", output, "-f", "null", "-");
            Assert.Equal(0, decodeCode);
            Assert.Equal(string.Empty, decodeErr);
        }
        finally
        {
            if (!host.HasExited) { host.Kill(); }
            host.WaitForExit();
            if (child != 0) KillQuietly(child);
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void AC3_fallback_children_are_unwrapped_and_die_on_normal_host_exit()
    {
        using var host = StartHost("fallback", "/bin/sleep", "120");
        var child = 0;
        try
        {
            child = ReadChild(host);
            Assert.Equal("sleep", File.ReadAllText($"/proc/{child}/comm").Trim());
            host.StandardInput.WriteLine();
            Assert.True(host.WaitForExit(5000));
            Assert.Equal(0, host.ExitCode);
            Assert.True(WaitGone(child, TimeSpan.FromSeconds(1)), "unwrapped child outlived ProcessExit");
        }
        finally
        {
            if (!host.HasExited) { host.Kill(); host.WaitForExit(); }
            if (child != 0) KillQuietly(child);
        }
    }

    private static (int, string) Run(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in arguments) start.ArgumentList.Add(a);
        using var p = Process.Start(start)!;
        var err = p.StandardError.ReadToEndAsync();
        var outp = p.StandardOutput.ReadToEndAsync();
        p.WaitForExit();
        return (p.ExitCode, err.Result);
    }
}
```

Contract with later stories:
- 2-3: the capability check and the concat/segment ffmpeg go through the launcher with `ArgumentList` and an absolute path; the Linux `FfmpegLocatorOptions` story decides what a relative `PATH` entry gives (today `ArgumentException` from `Start`, Decision Record).
- 3-1: the composition root creates **one** `LinuxChildProcessLauncher.Create()` at startup (after `SessionCheck`), passes it in `PlatformServices.ProcessLauncher`, shows `SetprivMissingWarning` when `UsesParentDeathSignal` is false, and adds the `linux` `AssemblyAttribute` (or a guard) to the Linux app csproj before calling it (CA1416). Linux smoke L7/L8 then check the real app. A wrapped `Start` whose `Process.Start` fails leaves the `StartInfo` rewritten and its `Win32Exception` names the setpriv path: never reuse that `Process` (accepted 2026-11-20).
- 3-2: the preview ffmpeg is a launcher child; `Process.Id` is the shell's PID. Stop it with `Kill(entireProcessTree: true)` (as `SegmentWriter` does): a plain `Kill()` kills only the shell, after which ffmpeg receives one `SIGTERM` and ends on its own, so `Exited` fires before ffmpeg is gone and stdout reaches EOF only when ffmpeg exits (probe log 16). Build a new `Process` for each preview start: after a failed wrapped `Start` the `StartInfo` stays rewritten (accepted 2026-11-20).
- 4-1: README runtime dependencies gain `/bin/sh` next to `setpriv`.
- Backlog 5-2 (orphan sweep): the shell's command line also contains the `.parts` path; match on ffmpeg processes only.

### File Structure Requirements
- CREATE `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs`
- UPDATE `src/MyScreenRecorder.Platform.Linux/MyScreenRecorder.Platform.Linux.csproj` (second `InternalsVisibleTo`)
- CREATE `tests/MyScreenRecorder.Platform.Linux.TestHost/MyScreenRecorder.Platform.Linux.TestHost.csproj`, `Program.cs`
- CREATE `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxChildProcessLauncherTests.cs`, `SetprivCheckTests.cs`, `LauncherSegmentWriterTests.cs`, `LauncherHostProcessTests.cs`
- UPDATE `tests/MyScreenRecorder.Platform.Linux.Tests/MyScreenRecorder.Platform.Linux.Tests.csproj`
- UPDATE `MyScreenRecorder.sln` (through `dotnet sln add`), `CLAUDE.md`, `docs/planning/linux-build-architecture.md` (§3.2 row, §5.1 decided form), `docs/planning/epics-linux-build.md` (4-1 dependency list gains `/bin/sh`; hand-off lines in 2-3, 3-1, 3-2; backlog 5-9), `docs/implementation/sprint-status.yaml` (2-2 comment; 5-9 backlog row) — all done in planning/review
- NOT changed: `src/MyScreenRecorder/**`, `src/MyScreenRecorder.Core/**`, `tests/MyScreenRecorder.Core.Tests/**`, `src/MyScreenRecorder.Linux/**`, `README.md`, `build.ps1`, `.github/**`, `global.json`, `.gitignore` (`tools/` is already ignored).

### Testing Requirements

Sources: **§5.1** = architecture §5.1 (as amended 2026-11-18 and 2026-11-19); **§4** = the `IChildProcessLauncher` contract (architecture §4 and the interface docstring); **epic** = `docs/planning/epics-linux-build.md` story 2-2; **probe N** = Probe log item N (machine behaviour measured during planning); **caller** = the Core caller line named; **story** = a decision of this story's Decision Record (no external owner).

#### Group L — `LinuxChildProcessLauncherTests` (not Integration; needs `setpriv` with `--pdeathsig`)

| # | Input | Expected | Source |
|---|---|---|---|
| L1 | `new LinuxChildProcessLauncher(<found setpriv>)`, start `/bin/sleep 30` with `LC_ALL` removed from its start-info environment | `FileName == <setpriv>`; `ArgumentList` equals `--pdeathsig`, `KILL`, `--`, `/bin/sh`, `-c`, `p=$1; shift; "$p" --pdeathsig TERM -- "$@"; exit $?`, `sh`, `<setpriv>`, `/bin/sleep`, `30` (the script literal is in the test, not the constant); the start-info environment still has no `LC_ALL` entry (the launcher does not change the locale; changed in development from "equals the test process's", which held nothing when the test process runs with `LC_ALL=C`) | story (wrap form, decided 2026-11-19; locale decision 2026-11-19), probe 9, 11 |
| L2 | `Create()`; start `/bin/sleep 30` from a `new Thread` that sleeps 0.5 s after `Start` and ends; wait 2 s | the started process is alive; it has exactly one child, `comm` `sleep`, alive | §5.1 trap, probe 2, 3; Trap 3 |
| L3 | wrapped `/bin/sleep 30`; read `/proc/<Id>/comm` and its child; `Kill(entireProcessTree: true)` | `comm` `sh`, one child `sleep`; both gone within 2 s | §5.1 ("`Process.Id` is the shell's PID; `Kill(entireProcessTree: true)` reaches ffmpeg"), probe 12; caller `SegmentWriter.cs:133` |
| L4 | wrapped `/bin/sh -c 'read -r line; [ "$line" = q ] && exit 7; exit 1'`, `RedirectStandardInput`; write `q\n` | `WaitForExit(5000)` true; `ExitCode == 7` (7 ≠ 0 and ≠ 1 tells a lost exit code from a passed one) | caller `SegmentWriter.cs:292` (stop by `q`), `RecordingSession.cs:402-406` (exit code), probe 12 |
| L5 | wrapped `/nonexistent/ffmpeg` with `RedirectStandardError` and `start.Environment["LC_ALL"] = "C"` (the expected text is the untranslated one) | `Start` does not throw; exit code 127; stderr = `setpriv: failed to execute /nonexistent/ffmpeg: No such file or directory\n` | probe 5; Decision Record (failure mode) |
| L6 | fallback; start `/bin/sh -c "/bin/sleep 30 & wait"`; after 0.3 s `KillUnwrapped()` | `FileName` stays `/bin/sh` and `ArgumentList` stays `-c`, `/bin/sleep 30 & wait` (AC3; added after QA 2026-11-20); the shell exits within 2 s; its grandchild `sleep` is gone | §5.1 fallback ("`Kill(true)`"), story |
| L7 | fallback; start `/bin/sleep 0.1` and wait for its exit; start `/bin/sleep 30`, kill it, wait, dispose it; start `/bin/sleep 30` | after the third start `TrackedCount == 1` (the exited and the disposed entries were pruned) | story (list bounded) |
| L8 | `new LinuxChildProcessLauncher("/nonexistent/setpriv")`, start `/bin/sleep 30`; fallback start of `/nonexistent/x`; then fallback start `/bin/sleep 30` | `Win32Exception`, `NativeErrorCode == 2` both times; `TrackedCount == 0` after the failed fallback start; the last start works (alive) | §4 ("throws whatever `Process.Start` throws"), §5.1 ("exceptions are delivered to the caller, never end the thread") |
| L9 | theory ×4, each with `Create()` and with fallback: `UseShellExecute = true`; `Arguments = "30"`; `FileName = "sleep"`; `FileName = "./sleep"` | `ArgumentException`; `process.Id` throws `InvalidOperationException`; `StartInfo.FileName` unchanged | story; §4 (throw only when not started) |
| L10 | `Create()`; 8 threads released by one `Barrier`, each starts `/bin/sleep 30` | 8 distinct `Id`s; each alive right after its `Start` returned | §4 ("may be called from any thread", "does not return before the process has started") |
| L11 | `Create()` on this machine; `new LinuxChildProcessLauncher(null)` | `UsesParentDeathSignal` true; false | probe 1; story |
| L12 | `LinuxChildProcessLauncher.SetprivMissingWarning` | equals the literal `WARNING: setpriv not found; ffmpeg may outlive a crash` | §5.1 (text verbatim) |
| L13 | `Create()`; wrapped `/bin/sh -c 'printf "%s\0" "$@"' sh <16 arguments>` with `start.Environment["PATH"] = ""`; arguments `a b`, empty, `q'"`, `$HOME`, `x<newline>y`, `-x`, `--`, `*`, `back\slash`, `ünï€😀`, `  lead`, `tab<tab>here`, `--pdeathsig`, `;exit 3`, `` `id` ``, `$(id)` | exit 0; stdout ends with NUL; the NUL-separated fields equal the 16 arguments exactly | §5.1 ("arguments (verbatim)"; the inner `setpriv` is called by its absolute path, so the child's `PATH` does not matter); added after QA 2026-11-20 |

#### Group C — `SetprivCheckTests` (`FindSetprivWithPdeathsig(path, shell, timeout)`; fake `setpriv` scripts written into temp dirs created in the constructor body, mode 0700, deleted in `Dispose`; `/bin/sh` scripts, `#!/bin/sh` first line; every fake, and E1's fake ffmpeg, is written by `LinuxChildProcessLauncherTests.WriteExecutable`, which copies the text with a `/bin/cp` child: a write handle held by the test process leaks into children that parallel tests fork, and exec of the fake then fails with `ETXTBSY`, added in development)

| # | Input | Expected | Source |
|---|---|---|---|
| C1 | real `PATH`, `/bin/sh`, 5 s | `/usr/bin/setpriv` on this machine (assert: not null, `File.Exists`, file name `setpriv`) | probe 1 |
| C2 | `PATH = <dirA>`, `dirA/setpriv` prints ` --pdeathsig keep|clear|<signame>`, exits 0 | `<dirA>/setpriv` | §5.1 ("`--help` output contains `--pdeathsig`"), probe 1 (real line 24) |
| C3 | `dirA/setpriv` prints ` --reuid <id>` only, exits 0 | null | §5.1 |
| C4 | `dirA/setpriv` prints the `--pdeathsig` line, exits 1 | null | story (exit 0 required) |
| C5 | theory ×3: `PATH` null; `""`; `"/nonexistent-msr-dir"` | null | story |
| C6 | real `PATH`, shell `/nonexistent/sh` | null | story (the shim needs the shell) |
| C7 | `PATH = "<relative dir>:<dirA>"`, where `<cwd>/<relative dir>/setpriv` (a unique name such as `msr-rel-<guid>`, created under the test's current directory, deleted in `Dispose`) is a **good** fake (prints the `--pdeathsig` line, exits 0) and `dirA/setpriv` is good too | `<dirA>/setpriv` (with the `IsPathRooted` skip removed the relative candidate would qualify first and the result would be `<relative dir>/setpriv`, which is what kills G15's third mutant; a relative fake that does not qualify would let that mutant survive) | story (relative entries skipped) |
| C8 | `dirA/setpriv` is `echo $$ > <dirA>/pid; exec sleep 10` (the `exec` makes the recorded PID the sleeping process, so the passing run leaves no orphan `sleep`); timeout 500 ms | null within 3 s; the PID in `dirA/pid` is gone (killed) | story (5 s timeout in production, injected here) |
| C9 | `PATH = <dirB>:<dirA>`, `dirB/setpriv` lacks `--pdeathsig`, `dirA/setpriv` has it | `<dirA>/setpriv` | story (first qualifying entry) |
| C10 | `PATH = <dirA>`, `dirA/setpriv` prints the `--pdeathsig` line only when `[ "$LC_ALL" = C ]` and otherwise prints ` --reuid <id>`; exits 0 either way. First line of the test: `Assert.SkipWhen(Environment.GetEnvironmentVariable("LC_ALL") == "C", "the test process already runs with LC_ALL=C")` (the dev machine has `LC_ALL` unset, so it runs there) | `<dirA>/setpriv` | story (locale decision 2026-11-19: the check runs `--help` with `LC_ALL=C`) |
| C11 | `PATH = <dirA>`, `dirA/setpriv` prints the `--pdeathsig` line and exits 0 but has mode 0600 (no execute permission) | null (`Process.Start` throws `Win32Exception` inside the check; the catch turns it into "does not qualify") | story (decided by the orchestrator 2026-11-20; "any exception means does not qualify") |

#### Group E — `LauncherSegmentWriterTests` (not Integration)

| # | Input | Expected | Source |
|---|---|---|---|
| E1 | fake ffmpeg script (text in the reference test), `SegmentWriter` with `Create()`, no audio (`HasAudio` false, so `IAudioPipeFactory` is not used: `null!`), `X11Grab(":0")`, `StartAsync` through `Task.Run`, 0.5 s, `StopAsync` | stop within 5 s (the `q` path; the kill fallback would take 15 s, `SegmentWriter.cs:314`); no `Faulted`; `FinalBytes == 3`; `seg_000.mkv` = `seg`; `ffmpeg.log` contains `[seg_000] segment warning` | caller `SegmentWriter.cs` (1-2 test S1 shape), global rule (drive the builder and the launcher with real collaborators) |

#### Group H — `LauncherHostProcessTests` (`[Trait("Category", "Integration")]`; child = the test host apphost)

| # | Host arguments | Expected | Source |
|---|---|---|---|
| H1 | `wrapped /bin/sleep 120` | `CHILD <pid>`; after 30 s the shell and its `sleep` are alive; after a line on stdin the host exits 0 within 5 s and the `sleep` is gone within 1 s | epic AC1; §5.1; probe 3 (pool thread retires at 20.05 s) |
| H2 | `wrapped <ffmpeg> …` (AC2 line: the production tail of `SegmentWriter.BuildStartInfo`, child stdio redirected and drained by the host), 3 s, `host.Kill()` | the `ffmpeg` process gone within 1 s; `Duration: \d\d:\d\d:\d\d\.\d\d` in `ffmpeg -hide_banner -i`; `-v error … -f null -` exit 0, stderr empty; skipped only without ffmpeg | epic AC2; §5.1 (single `TERM` → valid MKV); probe 8, 9 |
| H3 | `fallback /bin/sleep 120` | `CHILD <pid>` with `comm` `sleep`; after a line on stdin the host exits 0 and the `sleep` is gone within 1 s | epic AC3; §5.1; probe 10 |

Planning run (copy of the repository, reference texts above): `LinuxChildProcessLauncherTests` 8 (L1, L2, L6, L8, L9×4), `LauncherSegmentWriterTests` 1, `LauncherHostProcessTests` 3: all green; whole Linux test project `total: 51, failed: 0`; solution non-integration `total: 342`; H2 three extra runs green.

#### Guard checks (run each once on a copy; each must fail the named test for that reason; record the actual failure message; "planning run" is what happened in the planner's copy)

| # | Mutation (one at a time) | Must fail | Planning run |
|---|---|---|---|
| G1 | `Start`: replace the queue/task lines with `process.Start();` (start on the calling thread) | L2 (`shim died`), H1 (`shim died` after ~20 s) | killed: L2 (after the Trap 3 fix), H1 |
| G2 | `Wrap`: `--pdeathsig, TERM, --, file` (architecture's direct form, no shim) | H2 on the `Duration` assertion (H2 locates ffmpeg as the process itself or its child, so it fails for the MKV, not for the tree shape); L1 | killed 3 of 3: H2 `Assert.Matches() Failure ... Duration` |
| G3 | `ShimScript`: inner `--pdeathsig KILL` | H2 (`Duration`) | killed: H2 |
| G4 | outer `KILL` → `TERM` | L1 only (behaviourally equivalent on this machine: the shell dies on `TERM` too unless it ignores it) | not run (run it; expect L1 only) |
| G5 | constructor: `ProcessExit +=` line removed | H3 (`unwrapped child outlived ProcessExit`) | killed: H3 |
| G6 | `Start`: `Track(process)` removed | L6, H3, L7 | not run (run it) |
| G7 | `KillUnwrapped`: `entireProcessTree: false` | L6 (grandchild alive) | not run (run it) |
| G8 | `KillUnwrapped`: body of the loop emptied | L6, H3 | not run (run it) |
| G9 | `Track`: `RemoveAll(HasEnded)` removed | L7 | not run (run it) |
| G10 | `HasEnded`: `catch { return true; }` → `return false` | L7 (disposed entry kept) | not run (run it) |
| G11 | `Start`: each of the three `ArgumentException` checks removed (three mutants) | L9 row `shell` / `arguments` / `bare`+`relative` | not run (run them) |
| G12 | `Start`: the wrap skipped (`if (false)`) | L1, L3, H2 | not run (run it) |
| G13 | `SpawnLoop`: `catch` removed | L8 crashes the test host (unhandled `Win32Exception` on `msr-process-spawn`): counts as killed | not run (run it under `timeout`) |
| G14 | `SpawnLoop`: `started.SetResult()` removed | every `Start` hangs: the run is ended by `timeout`; counts as killed | not run (run it under `timeout`) |
| G15 | `FindSetprivWithPdeathsig`: shell check removed / empty-`PATH` check removed / `IsPathRooted` skip removed / `&& HelpListsPdeathsig` removed (four mutants) | C6 / C5 / C7 / C3 | not run (run them) |
| G16 | `HelpListsPdeathsig`: `ExitCode == 0` removed / `Contains` removed / `WaitForExit(timeout)` → `WaitForExit()` / `finally` kill removed (four mutants) | C4 / C3 / C8 (elapsed) / C8 (PID alive) | not run (run them) |
| G17 | `Wrap`: the loop that appends the original arguments removed | L1, E1 (`FinalBytes` 0 or fault) | not run (run it) |
| G18 | `UsesParentDeathSignal` negated | L11, H1/H2 (host exits 2) | not run (run it) |
| G19 | `Create`: `PATH` replaced by `""` | L11, L2, H1, H2 | not run (run it) |
| G20 | `SetprivMissingWarning` text changed by one word | L12 | not run (run it) |
| G21 | `ShimScript`: `; exit $?` removed | L1 only on this machine (dash; Trap 4) | not run (run it; expect L1 only) |
| G22 | `HelpListsPdeathsig`: the `start.Environment["LC_ALL"] = "C"` line removed | C10 (null instead of `<dirA>/setpriv`) | not run (run it) |
| G23 | `Wrap`: adds `start.Environment["LC_ALL"] = "C"` (the forbidden widening) | L1 (`LC_ALL` assertion) | not run (run it) |
| G24 | test host: the three `Redirect…` flags and the two `Drain` calls removed | none expected (H2 passes either way with ffmpeg 7.0.2, probe log 16 a); record the H2 result: it documents that the redirection is not held by a test but by the Contract Guardrail text | not run (run it) |
| G25 | `HelpListsPdeathsig`: `catch` narrowed to `InvalidOperationException` (added 2026-11-20) | C11 (`Win32Exception` escapes the check) | — |
| G26 | the three `Assert.SkipWhen(OperatingSystem.IsWindows(), …)` conditions inverted (test files) | the run reports 30 skipped instead of 0 (the skip is the one that applies to these 30 tests) | — |
| G27 | `ShimScript`: `"$@"` unquoted (QA M1) | L13, L1, L4 | — |
| G28 | `Wrap`: inner `setpriv` passed as the bare name `setpriv` (QA M3) | L13 (empty child `PATH`), L1 | — |
| G29 | fallback inserts `-e` at the front of `ArgumentList` | L6 (`ArgumentList` assertion), H3 | — |

Survivors allowed only with a reason: G24 (the redirection exists to reproduce production I/O; no failure is known to depend on it); the `lock` in `KillUnwrapped`/`Track`/`TrackedCount` (concurrency between `ProcessExit` and a late `Start`; no deterministic input); G4 and G21 behaviour (equivalent on this machine, held by L1's exact list). A guard that no test reaches is either dead or untested: build an input that reaches it before deleting it; stop and ask if none exists.

### Previous Story Intelligence (1-2, 2-1, done)
- 1-2 hand-off (Decision Record 2026-11-03, Review Findings): `Start` throws only when the process did not start; `SegmentWriter` disposes without kill on a throw; "A launcher that starts the process and then throws leaves it running" was deferred to the 2-x launchers: this story holds it by construction (nothing after the start can throw).
- 2-1: the process-test pattern (`DOTNET_ROOT` derivation, removing `DOTNET_ROOT_X64`, build-order `ProjectReference` with `ReferenceOutputAssembly="false"`, `AssemblyMetadata` for directories, kill in `finally` then wait). QA findings there: tests that left a guard unreached (P5m), a helper that inherited `DOTNET_ROOT_X64`, a skip condition that did not cover an unreachable display. The guard table above names a test for every branch for the same reason.
- 2-1 hand-off: "Whoever adds the first native wrapper (2-2) decides how `[SupportedOSPlatform("linux")]` is applied without `CA1416` warnings": decided (Decision Record).
- Test-first worked in every story; guard checks are run on a copy with `--no-incremental`; run `dotnet test` from the repository root (the root `global.json` selects Microsoft Testing Platform; from another directory `dotnet test` falls back to VSTest and fails, planning observation).

### Git Intelligence Summary
- `4cf04a1` merge PR #6 (2-1 QA fixes) is HEAD of `origin/main` · `a55c082` merge PR #5 (2-1) · `d1750c1` merge PR #4 (1-4) · `df93a35` merge PR #3 (1-2: `IChildProcessLauncher`, `JobObjectProcessLauncher`, `SegmentWriter`/`RecordingSession` in Core). No commit since 1-2 touched `IChildProcessLauncher.cs`, `SegmentWriter.cs` or `RecordingSession.cs` launcher lines.

### Latest Stack Information
- .NET SDK 10.0.403 (`~/.dotnet`), runtime 10.0.14; `net10.0`; `xunit.v3` 4.0.2 on Microsoft Testing Platform. util-linux 2.39.3 (`setpriv`), dash 0.5.12 (`/bin/sh`), bash 5.2.21, kernel 6.8.0-149, glibc 2.39. No ffmpeg installed; the tests use the pinned BtbN `ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz` (tag `autobuild-2026-10-31-12-59`) in `tools/linux/` (Task 1); the probes used ffmpeg 7.0.2 (johnvansickle static). ffmpeg's signal counting (`received_nb_signals`, `> 3` hard exit, interrupt callback `received_nb_signals > transcode_init_done`) was observed on 7.0.2 only; H2 re-checks it with the pinned BtbN 9.0.2 binary.

### Probe log (session scratchpad; the repository was not modified)
1. Tools: `setpriv --version` → `setpriv from util-linux 2.39.3`; `setpriv --help | grep -n pdeathsig` → `24: --pdeathsig keep|clear|<signame>`, exit 0; with `LC_ALL=de_DE.UTF-8` still 1 match (no evidence about translations: that locale is not installed, see Decision Record "Availability check"); `which ffmpeg ffprobe` → none; `tools/` absent; found `/home/timmy/Desktop/apps/video-converter/node_modules/ffmpeg-static/ffmpeg` (7.0.2 static: `lavfi`, `testsrc2`, `libx264`, `x11grab`) and flatpak runtime copies (not usable from the host).
2. Fork thread: `strace -f -e trace=vfork,clone,clone3,execve,prctl` of a probe that calls `Process.Start` from a second thread: `<tid of that thread> vfork(...)`, then `execve("/usr/bin/setpriv", ["setpriv","--pdeathsig","TERM","--","sleep","60"])`, `prctl(PR_SET_PDEATHSIG, SIGTERM) = 0`, `execve("/usr/bin/sleep", ...)`. .NET resolves `setpriv` to the full path before `execve`.
3. Pool thread: `Task.Run(start).Result` then wait on the main thread: wrapped child died after **20.05 s**; with `DOTNET_ThreadPool_ThreadTimeoutMs=2000` (and `=0x7D0`) after 2.01 s. With `await Task.Run(start)` in an async `Main` followed by a busy wait, the child survived 45 s (Trap 2). A dedicated thread fed by a `BlockingCollection`, called from a `Task.Run` continuation: child alive after 35 s. Unwrapped from `Task.Run`: alive after 30 s.
4. Short-lived thread: wrapped child of a thread that printed a line and ended: died at 0.00 s after `Join`; unwrapped: alive after 5 s. In the xunit host a thread that ended immediately after `Start` left the child alive (start race, Trap 3; reproduced with mutant G1 on the first L2 version).
5. `setpriv --pdeathsig TERM -- /nonexistent` → `setpriv: failed to execute /nonexistent: No such file or directory`, exit 127; a non-executable file → `Permission denied`, exit 126. Unwrapped `Process.Start("/nonexistent/ffmpeg")` → `System.ComponentModel.Win32Exception`, `NativeErrorCode` 2, message `An error occurred trying to start process '/nonexistent/ffmpeg' with working directory '...'. No such file or directory`.
6. Single `kill -TERM` of ffmpeg (`-re -f lavfi -i testsrc=320x240 … libx264 …mkv`) at 3 s and 6 s: exit 255, valid file (`Duration: 00:00:03.53` / `00:00:06.53`). A .NET host (12 threads) that started the same ffmpeg wrapped directly, `kill -9` of the host at 3 s: ffmpeg gone after 0.5 s but **0 bytes**; `strace` of that ffmpeg: two `SIGTERM` (`si_pid` = host), then `Error writing trailer: Immediate exit requested`, `Error closing file`, `exit_group(255)`.
7. Signal counter (C program, handler `n++`, writes `n` after 1 s of quiet) started through `setpriv --pdeathsig TERM` by a .NET host on a dedicated thread, host `kill -9`: 12-thread host: 3,2,2,2,2 and 1,2,2,2,2,2,2,2,2,2 (15 runs); 32-thread host: 5,9,8,3,2, then 1,1, then 1,2,2,2,3,3,4,5,5,7 (17 runs). Total 32 runs: 4 with one signal, 28 with two or more, maximum 9. Through the `/bin/sh` shim (shell with `--pdeathsig` of the host, counter child with `--pdeathsig TERM`): **1 in 16 of 16** runs (14 with a 32-thread host, 2 with 12 threads).
8. ffmpeg (`testsrc2=1280x720`, `-re`, libx264 veryfast) with 1, 2, 4 `SIGTERM`s from a shell 2 ms apart: 1 → exit 255, 1 124 623 bytes, `Duration: 00:00:04.53`; 2 → exit 255, 0 bytes, `Error writing trailer: Immediate exit requested`; 4 → exit 123, 0 bytes, `Received > 3 system signals, hard exiting`. A file without trailer (ffmpeg `kill -9` at 8 s, 720p): 1 048 576 bytes, `Duration: N/A`, decode prints `File ended prematurely`, exit 0 (so the AC2 check uses the `Duration` line, not only the decode exit code).
9. ffmpeg after `kill -9` of the host, `-x264-params sliced-threads=1`: direct wrap, 32-thread host, 720p, 3 s: 0 bytes in 5 of 5 (gone after 6–880 ms); shim, 32-thread host: 720p 5 of 5 valid (`Duration: 00:00:04.07`, decode 0 error lines, gone after 204–209 ms), 2560×1440 3 of 3 valid (gone after 235–236 ms); shim, 12-thread host, 320×240: 3 of 3 valid (186–187 ms). Idle Linux app (`src/MyScreenRecorder.Linux` apphost on `DISPLAY=:0`): 19 threads.
10. `ProcessExit` handler that kills an unwrapped child (`env --default-signal=INT,QUIT,TERM,HUP`): `Main` returns → fired, child dead; `Environment.Exit(3)` → fired, dead; unhandled exception → exit 134, not fired, child alive; `SIGTERM` → exit 143, not fired, alive; `SIGINT` → 130, not fired, alive; `SIGHUP` → 129, not fired, alive; `SIGQUIT` → 131, not fired, alive; `SIGKILL` → 137, not fired, alive.
11. `sh -c 'p=$1; shift; "$p" --pdeathsig TERM -- "$@"' sh /usr/bin/setpriv /bin/sleep 3` with dash: the process stays `sh` with one child, with and without `; exit $?`; with `bash -c` (5.2.21): without `; exit $?` the process is `sleep` (exec'd, no shell), with it `bash` with one child.
12. Shim from .NET (`setpriv --pdeathsig KILL -- /bin/sh -c '...' sh <ffmpeg> …`, stdin/stdout/stderr redirected): `Process.Id` → `comm` `sh`, `/proc/<id>/task/<id>/children` → one PID, `comm` `ffmpeg`; `q\n` on stdin → exit 0, `Exited` raised, stdout contains `progress=end`, stderr empty, 68 631-byte file; `Kill(entireProcessTree: true)` → shell and ffmpeg gone, exit 137; bad option → exit 8 with ffmpeg's message; short run → exit 0; missing file → exit 127 with the setpriv message.
13. Reference implementation in a repository copy: `[SupportedOSPlatform("linux")]` on the class → 18 `CA1416` warnings in the tests; the csproj `AssemblyAttribute` item in the test project → 0 warnings (the test host got the same item). `dotnet sln add --solution-folder tests …TestHost`: 1 project pair, 12 configuration lines, 1 nested-project line. `dotnet build MyScreenRecorder.sln -c Debug --no-incremental`: 0 warnings, 0 errors. Linux test project 51/51 (39 + 12 reference tests); solution non-integration 342/342. Mutants G1, G2 (×3), G3, G5 killed as recorded in the guard table.
14. `strace -e trace=kill` of `Process.Kill()` on a child: `kill(<pid>, SIGKILL)`, exit code 137.
15. BtbN pin (2026-11-19): `curl -sSL https://api.github.com/repos/BtbN/FFmpeg-Builds/releases?per_page=60` lists `autobuild-2026-10-31-12-59` (published 2026-10-31T12:59:47Z, 49 assets) among daily tags and month-end tags back to `autobuild-2024-12-31-13-02`; `gh release view autobuild-2026-10-31-12-59 -R BtbN/FFmpeg-Builds --json tagName,publishedAt,isPrerelease` → `isPrerelease: false`. Three sources agree on the sha256 of `ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz`: the release's `checksums.sha256` (downloaded, 5 728 bytes, line `73e29a56974ae5a651133a04584c7483b21afe941e17dc91d79814a758b608d3  ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz`), the GitHub API asset `digest` (`sha256:73e29a56974ae5a651133a04584c7483b21afe941e17dc91d79814a758b608d3`), and the API digest of `checksums.sha256` itself (`sha256:7d2e17125fcd15c8165ad735c7088e9bff6027a44a5f9d8fcca95cbbfff1b77f`, equal to `sha256sum` of the downloaded file). `curl -sSIL` of the asset URL: `301` → `github.com/FFmpeg-Builds/FFmpeg-Builds/…` → `302` → `200`, `content-length: 153175100`. Layout: the archive streamed through `tar -tvJ` (not saved) lists `ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0/bin/ffmpeg` (173 534 088 bytes, mode 0755), `bin/ffplay`, `bin/ffprobe` (173 300 552 bytes), then `man/`. The full archive was not saved and the binary was not run during planning; Task 1 verifies the checksum and the version line.
16. Architecture review (2026-11-19, session scratchpad `arch-review/`, ffmpeg 7.0.2 johnvansickle static, reference launcher of the planning copy): (a) a host that starts ffmpeg through `LinuxChildProcessLauncher.Create()` with stdin/stdout/stderr redirected and drained like `SegmentWriter`, production tail `-progress pipe:1 -nostats`, 720p, 20 extra threads, `kill -9` of the host at 3 s: 3 of 3 valid (`Duration: 00:00:04.07`, decode 0 error lines), ffmpeg gone 262–273 ms; same without redirection 2 of 2. (b) Arguments through the shim (dash and bash): `a b`, `q'"`, `$HOME`, a newline, an empty string, `-x`, `--`, `*`, a backslash and a file path with a space and a leading-`-` name all arrive verbatim. (c) Environment (`env -i A=1 B-C=2 PATH=… __COMPAT_LAYER=x`, wrapped vs. direct `env`): dash drops `B-C=2` and adds `PWD`; bash keeps `B-C` and adds `PWD`, `SHLVL=1`, `_=/usr/bin/setpriv`. (d) `locale -a` lists only `C`, `C.utf8` and `en_*`; no `util-linux.mo` is installed; `LC_ALL=ru_RU.UTF-8`/`de_DE.UTF-8` print the English text. (e) A child that dies from `SIGSEGV`/`SIGTERM` while the shell lives: dash prints `Segmentation fault (core dumped)` / `Terminated` on stderr, exit 139 / 143. (f) An executable text file without `#!` is run by `/bin/sh` when wrapped (glibc `execvp` `ENOEXEC` fallback; exit 0). (g) Failed wrapped start of `/nonexistent/ffmpeg` through the launcher, 10 runs: `Exited` 1.46–1.67 ms after `Start` returned, exit 127. (h) `kill -9` of the shim shell alone: the child gets one `SIGTERM` and ends. (i) A signal sent to the whole process group of the host (host started under `setsid` with default dispositions, production I/O and args): `SIGINT` 2 of 2 and `SIGTERM` 3 of 3 → 0-byte segment, ffmpeg gone ~218 ms (ffmpeg gets the group signal plus the shim's `SIGTERM` = two signals, Trap 1); `SIGHUP` → 0 bytes in 9 ms, and a single `SIGHUP` kills an unwrapped ffmpeg too (exit 129, 0 bytes: ffmpeg has no `SIGHUP` handler). An unwrapped ffmpeg with a single `SIGTERM` → valid (exit 255). (j) `ProcessExit` on `SIGTERM`/`SIGINT` re-checked with the planning probe: not fired, child alive (exit 143/130). (k) Revised test host (the Contract Guardrail `Program.cs`: child stdio redirected, stdout/stderr drained on dedicated threads), built against the planning copy's launcher: `wrapped /bin/sleep 120` → shim alive after 30 s; the same host with the start done on the pool thread (G1 shape) → shim died at 20 s; `wrapped <ffmpeg>` with the AC2 argument list, `kill -9` of the host at 3 s: 3 of 3 `Duration: 00:00:04.07`, decode stderr empty, ffmpeg gone 215–224 ms.

### References
- [Source: `docs/planning/epics-linux-build.md` - §1 NFR2, NFR4; §2 Working rules (ffmpeg before 4-1: ask the user); §3 DoD; §5 L7, L8; §6 story 2-2 (AC1–AC3, hand-off from 1-2), 2-3, 3-1, 4-1; §7 Sequencing]
- [Source: `docs/planning/linux-build-architecture.md` - §2 D7, D9, D10; §3.2, §3.3; §4 `IChildProcessLauncher`; §5.1 (amended 2026-11-18); §5.5 (stop by `q`; 255 after a signal); §6 facts (amended)]
- [Source: `src/MyScreenRecorder.Core/Platform/IChildProcessLauncher.cs`; `src/MyScreenRecorder.Core/Recording/SegmentWriter.cs:76-106,128-145,178,284-325`; `RecordingSession.cs:113-127,165-168,194-196,298-312,345-430`; `FfmpegLocator.cs:28-52,115-140`; `src/MyScreenRecorder.Core/Controller/RecorderController.cs:103-108,225-227`; `src/MyScreenRecorder/Platform/Windows/JobObjectProcessLauncher.cs`; `MainWindow.xaml.cs:29` at `4cf04a1`]
- [Source: `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs` (`CreateStartInfo`, kill in `finally`), `MyScreenRecorder.Platform.Linux.Tests.csproj`; `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs` (script shape), `SegmentWriterTests.cs` (S1 shape) at `4cf04a1`]
- [Source: `docs/implementation/1-2-recording-pipeline-into-core.md` - Decision Record 2026-11-03 (launcher contract), Review Findings (deferred launcher-throws item); `docs/implementation/2-1-linux-projects-skeleton.md` - Decision Record, Traps 1 and 6, Contract with later stories, Review Findings]
- [Source: `CLAUDE.md` - Commands, Tests bullets, Architecture, Conventions (resource/busy-flag rule, HOME/XDG test rule)]

## Dev Agent Record

### Agent Model Used

Claude Opus 5.5 (developer agent, `agile-dev` story mode), 2026-11-19. Baseline: `4cf04a1cd16ad6466ce40d767dfa2b61b5418a69` (branch `feat/linux-2-2-linux-process-launcher`, no upstream, `branch.<name>.merge` empty).

### Debug Log References

- Task 1: `setpriv from util-linux 2.39.3`; `setpriv --help` lists ` --pdeathsig keep|clear|<signame>`; `readlink -f /bin/sh` → `/usr/bin/dash`. BtbN download: `curl` exit 0; `sha256sum -c` → `tools/linux/ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz: OK`; archive extracted and deleted. `ls -l tools/linux`: `ffmpeg` 173534088 and `ffprobe` 173300552 bytes, both `-rwxr-xr-x`; version line `ffmpeg version n9.0.2-39-g7adfbe40dc-20261031`; `testsrc2` one line; `grep -w libx264` printed two lines (`libx264` and `libx264rgb`), `grep -E '^ \S+ libx264 '` one line (Task 1 text corrected); `git status --short tools` empty.
- Baseline: `dotnet build MyScreenRecorder.sln -c Debug` 0 warnings, 0 errors; solution non-Integration `total: 333, failed: 0`; Linux project `total: 39, failed: 0, skipped: 0`. (`dotnet` is in `~/.dotnet`, not on the agent shell's `PATH`; every command ran with `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet`.)
- Task 2: `dotnet sln add --solution-folder tests …TestHost`: one `Project`/`EndProject` pair, 12 configuration lines, one `NestedProjects` line under `{0AB3BF05-…}` (`tests`), nothing else.
- Red step (Task 3): the test host fails first through the build-order reference (`Program.cs(17,26): error CS0103` and `(18,31): error CS0246`, 2 errors); the test project alone (`-p:BuildProjectReferences=false`) gives 1 error, `LinuxChildProcessLauncherTests.cs(32,20): error CS0246: The type or namespace name 'LinuxChildProcessLauncher' could not be found` (the compiler stops at the first unresolved member signature).
- Green (Task 5): first full Linux run `total: 70, failed: 0, succeeded: 70, skipped: 0`.
- Final verification (Task 8, after all review fixes): `dotnet build MyScreenRecorder.sln -c Debug --no-incremental` → `0 Warning(s) 0 Error(s)`; `-c Release --no-incremental` → `0 Warning(s) 0 Error(s)`. `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` three times → `total: 361, failed: 0, succeeded: 361, skipped: 0` each. `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` three times → `total: 70, failed: 0, succeeded: 70, skipped: 0` each (H2 ran with `tools/linux/ffmpeg`, not skipped); `--filter-trait "Category=Integration"` → `total: 10, failed: 0, skipped: 0`. `git diff --stat -- src/MyScreenRecorder src/MyScreenRecorder.Core tests/MyScreenRecorder.Core.Tests src/MyScreenRecorder.Linux .github build.ps1` and `git status --short` on those paths (plus `README.md`, `global.json`, `.gitignore`): empty.
- Repeated on 2026-11-20 after the last doc-claims fixes (class docstring and CLAUDE.md wording only): Debug and Release `--no-incremental` 0 warnings, 0 errors; solution non-Integration three times `total: 361, failed: 0, skipped: 0`; Linux project three times `total: 70, failed: 0, skipped: 0`; Integration `total: 10, failed: 0, skipped: 0`; the leftover check below gave the same empty result.
- After the QA fixes (2026-11-20): `dotnet build MyScreenRecorder.sln -c Debug --no-incremental` 0 warnings, 0 errors; solution non-Integration three times `total: 363, failed: 0, skipped: 0`; Linux project three times `total: 72, failed: 0, skipped: 0`; Integration `total: 10, failed: 0, skipped: 0`; no TestHost or `testsrc2` process, no `msr-*` directory; comment check unchanged (three comments). G26–G29 ran on the copy after these fixes (unmutated copy 72/72).
- After C11 and the 2026-11-20 doc decisions: `dotnet build MyScreenRecorder.sln -c Debug --no-incremental` 0 warnings, 0 errors; solution non-Integration `total: 362, failed: 0, skipped: 0`; Linux project twice `total: 71, failed: 0, skipped: 0`, and after the last doc-claims fixes solution non-Integration twice more `total: 362` and the Linux project once more `total: 71, failed: 0, skipped: 0` (three runs each); Integration `total: 10, failed: 0, skipped: 0`; no TestHost or `testsrc2` process, no `msr-*` directory left; comment check unchanged (three comments).
- Task 6 (leftovers, after the final runs): no `MyScreenRecorder.Platform.Linux.TestHost` and no `testsrc2` process; no `msr-launcher-*`/`msr-rel-*` under `/tmp` (`TMPDIR` unset); the test process's current directory is `tests/MyScreenRecorder.Platform.Linux.Tests/bin/Debug/net10.0` (read from `/proc/<pid>/cwd` during run 1, and named by the G13 crash message) and holds no `msr-rel-*` directory. Four `msr-launcher-*` directories left by the mutation runs ended by the 900 s timeout (X1, started 09:41, and G14, started 10:01) were deleted; no process of those runs survived (each run was started in its own session and killed with `killpg`).
- Mutation driver and logs: `/tmp/claude-1000/-home-timmy-Desktop-apps-MyScreenRecorder/15b39622-e23f-43cc-8f02-ca47b5e20a28/scratchpad/dev22/mutate.py`, `…/dev22/logs/`, `…/dev22/results.jsonl`. Copy of the working tree without `bin`/`obj`, `tools` symlinked to the pinned ffmpeg; per mutant `dotnet build tests/MyScreenRecorder.Platform.Linux.Tests -c Debug --no-incremental` (builds Core, Platform.Linux, the Linux app and the test host), then the whole Linux test project (`--no-build`, Integration included) under a 900 s timeout. Unmutated copy: 70/70 before and after the run.

#### Guard checks (each compiled, 0 build warnings unless noted; "total" = tests run)

| # | Mutation | Result (total / failed) | Killing tests and failure message |
|---|---|---|---|
| G1 | `Start` on the calling thread | 70 / 2 | L2 `shim died`; H1 `shim died` (after 30 s) |
| G2 | direct form `--pdeathsig TERM -- <file>` | 70 / 5 | H2 `Assert.Matches() Failure: Pattern not found in value  Regex: "Duration: \d\d:\d\d:\d\d\.\d\d"` (pinned ffmpeg 9.0.2: Trap 1 holds); L1 `Collections differ at index 1 Expected: "KILL" Actual: "TERM"`; L2 `Assert.Single() Failure: The collection was empty`; L3 `Expected: "sh" Actual: "sleep"`; H1 `Assert.NotEqual() Failure: Values are equal` |
| G3 | inner `--pdeathsig KILL` | 70 / 2 | H2 `Duration` pattern not found; L1 `Collections differ at index 5` |
| G4 | outer `KILL` → `TERM` | 70 / 1 | L1 only `Collections differ at index 1` (as expected: equivalent behaviour on this machine) |
| G5 | `ProcessExit +=` removed | 70 / 1 | H3 `unwrapped child outlived ProcessExit` |
| G6 | `Track(process)` removed | 70 / 3 | L7 `Values differ Expected: 1`; L6 `the shell is alive 2 s after KillUnwrapped`; H3 `unwrapped child outlived ProcessExit` |
| G7 | `KillUnwrapped`: `entireProcessTree: false` | 70 / 1 | L6 `the grandchild sleep is alive 2 s after KillUnwrapped` |
| G8 | `KillUnwrapped` loop body emptied | 70 / 2 | L6 `the shell is alive 2 s after KillUnwrapped`; H3 `unwrapped child outlived ProcessExit` |
| G9 | `RemoveAll(HasEnded)` removed | 70 / 1 | L7 `Values differ Expected: 1` |
| G10 | `HasEnded` catch returns false | 70 / 1 | L7 `Values differ Expected: 1` |
| G11a | `UseShellExecute` check removed | 70 / 1 | L9 `(kind: "shell")` `Assert.Throws() Failure: No exception was thrown Expected: typeof(System.ArgumentException)` |
| G11b | `Arguments` check removed | 70 / 1 | L9 `(kind: "arguments")` `Exception type was not an exact match Expected: typeof(System.ArgumentException)` |
| G11c | rooted check removed | 70 / 2 | L9 `(kind: "bare")` and `(kind: "relative")` `No exception was thrown` |
| G12 | wrap skipped | 70 / 7 | L1 `Strings differ`; L3 `Strings differ`; H2 `ffmpeg alive 1 s after SIGKILL of the host`; also L2, H1, L5 (`Win32Exception`), L8 (`No exception was thrown`) |
| G13 | `SpawnLoop` catch removed | 34 run, exit 134 | test process crashed: `Unhandled exception. System.ComponentModel.Win32Exception (2): An error occurred trying to start process '/nonexistent/setpriv'` (L8) — killed |
| G14 | `started.SetResult()` removed | timeout after 900 s | every `Start` hangs; run ended by the timeout — killed |
| G15a | shell check removed | 70 / 1 | C6 `Assert.Null() Failure: Value is not null` |
| G15b | empty-`PATH` check removed (1 build warning: CS8602 at the `Split` call) | 70 / 1 | C5 `(path: null)` `System.NullReferenceException` |
| G15c | `IsPathRooted` skip removed | 70 / 1 | C7 `Strings differ` (relative candidate returned) |
| G15d | `&& HelpListsPdeathsig` removed | 70 / 4 | C3 `Value is not null`; also C4, C8, C9 |
| G16a | `ExitCode == 0` removed | 70 / 1 | C4 `Value is not null` |
| G16b | `Contains("--pdeathsig")` removed | 70 / 2 | C3 `Value is not null`; C9 `Strings differ` |
| G16c | `WaitForExit(timeout)` → `WaitForExit()` | 70 / 1 | C8 `the check took 00:00:10.0012785` |
| G16d | `finally` kill removed | 70 / 1 | C8 `the timed-out help run <pid> is still alive` |
| G17 | original arguments not appended | 70 / 7 | L1 `Collections differ`; E1 `Values differ Expected: 3`; also L2, L3, L4 (`the child did not exit within 5 s after q`), H1, H2 |
| G18 | `UsesParentDeathSignal` negated | 70 / 9 | L11 `Assert.True() Failure`; H1/H2 `host said:  stderr:` (host exit 2); every `Wrapped()` user `setpriv with --pdeathsig not found on PATH`; E1 |
| G19 | `Create` with `PATH = ""` | 70 / 9 | L11, L2, H1, H2 (same messages as G18), L3, L4, L5, L10, E1 |
| G20 | warning text changed | 70 / 1 | L12 `Strings differ` (pos 36) |
| G21 | `; exit $?` removed | 70 / 1 | L1 only `Collections differ at index 5` (as expected, dash: Trap 4) |
| G22 | `LC_ALL=C` in the check removed | 70 / 1 | C10 `Strings differ Expected: "/tmp/msr-launcher-check-a-…/setpriv"` (Actual null) |
| G23 | `Wrap` sets `LC_ALL=C` | 70 / 1 | L1 `the launcher set LC_ALL in the child's environment` (re-run after the L1 fix) |
| G23b | `Wrap` adds `LC_ALL=C` only when absent (extra) | 70 / 1 | L1 `the launcher set LC_ALL in the child's environment` |
| G24 | test host without stdio redirection and drains | 70 / 0 | **survivor, as the story predicts**: H2 passes with ffmpeg 9.0.2 without the redirection too; the redirection is held by the Contract Guardrail text, not by a test |
| X1 | spawn thread never started (extra) | timeout after 900 s | every `Start` hangs — killed |
| X2 | spawn thread `IsBackground = false` (extra) | 70 / 2, exit 1 | H1 and H3 `the host did not exit within 5 s` |
| X3 | `--help` argument removed (extra) | 70 / 11 | C1 `Assert.NotNull() Failure: Value is null`; every wrapped test |
| X4 (= G25) | `HelpListsPdeathsig` catch narrowed to `InvalidOperationException` (extra) | 70 / 0, then 71 / 1 | first run: survivor (no C row fed a candidate that cannot be executed); after C11 was added (decided by the orchestrator 2026-11-20) killed: C11 `System.ComponentModel.Win32Exception : An error occurred trying to start process '/tmp/msr-launcher-check-a-…/setpriv'`; unmutated copy 71/71 |
| X5 | `KillUnwrapped` catch rethrows (extra) | 70 / 0, exit 134 | killed, but not by a named test: the test process's own `ProcessExit` runs the fallback launchers' handlers over disposed entries and crashes with `System.InvalidOperationException: No process is associated with this object` |
| X6 | `Track` also in wrapped mode (extra) | 70 / 0 | survivor, equivalent: wrapped mode registers no `ProcessExit` handler, so the list is never read (only by `TrackedCount`); it stays bounded by the pruning |
| X7 | `ProcessExit` handler also in wrapped mode (extra) | 70 / 0 | survivor, equivalent: the wrapped launcher never tracks, so the handler kills nothing |
| X8 | `return false` after the `WaitForExit(timeout)` miss removed (extra) | 70 / 0 | survivor, equivalent except for a help run that exits between the missed `WaitForExit(timeout)` and the `ExitCode` read (the mutant can then accept it): otherwise `ExitCode` throws `InvalidOperationException`, the outer catch returns false and the `finally` kills the run |
| X9 | `RedirectStandardOutput` removed from the check (extra) | 70 / 16 | C1, C2, C7–C10 and every wrapped test (`StandardOutput` throws, the check returns null) |
| X10 | `lock` removed in `Track` (extra) | 70 / 0 | survivor allowed by the story: concurrency between `ProcessExit` and a late `Start` has no deterministic input |
| G26 | the three `SkipWhen(OperatingSystem.IsWindows(), …)` conditions inverted (2026-11-20) | 72 / 0, 30 skipped | killed by the count: `succeeded: 42, skipped: 30` instead of 72 / 0 skipped |
| G27 | `"$@"` unquoted in `ShimScript` (QA M1, 2026-11-20) | 72 / 3 | L13 `Values differ Expected: 0` (exit code); L1 `Collections differ at index 5`; L4 `Expected: 7` |
| G28 | inner `setpriv` passed as bare `setpriv` (QA M3, 2026-11-20) | 72 / 2 | L13 `Values differ Expected: 0` (exit code; the empty `PATH` finds no `setpriv`); L1 `Collections differ at index 7` |
| G29 | fallback inserts `-e` into `ArgumentList` (2026-11-20) | 72 / 2 | L6 `Collections differ at index 0`; H3 (`/bin/sleep -e` exits at once, `/proc/<pid>/comm` gone) |

The first driver run was aborted after G3 because G2 made C2 fail for an unrelated reason, most likely `ETXTBSY` (the check's catch hides the exception; the etxtbsy probe reproduces it, see Completion Notes); its results are not counted. All mutants above ran after the ETXTBSY fix; the later test edits (L1/L2 review fixes, the `ReadChild` wait in `LauncherHostProcessTests`) were followed only by BASE (70/70), G1, G23 and G23b (G1: L2 and H1 `shim died` again).

### Completion Notes List

- Implemented as written: `LinuxChildProcessLauncher` is the Contract Guardrail code (the reference copy in the planning scratchpad plus the `LC_ALL=C` line); only its class docstring was reworded after the doc-claims check, and the Contract Guardrail now shows that text; the test host `Program.cs` and both csproj files are the Contract Guardrail texts; `MyScreenRecorder.sln` changed only through `dotnet sln add`. No Core, WPF or Linux-app file changed (AC7).
- Tests: L1–L13 (16), C1–C11 (13), E1 (1), H1–H3 (3) = 33 new; 30 in the normal run (C11 and L13 added 2026-11-20). Reference texts kept, with these changes in development (each recorded in the normative sections where it changes an input):
  - All fakes (fake `setpriv`, E1's fake ffmpeg) are written through `LinuxChildProcessLauncherTests.WriteExecutable` (`/bin/cp` child, then mode 0700). Reason: the first mutation run showed C2 failing in 2 ms with null under G2, which does not touch the check. Probe `…/scratchpad/dev22/etxtbsy` (4 threads starting `/bin/true` in a loop): 43 of 300 scripts written with `File.WriteAllText` and executed at once failed with `Win32Exception` 26 (`ETXTBSY`); 0 of 300 when written by a `cp` child. A child forked by a parallel test inherits the test process's write handle until it execs. Group C's header now says so. The same latent race exists in `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs` (out of scope, Core test project; follow-up suggestion).
  - L1 removes `LC_ALL` from the start info before `Start` and asserts it is still absent (pre-handover review D7: the "equals the test process's" form held nothing under `LC_ALL=C`). The L1 row of Testing Requirements is updated.
  - L2 catches an exception of `Start` on its thread and asserts null (review D8; a throw there crashed the whole test process).
  - Waiting for a child uses `WaitForProcessNamed` (polls `/proc`, 5 s) instead of a fixed 300 ms sleep (L3, L6, H1, H2); H2 finds ffmpeg as the process itself or its child, as the reference did.
  - Cleanup by PID goes through `KillIfNamed(pid, comm)` (alive and `comm` matches), so a PID that ended and was reused by a process with another name is not signalled (a reuse by a process with the same `comm`, or between the check and the kill, still is). L8's second start and E1's segment are stopped in `finally`; H2's temp dir is deleted in an outer `finally` that also covers a throwing `StartHost`.
  - `ReadChild` waits up to 5 s for the host's exit before reading its stderr for the failure message (G18 showed an empty `stderr:` otherwise).
  - H2 looks for `tools/linux/ffmpeg`, then `ffmpeg` in each rooted `PATH` entry, and skips with `needs an ffmpeg with lavfi and libx264 (tools/linux/ffmpeg or PATH)`; it ran on this machine (0 skipped).
- Task 1 deviation: the expected "one line" of `grep -w libx264` contradicts `grep -w` on the real encoder list (the `libx264rgb` line's description contains the word `libx264`); the Task 1 text now uses `grep -E '^ \S+ libx264 '`, which prints one line. The binary itself matches every other check.
- Comment check: the class docstring, the test-host comment and one new comment on `WriteExecutable` (the ETXTBSY reason; D7 allows a non-obvious reason). Task 8's expected list is updated. No comment restates code.
- CLAUDE.md (Task 7): Commands comment, a new Tests bullet (launcher test classes, the test host, H1 30 s, H2 skip text, the pinned BtbN ffmpeg in `tools/linux/`, the csproj `AssemblyAttribute`), the Linux architecture paragraph (four projects, the test host, `LinuxChildProcessLauncher`, runtime dependencies `setpriv` ≥ 2.33 and `/bin/sh`), the Process hygiene bullet. README not touched. Architecture document not touched by development.
- Hand-offs (unchanged from the story, "Contract with later stories"): 2-3 relative `PATH` entry → `ArgumentException`; 3-1 one `Create()` at startup, `SetprivMissingWarning`, CA1416 `AssemblyAttribute`; 3-2 shell PID, stop with `Kill(true)`.

#### Decisions after development (decided by the orchestrator 2026-11-20; Decision Record entries of that date)

1. Untested guard X4 → C11 added (`A_setpriv_without_execute_permission_does_not_qualify`); X4 re-run: killed by C11. Counts 362 / 71 (363 / 72 after the QA fixes).
2. Architecture wording → the seven corrected sentences applied to §5.1 and the amendment notes, plus amendment note 2026-11-20.
3. A `/bin/sh` that exists but cannot run → accepted as a known residual (Decision Record, §5.1), measured exits 127 / 126.
4. Interface docstring → unchanged; the precondition and the Core `FakeFfmpeg.cs` `ETXTBSY` race are in the 2-3 hand-off of `docs/planning/epics-linux-build.md`.
5. CLAUDE.md `DOTNET_ROOT` sentence (2-1) → names `/etc/dotnet/install_location_x64` and `/etc/dotnet/install_location` (host trace probe in the Decision Record).

### Review Findings

QA review (fresh agent, 2026-11-20), verdict PASS WITH CONCERNS; fixes decided by the orchestrator 2026-11-20 (Decision Record):

| # | Severity | Where | Finding | Status |
|---|---|---|---|---|
| 1 | Medium | `LinuxChildProcessLauncherTests`, `SetprivCheckTests`, `LauncherSegmentWriterTests` | the normal-run tests had no OS skip and would fail `dotnet test --solution` on Windows (Core precedent `SegmentWriterTests.cs:29`, `RecordingSessionTests.cs:34`); `SetprivCheckTests` and `LauncherSegmentWriterTests` created temp dirs before any skip could run | fixed: `Assert.SkipWhen(OperatingSystem.IsWindows(), …)` first in each constructor, temp dirs created after it; guard G26 (inverted skip → 30 skipped) |
| 2 | Low | Contract Guardrail vs `LinuxChildProcessLauncher.cs:13-27` | the guardrail's class docstring differed from the code after the doc-claims rewording; Completion Notes said "verbatim" | fixed: guardrail shows the code's docstring; Completion Notes reworded |
| 3 | Low | tests | no behavioural test of verbatim argument pass-through with an empty child `PATH` (QA mutant M3, bare inner `setpriv`, was held only by L1's literal list) | fixed: L13 `Arguments_reach_the_wrapped_child_verbatim_with_an_empty_PATH`; G27 (QA M1) and G28 (QA M3) killed by L13 |
| 4 | Low | L6 | AC3 says fallback leaves `ArgumentList` unchanged; L6 checked only `FileName` | fixed: L6 asserts `-c`, `/bin/sleep 30 & wait`; G29 killed by L6 |
| 5 | Low | `Start` after a failed `Process.Start` (wrapped) | `StartInfo` stays rewritten and the `Win32Exception` names setpriv | accepted (no caller reuses the `Process`); Decision Record, hand-offs 3-1 and 3-2 |
| 6 | Info | Core `ControllerFixture.cs:86` (pre-existing) | leaks two `/tmp/srec-ctl-*` directories per run (one empty, one with a zero-byte `ffmpeg`); the 38 left by this story's runs (19 runs since 2026-11-19 09:00) were deleted | not 2-2; backlog 5-10 (epics §6, `sprint-status.yaml`) |

Pre-handover review (fresh subagent; lenses members, premises, edges; probes in its own copy, no repository edit). Items checked: members 13, premises 16, edges 7.

- [Patch] D4 `CLAUDE.md` said the launcher "runs every `Process.Start`" on the spawn thread; the `--help` check runs on the calling thread. Fixed: "starts every child passed to `Start` …".
- [Patch] D7 L1's `LC_ALL` assertion compared with the ambient value (vacuous under `LC_ALL=C`). Fixed (Completion Notes); G23 and G23b killed by L1.
- [Patch] D8 L2 had no catch on its thread. Fixed.
- [Patch] D6 story normative sections and Dev Agent Record not yet updated at review time. Fixed (Task 1, Task 8, L1 row, Group C header, this record).
- [Patch] Leftover temp dirs of the killed mutation runs (review "left behind"): deleted; the processes the reviewer saw belonged to the running G14 mutant and were killed by its timeout (`killpg` of the session the driver started); none left (Task 6).
- [Patch] D1 `/bin/sh` dangling or non-executable → wrapped mode: accepted as a known residual (decided 2026-11-20, Decision Record and §5.1).
- [Patch] D2 architecture §5.1 "keeps their PIDs": corrected with the other six sentences (decided 2026-11-20).
- [Defer] D3 interface docstring precondition (Core): deferred to 2-3 (decided 2026-11-20; epics 2-3 hand-off).
- [Patch] D5 "a file without `#!` runs via `sh` when wrapped, throws ENOEXEC unwrapped": the class docstring said "cannot be executed … exits with 127 or 126"; the doc-claims verifier also found that a binary the kernel refuses with `ENOEXEC` is handed to `sh` (exit 2). The docstring now says "has no execute permission" and that an `ENOEXEC` file is run by `/bin/sh` instead (the same split is recorded in probe log 16 f; no caller starts an ffmpeg that has no `#!` and is not ELF; E1's fake ffmpeg is a `#!/bin/sh` script). Architecture §5.1 had the same sentence; corrected 2026-11-20.
- Premises the reviewer confirmed: parent-death signal per forking thread and pool-thread retirement (G1), Trap 1 also with the pinned ffmpeg 9.0.2 (G2: H2 fails 3 of 3 in its copy), `Kill(true)` reaches the shim's child (`strace -e trace=kill`), `ProcessExit` not on SIGTERM/SIGINT, setpriv 127/126, `--pdeathsig` since util-linux 2.33 (`/usr/share/doc/util-linux/releases/v2.33-ReleaseNotes.gz`), `LC_ALL=C` defeats a real translation (dpkg's German catalog: `LANGUAGE=de LC_ALL=C` prints English — the "not probed" note of the Decision Record is now probed by the reviewer, recorded here), busybox `setpriv` rejected, the shim shell runs no startup file (`BASH_ENV`, `ENV`). Unverifiable per the reviewer: PID reuse safety of `Process.Kill` on an exited `Process` (dotnet/runtime `Process.Unix.cs` would decide it; not reachable offline); bash as the real `/bin/sh` (Trap 4, needs such a distro); the start race. The ETXTBSY premise the reviewer marked unverifiable is reproduced by the probe above (43 of 300).

Doc claims check: see the next subsection.

#### Doc claims check

Verifier: fresh subagent over 229 items (CLAUDE.md 17, story Dev Agent Record and the corrected normative lines 177, architecture document 33, the class docstring, the `WriteExecutable` comment), with probes in its own copy (361/361 non-Integration, 10/10 Integration). Result: 2 false, 23 partial, 1 unverifiable, the rest holds or not-behaviour.

- False, fixed: story status and the File List's tracker line said `review` while both still said `in-progress` (both are `review` now).
- Partial, fixed (sentences corrected as the verifier proposed): CLAUDE.md "exactly one `SIGTERM` reaches the child" (now: its death sends one; a group or cgroup signal also reaches ffmpeg, §5.1, 5-9); CLAUDE.md "a missing or non-executable rooted file does not throw" (now: in wrapped mode; fallback throws the `Win32Exception`); CLAUDE.md list of processes the normal-run launcher tests start (adds `/bin/cp`, the real `setpriv`, the `msr-rel-*` fake); CLAUDE.md Process hygiene "through a parent-death signal" (adds the fallback); class docstring (reading `StartInfo` can throw; "has no execute permission"; an `ENOEXEC` file runs under `/bin/sh`); this record: leftover-directory timestamps (X1 and G14 timeout runs), X8 verdict (a race makes it not strictly equivalent), G15b build warning, which mutants ran after the late test edits, `KillIfNamed` guarantee (same-`comm` reuse still possible), the mutant count (G23b); Task 8 comment-check command (`--exclude-dir=obj`, generated files matched before).
- Partial, architecture document (planning text): seven sentences, corrected on 2026-11-20 after the orchestrator's decision.
- Second pass (fresh verifier over the 37 corrected or touched sentences): 0 false, 6 partial, all fixed except one pre-existing sentence: CLAUDE.md "Runtime dependencies of the Linux build so far" → "Runtime dependencies the launcher adds" (the Linux app also needs libX11, fontconfig and the .NET runtime); the class docstring now separates wrapped (127/126, ENOEXEC under `/bin/sh`) from unwrapped (`Win32Exception`); the aborted-run cause is "most likely `ETXTBSY`" (the check's catch hides the exception); D5's "no non-ELF ffmpeg" names E1's `#!` fake; X8's window is "short", not "microseconds". The pre-existing 2-1 sentence that the apphost needs `DOTNET_ROOT` unless .NET is in `/usr/share/dotnet` or registered in `/etc/dotnet/install_location` (partial: the apphost also reads `install_location_x64`) was corrected on 2026-11-20 (decision 5).
- Unverifiable, not changed: the pre-existing 2-1 sentence in the edited CLAUDE.md paragraph that a missing font family does not fall back to `monospace` (would be decided by running the Linux app without the font file).
- Holds, main evidence: shim form and spawn thread `LinuxChildProcessLauncher.cs:26-88,142-157,214-228`; availability check `:90-112,159-191`; fallback `:44-47,114-129,193-212`; tests `LauncherHostProcessTests.cs:54-67,101` (skip text), csproj `AssemblyAttribute` items; every mutant row checked against `…/scratchpad/dev22/results.jsonl` and `logs/`; the ETXTBSY comment re-measured by the verifier (50 of 300 direct writes, 0 of 300 via `cp`).

#### Definition of Done (`docs/planning/epics-linux-build.md` §3)

1. ACs with evidence: AC1 — H1 `AC1_a_child_started_from_a_pool_thread_is_alive_after_30_seconds`, L2 `A_child_started_from_a_thread_that_ends_stays_alive`; AC2 — H2 `AC2_ffmpeg_dies_within_1s_of_SIGKILL_of_the_host_and_leaves_a_valid_mkv` (ran with the pinned BtbN ffmpeg, not skipped); AC3 — L6 `Fallback_starts_unwrapped_and_KillUnwrapped_kills_the_tree`, L7 `Fallback_prunes_exited_and_disposed_entries_on_each_start`, H3 `AC3_fallback_children_are_unwrapped_and_die_on_normal_host_exit`, L11, L12; AC4 — L9 (4 rows), L8, L10 `Eight_threads_that_start_at_once_each_get_a_started_process`; AC5 — L1, L3, L4, L5, L13 `Arguments_reach_the_wrapped_child_verbatim_with_an_empty_PATH`, E1 `A_segment_started_from_a_pool_thread_stops_by_q_through_the_shim`; AC6 — C1–C11 (`SetprivCheckTests`, 13 cases), L11; AC7 — solution lists the test host under `tests`, builds 0/0, counts 363 and 72 (10 Integration), empty diff stat. Pass.
2. Build: Debug and Release `--no-incremental` 0 warnings, 0 errors. Pass.
3. Tests: non-Integration solution 361/361 three times, after C11 362/362 three times, after the QA fixes (2026-11-20) 363/363 three times; Linux project 70/70, then 71/71, then 72/72 three times each, 0 skipped (Integration included, X11 `DISPLAY=:0`). Pass.
4. Guard checks: G1–G29, the extra G23b and the ten extra mutants X1–X10, one at a time on a copy, each compiled and ran (nonzero totals or a hang/crash); table above. Survivors: G24 (predicted), X6/X7 (equivalent), X8 (equivalent except a help run that exits in the short window between the missed wait and the `ExitCode` read), X10 (allowed). X4 is killed by C11 since 2026-11-20. Pass.
5. Comments: three comments in new files (class docstring, test-host comment, `WriteExecutable` ETXTBSY reason), none restating code. Pass.
6. `CLAUDE.md` updated (Task 7); README not applicable (nothing user-facing ships; 4-1). Pass.
7. Windows smoke: not applicable — no file under `src/MyScreenRecorder/` or `src/MyScreenRecorder.Core/` changed (empty diff stat).
8. Linux smoke: not applicable — no §5 item is reachable before 3-1; AC2 is the automated L8.
9. Nothing staged, committed or pushed. Pass.

### File List

- `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/MyScreenRecorder.Platform.Linux.csproj` (UPDATED — second `InternalsVisibleTo` for the test host)
- `tests/MyScreenRecorder.Platform.Linux.TestHost/MyScreenRecorder.Platform.Linux.TestHost.csproj` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.TestHost/Program.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxChildProcessLauncherTests.cs` (CREATED; L13 and the L6 `ArgumentList` assertion added 2026-11-20; also holds the shared helpers `Alive`, `Children`, `Comm`, `WaitGone`, `WaitForProcessNamed`, `WriteExecutable`, `KillIfNamed`)
- `tests/MyScreenRecorder.Platform.Linux.Tests/SetprivCheckTests.cs` (CREATED; C11 and the Windows skip added 2026-11-20)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LauncherSegmentWriterTests.cs` (CREATED; Windows skip and temp dir in the constructor added 2026-11-20)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LauncherHostProcessTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/MyScreenRecorder.Platform.Linux.Tests.csproj` (UPDATED — build-order reference to the test host, `SupportedOSPlatform("linux")` `AssemblyAttribute`, `TestHostDirectory` and `RepositoryRoot` metadata)
- `MyScreenRecorder.sln` (UPDATED — test host under `tests`, via `dotnet sln add`)
- `CLAUDE.md` (UPDATED — Task 7)
- `docs/implementation/2-2-linux-process-launcher.md` (UPDATED — status, tasks, Task 1/Task 8/L1/Group C corrections, Dev Agent Record)
- `docs/implementation/sprint-status.yaml` (UPDATED — 2-2 `review`; 5-10 backlog row 2026-11-20)
- Not tracked: `tools/linux/ffmpeg`, `tools/linux/ffprobe` (pinned BtbN build, gitignored)
- `docs/planning/linux-build-architecture.md` (UPDATED 2026-11-20 — §5.1 and amendment-note corrections, broken-`/bin/sh` residual, risk row, amendment note 2026-11-20; on top of the planning edits)
- `docs/planning/epics-linux-build.md` (UPDATED 2026-11-20 — 2-3 hand-off: interface precondition and Core `FakeFfmpeg.cs` `ETXTBSY` race; 3-1 and 3-2 hand-offs: failed wrapped `Start`; backlog 5-10; on top of the planning edits)
- Pre-existing uncommitted planning edit kept unchanged: `docs/implementation/2-1-linux-projects-skeleton.md`

### Change Log

- 2026-11-18: Story created (ready-for-dev, Open Questions OQ1–OQ3 to be answered before Task 2). Epic AC1–AC3 sharpened with exact inputs and the definition of a valid MKV; AC4–AC7 added. Doc edits made with the story: `docs/planning/linux-build-architecture.md` (amendment note; §5.1: the direct `setpriv` wrap does not leave a valid MKV after `kill -9` of the app because the parent-death signal arrives several times, recommended shim form, start race, `ProcessExit` limits; §6: amended row and two new facts), `docs/implementation/sprint-status.yaml` (2-2 `ready-for-dev`).
- 2026-11-19: Open Questions answered by the user (all three recommendations): `/bin/sh` shim wrap, test host project, pinned BtbN ffmpeg in `tools/linux/`. Open Questions section removed; three Decision Record entries added; Task 1 gains the download/checksum/extraction commands for `autobuild-2026-10-31-12-59` / `ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz` (sha256 `73e29a56974ae5a651133a04584c7483b21afe941e17dc91d79814a758b608d3`); Task 7 reduced to `CLAUDE.md` (the architecture edits were done in planning); AC2/AC7 and Dev Notes no longer refer to open questions; probe log 15. Doc edits made with this step: `docs/planning/linux-build-architecture.md` (amendment note 2026-11-19; §3.2 test-host row; §5.1 decided shim form and refused start infos; §5.10 test pin note; §7 `/bin/sh` dependency), `docs/planning/epics-linux-build.md` (4-1 dependency list gains `/bin/sh`), `docs/implementation/sprint-status.yaml` (2-2 comment).
- 2026-11-19: Architecture review (fresh eyes; no design, scope or AC change): corrected facts in the Decision Record (environment/stderr side effects of the shell, the fault path's status text and line, `StartAsync` does not set `LastError`, the `de_DE` locale run proves nothing about translations); C7 made able to kill G15's `IsPathRooted` mutant (good relative fake); C8 uses `exec sleep`; L3 quotes the amended §5.1; Task 6 temp-dir locations; 3-2 hand-off on `Kill()` vs. `Kill(true)`; probe log 16. Same pass-through correction in architecture §5.1. Open review points (production I/O in H2, process-group signals, locale of the `--help` check and of L5) were reported to the user, not edited.
- 2026-11-19: The orchestrator decided the four review points (Decision Record, four entries): the test host redirects and drains the child's stdio and H2 uses the production tail (AC2, Contract Guardrail, Trap 2); the process-group/cgroup-signal residual is recorded here and in architecture §5.1, with backlog 5-9 in the epics document and `sprint-status.yaml`; `HelpListsPdeathsig` runs `--help` with `LC_ALL=C`, L5 sets `LC_ALL=C`, L1 asserts that the launcher leaves `LC_ALL` alone, and new C10; guards G22–G24 added; hand-off lines in epics 2-3, 3-1, 3-2. Counts: 28 new non-Integration tests (solution 361), 31 new in the Linux project (70, 10 Integration). Probe log 16 k. Status stays ready-for-dev.
- 2026-11-19: Development (status review). Implemented Tasks 1–8 as written; corrections made in development and recorded in the normative sections: Task 1 `libx264` grep, Task 8 comment list (ETXTBSY comment), L1 input/expectation (`LC_ALL` removed by the test, asserted absent), Group C header (fakes written by a `cp` child). Four open decisions in the Dev Agent Record (untested guard X4, architecture §5.1 "keeps their PIDs", a non-working `/bin/sh`, the interface docstring).
- 2026-11-20: Decisions by the orchestrator (five Decision Record entries): C11 added (C table, guard G25; X4 killed; counts 362 / 71 in AC7 and Task 8); architecture §5.1 and amendment notes corrected (seven sentences, broken-`/bin/sh` residual, amendment note 2026-11-20); the broken-`/bin/sh` residual recorded; the interface precondition and the Core `FakeFfmpeg.cs` `ETXTBSY` race added to the epics 2-3 hand-off; the CLAUDE.md `DOTNET_ROOT` sentence names both registration files. Status stays review.
- 2026-11-20: QA review (PASS WITH CONCERNS) fixes, decided by the orchestrator: Windows skip in the three normal-run classes (temp dirs after the skip), Contract Guardrail docstring = code, new L13 (verbatim arguments, empty child `PATH`), L6 `ArgumentList` assertion, accepted failed-wrapped-`Start` residual (Decision Record, hand-offs 3-1/3-2), backlog 5-10; guards G26–G29; counts 363 / 72. Status stays review.
- 2026-11-28: Status done: PR #7 merged into `main` (`0b0e368`); tests re-verified green the same day before the merge (Debug build 0 warnings / 0 errors; non-Integration 363/363; Linux project 72/72 with 0 skipped, 10 Integration; no leftover processes or `msr-*` temp dirs).
