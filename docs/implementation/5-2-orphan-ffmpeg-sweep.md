# Story 5.2: Orphan ffmpeg sweep

Status: done

## Story

As a Linux user restarting MyScreenRecorder after a crash,
I want it to stop a previous recording that is still capturing my screen,
so that I can start again without disrupting another program or losing recoverable segments.

<!-- Track: Linux process lifecycle — Covers: Epic 5 item 5-2, NFR2, NFR4 — Preserves: FR1, FR3, FR5, FR9, D1, D6, D7, D9, D10 — Needs: 2-2, 2-3, 3-1, 3-4 — Linux smoke: L8 — Windows smoke: no Windows or Core change -->

## Decision Record

- 2026-12-29 — [PR #16](https://github.com/TimmyGray/MyScreenRecorder/pull/16) merged at `b7a1bf1`. Its tree matches the tested `91adc6c`. Start from this Linux implementation and leave the Windows adoption intact.
- 2026-12-29 — Epic 5 names a startup sweep by command line. The segment writer supplies an absolute destination. The launcher shell repeats that argument. A working directory, a PID, a process name or a substring cannot establish ownership. Keep acquisition of the single-instance lock unchanged.
- 2026-12-29 — Reuse the segment stop request `q\n` (lowercase q followed by LF, bytes `71 0A` in hex). The launcher may already have delivered TERM. Architecture §5.1 records damaged trailers from repeated signals. A successful write still requires an independent exit check.
- 2026-12-29 — The user approved automatic stop only for a verified recording process with the new ownership marker. Leave older unmarked builds and unrelated processes alone. A matching `.parts` path alone must never trigger a stop or a legacy warning.
- 2026-12-29 — The user chose to keep the window open with an error and disable REC and preview until restart if a previous recording cannot be confirmed stopped. Preserve all recording files. This prevents a second capture while the first may still be running.

## Acceptance Criteria

1. **Run once under the instance lock.** **Given** a successful X11 startup with a resolved ffmpeg, **when** the application prepares its first window, **then** complete one bounded recovery pass before the first capability query, preview or recording. Do not run it on a timer, restore, REC or RESUME. Preserve the existing no-display, occupied-lock, lock-error and unreachable-display exits and the Wayland warning. None of those paths may control a previous capture. Keep existing missing-ffmpeg behavior when no executable resolves.

2. **Prove ownership.** **Given** a process with a valid recording marker, **when** its original recorder has exited, **then** confirm the effective user, PID and network namespaces, executable identity and exact segment destination under the current output root. Require a stable anonymous stdin pipe as a separate condition for writing. **Given** a live or ambiguous owner, an unmarked process, another output root, another binary, a shell, a lookalike path, a path used only as input, a preview, capability query or concatenation, **then** send nothing. A second app launch while recording must still fail before inspection.

3. **Request a graceful stop.** **Given** one or more eligible video-only or audio segments, **when** a process remains live after the initial grace period and all write checks still pass within the deadline, **then** attempt exactly one `q\n` write to its verified pipe in this pass. If it exits naturally first, send nothing. Confirm exit against that same process. Never send signals or kill a tree. On every outcome the sweep must leave segments, logs, lists and final recordings in place without editing, renaming, deleting or assembling them. The original ffmpeg may finish writing its own segment.

4. **Survive interruption.** **Given** a process that disappears, changes identity, replaces its stdin, fails a read or remains alive after the write, **when** the sweep advances, **then** never act on a successor or count a write as exit. Handle each candidate independently within one deadline. **Given** a pass in progress, **when** another launch competes for ownership, **then** the lock rejects it. After owner death a new launch verifies each candidate from scratch. Already completed items need no action. Never replay a stored PID or stale command.

5. **Expose the result.** **Given** a complete scan with no unresolved capture or pending launch, **when** startup proceeds, **then** apply all ordinary startup checks without a new message or artificial delay.
   - **Given** a confirmed capture or a verified pending launch, **when** the deadline expires without resolution, **then** show a persistent red `ERROR: Previous recording may still be active. Restart MyScreenRecorder.` Keep the window closable. Block REC through both the button and the command path. Suppress preview, REGION and monitor indicators for the rest of this launch. A failed pipe check or write cannot downgrade this result. Only a fresh launch may recheck and clear the block.
   - **Given** an incomplete scan, **when** no confirmed capture or verified pending launch remains unresolved, **then** show a separate yellow `WARNING: Could not check for a previous recording.` Preserve existing eligibility and primary diagnostics. A fully inspected unmarked process, an unrelated process or an observed exit alone produces no warning.

## Tasks / Subtasks

- [x] Task 1 — Prove the recovery boundary in `tests/MyScreenRecorder.Platform.Linux.Tests/LauncherHostProcessTests.cs` and `tests/MyScreenRecorder.Platform.Linux.TestHost/Program.cs` (AC: 1, 2, 3, 4)
  - [x] Reproduce a live leftover using a disposable host, a private output root and a bounded synthetic input. Confirm that the old writer is gone, the exact child is still alive and the original pipe accepts a quit request. Exercise video-only, active PCM and stalled PCM before relying on the mechanism. Record identity, exit and decoding separately.
  - [x] Keep the existing wrapped, fallback and segment modes intact. Verify the real shim’s normal single-TERM path and immediate restart. Never intentionally cause a recording to outlive the host on an ordinary user's desktop.
- [x] Task 2 — Define segment evidence in `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs` and `OrphanFfmpegSweep.cs` beside it (AC: 2, 4)
  - [x] Add failing cases to `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxChildProcessLauncherTests.cs` for marking only opted-in launches, inherited values, unchanged argv and the behavior of the ordinary launcher. Extend `LauncherSegmentWriterTests.cs` for the real segment argument shape if existing assertions do not cover it.
  - [x] In `tests/MyScreenRecorder.Platform.Linux.Tests/OrphanFfmpegSweepTests.cs` cover path, owner, namespace, executable, environment, malformed input and mixed candidates. Build a single eligibility rule in Platform.Linux. Keep the launcher’s single spawn thread and shell wrapper.
- [x] Task 3 — Implement bounded recovery in `src/MyScreenRecorder.Platform.Linux/OrphanFfmpegSweep.cs` and `LinuxProcessProbe.cs` (AC: 2, 3, 4, 5)
  - [x] Test pinning, pipe revalidation, exit, identity changes, partial observations, concurrent exit and shared deadline with deterministic fixtures in `OrphanFfmpegSweepTests.cs`. Put native operations and handle ownership in the probe. Keep the candidate rules testable without inspecting live user processes. Confirm native API availability and deprecation status for the supported Linux x64 and glibc baseline before coding.
  - [x] Use the real path in `LauncherHostProcessTests.cs` on the Task 1 fixtures. Observe actual exit, a playable segment where data had been recorded and continued operation of an unrelated fixture process. Compare names and contents of completed segments, logs, lists and final files across success, incomplete inspection, timeout, window close and restart. Verify the active segment stays in place and allow its writer to finish it.
- [x] Task 4 — Wire the startup result into `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` and `LinuxStartupGate.cs` (AC: 1, 4, 5)
  - [x] Extend `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxStartupGateTests.cs` for outcome precedence and control eligibility. Verify one pass under ownership, including the first ffmpeg launch, in `LinuxAppProcessInstanceTests.cs` beside it. Reuse the existing startup, preview and overlay regression cases.
  - [x] Add a normally hidden warning line to `src/MyScreenRecorder.Linux/MainWindow.axaml` for incomplete inspection. Use the existing primary error status for the blocking outcome. Test re-render, minimization, restore and direct REC invocation, including simultaneous setpriv or capability problems. After a blocked startup let the survivor exit. Verify the block persists until restart, then verify ordinary eligibility after a clean pass.
  - [x] Confirm the normal startup path remains silent and the no-display, occupied, Wayland and unreachable-display diagnostics are unchanged. Keep the instance guard independent of process inspection. Ensure `LinuxAppProcessTests.cs` isolates the recording root for any test that could reach recovery.
- [x] Task 5 — Verify and document the Linux contract (AC: 1, 2, 3, 4, 5)
  - [x] Update `docs/planning/linux-build-architecture.md` §5.1 and the backlog note, `CLAUDE.md` process hygiene, and `README.md` Linux requirements with actual eligibility, limits, failure behavior and restart instructions. Keep the other backlog items intact.
  - [x] Run the checks below. Record the revision, commands, results, skips and smoke evidence in this story. Update `docs/implementation/sprint-status.yaml` according to the actual outcome.

## Dev Notes

### Read first (in this order)

1. Read the Epic 5 item and NFR2 in `docs/planning/epics-linux-build.md`, then architecture §5.1. The dedicated launcher remains responsible for immediate cleanup. A later startup can only help if a child survived.
2. Read story 2-2’s probe log and the specific 5-2 handoff, then story 3-4’s instance table. The guard owns a socket, never process discovery. Winning the socket does not prove that the last trailer is complete.
3. Trace the recording arguments and Linux startup below. Keep .NET 10, Avalonia 12.1.4 and xUnit v3 4.0.2 on Microsoft Testing Platform. Use explicit imports and nullable annotations. Follow D7 on native wrappers.

### Contract Guardrail

| Boundary at `b7a1bf1` | Required behavior for 5-2 |
|---|---|
| `Program.Run` → `StartAvalonia` → `App.OnFrameworkInitializationCompleted` | Keep `LinuxInstanceLock` held through startup and teardown. Put recovery in the X11 window composition path after display initialization. Keep the parameterless constructor free of recovery. |
| `MainWindow(SessionCheckResult)` | Reuse the resolved ffmpeg and the output folder the window already displays. The `AppPaths.OutputFolder` getter can create the top-level output directory. Never create a session or `.parts` during recovery. Run before `LinuxFfmpeg.CheckCapabilities`. |
| `RecordingSession.StartAsync` → `SegmentWriter.BuildStartInfo` | The final argument is the absolute segment destination. Compare one complete argument, with case-sensitive Linux semantics and no shell splitting. Require the exact current root, one timestamp component and one segment filename. |
| `RecordingSession.FinalizeAsync` | Concat reads relative `list.txt` from its working directory and writes a final `REC_*` path. Never match working directory alone or interrupt assembly. |
| `LinuxChildProcessLauncher.Start` → `Wrap` | Mark the segment before rewriting its arguments. The exposed wrapped PID is the shell. Validate the real ffmpeg separately. Keep the existing parent-death mechanism and normal STOP fallback unchanged. |
| `FfmpegPreview`, capability checks, `pactl`, `xdg-open` | Outside the recording-segment class. Do not send input or change their normal shutdown behavior. |

### ⚠️ Trap 1 — A plausible command line is insufficient

- Opt the Linux app’s existing launcher into the child-local marker `MSR_SEGMENT_OWNER=v1:<owner-pid>`. Use the recorder process ID in canonical positive decimal form. Set it before wrapping only for a recorder segment with redirected input and the expected output argument. Overwrite inherited values for segments and clear the reserved key for other opted-in launches. Keep the process-wide environment unchanged. The marker identifies cooperative builds. A malicious program running under the same account could imitate it.
- Match the actual segment shape from `RecordingSession` and `SegmentWriter`. The usual form is `<output>/.parts/yyyy-MM-dd_HH-mm-ss/seg_NNN.mkv`. The index uses `D3`, a minimum width. Include the transition from 999 to 1000. Require a producer-compatible timestamp and index. Reject extra path components, traversal, suffix tricks, incomplete or duplicate fields, overflow and undecodable identity bytes. Preserve legal spaces and non-ASCII folder names.
- Check effective UID and network and PID namespaces against the current recorder. Require a compatible procfs view. Require a positive canonical PID in the same PID namespace and a definite missing owner. A live or reused owner PID, permission failure or ambiguous absence cannot authorize a write. Use executable file identity against the resolved ffmpeg, including symlinks to the same object. Skip a replaced executable. Do not trust a basename, argv[0], PPID 1, process age or an empty directory.
- Enumerate numeric entries only. Filter likely candidates before inspecting a marker. Read each candidate’s argv and initial environment as complete NUL-separated records. Use the launch environment’s argument-size limit as a bound and reject truncation. Limit marker parsing to the reserved key. Never log command lines, environment contents or user paths. Keep unrelated inaccessible processes out of user-facing diagnostics. Distinguish an unavailable scan or a partially inspected plausible capture from an ordinary nonmatch.

### ⚠️ Trap 2 — A PID can change between checks

- Anchor inspection to one open `/proc/<pid>` directory and use relative operations. Hold the candidate identity through completion. Pin fd 0 with `O_PATH` before opening a writer. Verify an anonymous pipe, reopen that pinned object via `/proc/self/fd` with nonblocking and close-on-exec flags, compare device and inode, then recheck the process, owner and current fd 0 before writing. Never create or truncate. Close every handle on every exit. Avoid following a changed target to a regular file, terminal, named FIFO or socket.
- The [kernel procfs documentation](https://docs.kernel.org/filesystems/proc.html) explains why an open process directory does not switch to a replacement PID. It does not freeze the process image. Treat executable, marker, pipe or owner changes as loss of evidence. A failed open, short write, broken pipe or would-block result must never cause a signal or a write to another descriptor. Test the broken-pipe path without terminating the application.
- Use only the redirected stdin protocol. No `kill`, `pkill`, `Process.Kill`, extra TERM, process-group operation, retry loop or background service. An app restart starts a new bounded observation. Do not claim exactly-once delivery across interrupted launches.

### ⚠️ Trap 3 — A late child and a finishing child look different

- Classify a pending launch only when the marker, missing owner, effective user, namespaces and destination match and the observed `setpriv` or shell arguments match the launcher's wrapper for the resolved ffmpeg. Never write to the wrapper. Reinspect within the same budget and independently qualify the resulting ffmpeg. Never reuse the shell PID as the command target. One pass cannot guarantee finding a process that first appears after its deadline.
- Start one monotonic clock at pass entry. Reserve the first second for enumeration and natural exit, using L8's one-second crash check as the reference. Finish early on a complete scan with no candidates. For survivors use the remainder of a shared two-second budget for requests and exit checks. Check the deadline between bounded operations. Never start a write after the deadline. The extra second allows time for a graceful quit based on the probes below. It avoids applying the normal STOP path’s 15-second wait to each candidate. Measure on the target machine before changing the budget.
- Confirm exit or zombie state against the pinned process. Once a capture is confirmed, loss of access, a changed identity or a missing pipe leaves it unresolved unless its exit is established. An unresolved item blocks capture even when another item stopped or part of the scan failed. Only an incomplete scan without unresolved items gets the warning alone.
- The pass never removes a directory or assembles files. A later recording uses a second-resolution timestamp and `-y` today. This story makes no general file-collision guarantee for later recordings.

### File Structure Requirements

| Location | Action and scope |
|---|---|
| `src/MyScreenRecorder.Platform.Linux/` | Add `OrphanFfmpegSweep.cs` for ownership checks, pass and outcome. Add `LinuxProcessProbe.cs` for procfs reads, pipe access and lifetime. Update `LinuxChildProcessLauncher.cs` for the process-local marker. |
| `src/MyScreenRecorder.Linux/` | Update `MainWindow.axaml.cs`, `MainWindow.axaml` and `LinuxStartupGate.cs` for X11 ordering and result presentation. Keep native process access out of Avalonia. |
| `tests/MyScreenRecorder.Platform.Linux.Tests/` | Add `OrphanFfmpegSweepTests.cs`. Extend existing launcher, host, startup and instance cases named in Tasks 1–4. Check `LinuxAppProcessTests.cs` for profile isolation at the common start helper. |
| `tests/MyScreenRecorder.Platform.Linux.TestHost/Program.cs` | Reuse existing modes. Add a fixture mode only for a transition they cannot represent. |
| `README.md`, `CLAUDE.md`, `docs/planning/linux-build-architecture.md` | Describe the shipped behavior during development. Record acceptance in `docs/implementation/5-2-orphan-ffmpeg-sweep.md` and progress in `docs/implementation/sprint-status.yaml`. |

### Testing Requirements

#### Local checks

Run from the repository root before and after the change. Use the .NET 10 SDK. For integration use X11, the existing setpriv wrapper, PulseAudio or PipeWire, the pinned Linux ffmpeg and ffprobe, and the window-test tools in `CLAUDE.md`. Start with the recorder address free. A private HOME alone does not isolate the instance lock.

```sh
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
```

| Test level | Observable cases |
|---|---|
| Launcher and classifier | Real segment with and without audio, resumed segment, paths containing spaces, non-ASCII and a similarly named sibling. Cover indices 0, 999 and 1000. Exclude an input-only match, another output root, shell, concat, preview, probes and unmarked copies. Reject a missing terminator, duplicate marker, partial read, bad number or wrong executable. |
| Deterministic lifecycle tests | Start a competing change before and after opening the process, reading identity, pinning and reopening the pipe, writing and waiting. Change the owner, executable, PID or pipe. Assert the exact recipient and bytes, including zero writes to every successor. Exercise a closed reader, backpressure, stale and mixed items, interrupted restart and total budget exhaustion with a controlled clock. |
| Startup outcome precedence | A stopped recording plus an unmarked process yields normal startup after a complete scan. A stopped recording plus an incomplete scan yields a warning. A confirmed survivor plus either case yields the blocking error. Losing access to a confirmed capture before proving exit also blocks startup of REC and preview. |
| Isolated host integration | Run a bounded real ffmpeg on generated content, then lose the parent. Verify the child remains alive before recovery. Check exit of that exact child, successful `ffprobe` and full decode of a started segment, untouched sibling files and a live unrelated control. Exercise normal shim TERM during immediate restart and an audio producer that holds the connection open without sending samples. |
| App integration | Verify the actual app invokes the pass before launching ffmpeg. Test second-launch rejection with a live recording and a close in progress. Preserve no-display, occupied, unreachable, Wayland, missing ffmpeg and missing setpriv outcomes. Repeat after successful cleanup and after an incomplete pass. Include the normal X11 start and close path. |

- Keep real-time cases in `IntegrationCollection` with `[Trait("Category", "Integration")]`. Build all fixtures after platform skips under a fresh private HOME and XDG tree. Isolate the recording root for **every** test launch that reaches the sweep. Restore permissions and delete only owned fixture paths before restoring the environment.
- Use only fixture-created processes. Retain the handles and verify the host-reported child, executable, private destination and pipe before any intervention. Use finite inputs and time limits. Never find a cleanup target by name, title or a system-wide kill command. A fallback fixture simulates a residual. It does not show that ordinary fallback recording is enabled.
- For each new negative guard, remove only that guard in an isolated copy and show the intended assertion fails. Keep negative controls away from the real process table. Restore the original and rerun. Record the full integration prerequisites and any skipped scenario.
- Recheck [L8](../planning/epics-linux-build.md#5-linux-smoke-checklist-run-on-the-dev-machine) with the exact app process and its own children in an isolated X11 recording. Confirm the segment plays and the child exits within the existing limit **before** relying on another startup. Separately test restart with real X11 video, with audio and without, including interruption before the audio connection. Smoke tests must never signal a user's pre-existing recorder.

#### Planning probes · 2026-12-29

On this Linux host the pinned `tools/linux/ffmpeg` accepted `q\n` through a reopened anonymous pipe after its original writer disappeared. With the .NET test host’s fallback child and generated video it exited with code 0 in 40 ms after the request and the MKV decoded. With synthetic video and active PCM followed by EOF, exit took 564 ms and H.264/AAC decoded. With an open silent socket providing no samples the process was still alive 1.05 seconds after accepting the bytes. These observations motivate checking exit independently. They do not establish an upper bound or replace the app and X11 tests.

### Previous Story Intelligence

- Story 2-2 documents the launch race before `setpriv` installs the parent-death signal. Its tests and host already exercise the launcher with a real ffmpeg. Reuse them without replacing the single-threaded shell.
- Story 3-4 introduced the single-instance lock in `4284e6c`. Keep the occupied path and the lock lifetime intact. Story 4-1 changed preview refresh in `4dec72d`. Recovery must not share the preview retry timer.
- Story 5-1 established WPF behavior on the current base. Its corrected deferred-close cases show why tests must introduce a competing event while an operation is pending. This change belongs to Linux.

### Out of scope

No new recording format, shared platform interface, Core or Windows change. No recovery of historical profiles, background watcher, persistent process registry, file repair, deletion, automatic concat or changes to the lock. Keep `KillOnParentExit` and `setsid` in 5-7 and 5-9 respectively. A startup check cannot prevent every orphan between launches.

### References

- [Source: `docs/planning/epics-linux-build.md` - §§1–3, L8 and Epic 5 item 5-2]
- [Source: `docs/planning/linux-build-architecture.md` - D1, D6, D7, D9, D10, §§5.1 and 6]
- [Source: `docs/implementation/2-2-linux-process-launcher.md` - Probe log and 5-2 handoff]
- [Source: `docs/implementation/3-4-x11-overlays.md` - AC7 and instance ownership table]
- [Source: `docs/implementation/5-1-windows-adopts-recorder-controller.md` - Review Findings and Change Log]
- [Source: `src/MyScreenRecorder.Core/Recording/RecordingSession.cs` - StartAsync and FinalizeAsync]
- [Source: `src/MyScreenRecorder.Core/Recording/SegmentWriter.cs` - BuildStartInfo and StopCoreAsync]
- [Source: `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs` - Start, Wrap and SpawnLoop]
- [Source: `src/MyScreenRecorder.Linux/Program.cs` and `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` - startup ordering]
- [Source: [Linux procfs](https://docs.kernel.org/filesystems/proc.html), [process descriptors](https://man7.org/linux/man-pages/man5/proc_pid_fd.5.html), [pipes](https://man7.org/linux/man-pages/man7/pipe.7.html) and [FFmpeg stdin interaction](https://ffmpeg.org/ffmpeg.html#Advanced-options) - identity and quit protocol]

## Dev Agent Record

Baseline `b7a1bf1da2ea25c285686655ad235b26b3282391` on `timmy/linux-5-2-orphan-ffmpeg-sweep`. The user approved both decisions above before implementation.

### Agent Model Used

Codex (GPT-6) with GPT-6.1-terra (high) for implementation and acceptance checks, GPT-6.1-sol (high and ultra) for independent review.

### Debug Log References

Linux Mint x64, .NET SDK 10.0.403. Baseline logs are from the start of the task. Final logs cover the working tree on the same base. The SHA-256 of the source and test manifest `review2.sha256` is `d5fe95958d203e5ffe6624aa67630fbc612949a4504951c8138e3c9131e37e6b`. The following excerpts use the commands in the verification section above.

```text
dotnet build MyScreenRecorder.sln -c Debug
baseline-build.log
Build succeeded.
    0 Warning(s)
    0 Error(s)
final-build.log
Build succeeded.
    0 Warning(s)
    0 Error(s)

dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
baseline-unit.log
  total: 520
  failed: 0
  succeeded: 520
  skipped: 0
final-unit.log
  total: 583
  failed: 0
  succeeded: 583
  skipped: 0

dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
baseline-integration.log
  total: 251
  failed: 0
  succeeded: 251
  skipped: 0
final-integration.log and retest-integration.log (desktop audio)
  total: 321
  failed: 1
  succeeded: 320
  skipped: 0
virtual-full.log (same X11 desktop, PULSE_SERVER set to a private PipeWire server)
Test run summary: Passed!
  total: 321
  failed: 0
  succeeded: 321
  skipped: 0
```

The desktop USB microphone delivered the first buffer in 983 ms and 981 ms against the 100 ms limit in `PulseSimpleCaptureIntegrationTests.cs` (AC3, loopback false). Focused runs timed out waiting for data on both the working tree and clean `b7a1bf1` (`mic-repeat.log`, `mic-base.log`). The full pass used a virtual microphone and sink. Physical cold-start latency remains unresolved. No audio code, device settings or thresholds changed.

#### QA follow-up logs · 2026-12-29

Source and test manifest `candidate.sha256`, SHA-256 `fb6c78dd7489d08f34d80f7be973356d6724ccd057ec34d08ed3651feb985ee0`. The same [local checks](#local-checks) ran on the corrected working tree.

```text
build.log
Build succeeded.
    0 Warning(s)
    0 Error(s)

unit.log
  total: 585
  failed: 0
  succeeded: 585
  skipped: 0

linux.log
  total: 323
  failed: 0
  succeeded: 323
  skipped: 0
```

### Completion Notes List

- **AC1.** `Startup_recovers_a_marked_segment_under_the_lock_before_the_first_ffmpeg_query` first observed `-devices running` and then passed with the previous process gone before either query. The X11 gate and close runs checked the no-display, unreachable, Wayland, missing binary, missing setpriv and competing-launch paths.
- **AC2.** `LinuxChildProcessLauncherTests`, `SegmentOwnershipTests` and `ProcessEvidenceTests` cover marker scope, exact destinations, malformed data and wrapper evidence. The X11 pause/resume run observed distinct marked segments and an unmarked concat. The final MP4 decoded.
- **AC3.** `Recover_real_segment_after_the_fallback_host_dies` checks the original child, its exit and decoding with generated video and audio fixtures. For the residual X11 test the fixture suppressed the inner parent-death signal so that the live child reached the next startup. Both the video-only and AAC segments decoded. The unmarked control stayed alive and existing recording, segment, list and log bytes were preserved in the mixed run.
- **AC4.** `OrphanFfmpegSweepTests` exercises the production inspection loop with a private process tree, real pipes and a controlled clock. A separate instrumented copy replaced a synthetic PID directory before and after each of nine inspection, write and exit steps. No successor received bytes (`boundary.log`). This simulates PID reuse. `ReplacingStdinDuringGraceNeverWritesToReplacement` also swaps a live child's stdin. An interrupted X11 pass was followed by a fresh launch under the same lock.
- **AC5.** `LinuxStartupGateTests` covers the button, command guard and diagnostic precedence. In X11 a stalled audio stream left the window blocked through REC and REGION clicks, disconnection, minimize and restore. A fresh launch cleared the block. Incomplete inspection displayed a warning with working preview. The next complete scan cleared it.
- **Linux smoke L8.** On isolated Xephyr with the ordinary launcher, after SIGKILL of the fixture app the recording, preview and shims exited in 0.442 s (app 1673558, video 1673666) and 0.478 s (app 1673956, AAC recording 1674074). Both MKVs decoded before restart and retained their hashes afterward. Separate runs covered immediate restart and interruption before audio connection. See `smoke-final-{l8,immediate,early,residual,block,warning,close,gates}.log`.

### Review Findings

- [x] [Review][Patch] Reject an input-only filename, match the calendar used by the recording session and check the exact owner and wrapper evidence in `SegmentOwnership.cs` and `ProcessEvidence.cs`.
- [x] [Review][Patch] Preserve incomplete results for an exhausted initial budget, unreadable plausible commands or inaccessible inspection resources. Recheck a pending wrapper's destination and rescan after its exit. Covered by the controlled-clock and mixed-process cases.
- [x] [Review][Patch] Require the read end of the pinned stdin pipe. A write-end fixture reproduced misdelivery before the fix and received no bytes afterward. Verify bounded writes with a full pipe and a closed reader.
- [x] [Review][Patch] Avoid requiring the GLIBC_2.33 `fstat` export on the glibc 2.28 target. Checked x86-64 headers and symbol versions for the syscall route. No separate glibc 2.28 machine was run.
- [x] [Review][Patch] Exercise the real inspection loop instead of a second simulated implementation. Isolate app recording roots and add active and stalled audio, interruption, claim ordering and file-preservation checks.
- [x] [Review][Patch] Align the capability-query order and REGION eligibility in the architecture and maintainer notes with the startup code.

#### Initial Agile QA · 2026-12-29

**CONCERNS at first review.** The app passed the recovery scenarios. The retest below closes both test findings. No high or critical defect was confirmed. QA compared the working tree with `b7a1bf1`, verified the source and test manifest above and reviewed correctness, regressions, architecture, edge cases and test coverage.

- [x] [Review][Patch] **QA-1 · Medium · 5/10.** The original inspector test sometimes observed `Nonmatch` instead of `Capture` just after launching the shell. This could interrupt [the Linux build](../../build.sh#L54). The [fixture](../../tests/MyScreenRecorder.Platform.Linux.Tests/LinuxProcessProbeTests.cs#L61) now waits up to five seconds for its own child to print `READY` before inspecting it. It keeps the original owner and command assertions.
- [x] [Review][Patch] **QA-2 · Medium · 5/10.** The grace-period tests passed even when the final checks after opening the writer were removed. The [new cases](../../tests/MyScreenRecorder.Platform.Linux.Tests/OrphanFfmpegSweepTests.cs#L156) use a [per-run callback](../../src/MyScreenRecorder.Platform.Linux/OrphanFfmpegSweep.cs#L155) after a successful open and before revalidation. The application supplies no callback.

| AC | Independent verification | Result |
|---|---|---|
| 1 | The app test observed the old process gone before the first capability query. An occupied lock rejected a competing launch. Missing or unreachable DISPLAY, Wayland and a missing binary left the controlled fixture running. | Pass |
| 2 | Marker and process evidence tests passed on rerun. Actual REC and RESUME had distinct marked children, concat was unmarked and the live unmarked control survived. | Pass with QA-1 |
| 3 | L8 on isolated X11 took 0.449 s without audio and 0.469 s with AAC in Debug, 0.441 s and 0.404 s respectively in Release. The fixture children exited and both types of segment decoded before relaunch. Separate residual runs recovered real ffmpeg processes. Existing sibling files retained their hashes. | Pass |
| 4 | Interrupted recovery, immediate restart, interruption before the audio connection, replacement stdin, a stalled audio stream and the post-open checks above exercised retry and recipient selection. | Pass with QA-2 |
| 5 | In both builds a blocked window suppressed REC, REGION, preview and indicators through survivor exit and restore. A fresh launch cleared the block. The warning allowed a new REC → STOP and the MP4 decoded with H.264 and AAC. | Pass |

The Debug solution build reported no warnings or errors. The local self-contained Linux publish used the Release options in `build.sh`. The adjacent ffmpeg matched `tools/linux/ffmpeg` byte for byte. The targeted checks passed. The full Linux run first stopped a REGION drag because the pointer did not target the expected owned window at `LinuxAppProcessRegionTests.cs:47`. The REGION cases passed separately. Both the solution non-integration and full Linux suites passed on repeat without skips. Linux integration used private PipeWire on the X11 desktop. The hardware microphone limitation above remains unverified in QA. No separate lint or coverage threshold is configured.

#### Agile QA retest · 2026-12-29

**PASS.** QA-1 and QA-2 are closed. The review found no further defects in the follow-up.

- **QA-1 (AC2).** The old launch sequence reproduced a transient `Nonmatch`. Repeated runs of the corrected test passed. In private copies, `BAD` failed the readiness assertion and a silent child triggered the five-second timeout. The inspector result is never retried.
- **QA-2 (AC3–AC4).** In synthetic procfs with real anonymous pipes, the owner reappeared or stdin changed immediately after the writer opened. Both cases remained blocked through the shared deadline, with no bytes delivered to the original or replacement pipe. Removing only `StillCapture` failed the owner case. Removing only `Matches` failed the pipe case. Removing both failed both cases. Each failure detected `q\n` on the original pipe. The unchanged-destination control still received exactly one quit request. The restored copy passed.
- **Regression (AC1–AC5).** The Debug build, targeted tests, non-integration solution tests and full Linux suite passed. Linux integration used X11 and private PipeWire. The self-contained Linux Release build passed L8 in 0.42 s without audio and 0.398 s with AAC on isolated X11. Both segments decoded before restart. Separate runs verified recovery of surviving writers, preservation of existing files, a persistent block after the survivor exited, and successful REC → STOP under the warning. Physical microphone latency was outside this retest.

### Definition of Done

| Epic §3 | Result |
|---|---|
| 1. Acceptance | AC1–AC5 verified above. |
| 2. Debug build | Passed with no warnings. |
| 3. Tests | Both suites passed without skips after QA-1. Linux used the private audio setup above. |
| 4. Negative checks | The original controls and the QA retest cover both final checks. See `tester/owner.log`, `tester/pipe.log`, `tester/both.log` and `tester/restored.log`. |
| 5. D7 | Reviewed new comments and native wrapper documentation. |
| 6. Documentation | Updated the Linux architecture, README and CLAUDE. |
| 7. Windows | Not applicable. Windows and Core are unchanged. |
| 8. Linux | L8 passed before any recovery pass. |
| 9. Git | The user authorized commit `e4b2825`, the branch push, PR #17 and the merge after review. |

### File List

- `CLAUDE.md` (UPDATED — launcher and UI behavior)
- `README.md` (UPDATED — Linux recovery messages and actions)
- `docs/implementation/5-1-windows-adopts-recorder-controller.md` (UPDATED — previous PR closure carried in from planning)
- `docs/implementation/5-2-orphan-ffmpeg-sweep.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — 5-1 closure and 5-2 review status)
- `docs/planning/linux-build-architecture.md` (UPDATED — recovery contract and backlog)
- `src/MyScreenRecorder.Linux/LinuxStartupGate.cs` (UPDATED — warning and blocking outcomes)
- `src/MyScreenRecorder.Linux/MainWindow.axaml` (UPDATED — separate warning line)
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` (UPDATED — startup order and control gates)
- `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs` (UPDATED — segment marking and recovery entry point)
- `src/MyScreenRecorder.Platform.Linux/LinuxProcessProbe.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/OrphanFfmpegSweep.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/OrphanProcessInspection.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/ProcessEvidence.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/SegmentOwnership.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.TestHost/Program.cs` (UPDATED — isolated child and pipe fixtures)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LauncherHostProcessTests.cs` (UPDATED — live process and file checks)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessInstanceTests.cs` (UPDATED — startup ordering under the lock)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs` (UPDATED — private recording root)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxChildProcessLauncherTests.cs` (UPDATED — marker scope)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxProcessProbeTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxStartupGateTests.cs` (UPDATED — eligibility and diagnostic precedence)
- `tests/MyScreenRecorder.Platform.Linux.Tests/OrphanFfmpegSweepTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/ProcessEvidenceTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/SegmentOwnershipTests.cs` (CREATED)

## Change Log

- 2026-12-29 — [PR #17](https://github.com/TimmyGray/MyScreenRecorder/pull/17) merged into `main` as `e4cd4e6` after review. Its tree matches the tested `e4b2825`.
- 2026-12-29 — Closed QA-1 and QA-2 after the isolated failure controls and Linux retest. Returned 5-2 to review.
- 2026-12-29 — Reopened QA-1 and QA-2 on the reviewed working tree at `b7a1bf1`. Verify shell readiness and the owner and stdin checks after opening the writer, then repeat Agile QA.
- 2026-12-29 — Agile QA recorded the Debug and Release results and opened QA-1 and QA-2. The story remains in review.
- 2026-12-29 — Implemented bounded Linux startup recovery, addressed review findings and verified X11 crash, restart and interruption behavior. Moved to review with the physical microphone limitation recorded above.
- 2026-12-29 — Started implementation from the approved 5-2 plan.
- 2026-12-29 — Recorded the user's ownership and failure decisions, added file-preservation and restart checks, and marked 5-2 ready for development.
- 2026-12-29 — Expanded the one-line Epic 5 request into ownership, startup, graceful stop, interruption and failure scenarios. Distinguished the existing immediate crash guarantee from later recovery.
