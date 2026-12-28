# Epics: Linux (X11) build

Architecture, decisions (D1–D11) and verified facts: `docs/planning/linux-build-architecture.md`. Read it before any story. Tracker: `docs/implementation/sprint-status.yaml`.

## 1. Requirements

| ID | Requirement |
|---|---|
| FR1 | On an X11 session a Linux user records one monitor, all monitors, or a drawn region into `REC_yyyy-MM-dd_HH-mm-ss.mp4` (`.mkv` when audio is WAV) in `~/Videos/MyScreenRecorder`. |
| FR2 | Microphone and speaker (the monitor of an output sink) are each selectable or `NONE` and are mixed into the recording. |
| FR3 | PAUSE/RESUME any number of times into one output file; STOP finalizes; CANCEL discards after a Yes/No confirmation (default No). |
| FR4 | Quality options are the same as on Windows: video 480P/720P/1080P (never upscaled), audio AAC 128K / AAC 256K / WAV. |
| FR5 | Live preview of the selected source in the main window. |
| FR6 | Mic and speaker level meters move while idle and while recording. |
| FR7 | Overlays: monitor-number badges while idle; while recording/paused a REGION target, a red/yellow border outside the captured rectangle. Neither appears in the recorded video. |
| FR8 | Settings persist in `~/.config/MyScreenRecorder/settings.json`; OPEN opens the output folder. |
| FR9 | On a Wayland session the app shows the D1 message and disables REC; without `DISPLAY` it prints the message to stderr and exits with code 1. |
| FR10 | One `v*` tag publishes `MyScreenRecorder.exe` and `MyScreenRecorder-linux-x64.tar.gz` on one GitHub Release. |
| NFR1 | Windows behaviour is unchanged by Epics 1 and 4 (Windows smoke checklist, §4). |
| NFR2 | No ffmpeg process outlives the app: normal close, crash, or `kill -9` of the app. |
| NFR3 | Per segment, the audio track ends no more than 0.4 s before the video track (`ffprobe` stream durations). |
| NFR4 | Core and Linux platform code have unit tests that run on Linux; CI runs them. |
| NFR5 | The Linux ffmpeg is pinned to a tag and verified by sha256. |
| NFR6 | Preview costs ≤ 10 % of one core for a 2560×1440 monitor on the dev machine. |

## 2. Working rules (every story)

- **Prerequisites on the dev machine:** .NET 10 SDK installed for the user (it is not installed system-wide today; ask the user how they want it installed before installing anything), X11 session, PipeWire/PulseAudio. For integration tests and running from source: `tools/linux/ffmpeg` and `tools/linux/ffprobe` (created by `build.sh` from story 4.1; before that, ask the user for an ffmpeg to use).
- **Branch:** one branch per story, created from the current `origin/main` after the previous story is merged: `git fetch origin && git switch -c feat/linux-<story-key> --no-track origin/main`, then check that `git config branch.feat/linux-<story-key>.merge` prints nothing. If the previous story is not merged yet, stop and ask.
- **Nothing is committed, pushed, or opened as a PR without the user's explicit permission.** The user's global agent rules (commit delegation, error log, comment check, test rules) apply in full.
- **Language and conventions:** C# with `ImplicitUsings` disabled (explicit `using`s) and `Nullable` enabled; keep namespaces of moved files; move files with `git mv`. Comments/docstrings per D7.
- **When reality differs from the plan** (a file, symbol, version, or behaviour is not as written): stop and ask the user. Do not choose an alternative silently.
- **Docs:** update `CLAUDE.md` (and `README.md` where user-facing) in the same story when a command, path, project, or architecture fact changes.

## 3. Definition of Done (every story)

1. Every AC passes, with the evidence the story names (test name, command output, or smoke item).
2. `dotnet build MyScreenRecorder.sln -c Debug`: 0 errors, no new warnings.
3. `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"`: all pass. Linux platform/UI stories also run `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` (integration included) on the dev machine.
4. Each new negative test was run once against a copy of the code with its guard removed and failed for the guard's reason.
5. Comments: `git diff -U0 | grep -E '^\+\s*(//|///)'` reviewed against D7; restating comments removed.
6. `CLAUDE.md`/`README.md` updated where facts changed.
7. Stories marked *Windows smoke*: the user ran §4 on real Windows and reported a pass; the result is recorded in the story's Dev Agent Record.
8. Stories marked *Linux smoke*: the listed §5 items pass on the dev machine.
9. Nothing committed/pushed without the user's permission.

