# Story 2.3: ffmpeg on Linux: locator, x11grab, Unix-socket audio

Status: done

## Story

As the maintainer of MyScreenRecorder,
I want Linux ffmpeg discovery, startup capability checks and the Unix-domain-socket audio transport implemented behind the existing Core seams,
so that the unchanged recording pipeline can capture X11 video and wall-clock audio into a real segment with no more than 0.4 s of audio tail loss, and story 3-1 can wire those services into the Linux composition root.

<!-- Track: Linux + Core — Covers: FR1, NFR3 (NFR4 for the new code) — Decisions: D6, D7, D8, D9, D10; architecture §3.2, §3.3, §4, §5.1, §5.4, §5.5, §5.10 — Windows smoke: REQUIRED (Core FfmpegLocator.cs changes and IChildProcessLauncher.cs is edited; the Core test fixture also changes) — Linux smoke: none of L1-L13 is reachable before 3-1; H1 is the automated real-segment check for NFR3 -->

## Decision Record

Decisions D1–D11 of the architecture document are not reopened here. The entries below are the decisions this story adds; the reviewer may challenge any of them before development starts. Every new probe named here was run during planning on the dev machine (Mint 22.3, kernel 6.8.0-149, glibc 2.39, X11 `DISPLAY=:0`, .NET SDK 10.0.403/runtime 10.0.14 in `~/.dotnet`, util-linux 2.39.3, dash `/bin/sh`, pinned BtbN `n9.0.2-39-g7adfbe40dc-20261031`) in `/tmp/opencode/2-3-planning`: standalone probes plus a copy of the repository with a reference implementation (Debug and Release builds 0 warnings/0 errors; solution 385 non-Integration tests; Linux project 94 tests including 11 Integration, all green). The repository was not modified; the explicitly cited ETXTBSY counts are reused from 2-2 rather than re-measured. The four planning open questions (relative `PATH` match, relative `XDG_RUNTIME_DIR`, failed capability query, AC2 host) were decided by the user on 2026-11-28, all four recommendations accepted; the reference texts and ACs use them.

- 2026-11-28: 2-2 is done and merged at `0b0e368` (PR #7), so 2-3 is unblocked. Create `feat/linux-2-3-ffmpeg-on-linux` with `--no-track` from `origin/main` at `0b0e368`. The two existing uncommitted edits (`docs/implementation/2-2-linux-process-launcher.md`, `docs/implementation/sprint-status.yaml`) are bookkeeping: the 2-2 story file stays byte-for-byte untouched, and the tracker keeps 2-2 done while only the 2-3 line changes for this story.
- 2026-11-28: **The mandated X11 probe passed.** The pinned BtbN binary recorded 45 frames/3.000 s from `-i :0+1920,0` (no screen number) at 2560×1440, scaled to 1280×720; decoding exited 0 with empty stderr. No change to `X11Grab` is needed. Its existing golden tests and H1 hold the exact `-i :0+1920,0` and `-x264-params sliced-threads=1` forms. The planning command and output are in Probe log 1.
- 2026-11-28: **This story deliberately crosses into Core.** The epic explicitly hands 2-3 the relative-`PATH` locator fix and the `IChildProcessLauncher` docstring. `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs` changes one return statement; `src/MyScreenRecorder.Core/Platform/IChildProcessLauncher.cs` changes documentation only. `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs` and `FfmpegLocatorTests.cs` change in the test boundary. No other Core type, no WPF file and no Linux-app C#/XAML file changes. The locator is shared Windows code, so the full Windows smoke W1–W9 is required even though beside-the-exe and embedded lookup are untouched (AC6).
- 2026-11-28 (**decided by the user**, OQ1): **Absolutize a matching relative `PATH` result.** Replace `if (File.Exists(candidate)) return candidate;` with `if (File.Exists(candidate)) return Path.GetFullPath(candidate);` in `FindOnPath`. This preserves discovery of the same file and gives every `PATH` result the rooted form required by `LinuxChildProcessLauncher`. `Path.GetFullPath` stays inside the existing per-entry `try`, so an invalid path keeps the existing skip behaviour. Lookup order remains beside → embedded → `PATH`; Linux options keep `ResourceAssembly = null`, so the no-execute-bit embedded extraction path is unreachable. Rejected: skip relative entries by inserting `if (!Path.IsPathRooted(entry)) continue;` after the existing trim (can discard a valid ffmpeg and is a larger Windows behaviour change); leave them relative (`LinuxChildProcessLauncher.Start` throws `ArgumentException`, and `SegmentWriter` also gives the process a different working directory).
- 2026-11-28: **Public Linux surface.** `UnixSocketPipeFactory` is public because the Linux app is another assembly; `UnixSocketPipe` is internal. `LinuxFfmpeg` is a public static class with `LocatorOptions` and `CheckCapabilities(string, IChildProcessLauncher)`. Both carry `[SupportedOSPlatform("linux")]`; the existing assembly-level attributes in the Linux test projects already prevent `CA1416`. Story 3-1 adds the same attribute/guard to the app before calling them (its existing 2-2 hand-off). No new project or solution edit is needed; the Linux app csproj gains only the D6 delivery item below.
- 2026-11-28: **D6's beside-the-app delivery is implemented now, not deferred to 4-1.** The Linux app csproj adds one conditioned `None` item for `../../tools/linux/ffmpeg` with `Link="ffmpeg"`, `CopyToOutputDirectory="PreserveNewest"` and `ExcludeFromSingleFile="true"`. Debug output and the single-file publish both gained an executable 173534088-byte ffmpeg byte-identical to the pinned source; no ffprobe is shipped. Reason: 3-1's `dotnet run` smoke happens before 4-1's build.sh. Rejected: defer the item to 4-1 (3-1 would fall back to PATH); embed it (D6's size/RSS decision); require the file (a clean checkout still builds and uses the existing fallback when tools are absent).
- 2026-11-28 (**decided by the user**, OQ2): **A relative existing `XDG_RUNTIME_DIR` also uses the fallback.** Architecture §5.4 already requires fallback for null/empty, a missing directory, or a rooted socket path over 107 UTF-8 bytes. Requiring `Path.IsPathRooted(rooted)` as well makes the "rooted under `XDG_RUNTIME_DIR`" rule total. A relative value containing `/` otherwise reaches `NamedPipeServerStream` as a relative path and throws `PlatformNotSupportedException` (guard G3). Rejected: use the relative value (not rooted and fails); throw (a safe per-user fallback exists).
- 2026-11-28: **Socket construction and lifetime.** `SocketPath` returns `$XDG_RUNTIME_DIR/srec_<sessionId>_<index>` only when the directory exists, the combined path is rooted and its UTF-8 byte count is ≤107; otherwise it returns the leaf. The exact 107-byte case is accepted; 108 is not. The server constructor is the same seven-argument `NamedPipeServerStream` call as Windows. `SocketFilePath` maps a leaf to `Path.GetFullPath(Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + leaf))`, so `FfmpegInput` is always the absolute `unix:<path>` that ffmpeg can open from the segment's working directory. The public factory reads `XDG_RUNTIME_DIR` once when constructed. `Dispose` delegates to `NamedPipeServerStream.Dispose`; double-dispose and unlink are covered by S1/S6. `CurrentUserOnly` is retained; it is not a file-mode setting (the probe observed mode 0755 under umask 022).
- 2026-11-28 (**decided by the user**, OQ3): **Only a complete, successful capability listing can prove support missing.** `CheckCapabilities` synchronously runs `-hide_banner -devices` and then `-hide_banner -protocols` through the supplied launcher with the caller-supplied rooted `FileName` (a relative path is rejected by the launcher before any child starts, C8), arguments through `ArgumentList`, `UseShellExecute=false`, and both output streams drained. A device is `x11grab` only when the second space-delimited field of a devices line is exactly `x11grab`; a protocol counts only as the exact trimmed line `unix` read after the column-0 `Input:` heading and before the column-0 `Output:` heading. Missing entries after exit 0 return `ERROR: ffmpeg at <path> lacks x11grab/unix support`. A nonzero query is not evidence of absence: it throws `InvalidOperationException("ffmpeg -hide_banner <-devices|-protocols> exited with code <n>")`; launcher start exceptions propagate. No new timeout is invented (the architecture specifies none); adding one requires a user decision. Rejected: report "lacks support" on a failed query (unknown, not confirmed absence); substring matching (descriptions and `unix2` produce false positives).
- 2026-11-28 (**decided by the user**, OQ4): **Extend the existing test host with one `segment` mode; no new project.** `wrapped` and `fallback` keep their 2-2 protocol and synchronous `RunChild` behaviour. `Main` dispatches `segment` to `RunSegment`; the new mode creates a real `SegmentWriter`, `UnixSocketPipeFactory`, `LinuxChildProcessLauncher` and `AudioEngine`, with a test-only 440 Hz float32/48 kHz/stereo capture. The host reports `STARTED unix:<path> <shimPid>`, waits for one stdin line, stops, and reports `STOPPED <segment>`. H1 therefore tests production Core collaboration rather than a second hand-written ffmpeg command. Rejected: run in the xunit process (weaker process isolation/cleanup); a fifth Linux project (duplicates build metadata and the existing host).
- 2026-11-28: **Integration tests that measure real-time media run serially.** The first unserialized full-suite calibration failed NFR3 once at audio 2.666/video 3.134 (0.468 s) while 2-2's ffmpeg Integration tests could encode concurrently; ten standalone H1 runs then passed. `IntegrationCollection` (`DisableParallelization=true`) now groups `LinuxAppProcessTests`, `LauncherHostProcessTests` and `FfmpegSegmentIntegrationTests`; three complete Linux runs passed 94/94 (about 45 s each). This changes test scheduling only, never the 0.4 s threshold.
- 2026-11-28: **NFR3 is measured from Matroska stream `DURATION` tags.** For this pinned ffprobe/MKV, `streams[*].duration` is absent; `streams[*].tags.DURATION` carries values such as `00:00:03.067000000` and `00:00:02.837000000`. H1 requests `stream_tags=DURATION` and parses `HH:MM:SS.fraction` by splitting on `:` (`.NET TimeSpan.Parse` rejects nine fractional digits). The sample difference is 0.230 s; guard G9 without sliced threads measured audio 2.069 s/video 3.067 s and fails the 0.4 s rule. H1 also decodes with no errors and checks the sine's `mean_volume` in −16…−14 dB (0.25 sine RMS is about −15.05 dB); AAC `max_volume` overshoot makes it unsuitable for this assertion.
- 2026-11-28: **Core fake executables are copied by a `/bin/cp` child on non-Windows.** `FakeFfmpeg.WriteExecutable` is a private helper in `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs`, intentionally mirroring 2-2's `LinuxChildProcessLauncherTests.WriteExecutable`. It writes `<path>.src`, invokes `/bin/cp <source> <path>` with `ArgumentList`, waits and requires exit 0, deletes the source in `finally`, then the constructor applies mode 0700. Windows retains the old direct-write branch (the POSIX fake's consumers skip there). This removes the destination write handle from the test process: 2-2 measured 43/300 `ETXTBSY` failures for direct writes versus 0/300 through `cp`.
- 2026-11-28: **No production pipeline edit.** `SegmentWriter`, `RecordingSession`, `AudioEngine`, `X11Grab`, `PlatformServices` and `RecorderController` are unchanged. A socket creation exception happens before a child starts (`SegmentWriter.cs:76-79`) and propagates through the existing Start/Resume error paths; connection failures use the existing kill/dispose path. `CheckCapabilities` is new and has no production caller until 3-1. `RecorderController.CanStart()` currently checks only `_ffmpeg.Resolve() != null` (`RecorderController.cs:378`): 3-1, not this story, must apply the capability error to its UI/REC gate. Returning the error string does not by itself disable the controller.
- 2026-11-28: Acceptance-criteria numbering: AC1–AC3 preserve the epic's three criteria and add exact fixtures, paths, protocols and measurements. AC4 (Linux options + relative locator + beside-app delivery), AC5 (interface precondition + ETXTBSY), AC6 (Windows smoke) and AC7 (files/build/counts/boundaries) are added. Every wording extension beyond the epic is recorded in the Change Log.

## Acceptance Criteria

1. **Socket path rules (epic AC1: rooted under `XDG_RUNTIME_DIR`; fallback when unset/missing/longer than 107 bytes)**
   **Given** session id `0123456789abcdef0123456789abcdef`, index 7 and an existing rooted runtime directory (on the dev machine, `/run/user/1000`; the test uses a temp directory), **when** the factory creates a pipe, **then** `FfmpegInput == "unix:" + <runtime-dir>/srec_0123456789abcdef0123456789abcdef_7`, the socket is already listening, a same-user Unix client connects and receives bytes `01 02 03 04`, and two `Dispose` calls remove the socket file (S1).
   **Given** null, empty, missing and relative-existing runtime values, **then** the name is the non-rooted leaf and the actual input is `unix:` + `Path.GetFullPath(Path.Combine(Path.GetTempPath(), "CoreFxPipe_srec_0123456789abcdef0123456789abcdef_0"))`; on this machine with default `TMPDIR` that is `unix:/tmp/CoreFxPipe_srec_0123456789abcdef0123456789abcdef_0` (S2×4).
   **Given** an existing directory making the rooted path exactly 107 UTF-8 bytes, **then** the rooted path is used; at 108 bytes the fallback is used instead of the runtime's `ArgumentOutOfRangeException` (S3×2). A path of 107 characters but 108 UTF-8 bytes also falls back (S4). The default constructor captures `XDG_RUNTIME_DIR` at construction, even if the variable changes before `Create` (S5); a disposed name can be created again (S6).

2. **Three seconds of real audio/video in one segment (epic AC2)**
   **Given** the pinned `tools/linux/ffmpeg`/`ffprobe`, live `DISPLAY=:0`, host arguments `segment <ffmpeg> <parts> :0 <32-hex-session-id>`, `X11Grab(":0")`, bounds `(1920,0,2560×1440)`, `P720`, `Aac256`, and a 440 Hz, amplitude-0.25, f32le/48 kHz/stereo capture pumped through the real `AudioEngine`/`UnixSocketPipeFactory`/`SegmentWriter`/`LinuxChildProcessLauncher`
   **When** H1 waits 3000 ms after `STARTED unix:<socket> <shimPid>` and sends one stdin line
   **Then** the shim's `comm` is `sh`, its ffmpeg child exists, the reported socket exists while recording and is gone after `STOPPED <parts>/seg_000.mkv`; the host exits 0 and ffmpeg is gone within 1 s. ffprobe JSON has H264 video 1280×720 and AAC audio; video `tags.DURATION` is 2.8–4.5 s and `audioDuration >= videoDuration - 0.4`. `ffmpeg -v error -i <segment> -f null -` exits 0 with empty stderr; `volumedetect` reports `mean_volume` in −16…−14 dB (H1, Integration). Skip only for the four named prerequisites with the exact texts in the reference test; on the dev machine H1 must run, not skip.

3. **Capability check (epic AC3)**
   **Given** a fake ffmpeg whose successful `-devices` stdout is `Devices:\n D. = Demuxing supported\n D  video4linux2,v4l2 Video4Linux2 output device` (no `x11grab`) and whose `-protocols` output otherwise lists input `unix`
   **When** `LinuxFfmpeg.CheckCapabilities(fakePath, launcher)` runs
   **Then** it returns exactly `ERROR: ffmpeg at <fakePath> lacks x11grab/unix support` (C3). A complete valid listing returns null and runs exactly `-hide_banner -devices`, `-hide_banner -protocols` with the launcher precondition (C2). `x11grab` only in a description (C4), and `unix` only under `Output:`, as `unix2`, or absent under `Input:` (C5×3) all fail with the same message. Exit 7 from devices and exit 8 from protocols throw the exact nonzero exceptions in C6/C7; a relative fake path reaches the real launcher's `ArgumentException` (C8).

