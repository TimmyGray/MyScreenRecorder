# Linux build: architecture and decisions

Status: agreed with the product owner on 2026-10-28/29. Input for `docs/planning/epics-linux-build.md` and every story under `docs/implementation/`.

Amendment 2026-11-03 (story 1.2): the edits in §1 (reference code paths), §3.1 (snapshot wording), §3.4 (`AppPaths.OutputFolder`), §4 (`EncoderArgs` position, `PlatformServices` shape) and §5.11 (`AppPaths.OutputFolder`) are clarifications. Two edits are decisions made in story 1.2 on the user's delegation (recorded in that story's Decision Record): §5.5, the Linux composition root reads `DISPLAY` once at startup instead of at each segment start; §4, `IChildProcessLauncher.Start` throws only when the process did not start.

Amendment 2026-11-03 (story 1.4, decision made on the user's delegation, recorded in story 1.4's Decision Record): `RecorderController` takes `IScreenCatalog` directly instead of through `PlatformServices` (§4, last bullet of the builders list); §5.8 is clarified: badges are hidden before `StartAsync`, `ResumeAsync` needs nothing.

Amendment 2026-11-16 (story 2.1 planning): §5.12 font fallback corrected to the probed behaviour (default font, not `monospace`); the font file is linked from the WPF `Assets/`. Added by the story, not contradicting this document: `SessionCheck` gains `ReadProcessEnvironment()` and a result type `SessionCheckResult(SessionKind, Message)`; the no-`DISPLAY` message text is fixed in story 2.1; `NoDisplay` takes precedence over `Wayland`; `SessionCheck` carries no `[SupportedOSPlatform]` (pure logic; the attribute gave `CA1416` warnings at every call site).

Amendment 2026-11-18 (story 2.2 planning, probes recorded in `docs/implementation/2-2-linux-process-launcher.md` → Probe log): §5.1 and §6 corrected. The direct wrap `setpriv --pdeathsig TERM -- <file> <args>` does not reliably leave a valid MKV after `kill -9` of the app (one signal arrived in only 4 of 32 runs), because the dying multithreaded app sends the parent-death signal several times and ffmpeg aborts its trailer at the second signal. The wrap form was decided on 2026-11-19 (next note): a single-threaded `/bin/sh` shim between the app and ffmpeg. Also added: the `PR_SET_PDEATHSIG` start race, and that `ProcessExit` does not run on signals or an unhandled exception.

Amendment 2026-11-19 (story 2.2 planning, decided by the user on 2026-11-19, recorded in story 2.2's Decision Record): §5.1 now specifies the `/bin/sh` shim wrap (the direct form is rejected); `Process.Id` of a wrapped child is the shell's PID; the launcher refuses shell execute, an `Arguments` string and a non-rooted `FileName`; the availability check also requires `/bin/sh`. §3.2 gains the test-only project `tests/MyScreenRecorder.Platform.Linux.TestHost`. After the story's architecture review (decided by the orchestrator, recorded in story 2.2's Decision Record), §5.1 also records the process-group/cgroup-signal residual (backlog 5-9), the `LC_ALL=C` of the `--help` check, and the shell's environment/stderr side effects.