## 4. Windows smoke checklist (run by the user)

Build with `.\build.ps1` and run `dist\MyScreenRecorder.exe` on a machine where `ffmpeg.exe` is **not** on `PATH` and not beside the exe.

| # | Step | Expected |
|---|---|---|
| W1 | Start the app | Status `READY` (not `ERROR: ffmpeg not found`); preview shows monitor 1; badges on every monitor |
| W2 | Pick a mic and a speaker; speak; play a sound | Both meters move |
| W3 | REC 5 s, clap in the last second → PAUSE 3 s → RESUME 5 s, clap in the last second → STOP | `SAVED: REC_*.mp4`; the file plays ~10 s; voice and system sound audible; **both claps audible** (D8 tail check) |
| W4 | REGION: draw a region → REC 3 s → STOP | Video has the region's size; neither border nor badge is in the video |
| W5 | Source ALL → REC 3 s → STOP | File plays |
| W6 | REC → CANCEL → Yes | `CANCELED: recording discarded`; no new file; `.parts\<stamp>` removed |
| W7 | Audio WAV → REC 3 s → STOP | Output is `.mkv` |
| W8 | REC → close the window | File saved; no `ffmpeg.exe` left in Task Manager |
| W9 | Restart the app | Source, mic, speaker, qualities restored |

If W3's claps are missing, report it: it opens backlog story 5-8, it does not block the story.

## 5. Linux smoke checklist (run on the dev machine)

Run `dotnet run --project src/MyScreenRecorder.Linux` (or `dist/linux/MyScreenRecorder` after 4.1) on X11.

| # | Step | Expected |
|---|---|---|
| L1 | Start | Status `READY`; sources `MON 1 1920x1080`, `MON 2 2560x1440`, `MON 3 1920x1080`, `ALL 6400x1440` (dev machine layout) |
| L2 | Speak; play a sound | Mic and speaker meters move |
| L3 | REC 5 s, clap in the last second → PAUSE 3 s → RESUME 5 s, clap in the last second → STOP | `SAVED: REC_*.mp4` in `~/Videos/MyScreenRecorder`; plays; both claps audible; `ffprobe` audio duration ≥ video duration − 0.8 s |
| L4 | ALL → REC 3 s → STOP | File plays |
| L5 | REC → CANCEL → Yes | No file; `.parts/<stamp>` removed |
| L6 | Audio WAV → REC 3 s → STOP | `.mkv` |
| L7 | REC → close the window | File saved; `pgrep -a ffmpeg` prints nothing |
| L8 | REC → `kill -9 <app pid>` | Within 1 s `pgrep -a ffmpeg` prints nothing; the current `seg_NNN.mkv` in `.parts` plays |
| L9 | OPEN | File manager shows `~/Videos/MyScreenRecorder` |
| L10 | Restart | Settings restored |
| L11 | Preview (from 3.2) | Preview follows the selected source; `top` shows the preview ffmpeg ≤ 10 % CPU on MON 2 |
| L12 | REGION (from 3.3). Select 640×360 at 720P, record for about 3 s and press STOP. | The video is 640×360 and shows the selected area without the drawing layer from the first frame. |
| L13 | Overlays (from 3.4) | Badges while idle, gone before the first frame; region border outside the rectangle; neither in the video; clicks pass through badges and border |

## 6. Epics and stories

Story keys are `<epic>-<story>-<slug>`; each story is one PR.

### Epic 1: Shared Core (Windows behaviour unchanged)