4. **Linux locator options, relative `PATH` and beside-app ffmpeg**
   **Given** `LinuxFfmpeg.LocatorOptions`, **then** its fields are exactly `ExecutableName="ffmpeg"`, `ResourceAssembly=null`, `ResourceName=null`, `ExtractDirectory=""` (C1); embedded extraction stays disabled. **Given** a temp ffmpeg whose directory is expressed with `Path.GetRelativePath(Environment.CurrentDirectory, withExe)`, **when** no beside/embedded ffmpeg exists and the locator resolves that one-entry `PATH`, **then** the result equals the absolute `<withExe>/ffmpeg` and `Path.IsPathRooted(result)` is true (L1). Existing beside → embedded → `PATH`, first-match, trimming and caching tests remain green. **Given** the pinned file exists, **when** the Linux app is built and single-file-published with Task 4's commands, **then** both the Debug output and publish directory contain `ffmpeg` with mode 0755 and `cmp -s tools/linux/ffmpeg <copied>` exits 0; the publish directory also contains the self-contained `MyScreenRecorder` smaller than 100000000 bytes (48385081 in the probe), and no `ffprobe` is copied.

5. **Launcher interface precondition and Core fake race**
   **Given** the edited Core interface and architecture §4, **then** both state that callers pass a rooted `ProcessStartInfo.FileName`, arguments through `ArgumentList` with `Arguments` empty, and `UseShellExecute=false`; the existing throw/registration/thread contract is unchanged. **Given** 300 executable fakes created while four threads fork children (2-2's race probe), **then** the `/bin/cp`-child writer has the measured 0/300 `ETXTBSY` failures (direct writes measured 43/300); the Core fake remains executable and all existing Core process tests pass. This criterion's race measurement is a guard probe, not a flaky 300-case unit test added to the suite.

6. **Windows unchanged (Windows smoke required because Core changes)**
   **Given** a Windows build from this story, **when** the user runs epic §4 W1–W9 with no `ffmpeg.exe` on `PATH` or beside the exe, **then** every item passes and the result is recorded in Dev Agent Record. W1 covers the still-working embedded locator; W3–W8 cover the unchanged recording/process behaviour. **Decided by the user 2026-12-04: the Windows smoke is waived for this story** (Windows work is deferred to the first Windows build of the combined Linux work); the story is not blocked on it. If only W3's claps are missing when the smoke does run, report backlog 5-8 as the epic directs rather than silently changing shared x264 args.

7. **Projects, files, build, counts and boundaries**
   **Given** exactly the files in File Structure Requirements, **then** no new project, no `MyScreenRecorder.sln` change and no fifth Linux project appears; the only csproj change is the named Linux-app item; `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build MyScreenRecorder.sln -c Debug --no-incremental` and `-c Release --no-incremental` each report 0 warnings/0 errors. Non-Integration solution tests total **385** (baseline 363 + L1 + S10 + C10 + I1), failed 0/skipped 0 on the dev machine. `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` totals **94** (baseline 72 + S10 + C10 + I1 + H1), failed 0/skipped 0; `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-trait "Category=Integration"` totals **11**. Core alone is 302 and Linux non-Integration alone is 83. `git diff --stat -- src/MyScreenRecorder` is empty; the only Linux-app change is `src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` (the delivery item); the only product Core files are `Platform/IChildProcessLauncher.cs` and `Recording/FfmpegLocator.cs`, and the only Core-test files are `FakeFfmpeg.cs` and `FfmpegLocatorTests.cs`.

## Tasks / Subtasks

- [x] Task 1: Branch, prerequisites, baseline and answered questions (AC: all)
  - [x] `git fetch origin`; create `feat/linux-2-3-ffmpeg-on-linux` with `git switch -c feat/linux-2-3-ffmpeg-on-linux --no-track origin/main`; confirm HEAD is `0b0e368` or its agreed descendant, `git config branch.feat/linux-2-3-ffmpeg-on-linux.merge` prints nothing, and `git branch -vv` has no differently named upstream. If 2-2 is not merged at the required base, stop and ask.
  - [x] `git status --short`: preserve the pre-existing edits to `docs/implementation/2-2-linux-process-launcher.md` and `docs/implementation/sprint-status.yaml`; only this story's tracker line/story file may be added to them by planning. Do not revert or absorb the 2-2 completion edit.
  - [x] The four planning recommendations (OQ1–OQ4) were decided by the user on 2026-11-28 (all accepted) and are recorded in the Decision Record; the reference texts, ACs and guardrail already use them. Any reality that differs from a decided behaviour: stop and ask rather than choosing silently.
  - [x] `test -x tools/linux/ffmpeg tools/linux/ffprobe`; `tools/linux/ffmpeg -hide_banner -version | head -1` starts `ffmpeg version n9.0.2-39-g7adfbe40dc`; `DISPLAY=:0 xwininfo -root >/dev/null`; `printf '%s\n' "$XDG_RUNTIME_DIR"` is `/run/user/1000` here; `setpriv --version` is ≥2.33 and `setpriv --help | grep -- --pdeathsig` prints a line. Any mismatch: stop and ask (4-1, not this story, owns downloading/replacing the pin).
  - [x] Baseline from the repository root: `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build MyScreenRecorder.sln -c Debug` → 0/0; `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` → 363; `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` → 72, 0 skipped. Record outputs.
- [x] Task 2: Tests first (AC: 1–5, 7)
  - [x] CREATE `UnixSocketPipeFactoryTests.cs` (S1–S6, 10 cases), `LinuxFfmpegTests.cs` (C1–C8, 10 cases), `FfmpegSegmentIntegrationTests.cs` (H1), `IntegrationCollection.cs` and `IntegrationCollectionTests.cs` (I1); apply that collection to all three Integration test classes; ADD L1 to Core `FfmpegLocatorTests.cs`; make only the two existing `LinuxAppProcessTests` helpers `internal static` as shown in Contract Guardrail. Use the verified reference texts/tables; every new temp directory/fake is created after the constructor's first-statement Windows skip.
  - [x] Red step: with the three new Platform.Linux product files and the TestHost `segment` implementation held back, run `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build tests/MyScreenRecorder.Platform.Linux.Tests/MyScreenRecorder.Platform.Linux.Tests.csproj -c Debug --no-incremental`; record the `CS0246` (type not found for `UnixSocketPipeFactory`) and `CS0103` (name not in the current context for `LinuxFfmpeg`) errors; a `CS0234` appears instead only when the compiler reads a namespace-qualified reference. Do not treat a red caused by an incorrect test expectation as the intended red.
- [x] Task 3: Core locator, interface contract and fake writer (AC: 4–6)
  - [x] Apply the one-line `FfmpegLocator` change, the exact interface docstring addition and the exact `FakeFfmpeg` constructor/helper change in Contract Guardrail. Do not alter lookup order, extraction, any method signature, `SegmentWriter`, `RecordingSession`, `AudioEngine` or `X11Grab`.
  - [x] `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Core.Tests --filter-class MyScreenRecorder.Core.Tests.FfmpegLocatorTests` is green, then `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Core.Tests` is 302/302. Run the ETXTBSY guard probe against direct-write and cp variants on a copy; record direct and cp failure counts, not merely a passing suite.
- [x] Task 4: Linux pipe/options/capability code and real-segment host (AC: 1–4, 7)
  - [x] CREATE `UnixSocketPipeFactory.cs`, `UnixSocketPipe.cs`, `LinuxFfmpeg.cs` verbatim from Contract Guardrail; UPDATE the existing TestHost `Program.cs` with the full reference text, preserving `RunChild` behaviour; add the exact ffmpeg `None` item to the Linux app csproj. No solution/project-count change.
  - [x] `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-not-trait "Category=Integration"` → 83/83; then `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-class MyScreenRecorder.Platform.Linux.Tests.FfmpegSegmentIntegrationTests` → H1 ran and passed with the pinned tools.
  - [x] `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj -c Debug --no-incremental`; verify `src/MyScreenRecorder.Linux/bin/Debug/net10.0/linux-x64/ffmpeg` is mode 0755 and `cmp -s tools/linux/ffmpeg src/MyScreenRecorder.Linux/bin/Debug/net10.0/linux-x64/ffmpeg` exits 0. Then `rm -rf /tmp/opencode/msr-2-3-publish && PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet publish src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o /tmp/opencode/msr-2-3-publish`; verify `cmp -s tools/linux/ffmpeg /tmp/opencode/msr-2-3-publish/ffmpeg` exits 0, the copied ffmpeg is mode 0755, `test "$(stat -c %s /tmp/opencode/msr-2-3-publish/MyScreenRecorder)" -lt 100000000` succeeds, and `test ! -e /tmp/opencode/msr-2-3-publish/ffprobe` succeeds. Both builds 0/0.
  - [x] Record C2's two exact capability-query start infos and H1's pass evidence (test name, 0 skipped, segment duration assertion and content assertion) in Dev Agent Record. The planning-only direct real-helper probe is in Probe log 8; no extra scratch project is required in development.
- [x] Task 5: Guard checks and leftover checks (AC: 1–5, 7)
  - [x] On a copy, apply every Testing Requirements Guard checks mutation one at a time. Build with `--no-incremental`; run the named class and the whole affected project, each under `timeout 900` (a hang/crash with evidence counts; a build failure does not). Restore the source before the next mutant. Record killing test and actual failure message, and name every survivor with a reason. The planning results G1–G12 and G23a/G23b/G24/G25 must be reproduced if the reference changes.
  - [x] After unmutated full runs, `pgrep -af '[M]yScreenRecorder.Platform.Linux.TestHost|[x]11grab'` prints nothing; `find /tmp -maxdepth 1 \( -name 'msr-socket-tests-*' -o -name 'msr-ffmpeg-tests-*' -o -name 'msr-real-segment-*' \) -print` is empty; `find /tmp /run/user/1000 -maxdepth 2 -name '*0123456789abcdef0123456789abcdef*' -print 2>/dev/null` is empty. Kill/delete only identities created by this run; record and remove any failed-mutant leftovers (G11 left one fixed fallback socket in planning).
- [x] Task 6: Documents and later-story contracts (AC: 5–7)
  - [x] UPDATE `docs/planning/linux-build-architecture.md`: dated amendment; §4 interface precondition verbatim; §5.4 the 107-byte/UTF-8, relative-directory decision and `Path.GetTempPath()/CoreFxPipe_` mapping; §5.5 the `LinuxFfmpeg.CheckCapabilities` location, exact parsing/failure outcome and 3-1 composition hand-off; §6 the probed `:0` form and MKV `tags.DURATION` fact. Do not weaken D6/D8 or the launcher contract.
  - [x] UPDATE `CLAUDE.md`: Linux tests now include S/C/H, H1 needs ffmpeg **and ffprobe**, live X11/xwininfo and takes about 4 s; TestHost also owns a real segment; Platform.Linux holds `UnixSocketPipeFactory`/`LinuxFfmpeg`; audio path describes `unix:` and fallback; locator relative matches become absolute; the Linux app csproj copies `tools/linux/ffmpeg` beside build/publish output with `ExcludeFromSingleFile`; Core interface precondition and `/bin/cp` Core fake are documented. Keep every still-true launcher/session sentence.
  - [x] UPDATE `docs/planning/epics-linux-build.md` 2-3 with answered OQ outcomes, the verified D6 csproj copy item and the 3-1 hand-off: one `FfmpegLocator(LinuxFfmpeg.LocatorOptions)` shared with controller/session; capability check once after locator/launcher creation, only when `Resolve()` returned a path (null keeps the existing `ERROR: ffmpeg not found` path and does not call the helper); every capability child through the launcher; `CheckCapabilities` returning a string does **not** itself change `RecorderController.CanStart`, so 3-1 must implement the status/REC gate or stop and ask for a controller contract change. Tracker 2-3 → `review` only after implementation verification; do not mark `done` before Windows smoke.
  - [x] Do not touch `README.md` (no existing user-facing text becomes false; Linux packaging/dependency documentation is 4-1). Add no comments beyond the factory docstring, the non-obvious ETXTBSY reason and the preserved 2-2 TestHost comment.
- [x] Task 7: Verification and handover (AC: all)
  - [x] `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build MyScreenRecorder.sln -c Debug --no-incremental` and `-c Release --no-incremental`: 0/0. Run `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` three times → 385/0/0; `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` three times → 94/0/0 with 0 skipped; `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-trait "Category=Integration"` → 11/0/0. Verify AC7's exact file/diff boundaries.
  - [x] Comment check: `git diff -U0 | grep -E '^\+\s*(#|//|--)'`; expected code additions only the factory `///` summary and FakeFfmpeg ETXTBSY `//` reason (the TestHost's old 19-thread comment is retained, not new). Remove anything restating code.
  - [x] Walk epic §3 DoD item by item: AC evidence; builds; both test commands/counts; every negative mutation; comments; docs; **Windows smoke W1–W9 confirmed by the user on 2026-12-28**; Linux §5 smoke not applicable before 3-1 (H1 is the automated NFR3 check); nothing committed/pushed. `doc-claims-check` and `pre-handover-review` run on this diff by the orchestrator after the implementer reports (development handover instruction), and their findings are recorded in Review Findings with an outcome; that section is a stub until then. Log every implementation error with the global `error_log.py add` rule.
  - [x] Nothing is staged, committed, pushed or opened as a PR without explicit user permission; any permitted commit is delegated under the global rules and has no attribution trailers.

## Dev Notes

### Read first (in this order)

1. `CLAUDE.md`: build/test commands, project boundaries, Windows-skip/temp-dir rules and the resource/`finally` convention.
2. `docs/planning/linux-build-architecture.md`: §2 D6–D10, §3.2/§3.3, §4, §5.1, §5.4, §5.5, §5.10/§5.11.
3. `docs/planning/epics-linux-build.md`: §1 FR1/NFR3/NFR4, §2 working rules, §3 DoD, §4 Windows smoke, story 2-3 and its 3-1/3-2/4-1 consumers.
4. This story, including the user's OQ answers copied into Decision Record. If code or a tool differs, stop and ask.
5. Reference code in this order: Core `FfmpegLocator.cs`, `SegmentWriter.cs`, `RecordingSession.cs`, `AudioEngine.cs`, `X11Grab.cs`; Core pipe/launcher interfaces; Windows `WindowsNamedPipeFactory.cs`/`WindowsNamedPipe.cs`; `LinuxChildProcessLauncher.cs`; existing TestHost and Linux/Core tests named in References.
6. Previous stories: 1-2's locator/X11 hand-offs, 2-2's Contract with later stories/ETXTBSY/TestHost/guard lessons, and 2-1's OS-attribute/environment/display patterns.

### Boundaries (documented: architecture §3.2/§3.3, D9; the Core crossing is explicitly handed to 2-3 by the epic)

| Boundary | Status | Holds for this story |
|---|---|---|
| `src/MyScreenRecorder.Core` (`net10.0`, BCL + NAudio.Core) | documented; **crossed deliberately** | Only `FfmpegLocator.cs` (one return) and `IChildProcessLauncher.cs` (docstring). Existing pipeline/controller/grab/options types stay unchanged. No OS branch or new dependency. Windows smoke gates the shared locator. |
| `src/MyScreenRecorder` (WPF) | documented | **Unchanged.** `WindowsNamedPipeFactory`/`WindowsNamedPipe` are read-only references. Absolute and embedded Windows lookup paths remain; full W1–W9 is required. |
| `src/MyScreenRecorder.Platform.Linux` | documented | Gains `UnixSocketPipeFactory`, internal `UnixSocketPipe`, static `LinuxFfmpeg`; BCL + existing Core reference only. `[SupportedOSPlatform("linux")]`, no Avalonia. |
| `src/MyScreenRecorder.Linux` | documented composition root | Only the csproj gains the D6 ffmpeg output/publish item; C#/XAML are **unchanged**. 3-1 constructs `PlatformServices`, calls the check once and implements its REC/status gate. No test-only mode enters shipped code. |
| `tests/MyScreenRecorder.Core.Tests` | documented | L1 and the cp-child fake writer; no new package/project. Existing POSIX consumers still skip first on Windows. |
| `tests/MyScreenRecorder.Platform.Linux.Tests` | documented | S10, C10, I1, H1 and the nonparallel Integration collection. Two X11 helpers become `internal static`; all three Integration classes share the collection; assembly `SupportedOSPlatform` and metadata are reused. |
| `tests/MyScreenRecorder.Platform.Linux.TestHost` | documented, existing | Gains `segment` mode and test-only sine capture; old `wrapped`/`fallback` protocols remain. Still references only Platform.Linux (Core/NAudio flow transitively), never published. |

Dependency direction after the story is unchanged: `Platform.Linux → Core`; `TestHost → Platform.Linux (→ Core)`; Linux tests → Platform.Linux/Core plus build-order app/TestHost. No WPF/Linux-app/Core cycle, no new package and no new project.

### Technical Requirements

- `net10.0`, `Nullable enable`, `ImplicitUsings disable`; no package/version changes. xunit.v3 4.0.2 on Microsoft Testing Platform; run `dotnet test` from the repo root. Pass `TestContext.Current.CancellationToken` to every test call that accepts one (xUnit1051).
- ffmpeg/ffprobe are the existing pinned BtbN tools; 4-1 owns download/tarball automation. The conditioned csproj item copies only ffmpeg beside output/publish and excludes it from single-file bundling. No embedded Linux resource and no execute-bit change. No `-shortest`; D8's Linux-only `-x264-params sliced-threads=1` remains after `Quality.VideoArgList` and before audio args.
- Every ffmpeg child, including both capability queries, uses `IChildProcessLauncher` with rooted `FileName`, `ArgumentList`, `UseShellExecute=false`. Read stdout and stderr concurrently so a chatty child cannot fill a pipe. Do not reuse a `Process` after a failed wrapped start (2-2 residual).
- Socket path input is environment data, not a trusted absolute path: check non-empty, `Directory.Exists`, rooted combined path and UTF-8 byte count before choosing it. The session id remains the interface's 32-hex input; no additional validation is added to mirror Windows.
- Real-time media Integration tests share `IntegrationCollection` (`DisableParallelization=true`) so another test's ffmpeg/window work cannot steal their encode budget. Never weaken NFR3 to accommodate parallel load.
- Test fakes that are executed are copied by `/bin/cp`, not written directly by the test process. Tests that redirect `XDG_RUNTIME_DIR` use `ProcessEnvironmentCollection`, create directories first and restore the original value. The real-segment test kills/waits the host in `finally`, then removes only its unique socket/temp identities.

### ⚠️ Trap 1 — `:0` is intentional; do not "fix" it to `:0.0`
`X11Grab` concatenates the supplied display directly with `+X,Y`. The mandated pinned-ffmpeg probe of `-i :0+1920,0` passed (3.000 s, 45 frames, decode 0). Adding `.0` changes the existing golden contract and was not needed. If the same probe fails on another machine, stop and ask rather than normalizing the display.

### ⚠️ Trap 2 — Every launcher child needs an absolute path and `ArgumentList`
The locator previously returned `relative-dir/ffmpeg`; `LinuxChildProcessLauncher.Start` rejects that before starting anything. Absolutize only after `File.Exists`, and keep the call in the existing `try`. The two capability children must follow the same rule. `RecordingSession.FinalizeAsync` and every segment already use `ArgumentList`; no changes are needed there.

### ⚠️ Trap 3 — A non-rooted pipe name is not the ffmpeg input
With name `srec_<id>_0`, .NET listens on `Path.GetTempPath()/CoreFxPipe_srec_<id>_0`, not on `srec_<id>_0` and not literally always `/tmp` when `TMPDIR` differs. `SegmentWriter` sets ffmpeg's working directory to the parts folder, so passing `unix:srec_…` or a relative fallback path cannot connect. Use the absolute `SocketFilePath` computed before constructing the server.

### ⚠️ Trap 4 — 107 means UTF-8 bytes, and 108 really fails
The pinned runtime accepted exactly 107 bytes and threw `ArgumentOutOfRangeException` at 108 despite the exception's wording about "characters". A non-ASCII directory can have 107 chars but 108 bytes; S4 kills a `.Length` implementation. Check `Directory.Exists` too: a long or missing runtime directory must never reach the socket constructor.

### ⚠️ Trap 5 — Dispose owns unlink; `CurrentUserOnly` is not chmod
The rooted/non-rooted server exists as a socket immediately after construction and `Dispose` unlinks it; two disposes were probed safe. The same call under umask 022 produced mode 0755, so do not substitute a mode check for `PipeOptions.CurrentUserOnly` peer credentials. Segment ids are unique; a same-name active second server is not a reuse strategy. S1/S6 check the only supported reuse: after Dispose. One edge from the pre-handover review: a pre-existing regular file at the rooted socket path is silently unlinked and replaced by the socket — the factory guards the directory, not the final path; the collision needs an exact `srec_<sessionId>_<index>` file, so it is accepted.

### ⚠️ Trap 6 — The 0.4 s assertion needs stream tags, not format duration
For this MKV, `stream.duration` is absent and `format.duration` is only the longest stream. Read `streams[*].tags.DURATION`; its nine fractional digits overflow `TimeSpan.Parse`, so split `HH:MM:SS.fraction` as in H1. G9 removes sliced threads and fails at audio 2.069/video 3.067, proving the test reaches D8 rather than merely checking streams exist.

### ⚠️ Trap 7 — Do not assert the sine's `max_volume`
A 0.25 sine has RMS `0.25/sqrt(2)` (about −15.05 dB), and the measured decoded AAC mean was −15.1 dB; codec overshoot made max about −10.1 dB. H1 therefore checks mean −16…−14. Replacing the samples with zero produced mean −91 and G8 failed, so this is a real content check, not just an audio-stream presence check.

### ⚠️ Trap 8 — `ETXTBSY` comes from parallel tests, not the script text
`File.WriteAllText` closes before returning, but a child forked by a parallel test can inherit the still-open destination handle and keep it until its exec; executing that script then fails `ETXTBSY`. The `/bin/cp` child owns the destination handle instead. Keep the Core helper and the non-obvious comment; a green single run does not disprove the race (2-2: 43/300 direct, 0/300 cp).

### ⚠️ Trap 9 — A failed capability query is unknown, not "unsupported"
The §5.5 error is justified by a complete exit-0 listing that lacks the entry. Nonzero exit (or a launcher start exception) must not be converted into that statement. Drain both streams before checking the code; otherwise a large diagnostic can deadlock startup. No timeout is in the reference because the architecture gives none (OQ3 was decided by the user on 2026-11-28: none).

### ⚠️ Trap 10 — Extending TestHost must not invalidate 2-2
`RunChild` remains synchronous, retains its 20 idle threads, starts on a delayed pool continuation and drains stdout/stderr on dedicated threads; H1 of story 2-2 still takes 30 s. `Main` only adds the `segment` dispatch. Reuse the existing `TestHostDirectory`/`RepositoryRoot` metadata, remove `DOTNET_ROOT_X64` and derive `DOTNET_ROOT` from `RuntimeEnvironment.GetRuntimeDirectory()` in every new host start.

### ⚠️ Trap 11 — A timing acceptance test cannot compete with another ffmpeg
Before serialization, one full-suite run failed at 0.468 s while standalone H1 runs passed. Concurrent test load was not controlled, so the performance assertion was load-dependent. All three Integration classes must carry `[Collection(typeof(IntegrationCollection))]`, and `IntegrationCollection` must disable parallelization. Do not remove it or raise the 0.4 s threshold; three serialized full runs passed 94/94, and I1 holds the scheduling configuration itself.

### Reference map: `WindowsNamedPipeFactory` / `WindowsNamedPipe` step by step

| Reference step (`src/MyScreenRecorder/Platform/Windows/`) | 2-3 Unix implementation | Kept/changed and reason |
|---|---|---|
| Build `srec_<sessionId>_<index>` | Same leaf via `SocketPath` | kept; uniqueness contract of `IAudioPipeFactory` |
| `NamedPipeServerStream(name, Out, 1, Byte, Asynchronous | CurrentUserOnly, 0, 1 << 20)` | exactly the same constructor arguments | kept per §5.4; binds/listens in constructor |
| Windows name is non-rooted | XDG path when usable, otherwise non-rooted leaf | changed for Unix filesystem sockets and 107-byte limit |
| `FfmpegInput = @"\\.\pipe\" + name` | `FfmpegInput = "unix:" + absolute SocketFilePath` | changed to the ffmpeg Unix protocol; absolute because of the child's working directory |
| `Stream => _pipe`; `WaitForConnectionAsync` delegates | identical delegation | kept; SegmentWriter/AudioEngine unchanged |
| `Dispose => _pipe.Dispose()` | identical delegation | kept; Unix Dispose unlinks, double-dispose covered |
| Windows factory is internal in the WPF composition assembly | Unix factory public, pipe internal | changed only for Linux app → Platform.Linux assembly boundary |

Locator reference (`FfmpegLocator.ResolveCore`): beside check kept first; `ExtractEmbedded` kept second and returns null for Linux's null assembly/name; `FindOnPath` kept last with separator/trim/quote/first-match logic; only a successful candidate's return becomes full-path. No other step or caller-owned cache check changes.

### Contract Guardrail

Public members and message texts are the contract. If a member seems missing or reality differs, stop and ask. All code below was compiled and run in the planning copy with the OQ recommendations; Debug/Release 0 warnings and the stated tests were green. Windows runtime behaviour is not claimed verified on Linux: AC6 is the user's gate.

`src/MyScreenRecorder.Platform.Linux/UnixSocketPipeFactory.cs`:

```csharp
using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;

namespace MyScreenRecorder.Platform.Linux;

/// <summary>
/// Creates the listening Unix-domain-socket endpoint for one segment. The socket is rooted under
/// <c>XDG_RUNTIME_DIR</c> when that directory is usable and its UTF-8 path fits in 107 bytes; otherwise it uses
/// the .NET <c>CoreFxPipe_</c> fallback under the temp directory. Creation throws the underlying path/socket
/// exception. Disposing the returned pipe closes it and unlinks the socket file.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class UnixSocketPipeFactory : IAudioPipeFactory
{
    private const int MaxRootedPathBytes = 107;
    private readonly string? _runtimeDirectory;

    public UnixSocketPipeFactory()
        : this(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"))
    {
    }

    internal UnixSocketPipeFactory(string? runtimeDirectory)
    {
        _runtimeDirectory = runtimeDirectory;
    }

    public IAudioPipe Create(string sessionId, int index)
    {
        var name = SocketPath(_runtimeDirectory, sessionId, index);
        var filePath = SocketFilePath(name);
        return new UnixSocketPipe(filePath, new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 0, 1 << 20));
    }

    internal static string SocketPath(string? runtimeDirectory, string sessionId, int index)
    {
        var leaf = $"srec_{sessionId}_{index}";
        if (!string.IsNullOrEmpty(runtimeDirectory))
        {
            var rooted = Path.Combine(runtimeDirectory, leaf);
            if (Path.IsPathRooted(rooted) && Directory.Exists(runtimeDirectory) && Encoding.UTF8.GetByteCount(rooted) <= MaxRootedPathBytes)
            {
                return rooted;
            }
        }

        return leaf;
    }

    internal static string SocketFilePath(string name)
    {
        return Path.IsPathRooted(name)
            ? name
            : Path.GetFullPath(Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + name));
    }
}
```

`src/MyScreenRecorder.Platform.Linux/UnixSocketPipe.cs`:

```csharp
using System.IO;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
internal sealed class UnixSocketPipe : IAudioPipe
{
    private readonly NamedPipeServerStream _pipe;

    public UnixSocketPipe(string filePath, NamedPipeServerStream pipe)
    {
        FfmpegInput = "unix:" + filePath;
        _pipe = pipe;
    }

    public string FfmpegInput { get; }

    public Stream Stream => _pipe;

    public Task WaitForConnectionAsync(CancellationToken cancellationToken) => _pipe.WaitForConnectionAsync(cancellationToken);

    public void Dispose()
    {
        _pipe.Dispose();
    }
}
```

`src/MyScreenRecorder.Platform.Linux/LinuxFfmpeg.cs`:

```csharp
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using MyScreenRecorder.Recording;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
public static class LinuxFfmpeg
{
    public static FfmpegLocatorOptions LocatorOptions { get; } = new("ffmpeg", null, null, string.Empty);

    public static string? CheckCapabilities(string ffmpegPath, IChildProcessLauncher launcher)
    {
        var devices = Run(ffmpegPath, launcher, "-devices");
        if (!HasX11Grab(devices))
        {
            return UnsupportedMessage(ffmpegPath);
        }

        var protocols = Run(ffmpegPath, launcher, "-protocols");
        return HasUnixInput(protocols) ? null : UnsupportedMessage(ffmpegPath);
    }

    private static string UnsupportedMessage(string ffmpegPath) => $"ERROR: ffmpeg at {ffmpegPath} lacks x11grab/unix support";

    private static bool HasX11Grab(string devices)
    {
        return devices.Split('\n').Any(line =>
        {
            var fields = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return fields.Length >= 2 && fields[1] == "x11grab";
        });
    }

    private static bool HasUnixInput(string protocols)
    {
        var input = false;
        foreach (var line in protocols.Split('\n'))
        {
            var heading = line.TrimEnd('\r');
            if (heading == "Input:")
            {
                input = true;
            }
            else if (heading == "Output:")
            {
                input = false;
            }
            else if (input && heading.Trim() == "unix")
            {
                return true;
            }
        }

        return false;
    }

    private static string Run(string ffmpegPath, IChildProcessLauncher launcher, string query)
    {
        var start = new ProcessStartInfo(ffmpegPath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-hide_banner");
        start.ArgumentList.Add(query);
        using var process = new Process { StartInfo = start };
        launcher.Start(process);
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Task.WhenAll(output, error).GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffmpeg -hide_banner {query} exited with code {process.ExitCode}");
        }

        return output.Result;
    }
}
```

`src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` (full verified file; the only app-project change):

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <RuntimeIdentifier>linux-x64</RuntimeIdentifier>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <AssemblyName>MyScreenRecorder</AssemblyName>
    <RootNamespace>MyScreenRecorder.Linux</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Avalonia" Version="12.1.4" />
    <PackageReference Include="Avalonia.Desktop" Version="12.1.4" />
    <PackageReference Include="Avalonia.Themes.Simple" Version="12.1.4" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\MyScreenRecorder.Core\MyScreenRecorder.Core.csproj" />
    <ProjectReference Include="..\MyScreenRecorder.Platform.Linux\MyScreenRecorder.Platform.Linux.csproj" />
  </ItemGroup>

  <ItemGroup>
    <AvaloniaResource Include="..\MyScreenRecorder\Assets\PressStart2P-Regular.ttf" Link="Assets\Fonts\PressStart2P-Regular.ttf" Condition="Exists('..\MyScreenRecorder\Assets\PressStart2P-Regular.ttf')" />
    <None Include="..\..\tools\linux\ffmpeg" Link="ffmpeg" CopyToOutputDirectory="PreserveNewest" ExcludeFromSingleFile="true" Condition="Exists('..\..\tools\linux\ffmpeg')" />
  </ItemGroup>

</Project>
```

Core locator (`src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs`, only this hunk):

```diff
-                    if (File.Exists(candidate)) return candidate;
+                    if (File.Exists(candidate)) return Path.GetFullPath(candidate);
```

Core interface docstring (`src/MyScreenRecorder.Core/Platform/IChildProcessLauncher.cs`; method unchanged):

```csharp
using System.Diagnostics;

namespace MyScreenRecorder.Platform;

/// <summary>
/// Starts the pre-configured process (start info and event handlers already set) and registers it for cleanup
/// when the app dies. Throws only when the process did not start (whatever <see cref="Process.Start()"/> throws);
/// once the process has started, wrapping and registration failures are handled inside and never thrown, so a
/// caller that catches an exception has no running child to clean up. Does not return before the process has
/// started. May be called from any thread. Callers pass a rooted <see cref="ProcessStartInfo.FileName"/>, add
/// arguments through <see cref="ProcessStartInfo.ArgumentList"/> (leave <see cref="ProcessStartInfo.Arguments"/>
/// empty), and set <see cref="ProcessStartInfo.UseShellExecute"/> to <c>false</c>.
/// </summary>
public interface IChildProcessLauncher
{
    void Start(Process process);
}
```

Core fake (`tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs`; full verified file, script unchanged):

```csharp
using System;
using System.Diagnostics;
using System.IO;

namespace MyScreenRecorder.Core.Tests;

public sealed class FakeFfmpeg : IDisposable
{
    private const string Script = """
        #!/bin/sh
        dir=$(dirname "$0")
        mode=$(cat "$dir/mode" 2>/dev/null)
        for last; do :; done
        if [ "$mode" = exit-early ]; then exit 1; fi
        case " $* " in
          *" concat "*)
            if [ "$mode" = concat-fail ]; then echo "concat boom" >&2; exit 1; fi
            sed -n "s/^file '\(.*\)'\$/\1/p" list.txt | while read -r f; do cat "$f"; done > "$last"
            exit 0 ;;
        esac
        echo "segment warning" >&2
        if [ "$mode" = empty-output ]; then : > "$last"; else printf 'seg' > "$last"; fi
        echo total_size=1234
        if [ "$mode" = die-soon ]; then sleep 0.3; exit 1; fi
        while read -r line; do
          if [ "$line" = q ] && [ "$mode" != ignore-q ]; then break; fi
        done
        echo progress=end
        exit 0
        """;

    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("srec-fakeffmpeg-");

    public FakeFfmpeg(string mode = "")
    {
        Path = System.IO.Path.Combine(_dir.FullName, "ffmpeg");
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(Path, Script.Replace("\r\n", "\n") + "\n");
        }
        else
        {
            WriteExecutable(Path, Script.Replace("\r\n", "\n") + "\n");
            File.SetUnixFileMode(Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Mode = mode;
    }

    private static void WriteExecutable(string path, string text)
    {
        // A child forked by a parallel test inherits this process's open write handle until it execs, and exec of the script then fails with ETXTBSY; cp keeps the write handle in its own process.
        var source = path + ".src";
        File.WriteAllText(source, text);
        try
        {
            using (var copy = Process.Start(new ProcessStartInfo("/bin/cp") { UseShellExecute = false, ArgumentList = { source, path } })!)
            {
                copy.WaitForExit();
                if (copy.ExitCode != 0)
                {
                    throw new IOException("/bin/cp exited with code " + copy.ExitCode);
                }
            }
        }
        finally
        {
            File.Delete(source);
        }
    }

    public string Path { get; }

    public string DirectoryPath => _dir.FullName;

    public string Mode
    {
        set => File.WriteAllText(System.IO.Path.Combine(_dir.FullName, "mode"), value);
    }

    public void Dispose()
    {
        _dir.Delete(recursive: true);
    }
}
```

Core locator test addition (`FfmpegLocatorTests.cs`):

```csharp
    [Fact]
    public void Path_RelativeEntry_ReturnsAnAbsolutePath()
    {
        string withExe = NewDir("relative");
        string expected = Touch(withExe, "ffmpeg");
        string relative = Path.GetRelativePath(Environment.CurrentDirectory, withExe);
        Assert.False(Path.IsPathRooted(relative));

        string? result = Locator(Options(withAssembly: false, name: "ffmpeg"), NewDir("base"), () => relative).Resolve();

        Assert.Equal(expected, result);
        Assert.True(Path.IsPathRooted(result));
    }
```

`LinuxAppProcessTests.cs` visibility-only diff (implementation otherwise unchanged):

```diff
-    private static bool OnPath(string name)
+    internal static bool OnPath(string name)
-    private static async Task<(int ExitCode, string Output)> RunXwininfoAsync(params string[] arguments)
+    internal static async Task<(int ExitCode, string Output)> RunXwininfoAsync(params string[] arguments)
```

New `IntegrationCollection.cs` and the attribute applied to all three Integration classes:

```csharp
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[CollectionDefinition(DisableParallelization = true)]
public sealed class IntegrationCollection
{
}
```

```csharp
[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
```

New `IntegrationCollectionTests.cs` (I1, holds the scheduling configuration):

```csharp
using System.Reflection;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class IntegrationCollectionTests
{
    [Fact]
    public void Real_time_integration_classes_share_a_nonparallel_collection()
    {
        Assert.True(typeof(IntegrationCollection).GetCustomAttribute<CollectionDefinitionAttribute>()!.DisableParallelization);
        var integrationClasses = new[] { typeof(LinuxAppProcessTests), typeof(LauncherHostProcessTests), typeof(FfmpegSegmentIntegrationTests) };
        Assert.All(integrationClasses, type => Assert.Equal(typeof(IntegrationCollection), type.GetCustomAttribute<CollectionAttribute>()!.Type));
    }
}
```

Existing TestHost `Program.cs` after the change (full verified text):

```csharp
using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MyScreenRecorder.Audio;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Platform.Linux;
using MyScreenRecorder.Recording;
using NAudio.Wave;

namespace MyScreenRecorder.Platform.Linux.TestHost;

internal static class Program
{
    public static int Main(string[] args)
    {
        return args[0] == "segment" ? RunSegment(args) : RunChild(args);
    }

    private static int RunChild(string[] args)
    {
        var launcher = args[0] switch
        {
            "wrapped" => LinuxChildProcessLauncher.Create(),
            "fallback" => new LinuxChildProcessLauncher(null),
            _ => throw new ArgumentException("first argument: wrapped, fallback or segment"),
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

    private static int RunSegment(string[] args)
    {
        var launcher = new ReportingLauncher();
        if (!launcher.UsesParentDeathSignal)
        {
            Console.Error.WriteLine("setpriv with --pdeathsig not found");
            return 2;
        }

        using var audio = new AudioEngine(new SineCaptureFactory());
        audio.SetMic("sine");
        var pipes = new ReportingPipeFactory();
        var target = new CaptureTarget(TargetKind.Region, new Rectangle(1920, 0, 2560, 1440), "MON 2", new[] { 2 });
        var writer = new SegmentWriter(args[1], args[2], 0, target, VideoQuality.P720, AudioQuality.Aac256, audio, args[4], launcher, pipes, new X11Grab(args[3]));
        try
        {
            writer.StartAsync().GetAwaiter().GetResult();
            Console.WriteLine("STARTED " + pipes.FfmpegInput + " " + launcher.LastProcessId);
            Console.ReadLine();
            writer.StopAsync().GetAwaiter().GetResult();
            Console.WriteLine("STOPPED " + writer.FilePath);
            return 0;
        }
        finally
        {
            writer.StopAsync().GetAwaiter().GetResult();
        }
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

    private sealed class ReportingLauncher : IChildProcessLauncher
    {
        private readonly LinuxChildProcessLauncher _inner = LinuxChildProcessLauncher.Create();

        public bool UsesParentDeathSignal => _inner.UsesParentDeathSignal;

        public int LastProcessId { get; private set; }

        public void Start(Process process)
        {
            _inner.Start(process);
            LastProcessId = process.Id;
        }
    }

    private sealed class ReportingPipeFactory : IAudioPipeFactory
    {
        private readonly UnixSocketPipeFactory _inner = new();

        public string? FfmpegInput { get; private set; }

        public IAudioPipe Create(string sessionId, int index)
        {
            var pipe = _inner.Create(sessionId, index);
            FfmpegInput = pipe.FfmpegInput;
            return pipe;
        }
    }

    private sealed class SineCaptureFactory : IAudioCaptureFactory
    {
        public IAudioCapture Open(string deviceId, bool loopback)
        {
            if (deviceId != "sine")
            {
                throw new ArgumentException("unknown test device", nameof(deviceId));
            }

            return new SineCapture();
        }
    }

    private sealed class SineCapture : IAudioCapture
    {
        private const int Rate = 48000;
        private const int FramesPerChunk = Rate / 100;
        private readonly byte[] _bytes = new byte[FramesPerChunk * 2 * sizeof(float)];
        private volatile bool _running;
        private Thread? _thread;
        private int _frame;

        public WaveFormat Format { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        public event Action<byte[], int>? DataAvailable;

        public event Action? Stopped;

        public void Start()
        {
            _running = true;
            _thread = new Thread(Pump) { IsBackground = true, Name = "SineCapture" };
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            _thread?.Join(2000);
            _thread = null;
            Stopped?.Invoke();
        }

        public void Dispose() => Stop();

        private void Pump()
        {
            while (_running)
            {
                for (var i = 0; i < FramesPerChunk; i++)
                {
                    var sample = (float)(0.25 * Math.Sin(2 * Math.PI * 440 * (_frame + i) / Rate));
                    var bits = BitConverter.SingleToInt32Bits(sample);
                    BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(i * 8, 4), bits);
                    BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(i * 8 + 4, 4), bits);
                }

                _frame += FramesPerChunk;
                DataAvailable?.Invoke(_bytes, _bytes.Length);
                Thread.Sleep(10);
            }
        }
    }
}
```

New `FfmpegSegmentIntegrationTests.cs` (full verified text):

```csharp
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
public sealed class FfmpegSegmentIntegrationTests
{
    private static string Metadata(string key) => typeof(FfmpegSegmentIntegrationTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!;

    [Fact]
    public async Task AC2_three_seconds_of_sine_through_AudioEngine_make_a_real_segment_with_audio_within_400ms()
    {
        var ffmpeg = FindTool("ffmpeg");
        var ffprobe = FindTool("ffprobe");
        Assert.SkipUnless(ffmpeg is not null && ffprobe is not null, "needs ffmpeg and ffprobe with x11grab/unix (tools/linux or PATH)");
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(LinuxAppProcessTests.OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless((await LinuxAppProcessTests.RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var root = Directory.CreateTempSubdirectory("msr-real-segment-");
        var sessionId = Guid.NewGuid().ToString("N");
        var parts = Path.Combine(root.FullName, "parts");
        var segment = Path.Combine(parts, "seg_000.mkv");
        string? socketPath = null;
        var ffmpegPid = 0;
        Process? host = null;
        try
        {
            host = StartHost("segment", ffmpeg!, parts, Environment.GetEnvironmentVariable("DISPLAY")!, sessionId);
            try
            {
                var started = await ReadLine(host);
                var startedMatch = Regex.Match(started, @"^STARTED (unix:.+) (\d+)$");
                Assert.True(startedMatch.Success, "unexpected STARTED line: " + started);
                socketPath = startedMatch.Groups[1].Value.Substring("unix:".Length);
                var shimPid = int.Parse(startedMatch.Groups[2].Value, CultureInfo.InvariantCulture);
                Assert.Equal("sh", LinuxChildProcessLauncherTests.Comm(shimPid));
                ffmpegPid = LinuxChildProcessLauncherTests.WaitForProcessNamed(shimPid, "ffmpeg");
                Assert.True(File.Exists(socketPath), "the socket named by STARTED does not exist");
                await Task.Delay(3000, TestContext.Current.CancellationToken);
                await host.StandardInput.WriteAsync(Environment.NewLine.AsMemory(), TestContext.Current.CancellationToken);
                var stopped = await ReadLine(host);
                Assert.Equal("STOPPED " + segment, stopped);
                await host.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
                Assert.Equal(0, host.ExitCode);
                Assert.False(File.Exists(socketPath));
                Assert.True(LinuxChildProcessLauncherTests.WaitGone(ffmpegPid, TimeSpan.FromSeconds(1)), "ffmpeg outlived the stopped segment");
            }
            finally
            {
                if (!host.HasExited)
                {
                    host.Kill();
                }

                await host.WaitForExitAsync(TestContext.Current.CancellationToken);
                if (socketPath is not null && File.Exists(socketPath))
                {
                    File.Delete(socketPath);
                }

                if (ffmpegPid != 0)
                {
                    LinuxChildProcessLauncherTests.KillIfNamed(ffmpegPid, "ffmpeg");
                }
            }

            var probe = await Run(ffprobe!, "-v", "error", "-show_entries", "stream=codec_type,codec_name,width,height:stream_tags=DURATION", "-of", "json", segment);
            Assert.Equal(0, probe.ExitCode);
            using var json = JsonDocument.Parse(probe.Output);
            var streams = json.RootElement.GetProperty("streams").EnumerateArray().ToArray();
            var video = streams.Single(stream => stream.GetProperty("codec_type").GetString() == "video");
            var audio = streams.Single(stream => stream.GetProperty("codec_type").GetString() == "audio");
            Assert.Equal("h264", video.GetProperty("codec_name").GetString());
            Assert.Equal(1280, video.GetProperty("width").GetInt32());
            Assert.Equal(720, video.GetProperty("height").GetInt32());
            Assert.Equal("aac", audio.GetProperty("codec_name").GetString());
            var videoDuration = Duration(video);
            var audioDuration = Duration(audio);
            Assert.InRange(videoDuration, 2.8, 4.5);
            Assert.True(audioDuration >= videoDuration - 0.4, $"audio {audioDuration:F3} s ended more than 0.4 s before video {videoDuration:F3} s");
            var decode = await Run(ffmpeg!, "-v", "error", "-i", segment, "-f", "null", "-");
            Assert.Equal(0, decode.ExitCode);
            Assert.Equal(string.Empty, decode.Error);
            var volume = await Run(ffmpeg!, "-hide_banner", "-nostats", "-i", segment, "-map", "0:a:0", "-af", "volumedetect", "-f", "null", "-");
            Assert.Equal(0, volume.ExitCode);
            var match = Regex.Match(volume.Error, @"mean_volume: (-?\d+(?:\.\d+)?) dB");
            Assert.True(match.Success, "volumedetect did not report mean_volume: " + volume.Error);
            var mean = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.InRange(mean, -16.0, -14.0);
        }
        finally
        {
            host?.Dispose();
            root.Delete(recursive: true);
        }
    }

    private static double Duration(JsonElement stream)
    {
        var parts = stream.GetProperty("tags").GetProperty("DURATION").GetString()!.Split(':');
        return int.Parse(parts[0], CultureInfo.InvariantCulture) * 3600 + int.Parse(parts[1], CultureInfo.InvariantCulture) * 60 + double.Parse(parts[2], CultureInfo.InvariantCulture);
    }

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

    private static async Task<string> ReadLine(Process host)
    {
        var line = await host.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        if (line is null)
        {
            await host.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Fail("the test host exited before its protocol line: " + await host.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken));
        }

        return line;
    }

    private static string? FindTool(string name)
    {
        var pinned = Path.Combine(Metadata("RepositoryRoot"), "tools", "linux", name);
        if (File.Exists(pinned))
        {
            return pinned;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted)
            .Select(directory => Path.Combine(directory, name))
            .FirstOrDefault(File.Exists);
    }

    private static async Task<(int ExitCode, string Output, string Error)> Run(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await output, await error);
    }
}
```

New `UnixSocketPipeFactoryTests.cs` (full verified text):

```csharp
using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Collection(typeof(ProcessEnvironmentCollection))]
public sealed class UnixSocketPipeFactoryTests : IDisposable
{
    private const string SessionId = "0123456789abcdef0123456789abcdef";
    private readonly DirectoryInfo _root;

    public UnixSocketPipeFactoryTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the Unix socket factory needs Unix domain sockets");
        _root = Directory.CreateTempSubdirectory("msr-socket-tests-");
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Fact]
    public async Task Rooted_runtime_directory_connects_carries_bytes_and_unlinks_on_dispose()
    {
        var factory = new UnixSocketPipeFactory(_root.FullName);
        var pipe = factory.Create(SessionId, 7);
        var path = Path.Combine(_root.FullName, "srec_" + SessionId + "_7");
        using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        client.ReceiveTimeout = 5000;
        try
        {
            Assert.Equal("unix:" + path, pipe.FfmpegInput);
            Assert.True(File.Exists(path));
            client.Connect(new UnixDomainSocketEndPoint(path));
            await pipe.WaitForConnectionAsync(TestContext.Current.CancellationToken);
            await pipe.Stream.WriteAsync(new byte[] { 1, 2, 3, 4 }, TestContext.Current.CancellationToken);
            var received = new byte[4];
            Assert.Equal(4, client.Receive(received));
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, received);
        }
        finally
        {
            pipe.Dispose();
        }

        pipe.Dispose();
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("missing")]
    [InlineData("relative")]
    public void Unusable_runtime_directory_uses_the_CoreFx_fallback(string? kind)
    {
        string? runtime = kind switch
        {
            "missing" => Path.Combine(_root.FullName, "does-not-exist"),
            "relative" => RelativeExistingDirectory(),
            _ => kind,
        };
        var factory = new UnixSocketPipeFactory(runtime);
        var leaf = "srec_" + SessionId + "_0";
        var expected = UnixSocketPipeFactory.SocketFilePath(leaf);
        var pipe = factory.Create(SessionId, 0);
        try
        {
            Assert.Equal("unix:" + expected, pipe.FfmpegInput);
            Assert.True(Path.IsPathRooted(expected));
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }

        Assert.False(File.Exists(expected));
    }

    [Theory]
    [InlineData(107, true)]
    [InlineData(108, false)]
    public void Rooted_socket_path_limit_is_107_utf8_bytes(int bytes, bool rooted)
    {
        var directory = DirectoryForByteLength(bytes, SessionId, 0);
        var rootedPath = Path.Combine(directory, "srec_" + SessionId + "_0");
        Assert.Equal(bytes, Encoding.UTF8.GetByteCount(rootedPath));
        var expected = rooted ? rootedPath : UnixSocketPipeFactory.SocketFilePath("srec_" + SessionId + "_0");
        var pipe = new UnixSocketPipeFactory(directory).Create(SessionId, 0);
        try
        {
            Assert.Equal("unix:" + expected, pipe.FfmpegInput);
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }
    }

    [Fact]
    public void Utf8_bytes_not_character_count_decide_the_limit()
    {
        var directory = DirectoryForUnicodeLength(107, 108);
        var rootedPath = Path.Combine(directory, "srec_" + SessionId + "_0");
        Assert.Equal(107, rootedPath.Length);
        Assert.Equal(108, Encoding.UTF8.GetByteCount(rootedPath));
        var expected = UnixSocketPipeFactory.SocketFilePath("srec_" + SessionId + "_0");
        var pipe = new UnixSocketPipeFactory(directory).Create(SessionId, 0);
        try
        {
            Assert.Equal("unix:" + expected, pipe.FfmpegInput);
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }
    }

    [Fact]
    public void Default_factory_reads_XDG_RUNTIME_DIR()
    {
        using var scope = new EnvironmentScope(("XDG_RUNTIME_DIR", _root.FullName));
        var factory = new UnixSocketPipeFactory();
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", Path.Combine(_root.FullName, "changed-after-construction"));
        var pipe = factory.Create(SessionId, 0);
        var expected = Path.Combine(_root.FullName, "srec_" + SessionId + "_0");
        try
        {
            Assert.Equal("unix:" + expected, pipe.FfmpegInput);
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }
    }

    [Fact]
    public void A_disposed_socket_name_can_be_reused()
    {
        var factory = new UnixSocketPipeFactory(_root.FullName);
        factory.Create(SessionId, 0).Dispose();
        var pipe = factory.Create(SessionId, 0);
        var expected = Path.Combine(_root.FullName, "srec_" + SessionId + "_0");
        try
        {
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }
    }

    private string RelativeExistingDirectory()
    {
        var directory = Path.Combine(_root.FullName, "relative-runtime");
        Directory.CreateDirectory(directory);
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, directory);
        Assert.False(Path.IsPathRooted(relative));
        return relative;
    }

    private string DirectoryForByteLength(int targetBytes, string sessionId, int index)
    {
        var leaf = $"srec_{sessionId}_{index}";
        var padding = targetBytes - Encoding.UTF8.GetByteCount(_root.FullName) - 2 - Encoding.UTF8.GetByteCount(leaf);
        Assert.True(padding > 0);
        var directory = Path.Combine(_root.FullName, new string('a', padding));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private string DirectoryForUnicodeLength(int targetCharacters, int targetBytes)
    {
        var leaf = "srec_" + SessionId + "_0";
        var paddingCharacters = targetCharacters - _root.FullName.Length - 2 - leaf.Length;
        var paddingBytes = targetBytes - Encoding.UTF8.GetByteCount(_root.FullName) - 2 - Encoding.UTF8.GetByteCount(leaf);
        Assert.Equal(paddingCharacters + 1, paddingBytes);
        var directory = Path.Combine(_root.FullName, "é" + new string('a', paddingCharacters - 1));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
```

New `LinuxFfmpegTests.cs` (full verified text):

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxFfmpegTests : IDisposable
{
    private const string GoodDevices = "Devices:\n D. = Demuxing supported\n D  x11grab         X11 screen capture, using XCB";
    private const string GoodProtocols = "Supported file protocols:\nInput:\n  async\n  unix\nOutput:\n  crypto\n  unix";
    private readonly DirectoryInfo _root;

    public LinuxFfmpegTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the fake ffmpeg is a POSIX shell script");
        _root = Directory.CreateTempSubdirectory("msr-ffmpeg-tests-");
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Fact]
    public void Linux_locator_options_disable_embedded_extraction()
    {
        var options = LinuxFfmpeg.LocatorOptions;
        Assert.Equal("ffmpeg", options.ExecutableName);
        Assert.Null(options.ResourceAssembly);
        Assert.Null(options.ResourceName);
        Assert.Equal(string.Empty, options.ExtractDirectory);
    }

    [Fact]
    public void Complete_devices_and_protocols_pass_and_use_the_launcher_contract()
    {
        var ffmpeg = WriteFake(GoodDevices, GoodProtocols);
        var launcher = new RecordingLauncher();

        var error = LinuxFfmpeg.CheckCapabilities(ffmpeg, launcher);

        Assert.Null(error);
        Assert.Equal(2, launcher.StartInfos.Count);
        Assert.Equal(new[] { "-devices", "-protocols" }, launcher.StartInfos.Select(info => info.ArgumentList[1]));
        Assert.All(launcher.StartInfos, info =>
        {
            Assert.Equal(ffmpeg, info.FileName);
            Assert.True(Path.IsPathRooted(info.FileName));
            Assert.False(info.UseShellExecute);
            Assert.Equal(string.Empty, info.Arguments);
            Assert.Equal("-hide_banner", info.ArgumentList[0]);
            Assert.True(info.RedirectStandardOutput);
            Assert.True(info.RedirectStandardError);
        });
    }

    [Fact]
    public void A_complete_device_list_without_x11grab_gives_the_architecture_message()
    {
        var ffmpeg = WriteFake("Devices:\n D  video4linux2,v4l2 Video4Linux2 output device", GoodProtocols);

        Assert.Equal("ERROR: ffmpeg at " + ffmpeg + " lacks x11grab/unix support", LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));
    }

    [Fact]
    public void X11grab_in_a_description_is_not_a_device_name()
    {
        var ffmpeg = WriteFake("Devices:\n D  notx11grab      description mentions x11grab", GoodProtocols);

        Assert.Equal("ERROR: ffmpeg at " + ffmpeg + " lacks x11grab/unix support", LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));
    }

    [Theory]
    [InlineData("output-only")]
    [InlineData("prefix")]
    [InlineData("missing")]
    public void Unix_must_be_an_exact_protocol_under_Input(string kind)
    {
        var protocols = kind switch
        {
            "output-only" => "Supported file protocols:\nInput:\n  async\nOutput:\n  unix",
            "prefix" => "Supported file protocols:\nInput:\n  unix2\nOutput:",
            _ => "Supported file protocols:\nInput:\n  async\nOutput:",
        };
        var ffmpeg = WriteFake(GoodDevices, protocols);

        Assert.Equal("ERROR: ffmpeg at " + ffmpeg + " lacks x11grab/unix support", LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));
    }

    [Fact]
    public void A_failed_devices_query_is_not_evidence_that_support_is_missing()
    {
        var ffmpeg = WriteFake("devices boom", GoodProtocols, devicesExit: 7);

        var error = Assert.Throws<InvalidOperationException>(() => LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));

        Assert.Equal("ffmpeg -hide_banner -devices exited with code 7", error.Message);
    }

    [Fact]
    public void A_failed_protocols_query_is_not_evidence_that_support_is_missing()
    {
        var ffmpeg = WriteFake(GoodDevices, "protocols boom", protocolsExit: 8);

        var error = Assert.Throws<InvalidOperationException>(() => LinuxFfmpeg.CheckCapabilities(ffmpeg, new RecordingLauncher()));

        Assert.Equal("ffmpeg -hide_banner -protocols exited with code 8", error.Message);
    }

    [Fact]
    public void The_capability_child_reaches_the_real_launcher_with_a_rooted_file_name()
    {
        var ffmpeg = WriteFake(GoodDevices, GoodProtocols);
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, ffmpeg);
        Assert.False(Path.IsPathRooted(relative));

        Assert.Throws<ArgumentException>(() => LinuxFfmpeg.CheckCapabilities(relative, LinuxChildProcessLauncher.Create()));
    }

    private string WriteFake(string devices, string protocols, int devicesExit = 0, int protocolsExit = 0)
    {
        var path = Path.Combine(_root.FullName, "ffmpeg-" + Guid.NewGuid().ToString("N"));
        var script = "#!/bin/sh\n" +
            "if [ \"$2\" = -devices ]; then\n" +
            "cat <<'DEVICES'\n" + devices + "\nDEVICES\nexit " + devicesExit + "\nfi\n" +
            "if [ \"$2\" = -protocols ]; then\n" +
            "cat <<'PROTOCOLS'\n" + protocols + "\nPROTOCOLS\nexit " + protocolsExit + "\nfi\n" +
            "exit 9\n";
        LinuxChildProcessLauncherTests.WriteExecutable(path, script);
        return path;
    }

    private sealed class RecordingLauncher : IChildProcessLauncher
    {
        public List<ProcessStartInfo> StartInfos { get; } = new();

        public void Start(Process process)
        {
            StartInfos.Add(process.StartInfo);
            process.Start();
        }
    }
}
```

Contract with later stories:
- 3-1: the csproj item already places ffmpeg beside `dotnet run` output; create one launcher and one `FfmpegLocator(LinuxFfmpeg.LocatorOptions)` at startup, share the locator with session/controller, read `DISPLAY` once for `X11Grab`, construct `UnixSocketPipeFactory`, and call `CheckCapabilities(path, launcher)` once only when `Resolve()` returned a path (null keeps `ERROR: ffmpeg not found`). A null check result means capable; a non-null result is the exact status text. The helper does not change `RecorderController.CanStart`, so 3-1 must implement the disabled-REC path explicitly (or stop and ask before changing Core). Every capability/segment/concat/preview child obeys the rooted/`ArgumentList`/no-shell contract.
- 3-2: reuse the resolved absolute ffmpeg and the launcher for preview; no locator/capability duplication. The 2-2 shell-PID and fresh-`Process` warnings remain.
- 4-1: place `ffmpeg` and `ffprobe` in `tools/linux` and reuse this csproj item so the tarball contains `ffmpeg` beside the app (not embedded, not ffprobe); keep Linux `ResourceAssembly=null`. No embedded extraction execute-bit work is silently inherited from this story.

### File Structure Requirements

- CREATE `src/MyScreenRecorder.Platform.Linux/UnixSocketPipeFactory.cs`, `UnixSocketPipe.cs`, `LinuxFfmpeg.cs`.
- UPDATE `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs` (one return), `src/MyScreenRecorder.Core/Platform/IChildProcessLauncher.cs` (docstring only).
- UPDATE `src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` (one ffmpeg output/publish item; no C#/XAML change).
- UPDATE `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs`, `FfmpegLocatorTests.cs`.
- CREATE `tests/MyScreenRecorder.Platform.Linux.Tests/UnixSocketPipeFactoryTests.cs`, `LinuxFfmpegTests.cs`, `FfmpegSegmentIntegrationTests.cs`, `IntegrationCollection.cs`, `IntegrationCollectionTests.cs`.
- UPDATE `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs` (two visibility modifiers + collection attribute), `LauncherHostProcessTests.cs` (collection attribute only), `tests/MyScreenRecorder.Platform.Linux.TestHost/Program.cs` (add `segment`; preserve old mode).
- CREATE `docs/implementation/2-3-ffmpeg-on-linux.md` (this story; status follows the story gates).
- UPDATE `CLAUDE.md`, `docs/planning/linux-build-architecture.md`, `docs/planning/epics-linux-build.md`, `docs/implementation/sprint-status.yaml`, and this story's Dev Agent Record/status.
- NOT changed: `MyScreenRecorder.sln`, every csproj except the Linux app project named above, `src/MyScreenRecorder/**`, every `src/MyScreenRecorder.Linux/**` file except its csproj, all other Core source/tests, `README.md`, `build.ps1`, `.github/**`, `global.json`, `.gitignore`. No new project/package, no tracked `tools/` file.

### Testing Requirements

Sources: **§5.4/§5.5/§5.10** = architecture; **epic** = story 2-3 entry and NFR3; **§4** = Core launcher contract; **probe N** = Probe log below; **caller** = the Core line named; **story** = an explicit Decision Record choice. Expected values come from those owners, not copied from implementation output.

#### Group S — `UnixSocketPipeFactoryTests` (10 non-Integration cases; collection serializes environment changes)

| # | Input | Expected | Source |
|---|---|---|---|
| S1 | Existing runtime dir; fixed 32-hex id; index 7; raw same-user Unix client | exact rooted `unix:` input; socket exists/listens; wait completes; bytes 1,2,3,4 round-trip; double Dispose unlinks | §5.4; IAudioPipe; probe 4 |
| S2a | runtime null | leaf + absolute temp `CoreFxPipe_` input; create/dispose works | §5.4; probe 4 |
| S2b | runtime `""` | same fallback | §5.4 |
| S2c | runtime `<root>/does-not-exist` | same fallback, no socket constructor error | §5.4 |
| S2d | runtime relative path to an existing directory | same fallback (OQ2 decided) | story; probe/G3 |
| S3a | rooted path exactly 107 UTF-8 bytes | rooted path accepted | §5.4; probe 4 |
| S3b | rooted path exactly 108 UTF-8 bytes | fallback; no `ArgumentOutOfRangeException` | §5.4; probe 4 |
| S4 | 107 characters/108 UTF-8 bytes using `é` | fallback (byte count, not `string.Length`) | §5.4; probe/G4 |
| S5 | default factory constructed with runtime A; variable changed to missing B before `Create` | socket still rooted in A | story (composition reads once); §5.4 |
| S6 | create/dispose/create same factory/id/index | second create succeeds and socket exists; final Dispose unlinks | §5.4; probe 4 |

#### Group C — `LinuxFfmpegTests` (10 non-Integration cases; POSIX fakes copied by `cp`)

| # | Input | Expected | Source |
|---|---|---|---|
| C1 | `LinuxFfmpeg.LocatorOptions` | `ffmpeg`, null assembly/name, empty extract dir | D6, §5.10, epic hand-off |
| C2 | complete good devices/protocols fake + recording launcher | null; two start infos, exact args/rooted/no-shell/redirects | §5.5, §4; probe 3 |
| C3 | successful devices list without x11grab | exact §5.5 error containing fake path | epic AC3, §5.5 |
| C4 | device `notx11grab` whose description mentions x11grab | same error | story exact-field parse |
| C5a | `unix` only under `Output:` | same error | §5.5 "under Input:" |
| C5b | `unix2` under `Input:` | same error | story exact-entry parse |
| C5c | no `unix` under `Input:` | same error | §5.5 |
| C6 | devices exits 7 | `InvalidOperationException`: `ffmpeg -hide_banner -devices exited with code 7`; no unsupported result | OQ3/story; global unknown-vs-absence rule |
| C7 | devices good, protocols exits 8 | same shape with `-protocols` and code 8 | OQ3/story |
| C8 | relative fake path + real `LinuxChildProcessLauncher` | `ArgumentException` before a capability process starts | §4; 2-2 hand-off |

#### Group L — Core locator (1 non-Integration case)

| # | Input | Expected | Source |
|---|---|---|---|
| L1 | one relative `PATH` entry pointing at an existing temp `ffmpeg`; no beside/embedded candidate | absolute `<withExe>/ffmpeg`; rooted result | OQ1/story; §4 rooted launcher precondition; probe/G1 |

#### Group I — `IntegrationCollectionTests` (1 non-Integration case)

| # | Input | Expected | Source |
|---|---|---|---|
| I1 | `IntegrationCollection` and the three Integration test classes reflected by type | definition has `DisableParallelization=true`; every class's `CollectionAttribute.Type` is `IntegrationCollection` | story (timing-isolation decision); probe 12; G23a/G23b |

#### Group H — `FfmpegSegmentIntegrationTests` (1 Integration case)

| # | Input | Expected | Source |
|---|---|---|---|
| H1 | `segment` host, pinned tools, `:0`, MON2 bounds, P720/AAC256, 3 s 440 Hz/0.25 stereo sine through real AudioEngine/socket/SegmentWriter/launcher | protocol/process/socket lifetime; H264 1280×720 + AAC; video 2.8–4.5 s; audio ≥ video−0.4 s from stream tags; decode 0/empty; mean −16…−14 dB | epic AC2/NFR3, §5.1/§5.4/§5.5/D8; probes 1, 7; G8/G9/G12 |

Planning run: baseline 363 solution non-Integration / 72 Linux (10 Integration); reference 385 / 94 (11 Integration), 0 skipped. S10+C10+I1 are the 21 new Linux non-Integration cases; L1 is the one new Core case; H1 is the one new Integration case.

#### Guard checks (one mutation at a time on a copy; each build must succeed and the named test must fail for the stated reason)

| # | Mutation | Must fail | Planning run |
|---|---|---|---|
| G1 | locator returns `candidate` instead of `Path.GetFullPath(candidate)` | L1 expected absolute, actual relative | killed: `Assert.Equal`, absolute vs `../../../../…/ffmpeg` |
| G2 | socket limit `<=107` → `<=108` | S3b (and S4) reaches runtime and throws `ArgumentOutOfRangeException` | killed: 2 tests |
| G3 | remove `Path.IsPathRooted(rooted)` | S2d reaches relative pipe path and throws `PlatformNotSupportedException` | killed: relative row only |
| G4 | UTF-8 byte count → `rooted.Length` | S4 reaches runtime `ArgumentOutOfRangeException` | killed |
| G5 | accept any field containing `x11grab` | C4 returns null instead of the exact error | killed |
| G6 | accept `unix` regardless of Input section | C5a returns null | killed |
| G7 | nonzero-exit guard `if(false)` | C6/C7: expected `InvalidOperationException`, none thrown | killed: 2 tests |
| G8 | TestHost sine sample → `0f` | H1 `mean_volume` outside −16…−14 | killed: actual −91 dB |
| G9 | `X11Grab.EncoderArgs()` → empty | H1 NFR3 | killed: audio 2.069 s, video 3.067 s, difference 0.998 s |
| G10 | default factory constructor passes null instead of environment | S5 returns temp fallback instead of runtime A | killed |
| G11 | `UnixSocketPipe.Dispose` no longer disposes | S1 socket remains; S2/S6 busy | killed: 7 tests; exact fallback file cleaned afterwards |
| G12 | TestHost `ReportingLauncher` calls `process.Start()` directly | H1 expects shim `sh`, sees `ffmpeg` | killed in 85 ms |
| G13 | remove `unix:` from `FfmpegInput` | S1 exact-input assertion; H1 cannot connect | run it |
| G14 | remove `Directory.Exists(runtimeDirectory)` | S2c no longer falls back and constructor fails | run it |
| G15 | `<= MaxRootedPathBytes` → `< MaxRootedPathBytes` | S3a uses fallback instead of rooted 107-byte path | run it |
| G16 | change `CoreFxPipe_` prefix | every S2 expected actual path fails | run it |
| G17 | device name test `fields[1]` → `fields[0]` | C2 returns unsupported for valid ffmpeg | run it |
| G18 | never set `input=true` on `Input:` | C2 returns unsupported despite valid protocols | run it |
| G19 | omit the protocols query and return device result only | C2 expects two start infos (actual one); C5 no longer exercises protocol parsing and must be noted as a review gap | run it |
| G20 | Core FakeFfmpeg uses direct `File.WriteAllText` instead of `/bin/cp` | external 300-iteration fork race, not a normal unit assertion. Harness: four threads start `/bin/true` continuously; for 300 unique paths, write `#!/bin/sh\nexit 0\n` directly or through the cp helper, chmod 0700, start and wait; count `Win32Exception.NativeErrorCode == 26`, then delete the temp tree | 2-2 probe: 43/300 direct failures vs 0/300 cp; re-run the same harness and record (the direct count is timing-dependent) |
| G21 | locator executable name `ffmpeg` → `ffmpg` | C1 exact fields | run it |
| G22 | capability uses `ProcessStartInfo.Arguments` string instead of `ArgumentList` | C2 exact contract; a real launcher rejects it | run it |
| G23a | remove `Collection(typeof(IntegrationCollection))` from one Integration class | I1 `Assert.All`: 1 of 3 classes missing the collection | killed |
| G23b | `DisableParallelization=true` → `false` | I1 `Assert.True`: actual false | killed |
| G24 | remove `ExcludeFromSingleFile="true"` from the ffmpeg item | AC4 publish has no beside `ffmpeg` and embeds it instead (app 116294617 bytes, over the 100000000-byte ceiling) | killed by publish probe |
| G25 | remove `CopyToOutputDirectory="PreserveNewest"` | AC4 Debug output has no `ffmpeg` | killed by build-output probe |

A mutation that no input reaches is not licence to delete the line: construct the input or record a precise survivor reason. In particular, do not replace H1 stream tags with format duration, remove its content check, or weaken its 0.4 s threshold to make a mutant pass.

### Previous Story Intelligence (1-2, 2-1, 2-2, done)

- 1-2 handed off the mandated `-i :0+1920,0` probe (passed in Probe log 1), the Linux null resource assembly (embedded extraction has no execute bit), the exact X11 argument builders and the locator lookup order. Its launcher failure contract remains unchanged.
- 2-2 handed off the rooted/`ArgumentList`/no-shell precondition, the relative locator collision, the `ETXTBSY` race and the TestHost/build metadata. Reuse its cp-child writer, kill/wait cleanup, Windows-first skips, one-at-a-time mutations under timeout, dedicated drain threads and leftover checks. Do not reopen its `/bin/sh` wrap or group-signal residual (5-9).
- 2-1 supplied the assembly-level `SupportedOSPlatform("linux")`, `ProcessEnvironmentCollection`, `DOTNET_ROOT` derivation and `xwininfo -root` reachable-display skip. No new csproj attribute is needed in the test projects; 3-1 still needs its own before calling these Linux types.
- `FakeFfmpeg` consumers are `SegmentWriterTests`, `RecordingSessionTests`, and `RecorderControllerSessionTests`; each creates it only after `Assert.SkipWhen(OperatingSystem.IsWindows(), …)` in the constructor. Keep that ordering and run all of them after the writer change.
- Test-first and guard-on-a-copy worked in every previous story. `global.json` selects MTP; do not add VSTest packages. Run every `dotnet` command from the repo root with the user's `PATH`/`DOTNET_ROOT` prefix.

### Git Intelligence Summary

- Baseline `0b0e368` merge PR #7 (2-2) · `64f6cef` adds the launcher/story/TestHost · `4cf04a1` merge PR #6 (2-1 QA) · `a55c082` PR #5 · `d1750c1` PR #4 (1-4) · `df93a35` PR #3 (1-2). `FfmpegLocator.cs`, `IChildProcessLauncher.cs` and Core `FakeFfmpeg.cs` originate in the 1-2 extraction (`4e0a5d3`); no later commit through baseline changed their relevant lines. The only pre-existing working-tree edits are the expected 2-2 story completion and tracker edits.

### Latest Stack Information

- .NET SDK 10.0.403/runtime 10.0.14, `net10.0`; xunit.v3 4.0.2 on MTP; NAudio.Core 2.2.1; Avalonia 12.1.4 unchanged and unused by this story. `NamedPipeServerStream` Unix behaviour was probed on that exact runtime.
- Pinned BtbN `n9.0.2-39-g7adfbe40dc-20261031` from `autobuild-2026-10-31-12-59`, already in `tools/linux/`; its `-devices` lists `D  x11grab` and `-protocols` lists input `unix`. `ffprobe` from the same pin is required by H1. Kernel 6.8.0-149, glibc 2.39, util-linux 2.39.3, dash `/bin/sh`, live X11 `DISPLAY=:0`, `XDG_RUNTIME_DIR=/run/user/1000` mode 0700.

### Probe log (all under `/tmp/opencode/2-3-planning`; repository untouched)

1. **Mandated X11 capture (PASS).** From the repo root:
   ```bash
   DISPLAY=:0 tools/linux/ffmpeg -hide_banner -loglevel info -y -f x11grab -framerate 15 -draw_mouse 1 -video_size 2560x1440 -thread_queue_size 1024 -i :0+1920,0 -t 3 -map 0:v -vf "scale=-2:min(720\,ih):flags=bicubic,format=yuv420p" -c:v libx264 -preset veryfast -crf 28 -g 30 -x264-params sliced-threads=1 /tmp/opencode/2-3-planning/probes/x11grab-colon0.mkv
   tools/linux/ffmpeg -hide_banner -loglevel error -i /tmp/opencode/2-3-planning/probes/x11grab-colon0.mkv -f null -
   tools/linux/ffprobe -v error -show_entries format=duration:stream=index,codec_type,width,height,duration -of json /tmp/opencode/2-3-planning/probes/x11grab-colon0.mkv
   ```
   Capture exit 0; input identified as `x11grab, from ':0+1920,0'`; 45 frames, 1280×720; decode exit 0 and stderr 0 bytes; format duration `3.000000`. This is the epic's stop/go probe: **go**.
2. Environment/baseline: `git status --short` showed only the two expected doc edits; HEAD `0b0e368`; `tools/linux/ffmpeg -version` = `n9.0.2-39-g7adfbe40dc-20261031`; `XDG_RUNTIME_DIR=/run/user/1000`, mode 0700 owner timmy. Scratch copy omitted `.git`, `bin`, `obj`, `tools`, then symlinked `tools/`. Baseline Debug build 0/0; non-Integration 363; Linux 72/0/0.
3. Capability output: `tools/linux/ffmpeg -hide_banner -devices >devices.stdout 2>devices.stderr` → exit 0, stdout 477 bytes, stderr 0; line ` D  x11grab         X11 screen capture, using XCB`. `-protocols` → exit 0, stdout 645 bytes/stderr 0; `Input:` contains exact line `  unix`, and `Output:` has a separate `unix`. These are the good fixture shapes in C2.
4. .NET socket semantics (`probes/PipeSemantics`, `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet run`): rooted name created a socket (`File.Exists=True`) and double Dispose unlinked it; non-rooted `srec_<id>_0` created `/tmp/CoreFxPipe_srec_<id>_0` and Dispose unlinked it; with `TMPDIR=/tmp/opencode/2-3-planning/probes/custom-tmp`, the fallback moved to that directory. Exactly 107 UTF-8 bytes created successfully; exactly 108 threw `ArgumentOutOfRangeException` ("invalid length … between 1 and 108 characters"). The rooted socket's numeric mode was 509 = 0755 under umask 022. The first length-padding probe was off by one and was corrected before recording these results.
5. Locator: baseline code at `FfmpegLocator.cs:121-129` returns `Path.Combine(entry, name)` unchanged, hence a relative existing entry returns a relative path. The one-line absolutize reference compiled; G1 killed L1 with actual `../../../../…/ffmpeg`. Skip vs absolutize remains OQ1 because it changes shared Windows code.
6. Reference product/unit build: all three new product files, the Core edits, FakeFfmpeg and S/C/L tests built 0 warnings/0 errors. Linux non-Integration 82/82 and solution non-Integration 384/384 were green at that intermediate point, before H1 and I1 were added.
7. Real segment: manual `segment` host run printed `STARTED unix:/run/user/1000/srec_<id>_0` and `STOPPED …/seg_000.mkv`, exit 0. File size 293632 bytes. Full ffprobe showed H264/1280×720 and AAC; `format.duration=3.067000`; video `tags.DURATION=00:00:03.067000000`, audio `00:00:02.837000000` (difference 0.230 s); no `stream.duration` fields. `volumedetect`: mean −15.1 dB, max −10.1 dB. An earlier wrong-path probe produced `setpriv: failed to execute … No such file or directory` and was rerun with the actual scratch `repo/tools/linux/ffmpeg`; it is not a product failure.
8. Real capability helper (`probes/CapabilityProbe`, reference Platform.Linux + real launcher): output `ffmpeg|True|True|''` then `<null>`, build/run 0 warnings. Final full Linux runs: 94 total, 0 failed/skipped; Integration-only 11. Final Debug and Release `--no-incremental` builds both 0/0; final solution non-Integration 385/0/0.
9. Planning mutants: G1–G12 each compiled (G11's first `GC.KeepAlive` form did not compile and was replaced with `_ = _pipe;`, which compiled and failed 7 tests) and failed the named tests. Key outputs: G2 runtime path-length exception; G3 relative-path `PlatformNotSupportedException`; G4 UTF-8 exception; G5/C4 and G6/C5a returned null incorrectly; G7 no exception; G8 mean −91; G9 audio 2.069/video 3.067; G10 fallback path; G12 `Expected: "sh" Actual: "ffmpeg"`. After restoring all sources at that stage, Debug build 0/0 and Linux 93/93 were green again (I1 was added later). The fixed fallback socket left by G11 was explicitly removed.
10. ETXTBSY numbers are deliberately reused, not re-measured: story 2-2 Completion Notes/probe `dev22/etxtbsy` = 43 of 300 direct writes failed `Win32Exception` 26 (`ETXTBSY`), 0 of 300 via `/bin/cp`; its doc-claims verifier independently saw 50/300 direct and 0/300 cp. The Core helper uses the same mechanism and all existing Core tests passed.
11. Integration-test calibration failures (fixed before the green reference): selecting `stream=duration` produced `KeyNotFoundException` because this MKV exposes only `tags.DURATION`; `TimeSpan.Parse` overflowed on nine fractional digits; the first max-volume expectation (−13…−11) failed at −10.2 despite the correct mean. The final test uses tag parsing and mean −16…−14. These are recorded so the implementer does not "simplify" those choices.
12. Timing isolation: one unserialized full-suite run failed at audio 2.666/video 3.134 (0.468 s); ten consecutive standalone H1 runs passed. After `IntegrationCollection` and then I1 were added, three full runs each passed 94/94 with 0 skipped (44.9–45.1 s), and Integration-only passed 11/11. The threshold and media inputs stayed unchanged.

13. D6 copy item: after the csproj `None` addition, Debug output `ffmpeg` was mode 0755, 173534088 bytes, sha256 `384742b75419584d065bbf372613f9f7e8ccf22525b421c16a2ee679a78ee748` (identical to `tools/linux/ffmpeg`). The exact single-file publish command in Task 4 produced `MyScreenRecorder` (48385081 bytes) and `ffmpeg` (same size/hash/mode), plus PDBs and no `ffprobe`. Build and publish both 0 warnings/0 errors. With the tools symlink absent, a clean Linux-app build was also 0/0 and copied no ffmpeg (the `Condition` holds). G24 produced no beside ffmpeg and a 116294617-byte single file; G25 left no Debug ffmpeg. `CopyToPublishDirectory="PreserveNewest"` was also probed: removing it still produced the same publish on SDK 10.0.403 because `ExcludeFromSingleFile=true` performs the publish copy, so the redundant attribute was removed from the final reference rather than kept as an untested line.

### Out of scope

- Linux app composition, `RecorderController` changes and the actual REC-disabled/status UI (3-1); PulseAudio capture/device catalogs and real microphone/speaker tests (2-4); preview, region and overlays (3-x).
- `RecordingSession` concat/final MP4, pause/resume and Linux smoke L1–L13 (3-1); H1 is deliberately one real segment for NFR3.
- build.sh/tarball, ffmpeg download/pin replacement, release packaging/licenses and README runtime dependencies (4-1); release workflow (4-2). The csproj's build/publish copy item itself is in scope here so 3-1 can run.
- Any WPF source edit or Windows x264 change; the only Windows-facing work is verification of the shared one-line locator change. Backlog 5-8 owns a Windows clap failure.
- Launcher redesign, process-group/cgroup signals (5-9), orphan sweep (5-2), `KillOnParentExit` (5-7), ControllerFixture temp leak (5-10), cross-user socket integration requiring another account, and adding an unprescribed capability timeout (OQ3).

### References

- [Source: `docs/planning/epics-linux-build.md` - §1 FR1, NFR3, NFR4; §2 working rules; §3 DoD; §4 Windows smoke; §6 stories 2-3, 3-1, 3-2, 4-1; §7 sequencing]
- [Source: `docs/planning/linux-build-architecture.md` - §2 D6–D10; §3.2/§3.3; §4 `IChildProcessLauncher`, `IAudioPipe(Factory)`, `PlatformServices`, `X11Grab`, locator options; §5.1; §5.4; §5.5; §5.10; §5.11; §6; §7]
- [Source: `docs/implementation/2-2-linux-process-launcher.md` - Decision Record 2026-11-18/19/20; Contract with later stories; WriteExecutable/ETXTBSY notes; TestHost patterns; Guard checks; DoD walk]
- [Source: `docs/implementation/1-2-recording-pipeline-into-core.md` - Decision Record (locator/order/launcher), Dev Notes hand-off to 2-3, X11 golden args, Review Findings]
- [Source: `docs/implementation/2-1-linux-projects-skeleton.md` - Decision Record (SupportedOSPlatform), Test patterns, Traps, Previous Story Intelligence, QA findings]
- [Source: `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs:28-52,115-140`; `FfmpegLocatorOptions.cs:1-5`; `SegmentWriter.cs:71-148,159-220,281-391`; `RecordingSession.cs:78-137,155-178,271-296,316-431`; `Audio/AudioEngine.cs:97-141,201-268`; `Recording/X11Grab.cs:22-37`; `Platform/IChildProcessLauncher.cs:5-15`; `IAudioPipe.cs`; `IAudioPipeFactory.cs`; `PlatformServices.cs` at `0b0e368`]
- [Source: `src/MyScreenRecorder/Platform/Windows/WindowsNamedPipeFactory.cs:6-14`; `WindowsNamedPipe.cs:9-30`; `JobObjectProcessLauncher.cs:8-25`; `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs:54-90`; `SessionCheck.cs`; `src/MyScreenRecorder.Core/Controller/RecorderController.cs:89-95,324-328,378-399`]
- [Source: `tests/MyScreenRecorder.Platform.Linux.TestHost/Program.cs`; `tests/MyScreenRecorder.Platform.Linux.Tests/MyScreenRecorder.Platform.Linux.Tests.csproj`; `LinuxAppProcessTests.cs:91-131,148-223`; `LauncherHostProcessTests.cs`; `LinuxChildProcessLauncherTests.cs:44-155`; `LauncherSegmentWriterTests.cs`; `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs`; `SegmentWriterTests.cs`; `RecordingSessionTests.cs`; `RecorderControllerSessionTests.cs`; `FfmpegLocatorTests.cs`; `SegmentWriterStartInfoTests.cs:98-140`; `ScreenGrabTests.cs:38-72` at `0b0e368`]
- [Source: `CLAUDE.md` - Commands, test rules, Architecture (Linux, Audio path, Process hygiene), Conventions]

## Dev Agent Record

### Agent Model Used

DeepSeek V4.1 Flash 1017 (`provider opencode-go`, model ID `deepseek-v4.1-flash`), as the implementation subagent of the orchestrating session.

Branch `feat/linux-2-3-ffmpeg-on-linux`, created with `git switch -c feat/linux-2-3-ffmpeg-on-linux --no-track origin/main` after `git fetch origin`. HEAD is `0b0e3682f60e43820dd9ac6c86a7ba38a60bec32` (2-2 merge PR #7), equal to `origin/main` at branch time. `git config branch.feat/linux-2-3-ffmpeg-on-linux.merge` prints nothing and `git branch -vv` shows no upstream for the branch. The two pre-existing edits (`docs/implementation/2-2-linux-process-launcher.md`, `docs/implementation/sprint-status.yaml`) and this story file were preserved and ride with the implementation. Nothing staged.

### Debug Log References

Logs and the mutation driver live in `/tmp/opencode/2-3-dev/` (`logs/`, `results.jsonl`, `driver.py`, pristine copy `repo/`, mutant copy `mut/`, `mut25/`).

- Prerequisites (all match Task 1): `test -x tools/linux/ffmpeg tools/linux/ffprobe` passes; `ffmpeg -version` starts `ffmpeg version n9.0.2-39-g7adfbe40dc-20261031`; `DISPLAY=:0 xwininfo -root` exits 0; `XDG_RUNTIME_DIR=/run/user/1000`; `setpriv from util-linux 2.39.3` with `--pdeathsig keep|clear|<signame>`; both tools mode 0755, ffmpeg 173534088 bytes, sha256 `384742b75419584d065bbf372613f9f7e8ccf22525b421c16a2ee679a78ee748`.
- Baseline: Debug solution build 0 warnings/0 errors; `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` 363/0/0; `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` 72/0/0 (`logs/00`–`02`).
- Red step (`logs/03-red-linux-tests.txt`): build of the Linux test project with the product files absent gives 17 unique errors: `UnixSocketPipeFactoryTests.cs` 6×`CS0246` (`The type or namespace name 'UnixSocketPipeFactory' could not be found`) and 3×`CS0103`; `LinuxFfmpegTests.cs` 8×`CS0103` (`The name 'LinuxFfmpeg' does not exist in the current context`). No other error source. No `CS0234` appeared: both tests reference the types unqualified, so the compiler reports a missing name rather than a missing namespace; the red is caused by the absent product types, as intended. Task 2's red-step sentence was corrected accordingly.
- Task 3 (`logs/04`, `05`): `FfmpegLocatorTests` 21/21; Core project 302/302. ETXTBSY harness (`/tmp/opencode/2-3-dev/etxtbsy`, four `/bin/true` fork threads, 300 unique scripts, chmod 0700, start+wait, count `Win32Exception.NativeErrorCode == 26`): direct `File.WriteAllText` **65/300** failures, `/bin/cp` **0/300** — the race reproduces and the cp child removes it.
- Task 4 (`logs/06`–`09`): Linux non-Integration **83/83**, 0 skipped; H1 `AC2_three_seconds_of_sine_through_AudioEngine_make_a_real_segment_with_audio_within_400ms` **ran and passed**, 1/1, 0 skipped, 4.07 s (not skipped: pinned tools, `DISPLAY=:0`, `xwininfo` present). Linux app Debug build 0/0; `bin/Debug/net10.0/linux-x64/ffmpeg` mode 0755, 173534088 bytes, `cmp -s` 0. Publish to `/tmp/opencode/msr-2-3-publish` 0 warnings/0 errors: `ffmpeg` mode 0755 173534088 bytes `cmp -s` 0, `MyScreenRecorder` 48385403 bytes (< 100000000), no `ffprobe`. (The planning probe's single file was 48385081 bytes; the assertion is the ceiling, so this is expected variance.)
- C2 evidence: the passing C2 test asserted exactly two capability start infos, `ffmpeg -hide_banner -devices` then `ffmpeg -hide_banner -protocols`, each with the fake path as a rooted `FileName`, `UseShellExecute = false`, empty `Arguments`, both redirects on; G19 (protocols query omitted) failed C2 at `Expected: 2 / Actual: 1`, and G22 (`Arguments` string instead of `ArgumentList`) failed C2 inside its `ArgumentList[1]` assertion.
- Task 5: one mutation at a time in `/tmp/opencode/2-3-dev/mut` (pristine `repo/` synced before each mutant; `dotnet build --no-incremental`, then the named class and the whole affected project, each under `timeout 900`). `results.jsonl` holds every mutant's build result, named/project summaries and failure excerpt; `logs/mut-G*-*.txt` the raw output. Every mutant compiled (G6's removal of the `input` reads leaves one `CS0219` warning; all other builds 0 warnings/0 errors). G24/G25 were probed on the copy with the story's exact publish/build commands (`logs/mut-G24-publish.txt`, `logs/mut-G25-build.txt`). Leftover checks after the unmutated full runs: `pgrep -af '[M]yScreenRecorder.Platform.Linux.TestHost|[x]11grab'` empty; `find /tmp -maxdepth 1` for `msr-socket-tests-*`/`msr-ffmpeg-tests-*`/`msr-real-segment-*` empty; `find /tmp /run/user/1000 -maxdepth 2 -name '*0123456789abcdef0123456789abcdef*'` empty; no ffmpeg process. G11 left one fixed-session fallback socket (`/tmp/CoreFxPipe_srec_0123456789abcdef0123456789abcdef_0`), recorded in `results.jsonl` (`removed_sockets`) and removed.
- Task 7 (`logs/10`–`14`): Debug and Release solution builds `--no-incremental` 0 warnings/0 errors; solution non-Integration **385/385/0 skipped** on each of three runs; Linux project **94/94/0 skipped** on each of three runs (44.9 s, 44.9 s, 45.2 s); `--filter-trait "Category=Integration"` **11/11**. Core alone 302, Linux non-Integration alone 83.
- Boundaries: `git diff --stat -- src/MyScreenRecorder` empty; the only app csproj change is `src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` (one `None` item); the only Core product files are `Platform/IChildProcessLauncher.cs` (docstring) and `Recording/FfmpegLocator.cs` (one return); the only Core-test files are `FakeFfmpeg.cs` and `FfmpegLocatorTests.cs`; no `.sln` change, no new project, no `README.md`/`build.ps1`/`.github` change.
- **Windows smoke follow-up (2026-12-28)** — The user confirmed W1–W9 passed on Windows with `MyScreenRecorder.exe` from [v1.2.0-rc.2](https://github.com/TimmyGray/MyScreenRecorder/releases/tag/v1.2.0-rc.2). See [story 4-2](4-2-release-workflow.md#github-acceptance--2026-12-28) for the released file's SHA-256 and build evidence.

### Completion Notes List

Deviations from the story, each with the normative section updated:

1. **Red-step compiler codes.** Story Task 2's red step named `CS0246`/`CS0234`. Reality: 17 unique errors, `CS0246` for `UnixSocketPipeFactory` and `CS0103` for `LinuxFfmpeg`; no `CS0234`, because the tests reference both types unqualified and no namespace-qualified reference exists. The red is of the intended cause (absent product types); no test expectation was changed. Task 2's red-step sentence was edited to state the actual codes and when `CS0234` would appear.
2. **G9 measurement.** The planning kill measured audio 2.069 s/video 3.067 s; development measured audio 1.727 s/video 3.067 s. The assertion is the 0.4 s rule and both runs exceed it, so the mutant is killed for the D8 reason; NFR3 and the threshold were not touched. Recorded here and in the guard table, no normative change needed.
3. **Probe-size variance.** The publish probe's single file was 48385081 bytes; development produced 48385403 bytes (same sources plus this story's edits). AC4 asserts `< 100000000`, so no change. G24's embedded single file was 116294611 bytes versus 116294617 in planning (again source variance). AC4 and AC7 text unchanged.
4. **No other deviation.** The Contract Guardrail texts (three product files, TestHost, the new test classes, L1, the csproj item, the locator hunk, the interface docstring, `FakeFfmpeg`) were applied verbatim and compiled; `LauncherHostProcessTests`/`LinuxAppProcessTests` received only the collection attribute and the two `internal static` modifiers. `SegmentWriter`, `RecordingSession`, `AudioEngine`, `X11Grab`, `PlatformServices`, `RecorderController`, every WPF file, `README.md`, `build.ps1`, `.github/**` and `MyScreenRecorder.sln` are unchanged. The TestHost csproj was not touched (the `segment` mode needs no reference).

Guard checks (one mutation at a time on a copy; every mutant compiled; named test + whole affected project):

| # | Mutation | Result | Killing test and actual failure |
|---|---|---|---|
| G1 | `FfmpegLocator` returns `candidate` | killed | `Path_RelativeEntry_ReturnsAnAbsolutePath`: `Assert.Equal` — expected `/tmp/srec-locator-…/relative/ffmpeg`, actual `../../../../../../../../srec-locator-…/relative/ffmpeg` |
| G2 | socket limit `<=107` → `<=108` | killed (2 tests) | `Rooted_socket_path_limit_is_107_utf8_bytes(bytes: 108)` and `Utf8_bytes_not_character_count_decide_the_limit`: `System.ArgumentOutOfRangeException : The path '…' is of an invalid length for use with domain sockets … between 1 and 108 characters` |
| G3 | remove `Path.IsPathRooted(rooted)` | killed (relative row only) | `Unusable_runtime_directory_uses_the_CoreFx_fallback(kind: "relative")`: `System.PlatformNotSupportedException : The name of a pipe on this platform must be a valid file name or a valid absolute path` |
| G4 | UTF-8 byte count → `rooted.Length` | killed | `Utf8_bytes_not_character_count_decide_the_limit`: `ArgumentOutOfRangeException` for the 108-byte `é` path |
| G5 | accept any field containing `x11grab` | killed | `X11grab_in_a_description_is_not_a_device_name`: `Assert.Equal` — expected the error, actual `null` |
| G6 | accept `unix` regardless of `Input:` | killed | `Unix_must_be_an_exact_protocol_under_Input(kind: "output-only")`: expected the error, actual `null` |
| G7 | nonzero-exit guard `if(false)` | killed (2 tests) | `A_failed_devices_query…` and `A_failed_protocols_query…`: `Assert.Throws: No exception was thrown`, expected `InvalidOperationException` |
| G8 | TestHost sine sample → `0f` | killed | H1 `Assert.InRange` mean_volume: range (−16,−14), actual **−91** |
| G9 | `X11Grab.EncoderArgs()` empty | killed | H1: `audio 1.727 s ended more than 0.4 s before video 3.067 s` |
| G10 | default factory passes `null` | killed | `Default_factory_reads_XDG_RUNTIME_DIR`: expected `unix:/tmp/msr-socket-tests-…/srec_…`, actual `unix:/tmp/CoreFxPipe_srec_…` |
| G11 | `UnixSocketPipe.Dispose` no longer disposes (7 tests) | killed | `A_disposed_socket_name_can_be_reused`: `System.IO.IOException : All pipe instances are busy`; one fixed-session fallback socket removed afterwards |
| G12 | `ReportingLauncher` calls `process.Start()` | killed (79 ms) | H1 `Assert.Equal` — expected `"sh"`, actual `"ffmpeg"` |
| G13 | remove `unix:` from `FfmpegInput` | killed (9 named + H1 in the project run) | `Rooted_socket_path_limit…` and the other S cases: `Assert.Equal` `unix:…` vs the bare path; the whole-project run adds H1's `unexpected STARTED line` |
| G14 | remove `Directory.Exists(runtimeDirectory)` | killed | `Unusable_runtime_directory…(kind: "missing")`: `System.Net.Sockets.SocketException : Cannot assign requested address` |
| G15 | `<=` → `<` | killed | `Rooted_socket_path_limit_is_107_utf8_bytes(bytes: 107, rooted: True)`: expected the rooted path, actual the `CoreFxPipe_` fallback |
| G16 | change the `CoreFxPipe_` prefix | killed (6 tests) | `Rooted_socket_path_limit…(bytes: 108)`: `Assert.True(File.Exists(expected))` — expected True, actual False |
| G17 | `fields[1]` → `fields[0]` | killed (2 tests) | `Complete_devices_and_protocols…`: `Assert.Null` — a valid listing returns `ERROR: ffmpeg at … lacks x11grab/unix support` |
| G18 | never set `input=true` | killed | `Complete_devices_and_protocols…`: `Assert.Null` — actual the unsupported error |
| G19 | omit the protocols query | killed (5 tests) | `Complete_devices_and_protocols…`: `Assert.Equal` — expected 2 start infos, actual 1; review gap noted: C5 variants then no longer exercise protocol parsing |
| G20 | Core `FakeFfmpeg` direct write | killed by the external harness, not a unit test (as the story requires) | harness: direct **65/300** `Win32Exception` 26 (`ETXTBSY`), cp **0/300**; the mutant compiles and the Core suite passes 302/302, which is why the measurement, not the suite, is the guard |
| G21 | `ExecutableName` `ffmpeg` → `ffmpg` | killed | `Linux_locator_options_disable_embedded_extraction`: `Assert.Equal` — expected `ffmpeg`, actual `ffmpg` |
| G22 | capability uses `Arguments` | killed | `Complete_devices_and_protocols…`: `ArgumentOutOfRangeException` on `ArgumentList[1]` (empty list) |
| G23a | remove `[Collection(typeof(IntegrationCollection))]` from one class | killed | I1 `Assert.All`: 1 of 3 items did not pass (the class's `CollectionAttribute` is null) |
| G23b | `DisableParallelization = true` → `false` | killed | I1 `Assert.True`: expected True, actual False |
| G24 | remove `ExcludeFromSingleFile="true"` | killed by the publish probe | publish has no beside `ffmpeg`; `MyScreenRecorder` is 116294611 bytes, over the 100000000 ceiling |
| G25 | remove `CopyToOutputDirectory="PreserveNewest"` | killed by the build-output probe | fresh Debug output has no `ffmpeg` (build 0/0) |

No survivors. Mutants whose build failed: none.

### Review Findings

Guard survivors: none (G1–G25 above).

**Pre-handover review** (fresh subagent, lenses members/premises/edges, 2026-11-28; probes in its own copy): reproduced Linux non-Integration 83/83, Core 302/302 (303 with its own scratch probe), H1 passed (4.2 s), Integration-only 11/11, Debug-output ffmpeg byte-identical; every member inventory held (launcher-precondition callers, the three locator result kinds, the single `XDG_RUNTIME_DIR` reader, the 3-1 hand-off texts agreeing across story/architecture/epics); every probed premise held (107/108-byte boundary, `CoreFxPipe_` fallback and unlink, `-devices`/`-protocols` output shapes, ETXTBSY re-measured 41/150 direct vs 0/300 cp, `tags.DURATION` shape, `Path.GetFullPath` in the per-entry try). Findings and outcomes:
1. (Low, fixed) the OQ3 Decision Record and architecture §5.5 said "whitespace-delimited" while the parser splits on spaces only (`LinuxFfmpeg.cs` `Split(' ')`), and said "between the `Input:` and `Output:` headings" without the column-0 requirement — a tab-separated device line or an `Input: ` with a trailing space would give a false unsupported message, forms the pinned ffmpeg never emits. Both texts now say "space-delimited" and name the column-0 headings; broadening the parser was rejected (the message texts and the verified Contract Guardrail are the contract).
2. (Informational, accepted) a pre-existing regular file at the rooted socket path is silently unlinked and replaced by the socket (probed); recorded in Trap 5.
3. (Informational, accepted) .NET snapshots the pipe fallback root at the first pipe use, not per call, while `SocketFilePath` maps per call through `Path.GetTempPath()` — no production or test path changes `TMPDIR` mid-process, so the documented mapping holds in every real scenario.
4. (Informational, accepted) S2/S3 use the fixed session id in shared `/tmp`; a leftover socket from a killed run fails them with "All pipe instances are busy" (G11's evidence) — the story's leftover checks manage it, and a per-run random id would deviate from AC1's named fixture.
Unverifiable: Windows runtime behaviour (the user's smoke W1–W9, AC6); the reviewer did not re-run the single-file publish (the dev artifacts and the driver log show the exact expected outputs).

**Doc claims check** (fresh subagent, 630 listed items, 2026-11-28; probes in its own copy): all 12 Contract Guardrail embedded texts byte-identical to the working tree; every re-measured claim agrees (builds 0/0, Core 302, Linux non-Integration 83, solution 385, Linux 94 with 11 Integration, H1 4.0 s, the 107/108 boundary with the exact exception wording, the ffprobe tag shape, the Debug/publish delivery probes, the clean build without `tools/`); the affected-documents pass found no stale or falsified sentence in README.md, build.ps1, `.github/workflows/release.yml` or the tracker. Two partials in the story's own normative sections, both fixed:
1. AC1/S1 named `/run/user/1000` and a literal `FfmpegInput` while the test uses a temp rooted directory (`UnixSocketPipeFactoryTests.cs:31-33`) — AC1 now says "an existing rooted runtime directory (on the dev machine, `/run/user/1000`; the test uses a temp directory)" and `unix: + <runtime-dir>/srec_…_7`.
2. The OQ3 entry said "with a rooted `FileName`" as if the check enforced it; rootedness is the caller's obligation (C8's relative input never starts a child, `LinuxChildProcessLauncher.cs:59-90`) — the entry and architecture §5.5 now say "caller-supplied".
The corrected sentences were re-checked against the same `path:line` evidence the two reviewers cited (`LinuxFfmpeg.cs:26-60`, `LinuxChildProcessLauncher.cs:59-90`, `UnixSocketPipeFactoryTests.cs:31-33`). Owners out of reach: the dotnet/runtime `NamedPipeServerStream` Unix source (probed on the pinned runtime instead) and the Windows runtime (AC6, correctly pending).

Itemized epic §3 Definition of Done:

1. **Every AC passes with the evidence it names.** AC1: S1–S6, 10/10 in the non-Integration Linux run. AC2: H1 `AC2_three_seconds_of_sine_through_AudioEngine_make_a_real_segment_with_audio_within_400ms` ran and passed (1/1, 0 skipped, 4.07 s), 3 s sine, real `AudioEngine`/`UnixSocketPipeFactory`/`SegmentWriter`/`LinuxChildProcessLauncher`, H264 1280×720 + AAC, `tags.DURATION` audio ≥ video − 0.4 s, decode exit 0 with empty stderr, `mean_volume` in −16…−14 dB. AC3: C1–C8, 10/10. AC4: C1 exact options; L1 relative-`PATH` absolutize (Core 21/21 locator class); Debug output and publish both hold an executable byte-identical `ffmpeg`, single file 48385403 < 100000000, no `ffprobe`. AC5: the interface docstring and architecture §4 carry the precondition verbatim; harness direct 65/300 vs cp 0/300. AC6 passed in the user’s Windows follow-up on 2026-12-28. AC7: builds 0/0 Debug and Release, 385 solution non-Integration, 94 Linux (11 Integration), 302 Core, 83 Linux non-Integration, boundaries as listed in Debug Log References.
2. **`dotnet build MyScreenRecorder.sln -c Debug`**: 0 errors, 0 warnings (also with `--no-incremental`; Release likewise).
3. **`dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"`**: 385/385, three consecutive runs; `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` 94/94 with 0 skipped, three consecutive runs; Integration-only 11/11.
4. **Every new negative test on a copy with its guard removed**: G1–G25 table above; every mutant compiled, none survived.
5. **Comments**: `git diff -U0 | grep -E '^\+\s*(#|//|--)'` shows only the `IChildProcessLauncher` docstring addition, the `FakeFfmpeg` `ETXTBSY` reason and the factory's single `///` summary; the TestHost's 2-2 thread comment is retained, not new; nothing restates code.
6. **`CLAUDE.md` updated**: Linux test bullet (S/C/H, ffprobe, ~4 s, collection, TestHost `segment`), Platform.Linux contents, `unix:` audio path and fallback, locator absolutize, csproj copy item, Core interface precondition, Core fake `/bin/cp`. `README.md` untouched (no user-facing sentence became false; Linux packaging is 4-1).
7. **Windows smoke** — The user waived this check for the 2026-12-04 merge and deferred it to the combined build. The user confirmed W1–W9 passed on `v1.2.0-rc.2` on 2026-12-28.
8. **Linux smoke**: not applicable before 3-1 — L1–L13 need the composition root this story does not build; H1 is the automated NFR3 check that replaces the segment part here.
9. **Nothing committed/pushed/opened**: the working tree is uncommitted; no attribution text was added anywhere.

### File List

CREATED:
- `src/MyScreenRecorder.Platform.Linux/UnixSocketPipeFactory.cs`
- `src/MyScreenRecorder.Platform.Linux/UnixSocketPipe.cs`
- `src/MyScreenRecorder.Platform.Linux/LinuxFfmpeg.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/UnixSocketPipeFactoryTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxFfmpegTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/FfmpegSegmentIntegrationTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/IntegrationCollection.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/IntegrationCollectionTests.cs`
- `docs/implementation/2-3-ffmpeg-on-linux.md` (this story; created during planning, status now `review`)

UPDATED:
- `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs` (one return: `Path.GetFullPath(candidate)`)
- `src/MyScreenRecorder.Core/Platform/IChildProcessLauncher.cs` (docstring precondition only)
- `src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` (one conditioned `None` ffmpeg item)
- `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs` (`/bin/cp` writer)
- `tests/MyScreenRecorder.Core.Tests/FfmpegLocatorTests.cs` (L1)
- `tests/MyScreenRecorder.Platform.Linux.TestHost/Program.cs` (`segment` mode; `wrapped`/`fallback` preserved)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs` (collection attribute; two helpers `internal static`)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LauncherHostProcessTests.cs` (collection attribute only)
- `CLAUDE.md`, `docs/planning/linux-build-architecture.md`, `docs/planning/epics-linux-build.md` (Task 6)
- `docs/implementation/sprint-status.yaml` (2-3 line → `review`; the pre-existing 2-2 completion edit preserved)

## Change Log

- 2026-11-28: Story created ready-for-dev with blocking OQ1–OQ4. Epic AC1–AC3 retained and sharpened: AC1 adds exact paths, 107/108-byte and UTF-8 cases, connection/dispose and the proposed relative-runtime fallback; AC2 adds the exact real collaborators, sine, host protocol, codec/duration/content assertions and the `tags.DURATION` measurement; AC3 adds the fake output, exact parsing and proposed nonzero-query outcome. AC4–AC7 added for locator/options, interface/ETXTBSY, mandatory Windows smoke and files/build/counts/boundaries. The mandated `:0+1920,0` probe passed. Reference implementation verified in `/tmp/opencode/2-3-planning/repo`: Debug/Release 0 warnings/0 errors, solution non-Integration 385/385, Linux 94/94 including 11 Integration, 0 skipped (three serialized full runs); G1–G12, G23a/G23b and G24/G25 killed. No repository file was edited.
- 2026-11-28: Open Questions OQ1–OQ4 answered by the user (all four recommendations): absolutize a matching relative `PATH` result (OQ1); a relative existing `XDG_RUNTIME_DIR` counts as unusable and uses the non-rooted `CoreFxPipe_` fallback (OQ2); a failed capability query propagates start exceptions and throws exact `InvalidOperationException`s on nonzero exits, and no timeout is added (OQ3); the AC2 real-segment Integration test extends the existing TestHost with a `segment` mode (OQ4). The Open Questions section is removed; the four Decision Record entries are now user decisions.
- 2026-11-28 (development): implemented on `feat/linux-2-3-ffmpeg-on-linux` from `0b0e368`. Debug/Release `--no-incremental` 0/0; solution non-Integration 385/385 (three runs); Linux 94/94 with 0 skipped (three runs); Integration-only 11/11; Core 302; Linux non-Integration 83; G1–G25 all killed with no survivor (ETXTBSY harness direct 65/300 vs cp 0/300); leftover checks clean. Task 2's red-step sentence now records the actual `CS0246`/`CS0103` errors instead of `CS0246`/`CS0234`. Status `review`: Windows smoke (AC6) is pending with the user.
- 2026-11-28: Pre-handover review and doc-claims check run by the orchestrator (fresh subagents, probes in their own copies): no code defect — three wording corrections applied (the parser is space-delimited over column-0 headings, in the OQ3 Decision Record and architecture §5.5; AC1 names an existing rooted runtime directory with the test's temp directory instead of a literal `/run/user/1000` path; "caller-supplied" rooted `FileName` in both texts), Trap 5 records the socket-path file-clobber edge, and every other finding is accepted with its reason or pending on the Windows smoke. Status stays `review` (AC6 pending).
- 2026-12-04: AC6 (Windows smoke W1–W9) waived by the user — Windows work is deferred to the first Windows build of the combined Linux work; the DoD walk and AC6 record the waiver. Status follows the PR merge to `done`.
- 2026-12-04: Status done: PR #8 merged into `main` (`8b2626d`); tests re-verified green the same day before the commit (Debug 0/0; solution non-Integration 385/385; Linux project 94/94 with 0 skipped).
- 2026-12-28 — Closed the deferred AC6 check with the user's W1–W9 report for the Windows EXE from story 4-2.