Amendment 2026-11-20 (story 2.2 development, decided by the orchestrator, recorded in story 2.2's Decision Record): wording corrections from the story's doc-claims check in §5.1 and the 2026-11-18/19 notes (the direct wrap "does not reliably" leave a valid MKV; `Process.Id` of a *wrapped* child; `ENOEXEC` files run under `/bin/sh`; children keep the locale, the environment passes through apart from the shell side effects; `KILL` leaves no trailer; the fallback keeps `Process` objects; the UI is story 3-1), the known residual of a `/bin/sh` that exists but cannot run, and the risk-row note that a missing `/bin/sh` and a missing `setpriv` look the same to the warning planned for 3-1.

Amendment 2026-11-28 (story 2.3 development, decided by the user on 2026-11-28 where an open question existed; recorded in story 2.3's Decision Record): §4 states the launcher precondition that story 2.2 handed to 2.3 (rooted `FileName`, `ArgumentList`, no shell execute); §5.4 records the 107-UTF-8-byte limit, the relative-`XDG_RUNTIME_DIR` fallback and the `Path.GetTempPath()/CoreFxPipe_` path mapping; §5.5 names `LinuxFfmpeg.CheckCapabilities`, its exact parsing and failure outcome and the story 3-1 composition hand-off; §6 adds the probed `-i :0+1920,0` form and the Matroska `streams[*].tags.DURATION` fact. D6, D8 and the launcher contract are unchanged.

Amendment 2026-12-04 (story 3-1 development, decisions D1/D3/D5–D10 recorded in that story's Decision Record): §5.1, §5.5, §5.6 and §5.12 change from planning/future wording to the implemented outcome. `MainWindow` now composes one of every Linux service, `LinuxStartupGate` owns the Linux REC rule (X11, controller `RecEnabled`, null capability error, `UsesParentDeathSignal`), the capability result and the setpriv warning reach the status line, the unreachable-`DISPLAY` case is caught with exit 1, and `xdg-open` is the only direct `Process.Start` in the Linux app project. Story 5-5 replaces the catalog’s original `pactl` calls (§5.3).

Amendment 2026-12-14 (story 3-2 development, recorded in that story's Decision Record): §5.7 changes from planning/future wording to the implemented outcome (exact x11grab 4 fps bgra protocol, `PreviewGrabber`-parity size math, 480×270 panel between SOURCE and VIDEO QUALITY, 640×618 window, `WriteableBitmap`, lifecycle on target/minimize/close/restore, new `Process` + `Kill(entireProcessTree: true)`, `CanPreview` safety gate, silent failure with 250 ms retry, measured CPU); §5.12 adds the preview composition and unit/Integration test groups; §6 records the preview probes. D1–D11 are unchanged.

Amendment 2026-12-25 (story 3-3). Sections 5.6, 5.9 and 5.12 describe the monitor snapshot, X11 selection and command guards. See the [story](../implementation/3-3-region-selector.md) for placement and recording checks.

This document is self-contained: an implementer needs nothing from the planning conversation. When the code or a tool behaves differently from what is written here, **stop and ask the user**; do not pick an alternative silently.

## 1. Read first (in this order)

1. `CLAUDE.md` (repo root): build commands, conventions (`ImplicitUsings` disabled, `Nullable` enabled), current Windows architecture.
2. This document, sections 2–5 (decisions, boundaries, seams).
3. `docs/planning/epics-linux-build.md`: requirements (FR/NFR), working rules, Definition of Done, smoke checklists, story list.
4. The story file you implement (`docs/implementation/<key>.md`).
5. Reference code: `src/MyScreenRecorder.Core/Recording/SegmentWriter.cs`, `src/MyScreenRecorder.Core/Recording/RecordingSession.cs`, `src/MyScreenRecorder.Core/Audio/AudioEngine.cs`, `src/MyScreenRecorder.Core/Audio/AudioSource.cs`, `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs`, `src/MyScreenRecorder/MainWindow.xaml.cs`.

## 2. Decision record

Each decision lists the reason and the rejected alternatives. Do not reopen them inside a story; if one turns out to be impossible, stop and ask.

| ID | Decision | Reason | Rejected |
|---|---|---|---|
| D1 | **X11 only.** On a Wayland session the Linux app shows `ERROR: Wayland session is not supported. Log in with an Xorg (X11) session.` and disables REC. Without `DISPLAY` it writes the same kind of message to stderr and exits with code 1 before the UI starts. | ffmpeg `x11grab` covers X11. Mainline FFmpeg (up to 9.1) has no PipeWire/portal grab (the `pipewiregrab` patch exists only on ffmpeg-devel). The dev machine runs X11 (Mint 22.3 Cinnamon). | X11 + Wayland in one epic (portal + PipeWire client, no absolute window placement for overlays). Wayland is a future epic. |
| D2 | **Packaging:** self-contained single-file `linux-x64` binary, released as `MyScreenRecorder-linux-x64.tar.gz` on the same GitHub Release as the Windows exe. | Same model as the Windows exe; no installer. | AppImage, .deb. |
| D3 | **UI** — Keep WPF on Windows and Avalonia 12.1.4 on Linux. Both windows use `RecorderController` in `MyScreenRecorder.Core` for selections, commands and status. | Preserve Windows controls and native overlays. Verify the WPF bindings on Windows with W1–W9 and the 5-1 window checks. | Moving Windows to Avalonia would require rewriting the UI and its Win32 overlays. |
| D4 | **Windows verification:** after every Epic 1 story and after story 4.2 the user runs the Windows smoke checklist (epics doc §4) on real Windows. The story is not `done` until the user reports a pass. | The Core extraction changes the Windows build. | CI compile only; duplicating code without a shared core. |
| D5 | **First Linux release includes:** REGION selection, live preview, idle level meters, overlays (idle badges + recording border). | Parity with Windows. | Shipping these as later polish. |
| D6 | **ffmpeg on Linux:** BtbN FFmpeg-Builds `linux64-gpl` static build, pinned to a month-end autobuild tag and verified by sha256, shipped **beside** the binary inside the tar.gz (not embedded). Lookup order on Linux: `ffmpeg` beside the executable, then `PATH`. Windows keeps its current embedded `ffmpeg.exe`. | The BtbN binary is 173.5 MB; embedding it made the single file 116 MB and added 170–230 MB peak RSS (bundle decompression). Beside-the-exe costs nothing and `FfmpegLocator` already checks that location first. | Embedding (size, memory); system ffmpeg only (distro builds may lack features); johnvansickle static build (no libxcb, no libpulse). |
| D7 | **Comments/docstrings:** short docstrings (contract, failure modes, side effects) only on the new platform interfaces in Core and on native wrappers (libpulse, Xlib, process launcher). Everything else follows the user's global rule: comments only for non-obvious reasons. | Resolves the conflict between `CLAUDE.md` (docstrings on all non-trivial functions) and the user's global comment rule. | Full docstrings everywhere; no docstrings at all. |
| D8 | **x264 latency fix on Linux only:** the X11 capture profile adds `-x264-params sliced-threads=1`. `Quality.VideoArgList` (shared) is unchanged. The Windows smoke checklist gains a "clap in the last second of a segment is audible" check; if Windows fails it, a separate backlog story fixes Windows. | Measured on Linux: without it each segment loses its last 1.1–1.4 s of audio; with it 0.15–0.27 s, files 3–7 % smaller. Windows behaviour is unverified, and changing it needs the user's Windows check. | Changing the shared args for both OS now; `-tune zerolatency` (files 49 % larger); `-threads 4` (delay still scales with frame threads). |
| D9 | **Boundary moves** (§3.4) are approved: Settings + new `AppPaths` move to Core; `CaptureTarget` takes the monitor list as input; Recording reaches processes only through `IChildProcessLauncher`; pure ffmpeg-argument builders for gdigrab/x11grab live in Core; Linux platform services live in a separate library `MyScreenRecorder.Platform.Linux`, Windows platform services stay in the WPF project. | Testability on Linux; no OS API calls in Core. | Linux services inside the Avalonia project (tests would reference a UI exe). |
| D10 | **Tests:** xUnit v3 (`xunit.v3` 4.0.2) on Microsoft Testing Platform, enabled by a repo-root `global.json`. Core tests run on Linux and in CI; Linux integration tests carry `[Trait("Category", "Integration")]` and run only on a machine with X11 + PipeWire/PulseAudio + ffmpeg. | The repo has no tests; the refactor needs a safety net that runs on Linux. VSTest mode is refused by MTP on the .NET 10 SDK (verified). | xUnit v2 / VSTest. |
| D11 | **Release gating:** one `v*` tag builds Windows and Linux in separate jobs; a third job publishes the release only if both succeed. | A broken Linux build must not ship a half release. | Independent releases per OS. |

## 3. Boundaries

### 3.1 Current boundaries (derived, not documented)

Snapshot of the state at commit `b6259ee`, before Epic 1 moved code (kept as history; the target is §3.2). There was no architecture document then. These boundaries were derived from the code: folders map 1:1 to namespaces, and the import direction was taken from the `using` directives and call sites (commit `b6259ee`).

| Module (namespace = folder) | Holds | Depends on |
|---|---|---|
| `Audio/` | `AudioEngine` (mixer + wall-clock pump into the ffmpeg pipe), `AudioSource` (WASAPI capture, buffer, downmix/resample, peak), `AudioDevices`, `StereoDownmixSampleProvider` | NAudio |
| `Recording/` | `RecordingSession` (state machine, concat finalize), `SegmentWriter` (one ffmpeg per segment), `Quality`, `FfmpegLocator` | Audio, Capture, Native (`KillOnCloseJob` only) |
| `Capture/` | `CaptureTarget`, `ScreenInfo`/`MonitorInfo`, `PreviewGrabber` | WinForms (`Screen`, `SystemInformation`); `PreviewGrabber` also WPF + Native |
| `Overlay/` | `OverlayManager`, `MonitorOverlay`, `OverlayPiece`, `RegionSelector`/`RegionSelectWindow` | Capture, Native, WPF |
| `Native/` | Win32 window P/Invokes, `KillOnCloseJob` | — |
| root | `App`, `MainWindow`, `Cycler`, `Meter`, `Tips`, `Theme.xaml` (UI); `Settings` | everything |

Direction: UI → {Overlay, Recording, Capture, Audio}; Recording → {Audio, Capture, Native}; Overlay → {Capture, Native}. No cycles. Recording and Audio do not reference WPF.

### 3.2 Target projects

| Project | TFM / RID | Holds | May reference |
|---|---|---|---|
| `src/MyScreenRecorder.Core` (new) | `net10.0`, no RID | Recording pipeline, mixing/pump, quality, capture targets, settings, paths, `RecorderController`, platform interfaces (`MyScreenRecorder.Platform` namespace), pure ffmpeg-argument builders | BCL, `NAudio.Core` 2.2.1 |
| `src/MyScreenRecorder` (existing WPF app, same path, same `AssemblyName`) | `net10.0-windows`, `win-x64`, `EnableWindowsTargeting=true` | Windows UI, overlays, preview, Windows platform services under `Platform/Windows/` | Core, `NAudio` 2.2.1 |
| `src/MyScreenRecorder.Platform.Linux` (new) | `net10.0` | Process launcher, PulseAudio capture, libpulse device catalog, Unix-socket pipe factory, session check, Xlib interop (overlay windows, cursor) | Core |
| `src/MyScreenRecorder.Linux` (new, `AssemblyName` `MyScreenRecorder`) | `net10.0`, `linux-x64` | Avalonia UI, screen catalog (Avalonia `Screens`), preview, region selector, overlay manager, composition root | Core, Platform.Linux, Avalonia 12.1.4 |
| `tests/MyScreenRecorder.Core.Tests` (new) | `net10.0` | Unit tests for Core | Core |
| `tests/MyScreenRecorder.Platform.Linux.TestHost` (new, story 2.2, test-only, never published) | `net10.0` | Console owner process for a `LinuxChildProcessLauncher`: starts one child, prints its PID, exits on a stdin line; the Integration tests kill it or let it exit and watch the child | Platform.Linux (Core transitively) |
| `tests/MyScreenRecorder.Platform.Linux.Tests` (new) | `net10.0` | Unit tests (parsers, path builders, session check) + `Integration` tests | Core, Platform.Linux |

Namespaces inside Core keep the existing ones (`MyScreenRecorder.Recording`, `.Audio`, `.Capture`, root `MyScreenRecorder`) so moved files keep their diffs small. Moves use `git mv`.

### 3.3 Dependency rules

- Core references no UI framework (WPF, WinForms, Avalonia) and calls no OS-specific API (no P/Invoke, no `OperatingSystem.Is*` branches). It may contain pure data/argument builders that describe a platform (e.g. `GdiGrab`, `X11Grab`).
- Each app project is its own composition root: it builds a `PlatformServices` record and passes it into Core.
- Platform.Linux references Core only. The Linux app references Core and Platform.Linux. Neither Linux project references the WPF project, and the WPF project references no Linux project.
- Platform classes are marked `[SupportedOSPlatform("linux")]` / `[SupportedOSPlatform("windows")]`.
- Tests reference only the project they test (plus Core).

### 3.4 Boundary moves (approved, D9)

1. `Settings` moves from the UI root to Core; the settings path moves into a new `AppPaths` (removes the duplicate path at `MainWindow.xaml.cs:50`). `AppPaths` also holds `OutputFolder`, moved from `RecordingSession` in story 1.2.
2. `CaptureTarget.ForAll`/`ForRegion` take the monitor list instead of calling `ScreenInfo`/WinForms. `ForAll` uses the union of monitor bounds (equal to `SystemInformation.VirtualScreen`, which is documented as the bounding rectangle of all displays).
3. Recording stops referencing `Native`: process start goes through `IChildProcessLauncher` (Windows implementation wraps `KillOnCloseJob`).
4. ffmpeg capture arguments (gdigrab, x11grab) are pure builders in Core so they are unit-testable on Linux.
5. Linux platform services live in `MyScreenRecorder.Platform.Linux`; Windows platform services stay in the WPF project.
6. `PreviewGrabber` (UI code living in `Capture/`) stays in the WPF project untouched.

## 4. Seams (Core, namespace `MyScreenRecorder.Platform`)

Docstrings on these interfaces are required (D7). Members are the contract; a story that needs a different member stops and asks.

```csharp
public interface IChildProcessLauncher
{
    // Starts the pre-configured process (StartInfo, events already set) and registers it for cleanup.
    // Throws only when the process did not start (whatever Process.Start throws); once it has started,
    // wrapping/registration failures are handled inside and never thrown (callers do not kill on catch).
    // Never returns before the process has started.
    // May be called from any thread. Callers pass a rooted ProcessStartInfo.FileName, add
    // arguments through ProcessStartInfo.ArgumentList (leave ProcessStartInfo.Arguments
    // empty), and set ProcessStartInfo.UseShellExecute to false.
    void Start(Process process);
}

public interface IAudioPipe : IDisposable
{
    string FfmpegInput { get; }          // value for ffmpeg -i
    Stream Stream { get; }               // write side, f32le 48 kHz stereo
    Task WaitForConnectionAsync(CancellationToken cancellationToken);
}

public interface IAudioPipeFactory
{
    IAudioPipe Create(string sessionId, int index);
}

public interface IAudioCapture : IDisposable
{
    WaveFormat Format { get; }
    event Action<byte[], int>? DataAvailable;   // buffer, valid byte count; raised on a capture thread
    event Action? Stopped;
    void Start();
    void Stop();
}

public interface IAudioCaptureFactory
{
    // Throws if deviceId is not a currently present device (never falls back to another device).
    IAudioCapture Open(string deviceId, bool loopback);
}

public interface IAudioDeviceCatalog
{
    IReadOnlyList<AudioDeviceInfo> Inputs();
    IReadOnlyList<AudioDeviceInfo> Outputs();
    string? DefaultInputId();
    string? DefaultOutputId();
}

public interface IScreenCatalog
{
    IReadOnlyList<MonitorInfo> GetMonitors();   // ordered by Left, then Top; numbered from 1
}
```

Pure builders in Core (`MyScreenRecorder.Recording`):

- `ScreenGrab` (abstract): `InputArgs(Rectangle bounds, int framerate)`, `EncoderArgs()` (appended after `Quality.VideoArgList` and before `Quality.AudioArgList`), `ApplyEnvironment(IDictionary<string, string?> environment)`.
  - `GdiGrab`: exactly today's args (`-f gdigrab -framerate 15 -draw_mouse 1 -offset_x X -offset_y Y -video_size WxH -thread_queue_size 1024 -i desktop`), `EncoderArgs` empty, environment `__COMPAT_LAYER=HighDpiAware`.
  - `X11Grab(string display)`: `-f x11grab -framerate 15 -draw_mouse 1 -video_size WxH -thread_queue_size 1024 -i <display>+X,Y`, `EncoderArgs` = `-x264-params sliced-threads=1` (D8), no environment change.
- `FfmpegLocatorOptions(string ExecutableName, Assembly? ResourceAssembly, string? ResourceName, string ExtractDirectory)`. The locator splits `PATH` with `Path.PathSeparator`. Windows: `("ffmpeg.exe", <WPF assembly>, "ffmpeg.exe", %LOCALAPPDATA%\MyScreenRecorder)`. Linux: `("ffmpeg", null, null, <unused>)`.
- `PlatformServices` record: grows as stories add seams. After 1.3 and 1.2: `public sealed record PlatformServices(IAudioCaptureFactory AudioCaptures, IAudioDeviceCatalog AudioDevices, IChildProcessLauncher ProcessLauncher, IAudioPipeFactory AudioPipes, ScreenGrab Grab, FfmpegLocatorOptions Ffmpeg);` Amended in story 1.4: `PlatformServices` does **not** gain the screen catalog (a seventh positional member would force an edit of `MainWindow.xaml.cs:26`); `RecorderController` takes `IScreenCatalog` as its own constructor parameter.
- `IRecordingSession` (Core, namespace `MyScreenRecorder.Recording`, added in story 1.4): the members of `RecordingSession` that `RecorderController` uses; implemented by `RecordingSession`, used by `RecorderController`, faked in the controller tests. `OverlayMode` (`Idle`, `Recording`, `Paused`; Core, namespace `MyScreenRecorder.Controller`) is the controller's overlay state, named apart from the WPF `OverlayState`.
- Both main windows compose `RecorderController` with their own `IScreenCatalog`. The Windows adapter returns `ScreenInfo.GetMonitors()` and the WPF view retains its preview, overlays and window lifecycle.

## 5. Linux design per area

### 5.1 Process hygiene (story 2.2)

- **Trap:** `PR_SET_PDEATHSIG` fires when the *thread* that forked the child exits, and .NET 10 forks on the thread that calls `Process.Start` (`pal_process.c`, `vfork()` under glibc). Measured: a child started from a short-lived thread was killed after 0.27 s; from `Task.Run` after 20 s (pool thread retired). Code after `ConfigureAwait(false)` runs on pool threads, so `SegmentWriter`/`RecordingSession` would hit it.
- `LinuxChildProcessLauncher` owns **one dedicated background thread**, created at app start and alive until process exit, that executes every `Process.Start` (work queue + `TaskCompletionSource`; exceptions are delivered to the caller, never end the thread).
- It rewrites the start info to `setpriv --pdeathsig KILL -- /bin/sh -c 'p=$1; shift; "$p" --pdeathsig TERM -- "$@"; exit $?' sh <setpriv path> <original file> <original args>` (decided 2026-11-19 in story 2.2; `<setpriv path>` is the absolute path found by the startup check). The single-threaded shell dies with the app (`KILL`, any number of deliveries), and its one death sends exactly one `SIGTERM` to ffmpeg (probe: 16 of 16 runs; valid MKV in 11 of 11, ffmpeg gone 186–236 ms after `kill -9` of the app). `; exit $?` keeps the shell as the parent (bash 5.1+ execs the last command of a `-c` string otherwise). `Process.Id` is the shell's PID; `Kill(entireProcessTree: true)` reaches ffmpeg (a plain `Kill()` kills only the shell; ffmpeg then gets one `SIGTERM`); stdin (`q`), stdout, stderr, working directory, arguments (verbatim), environment and the exit code pass through (probe), except that the shell adds `PWD` (bash also `SHLVL`, `_`), dash drops variables whose names are not shell identifiers, and dash writes the signal name to stderr when the child dies from a signal while the shell lives (story 2-2 probe log 16). The launcher requires `ArgumentList` (no `Arguments` string), `UseShellExecute = false` and a rooted `FileName`, and throws `ArgumentException` before starting anything otherwise. A wrapped start of a file that does not exist or has no execute permission does not throw: the child exits 127 or 126 with `setpriv: failed to execute …` on stderr; a file the kernel refuses with `ENOEXEC` (no `#!`, a corrupt or foreign binary) is run by `/bin/sh` through `execvp`'s fallback instead (a script runs; a binary ends with a `sh` error). Known residual (accepted 2026-11-20): the check accepts a `/bin/sh` that exists but cannot run (a dangling symlink or a file without execute permission, since `File.Exists` is true for both); the launcher then wraps and every child exits 127 or 126 with setpriv's message (measured).
- Rejected (amended 2026-11-18, decided 2026-11-19): the direct form `setpriv --pdeathsig TERM -- <original file> <original args>`. The parent-death signal is sent again each time the child is reparented to another thread of the dying app, so a `SIGKILL` of a .NET host delivered 1–9 `SIGTERM`s to a directly wrapped child (32 runs: 4 with one signal, 28 with two or more; more host threads give more signals). ffmpeg counts signals: at the second its I/O interrupt callback aborts the trailer (`Error writing trailer: Immediate exit requested`), at the fourth it exits at once (`Received > 3 system signals, hard exiting`, exit 123); the segment was 0 bytes in 5 of 5 runs with a 32-thread host (the idle Linux app has 19 threads).
- Known residual (accepted 2026-11-19 after the story 2.2 architecture review): a signal sent to the whole process group or cgroup (terminal Ctrl+C during `dotnet run`, `kill -- -<pgid>`, a systemd scope stop at logout) reaches ffmpeg directly *and* kills the shell, whose death adds the shim's `SIGTERM`: two signals, so the segment being recorded is lost (probe: group `SIGINT` 2 of 2 and `SIGTERM` 3 of 3 → 0 bytes, ffmpeg gone after ~218 ms; group `SIGHUP` → 0 bytes; a single `SIGHUP` kills an unwrapped ffmpeg too, since ffmpeg has no `SIGHUP` handler; story 2-2 probe log 16 i). NFR2 still holds; L8 (`kill -9` of the app) is not affected. Backlog 5-9 starts the chain in its own session (`setsid`), which covers terminal Ctrl+C and hangup, not a cgroup kill.
- The `setpriv --help` check runs with `LC_ALL=C` (its own start info only); launched children keep the caller's locale; their environment passes through apart from the shell side effects listed above (story 2.2).
- `TERM`, not `KILL`: measured, a **single** `TERM` lets ffmpeg write a valid MKV segment; `KILL` leaves no trailer (0 bytes after 3 s; a trailer-less file with `Duration: N/A` after 8 s at 720p). Two or more `TERM`s also leave a 0-byte or trailer-less file (amended 2026-11-18, see above).
- `PR_SET_PDEATHSIG` is set by `setpriv` after the fork; a parent thread that ends before that call leaves the child without the signal (probe: a thread that ended right after `Process.Start` left the child running). The dedicated spawn thread lives as long as the app, so only an app death within milliseconds of a start hits this window (amended 2026-11-18).
- At startup the launcher looks for `setpriv` in the rooted `PATH` entries and checks that `setpriv --help` exits 0 with output containing `--pdeathsig`, and that `/bin/sh` exists (story 2.2). If not, it starts processes unwrapped, keeps their `Process` objects, and kills them with `Kill(true)` on `AppDomain.ProcessExit`; the Linux app shows the persistent yellow `WARNING: setpriv not found; ffmpeg may outlive a crash` and disables REC while `UsesParentDeathSignal` is false (implemented in story 3-1). `ProcessExit` runs when `Main` returns and on `Environment.Exit`, not on `SIGTERM`, `SIGINT`, `SIGHUP`, `SIGQUIT`, `SIGKILL` or an unhandled exception (probe, .NET 10.0.14; amended 2026-11-18).
- Every ffmpeg the Linux app starts (segments, concat, preview, capability check) goes through the launcher. `xdg-open` (OPEN) is the only direct `Process.Start` in the app project: it is never passed to the launcher (story 3-1, §5.12). Audio device discovery runs in-process (§5.3).
- The Linux app keeps exactly one spawn thread. To prevent a second recorder from showing badges inside a capture, `LinuxInstanceLock` binds one abstract Unix datagram address (`MyScreenRecorder.` plus the decimal effective UID, with a leading NUL). The scope is one effective user in one Linux network namespace, independent of the display, profile or working directory. Occupancy does not authenticate the holder. Older builds without this guard do not participate.
- `Program.Main` holds the socket through the entire Avalonia lifetime, including a vetoed close. Normal exit disposes it. The kernel releases an abstract address when the last reference closes, including after process death. There is no lock file to remove. A new owner still cannot infer that the old ffmpeg has finished writing its trailer.

**Startup recovery (5-2).** After display initialization the X11 window runs one pass under the lock, before the first capability query, using the resolved ffmpeg and the displayed recording root. A missing executable skips recovery. The lock itself never inspects processes. Restoring the window and starting or resuming a recording do not run the pass again.

- Before wrapping, the opted-in launcher tags recording children with `MSR_SEGMENT_OWNER=v1:<recorder-pid>` and clears inherited values on its other launches. The marker is a convention between cooperating builds. Another program running as the same user could imitate it.
- A candidate needs a complete marker, a demonstrably absent owner, matching effective UID, PID and network namespaces, and the exact final output argument `<root>/.parts/yyyy-MM-dd_HH-mm-ss/seg_NNN.mkv` with an index of at least three digits in the writer's format. Only the resolved ffmpeg file can receive input. A recognized wrapper may still be launching it. Inspect the resulting child independently. Skip legacy unmarked processes, previews, capability checks and concat.
- Use one two-second monotonic budget. Return early on an empty scan. Allow the first second for discovery and natural exit. For each eligible survivor recheck the pinned process, original command, owner and anonymous stdin pipe before one nonblocking `q\n` attempt. Verify exit or zombie state separately. Never send another signal or touch recording files. A restart inspects from scratch. A child appearing too late can be missed.
- An unresolved capture or pending launch keeps the red `ERROR: Previous recording may still be active. Restart MyScreenRecorder.` visible and blocks REC, preview, REGION and indicators until restart. Incomplete inspection alone adds the yellow `WARNING: Could not check for a previous recording.` without changing the other gates or their diagnostics.

### 5.2 Audio capture (story 2.4)

- `PulseSimpleCapture` uses `PulseSimpleNative` to call `pa_simple_new`, `pa_simple_read` and `pa_simple_free` in `libpulse-simple.so.0`. `pa_strerror` comes from `libpulse.so.0`. Use the versioned library names. The stream uses `PA_STREAM_RECORD = 2` and `PA_SAMPLE_FLOAT32LE = 5`.
- Sample spec float32le / 48000 / 2 channels; the server converts (a 4-channel s32le sink monitor arrives as 2-channel float). `pa_buffer_attr.fragsize = 3840` bytes (10 ms; corrected 2026-12-04 by story 2.4's review — 480 stereo float frames, not 960). Without it the first read takes ~2 s.
- One blocking read thread per source; it raises `DataAvailable`. `pa_simple_*` calls for one stream happen only on that thread (including `pa_simple_free` at shutdown).
- `loopback` is ignored by the Linux factory: the "speaker" device id is already a monitor source name.
- **Trap:** pipewire-pulse silently connects to the default device when the requested name does not exist. The factory checks the id against the catalog before opening and throws otherwise.
- The shared chain stays: `BufferedWaveProvider` → `ToSampleProvider` → `StereoDownmixSampleProvider` → (no resampler at 48 kHz) → `MixingSampleProvider` (NAudio.Core works on Linux, verified).
- Idle meters (D5): sources capture continuously like on Windows, so the desktop shows the microphone as in use.

### 5.3 Device catalog (stories 2.4 and 5.5)

- `PulseDeviceCatalog` implements `IAudioDeviceCatalog` using `libpulse.so.0`. Each synchronous lookup owns a short-lived context and mainloop. The 500 ms wait budget includes connection and all operations for that lookup. A default output lookup shares the budget across server and sink information. The controller performs four initial lookups, then the factory rechecks both lists on each `Open`.
- Inputs use the source name as ID and description as label. Require nonempty name, description and `device.class`, exclude class `monitor` and require `monitor_of_sink == PA_INVALID_INDEX`. A default source absent from the selectable list gives `NONE` on first run.
- Outputs require a sink name, description and monitor name. Use the sink description as label and its actual `monitor_source_name` as ID. Resolve the default sink by exact name against the usable sinks. A missing or ambiguous match fails the lookup.
- Copy information while its callback is running. Skip an incomplete device in a successful list. On query failure discard the entire affected result and return an empty list or `null` default. The catalog retains `ERROR: PulseAudio device discovery failed` after a failure, even if a later call succeeds. This warning takes precedence over a capture error and permits video-only REC when the other startup checks pass.
- The recorder needs no `pactl` executable. Integration tests use it as an independent observer of server defaults and actual capture streams.

### 5.4 Audio transport (story 2.3)

- `UnixSocketPipeFactory` uses the same `NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 0, 1 << 20)` as Windows, with a **rooted** name `$XDG_RUNTIME_DIR/srec_<sessionId>_<index>`; `FfmpegInput` = `unix:<that path>`.
- On Unix the server binds and listens in the constructor; a rooted name is used verbatim; Dispose unlinks the file (dotnet/runtime `NamedPipeServerStream.Unix.cs`). Verified end to end with ffmpeg `-i unix:<path>`; connection in ~10 ms.
- If `XDG_RUNTIME_DIR` is empty, not an existing directory, a relative path (even to an existing directory; decided 2026-11-28, story 2.3 OQ2), or the UTF-8 path exceeds 107 bytes (`sun_path` is 108 bytes), use the non-rooted name `srec_<sessionId>_<index>` (→ `/tmp/CoreFxPipe_…`, still protected by the `CurrentUserOnly` peer-credential check). Exactly 107 UTF-8 bytes is accepted; 108 is not. The fallback's actual file is `Path.GetTempPath()/CoreFxPipe_<name>` (it follows `TMPDIR`), and `FfmpegInput` is that absolute path, because ffmpeg's working directory is the segment's parts folder.
- The socket path is chosen from environment data, not a trusted absolute path: non-empty, `Directory.Exists`, a rooted combined path and the UTF-8 byte count are checked before the server constructor runs.
- Linux caps the socket send buffer at `2 × net.core.wmem_max` (425 984 bytes here), about 1.1 s of audio; the D8 encoder fix keeps the writer from blocking.

### 5.5 Video capture (story 2.3)

- `X11Grab` with `display` = the `DISPLAY` environment value, read once at startup by the Linux composition root and passed to `X11Grab` (decided in story 1.2; `DISPLAY` does not change for a running X11 client); coordinates are X root-window pixels (= Avalonia `Screen.Bounds`, verified against `xrandr --listmonitors`). Width/height stay even (`CaptureTarget`); odd offsets are allowed.
- Stop stays `q\n` on stdin (exit code 0). `SIGINT`/`SIGTERM` also produce valid files but exit with 255; no code may treat 255 from a signalled stop as a recording failure.
- Never add `-shortest` (stalls the pipeline, measured).
- Known residuals, accepted: per segment the audio ends 0.15–0.27 s before the video and starts ~65 ms ahead of it.
- Capability check at startup (Linux app): `LinuxFfmpeg.CheckCapabilities(string ffmpegPath, IChildProcessLauncher launcher)` in Platform.Linux runs `ffmpeg -hide_banner -devices` and, only if it finds x11grab, `ffmpeg -hide_banner -protocols` through the supplied launcher (the caller-supplied rooted `FileName`; a relative path is rejected by the launcher before any child starts, story 2-3 C8; `ArgumentList`, `UseShellExecute = false`, both streams drained). A device is `x11grab` only when the second space-delimited field of a devices line is exactly `x11grab`; a protocol counts only as the exact trimmed line `unix` read after the column-0 `Input:` heading and before the column-0 `Output:` heading. A complete exit-0 listing that lacks an entry returns the status text `ERROR: ffmpeg at <path> lacks x11grab/unix support`; a nonzero query is not evidence of absence and throws `InvalidOperationException("ffmpeg -hide_banner <-devices|-protocols> exited with code <n>")`; launcher start exceptions propagate. No timeout is specified (decided 2026-11-28, story 2.3 OQ3). A null result means capable. The Linux app (story 3-1) creates one locator and one launcher, calls the check once only when `Resolve()` returned a path (a null path keeps the controller's `ERROR: ffmpeg not found` and does not call the helper), and applies the result through `LinuxStartupGate`: on X11 without a recovery block a returned string is the exact main status, a thrown query/start error becomes `ERROR: <exception.Message>`, and REC requires a null result, controller `RecEnabled`, X11, `UsesParentDeathSignal` and no recovery block (§5.1). A returned string does not change `RecorderController.CanStart`, so both the button renderer and the REC click use the gate (Trap 1 in the story).

### 5.6 Screens and session (stories 2.1, 3.1)

- `SessionCheck` (Platform.Linux): Wayland if `XDG_SESSION_TYPE` equals `wayland` (case-insensitive) or `WAYLAND_DISPLAY` is non-empty; no X if `DISPLAY` is empty. Reads an injected environment dictionary (testable).
- Startup precedence in `Program.Main` is missing DISPLAY, then instance ownership (§5.1), then Avalonia display initialization. An occupied address produces `ERROR: MyScreenRecorder instance lock is already in use.` Other acquisition failures produce `ERROR: Could not acquire MyScreenRecorder instance lock: <cause>`. Both exit with code 1 on stderr before creating the UI, including on Wayland or with an unreachable display. The losing process sends nothing to the owner.
- `AvaloniaScreenCatalog` (Linux app): `Screens.All` → `MonitorInfo(number, Bounds as Rectangle, IsPrimary)`, ordered by Left then Top (then by Top for equal Left), numbered from 1 after the sort. Bounds stay in physical root pixels. The same ordered snapshot retains each screen’s scale for sizing its selector in logical units. Verified on the dev machine (story 3-1): Avalonia's source order was HDMI-0, HDMI-1, DP-1 with scale 1 everywhere; the sorted catalog is DP-1 `(0,116,1920×1080)` MON 1, HDMI-0 `(1920,0,2560×1440)` MON 2 (primary), HDMI-1 `(4480,143,1920×1080)` MON 3, and ALL `(0,0,6400×1440)`. `CaptureTarget`, not the catalog, forces even dimensions.

### 5.7 Preview (story 3.2, implemented 2026-12-14)

- `PreviewSpec` builds the exact protocol per selected target, started through the one launcher: `-f x11grab -framerate 4 -draw_mouse 1 -video_size WxH -i <display>+X,Y -vf scale=TW:TH:flags=fast_bilinear -f rawvideo -pix_fmt bgra pipe:1` (no `-loglevel`/`-nostdin`; stdin stays redirected and open, stdout carries frames, stderr is drained to `Stream.Null`, never `ReadToEndAsync`). `TW×TH` is computed like WPF `PreviewGrabber` (max 476×266, never upscaled, midpoint-to-even rounding): MON 2 (2560×1440) is 473×266 / 503272 bytes per frame, ALL (6400×1440) is 476×107 / 203728 bytes, MON 1 and MON 3 (1920×1080) are 473×266. `PreviewFrameReader` assembles short reads into whole frames and returns false on clean EOF or a partial final frame (the partial frame is not displayed).
- UI: the 480×270 bordered `Image` (Stretch Uniform, `RenderOptions.BitmapInterpolationMode="None"`) sits between SOURCE and VIDEO QUALITY, matching WPF (`MainWindow.xaml:24-27`); the window measures 640×618 on the dev machine. `MainWindow` keeps one `WriteableBitmap` (96 DPI, `PixelFormat.Bgra8888`, `AlphaFormat.Premul`) and copies each frame row by row using `RowBytes` under `Lock()` on the UI thread (no `AddDirtyRect` in Avalonia). After unlocking each frame, `ShowPreviewFrame` calls `PreviewImage.InvalidateVisual()` so a reused bitmap also repaints when the image size stays the same. The background reader only reads and posts.
- Lifecycle: one `Process` is created per start (a failed wrapped start leaves `StartInfo` rewritten); `Kill(entireProcessTree: true)` stops the shell shim and ffmpeg. The child restarts when the target reference changes, stops on minimize and on a close request, and a fresh process starts on restore. On a close request the preview is stopped before `PrepareCloseAsync` and restored if close is vetoed; `OnClosed` disposes preview before controller/session/audio. Preview runs during recording, pause, resume, stop and modal dialogs. Its normal eligibility is independent of `Controls.RecEnabled`.
- At REC (story 3-4), first hide the idle indicators. Stop the old preview so its queued frames cannot be delivered. Clear the displayed image and release its bitmap. If a frame was present, wait for the UI to render the cleared panel before entering the recording session. While clearing, suppress preview restarts and idle numbers and reject another REC, SOURCE changes and REGION selection. A minimize or close request during this interval invalidates the pending start. Recheck the target and startup conditions after rendering. Restart live preview when the start is handed to the controller, without waiting for the new ffmpeg process to supply a frame. This prevents a miniature badge in the captured recorder window.
- Safety gate: `LinuxStartupGate.CanPreview = Session.Kind == X11 && Recovery != Blocked && CapabilityError is null && UsesParentDeathSignal`; preview also requires an opened, non-minimized window with no pending close. `CanStart = controllerCanStart && CanPreview` keeps REC behavior unchanged. Wayland, unresolved ffmpeg, capability error and a fallback launcher show their existing 3-1 messages and start no preview.
- Failure behavior matches WPF: start/exit/read errors are silent, never overwrite status, keep the last frame; the 250 ms timer starts a fresh process if an enabled preview has exited.
- Measured CPU on the dev machine: MON 2 exact args 3.8 % of one core via `/proc/<pid>/stat` delta, 4.0 % in `top`, 3.9 % in the app; ALL 7.2 % informational (not an xUnit threshold). The `/proc` delta corroborated `top`; the planning probe showed no stdout deadlock with the pinned ffmpeg over 14 s (~4 fps, stderr ~4 KB buffered), stderr is nevertheless drained.
- Rejected: `XGetImage` per tick (41 ms and 36 MB per grab at 6400×1440); one-shot ffmpeg per frame (28–56 % of a core at 4 fps).

### 5.8 Overlays (story 3.4)

- X11 captures visible pixels. On X11 with a controller, `LinuxOverlayManager` uses the physical screen snapshot and SOURCE numbering from §5.6. Each idle badge is an 88×88 black square with a 4 px green outline and a fitted white number, inset by 14 px from the monitor's top left. The UI renders the badge with Avalonia `RenderTargetBitmap` and the app font.
- REC synchronously removes the native pieces before the preview reset (§5.7). `RecorderController.StartAsync` publishes its pre-start Recording overlay before entering the session. Numbers require both the controller overlay and the session to be idle. STOP and confirmed CANCEL enter Finalizing before the segment has stopped, even though the controller already reports an idle overlay. Finalizing suppresses every piece. Pause and resume never restore the numbers.
- Only REGION gets a border. Each 6 px strip lies outside the final even capture bounds on the selected monitor. Omit a side with less than 6 px available. Extend horizontal strips only across corners with a vertical strip. The border is red while recording and yellow while paused. MON and ALL use the status line alone during capture.
- Selection, minimization and a pending close hide all pieces. Restoration, a cancelled selection or a vetoed close recomputes visibility from current state. An unchanged presentation reuses its windows.
- `X11OverlayWindows` in Platform.Linux owns a dedicated `XOpenDisplay` connection. It uses raw override-redirect windows because the window manager can move managed windows away from display edges. It sets an empty SHAPE input region before mapping so clicks reach the window underneath. Background pixmaps painted with `XPutImage` preserve the number on exposure. The wrapper accepts 24-bit depth with 32-bit storage and standard RGB masks. It checks the input shape and reads back its own pixmap before mapping, then verifies that the window is viewable. Before capture, it checks that the destroyed window IDs are absent from the root tree. This needs `libX11.so.6`, `libXext.so.6` and SHAPE input support (version 1.1 or later).
- Unavailable indicators with a clear desktop produce a separate yellow `WARNING: X11 overlays unavailable`. Ordinary REC checks still apply. If removal is uncertain, the UI shows `ERROR: Could not hide X11 overlays` and blocks a new recording in both the button and its handler. These notices leave active recording controls and the session, preview and audio status channels intact.

### 5.9 Region selector (story 3.3)

- `RegionSelector` shows one transparent, borderless Avalonia `RegionSelectWindow` per monitor. Position uses the physical origin. The screen scale supplies the initial logical size. On `Opened` and `ScalingChanged`, divide the original physical width and height by the window's `RenderScaling`. On X11 the window can render at scale 1 even when its screen reports 1.5. Check the physical bounds of every mapped selector with `xwininfo` at uniform and mixed scales on the layout in §5.6. Section 5.8 records an earlier placement issue near panels with Muffin. Repeat the placement check before changing this mechanism and ask the user if the measured bounds differ.
- `X11Pointer.Query` in Platform.Linux opens a dedicated display connection, queries the root pointer through `libX11.so.6` and closes the connection. The selector on the pointer’s monitor gets focus, with the first monitor as the fallback for a gap. A failed query aborts setup.
- A left drag captures the pointer and draws a clear opening with a dashed white border. Convert the press and release positions to physical root pixels, normalize and clip to the starting monitor. Below 64 pixels on either axis the user can try again. Escape, right-click, unexpected capture loss or selector close cancels the group.
- The selector closes its windows before publishing a result. On success the main window calls `RecorderController.SetRegion` once. Core supplies the even capture size, label, preview and recording target. A later selection replaces the region. Saved settings restore its monitor on the same layout. The region itself lasts for this session.

### 5.10 ffmpeg delivery and locator (stories 1.2, 2.3, 4.1, 5.6)

- **Trap:** after `FfmpegLocator` moves to Core, `Assembly.GetExecutingAssembly()` (`FfmpegLocator.cs:44`) would be the Core assembly, so the embedded Windows ffmpeg would no longer be found and Windows users would see `ERROR: ffmpeg not found`. The locator takes the resource assembly from `FfmpegLocatorOptions`.
- On Windows, `build.ps1` verifies the pinned Gyan 9.1 ZIP and its exact executable member before installation. It verifies a reused `tools/ffmpeg.exe` against the executable pin and refuses invalid caches. See [Windows build](../../README.md#windows-build) for recovery and updates.
- Linux: `build.sh` places the BtbN `ffmpeg` (and `ffprobe` for tests) in `tools/linux/`; the Linux app copies `tools/linux/ffmpeg` to its output/publish directory (`ExcludeFromSingleFile`), so `dotnet run` and the tarball both find it beside the executable.
- BtbN builds link glibc dynamically (needs glibc ≥ 2.28) and dlopen system `libX11`/`libxcb*` lazily: a missing library fails only at first capture. Document the runtime dependencies in README.
- Story 4-1 reuses the month-end BtbN archive selected in 2-2. On each build, `build.sh` downloads `ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz` from `autobuild-2026-10-31-12-59` and verifies SHA-256 `73e29a56974ae5a651133a04584c7483b21afe941e17dc91d79814a758b608d3` before extracting the tools and license.
- The build is GPLv3 (`--enable-gpl --enable-version3`); the tarball carries ffmpeg's license file and a pointer to the corresponding source (BtbN release URL + FFmpeg git tag).

### 5.11 Paths (verified on the dev machine)

| Purpose | API | Linux value |
|---|---|---|
| Recordings | `SpecialFolder.MyVideos` + `MyScreenRecorder` (fallback `UserProfile/Videos` when it returns `""`, existing code) | `~/Videos/MyScreenRecorder` (from `XDG_VIDEOS_DIR`) |
| Settings | `SpecialFolder.ApplicationData` with `SpecialFolderOption.DoNotVerify` + `MyScreenRecorder/settings.json` (without `DoNotVerify` a missing config folder yields `""` and a relative path; decided in story 1.1) | `~/.config/MyScreenRecorder/settings.json` |
| Sockets | `$XDG_RUNTIME_DIR` | `/run/user/1000` |

`MyVideos` returns `""` when the folder does not exist (dotnet/runtime `Environment.GetFolderPathCore.Unix.cs`); the existing fallback in `AppPaths.OutputFolder` (moved from `RecordingSession.OutputFolder` in story 1.2) covers it.

### 5.12 Linux UI (stories 2.1, 3.x, 5.3)

- Avalonia 12.1.4 (`Avalonia.Desktop`, `Avalonia.Themes.Simple`), `net10.0`. Avalonia 12 renamed `SystemDecorations` to `WindowDecorations` and removed `AvaloniaLocator.Current`.
- Pixel font PressStart2P as `AvaloniaResource`, `avares://MyScreenRecorder/Assets/Fonts#Press Start 2P`, family string `…#Press Start 2P, monospace` (Consolas does not exist on Linux). The font file is the tracked `src/MyScreenRecorder/Assets/PressStart2P-Regular.ttf`, linked into the Linux app. Verified in story 2.1: when the font is missing, the window renders in Avalonia's default (sans) font, not in a monospace font; a missing family in a comma list does not fall through to the next entry.
- Composition (implemented in story 3-1, extended in 3-2 and 5-5): `App` registers the crash handler and creates one `MainWindow(SessionCheckResult)`. That window creates exactly one `LinuxChildProcessLauncher`, `PulseDeviceCatalog`, `PulseSimpleCaptureFactory(catalog)`, `UnixSocketPipeFactory`, `X11Grab(DISPLAY read once)`, `FfmpegLocator(LinuxFfmpeg.LocatorOptions)`, `AudioEngine`, `RecordingSession` and `RecorderController`; the locator is shared by controller and session, `firstRun` is computed before `Settings.Load()`, controller callbacks marshal through `Dispatcher.UIThread.Post`, the view owns the 50 ms/500 ms timers plus the 250 ms preview retry timer, and close stops the timers then disposes overlays, preview, controller, session and audio in that order (the launcher stays alive until process exit). Story 3-2 reuses the resolved absolute ffmpeg path and the launcher for `FfmpegPreview(launcher, ffmpegPath, display, marshal, onFrame)` and shares the one `display` string with `X11Grab` (no second locator or capability check); preview updates through `SyncPreview()` from render, `OnOpened`, `OnPropertyChanged(WindowStateProperty)` and the close-request path. The parameterless `MainWindow()` exists only for XAML tooling. `AvaloniaScreenCatalog` is the only screen provider (§5.6).
- REGION sits beside SOURCE. It requires X11, no recovery block, a controller with `Controls.RegionEnabled` and an idle `Overlay`. The overlay check excludes a pending controller start. Missing ffmpeg or setpriv alone leaves selection available. The renderer and handlers also block SOURCE, REGION and REC while the old preview is being cleared, during selection or while the owner is closing. Closing the owner invalidates the operation before `PrepareCloseAsync`. Only the current operation may apply its result or report an error.
- REC additionally requires `LinuxStartupGate.CanStart(controller.Controls.RecEnabled)` in both the renderer and the click handler (§5.7), plus a clear desktop (§5.8). Wayland shows the exact D1 red message and hides the green title; a missing setpriv shows the separate persistent yellow `SetprivMissingWarning`; on X11 without a recovery block a capability string is the exact main status and a query failure is `ERROR: <exception.Message>`, never reworded as "lacks support". Audio failures render separately through `LinuxAudioStatus` (catalog `LastError` verbatim wins; otherwise `ERROR: <capture error>`) and do not disable video-only REC.
- Cancel confirmation: a small own Avalonia dialog (Title `CANCEL RECORDING`, text `Discard this recording? It will not be saved.`, Yes/No, default/focused/cancel No), not a third-party MessageBox package.
- OPEN reads `RecorderController.LastFile` once per accepted click. With an existing target, `OutputFolderOpener` uses a private session connection through `Tmds.DBus.Protocol` 0.94.1. It calls [FileManager1.ShowItems](https://wiki.freedesktop.org/Specifications/file-manager-interface/) with one local file URI and an empty startup ID. Each path component is escaped separately to preserve literal percent sequences. A successful reply ends the operation. Visible selection depends on the desktop file manager.
- With no target, a failed request or an expired two-second deadline shared by connection and reply, OPEN tries `xdg-open` once on `AppPaths.OutputFolder`. A request delivered before timeout can still produce a second window. The folder launch uses direct `Process.Start` with `UseShellExecute = false` and one verbatim `ArgumentList` entry outside the ffmpeg launcher. Only a synchronous start failure reaches the view. A later exit is unobserved (3-1 OQ4).
- Only one OPEN can be pending. Closing invalidates that click before awaiting the controller. A close veto permits another click without reviving the earlier request. Late results cannot start a fallback or change the newer operation's button state.
- Crash handling (implemented in story 3-1): `LinuxCrashHandler` registers `Dispatcher.UIThread.UnhandledException` (marked handled, recoverable `CrashWindow`, app continues) and `AppDomain.CurrentDomain.UnhandledException` (modal full-text `CrashWindow` on the UI thread, so input to the main window is blocked until acknowledgement, then the runtime exits 134 normally for an unhandled exception). A faulted `Task` is not either event; it surfaces later as `UnobservedTaskException` and is not claimed as handled. The dialog text is `ToString()` for any exception object and `Unknown error` for a null `ExceptionObject`.
- When instance acquisition succeeds (§5.6), an unreachable `DISPLAY` retains the OQ3 diagnostic. `Program.Main` catches Avalonia's `XOpenDisplay failed` and writes `ERROR: Could not open DISPLAY '<value>'. MyScreenRecorder needs a reachable Xorg (X11) session.` to stderr, returning 1 with empty stdout. Unset/empty `DISPLAY` keeps the earlier `SessionCheck` exit.
- Tests (extended in 3-2): the Linux test project references the app as a compile reference (the app grants `InternalsVisibleTo`) and unit-tests the catalog/gate/audio-status/opener/crash-text helpers plus `PreviewSpec` (8), `PreviewFrameReader` (3), `FfmpegPreview` (8) and the ninth gate case `CanPreview`. Integration adds P3/P4 in the partial `LinuxAppProcessPreviewTests` (source change/minimize/restore/normal close; app `SIGKILL` kills preview within 1 s; the XTest click/iconify cases need `libXtst.so.6`), all Integration classes stay nonparallel in `IntegrationCollection`.

### 5.13 Build and release (stories 4.1, 4.2, 5.4, 5.6)

- Story 5-6 — `build.ps1` publishes with a fresh private artifacts directory on each invocation so an older embedded resource is not reused. It removes its staging directory after the run.
- Story 4-1 — `build.sh` installs the verified tools (§5.10), tries to download the font if missing and warns if the download fails. It runs the solution tests excluding Integration and publishes the self-contained, single-file `linux-x64` Release app in a private staging directory. It compares the published and installed ffmpeg with the verified one and installs the two executables in `dist/linux/`. The script replaces `dist/MyScreenRecorder-linux-x64.tar.gz` only after completing the new archive. The archive root contains `MyScreenRecorder` and `ffmpeg` (0755), plus `README.md` and `LICENSE-ffmpeg.txt` (0644).
- Story 5-4 — The archive root also includes `io.github.timmygray.MyScreenRecorder.desktop` and `io.github.timmygray.MyScreenRecorder.png` (0644) from `packaging/linux/`. The optional [applications menu setup](../../README.md#applications-menu) writes a per-user entry with absolute paths to the extracted executable and icon. Repeat setup after moving the directory.
- For a `v*` tag push, `.github/workflows/release.yml` builds `dist/MyScreenRecorder.exe` on `windows-latest` with `build.ps1` and `dist/MyScreenRecorder-linux-x64.tar.gz` on `ubuntu-latest` with `build.sh`. Deletion events skip the builds. Each job uploads its file under a platform name scoped to the run attempt and supplies its SHA-256 as a job output.
- The `release` job needs both builds and is the only job with `contents: write`. It downloads the current attempt's pair, checks both hashes and resolves the tag to the triggering commit. It refuses to reuse a draft or public release for that tag. It creates a draft with both files and checks the draft ID, tag, release type, uploaded asset names, states and sizes. It publishes by that ID with `PATCH /repos/{owner}/{repo}/releases/{release_id}` and checks the same release again. Tags matching `v*-rc*` request a pre-release and disable Latest at both creation and publication.
- Same-tag publishers are serialized. Keep the tag and draft unchanged by other writers during the run. A failure before the publish command leaves at most a draft from this attempt. If publication returns an error, inspect the release ID and both assets before taking any action. There is no automatic repair or deletion. A retry needs both builds from the new attempt.

## 6. Verified facts

Probed on the dev machine (Mint 22.3, X11 Cinnamon/Muffin, PipeWire 1.0.5 + pipewire-pulse, kernel 6.8, glibc 2.39, 12 threads; monitors DP-1 1920×1080+0+116, HDMI-0 2560×1440+1920+0 primary, HDMI-1 1920×1080+4480+143, root 6400×1440) with .NET SDK 10.0.403, BtbN `n9.0.2-37-gae19868753-20261028`, Avalonia 12.1.4, NAudio 2.2.1.

| Fact | Evidence / how to re-check |
|---|---|
| BtbN linux64-gpl has x11grab, pulse, libx264, aac, pcm_s16le, `unix` protocol; no alsa, no pipewire | `ffmpeg -hide_banner -devices`, `-encoders`, `-protocols` |
| x11grab with the project's args yields correct size/duration; concat `-c copy` of segments works | 3 s grab of `:0.0+1920,0` 2560×1440 → 1280×720, 3.067 s |
| x11grab accepts the display without a screen number (`-i :0+1920,0`) | story 2.3 probe: pinned BtbN `n9.0.2-39-g7adfbe40dc` recorded 45 frames/3.000 s at 2560×1440 scaled to 1280×720, decode exit 0 with empty stderr |
| This ffprobe exposes MKV stream durations only as `streams[*].tags.DURATION` (`00:00:03.067000000`), not `streams[*].duration`; `format.duration` is only the longest stream | story 2.3 probe; `-show_entries stream_tags=DURATION` |
| Region outside the root fails with exit 234 | "Capture area … outside the screen size 6400x1440" |
| `q` → exit 0; SIGINT/SIGTERM → valid file, exit 255 | ffmpeg `fftools/ffmpeg.c` sigterm handler; probe |
| ffmpeg ignores stdin EOF; an orphan keeps recording | probe: `kill -9` of the parent → ffmpeg reparented to PID 1, still running |
| PDEATHSIG thread trap in .NET 10 | probe (0.27 s / 20 s kills); dotnet/runtime `release/10.0` `pal_process.c` |
| Dedicated long-lived spawn thread + `setpriv --pdeathsig TERM` → child alive while app runs, valid MKV after `kill -9` of the app | probe. **Amended 2026-11-18 (story 2.2 planning):** the MKV is valid only when one `SIGTERM` arrives; a `SIGKILL`ed multithreaded .NET host delivers 1–9 (see §5.1); with the `/bin/sh` shim form of §5.1 exactly one arrives. Re-check: story 2-2 probe log |
| `Process.Start` on Linux forks with `vfork()` on the calling thread | `strace -f -e trace=vfork,execve,prctl` of a probe (story 2-2 probe log) |
| Thread-pool threads retire after 20 s idle (`DOTNET_ThreadPool_ThreadTimeoutMs` changes it) | probe: a child wrapped from `Task.Run` died at 20.05 s, at 2.01 s with the variable set to 2000 (story 2-2 probe log) |
| NamedPipeServerStream ↔ ffmpeg `unix:` works; rooted path used verbatim; unlinked on Dispose | probe; dotnet/runtime `NamedPipeServerStream.Unix.cs` |
| x264 tail loss 1.1–1.4 s/segment; `-x264-params sliced-threads=1` → 0.15–0.27 s | probe with sine pump over the socket and with ffmpeg `-f pulse` |
| NAudio.Core 2.2.1 mixing/resampling/buffering work on Linux; WASAPI types throw `PlatformNotSupportedException` | probe |
| libpulse-simple float32le/48k/2 works on pipewire-pulse; `fragsize` 3840 → 18 ms first read; NULL attr → ~2 s | probe (Python ctypes, same C ABI) |
| Unknown pulse device name silently falls back to the default device | `pactl list source-outputs` during probe |
| Avalonia `Screens.All` == `xrandr --listmonitors`; `TryGetPlatformHandle()` → XID | probe |
| Topmost windows are captured by x11grab | probe (pixel-exact red window) |
| Override-redirect window + empty ShapeInput is click-through | probe (`XTranslateCoordinates` child changes) |
| Preview via ffmpeg 4 fps bgra stream, `fast_bilinear`: MON 2 3.8 % CPU by `/proc/<pid>/stat` delta, `top` 4.0 %, in-app 3.9 %; ALL 7.2 % informational; 503272-byte MON 2 frames / 203728-byte ALL frames; no stdout deadlock observed over 14 s, stderr ~4 KB buffer drained anyway | story 3-2 planning probes (`/tmp/opencode/3-2-planning/probes/`), 2026-12-14 |
| WPF project builds on Linux with `EnableWindowsTargeting=true` (0 errors, BAML compiled); without it `NETSDK1100` | probe on a copy of the project |
| xunit.v3 4.0.2 needs `global.json` `{"test":{"runner":"Microsoft.Testing.Platform"}}` on SDK 10; then `dotnet test --project …`, `--solution …`, `--filter-not-trait "Category=Integration"` work | probe; without global.json: "Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK" |
| Single-file publish of an Avalonia app: 48 MB without ffmpeg | probe |

## 7. Risks

| Risk | Mitigation | Windows regression |
|---|---|---|
| Core extraction breaks Windows (no Windows machine here) | Pure moves + wrappers; byte-identical ffmpeg argument tests; compile check on Linux; user's Windows smoke checklist per Epic 1 story | 1.1 low, 1.2 high, 1.3 medium |
| Embedded Windows ffmpeg silently lost | Locator takes the resource assembly; smoke item with empty PATH | 1.2 |
| ffmpeg killed mid-recording by the PDEATHSIG trap | Dedicated spawn thread; integration test that starts from a pool thread and survives 30 s | none |
| Missing system libs on other distros (libxcb, libpulse, libpulse-simple, fontconfig, setpriv, `/bin/sh`) | Capability checks with specific messages (a missing `/bin/sh` gives the same `UsesParentDeathSignal == false` as a missing `setpriv`, so the warning planned for story 3-1, `SetprivMissingWarning`, names only `setpriv`); README dependency list | none |
| Overlay placement on other window managers | Override-redirect windows are not WM-managed | none |
| Release workflow change breaks the Windows asset | Draft-then-publish; dry run on a test tag | 4.2 medium |
| Two UIs drift | Shared `RecorderController` used by both UIs | — |

## 8. Out of scope

- Wayland capture (future epic: xdg-desktop-portal ScreenCast + PipeWire).
- Changing Windows UI behaviour beyond the shared controller adoption and the moves above.
- The backlog includes AppImage/.deb packaging, a tray indicator, and .NET 11 `KillOnParentExit`.
- ARM64 Linux.