**1-1 Core and test projects; move platform-neutral types** — *Windows smoke* — FR4, NFR1, NFR4
- Adds `MyScreenRecorder.sln`, `global.json`, `src/MyScreenRecorder.Core`, `tests/MyScreenRecorder.Core.Tests`; `EnableWindowsTargeting` in the WPF project; moves `Quality` (dead members removed), `Settings` (+ `AppPaths`), `CaptureTarget`, `MonitorInfo`, `StereoDownmixSampleProvider`, `AudioDeviceInfo` to Core.
- AC1 **Solution builds on Linux.** Given the .NET 10 SDK on Linux, when `dotnet build MyScreenRecorder.sln -c Debug` runs, then all projects build with 0 errors, the WPF project included.
- AC2 **Tests run.** When `dotnet test --solution MyScreenRecorder.sln` runs, then the Core tests run and pass.
- AC3 **Union replaces VirtualScreen.** Given monitors (0,116,1920×1080), (1920,0,2560×1440), (4480,143,1920×1080), when `CaptureTarget.ForAll(monitors)` is called, then bounds are (0,0,6400×1440) and the label is `ALL 6400x1440`.
- AC4 **Old settings still load.** Given a settings.json in the current format, when it is loaded, then every field is read; given corrupt JSON, then defaults are returned.
- AC5 **Windows unchanged.** The user's Windows smoke checklist passes.

**1-2 Recording pipeline into Core behind process/grab/pipe seams** — *Windows smoke* — NFR1, NFR2 — needs 1-1, 1-3
- Adds `IChildProcessLauncher`, `IAudioPipe(Factory)`, `ScreenGrab`/`GdiGrab`/`X11Grab`, `FfmpegLocatorOptions`; extends `PlatformServices` (created in 1-3 with `AudioCaptures`, `AudioDevices`) with the launcher, pipe factory, grab and ffmpeg options; moves `SegmentWriter`, `RecordingSession`, `FfmpegLocator` to Core; `AppPaths.OutputFolder`; Windows implementations (`JobObjectProcessLauncher`, `WindowsNamedPipeFactory`) in `src/MyScreenRecorder/Platform/Windows/`.
- AC1 **Byte-identical Windows args.** Given the Windows seams, when a segment's start info is built (with audio and without), then the argument list and environment equal today's (`SegmentWriter.BuildStartInfo` at commit `b6259ee`).
- AC2 **X11 args.** Given `X11Grab(":0")`, bounds (1920,0,2560×1440), P720, AAC 256K, then the arguments are the x11grab input from the architecture §4, the `unix:` audio input, the `Quality` args, and `-x264-params sliced-threads=1`.
- AC3 **Embedded ffmpeg found.** Given `FfmpegLocatorOptions` with the WPF assembly, when `PATH` has no ffmpeg and none is beside the exe, then the embedded resource is extracted and returned (Windows smoke W1).
- AC4 **PATH split.** Given `PATH` built with `Path.PathSeparator` containing a directory with the executable, then the locator returns it.
- AC5 **Windows unchanged.** Windows smoke passes.

**1-3 Audio capture seam** — *Windows smoke* — FR2, FR6, NFR1 — needs 1-1; done before 1-2 (decided 2026-11-02: SegmentWriter needs AudioEngine in Core)
- Adds `IAudioCapture`, `IAudioCaptureFactory`, `IAudioDeviceCatalog`; `AudioSource` becomes platform-neutral over `IAudioCapture`; `AudioEngine` moves to Core; `WasapiAudioCapture`, `MmDeviceCatalog` in the WPF project.
- AC1 **Peaks.** Given a fake capture delivering float32, 16-, 24-, and 32-bit PCM buffers with a known maximum, then `Peak` equals that maximum (±1e-4) and drops to 0 300 ms after the last data.
- AC2 **Armed buffering.** Given a source that is not armed, when data arrives, then nothing is buffered; when armed, then it is.
- AC3 **Wall-clock pump.** Given no sources delivering data, when a segment runs ~1 s, then the pipe receives silence for the elapsed time (±10 %).
- AC4 **Windows unchanged.** Windows smoke passes.

