# Story 3.1: Main window: record end to end

Status: done

## Story

As a Linux user of MyScreenRecorder,
I want the Avalonia main window composed over the existing `RecorderController`, recording pipeline, process launcher, ffmpeg checks and PulseAudio services,
so that on X11 I can select a monitor or ALL, hear and see my selected audio inputs, record/pause/resume/stop/cancel into one file, reopen the output folder and keep my settings, with explicit errors instead of an unsafe or silent recording path.

<!-- Track: Linux UI — Covers: FR1–FR4, FR6, FR8; NFR2 and NFR4 for this composition — Decisions: D1, D3, D5, D6, D7, D9, D10; architecture §3.2/§3.3, §4, §5.1–§5.6, §5.10–§5.12 — Windows smoke: NOT required (no WPF/Core/Core-test change; the separate deferred 2-3 Windows smoke is unchanged) — Linux smoke: REQUIRED, user-run L1–L10 on the dev machine; L11+ belong to 3-2/3-3/3-4 -->

## Decision Record

Decisions D1–D11 are not reopened. The entries below fix the story's composition and record planning evidence. The four planning open questions (OQ1–OQ4) were decided by the user on 2026-12-04, all four recommendations accepted; the reference, ACs, tests and guard rows already implement them.

- 2026-12-04: **Base and branch.** Epic 2 is complete and merged at `dbd0c2b` (PR #9). Create `feat/linux-3-1-linux-main-window` with `--no-track` from `origin/main` at `dbd0c2b` or an agreed descendant. Preserve the pre-existing closure edits to `docs/implementation/2-4-pulseaudio-capture.md` and `docs/implementation/sprint-status.yaml`, and the untracked `docs/implementation/epic-2-retro-2026-12-04.md`; do not revert, absorb or commit them without permission.
- 2026-12-04: **No Core or WPF change.** `RecorderController`, `PlatformServices`, `RecordingSession`, `AudioEngine`, `Settings` and every platform seam are read-only contracts. The additional REC policy lives in `src/MyScreenRecorder.Linux/LinuxStartupGate.cs`, and the view checks it both when rendering REC and in the REC click handler. A Core change would alter a shared Windows contract and requires an explicit user decision plus the user's Windows smoke; stop and ask if one appears necessary. Rejected: add capability/session/setpriv parameters or another `CanStart` member to Core (unnecessary boundary crossing); enable REC from XAML without the click guard (a stale/programmatic click could bypass the policy).
- 2026-12-04: **Composition order and ownership.** `Program.Main` still evaluates `SessionCheck` before any Avalonia reference. `App` registers crash handling, then creates one `MainWindow(Session)`. That window creates exactly one `LinuxChildProcessLauncher`, one `PactlDeviceCatalog`, one `PulseSimpleCaptureFactory(catalog)`, one `UnixSocketPipeFactory`, one `X11Grab(DISPLAY read once)`, one `FfmpegLocator(LinuxFfmpeg.LocatorOptions)`, one `AudioEngine`, one `RecordingSession` and one `RecorderController`. `firstRun = !File.Exists(AppPaths.SettingsFile)` is computed before `Settings.Load()`. The same locator is shared by controller and session. The controller owns command busy flags; the view owns only the two timers and the close re-entry flag. On close the view stops timers, then disposes controller, session and audio in that order. The launcher is deliberately not disposed: its spawn thread must live until process exit.
- 2026-12-04: **Capability check and error meaning.** After controller construction, call `_ffmpeg.Resolve()` once in the view; only a non-null path leads to one `LinuxFfmpeg.CheckCapabilities(path, launcher)` call. A null path leaves the controller's existing `ERROR: ffmpeg not found` status and does not call the helper. A returned string is the exact main status. A thrown query/start error becomes `ERROR: <exception.Message>` and disables REC; it is not reworded as a confirmed lack of support. The helper's early return is preserved: a devices listing without `x11grab` causes no protocols query.
- 2026-12-04: **Screens are physical pixels, sorted once.** `AvaloniaScreenCatalog` reads `TopLevel.Screens.All`, orders by `Bounds.X` then `Bounds.Y`, renumbers from 1, copies each `PixelRect` verbatim to `System.Drawing.Rectangle`, and carries `IsPrimary`. `Scaling` is ignored. The live probe returned scale 1 on every monitor and the exact xrandr geometry: MON 1 `(0,116,1920×1080)`, MON 2 `(1920,0,2560×1440)` primary, MON 3 `(4480,143,1920×1080)`, union `ALL 6400x1440`. Avalonia's source order was HDMI-0, HDMI-1, DP-1; the catalog's required order is DP-1, HDMI-0, HDMI-1. The controller takes this one snapshot; hot-plug refresh is out of scope.
- 2026-12-04: **Idle meters need no new capture path.** This closes the proposed meter OQ. `RecorderController` calls `AudioEngine.SetMic/SetSpeaker` during construction; `AudioEngine.Open` creates and starts each `AudioSource` immediately, before any segment. The 50 ms timer calls `TickMeters()`, which reads those continuous sources' peaks; the recording pump merely arms the same sources later. The live app had exactly two `MyScreenRecorder` source-outputs, on the default source and the default sink monitor, while idle. Rejected: a 3-1-owned preview capture or starting captures only on REC (duplicates the engine and violates D5/FR6). Selecting NONE disposes that source; never stop a capture from a `DataAvailable` handler.
- 2026-12-04: **Device failure surface.** Mic/speaker lists and defaults come only from the one catalog. `PactlDeviceCatalog.LastError` is shown verbatim in the red audio status and wins over a capture error. Otherwise `AudioEngine.LastError` is shown as `ERROR: <message>`, so the factory's per-`Open` `Unknown PulseAudio device id: <id>` is reported rather than silently falling back. A device removed after `Open` but before `Start` retains 2-4's accepted default-device residual; list refresh is not a hot-plug feature. A catalog/audio error does not itself disable video-only REC because NONE is a valid audio selection.
- 2026-12-04 (**decided by the user**, OQ1): **The REC rule.** REC is enabled only when all are true: controller `Controls.RecEnabled` (idle, not busy, ffmpeg resolved), session X11, capability error null, and `UsesParentDeathSignal == true`. Wayland displays its exact red message and hides the green title; missing setpriv displays the separate persistent yellow `SetprivMissingWarning` while the controller status remains available.
- 2026-12-04: **No preview, REGION button, overlay manager or test-only app switch.** Those are 3-2, 3-3 and 3-4. The full X11 window measures 640×340 on the dev machine; Wayland measures 640×336 because the green title is hidden. The parameterless `MainWindow` constructor exists only for XAML tooling; production uses `MainWindow(Session)`. No environment variable, command-line crash switch or other shipped test hook is added. Planning-only crash hooks were removed before the final builds.
- 2026-12-04: **Tests cross only the documented test → app edge.** The existing Linux test project changes its build-order-only app reference to a compile reference and gains `InternalsVisibleTo` from the app. This permits pure tests of the catalog/gate/opener/crash-text helpers without a fifth Linux project or a new test package. Existing Integration tests still start the real apphost as a black box. All Integration classes remain in the reflection-checked nonparallel `IntegrationCollection`.
- 2026-12-04: **Acceptance numbering.** AC1–AC5 sharpen the epic behavior and L1–L10 into observable contracts; AC6 is the user-run Linux smoke and its evidence gate; AC7 is the projects/files/build/counts/boundaries criterion. The 21 new non-Integration tests are S4/G8/A3/O3/C3. The two new Integration cases are P1 (unreachable DISPLAY) and P2 (ready window, one spawn thread, two idle captures, no startup settings write, clean close). Existing app-process cases remain, so `LinuxAppProcessTests` has 9 cases and Integration overall has 15.
- 2026-12-04: **Planning verification location.** All changes and probes happened under `/tmp/opencode/3-1-planning`; the repository was not edited. The reference is in `/tmp/opencode/3-1-planning/repo`, evidence in `probes/`, and independent mutation copy in `guards/repo`. Final current-source verification: Debug and Release `--no-incremental` builds each 0 warnings/0 errors; solution non-Integration 452/0/0; Linux non-Integration 150/0/0; full Linux 165/0/0 including 15 Integration; Integration-only 15/0/0; Core 302/0/0; all 18 automated guards killed; unmutated guard copy 165/0/0 after a forced rebuild. No test skipped on the dev machine. Planning error-log entries 732–749 record the XAML/resource/probe/test mistakes and their fixes; none remains in the reference.

## Acceptance Criteria

1. **Window, monitor targets and persisted selection (L1, L10)**
   **Given** an X11 `DISPLAY`, the pinned beside-the-app ffmpeg, the live PulseAudio catalog and either no settings file or a valid settings file, **when** the app opens, **then** one controller is wired to one of every platform service and `AvaloniaScreenCatalog`. Sources are exactly `MON 1 1920x1080`, `MON 2 2560x1440`, `MON 3 1920x1080`, `ALL 6400x1440` on the dev machine; monitor 2 is primary; first-run quality is 720P/AAC 256K and defaults select the BEHRINGER source/monitor. `ALL` bounds are `(0,0,6400×1440)`. The window is 640×340 px here, black with the pixel font, and its title is `MY SCREEN RECORDER`. Startup performs no settings save. Cycling source/video quality/audio quality/mic/speaker maps through the controller and saves exactly `TargetKind`, `MonitorNumber`, `MicId`, `SpeakerId`, `VideoQuality`, `AudioQuality`; restart restores them without rewriting the file. The verified example is MON 2, P1080, mic null/NONE, speaker `Recording.monitor`, WAV. Empty screens reach the controller's `InvalidOperationException("No monitors found.")`, which the view shows as an error with controls disabled (S1–S4, P2, L1/L10).

2. **Audio lists, continuous meters and status policy (L2)**
   **Given** the live catalog, **then** mic and speaker labels are NONE plus the catalog entries, initial ids use first-run defaults or saved ids, and unknown saved ids select NONE without opening a fallback. The selected captures run continuously while idle and while recording; the 50 ms meter tick applies the controller's `max(peak, previous × 0.85)` smoothing and the 16-step meter rendering. The app has one `msr-process-spa` comm thread (the 15-byte truncation of `msr-process-spawn`) and two default `MyScreenRecorder` PulseAudio source-outputs on first run. A missing/failed pactl shows exactly `ERROR: pactl not found (install pulseaudio-utils)` in the audio status. A per-open failure such as `Unknown PulseAudio device id: mic` is shown as `ERROR: Unknown PulseAudio device id: mic`; the catalog's sticky error takes precedence. These audio errors do not disable video-only REC (A1–A3, P2, L2).

3. **Record, pause, resume, stop and quality/output rules (L3, L4, L6)**
   **Given** REC is enabled by AC5's complete gate, **when** the user presses REC/PAUSE/RESUME/STOP, **then** the view awaits the corresponding controller command, all selectors and buttons follow `ControlState`, PAUSE text is `|| PAUSE` or `> RESUME`, and status follows `READY`, `* REC  hh:mm:ss  N.N MB  <quality>`, `|| PAUSED  …`, `SAVING...`, `SAVED: <file>`. Monitor/ALL bounds and quality enums flow unchanged through `X11Grab`; ALL records the 6400×1440 union without DPI rescaling. AAC output is `REC_yyyy-MM-dd_HH-mm-ss.mp4`; WAV-with-audio output is `.mkv`; successful finalize removes `.parts/<stamp>`. The planning two-segment run decoded cleanly with video 11.066 s/audio 10.674833 s (audio ≥ video − 0.8 s), no parts directory and no leftover ffmpeg. Both claps and audible mic/speaker content remain the user's L3 observation; ALL and WAV remain L4/L6 observations.

4. **Cancel, normal close and crash process hygiene (L5, L7, L8)**
   **Given** an active/paused recording, **then** CANCEL opens the owned dialog titled `CANCEL RECORDING` with `Discard this recording? It will not be saved.`, YES and NO; NO is focused, `IsDefault` and `IsCancel`. Enter therefore keeps recording. YES leads to `CANCELING...` and stops the current segment. On the successful L5 deletion path it deletes the timestamped parts directory, creates no final file and ends at `CANCELED: recording discarded`; if Core's five delete retries fail, its `Could not delete <parts>` LastError and retained parts take precedence. Closing the main window while active runs `PrepareCloseAsync` and waits for the existing stop/finalize flow before exit; on the successful L7 path it saves and leaves no ffmpeg. A finalize failure keeps the existing LastError/parts behavior and does not hold the window open. Closing while Finalizing is vetoed. On the dev machine `kill -9 <apphost-pid>` leaves no ffmpeg within 1 s and the in-progress `seg_NNN.mkv` is playable (planning segment: video 3.934 s/audio 3.605 s, clean decode). No second launcher or process-wide kill is introduced (P2, L5/L7/L8).

5. **Startup gates, OPEN and crash reporting (D1, FR8, NFR2)**
   **Given** the OQ1–OQ4 decisions (2026-12-04), **then** REC requires controller `RecEnabled && X11 && capabilityError == null && UsesParentDeathSignal`; the same predicate is used by the button renderer and click handler. Wayland shows exactly `ERROR: Wayland session is not supported. Log in with an Xorg (X11) session.` with REC disabled and the green title hidden. Missing ffmpeg retains `ERROR: ffmpeg not found`. Unsupported ffmpeg shows exactly `ERROR: ffmpeg at <path> lacks x11grab/unix support`; a failed query shows `ERROR: <query exception>` instead. Missing setpriv shows exactly `WARNING: setpriv not found; ffmpeg may outlive a crash` separately and disables REC. Unset/empty DISPLAY preserves 2-1; unreachable DISPLAY uses the decided stderr/exit 1 (OQ3). OPEN passes `AppPaths.OutputFolder` as one argument directly to `xdg-open`, reports start exceptions and never selects the last file. Dispatcher crashes show the full error and are marked handled; background fatal crashes show the modal full error until acknowledgement (bounded at two minutes, after which the runtime exits even without acknowledgement), after which the runtime exits (G1–G8, O1–O3, C1–C3, P1 and the negative live probes).

6. **User-run Linux smoke L1–L10 is recorded and passes**
   **Given** the implementation-verified branch and the user's OQ answers, **when** the user runs every step in Task 7's smoke table on the dev machine, **then** L1–L10 each pass and have a completed evidence row (UTC time, command/action, output file or measurement, observation). The run uses the live X11/PulseAudio machine and real UI, not a claim inferred only from unit tests. The story moves to `review` after implementation verification; it moves to `done` only after this manual evidence is recorded and the orchestrator's review cycle completes. Any failure stops closure; do not weaken durations, process checks or the default-No requirement.

7. **Projects, files, build, counts and boundaries**
   **Given** exactly File Structure Requirements, **then** no new project, solution edit, package, Core/WPF/Core-test/Platform.Linux/TestHost change appears. The only project-file changes are the Linux app's OS attribute/test visibility and the existing test project's app compile reference. `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build MyScreenRecorder.sln -c Debug --no-incremental` and `-c Release --no-incremental` each report 0 warnings/0 errors. Solution non-Integration totals **452** (431 + S4 + G8 + A3 + O3 + C3), failed 0/skipped 0; Linux non-Integration totals **150** (129 + 21); full Linux project totals **165** (142 + 21 + 2), failed 0/skipped 0 on the dev machine; Integration-only totals **15**; Core alone stays **302**. `git diff --stat -- src/MyScreenRecorder src/MyScreenRecorder.Core tests/MyScreenRecorder.Core.Tests src/MyScreenRecorder.Platform.Linux tests/MyScreenRecorder.Platform.Linux.TestHost MyScreenRecorder.sln .github build.ps1 README.md` prints nothing.

## Tasks / Subtasks

- [x] Task 1: Branch, answered questions, prerequisites and baseline (AC: all)
  - [x] The OQ1–OQ4 answers are recorded in the Decision Record (decided by the user 2026-12-04, all recommendations accepted); the reference, ACs, tests and guard rows implement them. Any reality that differs: stop and ask rather than choosing silently.
  - [x] `git fetch origin`; confirm Epic 2 is merged at `dbd0c2b` or an agreed descendant; `git switch -c feat/linux-3-1-linux-main-window --no-track origin/main`; `git config branch.feat/linux-3-1-linux-main-window.merge` and any differently named upstream print nothing. If the base differs, stop and ask.
  - [x] `git status --short`: preserve the named 2-4/tracker closure edits and untracked epic-2 retro. Only this story and its tracker line are new planning artifacts. Nothing is committed/pushed/opened without explicit permission.
  - [x] Verify .NET 10.0.403, live `DISPLAY=:0` and `xwininfo -root`, `xprop` and `wmctrl` on PATH, pactl 16+ with JSON and default source/sink monitor, `libpulse-simple.so.0`, setpriv ≥2.33 with `--pdeathsig`, `/bin/sh`, and executable pinned `tools/linux/ffmpeg`/`ffprobe`. `xrandr --listmonitors` must be the AC1 geometry or the user must approve updated smoke expectations.
  - [x] From the repository root record baseline: Debug build 0/0; solution non-Integration 431; Linux full 142 incl. 13 Integration and 0 skipped; Linux non-Integration 129; Core 302. Any mismatch: stop and ask.

- [x] Task 2: Tests first (AC: 1–5, 7)
  - [x] UPDATE the existing test csproj's app `<ProjectReference>` to a compile reference (remove only `ReferenceOutputAssembly="false"`). CREATE `AvaloniaScreenCatalogTests.cs` (S1–S4), `LinuxStartupGateTests.cs` (G1–G8), `LinuxAudioStatusTests.cs` (A1–A3), `OutputFolderOpenerTests.cs` (O1–O3), `LinuxCrashHandlerTests.cs` (C1–C3) from Contract Guardrail. UPDATE `LinuxAppProcessTests.cs` with P1/P2 and the exact helpers. Reuse `ProcessEnvironmentCollection`, `EnvironmentScope`, cp-child `WriteExecutable`, `IntegrationCollection`, `LinuxAppDirectory` and `DOTNET_ROOT` derivation. New Integration traits/collection are on the existing class, so reflection I1 covers them without an edit.
  - [x] Red step: with the new app helpers/composition held back, run `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build tests/MyScreenRecorder.Platform.Linux.Tests -c Debug --no-incremental`; RECORD actual compiler codes/messages. A red caused by a wrong expectation is not the intended red; do not prescribe codes from an earlier story.
  - [x] Test rules: fake executables go through `/bin/cp`; PATH-mutating opener tests use the environment collection; every async call accepting a token gets `TestContext.Current.CancellationToken`; process/window tests carry Integration and clean up only their own PID/XID/temp identities. No Python, Pillow, Python-Xlib, xdotool or headless package becomes a project test dependency (those were planning-probe tools only).

- [x] Task 3: Linux-app primitives and dialogs (AC: 1, 2, 4, 5)
  - [x] CREATE `AvaloniaScreenCatalog.cs`, `LinuxStartupGate.cs`, `LinuxAudioStatus.cs`, `Cycler.cs`, `Meter.cs`, `OutputFolderOpener.cs`, `ConfirmCancelWindow.axaml(.cs)`, `CrashWindow.axaml(.cs)`, `LinuxCrashHandler.cs` from Contract Guardrail. UPDATE `App.axaml` with resources-before-styles and the exact control styles. Add the app's `SupportedOSPlatform("linux")` and `InternalsVisibleTo` items while preserving package versions, font and ffmpeg items.
  - [x] Keep custom-control constructors public for compiled XAML while the types/members remain internal. `MainWindow` alone is the existing public window type. No docstrings except where D7 requires one (none of these is a new Core platform interface or native wrapper); no restating comments.

- [x] Task 4: Composition root and full window (AC: 1–5)
  - [x] UPDATE `Program.cs`, `App.axaml.cs`, `MainWindow.axaml(.cs)` from Contract Guardrail. Construct services in Decision Record order; call capability check once only for a resolved path; pass `Dispatcher.UIThread.Post` as controller marshal; wire all cycler events, both timers, REC gate in renderer and click, cancel dialog, OPEN, close veto/finalize and disposal. Do not edit Core to make the gate fit.
  - [x] Green checkpoints: Linux non-Integration 150/150; `LinuxAppProcessTests` 9/9 incl. P1/P2; full Linux 165/165 with 0 skipped; Integration-only 15/15; solution non-Integration 452/452; Core 302/302. Fix product code, not an owner-derived expectation; stop and ask when reality differs.
  - [x] Run the negative startup probes in Testing Requirements (Wayland, no setpriv, unsupported ffmpeg, unreachable DISPLAY) and the live ready-window check. Save exact outputs/screenshots under `/tmp/opencode/3-1-smoke/negative/` and record them. Do not leave a fake ffmpeg in the real output directory.

- [x] Task 5: Guard checks and leftover checks (AC: 1–5, 7)
  - [x] On a copy without bin/obj, apply every automated Guard checks row G01–G18 one at a time, build with `--no-incremental`, run the named class and the affected project under `timeout 900`. A compile failure does not count as a kill. Record killing test and actual failure message. Reproduce the manual-probe rows M01–M10 on a copy as named; do not call an unobserved visual mutation covered by a unit helper.
  - [x] For the real recording probe, use an isolated HOME and the owned XID/PID. Run REC 5 s → PAUSE 3 s → RESUME 5 s → STOP, CANCEL default-No then Yes, close during REC and `kill -9` during REC. Record ffprobe durations, clean decode, final/parts paths and `pgrep -a ffmpeg`. Audible claps, ALL, WAV and the visual L-items stay for the user's Task 7 smoke.
  - [x] After unmutated runs: `pgrep -a ffmpeg` prints nothing; no test apphost/TestHost remains; no `msr-open-tests-*` or `msr-app-ready-*` temp dir remains; no planning `MSR_CRASH_PROBE`, debug print or temporary source hook remains. Delete/kill only identities created by this run.

- [x] Task 6: Documents and later-story contracts (AC: 5–7)
  - [x] UPDATE `CLAUDE.md`: Linux app now wires the controller/launcher/catalog/factory/session; new helper/window/test names and counts (solution 452, Linux 165 incl. 15 Integration, Linux non-Integration 150); app compile reference and OS attribute; `wmctrl`/`xprop` Integration prerequisites; idle-capture behavior; exact unreachable-DISPLAY handling (remove the old "not handled yet" statement); xdg-open is not a launcher caller; crash behavior. Keep preview/region/overlays assigned to 3-2/3-3/3-4.
  - [x] UPDATE architecture with a dated amendment: §5.6 verified screen mapping; §5.12 full window, gate, dialogs, xdg-open start-only residual, crash shape and unreachable DISPLAY; §5.1/§5.5 change their future 3-1 wiring language to the implemented outcome. Do not reopen D1/D3/D5–D10 or document OQ alternatives as decided until the user answers.
  - [x] UPDATE epics 3-1 with outcomes and hand-offs: 3-2 reuses the one launcher and `Target`, stops preview with `Kill(true)` and on close; 3-3 calls controller `SetRegion`; 3-4 consumes `Overlay`/`Target` after the existing pre-start controller transition; 4-1 keeps the beside-app ffmpeg item. Tracker 3-1 → `review` only after automated verification and never → `done` before the user's L1–L10 evidence.
  - [x] Do not touch `README.md`, `build.ps1`, `.github/`, `global.json`, `.gitignore`, the solution, Core, WPF, Platform.Linux or TestHost. Run the affected-documents grep for the old skeleton height, old Integration totals, "not wired", "not handled yet", "CanStart only" and old smoke ownership.

- [x] Task 7: Verification, user Linux smoke and handover (AC: all)
  - [x] Debug and Release `--no-incremental` builds 0/0. Run solution non-Integration three times → 452/0/0; Linux full three times → 165/0/0 with 0 skipped; Integration-only → 15/0/0; Core → 302/0/0. Verify AC7's empty forbidden-path diff and comment check (`git diff -U0 | grep -E '^\+\s*(#|//|--)'`); the only new comment is the non-obvious 15-byte `comm` truncation reason in the test.
  - [x] Ask the user to run the following L1–L10 table on this machine (the user ran it and reported success 2026-12-04; the evidence row below records the attestation). Prepare isolation with:
    ```bash
    cd /home/timmy/Desktop/apps/MyScreenRecorder
    rm -rf /tmp/opencode/3-1-smoke
    mkdir -p /tmp/opencode/3-1-smoke/home/.config /tmp/opencode/3-1-smoke/home/Videos /tmp/opencode/3-1-smoke/evidence
    export PATH=/home/timmy/.dotnet:$PATH DOTNET_ROOT=/home/timmy/.dotnet DISPLAY=:0
    export HOME=/tmp/opencode/3-1-smoke/home XDG_CONFIG_HOME=/tmp/opencode/3-1-smoke/home/.config
    dotnet build MyScreenRecorder.sln -c Debug
    ```
    Here `~` for the app is `/tmp/opencode/3-1-smoke/home`; the real user settings/recordings are untouched. Use `dotnet run --project src/MyScreenRecorder.Linux` except L8, whose apphost command records the exact PID. Save terminal output and optional screenshots under `/tmp/opencode/3-1-smoke/evidence/`.

    | # | Exact user step | Required expected result and evidence |
    |---|---|---|
    | L1 | Start with `dotnet run --project src/MyScreenRecorder.Linux`. | READY; all four AC1 source labels in that order; 720P/AAC 256K; default BEHRINGER mic/speaker; 640 px window. Record screenshot and window title. |
    | L2 | Speak into the default mic and play a sound through the default sink while idle; repeat during L3. | Both meters move in both states. Record what was played/spoken and screenshot/observation; two idle `MyScreenRecorder` source-outputs may be corroborated with `pactl list source-outputs`. |
    | L3 | REC 5 s, clap in last second → PAUSE 3 s → RESUME 5 s, clap in last second → STOP. | Green `SAVED: REC_*.mp4`; one playable file in `$HOME/Videos/MyScreenRecorder`; both claps and mic/system audio audible. Run `tools/linux/ffprobe -v error -show_entries stream=codec_type,duration -of json <file>`; record video/audio durations and require audio ≥ video − 0.8 s; `.parts/<stamp>` removed. |
    | L4 | Select ALL, REC 3 s → STOP. | File plays and represents the all-monitor union; record filename and ffprobe geometry/duration. |
    | L5 | Start another REC → CANCEL. Press Enter on the dialog (default No), verify recording continues. CANCEL again → YES. | Dialog text/title/default exactly AC4; no new `REC_*` from this case; timestamped `.parts` directory removed; `CANCELED: recording discarded`; record before/after file lists. |
    | L6 | Select audio WAV, REC 3 s → STOP. | Output extension is `.mkv`; it plays with audio. Record filename/ffprobe streams. |
    | L7 | Start REC, then close the title-bar window. | The app finalizes and exits; a new playable file is saved; `pgrep -a ffmpeg` prints nothing. Record path and process output. |
    | L8 | Build first, then run `src/MyScreenRecorder.Linux/bin/Debug/net10.0/linux-x64/MyScreenRecorder & echo $! >/tmp/opencode/3-1-smoke/app.pid`. Start REC, then `kill -9 "$(cat /tmp/opencode/3-1-smoke/app.pid)"`. | Within 1 s `pgrep -a ffmpeg` prints nothing. Locate the current `.parts/<stamp>/seg_NNN.mkv`, play/decode it and record its duration; do not require a final concat file. Kill only the PID created by this command. |
    | L9 | Press OPEN. | File manager displays `$HOME/Videos/MyScreenRecorder`. Record window/path observation. Last-file selection is not required (5-3). |
    | L10 | Change source, mic, speaker and both qualities; close and restart the app. | Every selection is restored from `$HOME/.config/MyScreenRecorder/settings.json`; record the JSON and the before/after observations. |
  - [ ] Copy the smoke evidence into Dev Agent Record with one row per L-item and explicit pass/fail. If any item was not run, say which and leave Status not done. L11–L13 are not acceptance for this story.
  - [ ] Walk epic §3 DoD item by item; run `doc-claims-check` and `pre-handover-review` (members, premises, edges, state binding) and give every finding an outcome. Log every implementation error with the global `error_log.py add` rule; a self-directed course change no check disputed is a decision, not an error. Nothing is staged, committed, pushed or opened as PR without explicit user permission; any permitted commit is delegated under the global no-attribution rules.

## Dev Notes

### Read first (in this order)

1. `CLAUDE.md`: build/test commands, project direction, test environment/fake rules, D7 and resource/`finally`/event conventions.
2. `docs/planning/linux-build-architecture.md`: §2 D1/D3/D5–D10; §3.2/§3.3; §4 contracts; §5.1–§5.6 and §5.10–§5.12. The launcher, audio and screen members are contracts, not suggestions.
3. `docs/planning/epics-linux-build.md`: §1 FR1–FR4/FR6/FR8/NFR2/NFR4; §2 working rules; §3 DoD; §5 L1–L10; §6 story 3-1 and the 3-2/3-3/3-4/4-1 hand-offs; §7 sequencing.
4. This story, including the user's OQ answers once copied into Decision Record. If a file, API or observed behavior differs, stop and ask rather than choosing silently.
5. `docs/implementation/1-4-recorder-controller.md`, then the full `src/MyScreenRecorder.Core/Controller/RecorderController.cs`, value types, `Audio/AudioEngine.cs`, `Audio/AudioSource.cs`, `Recording/RecordingSession.cs`, `SegmentWriter.cs`, `FfmpegLocator.cs`, `Settings.cs`, `AppPaths.cs`, `CaptureTarget.cs`, `Quality.cs`, `ScreenGrab.cs`, `X11Grab.cs`, `PlatformServices.cs` and platform interfaces.
6. Stories 2-1, 2-2, 2-3, 2-4 and `docs/implementation/epic-2-retro-2026-12-04.md`; then the complete current Linux app, Platform.Linux implementations and Linux tests named in References.
7. WPF reference only after the Core/Linux contracts: `src/MyScreenRecorder/MainWindow.xaml(.cs)`, `App.xaml.cs`, `Cycler.cs`, `Meter.cs`, `Theme.xaml`, `Platform/Windows/*`. Port caller-owned steps deliberately; do not import WPF/WinForms types.

### Boundaries (documented by architecture §3.2/§3.3; no crossing except test → app becoming a compile edge)

| Boundary | Status | Holds for this story |
|---|---|---|
| `src/MyScreenRecorder.Core` (`net10.0`, BCL + NAudio.Core) | documented, read-only here | **Unchanged.** Controller, pipeline, settings, paths and seams are consumed as-is. No Avalonia, OS branch, startup gate or new member. If a Core edit seems necessary, stop and ask; it needs a user decision and Windows smoke. |
| `src/MyScreenRecorder` (WPF) | documented reference | **Unchanged.** MainWindow/Theme/Cycler/Meter/App crash handling are reference implementations only. The linked font and existing csproj condition remain untouched. |
| `src/MyScreenRecorder.Platform.Linux` | documented | **Unchanged.** One instance each of its launcher, catalog, factory, socket factory and `LinuxFfmpeg` options/check is consumed. No UI/Avalonia dependency moves down into it. |
| `src/MyScreenRecorder.Linux` | documented UI + composition root | Gains screen catalog, startup/audio status policies, Avalonia cyclers/meters/dialogs/crash handler and the full composition. References only Core, Platform.Linux and existing Avalonia 12.1.4. No new native interop or test switch. |
| `tests/MyScreenRecorder.Platform.Linux.Tests` | documented test boundary | Gains S/G/A/O/C unit groups and P1/P2 in the existing app-process Integration class. Its app reference becomes a compile reference; no new project/package. It still references Platform.Linux directly and receives Core/Avalonia transitively. |
| Core tests and TestHost | documented | **Unchanged.** No fake controller/session duplication in Core and no test-only mode in the shipped app. |

Resulting direction is `Linux app → {Core, Platform.Linux, Avalonia}`, `Platform.Linux → Core`, and `Linux tests → {Linux app, Platform.Linux}`. No WPF/Linux edge, no Core UI edge, no cycle. Preview/region/overlay implementations remain outside this story's app changes.

### Technical Requirements

- `net10.0`/`linux-x64`, `Nullable enable`, `ImplicitUsings disable`, explicit usings. Avalonia remains exactly 12.1.4; xunit.v3 remains 4.0.2 on Microsoft Testing Platform. No package or solution changes. Run every dotnet command from the repo root with the required PATH/DOTNET_ROOT prefix.
- Use `TopLevel.Screens` after Avalonia platform initialization; do not call it in `Program.Main` before `StartAvalonia`. Pixel rectangles are not DIPs. Do not use `WorkingArea`, `Scaling` or monitor physical dimensions for capture bounds.
- Every ffmpeg child, including capability and concat, continues through the one launcher. xdg-open is the sole new direct process caller and is never passed to that launcher. No new `ProcessStartInfo` for recording is introduced by the view.
- Controller callbacks are marshalled with `Dispatcher.UIThread.Post`; all other controller reads/commands happen on the UI thread. `Changed` causes a complete render from controller snapshots. The meter timer does not call `UpdateStatus`; the 500 ms timer does.
- A start/selection/cancel/close action that acquires a busy/resource state keeps all later throwing calls inside the controller's existing `try` or the view's close `try` path. Do not add a second busy flag for commands. After the cancel dialog await, the controller's existing recheck is authoritative.
- Settings I/O remains the existing best-effort Core behavior (`Settings.Save` swallows I/O errors). Do not claim a new save-error dialog. `LastFile` remains existence-checked but OPEN does not select it (5-3).
- Process tests find the window title, then verify `_NET_WM_PID` equals the child they started and use that XID for input/close. Reread geometry after activation because Muffin can place a viewable window after its first map. Tests never close a title/PID match they did not start.
- Integration tests run serially in `IntegrationCollection`. The ready test redirects HOME/XDG_CONFIG_HOME for the child only, creates directories first, and removes its own temp tree after process/capture cleanup. No real user settings or recordings are touched by automated tests.

### ⚠️ Trap 1 — `Controls.RecEnabled` is necessary, not sufficient
`RecorderController.CanStart` checks idle/not-busy/`Resolve() != null` only. A capability string does not change it, Wayland does not change it, and `UsesParentDeathSignal` is unknown to Core. Use `LinuxStartupGate.CanStart(controls.RecEnabled)` in both `Render` and `RecButton_Click`; otherwise a capability/session/setpriv failure still records or a stale enabled click bypasses the rendered state.

### ⚠️ Trap 2 — Exactly one launcher, and xdg-open is not its caller
The launcher's parent-death semantics depend on one long-lived spawn thread. P2 counts the actual truncated comm `msr-process-spa`, so an accidental second `Create()` fails. The capability check, segment and concat use that one launcher. xdg-open must use direct `Process.Start` per §5.12: wrapping it in the launcher changes its lifetime/error behavior for no process-hygiene benefit.

### ⚠️ Trap 3 — Avalonia resources are not WPF `FindResource`
`Application.Resources` must precede styles that statically consume it. Direct brush lookup uses `Avalonia.Application.Current.Resources`; `Window.Resources[key]` returned null in the probe and made READY invisible. Static XAML lookup and direct indexer lookup are not interchangeable. Custom controls need `xmlns:local` and public constructors.

### ⚠️ Trap 4 — Avalonia's screen order is not the controller order
The live order was primary HDMI-0 first, not leftmost DP-1 first. `IScreenCatalog` requires Left then Top and numbers after sorting. Do not use `Screens.Primary` to choose the list order, do not apply `Scaling`, and do not even the bounds in the catalog; `CaptureTarget` owns even dimensions.

### ⚠️ Trap 5 — The audio sources already run while idle
The controller constructor opens/starts them. A second preview-capture would double the PulseAudio streams and microphone indicator. Device selection disposes the old source and opens the new one. The factory checks membership on every `Open`; PipeWire otherwise silently falls back. Do not stop a capture inside `DataAvailable` (2-4's restart residual), and do not silently substitute a default after an unknown id.

### ⚠️ Trap 6 — A missing capability is not a failed query
A complete exit-0 listing can prove x11grab/unix absent. Nonzero exit/start failure is unknown and keeps its own exact error. If x11grab is absent, only `-devices` runs; asserting two calls is a harness bug. No new timeout is added to 2-3's deliberately no-timeout helper.

### ⚠️ Trap 7 — Cancel and close are re-entrant async flows
NO is focused/default/cancel, so Enter and Escape preserve the recording. The controller re-checks state after the answer. MainWindow vetoes the first close, awaits `PrepareCloseAsync`, and re-enters with `_closing = true` only when close is allowed; repeated close during Finalizing stays vetoed. Do not `await` a second independent stop flow or dispose audio before finalization.

### ⚠️ Trap 8 — `Task.Run` faults and raw thread crashes are different events
A faulted Task did not crash the process; GC later raised `UnobservedTaskException`. A raw background `Thread` exception raised `AppDomain.UnhandledException`, and the probed dialog remained until acknowledgement before runtime exit 134. Dispatcher handling is a separate recoverable path. Do not claim all three are handled by the two registered events.

### ⚠️ Trap 9 — OPEN has two different failure times
`Process.Start` failure is synchronous and reaches `ReportError`. An opener that starts and later exits 4/7 has already detached from this call; the reference does not observe its stderr/exit. Do not document OPEN as guaranteeing that a handler appeared. L9 is the user's visible proof on the dev machine.

### ⚠️ Trap 10 — UI test identity and timing are part of the assertion
A window can be viewable at 10,10 before Muffin centers it. Activate the owned XID, wait, reread geometry, then click. Parse the line containing `Window id:`, not necessarily the first output line. Linux `comm` truncates `msr-process-spawn` to `msr-process-spa`; testing the full string produces a false zero. Poll PulseAudio stream removal after close instead of assuming it is synchronous.

### ⚠️ Trap 11 — No hidden test mode and no executable written by the test process
Planning used temporary crash hooks and removed them. Production has no crash environment switch. POSIX opener fakes use the existing cp-child writer, because a direct test-process write can be inherited by a parallel fork and fail ETXTBSY. Keep PATH changes in `ProcessEnvironmentCollection`.

### ⚠️ Trap 12 — Disposal and failure ownership remain in the composition root
Controller.Dispose unsubscribes but does not own session/audio. MainWindow stops timers then disposes controller/session/audio. A failed wrapped `Process.Start` leaves rewritten StartInfo (2-2 residual); never reuse such a Process in new view code. The launcher itself is not disposed. Do not add an orphan sweep (5-2) or process-group/session signal behavior (5-9).

### Baseline contract anchors (`dbd0c2b`; verify before editing)

| Contract | Exact baseline location and what the view must honor |
|---|---|
| Controller construction/snapshot | `src/MyScreenRecorder.Core/Controller/RecorderController.cs:47–111` reads screens/devices/settings, opens audio, resolves ffmpeg; zero monitors throws at `:67–70` |
| Controller commands | `RecorderController.cs:213–235` Start; `:237–258` Pause/Resume; `:260–296` Stop/Cancel; `:298–308` PrepareClose; `:339–367` stop flow |
| Controller timers/status/gate | `RecorderController.cs:310–322` UpdateStatus/TickMeters; `:324–328` ReportError; `:378` private CanStart; `:388–400` ControlState; `:413–433` status/severity |
| Controller settings/selection | `RecorderController.cs:151–201` Select*; `:445–471` initial target/devices; `:473–487` settings mapping |
| Screen seam | `src/MyScreenRecorder.Core/Platform/IScreenCatalog.cs:6–10`: Left then Top, numbered from 1, UI thread once per controller |
| PlatformServices shape | `src/MyScreenRecorder.Core/Platform/PlatformServices.cs:5–11`: captures, devices, launcher, pipes, grab, ffmpeg options; no screen catalog |
| Idle audio and segment ownership | `src/MyScreenRecorder.Core/Audio/AudioEngine.cs:44–72` SetMic/SetSpeaker; `:74–95` Open starts AudioSource; `:97–141` BeginSegment; `:143–199` EndSegment; `:270–288` Dispose |
| Recording state/finalize/cancel | `src/MyScreenRecorder.Core/Recording/RecordingSession.cs:78–137` Start; `:139–178` Pause/Resume; `:180–208` Stop; `:210–251` Cancel/delete; `:253–269` Dispose; `:316–431` concat/finalize |
| Segment process contract | `src/MyScreenRecorder.Core/Recording/SegmentWriter.cs:71–148` start/connect; `:159–220` exact StartInfo; `:281–349` q/kill/stop; `:351–390` resource disposal |
| Locator | `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs:28–36` cached Resolve; `:38–52` beside/embedded/PATH order; `:115–140` PATH and absolute result |
| X11 args | `src/MyScreenRecorder.Core/Recording/X11Grab.cs:12–18` display captured once; `:22–30` input; `:32` sliced threads |
| Settings/paths | `src/MyScreenRecorder.Core/Settings.cs:28–56`; `src/MyScreenRecorder.Core/AppPaths.cs:8–11` settings; `:13–34` output folder creation/fallback |
| Launcher | `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs:31` exact warning; `:52` UsesParentDeathSignal; `:54–57` one Create; `:59–90` Start precondition |
| Capability | `src/MyScreenRecorder.Platform.Linux/LinuxFfmpeg.cs:14` options; `:16–27` early-return check; `:62–83` query process contract |
| Audio catalog/factory | `src/MyScreenRecorder.Platform.Linux/PactlDeviceCatalog.cs:30–53` LastError/lists/defaults; `PulseSimpleCaptureFactory.cs:29–36` per-Open membership |
| WPF reference | `src/MyScreenRecorder/MainWindow.xaml.cs:26–449`; `MainWindow.xaml:1–94`; `App.xaml.cs:11–20`; `Cycler.cs:8–60`; `Meter.cs:9–34`; `Theme.xaml:4–124` |

### Reference map: WPF MainWindow/App composition → Avalonia composition

| WPF reference step | Linux 3-1 step | Kept/changed/dropped and reason |
|---|---|---|
| `MainWindow.xaml.cs:26–32` constructs Windows `PlatformServices` | `MainWindow(Session)` constructs Linux services once with catalog/factory/launcher/socket/X11Grab/Linux options | kept composition role, changed platform implementations; one launcher shared with capability/session |
| `:33–35,59–65` locator → audio → session; settings firstRun before Load | same order, same shared locator; `RecordingSession` before controller | kept; firstRun computed before Load exactly |
| `:38–41` 50/500 ms timers and quality arrays | `DispatcherTimer` from controller constants; quality arrays stay in controller | kept caller-owned timers, dropped duplicate arrays |
| `:43–55` state fields | controller snapshots plus view `_closing` | kept in Core; no duplicate recording/busy state in view |
| `:66–71` session callbacks via WPF dispatcher | controller `marshal = Dispatcher.UIThread.Post` | kept semantics; no direct pool-thread UI access |
| `:72–76,119–125` Tips/preview/overlay initialization | ToolTips on trimmed text; no preview or overlay manager | Tips kept; preview dropped to 3-2, overlays to 3-4 |
| `:82–94` monitor/device/quality initial selection | `AvaloniaScreenCatalog` + controller constructor | kept behavior, changed screen provider; one snapshot |
| `:96–108` cycler handlers apply selection/save | five Cycler.Changed handlers call controller Select* | kept; controller applies mic/speaker then saves |
| `:110–113` ffmpeg Resolve error | same controller error, then one capability check and view gate | extended by 2-3 hand-off |
| `:115–117` work-area clamp | `WindowStartupLocation.CenterScreen` | changed to Avalonia window placement; no capture-coordinate use |
| `:128–158` target index/device names/target rebuild | controller owns all | dropped duplicate view logic |
| `:160–166` source change updates preview/overlay | source change updates controller Target/settings only | preview/overlay reactions dropped to their stories |
| `:168–193` ApplyMic/Speaker and SaveSettings | controller owns; view supplies `settings.Save` | kept exact mapping; no save during construction |
| `:195–201` meter smoothing | `TickMeters` + 16-step Avalonia `Meter` | kept arithmetic/visual quantization, changed rendering API |
| `:203–220` REGION selector | no REGION button or selector | dropped to 3-3 |
| `:222–333` REC/PAUSE/RESUME/STOP/CANCEL commands | async click handlers await controller commands | kept caller flow and messages; REC adds the view gate |
| `:275–282` WPF MessageBox default No | own 480 px `ConfirmCancelWindow`, focused/default/cancel NO | kept text/title/default, changed dialog technology |
| `:335–353` explorer, selects LastFile when present | direct `xdg-open` on output folder only | changed platform; selection dropped to 5-3; start exceptions kept |
| `:355–413` UpdateUi/Status brushes | `Render` from Controls/Status + startup/audio statuses; severity→App brushes | kept states/colors; extra gate/status is Linux-only |
| `:415–419` minimize overlays | nothing | dropped to 3-4 |
| `:421–437` close veto/finalize/re-enter | Avalonia `OnClosing` + controller `PrepareCloseAsync` | kept, including Finalizing veto and existing start-pending residual |
| `:439–448` stop timers/dispose preview/overlay/session/audio | stop timers/dispose controller/session/audio | kept ownership; no preview/overlay; controller unsubscribes first |
| `App.xaml.cs:11–20` dispatcher/AppDomain error dialogs | `LinuxCrashHandler` + Avalonia `CrashWindow` | kept two events/full ToString/Unknown error; background fatal acknowledgement probed |
| DPI manifest/`ScreenInfo` physical bounds | `PixelRect` copied directly, scale ignored | changed provider, preserved x11grab physical-pixel contract |

### Contract Guardrail

The following complete files are the planning reference, not pseudocode. They were compiled and exercised under `/tmp/opencode/3-1-planning/repo`. Public Core shapes are unchanged. If an implementation detail must differ, stop and ask; do not silently substitute another gate, event or message. OQ1–OQ4 recommendations are the only provisional policies.

`src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` (complete verified file):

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
    <AssemblyAttribute Include="System.Runtime.Versioning.SupportedOSPlatformAttribute">
      <_Parameter1>linux</_Parameter1>
    </AssemblyAttribute>
    <InternalsVisibleTo Include="MyScreenRecorder.Platform.Linux.Tests" />
    <AvaloniaResource Include="..\MyScreenRecorder\Assets\PressStart2P-Regular.ttf" Link="Assets\Fonts\PressStart2P-Regular.ttf" Condition="Exists('..\MyScreenRecorder\Assets\PressStart2P-Regular.ttf')" />
    <None Include="..\..\tools\linux\ffmpeg" Link="ffmpeg" CopyToOutputDirectory="PreserveNewest" ExcludeFromSingleFile="true" Condition="Exists('..\..\tools\linux\ffmpeg')" />
  </ItemGroup>

</Project>
```

`src/MyScreenRecorder.Linux/Program.cs` (complete verified file):

```csharp
using System;
using Avalonia;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Linux;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var session = SessionCheck.Evaluate(SessionCheck.ReadProcessEnvironment());
        if (session.Kind == SessionKind.NoDisplay)
        {
            Console.Error.WriteLine(session.Message);
            return 1;
        }

        try
        {
            return StartAvalonia(session, args);
        }
        catch (Exception error) when (error.Message == "XOpenDisplay failed")
        {
            Console.Error.WriteLine("ERROR: Could not open DISPLAY '" + Environment.GetEnvironmentVariable(SessionCheck.DisplayVariable) + "'. MyScreenRecorder needs a reachable Xorg (X11) session.");
            return 1;
        }
    }

    // Kept out of Main: compiling a method loads the assemblies it references, and the NoDisplay exit must not depend on Avalonia loading.
    private static int StartAvalonia(SessionCheckResult session, string[] args)
    {
        return AppBuilder.Configure(() => new App { Session = session })
            .UsePlatformDetect()
            .StartWithClassicDesktopLifetime(args);
    }
}
```

`src/MyScreenRecorder.Linux/App.axaml` (complete verified file):

```xml
<Application xmlns="https://github.com/avaloniaui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             x:Class="MyScreenRecorder.Linux.App"
             RequestedThemeVariant="Dark">
    <Application.Resources>
        <ResourceDictionary>
            <Color x:Key="BgColor">#000000</Color>
            <Color x:Key="FgColor">#F0F0F0</Color>
            <Color x:Key="GreenColor">#00FF66</Color>
            <Color x:Key="RedColor">#FF2244</Color>
            <Color x:Key="YellowColor">#FFCC00</Color>
            <SolidColorBrush x:Key="BgBrush" Color="{StaticResource BgColor}" />
            <SolidColorBrush x:Key="FgBrush" Color="{StaticResource FgColor}" />
            <SolidColorBrush x:Key="GreenBrush" Color="{StaticResource GreenColor}" />
            <SolidColorBrush x:Key="RedBrush" Color="{StaticResource RedColor}" />
            <SolidColorBrush x:Key="YellowBrush" Color="{StaticResource YellowColor}" />
            <FontFamily x:Key="PixelFont">avares://MyScreenRecorder/Assets/Fonts#Press Start 2P, monospace</FontFamily>
        </ResourceDictionary>
    </Application.Resources>
    <Application.Styles>
        <SimpleTheme />
        <Style Selector="TextBlock">
            <Setter Property="Foreground" Value="{StaticResource FgBrush}" />
            <Setter Property="VerticalAlignment" Value="Center" />
        </Style>
        <Style Selector="Button">
            <Setter Property="Foreground" Value="{StaticResource FgBrush}" />
            <Setter Property="Background" Value="{StaticResource BgBrush}" />
            <Setter Property="BorderBrush" Value="{StaticResource FgBrush}" />
            <Setter Property="BorderThickness" Value="2" />
            <Setter Property="CornerRadius" Value="0" />
            <Setter Property="Padding" Value="8,5" />
            <Setter Property="Cursor" Value="Hand" />
        </Style>
        <Style Selector="Button:pointerover">
            <Setter Property="Foreground" Value="{StaticResource BgBrush}" />
            <Setter Property="Background" Value="{StaticResource FgBrush}" />
        </Style>
        <Style Selector="Button:disabled">
            <Setter Property="Opacity" Value="0.4" />
        </Style>
    </Application.Styles>
</Application>
```

`src/MyScreenRecorder.Linux/App.axaml.cs` (complete verified file):

```csharp
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Linux;

public partial class App : Application
{
    public SessionCheckResult Session { get; init; } = new(SessionKind.X11, null);

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            LinuxCrashHandler.Register(() => desktop.MainWindow);
            desktop.MainWindow = new MainWindow(Session);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
```

`src/MyScreenRecorder.Linux/MainWindow.axaml` (complete verified file):

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:local="clr-namespace:MyScreenRecorder.Linux"
        x:Class="MyScreenRecorder.Linux.MainWindow"
        Title="MY SCREEN RECORDER" Width="640" SizeToContent="Height" CanResize="False"
        WindowStartupLocation="CenterScreen"
        Background="{StaticResource BgBrush}" Foreground="{StaticResource FgBrush}"
        FontFamily="{StaticResource PixelFont}" FontSize="10">
    <StackPanel Margin="10,6,10,10">
        <TextBlock x:Name="TitleText" Text="MY SCREEN RECORDER" FontSize="12" Foreground="{StaticResource GreenBrush}"
                   HorizontalAlignment="Center" Margin="0,0,0,8" />

        <TextBlock Text="- VIDEO -" Foreground="{StaticResource YellowBrush}" Margin="0,0,0,6" />
        <Grid Margin="0,0,0,6">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="88" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <TextBlock Text="SOURCE" />
            <local:Cycler x:Name="SourceCycler" Grid.Column="1" />
        </Grid>

        <Grid Margin="0,0,0,10">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="88" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <TextBlock Text="QUALITY" />
            <local:Cycler x:Name="VideoQualityCycler" Grid.Column="1" />
        </Grid>

        <TextBlock Text="- AUDIO -" Foreground="{StaticResource YellowBrush}" Margin="0,0,0,6" />
        <Grid Margin="0,0,0,4">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="88" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <TextBlock Text="MIC" />
            <local:Cycler x:Name="MicCycler" Grid.Column="1" />
        </Grid>
        <local:Meter x:Name="MicMeter" Margin="88,0,0,6" />

        <Grid Margin="0,0,0,4">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="88" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <TextBlock Text="SPEAKER" />
            <local:Cycler x:Name="SpeakerCycler" Grid.Column="1" />
        </Grid>
        <local:Meter x:Name="SpeakerMeter" Margin="88,0,0,6" />

        <Grid Margin="0,0,0,6">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="88" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <TextBlock Text="QUALITY" />
            <local:Cycler x:Name="AudioQualityCycler" Grid.Column="1" />
        </Grid>

        <TextBlock x:Name="AudioStatusText" TextWrapping="Wrap" LineHeight="16" Foreground="{StaticResource RedBrush}"
                   IsVisible="False" Margin="0,0,0,6" />

        <Grid Margin="0,0,0,10">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="*" />
                <ColumnDefinition Width="*" />
                <ColumnDefinition Width="*" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <Button x:Name="RecButton" Content="* REC" Margin="0,0,3,0" Click="RecButton_Click" />
            <Button x:Name="PauseButton" Grid.Column="1" Content="|| PAUSE" Margin="3,0" Click="PauseButton_Click" />
            <Button x:Name="StopButton" Grid.Column="2" Content="[] STOP" Margin="3,0" Click="StopButton_Click" />
            <Button x:Name="CancelButton" Grid.Column="3" Content="X CANCEL" Margin="3,0,0,0" Click="CancelButton_Click" />
        </Grid>

        <TextBlock x:Name="SetprivStatusText" TextWrapping="Wrap" LineHeight="16" Foreground="{StaticResource YellowBrush}"
                   IsVisible="False" Margin="0,0,0,6" />
        <TextBlock x:Name="StatusText" Text="READY" TextWrapping="Wrap" LineHeight="16" Margin="0,0,0,8" />

        <Grid>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="Auto" />
                <ColumnDefinition Width="*" />
                <ColumnDefinition Width="Auto" />
            </Grid.ColumnDefinitions>
            <TextBlock Text="SAVE TO" Margin="0,0,8,0" />
            <TextBlock x:Name="SavePathText" Grid.Column="1" TextTrimming="CharacterEllipsis" />
            <Button x:Name="OpenButton" Grid.Column="2" Content="OPEN" Margin="6,0,0,0" Click="OpenButton_Click" />
        </Grid>
    </StackPanel>
</Window>
```

`src/MyScreenRecorder.Linux/MainWindow.axaml.cs` (complete verified file):

```csharp
using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using MyScreenRecorder.Audio;
using MyScreenRecorder.Controller;
using MyScreenRecorder.Platform;
using MyScreenRecorder.Platform.Linux;
using MyScreenRecorder.Recording;

namespace MyScreenRecorder.Linux;

public partial class MainWindow : Window
{
    private readonly LinuxChildProcessLauncher? _launcher;
    private readonly PactlDeviceCatalog? _devices;
    private readonly AudioEngine? _audio;
    private readonly FfmpegLocator? _ffmpeg;
    private readonly RecordingSession? _recording;
    private readonly RecorderController? _controller;
    private readonly LinuxStartupGate _gate;
    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.MeterIntervalMs) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.StatusIntervalMs) };
    private bool _closing;

    public MainWindow()
    {
        InitializeComponent();
        _gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), null, true);
    }

    public MainWindow(SessionCheckResult session) : this()
    {
        TitleText.IsVisible = session.Kind != SessionKind.Wayland;
        SavePathText.Text = AppPaths.OutputFolder;
        SavePathText.SetValue(ToolTip.TipProperty, AppPaths.OutputFolder);

        _launcher = LinuxChildProcessLauncher.Create();
        _devices = new PactlDeviceCatalog();
        var platform = new PlatformServices(
            new PulseSimpleCaptureFactory(_devices),
            _devices,
            _launcher,
            new UnixSocketPipeFactory(),
            new X11Grab(Environment.GetEnvironmentVariable(SessionCheck.DisplayVariable) ?? string.Empty),
            LinuxFfmpeg.LocatorOptions);
        _audio = new AudioEngine(platform.AudioCaptures);
        _ffmpeg = new FfmpegLocator(platform.Ffmpeg);
        _recording = new RecordingSession(_audio, platform, _ffmpeg);
        var firstRun = !File.Exists(AppPaths.SettingsFile);
        var settings = Settings.Load();
        string? capabilityError = null;
        try
        {
            _controller = new RecorderController(
                _recording,
                _audio,
                _devices,
                new AvaloniaScreenCatalog(Screens),
                _ffmpeg,
                settings,
                firstRun,
                settings.Save,
                action => Dispatcher.UIThread.Post(action));
            var ffmpegPath = _ffmpeg.Resolve();
            if (ffmpegPath is not null)
            {
                try
                {
                    capabilityError = LinuxFfmpeg.CheckCapabilities(ffmpegPath, _launcher);
                }
                catch (Exception error)
                {
                    capabilityError = "ERROR: " + error.Message;
                }
            }
        }
        catch (Exception error)
        {
            capabilityError = "ERROR: " + error.Message;
        }

        _gate = new LinuxStartupGate(session, capabilityError, _launcher.UsesParentDeathSignal);
        if (_controller is not null)
        {
            _controller.Changed += Render;
            SourceCycler.Changed += () => _controller.SelectSource(SourceCycler.Index);
            VideoQualityCycler.Changed += () => _controller.SelectVideoQuality(VideoQualityCycler.Index);
            AudioQualityCycler.Changed += () => _controller.SelectAudioQuality(AudioQualityCycler.Index);
            MicCycler.Changed += () => _controller.SelectMic(MicCycler.Index);
            SpeakerCycler.Changed += () => _controller.SelectSpeaker(SpeakerCycler.Index);
            _meterTimer.Tick += (_, _) => TickMeters();
            _statusTimer.Tick += (_, _) => _controller.UpdateStatus();
            _meterTimer.Start();
            _statusTimer.Start();
        }

        Render();
    }

    private async void RecButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is null || !_gate.CanStart(_controller.Controls.RecEnabled)) return;
        await _controller.StartAsync();
    }

    private async void PauseButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is not null) await _controller.PauseOrResumeAsync();
    }

    private async void StopButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is not null) await _controller.StopAsync();
    }

    private async void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is not null)
        {
            await _controller.CancelAsync(() => new ConfirmCancelWindow().ShowDialog<bool>(this));
        }
    }

    private void OpenButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            OutputFolderOpener.Open(AppPaths.OutputFolder);
        }
        catch (Exception error)
        {
            _controller?.ReportError(error.Message);
            if (_controller is null)
            {
                StatusText.Text = "ERROR: " + error.Message;
                StatusText.Foreground = (IBrush)Avalonia.Application.Current!.Resources["RedBrush"]!;
            }
        }
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closing) return;
        e.Cancel = true;
        var close = _controller is null || await _controller.PrepareCloseAsync();
        if (close)
        {
            _closing = true;
            Close();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _meterTimer.Stop();
        _statusTimer.Stop();
        _controller?.Dispose();
        _recording?.Dispose();
        _audio?.Dispose();
    }

    private void Render()
    {
        SetprivStatusText.Text = _gate.SetprivWarning;
        SetprivStatusText.IsVisible = _gate.SetprivWarning is not null;
        if (_controller is null)
        {
            DisableControls();
            SetStatus(new StatusLine(_gate.StatusOverride ?? "ERROR: startup failed", _gate.OverrideSeverity));
            return;
        }

        SourceCycler.SetItems(_controller.SourceLabels, _controller.SourceIndex);
        VideoQualityCycler.SetItems(_controller.VideoQualityLabels, _controller.VideoQualityIndex);
        AudioQualityCycler.SetItems(_controller.AudioQualityLabels, _controller.AudioQualityIndex);
        MicCycler.SetItems(_controller.MicNames, _controller.MicIndex);
        SpeakerCycler.SetItems(_controller.SpeakerNames, _controller.SpeakerIndex);
        var controls = _controller.Controls;
        SourceCycler.IsEnabled = controls.SourceEnabled;
        VideoQualityCycler.IsEnabled = controls.VideoQualityEnabled;
        AudioQualityCycler.IsEnabled = controls.AudioQualityEnabled;
        MicCycler.IsEnabled = controls.MicEnabled;
        SpeakerCycler.IsEnabled = controls.SpeakerEnabled;
        RecButton.IsEnabled = _gate.CanStart(controls.RecEnabled);
        PauseButton.IsEnabled = controls.PauseEnabled;
        PauseButton.Content = controls.PauseLabel;
        StopButton.IsEnabled = controls.StopEnabled;
        CancelButton.IsEnabled = controls.CancelEnabled;

        var status = _gate.StatusOverride is { } text && _recording!.State == RecordingState.Idle
            ? new StatusLine(text, _gate.OverrideSeverity)
            : _controller.Status;
        SetStatus(status);
        var audioError = LinuxAudioStatus.Text(_devices!.LastError, _audio!.LastError);
        AudioStatusText.Text = audioError;
        AudioStatusText.IsVisible = audioError is not null;
    }

    private void DisableControls()
    {
        SourceCycler.IsEnabled = false;
        VideoQualityCycler.IsEnabled = false;
        AudioQualityCycler.IsEnabled = false;
        MicCycler.IsEnabled = false;
        SpeakerCycler.IsEnabled = false;
        RecButton.IsEnabled = false;
        PauseButton.IsEnabled = false;
        StopButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        AudioStatusText.IsVisible = false;
    }

    private void SetStatus(StatusLine status)
    {
        StatusText.Text = status.Text;
        StatusText.SetValue(ToolTip.TipProperty, status.Text);
        var brush = status.Severity switch
        {
            StatusSeverity.Recording or StatusSeverity.Error => "RedBrush",
            StatusSeverity.Warning => "YellowBrush",
            StatusSeverity.Success => "GreenBrush",
            _ => "FgBrush",
        };
        StatusText.Foreground = (IBrush)Avalonia.Application.Current!.Resources[brush]!;
    }

    private void TickMeters()
    {
        _controller!.TickMeters();
        MicMeter.SetLevel(_controller.MicLevel);
        SpeakerMeter.SetLevel(_controller.SpeakerLevel);
    }
}
```

`src/MyScreenRecorder.Linux/AvaloniaScreenCatalog.cs` (complete verified file):

```csharp
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Platform;

namespace MyScreenRecorder.Linux;

internal sealed class AvaloniaScreenCatalog : IScreenCatalog
{
    private readonly Screens _screens;

    internal AvaloniaScreenCatalog(Screens screens)
    {
        _screens = screens;
    }

    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        return Map(_screens.All.Select(screen => (screen.Bounds, screen.IsPrimary)));
    }

    internal static IReadOnlyList<MonitorInfo> Map(IEnumerable<(PixelRect Bounds, bool IsPrimary)> screens)
    {
        return screens
            .OrderBy(screen => screen.Bounds.X)
            .ThenBy(screen => screen.Bounds.Y)
            .Select((screen, index) => new MonitorInfo(
                index + 1,
                new Rectangle(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height),
                screen.IsPrimary))
            .ToArray();
    }
}
```

`src/MyScreenRecorder.Linux/LinuxStartupGate.cs` (complete verified file):

```csharp
using MyScreenRecorder.Controller;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Linux;

internal sealed record LinuxStartupGate(SessionCheckResult Session, string? CapabilityError, bool UsesParentDeathSignal)
{
    internal string? StatusOverride => Session.Kind switch
    {
        SessionKind.Wayland => SessionCheck.WaylandMessage,
        SessionKind.NoDisplay => SessionCheck.NoDisplayMessage,
        _ => CapabilityError,
    };

    internal StatusSeverity OverrideSeverity => StatusOverride?.StartsWith("ERROR", System.StringComparison.Ordinal) == true
        ? StatusSeverity.Error
        : StatusSeverity.Warning;

    internal string? SetprivWarning => UsesParentDeathSignal ? null : LinuxChildProcessLauncher.SetprivMissingWarning;

    internal bool CanStart(bool controllerCanStart)
    {
        return controllerCanStart && Session.Kind == SessionKind.X11 && CapabilityError is null && UsesParentDeathSignal;
    }
}
```

`src/MyScreenRecorder.Linux/LinuxAudioStatus.cs` (complete verified file):

```csharp
namespace MyScreenRecorder.Linux;

internal static class LinuxAudioStatus
{
    internal static string? Text(string? catalogError, string? captureError)
    {
        if (catalogError is not null) return catalogError;
        return captureError is null ? null : "ERROR: " + captureError;
    }
}
```

`src/MyScreenRecorder.Linux/Cycler.cs` (complete verified file):

```csharp
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

namespace MyScreenRecorder.Linux;

internal sealed class Cycler : Grid
{
    private readonly Button _previous = new() { Content = "<", Width = 28 };
    private readonly Button _next = new() { Content = ">", Width = 28 };
    private readonly TextBlock _text = new()
    {
        Margin = new Thickness(8, 0, 8, 0),
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
    };
    private IReadOnlyList<string> _items = Array.Empty<string>();
    private int _index;

    public Cycler()
    {
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        SetColumn(_previous, 0);
        SetColumn(_text, 1);
        SetColumn(_next, 2);
        Children.Add(_previous);
        Children.Add(_text);
        Children.Add(_next);
        _previous.Click += (_, _) => Step(-1);
        _next.Click += (_, _) => Step(1);
    }

    internal event Action? Changed;

    internal int Index => _index;

    internal void SetItems(IReadOnlyList<string> items, int index)
    {
        _items = items;
        _index = items.Count == 0 ? 0 : Math.Clamp(index, 0, items.Count - 1);
        var text = items.Count == 0 ? string.Empty : items[_index];
        _text.Text = text;
        ToolTip.SetTip(_text, text);
    }

    private void Step(int delta)
    {
        if (_items.Count < 2) return;
        _index = (_index + delta + _items.Count) % _items.Count;
        SetItems(_items, _index);
        Changed?.Invoke();
    }
}
```

`src/MyScreenRecorder.Linux/Meter.cs` (complete verified file):

```csharp
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Controls.Shapes;

namespace MyScreenRecorder.Linux;

internal sealed class Meter : Border
{
    private const int Steps = 16;
    private readonly ScaleTransform _scale = new(0, 1);

    public Meter()
    {
        BorderBrush = (IBrush)Application.Current!.Resources["FgBrush"]!;
        BorderThickness = new Thickness(2);
        Height = 14;
        Child = new Rectangle
        {
            Fill = (IBrush)Application.Current.Resources["GreenBrush"]!,
            RenderTransform = _scale,
            RenderTransformOrigin = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        };
    }

    internal void SetLevel(double level)
    {
        var clamped = Math.Clamp(level, 0, 1);
        _scale.ScaleX = Math.Ceiling(clamped * Steps) / Steps;
    }
}
```

`src/MyScreenRecorder.Linux/OutputFolderOpener.cs` (complete verified file):

```csharp
using System.Diagnostics;

namespace MyScreenRecorder.Linux;

internal static class OutputFolderOpener
{
    internal static void Open(string folder)
    {
        var start = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
        start.ArgumentList.Add(folder);
        Process.Start(start)?.Dispose();
    }
}
```

`src/MyScreenRecorder.Linux/ConfirmCancelWindow.axaml` (complete verified file):

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        x:Class="MyScreenRecorder.Linux.ConfirmCancelWindow"
        Title="CANCEL RECORDING" Width="480" SizeToContent="Height" CanResize="False"
        WindowStartupLocation="CenterOwner"
        Background="{StaticResource BgBrush}" Foreground="{StaticResource FgBrush}"
        FontFamily="{StaticResource PixelFont}" FontSize="10">
    <StackPanel Margin="12">
        <TextBlock Text="Discard this recording? It will not be saved." TextWrapping="Wrap" LineHeight="16" Margin="0,0,0,12" />
        <UniformGrid Columns="2">
            <Button x:Name="YesButton" Content="YES" Margin="0,0,3,0" Click="Yes_Click" />
            <Button x:Name="NoButton" Grid.Column="1" Content="NO" Margin="3,0,0,0" IsDefault="True" IsCancel="True" Click="No_Click" />
        </UniformGrid>
    </StackPanel>
</Window>
```

`src/MyScreenRecorder.Linux/ConfirmCancelWindow.axaml.cs` (complete verified file):

```csharp
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyScreenRecorder.Linux;

internal partial class ConfirmCancelWindow : Window
{
    public ConfirmCancelWindow()
    {
        InitializeComponent();
        Opened += (_, _) => NoButton.Focus();
    }

    private void Yes_Click(object? sender, RoutedEventArgs e)
    {
        Close(true);
    }

    private void No_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
```

`src/MyScreenRecorder.Linux/CrashWindow.axaml` (complete verified file):

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        x:Class="MyScreenRecorder.Linux.CrashWindow"
        Title="MyScreenRecorder" Width="640" SizeToContent="Height" CanResize="False"
        WindowStartupLocation="CenterOwner"
        Background="{StaticResource BgBrush}" Foreground="{StaticResource FgBrush}"
        FontFamily="{StaticResource PixelFont}" FontSize="10">
    <StackPanel Margin="12">
        <TextBlock x:Name="ErrorText" TextWrapping="Wrap" LineHeight="16" MaxHeight="480" Margin="0,0,0,12" />
        <Button Content="OK" HorizontalAlignment="Right" IsDefault="True" IsCancel="True" Click="Ok_Click" />
    </StackPanel>
</Window>
```

`src/MyScreenRecorder.Linux/CrashWindow.axaml.cs` (complete verified file):

```csharp
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyScreenRecorder.Linux;

internal partial class CrashWindow : Window
{
    public CrashWindow(string text)
    {
        InitializeComponent();
        ErrorText.Text = text;
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
```

`src/MyScreenRecorder.Linux/LinuxCrashHandler.cs` (complete verified file):

```csharp
using System;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Threading;

namespace MyScreenRecorder.Linux;

internal static class LinuxCrashHandler
{
    internal static void Register(Func<Window?> mainWindow)
    {
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            args.Handled = true;
            ShowRecoverable(mainWindow(), Text(args.Exception));
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => ShowFatal(mainWindow, Text(args.ExceptionObject));
    }

    internal static string Text(object? error) => error?.ToString() ?? "Unknown error";

    private static void ShowRecoverable(Window? owner, string text)
    {
        var dialog = new CrashWindow(text);
        if (owner is null)
        {
            dialog.Show();
        }
        else
        {
            _ = dialog.ShowDialog(owner);
        }
    }

    private static void ShowFatal(Func<Window?> mainWindow, string text)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            ShowRecoverable(mainWindow(), text);
            return;
        }

        using var closed = new ManualResetEventSlim();
        try
        {
            Dispatcher.UIThread.Post(() =>
            {
                var dialog = new CrashWindow(text);
                dialog.Closed += (_, _) => closed.Set();
                var owner = mainWindow();
                if (owner is null)
                {
                    dialog.Show();
                }
                else
                {
                    _ = dialog.ShowDialog(owner);
                }
            });
            // A blocked UI thread must not hang the process forever; the runtime exits after the bound.
            closed.Wait(TimeSpan.FromMinutes(2));
        }
        catch
        {
            Console.Error.WriteLine(text);
        }
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/MyScreenRecorder.Platform.Linux.Tests.csproj` (complete verified file):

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
    <ProjectReference Include="..\..\src\MyScreenRecorder.Linux\MyScreenRecorder.Linux.csproj" />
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

`tests/MyScreenRecorder.Platform.Linux.Tests/AvaloniaScreenCatalogTests.cs` (complete verified file):

```csharp
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Avalonia;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class AvaloniaScreenCatalogTests
{
    [Fact]
    public void Dev_machine_screens_are_sorted_numbered_and_form_the_expected_targets()
    {
        var monitors = AvaloniaScreenCatalog.Map(new[]
        {
            (new PixelRect(1920, 0, 2560, 1440), true),
            (new PixelRect(4480, 143, 1920, 1080), false),
            (new PixelRect(0, 116, 1920, 1080), false),
        });

        Assert.Equal(new[]
        {
            new MonitorInfo(1, new Rectangle(0, 116, 1920, 1080), false),
            new MonitorInfo(2, new Rectangle(1920, 0, 2560, 1440), true),
            new MonitorInfo(3, new Rectangle(4480, 143, 1920, 1080), false),
        }, monitors);
        var targets = monitors.Select(CaptureTarget.ForMonitor).Concat(new[] { CaptureTarget.ForAll(monitors) }).ToArray();
        Assert.Equal(new[] { "MON 1 1920x1080", "MON 2 2560x1440", "MON 3 1920x1080", "ALL 6400x1440" }, targets.Select(target => target.Label));
        Assert.Equal(new Rectangle(0, 0, 6400, 1440), targets[^1].Bounds);
    }

    [Fact]
    public void Left_then_top_order_is_stable_and_numbers_are_reassigned()
    {
        var monitors = AvaloniaScreenCatalog.Map(new[]
        {
            (new PixelRect(10, 50, 800, 600), false),
            (new PixelRect(-20, 40, 801, 601), true),
            (new PixelRect(10, 10, 1024, 768), false),
        });

        Assert.Equal(new[] { -20, 10, 10 }, monitors.Select(monitor => monitor.Bounds.X));
        Assert.Equal(new[] { 40, 10, 50 }, monitors.Select(monitor => monitor.Bounds.Y));
        Assert.Equal(new[] { 1, 2, 3 }, monitors.Select(monitor => monitor.Number));
        Assert.Equal(new[] { true, false, false }, monitors.Select(monitor => monitor.IsPrimary));
        Assert.Equal(new Rectangle(-20, 40, 801, 601), monitors[0].Bounds);
    }

    [Fact]
    public void Empty_screen_input_stays_empty_for_the_controller_to_reject()
    {
        Assert.Empty(AvaloniaScreenCatalog.Map(new List<(PixelRect Bounds, bool IsPrimary)>()));
    }

    [Fact]
    public void Pixel_bounds_are_copied_without_scaling_or_even_dimension_adjustment()
    {
        var monitor = Assert.Single(AvaloniaScreenCatalog.Map(new[] { (new PixelRect(-1921, 117, 1919, 1079), false) }));

        Assert.Equal(new Rectangle(-1921, 117, 1919, 1079), monitor.Bounds);
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/LinuxStartupGateTests.cs` (complete verified file):

```csharp
using MyScreenRecorder.Controller;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxStartupGateTests
{
    [Fact]
    public void Capable_X11_with_parent_death_signal_allows_only_a_controller_enabled_start()
    {
        var gate = Gate();

        Assert.True(gate.CanStart(true));
        Assert.False(gate.CanStart(false));
        Assert.Null(gate.StatusOverride);
        Assert.Null(gate.SetprivWarning);
    }

    [Fact]
    public void Wayland_disables_rec_and_has_the_exact_error_status()
    {
        var gate = Gate(SessionKind.Wayland);

        Assert.False(gate.CanStart(true));
        Assert.Equal("ERROR: Wayland session is not supported. Log in with an Xorg (X11) session.", gate.StatusOverride);
        Assert.Equal(StatusSeverity.Error, gate.OverrideSeverity);
    }

    [Fact]
    public void No_display_disables_rec_even_though_the_process_normally_exits_before_composition()
    {
        var gate = Gate(SessionKind.NoDisplay);

        Assert.False(gate.CanStart(true));
        Assert.Equal("ERROR: DISPLAY is not set. MyScreenRecorder needs an Xorg (X11) session.", gate.StatusOverride);
        Assert.Equal(StatusSeverity.Error, gate.OverrideSeverity);
    }

    [Fact]
    public void Capability_error_disables_rec_and_is_not_reworded()
    {
        var gate = Gate(capabilityError: "ERROR: ffmpeg at /opt/ffmpeg lacks x11grab/unix support");

        Assert.False(gate.CanStart(true));
        Assert.Equal("ERROR: ffmpeg at /opt/ffmpeg lacks x11grab/unix support", gate.StatusOverride);
        Assert.Equal(StatusSeverity.Error, gate.OverrideSeverity);
    }

    [Fact]
    public void Capability_query_failure_is_an_error_not_an_unsupported_claim()
    {
        var gate = Gate(capabilityError: "ERROR: ffmpeg -hide_banner -devices exited with code 7");

        Assert.False(gate.CanStart(true));
        Assert.Equal("ERROR: ffmpeg -hide_banner -devices exited with code 7", gate.StatusOverride);
        Assert.DoesNotContain("lacks x11grab/unix support", gate.StatusOverride);
    }

    [Fact]
    public void Missing_parent_death_signal_disables_rec_and_shows_only_the_separate_warning()
    {
        var gate = Gate(parentDeathSignal: false);

        Assert.False(gate.CanStart(true));
        Assert.Null(gate.StatusOverride);
        Assert.Equal("WARNING: setpriv not found; ffmpeg may outlive a crash", gate.SetprivWarning);
    }

    [Fact]
    public void Wayland_status_wins_over_capability_error_and_setpriv_warning_stays_visible()
    {
        var gate = Gate(SessionKind.Wayland, "ERROR: capability", parentDeathSignal: false);

        Assert.Equal(SessionCheck.WaylandMessage, gate.StatusOverride);
        Assert.Equal(LinuxChildProcessLauncher.SetprivMissingWarning, gate.SetprivWarning);
        Assert.False(gate.CanStart(true));
    }

    [Fact]
    public void Capability_error_and_setpriv_warning_are_independent_on_X11()
    {
        var gate = Gate(capabilityError: "ERROR: capability", parentDeathSignal: false);

        Assert.Equal("ERROR: capability", gate.StatusOverride);
        Assert.Equal(LinuxChildProcessLauncher.SetprivMissingWarning, gate.SetprivWarning);
        Assert.False(gate.CanStart(true));
    }

    private static LinuxStartupGate Gate(SessionKind kind = SessionKind.X11, string? capabilityError = null, bool parentDeathSignal = true)
    {
        return new LinuxStartupGate(new SessionCheckResult(kind, kind == SessionKind.Wayland ? SessionCheck.WaylandMessage : null), capabilityError, parentDeathSignal);
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAudioStatusTests.cs` (complete verified file):

```csharp
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxAudioStatusTests
{
    [Fact]
    public void Catalog_error_is_verbatim_and_wins_over_capture_error()
    {
        Assert.Equal(
            "ERROR: pactl not found (install pulseaudio-utils)",
            LinuxAudioStatus.Text("ERROR: pactl not found (install pulseaudio-utils)", "Unknown PulseAudio device id: mic"));
    }

    [Fact]
    public void Per_open_capture_error_is_reported_with_the_error_prefix()
    {
        Assert.Equal("ERROR: Unknown PulseAudio device id: mic", LinuxAudioStatus.Text(null, "Unknown PulseAudio device id: mic"));
    }

    [Fact]
    public void No_catalog_or_capture_error_has_no_audio_status()
    {
        Assert.Null(LinuxAudioStatus.Text(null, null));
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/OutputFolderOpenerTests.cs` (complete verified file):

```csharp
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
```

`tests/MyScreenRecorder.Platform.Linux.Tests/LinuxCrashHandlerTests.cs` (complete verified file):

```csharp
using System;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxCrashHandlerTests
{
    [Fact]
    public void Null_exception_object_uses_the_WPF_fallback_text()
    {
        Assert.Equal("Unknown error", LinuxCrashHandler.Text(null));
    }

    [Fact]
    public void Exception_uses_its_full_ToString_text()
    {
        var error = new InvalidOperationException("crash probe");

        Assert.Equal(error.ToString(), LinuxCrashHandler.Text(error));
        Assert.Contains("crash probe", LinuxCrashHandler.Text(error));
    }

    [Fact]
    public void Non_exception_object_uses_its_ToString_text()
    {
        Assert.Equal("opaque failure", LinuxCrashHandler.Text("opaque failure"));
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs` (complete verified file):

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
public sealed class LinuxAppProcessTests
{
    private const string NoDisplayMessage = "ERROR: DISPLAY is not set. MyScreenRecorder needs an Xorg (X11) session.";
    private const string WindowTitle = "MY SCREEN RECORDER";

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", null, null)]
    [InlineData(null, "wayland", "wayland-0")]
    [InlineData("", "x11", "")]
    public async Task Without_DISPLAY_the_app_prints_the_message_to_stderr_and_exits_with_1(string? display, string? sessionType, string? waylandDisplay)
    {
        var start = CreateStartInfo(environment =>
        {
            Set(environment, "DISPLAY", display);
            Set(environment, "XDG_SESSION_TYPE", sessionType);
            Set(environment, "WAYLAND_DISPLAY", waylandDisplay);
        });

        await AssertExitsWithNoDisplayMessageAsync(start);
    }

    [Fact]
    public async Task Without_DISPLAY_the_app_exits_with_1_even_when_Avalonia_cannot_be_loaded()
    {
        var copy = Path.Combine(Path.GetTempPath(), "msr-no-avalonia-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyFiles(AppDirectory(), copy);
            var removed = Directory.GetFiles(copy, "Avalonia*.dll");
            Assert.NotEmpty(removed);
            foreach (var file in removed)
            {
                File.Delete(file);
            }

            var start = CreateStartInfo(environment => Set(environment, "DISPLAY", null), copy);

            await AssertExitsWithNoDisplayMessageAsync(start);
        }
        finally
        {
            if (Directory.Exists(copy))
            {
                Directory.Delete(copy, recursive: true);
            }
        }
    }

    private static async Task AssertExitsWithNoDisplayMessageAsync(ProcessStartInfo start)
    {
        using var process = Process.Start(start)!;
        bool exited;
        Task<string> stderr;
        Task<string> stdout;
        try
        {
            stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            exited = process.WaitForExit(TimeSpan.FromSeconds(30));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }

        Assert.True(exited, "the app did not exit within 30 s");
        Assert.Equal(1, process.ExitCode);
        Assert.Equal(NoDisplayMessage + "\n", await stderr);
        Assert.Equal(string.Empty, await stdout);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wayland")]
    public async Task On_an_X11_display_the_app_opens_a_window_titled_MY_SCREEN_RECORDER(string? sessionType)
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");

        var start = CreateStartInfo(environment =>
        {
            Set(environment, "XDG_SESSION_TYPE", sessionType);
            Set(environment, "WAYLAND_DISPLAY", null);
        });
        using var process = Process.Start(start)!;
        try
        {
            var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            var deadline = DateTime.UtcNow.AddSeconds(30);
            var found = false;
            while (!found && DateTime.UtcNow < deadline && !process.HasExited)
            {
                found = await XwininfoFindsAsync(WindowTitle);
                if (!found)
                {
                    await Task.Delay(250, TestContext.Current.CancellationToken);
                }
            }

            Assert.True(found, "no window titled '" + WindowTitle + "' appeared; app exited=" + process.HasExited + " stderr=" + (process.HasExited ? await stderr : "<running>"));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            process.WaitForExit();
        }
    }

    [Fact]
    public async Task Unreachable_DISPLAY_prints_the_exact_error_and_exits_with_1()
    {
        var start = CreateStartInfo(environment => Set(environment, "DISPLAY", ":99"));
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var exited = process.WaitForExit(TimeSpan.FromSeconds(30));
        try
        {
            Assert.True(exited, "the app did not exit within 30 s");
            Assert.Equal(1, process.ExitCode);
            Assert.Equal("ERROR: Could not open DISPLAY ':99'. MyScreenRecorder needs a reachable Xorg (X11) session.\n", await stderr);
            Assert.Equal(string.Empty, await stdout);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }
    }

    [Fact]
    public async Task X11_window_is_full_size_starts_two_idle_default_captures_and_closes_cleanly()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless(OnPath("xprop"), "needs xprop on PATH");
        Assert.SkipUnless(OnPath("wmctrl"), "needs wmctrl on PATH");
        Assert.SkipUnless(OnPath("pactl"), "needs pactl 16 or later on PATH with --format=json");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var home = Directory.CreateTempSubdirectory("msr-app-ready-");
        var config = Path.Combine(home.FullName, ".config");
        Directory.CreateDirectory(config);
        Directory.CreateDirectory(Path.Combine(home.FullName, "Videos"));
        var start = CreateStartInfo(environment =>
        {
            Set(environment, "HOME", home.FullName);
            Set(environment, "XDG_CONFIG_HOME", config);
            Set(environment, "XDG_SESSION_TYPE", "x11");
            Set(environment, "WAYLAND_DISPLAY", null);
        });
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            var window = await WaitForOwnWindow(process.Id);
            Assert.Equal(640, window.Width);
            Assert.Equal(340, window.Height);
            Assert.Equal(1, SpawnThreadCount(process.Id));
            Assert.False(File.Exists(Path.Combine(config, "MyScreenRecorder", "settings.json")), "startup must not save settings");
            var expectedSources = await DefaultCaptureSources();
            var actualSources = await WaitForAppCaptureSources(process.Id, expectedSources.Count);
            Assert.Equal(expectedSources, actualSources);

            var closed = await RunToolAsync("wmctrl", "-i", "-c", window.Id);
            Assert.Equal(0, closed.ExitCode);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal(0, process.ExitCode);
            Assert.Equal(string.Empty, await stdout);
            Assert.Equal(string.Empty, await stderr);
            await WaitForNoAppCaptureSources();
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
            home.Delete(recursive: true);
        }
    }

    private static string AppDirectory()
    {
        return typeof(LinuxAppProcessTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "LinuxAppDirectory").Value!;
    }

    private static void CopyFiles(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
    }

    private static ProcessStartInfo CreateStartInfo(Action<IDictionary<string, string?>> edit, string? directory = null)
    {
        directory ??= AppDirectory();
        var executable = Path.Combine(directory, "MyScreenRecorder");
        Assert.True(File.Exists(executable), "the Linux app is not built: " + executable);

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        var dotnetRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        start.Environment.Remove("DOTNET_ROOT_X64");
        start.Environment["DOTNET_ROOT"] = dotnetRoot;
        edit(start.Environment);
        return start;
    }

    private static void Set(IDictionary<string, string?> environment, string name, string? value)
    {
        if (value is null)
        {
            environment.Remove(name);
        }
        else
        {
            environment[name] = value;
        }
    }

    private static async Task<(string Id, int Width, int Height)> WaitForOwnWindow(int pid)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var result = await RunXwininfoAsync("-name", WindowTitle);
            if (result.ExitCode == 0 && result.Output.Contains("Map State: IsViewable", StringComparison.Ordinal))
            {
                var id = result.Output.Split('\n').Single(line => line.Contains("Window id:", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries)[3];
                var owner = await RunToolAsync("xprop", "-id", id, "_NET_WM_PID");
                if (owner.ExitCode == 0 && owner.Output.Trim().EndsWith("= " + pid, StringComparison.Ordinal))
                {
                    return (id, ReadDimension(result.Output, "Width:"), ReadDimension(result.Output, "Height:"));
                }
            }
            await Task.Delay(250, TestContext.Current.CancellationToken);
        }
        throw new TimeoutException("no viewable main window owned by PID " + pid + " appeared within 30 s");
    }

    private static int ReadDimension(string output, string name)
    {
        var line = output.Split('\n').Single(line => line.TrimStart().StartsWith(name, StringComparison.Ordinal));
        return int.Parse(line.Split(':')[1].Trim(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<HashSet<int>> DefaultCaptureSources()
    {
        var defaultSource = (await RunToolAsync("pactl", "get-default-source")).Output.Trim();
        var defaultSink = (await RunToolAsync("pactl", "get-default-sink")).Output.Trim();
        var sinks = await RunToolAsync("pactl", "--format=json", "list", "sinks");
        Assert.Equal(0, sinks.ExitCode);
        string? monitor;
        using (var document = JsonDocument.Parse(sinks.Output))
        {
            monitor = document.RootElement.EnumerateArray()
                .Where(sink => sink.GetProperty("name").GetString() == defaultSink)
                .Select(sink => sink.GetProperty("monitor_source").GetString())
                .SingleOrDefault();
        }
        Assert.NotNull(monitor);
        var sources = await RunToolAsync("pactl", "--format=json", "list", "sources");
        Assert.Equal(0, sources.ExitCode);
        using var sourcesDocument = JsonDocument.Parse(sources.Output);
        return sourcesDocument.RootElement.EnumerateArray()
            .Where(source => source.GetProperty("name").GetString() == defaultSource || source.GetProperty("name").GetString() == monitor)
            .Select(source => source.GetProperty("index").GetInt32())
            .ToHashSet();
    }

    private static async Task<HashSet<int>> WaitForAppCaptureSources(int pid, int expectedCount)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        HashSet<int> sources = new();
        while (DateTime.UtcNow < deadline)
        {
            sources = await AppCaptureSources();
            if (sources.Count == expectedCount)
            {
                return sources;
            }
            Assert.False(Process.GetProcessById(pid).HasExited, "the app exited before its idle captures appeared");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        return sources;
    }

    private static async Task<HashSet<int>> AppCaptureSources()
    {
        var result = await RunToolAsync("pactl", "--format=json", "list", "source-outputs");
        Assert.Equal(0, result.ExitCode);
        using var document = JsonDocument.Parse(result.Output);
        return document.RootElement.EnumerateArray()
            .Where(output => output.GetProperty("properties").TryGetProperty("application.name", out var name) && name.GetString() == "MyScreenRecorder")
            .Select(output => output.GetProperty("source").GetInt32())
            .ToHashSet();
    }

    private static int SpawnThreadCount(int pid)
    {
        // Linux comm is limited to 15 bytes, so the launcher's msr-process-spawn name is truncated.
        return Directory.GetDirectories($"/proc/{pid}/task")
            .Count(directory => File.ReadAllText(Path.Combine(directory, "comm")).Trim() == "msr-process-spa");
    }

    private static async Task WaitForNoAppCaptureSources()
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        HashSet<int> sources;
        do
        {
            sources = await AppCaptureSources();
            if (sources.Count == 0)
            {
                return;
            }
            await Task.Delay(100, TestContext.Current.CancellationToken);
        } while (DateTime.UtcNow < deadline);
        Assert.Empty(sources);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunToolAsync(string fileName, params string[] arguments)
    {
        var start = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        start.Environment["LC_ALL"] = "C";
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        await Task.WhenAll(output, error);
        return (process.ExitCode, output.Result, error.Result);
    }

    internal static bool OnPath(string name)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Any(d => File.Exists(Path.Combine(d, name)));
    }

    private static async Task<bool> XwininfoFindsAsync(string title)
    {
        var (exitCode, output) = await RunXwininfoAsync("-name", title);
        return exitCode == 0 && output.Contains("Map State: IsViewable", StringComparison.Ordinal);
    }

    internal static async Task<(int ExitCode, string Output)> RunXwininfoAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo("xwininfo") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var process = Process.Start(start)!;
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(output, error);
            return (process.ExitCode, await output);
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            return (-1, string.Empty);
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
}
```


### File Structure Requirements

- CREATE `src/MyScreenRecorder.Linux/AvaloniaScreenCatalog.cs`, `LinuxStartupGate.cs`, `LinuxAudioStatus.cs`, `Cycler.cs`, `Meter.cs`, `OutputFolderOpener.cs`, `ConfirmCancelWindow.axaml`, `ConfirmCancelWindow.axaml.cs`, `CrashWindow.axaml`, `CrashWindow.axaml.cs`, `LinuxCrashHandler.cs`
- UPDATE `src/MyScreenRecorder.Linux/Program.cs`, `App.axaml`, `App.axaml.cs`, `MainWindow.axaml`, `MainWindow.axaml.cs`, `MyScreenRecorder.Linux.csproj`
- CREATE `tests/MyScreenRecorder.Platform.Linux.Tests/AvaloniaScreenCatalogTests.cs`, `LinuxStartupGateTests.cs`, `LinuxAudioStatusTests.cs`, `OutputFolderOpenerTests.cs`, `LinuxCrashHandlerTests.cs`
- UPDATE `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs`, `MyScreenRecorder.Platform.Linux.Tests.csproj`
- UPDATE `CLAUDE.md`, `docs/planning/linux-build-architecture.md`, `docs/planning/epics-linux-build.md`, `docs/implementation/sprint-status.yaml`, and this story
- NOT changed: `src/MyScreenRecorder/**`, `src/MyScreenRecorder.Core/**`, `tests/MyScreenRecorder.Core.Tests/**`, `src/MyScreenRecorder.Platform.Linux/**`, `tests/MyScreenRecorder.Platform.Linux.TestHost/**`, `MyScreenRecorder.sln`, `README.md`, `build.ps1`, `.github/**`, `global.json`, `.gitignore`

### Testing Requirements

Sources: **controller** = Core `RecorderController` and 1-4's accepted contract; **architecture** = named §5 section; **epic** = L1–L10/FR/NFR; **probe** = Probe log below; **story** = a policy fixed here after the user's OQ answer. Expected values are not copied from current output where another owner exists.

#### Group S — `AvaloniaScreenCatalogTests` (4; non-Integration)

| # | Input | Expected | Source |
|---|---|---|---|
| S1 | Avalonia-order `(1920,0,2560×1440)` primary, `(4480,143,1920×1080)`, `(0,116,1920×1080)` | exact MonitorInfo records 1/2/3 in Left order; four AC1 labels; ALL `(0,0,6400×1440)` | architecture §4/§5.6; xrandr probe 3; CaptureTarget owner |
| S2 | `(10,50,800×600)`, `(-20,40,801×601)` primary, `(10,10,1024×768)` | Left then Top `(-20,40),(10,10),(10,50)`; renumber 1/2/3; primary retained; odd bounds unchanged | architecture §4; story tie fixture |
| S3 | empty input | empty list; controller, not catalog, rejects zero monitors | 1-4 zero-monitor contract |
| S4 | `(-1921,117,1919×1079)` | identical Rectangle, no scaling/even adjustment | architecture §5.5/§5.6; SegmentWriter/CaptureTarget ownership |

#### Group G — `LinuxStartupGateTests` (8; non-Integration)

| # | Input | Expected | Source |
|---|---|---|---|
| G1 | X11/capable/parent-death, controller true then false | true then false; no override/warning | controller CanStart + OQ1 |
| G2 | Wayland | false; exact D1 text/Error | D1, 2-1 hand-off |
| G3 | NoDisplay | false; exact no-display text/Error (defensive pure case; production exits earlier) | D1, 2-1 |
| G4 | `ERROR: ffmpeg at /opt/ffmpeg lacks x11grab/unix support` | false; text verbatim/Error | 2-3 exact message + OQ1 |
| G5 | `ERROR: ffmpeg -hide_banner -devices exited with code 7` | false; same query error, never "lacks" claim | 2-3 OQ3 + story |
| G6 | X11/capable/no parent-death | false; null override; exact SetprivMissingWarning | §5.1 + OQ1 |
| G7 | Wayland + capability error + no parent-death | Wayland wins main status; warning remains; false | story precedence |
| G8 | X11 + capability error + no parent-death | capability main status and warning independent; false | story precedence |

#### Group A — `LinuxAudioStatusTests` (3; non-Integration)

| # | Input | Expected | Source |
|---|---|---|---|
| A1 | catalog pactl error + unknown-id capture error | catalog text verbatim and wins | 2-4 sticky LastError hand-off |
| A2 | null catalog + `Unknown PulseAudio device id: mic` | `ERROR: Unknown PulseAudio device id: mic` | per-Open reporting hand-off |
| A3 | both null | null, no audio status | existing healthy state |

#### Group O — `OutputFolderOpenerTests` (3; non-Integration; ProcessEnvironmentCollection)

| # | Input | Expected | Source |
|---|---|---|---|
| O1 | fake xdg-open logs argc/argv; folder contains spaces and quotes | one argument exactly equal to input; direct Process.Start, no launcher | §5.12; probe 11 |
| O2 | fake opener writes started, sleeps 2 s, writes done/stderr, exits 7 | Open returns in <1 s; both markers appear; late failure is not observed/reworded | OQ4; WPF parity |
| O3 | PATH has no xdg-open | `Win32Exception` mentions xdg-open and reaches view catch | BCL Process.Start probe; §5.12 |

#### Group C — `LinuxCrashHandlerTests` (3; non-Integration)

| # | Input | Expected | Source |
|---|---|---|---|
| C1 | null exception object | `Unknown error` | WPF App.xaml.cs fallback |
| C2 | `InvalidOperationException("crash probe")` | exact `Exception.ToString()`, including type/message/stack | WPF + §5.12 |
| C3 | non-Exception object `opaque failure` | its `ToString()` | AppDomain.ExceptionObject is object |

#### Group P — additions to `LinuxAppProcessTests` (2 Integration; class total 9)

| # | Child environment/action | Expected | Source |
|---|---|---|---|
| P1 | `DISPLAY=:99` | within 30 s exit 1; stderr exactly OQ3 text + newline; stdout empty | OQ3; live probe 12 |
| P2 | live X11, redirected HOME/config, definite X11; needs xwininfo/xprop/wmctrl/pactl | owned viewable 640×340 window; one `msr-process-spa`; no settings file at startup; exactly the default source and default sink monitor capture ids; close via owned XID exits 0 with empty stdout/stderr; captures disappear | D5/FR6; 2-2 one launcher; probes 4/8 |

#### Guard checks (each mutation on a copy must compile and fail for the stated reason)

Automated planning driver: `/tmp/opencode/3-1-planning/run_guards.py`; logs `guards/logs/`. All 18 mutants compiled and were killed; no survivors. G01 was initially invalid (CS0411 from removing OrderBy) and was corrected to a constant key; G18 initially survived because bare `sleep` was unavailable in the fake PATH, was corrected to `/bin/sleep 2`, and then failed after 2.025 s for the intended elapsed reason. Actual failure excerpts are in `guards/logs/results.json` and per-id logs.

| # | Mutation | Required killer/evidence |
|---|---|---|
| G01 | catalog: replace `OrderBy(X)` with a constant key | S1 exact monitor/target order fails |
| G02 | catalog: remove `ThenBy(Y)` | S2 tie order fails |
| G03 | catalog: number from `index` | S1 numbers fail |
| G04 | catalog: force even bounds | S4 odd physical bounds fail |
| G05 | gate: remove X11 condition | G2 Wayland can start |
| G06 | gate: remove capability-null condition | G4/G5 can start |
| G07 | gate: remove parent-death condition | G6 can start |
| G08 | gate: remove controllerCanStart | G1 false case starts |
| G09 | gate: Wayland branch returns CapabilityError | G2 exact D1 status and G7 precedence fail |
| G10 | gate: SetprivWarning always null | G6/G7/G8 warning assertions fail |
| G11 | opener: replace ArgumentList with raw Arguments string | O1 no longer passes one verbatim argument |
| G12 | crash text: change Unknown error | C1 exact fallback fails |
| G13 | crash text: Exception.Message instead of ToString | C2 full-text assertion fails |
| G14 | audio status: capture error wins over catalog | A1 precedence fails |
| G15 | audio status: remove ERROR prefix | A2 exact text fails |
| G16 | Program: make unreachable-display filter never match | P1 exits 134/other instead of exact exit 1/text |
| G17 | MainWindow: create a second launcher | P2 SpawnThreadCount expected 1 sees 2 |
| G18 | opener: wait for process exit | O2 takes about 2 s and fails the <1 s start-only assertion |

Manual/guard-probe rows (run on a copy; these are not claimed as xunit kills):

| # | Mutation/probe | Required observation |
|---|---|---|
| M01 | REC click uses only `Controls.RecEnabled` | Wayland/no-setpriv/capability negative probes start ffmpeg, proving the live gate check is needed; restore immediately |
| M02 | omit `CheckCapabilities` | fake unsupported ffmpeg reaches a recording invocation instead of stopping after devices |
| M03 | hide SetprivStatusText | no-setpriv screenshot loses yellow warning while pure G10 still passes |
| M04 | remove meter tick or timer start | L2 meters stop changing although idle source-outputs remain |
| M05 | make YES focused/default instead of NO | Enter on cancel dialog discards rather than preserves the recording |
| M06 | remove close veto/PrepareCloseAsync | L7 closes without the finalized saved file |
| M07 | remove crash registration | dispatcher/background probes produce no CrashWindow |
| M08 | mark dispatcher exception unhandled | recoverable dispatcher probe terminates instead of returning to main window |
| M09 | use modeless fatal dialog | background fatal probe can interact with main REC before acknowledgement; use modal as reference |
| M10 | change status brush lookup back to Window.Resources | READY/SAVED text becomes invisible; screenshot catches it despite unit gate tests passing |

#### Required negative live probes (planning commands/results in Probe log; rerun after implementation)

| Probe | Setup | Expected |
|---|---|---|
| Wayland | definite `XDG_SESSION_TYPE=wayland`, DISPLAY live, click REC area | exact red D1 message, green title hidden, dim REC, no ffmpeg |
| No setpriv | child PATH is an empty rooted temp dir, click REC area | exact yellow warning, red pactl error allowed, dim REC, no ffmpeg |
| Capability | copied app dir with fake beside-app ffmpeg listing no x11grab; log argv | exactly one `-hide_banner -devices`; exact `<path>` unsupported status; no recording invocation |
| Unreachable DISPLAY | `DISPLAY=:99` | P1 exact stderr/exit 1/empty stdout |
| Crash | on a copy only, post a dispatcher throw and start a raw throwing background Thread; separately fault a Task and force GC | dispatcher dialog/recovery; fatal dialog then exit 134; UnobservedTaskException is not claimed as handled; restore hooks |
| Settings | owned XID clicks on all five cyclers, isolated HOME | exact AC1 JSON values and restart restoration, no startup save |

### Previous Story Intelligence (1-4, 2-1, 2-2, 2-3, 2-4, epic-2 retro)

- 1-4 owns every selection/command/control/status/meter rule. It deliberately has no timer, preview, dialog, OPEN process or OS gate. Catch zero monitors; use UI-thread marshal; `PrepareCloseAsync` retains the start-pending residual. Do not show RecordingSession LastError in a different color or fix its stale-message quirks here.
- 2-1's `StartAvalonia` split keeps no-DISPLAY independent of Avalonia assemblies. Its Wayland hand-off says show the message in the new status line and disable REC. Its unreachable-display residual is decided by OQ3. Font fallback remains Avalonia default sans, not the next comma-list family.
- 2-2 hands one launcher, SetprivMissingWarning, the OS attribute, shell PID/`Kill(true)`, no Process reuse after failed wrapped Start, and the process-group/cgroup residual (5-9). ProcessExit fallback is not crash cleanup.
- 2-3 hands one locator, rooted paths/ArgumentList, capability once only after Resolve, exact messages and no new timeout. The csproj beside-app ffmpeg copy item is already present and must remain. Real media Integration tests are serialized; MKV stream duration uses tags where MP4 has stream.duration.
- 2-4 hands one catalog/factory, defaults/lists from catalog, sticky LastError, per-Open membership and its post-Open residual, and the DataAvailable-stop prohibition. Its fixtures include runtime `combined`; do not hard-code the live UI list into the pure catalog tests.
- Epic-2 retro: dynamically enumerate Integration classes (already present); serialize media tests; probe prose claims; keep fixtures and expectations from the same source; red-step compiler codes are recorded, never guessed; untestable guards need an input or a user decision, not silent retention.
- The deferred 2-3 Windows smoke remains an Epic-2 action item. This story does not alter, waive or claim it.

### Git Intelligence Summary

- `origin/main` = `dbd0c2b` Merge PR #9 (2-4), with `ca153de` its story commit. Prior: `8b2626d` PR #8 (2-3), `0b0e368` PR #7 (2-2), `4cf04a1` PR #6 (2-1 QA), PR #5 skeleton and PR #4 controller. Epic 3 is unblocked.
- Working branch at planning is `main`, clean except the two named closure edits and the untracked epic-2 retro. No source diff exists. Planning did not create a branch or commit.
- The Linux app's last change was 2-3's conditioned ffmpeg copy item; 2-1 owns Program/App/skeleton, 2-2 owns launcher contracts, 2-4 owns audio. No later commit changed Core controller or WPF MainWindow.
- Baseline measured from the planning copy: Debug 0/0; solution non-Integration 431; Linux 142 incl. 13 Integration and Linux non-Integration 129; Core 302. Expected final deltas are +21 non-Integration and +2 Integration.

### Latest Stack Information

- Mint 22.3, X11 Cinnamon/Muffin, kernel 6.8/glibc 2.39; .NET SDK 10.0.403/runtime 10.0.14 in `~/.dotnet`; `net10.0` and `linux-x64`.
- Avalonia/Avalonia.Desktop/Themes.Simple 12.1.4; xunit.v3 4.0.2 on MTP; NAudio.Core 2.2.1. No new dependency.
- Pinned BtbN `n9.0.2-39-g7adfbe40dc` ffmpeg/ffprobe in `tools/linux/`; util-linux setpriv 2.39.3 with dash `/bin/sh`; XDG runtime `/run/user/1000`.
- PulseAudio on PipeWire 1.0.5, pactl 16.1, libpulse-simple 16.1; BEHRINGER UMC204HD defaults plus runtime `combined` devices.
- Test-only desktop tools: xwininfo, xprop, wmctrl, xrandr, pactl. xdg-open 1.1.3 is an app runtime dependency already assigned to 4-1 documentation. Python/Pillow/Python-Xlib were planning-probe conveniences only and are not test or product requirements.

### Probe log (everything under `/tmp/opencode/3-1-planning`; repo untouched)

1. **Baseline/environment.** Copy made without bin/obj/.git/tools; `tools` symlinked. `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet --version` → 10.0.403. `xrandr --listmonitors` → three monitors with the AC1 geometry. Debug `--no-incremental` → 0/0. Solution non-Integration → 431/0/0; Linux non-Integration → 129/0/0. Logs `probes/baseline-*.txt`.
2. **Skeleton live window.** Start built apphost under `DOTNET_ROOT=/home/timmy/.dotnet DISPLAY=:0`; poll `xwininfo -name 'MY SCREEN RECORDER'`. Own `_NET_WM_PID` matched. Result: XID `0x700000f`, 640×52, `Map State: IsViewable`, centered `(2880,706)`, min=max 640×52, stderr 0 bytes. Screenshot `skeleton-screen.png`; killed only the started PID.
3. **Screens vs xrandr.** A temporary print inside the scratch catalog (removed afterwards) returned `SCALING 1920,0,2560,1440 1 primary=True`; `SCALING 4480,143,1920,1080 1 primary=False`; `SCALING 0,116,1920,1080 1 primary=False`. Sorted output exactly `SCREEN 1 {X=0,Y=116,...}`, `SCREEN 2 {X=1920,Y=0,...} primary=True`, `SCREEN 3 {X=4480,Y=143,...}`. This is probe evidence for S1, not a shipped log.
4. **Reference ready window and idle audio.** Isolated HOME, normal X11: 640×340 at `(2880,562)`, no stderr, no settings file. `pactl --format=json list source-outputs` contained exactly two entries with `properties."application.name" = MyScreenRecorder`, source indices 64 (default source) and 63 (default sink monitor). Screenshot `reference-app-screen.png`/crop shows MON 1, 720P, UMC204HD mic/speaker, AAC 256K and enabled REC. Final automated P2 repeats these assertions.
5. **Settings round-trip.** Owned-XID XTest clicks (planning Python-Xlib) changed all five controls. `$HOME/.config/MyScreenRecorder/settings.json` was exactly `{TargetKind:"Monitor", MonitorNumber:2, MicId:null, SpeakerId:"Recording.monitor", VideoQuality:"P1080", AudioQuality:"Wav"}` in the repository's indented JSON form. Restart retained the file and selections; initial startup created only Pulse's cookie, not settings. No real HOME was used.
6. **Real record/pause/resume/stop.** Isolated HOME, owned XID: REC 5 s → PAUSE 3 s → RESUME 5 s → STOP. `REC_2026-12-04_15-51-43.mp4`, 661386 bytes, clean decode, no `.parts`, no ffmpeg after close. ffprobe: H264 1280×720/AAC; `format.duration=11.087`; video `duration=11.066000`, audio `duration=10.674833` (difference 0.391167 s). Screenshot has green `SAVED: REC_2026-12-04_15-51-43.mp4`. Clap audibility was not simulated and remains L3 manual.
7. **Cancel.** First CANCEL dialog was owned by app PID; Enter (focused default No) closed it and ffmpeg continued. Second CANCEL → YES removed ffmpeg, left no `REC_*`, removed the timestamped parts dir and displayed `CANCELED: recording discarded`. Screenshots `cancel-dialog-default.png`, `cancel-after-yes.png`.
8. **Close while recording.** REC 3 s then `wmctrl -i -c <owned-XID>`: process exited after finalize; `REC_2026-12-04_15-53-09.mp4`, 208297 bytes, ffprobe format duration 3.553 s; no ffmpeg and empty stderr. This is the automated behavior behind L7; the user still runs the visible step.
9. **SIGKILL while recording.** `kill -9` of the started apphost after a real REC: within 1 s no ffmpeg. `.parts/.../seg_000.mkv` grew to 223173 bytes and decoded cleanly; ffprobe video DURATION 3.934 s, audio DURATION 3.605 s, H264 1280×720/AAC. No final concat was expected.
10. **Wayland/setpriv/capability gates.** Wayland window 640×336, exact red D1, dim REC, click produced no ffmpeg. Empty-PATH child showed yellow setpriv warning + red pactl error, dim REC, click at the actual disabled button produced no ffmpeg. Fake beside-app ffmpeg without x11grab logged only `-hide_banner -devices`; exact full-path unsupported text appeared and no capture invocation followed. Screenshots `gate-*.png`, `capability-gate.png`.
11. **xdg-open.** `xdg-open /tmp/.../definitely-no-such-folder` → exit 4 and `gio: file:///...: Error when getting information ... No such file or directory`. Unknown `XDG_CURRENT_DESKTOP=MSR-Unsupported` still opened Nemo for the scratch folder and returned 0; that new XID was closed. Fake opener → exit 7, stderr `fake open error: /tmp/.../open folder`. A second fake wrote `started`, ran `/bin/sleep 2` (absolute because PATH holds only the fake directory), then wrote `done`/exited 7; `OutputFolderOpener.Open` returned in <1 s and both markers appeared. O1/O2/O3 pin the composition's actual start-only behavior.
12. **DISPLAY failures.** Built apphost `DISPLAY=:99` → exit 1, stdout 0, stderr exactly `ERROR: Could not open DISPLAY ':99'. MyScreenRecorder needs a reachable Xorg (X11) session.`; unset and empty DISPLAY retained 2-1's exact text/exit 1. P1 automates the first case.
13. **Crash events.** Temporary planning-only hooks, removed before final verification: dispatcher `Post` throw opened `MyScreenRecorder` error dialog, app remained alive and closed normally with empty stderr; raw background Thread throw opened a modal full-text dialog, a REC click while it was open started no ffmpeg, and after close the app exited 134 with normal unhandled-exception stderr; faulted Task + GC printed `UNOBSERVED unobserved crash probe` through the temporary listener, no crash dialog and app stayed alive. Screenshots `crash-*.png`. No `MSR_CRASH_PROBE` remains in source.
14. **Reference tests.** New non-Integration groups passed 21/21, Linux non-Integration 150/150, app-process class 9/9, full Linux 165/165 with 0 skipped. Final logs: `final-solution-nonintegration-latest.txt` 452/0/0, `reference-linux-nonintegration-final-candidate.txt` 150/0/0, `final-linux-full-no-build-latest.txt` 165/0/0, `final-integration-only-latest.txt` 15/0/0, `final-core.txt` 302/0/0. `final-build-debug-complete.txt` and `final-build-release-complete.txt` are each 0/0. Integration media tests were never run concurrently with the guard driver's process-level media cases.
15. **Guard driver.** G01–G18 all compiled and were killed; no survivors. G01 and G18 required harness corrections (constant OrderBy key; absolute `/bin/sleep 2`) recorded in error log 743/745. `guards/logs/results.json` has each exit/failure. The unmutated copy is rebuilt with `--no-incremental` because a timestamp-preserving restore made the first incremental run reuse a mutant DLL; the successful no-build verification is `probes/guard-unmutated-full-no-build.txt`.
16. **Not claimed as planning-verified.** The user's eyes/ears must cover L1 label presentation, L2 audible meter motion, L3 both claps and audible mic/system content, L4 ALL, L6 WAV, L9 actual file-manager destination and the final L10 visual restoration. L4/L6 have Core/pipeline owners but were not separately recorded during planning. No Windows runtime behavior was tested.

### Out of scope

- Live preview and its CPU bound (3-2/L11); region selector (3-3/L12); monitor badges and region borders (3-4/L13). No placeholder preview, REGION button or overlay manager is added.
- `build.sh`, tarball, README dependency/install instructions, ffmpeg download automation, release workflow (4-1/4-2); Windows UI adoption (5-1); Windows runtime smoke beyond the existing deferred 2-3 item.
- `org.freedesktop.FileManager1.ShowItems` last-file selection (5-3); startup orphan sweep (5-2); `setsid`/process-group residual (5-9); .NET 11 KillOnParentExit (5-7); Wayland capture; hot-plug monitor/device-list refresh; libpulse introspection (5-5).
- Changing Core/controller failure quirks, Settings.Save's swallowed I/O errors, RecordingSession LastError colors, the launcher's signal model, capability timeouts, or adding TaskScheduler fatal handling. If an OQ answer requires one, re-scope explicitly with the user.
- Cross-distro/ARM64 support and packaging smoke. The only runtime target probed is this Mint X11 machine.

### References

- [Source: `docs/planning/epics-linux-build.md` — §1 FR1–FR4/FR6/FR8/NFR2/NFR4; §2; §3; §5 L1–L10; §6 stories 1-4, 2-1–2-4, 3-1 and hand-offs to 3-2/3-3/3-4/4-1; §7]
- [Source: `docs/planning/linux-build-architecture.md` — §2 D1/D3/D5–D10; §3.2/§3.3; §4; §5.1–§5.6; §5.10–§5.12]
- [Source: `docs/implementation/1-4-recorder-controller.md`; `2-1-linux-projects-skeleton.md`; `2-2-linux-process-launcher.md`; `2-3-ffmpeg-on-linux.md`; `2-4-pulseaudio-capture.md`; `epic-2-retro-2026-12-04.md`]
- [Source: Core `Controller/RecorderController.cs`, `ControlState.cs`, `StatusLine.cs`, `OverlayMode.cs`; `Audio/AudioEngine.cs`, `AudioSource.cs`; `Recording/RecordingSession.cs`, `IRecordingSession.cs`, `SegmentWriter.cs`, `FfmpegLocator.cs`, `ScreenGrab.cs`, `X11Grab.cs`, `Quality.cs`; `Settings.cs`, `AppPaths.cs`; `Capture/CaptureTarget.cs`, `MonitorInfo.cs`; `Platform/*` at `dbd0c2b`]
- [Source: WPF `MainWindow.xaml(.cs)`, `App.xaml.cs`, `Cycler.cs`, `Meter.cs`, `Theme.xaml`, `Platform/Windows/*` at `dbd0c2b`]
- [Source: Linux `Program.cs`, `App.axaml(.cs)`, `MainWindow.axaml(.cs)`, csproj; Platform.Linux `LinuxChildProcessLauncher.cs`, `LinuxFfmpeg.cs`, `PactlDeviceCatalog.cs`, `PulseSimpleCaptureFactory.cs`, `PulseSimpleCapture.cs`, `SessionCheck.cs`, `UnixSocketPipeFactory.cs`; Linux test project and `LinuxAppProcessTests.cs`, `IntegrationCollection*.cs`, `ProcessEnvironmentCollection.cs`, `LinuxChildProcessLauncherTests.cs`]

## Dev Agent Record

### Agent Model Used

- Implementation model/branch: DeepSeek V4.1 Flash (`opencode-go/deepseek-v4.1-flash`), branch `feat/linux-3-1-linux-main-window`, created `--no-track` from `origin/main` at `dbd0c2b`; `git config branch.feat/linux-3-1-linux-main-window.merge` prints nothing.
- OQ answers and dates: OQ1–OQ4 decided by the user on 2026-12-04, all four recommendations accepted (recorded in the Decision Record).
- Baseline and final command outputs: baseline (before edits) Debug `--no-incremental` 0/0; solution non-Integration 431/0/0; Linux full 142/0/0 (13 Integration, 0 skipped); Linux non-Integration 129/0/0; Core 302/0/0. Final: Debug and Release `--no-incremental` 0/0; solution non-Integration 452/0/0 three times; Linux full 165/0/0 three times with 0 skipped; Integration-only 15/0/0; Linux non-Integration 150/0/0; Core 302/0/0.

### Debug Log References

- Red step compiler output (actual, app helpers held back): `1 Error(s)`, `CS0246: The type or namespace name 'LinuxStartupGate' could not be found (are you missing a using directive or an assembly reference?)` in `LinuxStartupGateTests.cs(90,20)`. The compiler reported that single missing-type error; no code other than the observed one was assumed. Log `/tmp/opencode/3-1-red-step.txt`.
- Green builds/test counts and three-run logs: `/tmp/opencode/3-1-build1.txt` (Debug 0/0), `/tmp/opencode/3-1-build-release.txt` (Release 0/0), `/tmp/opencode/3-1-solution-{1,2,3}.txt` (452/0/0 each), `/tmp/opencode/3-1-linux-full-{1,2,3}.txt` (165/0/0 each, 0 skipped), `/tmp/opencode/3-1-integration-only.txt` (15/0/0). Linux non-Integration 150/0/0 and Core 302/0/0 were also observed on the implementation.
- Guard/mutant logs and each killing failure: `/tmp/opencode/3-1-guards/run_guards.py`, `/tmp/opencode/3-1-guards/driver-output.txt`, `/tmp/opencode/3-1-guards/logs/results.json` and `G01..G18.log`. All 18 mutants compiled and were killed; the pristine copy after a forced rebuild ran 165/0/0. Killing evidence: G01 `Assert.Equal Collections differ` (S1 order), G02 `[40, 50, 10]` vs `[40, 10, 50]` (S2), G03 numbers `0/1/2` vs `1/2/3` (S1), G04 `Width=1918,Height=1078` vs `1919/1079` (S4), G05–G08 `Assert.False` expected False got True, G09 `"ERROR: capability"`/null vs the Wayland text, G10 warning expected text got null, G11 `"5"` vs `"1"` (O1), G12 `"Unknown"` vs `"Unknown error"` (C1), G13 `"crash probe"` vs full `ToString()` (C2), G14 capture text wins (A1), G15 missing `ERROR:` prefix (A2), G16 exit 134 vs 1 (P1), G17 spawn threads 2 vs 1 (P2), G18 `Open waited 00:00:02.0015448 for xdg-open` (O2). Manual probes M01–M10 reproduced on the copy (`/tmp/opencode/3-1-guards/m/`): M01 gate removed → Wayland REC started ffmpeg; M02 `CheckCapabilities` omitted → recording invocation reached the fake unsupported ffmpeg; M03 warning line hidden while G10 passed 8/8; M04 meter tick removed → both meters flat with 2 idle captures; M05 YES focused/default → Enter discarded (ffmpeg 1→0, no `REC_*`); M06 close veto removed → no finalized file, only `.parts/<stamp>/seg_000.mkv`; M07 registration removed → no `CrashWindow` and both crash probes aborted; M08 `Handled=false` → dispatcher probe exited 134; M09 modeless fatal → REC click behind the dialog started ffmpeg (modal reference blocked it); M10 `Window.Resources` brush → READY invisible. Reference crash probes: dispatcher dialog handled and app survived to a clean exit 0; thread fatal modal blocked REC and exited 134 after acknowledgement; unobserved task printed `UNOBSERVED unobserved crash probe`, showed no dialog and the app stayed alive.
- Negative probes/screenshots and isolated-HOME smoke evidence: `/tmp/opencode/3-1-smoke/negative/` (Wayland 640×336 red D1/hidden title/dim REC/no ffmpeg; no-setpriv yellow warning + red pactl error/dim REC/no ffmpeg; fake beside-app ffmpeg with only `-hide_banner -devices` logged and the exact unsupported status; `DISPLAY=:99` exit 1, empty stdout, exact stderr). `/tmp/opencode/3-1-smoke/evidence/` (ready window 640×340, MON 1/720P/BEHRINGER/AAC 256K/READY, two idle captures sources 64 and 63, one spawn thread, no settings file, clean exit 0; record-active `* REC 00:00:01 0.0 MB 720P / AAC 256K`; record-stopped green `SAVED: REC_2026-12-04_17-05-46.mp4`). Live REC 5 s → PAUSE 3 s → RESUME 5 s → STOP: 606496-byte H264 1280×720 file, video 11.066000 s / audio 10.674833 s (audio ≥ video − 0.8 s), no ffmpeg left. Live CANCEL: Enter on the default No left ffmpeg running; the second CANCEL → YES removed ffmpeg, left no `REC_*`, removed the timestamped `.parts` directory and showed `CANCELED: recording discarded`. Live close during REC: the app saved `REC_2026-12-04_17-45-15.mp4` (video 3.066 s / audio 2.836833 s / format 3.087 s) and exited with no ffmpeg. Live `kill -9` during REC: no ffmpeg within 1 s, the retained `.parts/<stamp>/seg_000.mkv` had format duration 3.067 s, H264 1280×720/AAC, and decoded cleanly (exit 0). The empty `.parts` parent remains because Core deletes only `.parts/<stamp>` (`RecordingSession.FinalizeAsync` line 410), matching AC3's wording.
- User L1–L10 evidence table:

| Item | UTC | Command/action | File/measurement/observation | Result |
|---|---|---|---|---|
| L1–L10 | 2026-12-04 | user-run on the dev machine (live X11/PulseAudio, real UI) | the user reported the whole table as passed ("считаем что все прошло нормально"); no failures named | pass |

### Completion Notes List

- The implementation follows the Contract Guardrail verbatim; no product code deviates from the reference. All 11 app files and 5 test groups were created, the 6 app files and 2 test files updated, and the app csproj gained `SupportedOSPlatform("linux")` + `InternalsVisibleTo` while keeping the package/font/ffmpeg items.
- Red step: the compiler reported only `CS0246` for `LinuxStartupGate` (1 error) with the helpers held back; this is the observed red, not a prescribed code.
- The only documentation observation is the empty `.parts` parent directory after a successful finalize. Core deletes `.parts/<stamp>` (`RecordingSession.FinalizeAsync` line 410), which is exactly AC3's "removes `.parts/<stamp>`"; the planning probe's "no `.parts`" is prose shorthand. No normative section changes.
- Normative sections updated for the implemented outcome: `CLAUDE.md` (Linux app paragraph and test bullets), architecture §5.1/§5.5/§5.6/§5.12 plus the 2026-12-04 amendment note, epics §6 story 3-1 (Delivered + hand-offs to 3-2/3-3/3-4/4-1), and the tracker line `3-1-linux-main-window: review`.
- Windows smoke: not applicable to this diff (no Core/WPF file); the deferred 2-3 smoke remains open and unclaimed.
- Linux smoke: required and pending until every L1–L10 row above is complete. The story stays `review` until the user's evidence and the orchestrator's review cycle.
- Commit/push/PR: none; all work is uncommitted as required.

### Review Findings

**Doc claims check** (fresh subagent, 780 listed items, 2026-12-04; probes in its own copy: both builds 0/0, Linux 165/165 live, solution 452/452, all 24 Guardrail fences byte-identical, G16 reproduced): **zero false claims.** One partial fixed: architecture :19 and §5.1's "xdg-open is the only process caller outside the launcher" ignored the `PactlDeviceCatalog`'s own direct `pactl` starts (2-4 design) — both lines now say "the only direct `Process.Start` in the Linux app project", with the catalog named. ~330 behaviour-bearing claim groups held (counts, window sizes, exit codes, dialogs, gates, settings, test rows); the crash-path claims are scoped to the background fatal case, which matches the code; window-height claims are environment-scoped (640×340 clean X11, 640×336 Wayland, 640×384 no-setpriv) and reproduced. Unverifiable (prior-probe externals, untouched by this diff): the font-fallback visual claim, the .NET host/`ProcessExit` facts, the recorded xdg-open/gio probe outputs.

**Pre-handover review** (fresh subagent, four lenses, 2026-12-04; probes in its own copy: 165/165 live, 452/452, six live UI probes including a real recording, cancel, close-during-REC, corrupt settings, bogus device id): **no product-code defect in the decided behaviour.** Findings and outcomes: (1) test robustness fixed — P1 now clears `WAYLAND_DISPLAY` and sets `XDG_SESSION_TYPE=x11` like its siblings (a Wayland login would otherwise classify the child as Wayland); (2) test robustness fixed — the idle-captures wait now tolerates a vanished PID (`GetProcessById` throwing `ArgumentException` instead of a clear assertion); (3) **user decision 2026-12-04: the background fatal dialog wait is bounded at two minutes** (`closed.Wait(TimeSpan.FromMinutes(2))` in `LinuxCrashHandler.cs` — a blocked UI thread can no longer hang the process forever; the decided "modal until acknowledged, then exit" holds for the normal case); the bound is a crash-path safety valve with no automated test (a two-minute test would slow the suite) — recorded here as an accepted untested branch; (4) informational: a UI-thread-raised `AppDomain.UnhandledException` takes the `CheckAccess` fire-and-forget branch — AC5 claims only the background fatal case, so this is a known non-decided edge, not a defect. Observations without action: `LinuxStartupGate`'s unreachable "startup failed" fallback; status-override scoping to Idle; the empty `.parts` parent after finalize/cancel (Core deletes only the stamp dir — the author's Completion Note stands). Unverifiable: the crash paths live (the shipped app has no crash hook by design; the author's probes and M07–M09 stand), Escape on the cancel dialog (Enter→NO verified live), and a crash arriving after the main window closed.

- Guard survivors: none (18/18 compiled and killed). The M01–M10 manual probes were reproduced on the copy and each failed for its stated reason.
- AC7 boundary check: the forbidden-path `git diff --stat` prints nothing; the only new comment is the 15-byte `comm` truncation reason in `LinuxAppProcessTests.cs`.
- Epic §3 DoD walk: (1) AC1–AC5 and AC7 have the tests/probes above; AC6: the user ran L1–L10 on the dev machine and reported success 2026-12-04 (blanket attestation; no failures named) — the story moves to `done` at the PR merge; (2) Debug/Release 0 errors and no new warnings; (3) solution non-Integration and the full Linux project pass on the dev machine; (4) every new guard was removed on a copy and its test failed for that reason (G01–G18), and M01–M10 reproduced; (5) comments reviewed — only the 15-byte `comm` comment; (6) `CLAUDE.md` updated where facts changed (README unaffected); (7) Windows smoke not marked for this story; (8) Linux smoke passed per the user's 2026-12-04 report; (9) nothing committed/pushed/staged.

### File List

- CREATE `src/MyScreenRecorder.Linux/AvaloniaScreenCatalog.cs`, `LinuxStartupGate.cs`, `LinuxAudioStatus.cs`, `Cycler.cs`, `Meter.cs`, `OutputFolderOpener.cs`, `ConfirmCancelWindow.axaml`, `ConfirmCancelWindow.axaml.cs`, `CrashWindow.axaml`, `CrashWindow.axaml.cs`, `LinuxCrashHandler.cs`
- UPDATE `src/MyScreenRecorder.Linux/Program.cs`, `App.axaml`, `App.axaml.cs`, `MainWindow.axaml`, `MainWindow.axaml.cs`, `MyScreenRecorder.Linux.csproj`
- CREATE `tests/MyScreenRecorder.Platform.Linux.Tests/AvaloniaScreenCatalogTests.cs`, `LinuxStartupGateTests.cs`, `LinuxAudioStatusTests.cs`, `OutputFolderOpenerTests.cs`, `LinuxCrashHandlerTests.cs`
- UPDATE `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs`, `MyScreenRecorder.Platform.Linux.Tests.csproj`
- UPDATE `CLAUDE.md`, `docs/planning/linux-build-architecture.md`, `docs/planning/epics-linux-build.md`, `docs/implementation/sprint-status.yaml`, and this story.
- PRESERVED pre-existing closure edits (not absorbed or reverted): `docs/implementation/2-4-pulseaudio-capture.md` (Status + Change Log) and the untracked `docs/implementation/epic-2-retro-2026-12-04.md`; `docs/implementation/sprint-status.yaml` carries both the epic-2 closure lines and the 3-1 line.
- NOT changed (verified by the empty AC7 diff): `src/MyScreenRecorder/**`, `src/MyScreenRecorder.Core/**`, `tests/MyScreenRecorder.Core.Tests/**`, `src/MyScreenRecorder.Platform.Linux/**`, `tests/MyScreenRecorder.Platform.Linux.TestHost/**`, `MyScreenRecorder.sln`, `README.md`, `build.ps1`, `.github/**`, `global.json`, `.gitignore`.

## Change Log

- 2026-12-04: Story drafted from Epic 2's merged baseline `dbd0c2b`. Seven ACs and seven tasks sharpen story 3-1 without preview/region/overlays. A complete Avalonia reference was built and exercised in `/tmp/opencode/3-1-planning/repo`: live screens/settings/record/pause/resume/stop/cancel/close/SIGKILL/gates/xdg-open/crash probes; 21 new non-Integration tests and 2 new Integration cases. Expected totals: solution non-Integration 452, Linux non-Integration 150, Linux full 165 incl. 15 Integration, Core 302. OQ1–OQ4 remain blocking user decisions; their recommendations are the compiled reference. Planning error-log entries 732–749 recorded and fixed. Final verification: Debug and Release builds 0/0; solution non-Integration 452/0/0; Linux full 165/0/0 incl. 15 Integration and Linux non-Integration 150; Integration-only 15/0/0; Core 302/0/0. All 18 guard mutants killed and the unmutated guard copy passed 165/165. G01/G18 harness issues, a timestamp-stale restore and an invalid direct `dotnet test --no-incremental` attempt were corrected and logged (through entry 749), not counted as product failures. `doc-claims-check` and four-lens `pre-handover-review` were self-passes because nested subagents are unavailable; their outcomes are in `claims-review.md` and `pre-handover-review.md`.
- 2026-12-04: Open Questions OQ1–OQ4 answered by the user (all four recommendations): the fallback launcher disables REC; the two-event crash UX (dispatcher dialog handled, fatal AppDomain modal then exit, unobserved tasks not fatal); the unreachable-DISPLAY check with the exact stderr text and exit 1; WPF-parity start-only `xdg-open` handling. The Open Questions section is removed; the REC-rule and related Decision Record entries are user decisions.
- 2026-12-04: Implementation complete and moved to `review`. Branch `feat/linux-3-1-linux-main-window` from `dbd0c2b`. Red step recorded CS0246 (`LinuxStartupGate` missing). Final verification: Debug and Release `--no-incremental` 0/0; solution non-Integration 452/0/0 three times; Linux full 165/0/0 three times (0 skipped); Integration-only 15/0/0; Linux non-Integration 150/0/0; Core 302/0/0; forbidden-path diff empty; only the 15-byte `comm` comment added. All 18 automated guard mutants G01–G18 compiled and were killed, and M01–M10 were reproduced on the copy. Live dev-machine probes: ready window 640×340 with two idle captures and one spawn thread; REC/PAUSE/RESUME/STOP produced a clean H264/AAC file (video 11.066 s, audio 10.675 s); Wayland, no-setpriv, capability and unreachable-DISPLAY probes matched their exact texts. The user's L1–L10 smoke and the orchestrator's review skills remain the closure gates; nothing was staged, committed, pushed or opened.
- 2026-12-04: Orchestrator review cycle: doc-claims (780 items) found zero false claims and one fixed wording partial (the xdg-open/PactlDeviceCatalog "only process caller" sentence in the architecture, two places); pre-handover (four lenses) found no product-code defect and produced two test-robustness fixes (P1's environment isolation; the idle-captures wait tolerating a vanished PID) and one user-decided change (the background fatal dialog wait bounded at two minutes in `LinuxCrashHandler.cs`, its untested-branch reason recorded). The story and the crash-handler Contract Guardrail fence were updated together. Status stays `review` pending the user's L1–L10 smoke.
- 2026-12-04: The user ran the Linux smoke L1–L10 on the dev machine and reported success (blanket attestation, no failures named); the AC6 evidence row and the DoD walk record it. Status follows the PR merge to `done`.
- 2026-12-04: Status done: PR #10 merged into `main` (`5057c36`).