**1-4 RecorderController** — NFR4 — *no Windows smoke (no WPF file changes)* — needs 1-2, 1-3
- Adds `IScreenCatalog` and `RecorderController` (Core): targets (monitors, ALL, region), device lists with `NONE`, initial selection rules from settings/first run/defaults, settings save mapping, start/pause/resume/stop/cancel, button enablement, status text with a severity enum, overlay state. Also adds `IRecordingSession` (implemented by `RecordingSession`, so the controller is testable with a fake) and `OverlayMode` (named to avoid a clash with the WPF `OverlayState`); `IScreenCatalog` is a controller constructor parameter, not a `PlatformServices` member. Logic is taken from `MainWindow.xaml.cs`; the WPF `MainWindow` is not changed.
- AC1 **Initial selection.** First run → default devices selected; later runs → saved ids; unknown saved id → `NONE`; saved target `All` → ALL; unknown monitor number → primary.
- AC2 **Status texts** match today's strings: `READY`, `SAVING...`, `* REC  hh:mm:ss  N.N MB  <quality>`, `|| PAUSED  …`, `SAVED: <file>`, `CANCELED: recording discarded`, `ERROR: …`.
- AC3 **Enablement** per state equals `MainWindow.UpdateUi` today.
- AC4 **Badges hidden before capture.** When REC is pressed, then the overlay state becomes non-idle before `RecordingSession.StartAsync` is called (architecture §5.8).

### Epic 2: Linux platform services

**2-1 Linux projects skeleton and session check** — FR9 — needs 1-1
- Adds `src/MyScreenRecorder.Platform.Linux`, `src/MyScreenRecorder.Linux` (Avalonia 12.1.4 window with theme colours and pixel font), `tests/MyScreenRecorder.Platform.Linux.Tests`, `SessionCheck`.
- AC1 Given `XDG_SESSION_TYPE=wayland` (or `WAYLAND_DISPLAY` set), then the window shows the D1 message.
- AC2 Given `DISPLAY` unset, when the app starts, then stderr has the message and the exit code is 1.
- AC3 Given an X11 session, then the window opens with title `MY SCREEN RECORDER`.

**2-2 Linux process launcher** — NFR2 — needs 1-2, 2-1
- `LinuxChildProcessLauncher` (architecture §5.1). `Start` throws only when the process did not start; once it has started, wrapper/registration failures are handled inside the launcher, never thrown (hand-off from story 1-2: `SegmentWriter` does not kill a process whose `Start` threw).
- AC1 Given a child started through the launcher from a `Task.Run` continuation, when 30 s pass, then the child is alive (Integration).
- AC2 Given a child ffmpeg recording through the launcher, when the test host is killed with `SIGKILL`, then the child is gone within 1 s and its MKV is valid (Integration).
- AC3 Given no `setpriv` with `--pdeathsig` (injected probe result), then processes start unwrapped and are killed on `ProcessExit`.

**2-3 ffmpeg on Linux: locator, x11grab, Unix-socket audio** — FR1, NFR3 — needs 2-2
- `UnixSocketPipeFactory`, Linux `FfmpegLocatorOptions`, capability check (architecture §5.4, §5.5). First probe `-i :0+1920,0` (display without screen number) with the pinned BtbN ffmpeg; if it fails, stop and ask (hand-off from story 1-2). Keep Linux `FfmpegLocatorOptions.ResourceAssembly = null`: the moved embedded-extraction path sets no execute bit. Hand-off from story 2-2: `LinuxChildProcessLauncher.Start` throws `ArgumentException` for a non-rooted `FileName`, and `FfmpegLocator` returns a relative path for a relative `PATH` entry; skip such entries or make the result absolute (a Core `FfmpegLocator` change: it needs the Windows smoke). Also from story 2-2 (decided 2026-11-20): write the launcher precondition into the `IChildProcessLauncher` docstring (Core) and architecture §4: callers pass a rooted `FileName`, arguments through `ArgumentList` (no `Arguments` string) and `UseShellExecute = false`; `LinuxChildProcessLauncher` throws `ArgumentException` otherwise. And fix the latent `ETXTBSY` race in `tests/MyScreenRecorder.Core.Tests/FakeFfmpeg.cs` (the fake is written by the test process and executed at once; a child forked meanwhile by a parallel test holds the write handle; story 2-2's fakes are copied by a `cp` child for that reason).
- AC1 Socket path rules: rooted under `XDG_RUNTIME_DIR`; fallback when unset/missing/longer than 107 bytes.
- AC2 Given a 3 s sine pumped through `AudioEngine` into a real segment, then the MKV has video and audio and audio ≥ video − 0.4 s (Integration).
- AC3 Given an ffmpeg without x11grab (fake `-devices` output), then the check fails with the §5.5 message.
- Open questions answered by the user on 2026-11-28 (story 2.3 Decision Record): a matching relative `PATH` result is absolutized (`Path.GetFullPath`, inside the existing `try`), not skipped; a relative existing `XDG_RUNTIME_DIR` also uses the non-rooted `CoreFxPipe_` fallback; a failed capability query (launcher exception or nonzero exit) is unknown, not "unsupported": it propagates, and nonzero exits throw the exact `InvalidOperationException`s, with no added timeout; the AC2 real-segment test extends the existing test host with a `segment` mode rather than adding a project or running in the xunit process.
- D6's beside-the-app delivery is implemented here: the Linux app csproj carries one conditioned `None` item (`Link="ffmpeg"`, `CopyToOutputDirectory="PreserveNewest"`, `ExcludeFromSingleFile="true"`), and the probe showed Debug output and single-file publish each contain an executable byte-identical ffmpeg while no ffprobe is shipped (G24 without `ExcludeFromSingleFile` embeds the 173.5 MB file into a 116.3 MB single file; G25 without the copy item leaves no output ffmpeg).
- Hand-off to 3-1: create one `FfmpegLocator(LinuxFfmpeg.LocatorOptions)` shared with the controller/session and one launcher, and call `CheckCapabilities(path, launcher)` once, only when `Resolve()` returned a path; a null path keeps the existing `ERROR: ffmpeg not found` path and does not call the helper. Every capability child goes through the launcher. A non-null result is the exact status text, but returning a string does not itself change `RecorderController.CanStart`, so 3-1 must implement the status/REC gate explicitly or stop and ask before a Core controller contract change.
- Tracker: story 2.3 moves to `review` after implementation verification, never to `done` before the user's Windows smoke (AC6). The story added AC4 (Linux locator options, relative-`PATH` absolutize, beside-app ffmpeg), AC5 (launcher interface precondition and the Core fake's `ETXTBSY` fix) and AC7 (files, builds, counts, boundaries) to the three epic criteria.

**2-4 PulseAudio capture and device catalog** — FR2, FR6 — needs 1-3, 2-1
- `PulseSimpleCapture`, `PactlDeviceCatalog` (architecture §5.2, §5.3).
- AC1 Given captured `pactl --format=json` output of the dev machine (fixture), then inputs exclude monitors and outputs carry `<sink>.monitor` ids.
- AC2 Given an id not in the catalog, when opening, then it throws (no silent fallback).
- AC3 Given the default source and the default sink monitor, when capturing 1 s, then data arrives within 100 ms and the format is float32/48 kHz/2 ch (Integration).
- Delivered: public `PulseSimpleCaptureFactory` and `PactlDeviceCatalog`, internal `PulseSimpleCapture`/`PulseSimpleNative` in Platform.Linux; no Core or Linux-app change. AC1 is asserted over four committed dev-machine fixtures (2 inputs, 4 outputs after the runtime `combined` sink appeared; see the story's 2026-12-04 Decision Record entry), AC2 with the exact `Unknown PulseAudio device id: <id>` message and a per-`Open` catalog lookup, AC3 by an Integration theory (default source and default sink monitor, 2 cases). Test groups: `PactlDeviceCatalogTests` 25, `PactlProcessTests` 2, `PulseSimpleCaptureTests` 13, `PulseSimpleCaptureFactoryTests` 6, `PulseSimpleCaptureIntegrationTests` 2; `IntegrationCollectionTests` now enumerates Integration classes by reflection.
- Hand-off to 3-1: construct one `PactlDeviceCatalog` and one `PulseSimpleCaptureFactory` at startup (the factory takes the catalog); read the mic/speaker device lists and their defaults from that catalog; surface the catalog's `LastError` (`ERROR: pactl not found (install pulseaudio-utils)`) as the mic/speaker status text; the factory checks membership on every `Open`, so an id that disappears between the list refresh and the `Open` call throws `Unknown PulseAudio device id: <id>` (report it; never fall back to another device). A device removed after `Open` but before `Start` still records the default device — a residual inherent to the `Open`/`Start` seam that 3-1's list refresh only shrinks (pre-handover review 2026-12-04); never stop a capture from a `DataAvailable` handler (the capture then cannot restart — the story's Trap 4 records it). `loopback` is ignored: the speaker id is already a monitor source.
- Tracker: 2-4 moves to `review` after implementation verification and to `done` after the orchestrator's review cycle; no Windows smoke is needed because no Core/WPF file changes.

### Epic 3: Linux UI

**3-1 Main window: record end to end** — FR1–FR4, FR6, FR8 — *Linux smoke L1–L10* — needs 1-4, 2-2, 2-3, 2-4
- Avalonia main window wired to `RecorderController`, `AvaloniaScreenCatalog`, cyclers, meters, buttons, cancel dialog, OPEN, crash handler, capability/session/setpriv messages. No preview, region, or overlays yet.
- Hand-off from story 2-2: create exactly one `LinuxChildProcessLauncher.Create()` at startup (after `SessionCheck`) and pass it as `PlatformServices.ProcessLauncher`; show `LinuxChildProcessLauncher.SetprivMissingWarning` when `UsesParentDeathSignal` is false; add the csproj `AssemblyAttribute` `SupportedOSPlatform("linux")` (or an `OperatingSystem.IsLinux()` guard) to the Linux app before the first call (CA1416). A wrapped `Start` whose `Process.Start` fails leaves the `StartInfo` rewritten (setpriv and the shim arguments) and its `Win32Exception` names the setpriv path: never reuse that `Process` (accepted in 2-2, 2026-11-20).
- Delivered (2026-12-04, implementation verified; tracker `review`): one `MainWindow(Session)` composes one launcher, catalog, factory, socket factory, `X11Grab`, locator, `AudioEngine`, `RecordingSession` and `RecorderController`; `LinuxStartupGate` applies the OQ1 REC rule in the renderer and the REC click; `LinuxAudioStatus`, `ConfirmCancelWindow`, `CrashWindow`/`LinuxCrashHandler`, `OutputFolderOpener` and `AvaloniaScreenCatalog` are in place; the unreachable-`DISPLAY` check exits 1 with the OQ3 text; REC/PAUSE/RESUME/STOP/CANCEL, close-veto finalize, OPEN start-only and settings round-trip work on the dev machine. Test groups: `AvaloniaScreenCatalogTests` 4, `LinuxStartupGateTests` 8, `LinuxAudioStatusTests` 3, `OutputFolderOpenerTests` 3, `LinuxCrashHandlerTests` 3, plus P1/P2 in `LinuxAppProcessTests` (9 cases); Linux non-Integration 150, full Linux 165 incl. 15 Integration, solution non-Integration 452, Core 302. All 18 guard mutants killed (G01–G18) and the M01–M10 live probes reproduced; the user's L1–L10 smoke is still the gate to `done`.
- Hand-off to 3-2: reuse the one launcher and the controller's `Target`; the preview ffmpeg is a launcher child (`Process.Id` is the shim's shell PID), stop it with `Kill(entireProcessTree: true)` and also on window close, and build a new `Process` per start (a failed wrapped start leaves `StartInfo` rewritten). No preview code exists in 3-1.
- Hand-off to 3-3: call `RecorderController.SetRegion` for the REGION target; 3-1 deliberately has no REGION button or selector. 3-4 consumes the controller's `Overlay`/`Target` after the existing pre-start transition (hide badges before `StartAsync`); 4-1 keeps the beside-app `tools/linux/ffmpeg` copy item already in the app csproj.
- ACs = Linux smoke L1–L10; the story moves to `done` only after the user's evidence and the orchestrator's review cycle.

**3-2 Live preview** — FR5, NFR6 — *Linux smoke L11* — needs 3-1
- Hand-off from story 2-2: the preview ffmpeg is a launcher child whose `Process.Id` is the `/bin/sh` shim's PID; stop it with `Kill(entireProcessTree: true)` (a plain `Kill()` ends only the shell; ffmpeg then gets one `SIGTERM` and exits on its own, after `Exited`). Build a new `Process` for each preview start: after a failed wrapped `Start` the `StartInfo` stays rewritten (accepted in 2-2, 2026-11-20).
- Delivered (2026-12-14, implementation verified; tracker `review`): `PreviewSpec` computes the exact x11grab 4 fps bgra arguments and `PreviewGrabber`-parity thumbnail size (max 476×266, never upscaled, midpoint-to-even rounding); `PreviewFrameReader` assembles short reads and drops a partial final frame; `FfmpegPreview` starts one launcher child per enabled target, restarts on target reference change, stops on disable/minimize/close request and disposes, retries silently on the 250 ms timer, and uses a new `Process` with `Kill(entireProcessTree: true)` per start; `LinuxStartupGate.CanPreview = X11 && CapabilityError is null && UsesParentDeathSignal` and `CanStart = controllerCanStart && CanPreview`. The Avalonia window adds the 480×270 bordered preview panel between SOURCE and VIDEO QUALITY (window 640×618 on the dev machine), a `WriteableBitmap` (Bgra8888/Premul, 96 DPI, row-by-row copy on the UI thread) fed from `OnOpened`, stopped before `PrepareCloseAsync` and restored when close is vetoed, disposed before controller/session/audio. In 3-2 preview continued through REC/PAUSE/RESUME/STOP and modal dialogs (3-4 changes the REC transition only). Preview failures are silent like WPF, keep the last frame and retry fresh; Wayland, unresolved ffmpeg, capability failure and no-parent-death launcher start no preview and keep the 3-1 messages. Test groups: `PreviewSpecTests` 8, `PreviewFrameReaderTests` 3, `FfmpegPreviewTests` 8, `LinuxStartupGateTests` 9 (+1 preview gate), `LinuxAppProcessTests` 11 (P1–P4; P3/P4 live in the partial `LinuxAppProcessPreviewTests`: source change/minimize/restore/normal close and SIGKILL). Linux non-Integration 170, full Linux 187 incl. 17 Integration, solution non-Integration 472, Core 302. All 28 guard mutants killed (G01–G28) and the live probes reproduced; measured MON 2 preview cost 3.8–4.0 % of one core (3.9 % in the app), ALL 7.2 % informational. The user's L11 smoke passed (attestation 2026-12-15) and the orchestrator's review cycle completed with no blockers/majors, so the story is `done` (branch `feat/linux-3-2-live-preview`, commit/PR pending explicit permission).
- Hand-off to 3-3: a region target selected through `RecorderController.SetRegion` changes `Target` by reference, so the preview restarts automatically with the region's bounds; 3-3 adds the REGION button/selector and drawing UI only. Hand-off to 3-4: overlays are independent of `FfmpegPreview`; they consume the controller's `Overlay`/`Target` after the pre-start transition. Hand-off to 4-1: keep the beside-app `tools/linux/ffmpeg` copy item in the app csproj (preview resolves ffmpeg through the existing locator and starts it through the one launcher). L11 remains the user gate for `done`.
**3-3 Region selector** — FR1 — *Linux smoke L12* — needs 3-1
- [Story 3-3](../implementation/3-3-region-selector.md) adds REGION next to SOURCE on X11. Drag on one monitor to select at least 64×64 physical pixels after clipping. A smaller drag retries. Escape or right-click keeps the previous source. Preview and recording follow the controller’s even-sized target. Taller regions follow the selected quality’s height limit.
- For 3-4, read `RecorderController.Overlay` and `Target`. Hide idle badges before the first recorded frame and draw recording or pause borders outside the region as specified in architecture §5.8. The interactive selector closes before recording.

**3-4 X11 overlays** — FR7, NFR4 — *Linux smoke L13* — needs 3-1 and 3-3
- AC1–AC4: Number the monitors while idle. Hide badges before capture and through finalization. Draw only the outside REGION edges that fit. Verify click-through, selection, minimize, restore and teardown.
- AC5–AC6: Allow recording with a warning if indicators are unavailable and the desktop is clear. Block REC if an indicator may remain visible. Clear the old preview at REC and restart it so the captured recorder window has no miniature numbers. Inspect MON, ALL and REGION video, including the first frame, resume boundary and last frame.
- AC7: Allow one Linux recorder per effective UID in the same network namespace. A competing launch exits before Avalonia without disturbing the current owner. Check concurrent launches and restart after normal exit and SIGKILL.
- Hand-off to 4-1: document the overlay dependencies in architecture §5.8 and the prerequisites for recording without indicators.

### Epic 4: Build and release

**4-1 build.sh and tarball** — D2, D6, NFR5 — needs 3-1
- Pinned BtbN tag + sha256; `tools/linux/{ffmpeg,ffprobe}`; publish; tarball layout (architecture §5.13); README Linux section with runtime dependencies (glibc ≥ 2.28, libX11/libxcb, libXext with SHAPE 1.1 for overlays, libpulse-simple, pactl, setpriv, `/bin/sh` (story 2-2 launcher shim), xdg-open, fontconfig). Story 2-2 already pins a BtbN tag for its tests (`autobuild-2026-10-31-12-59`, see that story); reuse it or pin a newer month-end tag.
- AC1 Given a clean checkout, when `./build.sh` runs, then `dist/MyScreenRecorder-linux-x64.tar.gz` exists and extracting it gives `MyScreenRecorder` and `ffmpeg` with mode 0755.
- AC2 Given a tampered download (wrong sha256), then `build.sh` fails before publishing.
- AC3 The extracted binary passes Linux smoke L1, L3.

**4-2 Release workflow for both OS** — FR10, D11 — *Windows smoke on the released exe* — needs 4-1
- AC1 On a test tag in a fork or with a `-rc` tag agreed with the user: the release contains both assets; deleting the Linux job's artifact (simulated failure) produces no public release.

### Epic 5: Backlog (after the first Linux release)

- 5-1 Windows `MainWindow` adopts `RecorderController`.
- 5-2 Startup sweep of orphan ffmpeg processes whose command line contains our `.parts` folder.
- 5-3 OPEN selects the file via `org.freedesktop.FileManager1.ShowItems`.
- 5-4 `.desktop` file and icon in the tarball.
- 5-5 libpulse introspection replaces `pactl`.
- 5-6 Pin and checksum the Windows ffmpeg download in `build.ps1`.
- 5-7 Move to `.NET 11` `ProcessStartInfo.KillOnParentExit`.
- 5-8 Bound x264 latency on Windows (only if Windows smoke W3 loses the clap).
- 5-9 Start the Linux ffmpeg chain in its own session (`setsid`) so a terminal Ctrl+C or hangup no longer reaches ffmpeg as a second signal (residual of story 2-2, architecture §5.1; does not cover a cgroup kill at logout).
- 5-10 Core test fixture leaks temp directories: `ControllerFixture.NewTempDir` (`tests/MyScreenRecorder.Core.Tests/ControllerFixture.cs:86`) leaves two `/tmp/srec-ctl-*` directories per run, one empty and one holding a zero-byte `ffmpeg` (found by the story 2-2 QA review, pre-existing).
- Future epic (not tracked here): Wayland via xdg-desktop-portal + PipeWire.

## 7. Sequencing

- **Critical path to the first Linux release:** 1-1 → 1-3 → 1-2 → 1-4 → 3-1 → {3-2, 3-3 → 3-4} → 4-1 → 4-2.
- **Parallel track:** 2-1 after 1-1; 2-2 and 2-3 after 1-2; 2-4 after 1-3. All of Epic 2 must be done before 3-1.
- Stories touching the WPF project (1-1, 1-2, 1-3) need the user's Windows run; plan them so the user can test between them.
