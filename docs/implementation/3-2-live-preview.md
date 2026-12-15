# Story 3.2: Live preview

Status: done

## Story

As a Linux user of MyScreenRecorder,
I want a live preview of the selected capture target in the main window,
so that on X11 I can confirm which monitor or all-monitors union will be captured before recording, with the same preview panel placement and frame behavior as the Windows app, while preview process hygiene keeps the no-orphan guarantee and costs at most 10 % of one core on a 2560×1440 monitor.

<!-- Track: Linux UI — Covers: FR5, NFR6, NFR2 for preview process hygiene — Decisions: D1, D3, D5, D6, D7, D10; architecture §5.7, §5.12 — Windows smoke: NOT required (no WPF/Core/Core-test change) — Linux smoke: REQUIRED, user-run L11 on the dev machine (L1–L10 belong to 3-1 and need not be repeated) -->

## Decision Record

Decisions D1–D11 are not reopened. The entries below fix the story's composition, record planning evidence and state the implementation outcomes. There are no blocking open questions (OQ): placement and failure behavior are settled by the WPF owner, Wayland by D1, and process lifecycle by NFR2.

- 2026-12-14: **Base and branch.** Work is on `feat/linux-3-2-live-preview` at `5057c36` (story 3-1 merged as PR #10). Preserve the two pre-existing uncommitted edits `docs/implementation/3-1-linux-main-window.md` and `docs/implementation/sprint-status.yaml`; only the `3-2-live-preview` tracker line is edited in sprint-status. Nothing is committed, staged, pushed or opened as an MR without explicit permission. Any implementation deviation from the verified reference or the plan is reported to the orchestrator rather than chosen silently.
- 2026-12-14: **No Core, WPF, Platform.Linux or test-project changes.** `RecorderController`, `RecordingSession`, `AudioEngine`, `FfmpegLocator`, `CaptureTarget`, `IChildProcessLauncher`, `X11Grab`, the WPF app and Platform.Linux are read-only contracts. The existing Linux test project keeps its compile reference to the app (`InternalsVisibleTo`) and needs no csproj, solution, package or TestHost edit; no Core-test or TestHost change appears; no new project or package is added. All preview logic lives in the Linux app (`src/MyScreenRecorder.Linux`), with tests in the existing Linux test project. No test-only app switch or environment hook is added.
- 2026-12-14: **WPF visual parity.** WPF places the preview panel between SOURCE and VIDEO QUALITY (`MainWindow.xaml:24-27`, reality corrected during planning: the panel is not inside the video-quality row): a 480×270 bordered `Image`, `Stretch="Uniform"`, `RenderOptions.BitmapInterpolationMode="None"` (Avalonia's enum member is `None`, not `NearestNeighbor`). `PreviewSpec.Thumbnail` copies WPF `PreviewGrabber.cs:10-13,79-81` math: `scale = Math.Min(1.0, Math.Min(476.0 / w, 266.0 / h))`, `width = Math.Max(1, (int)Math.Round(w * scale))`, `height = Math.Max(1, (int)Math.Round(h * scale))` — max 476×266, never upscaled, midpoint-to-even rounding (default `Math.Round`), invariant formatting. On the dev machine the window measures 640×618 (was 640×340 in 3-1). The preview frame uses Avalonia's `RenderOptions.BitmapInterpolationMode="None"` and ffmpeg's `fast_bilinear` scale.
- 2026-12-14: **One composition.** Reuse the 3-1 `MainWindow` composition: the one `LinuxChildProcessLauncher`, the one `FfmpegLocator` resolution (`_ffmpeg.Resolve()`), and the one `DISPLAY` string read once and shared with `X11Grab` (read once into a local `display`; both `X11Grab(display)` and `FfmpegPreview(..., display, ...)` use it). No second locator, no second capability check, no direct `Process.Start`. `FfmpegPreview` is constructed only when `_controller` and `ffmpegPath` are non-null; its `Update`/`Tick` are called from `Render()`, `OnOpened`, `OnPropertyChanged` on `WindowStateProperty` and the close-request path; a 250 ms `DispatcherTimer` calls `Tick()`. Avalonia has no `Window.OnStateChanged` override: compare `change.Property == WindowStateProperty` in `OnPropertyChanged`. Close request stops preview before `_controller.PrepareCloseAsync()`, restores it when close is vetoed; `OnClosed` stops the preview timer, disposes preview and bitmap, then disposes controller, session and audio in that order.
- 2026-12-14: **Exact ffmpeg protocol.** One child per enabled target: `-f x11grab -framerate 4 -draw_mouse 1 -video_size WxH -i <display>+X,Y -vf scale=TW:TH:flags=fast_bilinear -f rawvideo -pix_fmt bgra pipe:1`. No `-loglevel`, no `-nostdin`, no `-thread_queue_size`. `ProcessStartInfo`: `UseShellExecute = false`, `RedirectStandardInput = true` (stdin kept open), `RedirectStandardOutput = true`, `RedirectStandardError = true`; arguments go through `ArgumentList`. stdout carries `TW*TH*4`-byte bgra frames; stderr is drained to `Stream.Null` via `BaseStream.CopyToAsync(Stream.Null)` and awaited, never `ReadToEndAsync`. The planning probe reproduced no stdout deadlock with the pinned ffmpeg over 14 s (~4 fps with ~4 KB stderr buffered), but stderr is still drained so an unexpectedly verbose child cannot block.
- 2026-12-14: **Process lifecycle.** A new `Process` is created for every start (a failed wrapped start rewrites `ProcessStartInfo`; never reuse it). `StopChild()` increments the generation, clears the current process, calls `Kill(entireProcessTree: true)` when not exited (the launcher child's `Process.Id` is the `/bin/sh` shim PID, so a plain `Kill()` would only end the shim), waits and disposes; `InvalidOperationException`/`Win32Exception` from an already-exited child are tolerated. Restart on target reference change (`ReferenceEquals` differs); an unchanged target does not restart. Stop on disable (minimized, close pending, close request, disposed); fresh process on re-enable/restore. Preview continues during REC/PAUSE/RESUME/STOP and modal dialogs and is never gated on `Controls.RecEnabled`. A finalized `Dispose` stops and disposes the child.
- 2026-12-14: **Safety gate.** `LinuxStartupGate.CanPreview => Session.Kind == SessionKind.X11 && CapabilityError is null && UsesParentDeathSignal`, and `CanStart(bool controllerCanStart) => controllerCanStart && CanPreview` (REC behavior and the 3-1 rule unchanged). Preview additionally requires `_opened && !_closePending && WindowState != WindowState.Minimized && _gate.CanPreview`. Wayland, a missing/unresolved ffmpeg, a capability error and a launcher without `--pdeathsig` show the existing 3-1 messages and start no preview; on Wayland the preview panel stays empty.
- 2026-12-14: **Failure behavior (silent, WPF-like).** A failed `PreviewSpec.Create`, failed launcher start, read error, early exit or callback failure is swallowed: no preview error message is shown, `StatusText` is never overwritten, and the last frame stays on screen. `PreviewFrameReader` returns false on clean EOF or a partial final frame, so a partial frame is never displayed. The 250 ms timer retries with a fresh `Process` if the preview is still enabled and no child is running. `FfmpegPreview` catches `_onFrame` exceptions so a UI failure cannot tear down the reader.
- 2026-12-14: **UI thread ownership.** The background reader task only reads `Process.StandardOutput.BaseStream` into a frame buffer and posts through the marshal callback (`Dispatcher.UIThread.Post`). Creating/assigning the `WriteableBitmap`, `Image.Source`, `Lock()`, the row copy and disposal all happen on the UI thread in `ShowPreviewFrame`. The bitmap is `WriteableBitmap(PixelSize(spec.Width, spec.Height), Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul)`; each row is copied with `Marshal.Copy` to `IntPtr.Add(locked.Address, y * locked.RowBytes)` using `rowBytes = spec.Width * 4` (Avalonia `Lock()` has no `AddDirtyRect` step; the lock scope ends after the rows are copied). Bitmap is recreated only when size changes; old bitmap is disposed and `PreviewImage.Source` cleared first.
- 2026-12-14: **State binding and stale callbacks.** Every start increments a generation and stores its `Process`; `IsCurrent(process, generation)` requires not disposed, matching generation and `ReferenceEquals(_process, process)`. Stale frame callbacks are ignored and stale exit callbacks cannot stop the replacement preview. Each frame read is moved into its own `byte[]` (`var frame = buffer; buffer = new byte[spec.FrameBytes];`) before posting, so queued frames own independent buffers and a later read cannot overwrite a queued frame.
- 2026-12-14: **Tests and smoke.** 20 new non-Integration tests: `PreviewSpecTests` 8, `PreviewFrameReaderTests` 3, `FfmpegPreviewTests` 8, plus one preview-gate test in `LinuxStartupGateTests` (total 9). Two new Integration cases P3 and P4 in partial `LinuxAppProcessTests` (`LinuxAppProcessPreviewTests.cs`), so `LinuxAppProcessTests` has 11 cases and Integration overall has 17 (Linux full 187, Linux non-Integration 170, solution non-Integration 472, Core 302 unchanged). No pixel-comparison or CPU-threshold Integration tests are added; CPU is measured manually for L11/AC5. L11 is the only required user smoke for this story; L1–L10 were already accepted for 3-1 and need not be repeated.
- 2026-12-14: **Planning verification and reality corrections.** Planning built and probed the reference under `/tmp/opencode/3-2-planning/repo` (never editing the repository): baseline 5057c36 solution non-Integration 452, Linux non-Integration 150, Integration 15, full Linux 165, Core 302; verified reference Debug/Release 0/0, Linux non-Integration 170, Integration-only 17, full Linux 187, solution 472, Core 302; 28 guard mutants G01–G28 killed; live probes completed; planning error-log entries 1022–1033 record the corrections. Reality corrections found in planning and fixed in the reference: WPF preview sits between SOURCE and VIDEO QUALITY at `MainWindow.xaml:24-27`; Avalonia has no `Window.OnStateChanged` override — use `OnPropertyChanged` comparing `WindowStateProperty`; Avalonia interpolation enum member is `None`, not `NearestNeighbor`; `/proc/<pid>/task/<pid>/children` is thread-specific, so tests scan all task children and recurse; XTest exports are `XTestFakeMotionEvent`/`XTestFakeButtonEvent` (from `libXtst.so.6`, `XIconifyWindow` from `libX11.so.6`); Muffin minimize works via `XIconifyWindow`/`WM_STATE Iconic`, not `wmctrl` hidden; no stdout deadlock was reproduced with the pinned ffmpeg, but stderr is drained anyway.

## Acceptance Criteria

1. **Exact preview geometry and rawvideo stream (AC1)**
   **Given** the dev-machine monitor geometry and a `DISPLAY` string, **when** `PreviewSpec.Create(bounds, display)` is called, **then** the exact arguments are `-f x11grab -framerate 4 -draw_mouse 1 -video_size WxH -i <display>+X,Y -vf scale=TW:TH:flags=fast_bilinear -f rawvideo -pix_fmt bgra pipe:1`: MON 1 (1920×1080) is `-video_size 1920x1080 -i :0+0,116 -vf scale=473:266:flags=fast_bilinear`; MON 2 (2560×1440) is `-video_size 2560x1440 -i :0+1920,0 -vf scale=473:266:flags=fast_bilinear` with `FrameBytes = 473*266*4 = 503272`; MON 3 (1920×1080) is `-video_size 1920x1080 -i :0+4480,143 -vf scale=473:266:flags=fast_bilinear`; ALL (6400×1440) is `-video_size 6400x1440 -i :0+0,0 -vf scale=476:107:flags=fast_bilinear` with `FrameBytes = 203728`. Thumbnail math follows `PreviewGrabber` (max 476×266, never upscaled, midpoint-to-even rounding, minimum 1 pixel; negative offsets formatted invariantly; non-positive bounds throw `ArgumentOutOfRangeException`; empty/null display throws `ArgumentException`). `PreviewFrameReader.ReadAsync` assembles complete frames across short reads, returns false on clean EOF before a frame and on a partial final frame without padding or displaying it. (PreviewSpecTests 8, PreviewFrameReaderTests 3.)

2. **Visible preview and source following (AC2)**
   **Given** the app is open on X11 with the resolved ffmpeg and a valid launcher, **then** the window contains a 480×270 bordered `Image` (`x:Name="PreviewImage"`, `Stretch="Uniform"`, `RenderOptions.BitmapInterpolationMode="None"`) between SOURCE and VIDEO QUALITY, the window measures 640×618 on the dev machine, and frames render through a `WriteableBitmap` (`Bgra8888`, `AlphaFormat.Premul`, 96 DPI, row copy via `RowBytes` on the UI thread per `ShowPreviewFrame`). The preview starts on `OnOpened` for the initial target (MON 1) with the exact `PreviewSpec` arguments and the resolved absolute ffmpeg path through the one launcher. Changing the source through the controller changes `Target` by reference: the old launcher tree (shim + ffmpeg) is killed with `Kill(entireProcessTree: true)` and a new preview starts with the exact new target arguments (MON 2 after one source step). The displayed frame matches the target's thumbnail (pixel data is copied into the bitmap by `ShowPreviewFrame`). (P2, P3, FfmpegPreviewTests.)

3. **Lifecycle and process hygiene (AC3)**
   **Given** a running preview, **then** at most one preview ffmpeg runs for the app; calling `Update` with the same target reference does not restart; target change, disable, minimize and close stop the shim and ffmpeg tree (normal close kills the tree with exit 0 and empty stdout/stderr; SIGKILL of the app leaves no preview ffmpeg or shim within 1 s); each start creates a new `Process` (also after a failed wrapped start) and `Process.Id` is the shim PID; restore starts a fresh `Process`; a preview started after a target change never reuses the old process; close request stops the preview before `PrepareCloseAsync` and a vetoed close restores it; `OnClosed` disposes the preview before controller/session/audio; stale frame/exit callbacks from an old process cannot affect the replacement. (FfmpegPreviewTests 8, P3/P4, `launcher-kill.log`, `final-live-normal.log`.)

4. **Gates, recording coexistence and silent failures (AC4)**
   **Given** startup gate values, **then** `CanPreview` is true only for X11 with a null capability error and `UsesParentDeathSignal`; Wayland, unresolved ffmpeg, capability error and a fallback launcher show their existing 3-1 status texts and start no preview (window heights 640×618 X11, 640×614 Wayland, 640×662 no-setpriv, 640×634 capability-error on the planning probe; missing-ffmpeg shows no preview and READY/ffmpeg-not-found path). `StatusText`/error ownership is unchanged: preview failures never overwrite status. Preview continues through REC/PAUSE/RESUME/STOP and modal dialogs (never gated on `Controls.RecEnabled`; planning `final-live-normal.log` shows preview PID 681957 alive during record, pause, resume and stop, and the finalized file valid). Failed start/exit/read is silent, keeps the last frame and is retried with a fresh process on the 250 ms timer. `LinuxStartupGate.CanStart` preserves `controllerCanStart && CanPreview`, so REC behavior is unchanged. (LinuxStartupGateTests 9, FfmpegPreviewTests, `final-live-negative-copies.log`.)

5. **CPU cost on MON 2 (NFR6, AC5)**
   **Given** the exact preview arguments for MON 2 (2560×1440 → 473×266, `fast_bilinear`, 4 fps), **then** measured cost is ≤ 10 % of one CPU core on the dev machine. Planning measured the direct child at 3.8 % by `/proc/<pid>/stat` delta (38 ticks over 10 s at 100 Hz), `top` second sample 4.0 %, and the in-app preview at 3.9 % (39 ticks over 10 s); ALL (6400×1440 → 476×107) was 7.2 % informational, not a threshold. The `/proc` delta corroborated `top`; CPU is not asserted in xUnit because it is machine-load dependent (L11 records the manual `top` second sample).

6. **User-run Linux smoke L11 evidence (AC6)**
   **Given** the implementation-verified branch, **when** the user runs the Task 7 L11 table on the dev machine with the isolated HOME script, **then** the preview follows the selected source, minimize stops it, restore shows a moving preview again, close leaves no ffmpeg, and L11's evidence table has a completed row with UTC time, action, command line, observation and `top` second sample. The story moves to `review` after implementation verification and moves to `done` only after this manual evidence and the orchestrator's review cycle. No failure may be weakened or skipped.

7. **Files, builds, counts and boundaries (AC7)**
   **Given** File Structure Requirements, **then** only the listed app/test/doc files change; no Core/WPF/Platform.Linux/Core-test/TestHost/csproj/solution/README/build-file change appears; `git diff --stat` over the forbidden paths prints nothing. Debug and Release `--no-incremental` builds each report 0 warnings/0 errors. On the dev machine: solution non-Integration **472** passed / 0 failed / 0 skipped; Linux non-Integration **170**/0/0; Integration-only **17**/0/0; full Linux **187**/0/0; Core alone **302**/0/0. New test groups: `PreviewSpecTests` 8, `PreviewFrameReaderTests` 3, `FfmpegPreviewTests` 8, `LinuxStartupGateTests` 9, `LinuxAppProcessTests` 11, Integration 17. All 28 automated guard mutants G01–G28 are killed on a fresh copy (compile failure is not a kill), and the fresh unmutated copy passes.

## Tasks / Subtasks

- [x] Task 1: Branch, prerequisites and baseline (AC: all)
  - [x] Branch `feat/linux-3-2-live-preview` at `5057c36`; confirm `git status --short` shows the two preserved pre-existing edits (`docs/implementation/3-1-linux-main-window.md`, `docs/implementation/sprint-status.yaml`) and no other change before implementation. Do not revert/absorb them.
  - [x] Verify dev-machine prerequisites: .NET 10 SDK via `$HOME/.dotnet`, live `DISPLAY=:0` with `xwininfo`, `xprop`, `wmctrl`, `pactl` JSON, `libpulse-simple.so.0`, `setpriv --pdeathsig`, `/bin/sh`, `libX11.so.6`, `libXtst.so.6`, executable pinned `tools/linux/ffmpeg`/`ffprobe`; `xrandr --listmonitors` matches the AC1 geometry: DP-1 1920×1080+0+116 (MON 1), HDMI-0 2560×1440+1920+0 primary (MON 2), HDMI-1 1920×1080+4480+143 (MON 3), root 6400×1440 (ALL).
  - [x] Baseline recorded by planning from 5057c36 (`/tmp/opencode/3-2-planning/baseline/`): Debug build 0/0; solution non-Integration 452; Linux non-Integration 150; Integration-only 15; full Linux 165; Core 302. Actual implementation starts from these counts plus the new tests (170/17/187/472/302).
  - [x] Apply the verified reference file set exactly from `/tmp/opencode/3-2-planning/repo`; `diff` each copied file against the reference and check `git status --short` contains only the listed app/test files plus preserved docs.

- [x] Task 2: Tests first (AC: 1–4, 7)
  - [x] CREATE `tests/MyScreenRecorder.Platform.Linux.Tests/PreviewSpecTests.cs` (8 cases), `PreviewFrameReaderTests.cs` (3), `FfmpegPreviewTests.cs` (8). UPDATE `LinuxStartupGateTests.cs` with the preview gate test (total 9). CREATE `LinuxAppProcessPreviewTests.cs` (2 Integration cases P3/P4) and UPDATE `LinuxAppProcessTests.cs` to `public sealed partial class`, P2 expected height 618, and the improved `WaitForOwnWindow` returning `(Id, Width, Height, X, Y)` after activation and re-read (total 11). No new project/package/reference; reuse `IntegrationCollection`, `WriteExecutable`, cp-child fakes and existing helpers. Test authority: expectations from WPF `PreviewGrabber.cs`, architecture §5.7, `PreviewSpec`, `LinuxStartupGate`, `LinuxChildProcessLauncher.cs` and live X11 behavior; do not copy current output into expectations.
  - [x] Red/green evidence: planning's reference was built red/green during planning (builds failed before helpers were added; red-step details are in planning logs and error-log entries 1022–1033); this implementation applies the already-verified reference and verifies green with actual commands (no fake red output). Any red in implementation verification stops the story.
  - [x] Test rules: fake POSIX executables via `/bin/cp`/`WriteExecutable`; temp dirs created after `Assert.SkipWhen` and deleted in `Dispose`; every async call with a token uses `TestContext.Current.CancellationToken`; Integration cases clean only owned PIDs/XIDs/temp dirs; no Python/Pillow/Xlib/xdotool/headless dependency becomes a project test dependency (those remain planning-probe tools only).

- [x] Task 3: Preview primitives and gate in the Linux app (AC: 1, 3, 4)
  - [x] CREATE `PreviewSpec.cs` (`MaxThumbWidth = 476`, `MaxThumbHeight = 266`, `Thumbnail`, exact invariant arguments, `FrameBytes`, non-positive bounds `ArgumentOutOfRangeException`, empty/null display `ArgumentException`), `PreviewFrameReader.cs` (short-read assembly, false on clean EOF/partial frame), `FfmpegPreview.cs` (one child per start, generation + process identity, stderr drained, own byte buffer per frame, `Update`/`Tick`/`Dispose`, `Kill(entireProcessTree: true)`, silent catch paths).
  - [x] UPDATE `LinuxStartupGate.cs`: add `CanPreview = Session.Kind == SessionKind.X11 && CapabilityError is null && UsesParentDeathSignal`; change `CanStart` to `controllerCanStart && CanPreview` so REC policy is literally shared with preview.
  - [x] Keep D7 comments: only the non-obvious test native-wrapper summary comment is added; no restating comments in app files.

- [x] Task 4: XAML and composition in `MainWindow` (AC: 2, 3, 4)
  - [x] UPDATE `MainWindow.axaml`: insert the 480×270 bordered `Image x:Name="PreviewImage" Stretch="Uniform" RenderOptions.BitmapInterpolationMode="None"` between SOURCE and VIDEO QUALITY (matches WPF `MainWindow.xaml:24-27`).
  - [x] UPDATE `MainWindow.axaml.cs`: read `display` once and share it with `X11Grab` and `FfmpegPreview`; construct `_preview` only when `_controller` and resolved `ffmpegPath` are non-null using `Dispatcher.UIThread.Post` marshal and 250 ms `_previewTimer`; `SyncPreview` from `Render`, `OnOpened`, `OnPropertyChanged(WindowStateProperty)`, close request; stop preview before `PrepareCloseAsync`, restore on veto; `OnClosed` stops timers, disposes preview/bitmap then controller/session/audio; `ShowPreviewFrame` creates/reuses `WriteableBitmap` with `Bgra8888`/`AlphaFormat.Premul`/96 DPI and copies rows with `Marshal.Copy` into `locked.Address + y * locked.RowBytes`.
  - [x] Green checkpoints: Debug/Release builds 0/0; Linux non-Integration 170/0/0; Integration-only 17/0/0; full Linux 187/0/0 (0 skipped); solution non-Integration 472/0/0; Core 302/0/0; fix product code, never weaken owner-derived expectations; stop and report if a count differs.

- [x] Task 5: Guard checks, live probes and leftovers (AC: 1–4, 7)
  - [x] On a fresh copy of the current repository without bin/obj (`/tmp/opencode/3-2-impl-guards/repo`), run `run_guards.py` for G01–G28 one mutation at a time: build `tests/MyScreenRecorder.Platform.Linux.Tests` with `--no-incremental`, run the named test class/method with `DISPLAY=:0`; a compile failure is not a kill; record killing test and actual failure message per guard (see Testing Requirements). G28's harness replacement-count issue (planning error-log 1031) is corrected for the fresh copy and run separately if needed; no planned mutant is skipped.
  - [x] Reproduce/confirm the planning live probes M01–M05 on the reference/current app: ready window + MON 1 exact preview args (640×618), source change MON 2 + exact args + CPU (3.8 % `/proc`, 4.0 % `top`, 3.9 % in-app; ALL 7.2 % informational), REC/PAUSE/RESUME/STOP with preview alive and valid output, minimize/restore/normal close, app SIGKILL within 1 s, negative gates (Wayland, no setpriv, missing ffmpeg, capability fake) with no preview and existing messages. Record logs under `/tmp/opencode/3-2-planning/probes/` (planning run) and fresh guard outputs under `/tmp/opencode/3-2-impl-guards/`.
  - [x] Leftover hygiene: after tests/guards, `pgrep -a ffmpeg` prints nothing; no test apphost/TestHost remains; no `msr-preview-tests-*`, `msr-app-preview-*`, `msr-app-ready-*` temp dirs created by this run remain; kill/delete only identities created by this run; never delete unrelated `/tmp/opencode/3-2-planning`.

- [x] Task 6: Documents and later-story contracts (AC: 5–7)
  - [x] UPDATE `CLAUDE.md`: preview composition and helpers (`PreviewSpec`, `PreviewFrameReader`, `FfmpegPreview`), 480×270 panel between SOURCE and VIDEO QUALITY, 640×618 window, 250 ms retry, `CanPreview`/`CanStart`, stop on minimize/close with `Kill(entireProcessTree: true)`, new `Process` per start, continues during recording, no preview on Wayland/fallback/unsupported, silent failure, libXtst prerequisite for P3; test counts LinuxAppProcessTests 11 (P1–P4), LinuxStartupGateTests 9, Preview tests 8/3/8, Integration 17, Linux full 187, Linux non-Integration 170, solution non-Integration 472, Core 302.
  - [x] UPDATE `docs/planning/linux-build-architecture.md`: dated 2026-12-14 amendment note; §5.7 changed from future to implemented (exact args, size math, UI placement 480×270/640×618, panel `WriteableBitmap`, lifecycle on target/minimize/close/restore, new `Process` + `Kill(true)`, safety gate, silent failure + 250 ms retry, measured CPU, ALL 7.2 % informational, stderr drained, stdout deadlock not reproduced); §5.12 composition/tests; §6 preview evidence row. D1–D11 untouched.
  - [x] UPDATE `docs/planning/epics-linux-build.md`: story 3-2 Delivered paragraph and hand-offs (3-3 region target restarts preview automatically through controller `Target`; 3-4 overlays independent; 4-1 keeps beside-app ffmpeg copy item; L11 remains user gate for `done`). FR/NFR wording unchanged; historical 3-1 counts untouched.
  - [x] UPDATE tracker `3-2-live-preview: review` with dated comment; leave the 3-1 done line as-is. README unchanged.
  - [x] Affected-documents grep for old counts 452/150/165/15 and Linux-context 640×340 / "no preview"/"preview, region and overlays (3-x)" in current docs; update only false current statements. `docs/implementation/3-1-linux-main-window.md` remains untouched historical record (its references/out-of-scope statements about 3-2 are historical, not current claims); `docs/implementation/2-1`, `2-3`, `2-4` historical story records left as-is.

- [x] Task 7: Final verification, user Linux smoke and handover (AC: all)
  - [x] Debug and Release `--no-incremental` builds each 0/0; Linux non-Integration 170/0/0; Integration-only 17/0/0; full Linux 187/0/0; solution non-Integration 472/0/0 (three runs); Core 302/0/0; forbidden-path diff empty; `git diff -U0 -- src tests | grep -E '^\+\s*(//|///)'` prints nothing and the new untracked files contain only the test native-wrapper summary `X11Input` comment at `LinuxAppProcessPreviewTests.cs:236`.
  - [x] Guard/live evidence recorded below: G01–G28 killed on a fresh copy with killing test + actual failure message; planning M01–M05 live probes referenced; leftovers cleaned.
  - [x] Document/handover records: the orchestrator's review cycle ran `reviewer` (code/bug review, `doc-claims-check`, `pre-handover-review` four lenses): no blockers or majors; all minor/nit findings have outcomes in Review Findings below (P3 now asserts 618 height; CLAUDE/architecture wording fixed; close-veto and preview-during-REC recorded as code-shape/probe-only evidence; kill-failure propagation recorded as accepted residual). Error-log entries for 3-2: planning 1022–1033 plus 1034 for the pre-existing `FfmpegSegmentIntegrationTests.AC2` intermittent timing flake observed once and passing on rerun (not caused by preview; no code change). No commit, stage, push or MR.
  - [x] User-run L11 evidence: the user was asked to run the Task 7 L11 table on this machine with isolated HOME and on 2026-12-15 reported that all works (blanket attestation, no failures named); the evidence row below records the attestation. L11 is accepted; the orchestrator's review cycle completed with no blockers/majors (Review Findings below). Nothing was inferred beyond the user's statement.

    Isolation script:
    ```bash
    cd /home/timmy/Desktop/apps/MyScreenRecorder
    rm -rf /tmp/opencode/3-2-smoke
    mkdir -p /tmp/opencode/3-2-smoke/home/.config /tmp/opencode/3-2-smoke/home/Videos /tmp/opencode/3-2-smoke/evidence
    export PATH=/home/timmy/.dotnet:$PATH DOTNET_ROOT=/home/timmy/.dotnet DISPLAY=:0
    export HOME=/tmp/opencode/3-2-smoke/home XDG_CONFIG_HOME=/tmp/opencode/3-2-smoke/home/.config
    dotnet build MyScreenRecorder.sln -c Debug
    dotnet run --project src/MyScreenRecorder.Linux
    ```

    | # | Exact user step | Required expected result and evidence |
    |---|---|---|
    | L11 | Start with the isolation script; observe the preview panel; select MON 2 with `>`; minimize and restore; close. | The 480×270 bordered preview between SOURCE and VIDEO QUALITY shows MON 1 on start and follows MON 2 after `>`; `pgrep -af 'ffmpeg.*-framerate 4'` shows exactly one preview ffmpeg with `-video_size 2560x1440 -i :0+1920,0 -vf scale=473:266:flags=fast_bilinear`; `top -b -n 2 -d 1 -p <preview-pid>` second sample `%CPU ≤ 10`; minimize stops the preview (`pgrep` empty), restore shows a moving preview again with a new PID, close exits and `pgrep -a ffmpeg` prints nothing. Save terminal output/screenshot under `/tmp/opencode/3-2-smoke/evidence/`. |

    | UTC | Action | Command line | Observation | `top` second sample |
    |---|---|---|---|---|
    | L11 | 2026-12-15 | User ran L11 on the dev machine (isolated HOME script) and reported all works — blanket attestation, no per-step values or failures named. | Preview follows the selected source, minimize/restore/close behave and no ffmpeg remains (user attestation); CPU value not separately reported beyond the user's pass statement; planning/in-app measurement on MON 2 was 3.8–4.0 %. | pass (user attestation) |

## Dev Notes

### Read first (in this order)

1. `CLAUDE.md`: build/test commands, project direction, Linux test environment/fakes, D7 comment rule, resource/`finally`/event conventions.
2. `docs/planning/linux-build-architecture.md`: §2 D1/D3/D5/D6/D7/D10; §3.2/§3.3; §4 contracts; §5.1, §5.5–§5.7, §5.12; §6 verified facts. The launcher, locator, X11Grab and gate members are contracts, not suggestions.
3. `docs/planning/epics-linux-build.md`: §1 FR5/NFR6/NFR2; §2 working rules; §3 DoD; §5 L11; §6 story 3-2 and hand-offs; §7 sequencing.
4. `docs/implementation/3-1-linux-main-window.md` and `docs/implementation/2-2-linux-process-launcher.md`: 3-1 composition, close veto, gate; 2-2 shim PID and rewritten `StartInfo`.
5. This story: Decision Record, ACs, Contract Guardrail files. If a file, API or observed behavior differs, stop and report to the orchestrator rather than choosing silently.
6. Source before editing: `src/MyScreenRecorder.Linux/MainWindow.axaml(.cs)`, `LinuxStartupGate.cs`, `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs`, `src/MyScreenRecorder.Core/Recording/X11Grab.cs`, `FfmpegLocator.cs`, `src/MyScreenRecorder.Core/Controller/RecorderController.cs`, `src/MyScreenRecorder/Capture/PreviewGrabber.cs`, `src/MyScreenRecorder/MainWindow.xaml(.cs)`.
7. Tests and helpers: `tests/MyScreenRecorder.Platform.Linux.Tests/IntegrationCollection.cs`, `LinuxAppProcessTests.cs`, `LinuxChildProcessLauncherTests.cs`, `ProcessEnvironmentCollection.cs`, `LinuxStartupGateTests.cs`, plus the new files in Contract Guardrail.

### Boundaries (documented by architecture §3.2/§3.3; no crossing)

| Boundary | Status | Holds for this story |
|---|---|---|
| `src/MyScreenRecorder.Core` (`net10.0`, BCL + NAudio.Core) | documented, read-only | **Unchanged.** `RecorderController`, `X11Grab`, `FfmpegLocator`, `CaptureTarget`, `IChildProcessLauncher`, `RecordingSession` are consumed. No preview member, OS branch or UI dependency is added. |
| `src/MyScreenRecorder` (WPF) | documented reference | **Unchanged.** `PreviewGrabber`, `MainWindow.xaml(.cs)` are reference only; no WPF/WinForms type is imported into the Linux app or tests. |
| `src/MyScreenRecorder.Platform.Linux` | documented | **Unchanged.** The one launcher and `LinuxFfmpeg.LocatorOptions` are reused; `LinuxStartupGate` is in the Linux app, not moved into Platform.Linux. |
| `src/MyScreenRecorder.Linux` | documented UI + composition root | **Owns preview.** Adds `PreviewSpec`, `PreviewFrameReader`, `FfmpegPreview`; updates `LinuxStartupGate` (`CanPreview`), `MainWindow.axaml(.cs)`. References only Core, Platform.Linux and existing Avalonia 12.1.4; no new package or native interop in the app. |
| `tests/MyScreenRecorder.Platform.Linux.Tests` | documented test boundary | **Existing project only.** Adds preview unit files and P3/P4 in the partial `LinuxAppProcessTests`; reuse compile reference to the app and `InternalsVisibleTo`; no csproj change, no new project/package. |
| Core tests and TestHost | documented | **Unchanged.** No Core test edits and no test-only mode in the shipped app. |

Direction remains `Linux app → {Core, Platform.Linux, Avalonia}`, `Platform.Linux → Core`, `Linux tests → {Linux app, Platform.Linux}`. No Core UI edge, no WPF/Linux edge, no cycle. Preview reads `controller.Target` and never edits Core.

### Baseline contract anchors (`5057c36`; verify before editing)

| Contract | Exact baseline location and what the preview must honor |
|---|---|
| WPF preview constants/formula | `src/MyScreenRecorder/Capture/PreviewGrabber.cs:12-13` max 476×266; `:79-81` `Math.Min(1.0, …)` scale, `Math.Max(1, (int)Math.Round(…))` midpoint-to-even, never upscale; `:105-108` silent catch keeps last frame |
| WPF preview panel XAML | `src/MyScreenRecorder/MainWindow.xaml:24-27` bordered 480×270 `Image` named `PreviewImage`, `Stretch="Uniform"`, between SOURCE grid and VIDEO QUALITY grid |
| WPF preview start/source/close | `src/MyScreenRecorder/MainWindow.xaml.cs:120-121` set target and start when ready; `:160-166` source change sets `_preview.Target` and saves settings; `:439-448` `OnClosed` stops preview before session/audio disposal; `:415-419` minimize only hides overlays (Linux stops preview per §5.7) |
| Controller target/selection/region | `src/MyScreenRecorder.Core/Controller/RecorderController.cs:113-121` `Changed`, `Targets`, `SourceLabels`, `SourceIndex`, `Target => _targets[SourceIndex]`; `:151-159` `SelectSource` updates index, saves and `Refresh()`; `:203-211` `SetRegion` rebuilds targets, selects index `_monitors.Count + 1`, saves and `Refresh()` |
| Locator | `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs:28-36` cached `Resolve()` and existence check; preview takes the already-resolved absolute path, no second resolve |
| Launcher | `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs:13-27` docstring: shim PID, `Kill(entireProcessTree: true)`, wrapped/fallback failure modes; `:59-90` `Start` precondition (rooted `FileName`, `ArgumentList`, `UseShellExecute=false`); `:144-159` `Wrap` rewrites `StartInfo.FileName`/`ArgumentList` (why a new `Process` per start) |
| X11Grab | `src/MyScreenRecorder.Core/Recording/X11Grab.cs:12-30` display read once at construction, empty display throws `ArgumentException`; `InputArgs` formatting uses invariant culture; preview shares the same display string and formats bounds identically (`display + "+" + X + "," + Y`) |
| Linux MainWindow composition | baseline `src/MyScreenRecorder.Linux/MainWindow.axaml.cs:40-100` creates one launcher/catalog/factory/socket/grab/locator/audio/session/controller, resolves ffmpeg once, checks capabilities once, creates gate; `:144-165` `OnClosing` veto → `PrepareCloseAsync` → re-enter with `_closing`, `OnClosed` stops timers then disposes controller/session/audio |
| Linux gate | baseline `src/MyScreenRecorder.Linux/LinuxStartupGate.cs:19-24` `SetprivWarning`, `CanStart` predicate (X11, capability null, `UsesParentDeathSignal`); preview adds `CanPreview` and shares the predicate |

### Reference map: WPF preview → Linux preview

| WPF reference step | Linux 3-2 step | Kept/changed/dropped and reason |
|---|---|---|
| `PreviewGrabber.cs:12-13,79-81` max 476×266, no upscale, midpoint-to-even, min 1 | `PreviewSpec.Thumbnail` same constants/formula; `PreviewSpec.Create` formats exact args | Kept arithmetic and rounding; changed capture from GDI+ copy to ffmpeg x11grab + scale |
| `PreviewGrabber` timer every 250 ms grabs screen/thumb | `FfmpegPreview` persistent 4 fps rawvideo child; 250 ms `DispatcherTimer` retries a dead child | Changed mechanism (architecture §5.7 chooses ffmpeg stream; rejected per-tick XGetImage/per-frame ffmpeg); kept 250 ms cadence role |
| `PreviewGrabber` seek via `g.CopyFromScreen(bounds)` | `PreviewSpec` bounds → `-video_size WxH -i <display>+X,Y`; region bounds work automatically | Kept target bounds semantics; changed platform capture implementation |
| `PreviewGrabber` `NearestNeighbor` thumb drawing | panel `RenderOptions.BitmapInterpolationMode="None"`, ffmpeg `scale=…:flags=fast_bilinear` | Kept pixelated appearance; changed Avalonia rendering API (enum member `None`) |
| `MainWindow.xaml.cs:120-121,160-166` `Target` set and start on ready/source change | `MainWindow` `OnOpened` sets `_opened` and `SyncPreview()`; controller `Changed`/`Render` and `SyncPreview` update `FfmpegPreview.Update(_controller.Target, enabled)` | Kept target-driven start/restart; added explicit enabled state for minimize/close/pending-close |
| WPF keeps preview on minimize; only overlays hide (`:415-419`) | `SyncPreview` disables on `WindowState.Minimized` (and on restore re-enables with fresh process) | Changed to satisfy architecture §5.7/NFR6: no preview cost while minimized |
| `MainWindow.xaml:24-27` 480×270 bordered `PreviewImage` | same placement/size in Avalonia XAML, window 640×618; `WriteableBitmap` Bgra8888 Premul 96 DPI, `Marshal.Copy` rows | Kept placement/size/border; changed bitmap pipeline to Avalonia on UI thread |
| `PreviewGrabber` silent catch on frame failure (`:105-108`) | `FfmpegPreview` silent start/read/exit failures, last frame kept, 250 ms fresh retry, `_onFrame` catch in reader loop | Kept silent failure and status untouched; extended to process failures |
| WPF no startup gate (always WPF) | `LinuxStartupGate.CanPreview` X11 + capability null + parent-death; preview requires opened/non-minimized/no pending close | New Linux-only safety per D1/unreachable-ffmpeg/fallback launcher |
| `MainWindow.xaml.cs:439-448` `OnClosed` stops preview then session/audio | `OnClosing` stops preview before `PrepareCloseAsync`, restores on veto; `OnClosed` disposes preview, bitmap, controller, recording, audio in order | Kept disposal order and added close-request restore |
| WPF has no preview process kill semantics | `FfmpegPreview` new `Process` per start, `Kill(entireProcessTree: true)` on shim PID, generation + process identity | New per 2-2 hand-off/NFR2; prevents shim-only kill and stale callbacks |

### ⚠️ Trap 1 — WPF panel is between SOURCE and VIDEO QUALITY
Reality correction: the WPF preview `Border`/`Image` sits between the SOURCE grid and the VIDEO QUALITY grid at `src/MyScreenRecorder/MainWindow.xaml:24-27`, not inside the quality row. The Avalonia XAML must place the 480×270 bordered `Image` at exactly that position; P2 expects the resulting window height 618 (not 340).

### ⚠️ Trap 2 — Avalonia has no `Window.OnStateChanged` override
WPF overrides `OnStateChanged`; Avalonia does not expose that override. Subscribe via `OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)` and check `change.Property == WindowStateProperty`, then call `SyncPreview()`. Missing this leaves the preview running while minimized (G25) and prevents restore start.

### ⚠️ Trap 3 — Avalonia interpolation member is `None`, not `NearestNeighbor`
The XAML property is `RenderOptions.BitmapInterpolationMode="None"`; `NearestNeighbor` does not exist in Avalonia 12.1.4 and fails XAML compilation. Keep `Stretch="Uniform"` and the `PreviewImage` name used by code-behind.

### ⚠️ Trap 4 — `/proc/<pid>/task/<pid>/children` is thread-specific
A .NET process forks the preview child from the launcher's spawn thread; reading only `/proc/<pid>/task/<pid>/children` misses it. `LinuxAppProcessPreviewTests.AddDescendants` must enumerate every `/proc/<pid>/task/*/children` entry and recurse. Tests also match the exact preview arguments and `comm == "ffmpeg"` under the owned app PID, never by global name/title.

### ⚠️ Trap 5 — XTest exports and Muffin minimize semantics
The native entry points are `XTestFakeMotionEvent` and `XTestFakeButtonEvent` (`libXtst.so.6`), not `XTstFake*`; `XOpenDisplay`/`XDefaultScreen`/`XIconifyWindow`/`XFlush`/`XCloseDisplay` come from `libX11.so.6`. P3 skips only when the display/tools/libraries are absent (`libX11.so.6` and `libXtst.so.6`). Muffin minimize via `wmctrl` hidden is unreliable; use `XIconifyWindow` and wait for `xprop -id <xid> WM_STATE` containing `window state: Iconic`; restore with `wmctrl -i -a <xid>` and wait for a fresh preview PID. Window geometry must be re-read after `wmctrl -i -a` because Muffin can place a viewable window after its first map.

### ⚠️ Trap 6 — `Process.Id` is the shim shell PID
The 2-2 launcher wraps ffmpeg as `setpriv --pdeathsig KILL -- /bin/sh -c '…' sh …`; `Process.Id` is the `/bin/sh` PID. `Kill(false)` ends only the shell (ffmpeg gets one SIGTERM and exits on its own, after `Exited`), so always `Kill(entireProcessTree: true)` and assert both shim and ffmpeg PIDs disappear. Each start must create a new `Process`: after a failed wrapped `Start`, `ProcessStartInfo` is rewritten and reusing it fails.

### ⚠️ Trap 7 — Preview continues through recording and modal dialogs
The preview is independent of `Controls.RecEnabled`, controller busy state and modal dialogs. Never gate `FfmpegPreview` on `RecEnabled` or stop it when recording starts/pauses/stops; gate only on `CanPreview`, opened window, non-minimized window and no pending close. A live recording with a paused/resumed preview must keep the preview PID and produce a valid file.

### ⚠️ Trap 8 — Close request stops preview before `PrepareCloseAsync` and restores on veto
When close is requested, stop the preview and set the close-pending flag before awaiting `_controller.PrepareCloseAsync()`. If the close is vetoed (e.g. finalizing), clear the flag and call `SyncPreview()` to restart the preview. On `OnClosed`, stop the preview timer, dispose `FfmpegPreview` and the bitmap before controller/session/audio; `FfmpegPreview.Dispose` is idempotent and clears tracks.

### ⚠️ Trap 9 — Failure is silent and keeps the last frame
WPF `PreviewGrabber` swallows exception and keeps the last frame. `FfmpegPreview` must swallow spec/start/read/exit/callback errors without writing status, throwing on the UI thread, or clearing `PreviewImage.Source`; a partial frame is dropped by `PreviewFrameReader` and never displayed. The 250 ms timer calls `Tick()`, which starts a fresh `Process` if enabled and no child is running; an exited child is cleared by a posted stop that checks identity.

### ⚠️ Trap 10 — UI thread owns the bitmap
The background reader only reads bytes and posts through `_marshal` (`Dispatcher.UIThread.Post` in production). All `WriteableBitmap` creation, `PreviewImage.Source` assignment, `Lock()`, row copies and disposal happen on the UI thread in `ShowPreviewFrame`. Use `spec.Width * 4` bytes per row copied to `IntPtr.Add(locked.Address, y * locked.RowBytes)` because `RowBytes` may be padded; create a 96 DPI `PixelFormat.Bgra8888`/`AlphaFormat.Premul` bitmap and recreate only on size change; Avalonia has no `AddDirtyRect` call in this path.

### ⚠️ Trap 11 — Stale callbacks and shared buffers
Frames are delivered by posted callbacks that can run after a target change or stop. Each callback must check `IsCurrent(process, generation)` (not disposed, same generation, same `Process` reference); each exit callback must use the same check before stopping, or a stale exit stops the new preview. Because frames are posted asynchronously, `RunAsync` must allocate a new `byte[]` for the next read before posting the previous frame; reusing one buffer makes two queued frames show the same/latest bytes (G28).

### ⚠️ Trap 12 — Redirect all three streams and never `ReadToEndAsync`
Keep `RedirectStandardInput = true` (stdin open; no `-nostdin` or `-loglevel` in args), `RedirectStandardOutput = true` (frames), and drain stderr to `Stream.Null` via `BaseStream.CopyToAsync(Stream.Null)` awaited after the read loop. Never call `ReadToEndAsync` on stderr/stdout (would buffer indefinitely or deadlock). Planning reproduced no stdout deadlock with the pinned ffmpeg over 14 s (~4 fps, stderr ~4 KB buffered), but stderr is still drained so a verbose child cannot fill the pipe.

### Contract Guardrail

The following complete files are the implementation under test (copied verbatim from the verified reference `/tmp/opencode/3-2-planning/repo` and verified on the current branch). They were compiled and exercised there; the current repository compiles and passes the same tests. Public Core/Platform.Linux shapes are unchanged. If an implementation detail must differ, stop and report to the orchestrator; do not silently substitute another gate, event, argument or message.

`src/MyScreenRecorder.Linux/PreviewSpec.cs` (complete current file):

```csharp
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace MyScreenRecorder.Linux;

internal sealed class PreviewSpec
{
    private const int MaxThumbWidth = 476;
    private const int MaxThumbHeight = 266;

    private PreviewSpec(Rectangle bounds, string display)
    {
        if (string.IsNullOrEmpty(display)) throw new ArgumentException("The X11 display must not be empty.", nameof(display));
        var thumbnail = Thumbnail(bounds);
        Width = thumbnail.Width;
        Height = thumbnail.Height;
        Arguments = new[]
        {
            "-f", "x11grab",
            "-framerate", "4",
            "-draw_mouse", "1",
            "-video_size", bounds.Width.ToString(CultureInfo.InvariantCulture) + "x" + bounds.Height.ToString(CultureInfo.InvariantCulture),
            "-i", display + "+" + bounds.X.ToString(CultureInfo.InvariantCulture) + "," + bounds.Y.ToString(CultureInfo.InvariantCulture),
            "-vf", "scale=" + Width.ToString(CultureInfo.InvariantCulture) + ":" + Height.ToString(CultureInfo.InvariantCulture) + ":flags=fast_bilinear",
            "-f", "rawvideo",
            "-pix_fmt", "bgra",
            "pipe:1",
        };
    }

    internal int Width { get; }

    internal int Height { get; }

    internal int FrameBytes => Width * Height * 4;

    internal IReadOnlyList<string> Arguments { get; }

    internal static PreviewSpec Create(Rectangle bounds, string display) => new(bounds, display);

    internal static Size Thumbnail(Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "Preview bounds must have positive dimensions.");
        }

        double scale = Math.Min(1.0, Math.Min((double)MaxThumbWidth / bounds.Width, (double)MaxThumbHeight / bounds.Height));
        int width = Math.Max(1, (int)Math.Round(bounds.Width * scale));
        int height = Math.Max(1, (int)Math.Round(bounds.Height * scale));
        return new Size(width, height);
    }
}
```


`src/MyScreenRecorder.Linux/PreviewFrameReader.cs` (complete current file):

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MyScreenRecorder.Linux;

internal static class PreviewFrameReader
{
    internal static async Task<bool> ReadAsync(Stream stream, byte[] frame, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(frame);
        var offset = 0;
        while (offset < frame.Length)
        {
            var read = await stream.ReadAsync(frame.AsMemory(offset, frame.Length - offset), cancellationToken).ConfigureAwait(false);
            if (read == 0) return false;
            offset += read;
        }

        return true;
    }
}
```


`src/MyScreenRecorder.Linux/FfmpegPreview.cs` (complete current file):

```csharp
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Platform;

namespace MyScreenRecorder.Linux;

internal sealed class FfmpegPreview : IDisposable
{
    private readonly IChildProcessLauncher _launcher;
    private readonly string _ffmpegPath;
    private readonly string _display;
    private readonly Action<Action> _marshal;
    private readonly Action<PreviewSpec, byte[]> _onFrame;
    private CaptureTarget? _target;
    private Process? _process;
    private bool _enabled;
    private bool _disposed;
    private int _generation;

    internal FfmpegPreview(
        IChildProcessLauncher launcher,
        string ffmpegPath,
        string display,
        Action<Action> marshal,
        Action<PreviewSpec, byte[]> onFrame)
    {
        _launcher = launcher;
        _ffmpegPath = ffmpegPath;
        _display = display;
        _marshal = marshal;
        _onFrame = onFrame;
    }

    internal void Update(CaptureTarget? target, bool enabled)
    {
        if (_disposed) return;
        var changed = !ReferenceEquals(_target, target);
        _target = target;
        _enabled = enabled && target is not null;
        if (changed || !_enabled) StopChild();
        if (_enabled) StartChild();
    }

    internal void Tick()
    {
        if (!_disposed && _enabled) StartChild();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _enabled = false;
        _target = null;
        StopChild();
    }

    private void StartChild()
    {
        if (_process is not null || _target is null) return;
        PreviewSpec spec;
        try
        {
            spec = PreviewSpec.Create(_target.Bounds, _display);
        }
        catch
        {
            return;
        }

        var start = new ProcessStartInfo(_ffmpegPath)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in spec.Arguments) start.ArgumentList.Add(argument);
        var process = new Process { StartInfo = start };
        try
        {
            _launcher.Start(process);
        }
        catch
        {
            process.Dispose();
            return;
        }

        _process = process;
        var generation = ++_generation;
        _ = RunAsync(process, spec, generation);
    }

    private async Task RunAsync(Process process, PreviewSpec spec, int generation)
    {
        try
        {
            var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            var buffer = new byte[spec.FrameBytes];
            while (await PreviewFrameReader.ReadAsync(process.StandardOutput.BaseStream, buffer, default).ConfigureAwait(false))
            {
                var frame = buffer;
                buffer = new byte[spec.FrameBytes];
                try
                {
                    _marshal(() =>
                    {
                        if (IsCurrent(process, generation))
                        {
                            try { _onFrame(spec, frame); }
                            catch { }
                        }
                    });
                }
                catch
                {
                    break;
                }
            }

            await stderr.ConfigureAwait(false);
        }
        catch
        {
        }

        try
        {
            _marshal(() =>
            {
                if (IsCurrent(process, generation)) StopChild();
            });
        }
        catch
        {
        }
    }

    private bool IsCurrent(Process process, int generation)
    {
        return !_disposed && _generation == generation && ReferenceEquals(_process, process);
    }

    private void StopChild()
    {
        ++_generation;
        var process = _process;
        _process = null;
        if (process is null) return;
        try
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (Exception error) when ((error is InvalidOperationException or Win32Exception) && HasExited(process))
            {
            }

            try { process.WaitForExit(); }
            catch (InvalidOperationException) { }
        }
        finally
        {
            process.Dispose();
        }
    }

    private static bool HasExited(Process process)
    {
        try { return process.HasExited; }
        catch (InvalidOperationException) { return true; }
    }
}
```


`src/MyScreenRecorder.Linux/LinuxStartupGate.cs` (complete current file):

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

    internal bool CanPreview => Session.Kind == SessionKind.X11 && CapabilityError is null && UsesParentDeathSignal;

    internal bool CanStart(bool controllerCanStart)
    {
        return controllerCanStart && CanPreview;
    }
}
```


`src/MyScreenRecorder.Linux/MainWindow.axaml` (complete current file):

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

        <Border BorderBrush="{StaticResource FgBrush}" BorderThickness="2" Width="480" Height="270"
                HorizontalAlignment="Center" Margin="0,0,0,8">
            <Image x:Name="PreviewImage" Stretch="Uniform" RenderOptions.BitmapInterpolationMode="None" />
        </Border>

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


`src/MyScreenRecorder.Linux/MainWindow.axaml.cs` (complete current file):

```csharp
using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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
    private readonly FfmpegPreview? _preview;
    private readonly RecorderController? _controller;
    private readonly LinuxStartupGate _gate;
    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.MeterIntervalMs) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.StatusIntervalMs) };
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private WriteableBitmap? _previewBitmap;
    private bool _closing;
    private bool _closePending;
    private bool _opened;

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

        var display = Environment.GetEnvironmentVariable(SessionCheck.DisplayVariable) ?? string.Empty;
        _launcher = LinuxChildProcessLauncher.Create();
        _devices = new PactlDeviceCatalog();
        var platform = new PlatformServices(
            new PulseSimpleCaptureFactory(_devices),
            _devices,
            _launcher,
            new UnixSocketPipeFactory(),
            new X11Grab(display),
            LinuxFfmpeg.LocatorOptions);
        _audio = new AudioEngine(platform.AudioCaptures);
        _ffmpeg = new FfmpegLocator(platform.Ffmpeg);
        _recording = new RecordingSession(_audio, platform, _ffmpeg);
        var firstRun = !File.Exists(AppPaths.SettingsFile);
        var settings = Settings.Load();
        string? capabilityError = null;
        string? ffmpegPath = null;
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
            ffmpegPath = _ffmpeg.Resolve();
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
        if (_controller is not null && ffmpegPath is not null)
        {
            _preview = new FfmpegPreview(_launcher, ffmpegPath, display, action => Dispatcher.UIThread.Post(action), ShowPreviewFrame);
            _previewTimer.Tick += (_, _) => _preview.Tick();
        }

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

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _opened = true;
        _previewTimer.Start();
        SyncPreview();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty) SyncPreview();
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
        _closePending = true;
        SyncPreview();
        var close = _controller is null || await _controller.PrepareCloseAsync();
        if (close)
        {
            _closing = true;
            Close();
        }
        else
        {
            _closePending = false;
            SyncPreview();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _opened = false;
        _meterTimer.Stop();
        _statusTimer.Stop();
        _previewTimer.Stop();
        _preview?.Dispose();
        PreviewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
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
            SyncPreview();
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
        SyncPreview();
    }

    private void SyncPreview()
    {
        _preview?.Update(
            _controller?.Target,
            _opened && !_closePending && WindowState != WindowState.Minimized && _gate.CanPreview);
    }

    private void ShowPreviewFrame(PreviewSpec spec, byte[] bytes)
    {
        if (_previewBitmap is null || _previewBitmap.PixelSize.Width != spec.Width || _previewBitmap.PixelSize.Height != spec.Height)
        {
            PreviewImage.Source = null;
            _previewBitmap?.Dispose();
            _previewBitmap = new WriteableBitmap(
                new PixelSize(spec.Width, spec.Height),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
            PreviewImage.Source = _previewBitmap;
        }

        using var locked = _previewBitmap.Lock();
        var rowBytes = spec.Width * 4;
        for (var y = 0; y < spec.Height; y++)
        {
            Marshal.Copy(bytes, y * rowBytes, IntPtr.Add(locked.Address, y * locked.RowBytes), rowBytes);
        }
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


`tests/MyScreenRecorder.Platform.Linux.Tests/PreviewSpecTests.cs` (complete current file):

```csharp
using System;
using System.Drawing;
using System.Linq;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PreviewSpecTests
{
    [Fact]
    public void Monitor_two_uses_the_exact_architecture_arguments_and_bgra_frame_size()
    {
        var spec = PreviewSpec.Create(new Rectangle(1920, 0, 2560, 1440), ":0");

        Assert.Equal(473, spec.Width);
        Assert.Equal(266, spec.Height);
        Assert.Equal(503272, spec.FrameBytes);
        Assert.Equal(new[]
        {
            "-f", "x11grab",
            "-framerate", "4",
            "-draw_mouse", "1",
            "-video_size", "2560x1440",
            "-i", ":0+1920,0",
            "-vf", "scale=473:266:flags=fast_bilinear",
            "-f", "rawvideo",
            "-pix_fmt", "bgra",
            "pipe:1",
        }, spec.Arguments);
    }

    [Fact]
    public void All_monitors_fit_width_without_upscaling_or_changing_the_aspect_ratio()
    {
        var spec = PreviewSpec.Create(new Rectangle(0, 0, 6400, 1440), ":0");

        Assert.Equal(new Size(476, 107), new Size(spec.Width, spec.Height));
        Assert.Equal("scale=476:107:flags=fast_bilinear", spec.Arguments[11]);
        Assert.Equal(203728, spec.FrameBytes);
    }

    [Fact]
    public void Small_and_odd_sources_are_never_upscaled()
    {
        Assert.Equal(new Size(3, 5), PreviewSpec.Thumbnail(new Rectangle(0, 0, 3, 5)));
        Assert.Equal(new Size(476, 266), PreviewSpec.Thumbnail(new Rectangle(0, 0, 476, 266)));
    }

    [Fact]
    public void Thumbnail_rounding_is_midpoint_to_even_like_the_WPF_owner()
    {
        Assert.Equal(new Size(476, 100), PreviewSpec.Thumbnail(new Rectangle(0, 0, 952, 201)));
    }

    [Fact]
    public void Negative_offsets_and_dimensions_are_formatted_invariantly()
    {
        var spec = PreviewSpec.Create(new Rectangle(-1921, 117, 1920, 1080), ":0");

        Assert.Equal("1920x1080", spec.Arguments[7]);
        Assert.Equal(":0+-1921,117", spec.Arguments[9]);
        Assert.Equal("scale=473:266:flags=fast_bilinear", spec.Arguments[11]);
    }

    [Fact]
    public void Non_positive_capture_dimensions_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PreviewSpec.Create(new Rectangle(0, 0, 0, 1080), ":0"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PreviewSpec.Create(new Rectangle(0, 0, -2, 1080), ":0"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PreviewSpec.Create(new Rectangle(0, 0, 1920, 0), ":0"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PreviewSpec.Create(new Rectangle(0, 0, 1920, -2), ":0"));
    }

    [Fact]
    public void Empty_display_is_rejected_like_X11Grab()
    {
        Assert.Throws<ArgumentException>(() => PreviewSpec.Create(new Rectangle(0, 0, 1920, 1080), string.Empty));
        Assert.Throws<ArgumentException>(() => PreviewSpec.Create(new Rectangle(0, 0, 1920, 1080), null!));
    }

    [Fact]
    public void Arguments_are_an_independent_snapshot()
    {
        var spec = PreviewSpec.Create(new Rectangle(0, 0, 1920, 1080), ":0");

        Assert.Equal(17, spec.Arguments.Count);
        Assert.NotSame(spec.Arguments, PreviewSpec.Create(new Rectangle(0, 0, 1920, 1080), ":0").Arguments);
        Assert.Equal("pipe:1", spec.Arguments.Last());
        Assert.Equal(spec.FrameBytes, spec.Width * spec.Height * 4);
    }
}
```


`tests/MyScreenRecorder.Platform.Linux.Tests/PreviewFrameReaderTests.cs` (complete current file):

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PreviewFrameReaderTests
{
    [Fact]
    public async Task Complete_frames_are_assembled_across_short_reads()
    {
        var stream = new ChunkedStream(new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, 2);
        var first = new byte[6];
        var second = new byte[6];

        Assert.True(await PreviewFrameReader.ReadAsync(stream, first, TestContext.Current.CancellationToken));
        Assert.True(await PreviewFrameReader.ReadAsync(stream, second, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 0, 1, 2, 3, 4, 5 }, first);
        Assert.Equal(new byte[] { 6, 7, 8, 9, 10, 11 }, second);
    }

    [Fact]
    public async Task Clean_eof_before_a_frame_returns_false()
    {
        var stream = new ChunkedStream(Array.Empty<byte>(), 2);
        var frame = new byte[4];

        Assert.False(await PreviewFrameReader.ReadAsync(stream, frame, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Partial_final_frame_returns_false_without_padding_the_remainder()
    {
        var stream = new ChunkedStream(new byte[] { 1, 2, 3 }, 2);
        var frame = new byte[] { 9, 9, 9, 9 };

        Assert.False(await PreviewFrameReader.ReadAsync(stream, frame, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 1, 2, 3, 9 }, frame);
    }

    private sealed class ChunkedStream : Stream
    {
        private readonly byte[] _bytes;
        private readonly int _chunk;
        private int _position;

        internal ChunkedStream(byte[] bytes, int chunk)
        {
            _bytes = bytes;
            _chunk = chunk;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            var count = Math.Min(Math.Min(buffer.Length, _chunk), _bytes.Length - _position);
            _bytes.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(Read(buffer.Span));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
```


`tests/MyScreenRecorder.Platform.Linux.Tests/FfmpegPreviewTests.cs` (complete current file):

```csharp
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Linux;
using MyScreenRecorder.Platform;
using MyScreenRecorder.Platform.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class FfmpegPreviewTests : IDisposable
{
    private const int StartLines = 19;
    private DirectoryInfo? _root;
    private LinuxChildProcessLauncher? _launcher;

    public FfmpegPreviewTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the preview child uses the POSIX launcher and shell");
        _root = Directory.CreateTempSubdirectory("msr-preview-tests-");
        _launcher = LinuxChildProcessLauncher.Create();
        Assert.True(_launcher.UsesParentDeathSignal, "setpriv with --pdeathsig not found on PATH");
    }

    [Fact]
    public async Task Start_passes_the_spec_verbatim_delivers_a_whole_frame_and_dispose_kills_the_tree()
    {
        var script = Script("frame.sh", out var log, "/usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010'\n/bin/sleep 30\n");
        var target = Target(2, 1);
        var completed = new TaskCompletionSource<(PreviewSpec Spec, byte[] Bytes)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var preview = Preview(script, (spec, bytes) => completed.TrySetResult((spec, bytes)));
        int[] pids;
        try
        {
            preview.Update(target, true);
            var frame = await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await WaitForLines(log, StartLines);

            Assert.Equal(2, frame.Spec.Width);
            Assert.Equal(1, frame.Spec.Height);
            Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, frame.Bytes);
            var lines = File.ReadAllLines(log);
            Assert.Equal(PreviewSpec.Create(target.Bounds, ":0").Arguments, lines.Skip(2).Take(StartLines - 2));
            pids = lines.Take(2).Select(int.Parse).ToArray();
        }
        finally
        {
            preview.Dispose();
        }

        foreach (var pid in pids) Assert.True(LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(2)), "preview PID remained: " + pid);
    }

    [Fact]
    public async Task Target_change_kills_the_old_tree_while_an_unchanged_target_does_not_restart()
    {
        var script = Script("target.sh", out var log, "/bin/sleep 30\n");
        var preview = Preview(script, (_, _) => { });
        var first = Target(2, 1);
        try
        {
            preview.Update(first, true);
            await WaitForLines(log, StartLines);
            preview.Update(first, true);
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Assert.Equal(StartLines, File.ReadAllLines(log).Length);
            var oldPids = File.ReadAllLines(log).Take(2).Select(int.Parse).ToArray();

            preview.Update(Target(4, 2), true);
            await WaitForLines(log, StartLines * 2);
            foreach (var pid in oldPids) Assert.True(LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(2)), "old preview PID remained: " + pid);
            var all = File.ReadAllLines(log);
            Assert.Equal("4x2", all[StartLines + 2 + 7]);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task Disabling_stops_and_reenabling_starts_a_new_process()
    {
        var script = Script("enable.sh", out var log, "/bin/sleep 30\n");
        var preview = Preview(script, (_, _) => { });
        var target = Target(2, 1);
        try
        {
            preview.Update(target, true);
            await WaitForLines(log, StartLines);
            var oldPids = File.ReadAllLines(log).Take(2).Select(int.Parse).ToArray();
            preview.Update(target, false);
            foreach (var pid in oldPids) Assert.True(LinuxChildProcessLauncherTests.WaitGone(pid, TimeSpan.FromSeconds(2)), "disabled preview PID remained: " + pid);

            preview.Update(target, true);
            await WaitForLines(log, StartLines * 2);
            var current = File.ReadAllLines(log).Skip(StartLines).Take(2).Select(int.Parse).ToArray();
            Assert.True(current.All(LinuxChildProcessLauncherTests.Alive), "the resumed preview tree is not alive");
            Assert.NotEqual(oldPids[0], current[0]);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task Unexpected_exit_is_quiet_until_Tick_retries_with_a_new_process()
    {
        var script = Script("exit.sh", out var log, "exit 0\n");
        var actions = new ConcurrentQueue<Action>();
        var preview = new FfmpegPreview(_launcher!, script, ":0", actions.Enqueue, (_, _) => { });
        try
        {
            preview.Update(Target(2, 1), true);
            await WaitForLines(log, StartLines);
            await WaitUntil(() => actions.Count >= 1);
            while (actions.TryDequeue(out var action)) action();
            Assert.Equal(StartLines, File.ReadAllLines(log).Length);

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (File.ReadAllLines(log).Length < StartLines * 2 && DateTime.UtcNow < deadline)
            {
                preview.Tick();
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
            Assert.Equal(StartLines * 2, File.ReadAllLines(log).Length);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task A_failed_start_does_not_reuse_the_rewritten_process()
    {
        var script = Script("retry.sh", out _, "/usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010'\n/bin/sleep 30\n");
        var launcher = new FailOnceLauncher();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preview = new FfmpegPreview(launcher, script, ":0", action => action(), (_, _) => completed.TrySetResult());
        try
        {
            preview.Update(Target(2, 1), true);
            Assert.Single(launcher.Starts);
            preview.Tick();
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            Assert.Equal(2, launcher.Starts.Count);
            Assert.NotSame(launcher.Starts[0], launcher.Starts[1]);
            Assert.Equal(script, launcher.Starts[1].StartInfo.FileName);
            Assert.True(launcher.Starts[1].StartInfo.RedirectStandardInput);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview()
    {
        var script = Script(
            "stale.sh",
            out var log,
            "case \"$8\" in\n2x1) /usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010' ;;\nesac\n/bin/sleep 30\n");
        var actions = new ConcurrentQueue<Action>();
        var delivered = 0;
        var preview = new FfmpegPreview(_launcher!, script, ":0", actions.Enqueue, (_, _) => ++delivered);
        try
        {
            preview.Update(Target(2, 1), true);
            await WaitForLines(log, StartLines);
            await WaitUntil(() => actions.Count >= 1);
            preview.Update(Target(4, 2), true);
            await WaitForLines(log, StartLines * 2);
            await WaitUntil(() => actions.Count >= 2);
            while (actions.TryDequeue(out var action)) action();

            Assert.Equal(0, delivered);
            var currentPids = File.ReadAllLines(log).Skip(StartLines).Take(2).Select(int.Parse);
            Assert.All(currentPids, pid => Assert.True(LinuxChildProcessLauncherTests.Alive(pid), "a stale exit stopped the new preview"));
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task Each_queued_frame_owns_a_distinct_buffer()
    {
        var script = Script(
            "buffers.sh",
            out _,
            "/usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010'\n/usr/bin/printf '\\010\\007\\006\\005\\004\\003\\002\\001'\n/bin/sleep 30\n");
        var actions = new ConcurrentQueue<Action>();
        var frames = new List<byte[]>();
        var preview = new FfmpegPreview(_launcher!, script, ":0", actions.Enqueue, (_, bytes) => frames.Add(bytes));
        try
        {
            preview.Update(Target(2, 1), true);
            await WaitUntil(() => actions.Count >= 2);
            Assert.True(actions.TryDequeue(out var first));
            Assert.True(actions.TryDequeue(out var second));
            first();
            second();

            Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, frames[0]);
            Assert.Equal(new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 }, frames[1]);
            Assert.NotSame(frames[0], frames[1]);
        }
        finally
        {
            preview.Dispose();
        }
    }

    [Fact]
    public async Task More_than_a_pipe_of_stderr_is_drained_before_the_frame()
    {
        var script = Script(
            "stderr.sh",
            out _,
            "/bin/dd if=/dev/zero bs=1048576 count=1 status=none 1>&2\n/usr/bin/printf '\\001\\002\\003\\004\\005\\006\\007\\010'\n/bin/sleep 30\n");
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preview = Preview(script, (_, _) => completed.TrySetResult());
        try
        {
            preview.Update(Target(2, 1), true);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        finally
        {
            preview.Dispose();
        }
    }

    public void Dispose()
    {
        _root?.Delete(recursive: true);
    }

    private FfmpegPreview Preview(string script, Action<PreviewSpec, byte[]> onFrame)
    {
        return new FfmpegPreview(_launcher!, script, ":0", action => action(), onFrame);
    }

    private string Script(string name, out string log, string body)
    {
        var path = Path.Combine(_root!.FullName, name);
        log = path + ".log";
        LinuxChildProcessLauncherTests.WriteExecutable(
            path,
            "#!/bin/sh\ntrap '' TERM\nprintf '%s\\n' \"$$\" \"$PPID\" \"$@\" >> '" + log + "'\n" + body);
        return path;
    }

    private static CaptureTarget Target(int width, int height)
    {
        return new CaptureTarget(TargetKind.Monitor, new System.Drawing.Rectangle(1920, 0, width, height), "test", new[] { 1 });
    }

    private static async Task WaitForLines(string path, int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path) && File.ReadAllLines(path).Length >= count) return;
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        Assert.True(File.Exists(path) && File.ReadAllLines(path).Length >= count, "the fake preview did not log " + count + " lines");
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        Assert.True(condition(), "the asynchronous preview condition was not reached within 5 s");
    }

    private sealed class FailOnceLauncher : IChildProcessLauncher
    {
        internal List<Process> Starts { get; } = new();

        public void Start(Process process)
        {
            Starts.Add(process);
            if (Starts.Count == 1)
            {
                process.StartInfo.FileName = "/usr/bin/setpriv";
                throw new Win32Exception("planned start failure");
            }
            process.Start();
        }
    }
}
```


`tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs` (complete current file):

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed partial class LinuxAppProcessTests
{
    [Fact]
    public async Task Preview_follows_source_stops_on_minimize_and_dies_on_normal_close()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless(OnPath("xprop"), "needs xprop on PATH");
        Assert.SkipUnless(OnPath("wmctrl"), "needs wmctrl on PATH");
        Assert.SkipUnless(X11Input.Available(), "needs libX11.so.6 and libXtst.so.6");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var home = Directory.CreateTempSubdirectory("msr-app-preview-");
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
            Assert.Equal(618, window.Height);
            var first = await WaitForPreview(process.Id, MonitorOnePreviewArguments());
            X11Input.Click(window.X + 616, window.Y + 54);
            var second = await WaitForPreview(process.Id, MonitorTwoPreviewArguments(), first.Id);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(first.Id, TimeSpan.FromSeconds(2)), "the MON 1 preview ffmpeg survived the source change");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(first.ParentId, TimeSpan.FromSeconds(2)), "the MON 1 preview shell survived the source change");

            X11Input.Iconify(window.Id);
            await WaitForWmState(window.Id, "Iconic");
            await WaitForNoPreview(process.Id);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(second.Id, TimeSpan.FromSeconds(2)), "the minimized preview ffmpeg remained");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(second.ParentId, TimeSpan.FromSeconds(2)), "the minimized preview shell remained");
            var restored = await RunToolAsync("wmctrl", "-i", "-a", window.Id);
            Assert.Equal(0, restored.ExitCode);
            var third = await WaitForPreview(process.Id, MonitorTwoPreviewArguments(), second.Id);
            Assert.NotEqual(second.Id, third.Id);

            var closed = await RunToolAsync("wmctrl", "-i", "-c", window.Id);
            Assert.Equal(0, closed.ExitCode);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal(0, process.ExitCode);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(third.Id, TimeSpan.FromSeconds(2)), "the preview ffmpeg survived normal close");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(third.ParentId, TimeSpan.FromSeconds(2)), "the preview shell survived normal close");
            Assert.Equal(string.Empty, await stdout);
            Assert.Equal(string.Empty, await stderr);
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

    [Fact]
    public async Task Preview_ffmpeg_dies_within_one_second_when_the_app_is_killed()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")), "needs an X11 session (DISPLAY)");
        Assert.SkipUnless(OnPath("xwininfo"), "needs xwininfo on PATH");
        Assert.SkipUnless(OnPath("xprop"), "needs xprop on PATH");
        Assert.SkipUnless(OnPath("wmctrl"), "needs wmctrl on PATH");
        Assert.SkipUnless((await RunXwininfoAsync("-root")).ExitCode == 0, "needs a reachable X server (DISPLAY)");
        var home = Directory.CreateTempSubdirectory("msr-app-preview-kill-");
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
        try
        {
            await WaitForOwnWindow(process.Id);
            var preview = await WaitForPreview(process.Id, MonitorOnePreviewArguments());
            process.Kill();
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(preview.Id, TimeSpan.FromSeconds(1)), "the preview ffmpeg survived SIGKILL of the app");
            Assert.True(LinuxChildProcessLauncherTests.WaitGone(preview.ParentId, TimeSpan.FromSeconds(1)), "the preview shell survived SIGKILL of the app");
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

    private static string[] MonitorOnePreviewArguments()
    {
        return PreviewArguments("1920x1080", ":0+0,116", "scale=473:266:flags=fast_bilinear");
    }

    private static string[] MonitorTwoPreviewArguments()
    {
        return PreviewArguments("2560x1440", ":0+1920,0", "scale=473:266:flags=fast_bilinear");
    }

    private static string[] PreviewArguments(string videoSize, string input, string scale)
    {
        return new[]
        {
            Path.Combine(AppDirectory(), "ffmpeg"),
            "-f", "x11grab",
            "-framerate", "4",
            "-draw_mouse", "1",
            "-video_size", videoSize,
            "-i", input,
            "-vf", scale,
            "-f", "rawvideo",
            "-pix_fmt", "bgra",
            "pipe:1",
        };
    }

    private static async Task<PreviewProcess> WaitForPreview(int appPid, string[] expectedArguments, params int[] excludedPids)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        PreviewProcess[] candidates = Array.Empty<PreviewProcess>();
        while (DateTime.UtcNow < deadline)
        {
            candidates = PreviewProcesses(appPid).Where(preview => !excludedPids.Contains(preview.Id)).ToArray();
            var match = candidates.SingleOrDefault(preview => preview.Arguments.SequenceEqual(expectedArguments));
            if (match is not null) return match;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        var actual = string.Join("\n", candidates.Select(preview => preview.Id + ": " + string.Join(" ", preview.Arguments)));
        Assert.Fail("the owned preview ffmpeg did not appear with the exact arguments; candidates:\n" + actual);
        return null!;
    }

    private static async Task WaitForNoPreview(int appPid)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (PreviewProcesses(appPid).Count == 0) return;
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        Assert.Empty(PreviewProcesses(appPid));
    }

    private static IReadOnlyList<PreviewProcess> PreviewProcesses(int appPid)
    {
        var result = new List<PreviewProcess>();
        foreach (var pid in DescendantIds(appPid))
        {
            try
            {
                if (LinuxChildProcessLauncherTests.Comm(pid) != "ffmpeg") continue;
                var arguments = File.ReadAllText($"/proc/{pid}/cmdline").Split('\0', StringSplitOptions.RemoveEmptyEntries);
                result.Add(new PreviewProcess(pid, ParentPid(pid), arguments));
            }
            catch (IOException)
            {
            }
            catch (ArgumentException)
            {
            }
        }
        return result;
    }

    private static HashSet<int> DescendantIds(int pid)
    {
        var result = new HashSet<int>();
        AddDescendants(pid, result);
        return result;
    }

    private static void AddDescendants(int pid, HashSet<int> result)
    {
        string[] taskDirectories;
        try { taskDirectories = Directory.GetDirectories($"/proc/{pid}/task"); }
        catch (IOException) { return; }
        foreach (var taskDirectory in taskDirectories)
        {
            string text;
            try { text = File.ReadAllText(Path.Combine(taskDirectory, "children")); }
            catch (IOException) { continue; }
            foreach (var child in text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse))
            {
                if (result.Add(child)) AddDescendants(child, result);
            }
        }
    }

    private static int ParentPid(int pid)
    {
        var stat = File.ReadAllText($"/proc/{pid}/stat");
        return int.Parse(stat[(stat.LastIndexOf(')') + 2)..].Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task WaitForWmState(string id, string expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var state = await RunToolAsync("xprop", "-id", id, "WM_STATE");
            if (state.ExitCode == 0 && state.Output.Contains("window state: " + expected, StringComparison.Ordinal)) return;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        var actual = await RunToolAsync("xprop", "-id", id, "WM_STATE");
        Assert.Contains("window state: " + expected, actual.Output, StringComparison.Ordinal);
    }

    private sealed record PreviewProcess(int Id, int ParentId, string[] Arguments);

    /// <summary>Owns short X11 connections for absolute XTest clicks and iconify requests; returns request status to xUnit assertions and closes each connection in finally.</summary>
    private static class X11Input
    {
        internal static bool Available()
        {
            var x11 = NativeLibrary.TryLoad("libX11.so.6", out var x11Handle);
            var xtst = NativeLibrary.TryLoad("libXtst.so.6", out var xtstHandle);
            if (x11) NativeLibrary.Free(x11Handle);
            if (xtst) NativeLibrary.Free(xtstHandle);
            return x11 && xtst;
        }

        internal static void Click(int x, int y)
        {
            var display = XOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            try
            {
                Assert.NotEqual(0, XTestFakeMotionEvent(display, XDefaultScreen(display), x, y, 0));
                Assert.NotEqual(0, XTestFakeButtonEvent(display, 1, true, 0));
                Assert.NotEqual(0, XTestFakeButtonEvent(display, 1, false, 0));
                XFlush(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }

        internal static void Iconify(string id)
        {
            var display = XOpenDisplay(null);
            Assert.NotEqual(IntPtr.Zero, display);
            try
            {
                Assert.NotEqual(0, XIconifyWindow(display, Convert.ToUInt64(id[2..], 16), XDefaultScreen(display)));
                XFlush(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }

        [DllImport("libX11.so.6")]
        private static extern IntPtr XOpenDisplay(string? name);

        [DllImport("libX11.so.6")]
        private static extern int XDefaultScreen(IntPtr display);

        [DllImport("libX11.so.6")]
        private static extern int XIconifyWindow(IntPtr display, ulong window, int screenNumber);

        [DllImport("libX11.so.6")]
        private static extern int XFlush(IntPtr display);

        [DllImport("libX11.so.6")]
        private static extern int XCloseDisplay(IntPtr display);

        [DllImport("libXtst.so.6")]
        private static extern int XTestFakeMotionEvent(IntPtr display, int screenNumber, int x, int y, ulong delay);

        [DllImport("libXtst.so.6")]
        private static extern int XTestFakeButtonEvent(IntPtr display, uint button, bool isPress, ulong delay);
    }
}
```


`tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs` (complete current file):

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
public sealed partial class LinuxAppProcessTests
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
        var start = CreateStartInfo(environment =>
        {
            Set(environment, "DISPLAY", ":99");
            Set(environment, "XDG_SESSION_TYPE", "x11");
            Set(environment, "WAYLAND_DISPLAY", null);
        });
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
            Assert.Equal(618, window.Height);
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

    private static async Task<(string Id, int Width, int Height, int X, int Y)> WaitForOwnWindow(int pid)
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
                    await RunToolAsync("wmctrl", "-i", "-a", id);
                    await Task.Delay(250, TestContext.Current.CancellationToken);
                    var settled = await RunXwininfoAsync("-id", id);
                    return (
                        id,
                        ReadDimension(settled.Output, "Width:"),
                        ReadDimension(settled.Output, "Height:"),
                        ReadDimension(settled.Output, "Absolute upper-left X:"),
                        ReadDimension(settled.Output, "Absolute upper-left Y:"));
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
            bool alive;
            try
            {
                using var app = Process.GetProcessById(pid);
                alive = !app.HasExited;
            }
            catch (ArgumentException)
            {
                alive = false;
            }
            Assert.True(alive, "the app exited before its idle captures appeared");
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


`tests/MyScreenRecorder.Platform.Linux.Tests/LinuxStartupGateTests.cs` (complete current file):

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

    [Fact]
    public void Preview_gate_requires_X11_capability_and_parent_death_signal_without_controller_state()
    {
        Assert.True(Gate().CanPreview);
        Assert.False(Gate(SessionKind.Wayland).CanPreview);
        Assert.False(Gate(SessionKind.NoDisplay).CanPreview);
        Assert.False(Gate(capabilityError: "ERROR: capability").CanPreview);
        Assert.False(Gate(parentDeathSignal: false).CanPreview);
    }

    private static LinuxStartupGate Gate(SessionKind kind = SessionKind.X11, string? capabilityError = null, bool parentDeathSignal = true)
    {
        return new LinuxStartupGate(new SessionCheckResult(kind, kind == SessionKind.Wayland ? SessionCheck.WaylandMessage : null), capabilityError, parentDeathSignal);
    }
}
```


### File Structure Requirements

CREATE (only these new files):
- `src/MyScreenRecorder.Linux/PreviewSpec.cs`
- `src/MyScreenRecorder.Linux/PreviewFrameReader.cs`
- `src/MyScreenRecorder.Linux/FfmpegPreview.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PreviewSpecTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PreviewFrameReaderTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/FfmpegPreviewTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs`
- `docs/implementation/3-2-live-preview.md`

UPDATE:
- `src/MyScreenRecorder.Linux/LinuxStartupGate.cs`
- `src/MyScreenRecorder.Linux/MainWindow.axaml`
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxStartupGateTests.cs`
- `CLAUDE.md`
- `docs/planning/linux-build-architecture.md`
- `docs/planning/epics-linux-build.md`
- `docs/implementation/sprint-status.yaml` (only the `3-2-live-preview` line)

PRESERVED pre-existing uncommitted edits (not ours, not reverted): `docs/implementation/3-1-linux-main-window.md` and the existing `3-1`/tracker lines in `docs/implementation/sprint-status.yaml`.

UNCHANGED / forbidden paths (diff must be empty): `src/MyScreenRecorder` (WPF), `src/MyScreenRecorder.Core`, `src/MyScreenRecorder.Platform.Linux`, `tests/MyScreenRecorder.Core.Tests`, `tests/MyScreenRecorder.Platform.Linux.TestHost`, `MyScreenRecorder.sln`, csproj files, `README.md`, `build.ps1`, `.github/`, `global.json`, `.gitignore`.

### Testing Requirements

Commands (run from repo root with `export PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet DISPLAY=:0`):

```bash
dotnet build MyScreenRecorder.sln -c Debug --no-incremental
dotnet build MyScreenRecorder.sln -c Release --no-incremental
dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-not-trait "Category=Integration"
dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-trait "Category=Integration"
dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
dotnet test --project tests/MyScreenRecorder.Core.Tests
```

Expected counts on the dev machine:

| Group | Count | Cases |
|---|---:|---|
| `PreviewSpecTests` | 8 | exact MON 2 args and 503272 bytes; ALL 476×107 / 203728 / no upscale; small/odd never upscaled; midpoint-to-even rounding; negative offsets invariant formatting; non-positive dimensions rejected; empty/null display rejected; arguments independent snapshot and frame size |
| `PreviewFrameReaderTests` | 3 | complete frames across short reads; clean EOF false; partial final frame false without padding remainder |
| `FfmpegPreviewTests` | 8 | start passes spec verbatim, delivers whole frame, dispose kills tree; target change kills old tree while unchanged target doesn't restart; disabling stops and re-enabling starts new process; unexpected exit quiet until Tick retries new process; failed start does not reuse rewritten Process; stale frame/exit callbacks cannot affect restarted preview; each queued frame owns distinct buffer; >pipe stderr drained before frame |
| `LinuxStartupGateTests` | 9 | previous 8 + preview gate requires X11, null capability and parent-death without controller state |
| `LinuxAppProcessTests` | 11 | previous 9 + P3 `Preview_follows_source_stops_on_minimize_and_dies_on_normal_close`, P4 `Preview_ffmpeg_dies_within_one_second_when_the_app_is_killed` (in `LinuxAppProcessPreviewTests.cs`) |
| Integration overall | 17 | 15 from before + P3/P4 |
| Linux non-Integration | 170 | 150 + 20 |
| Full Linux | 187 | 170 + 17 Integration, 0 skipped on dev machine |
| Solution non-Integration | 472 | 452 + 20 |
| Core | 302 | unchanged |

No xUnit pixel-comparison, visual-screenshot or CPU-threshold assertion is added; CPU/visual behavior is covered by the live M01–M05 probes and user L11.

#### Guard checks G01–G28 (fresh copy required; compile failure is not a kill)

Run on a fresh copy without bin/obj (`/tmp/opencode/3-2-impl-guards/repo`) with `run_guards.py`: mutate one guard at a time, build `tests/MyScreenRecorder.Platform.Linux.Tests` `-c Debug --no-incremental`, run the named class/method with `DISPLAY=:0`, and record the killing test plus actual failure message. Required killer per guard (actual fresh-run messages are in Dev Agent Record):

| # | Mutation (guard removed) | Required killing test / actual failure |
|---|---|---|
| G01 | `MaxThumbWidth = 476` → `477` | `PreviewSpecTests.Thumbnail_rounding_is_midpoint_to_even_like_the_WPF_owner` (expected 476×100, actual 477×101) |
| G02 | `-framerate 4` → `5` | `PreviewSpecTests.Monitor_two_uses_the_exact_architecture_arguments_and_bgra_frame_size` (`"4"` vs `"5"`) |
| G03 | drop `Math.Min(1.0, …)` clamp | `PreviewSpecTests.Small_and_odd_sources_are_never_upscaled` (3×5 vs 160×266) |
| G04 | `Math.Round(..., AwayFromZero)` | `PreviewSpecTests.Thumbnail_rounding_is_midpoint_to_even_like_the_WPF_owner` (height 100 vs 101) |
| G05 | bounds X formatted as `"0"` | `PreviewSpecTests.Monitor_two_uses_the_exact_architecture_arguments_and_bgra_frame_size` (`:0+1920,0` vs `:0+0,0`) |
| G06 | remove non-positive dimension guard | `PreviewSpecTests.Non_positive_capture_dimensions_are_rejected` (no exception) |
| G07 | remove empty display guard | `PreviewSpecTests.Empty_display_is_rejected_like_X11Grab` (no exception) |
| G08 | `-pix_fmt bgra` → `rgba` | `PreviewSpecTests.Monitor_two_uses_the_exact_architecture_arguments_and_bgra_frame_size` (`bgra` vs `rgba`) |
| G09 | `if (read == 0) return true` | `PreviewFrameReaderTests.Partial_final_frame_returns_false_without_padding_the_remainder` (and clean EOF; false vs true) |
| G10 | `offset = read` instead of `offset += read` | `PreviewFrameReaderTests.Complete_frames_are_assembled_across_short_reads` (true vs false) |
| G11 | `Kill(entireProcessTree: false)` | `FfmpegPreviewTests.Start_passes_the_spec_verbatim_delivers_a_whole_frame_and_dispose_kills_the_tree` (preview PID remained) |
| G12 | drop `|| !_enabled` from stop condition | `FfmpegPreviewTests.Target_change_kills_the_old_tree_while_an_unchanged_target_does_not_restart` (and stale/disable cases) |
| G13 | drop `changed ||` from stop condition | `FfmpegPreviewTests.Disabling_stops_and_reenabling_starts_a_new_process` / `Target_change_kills_the_old_tree_while_an_unchanged_target_does_not_restart` (old tree survives target change) |
| G14 | `Tick` starts nothing | `FfmpegPreviewTests.Unexpected_exit_is_quiet_until_Tick_retries_with_a_new_process` and `A_failed_start_does_not_reuse_the_rewritten_process` |
| G15 | stale exit stop condition `if (false)` | `FfmpegPreviewTests.Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (retry lines mismatch) |
| G16 | stale frame callback delivered unconditionally | `FfmpegPreviewTests.Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (delivered 0 vs 1) |
| G17 | stale exit stops unconditionally | `FfmpegPreviewTests.Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (`a stale exit stopped the new preview`) |
| G18 | reuse one `Process` across starts | `FfmpegPreviewTests.A_failed_start_does_not_reuse_the_rewritten_process` (Start count/same process; also target change) |
| G19 | no stderr drain (`Task.CompletedTask`) | `FfmpegPreviewTests.More_than_a_pipe_of_stderr_is_drained_before_the_frame` (5 s timeout waiting for frame) |
| G20 | `RedirectStandardOutput = false` | `FfmpegPreviewTests` frame/start cases fail (no frame/redirect assertion) |
| G21 | `RedirectStandardInput = false` | `FfmpegPreviewTests.A_failed_start_does_not_reuse_the_rewritten_process` (RedirectStandardInput false) |
| G22 | drop X11 from `CanPreview` | `LinuxStartupGateTests.Preview_gate_requires_X11_capability_and_parent_death_signal_without_controller_state` plus Wayland/NoDisplay `CanStart` cases |
| G23 | drop capability null from `CanPreview` | `LinuxStartupGateTests.Preview_gate_requires_X11_capability_and_parent_death_signal_without_controller_state` plus capability cases |
| G24 | drop `UsesParentDeathSignal` from `CanPreview` | `LinuxStartupGateTests.Preview_gate_requires_X11_capability_and_parent_death_signal_without_controller_state` plus missing-parent-death case |
| G25 | drop minimized check in `SyncPreview` | `LinuxAppProcessTests.Preview_follows_source_stops_on_minimize_and_dies_on_normal_close` (`WaitForNoPreview` collection not empty) |
| G26 | preview panel height 0 in XAML | `LinuxAppProcessTests.X11_window_is_full_size_starts_two_idle_default_captures_and_closes_cleanly` (height 618 vs 348) |
| G27 | remove `SyncPreview()` from `OnOpened` | `LinuxAppProcessTests.Preview_follows_source_stops_on_minimize_and_dies_on_normal_close` (`WaitForPreview` timeout: preview never starts) |
| G28 | reuse `buffer` for next frame (no own byte buffer) | `FfmpegPreviewTests.Each_queued_frame_owns_a_distinct_buffer` (frames [8..1] instead of [1..8]) |

#### Fresh guard run results (2026-12-14, current branch copy)

All 28 mutants compiled with 0 warnings/0 errors and were KILLED on the fresh copy `/tmp/opencode/3-2-impl-guards/work`; logs are `/tmp/opencode/3-2-impl-guards/logs/G01..G28.log` and `results.json`. G28 was run with the corrected per-frame-buffer mutation (the original driver replaced both allocations, see planning error-log 1031). G25 was rerun with the desktop screensaver dismissed so the XTest click reached the app and the kill is for the minimized-check guard, not blocked input (fresh log shows `Assert.Empty() Failure: Collection was not empty` at `WaitForNoPreview`).

| # | Mutation | Status | Killing test and actual failure message |
|---|---|---|---|
| G01 | `MaxThumbWidth = 476` → `477` in `PreviewSpec.cs` | KILLED | `All_monitors_fit_width_without_upscaling_or_changing_the_aspect_ratio` (Assert.Equal() Failure: Values differ / Expected: {Width=476, Height=107} / Actual:   {Width=477, Height=107}); `Thumbnail_rounding_is_midpoint_to_even_like_the_WPF_owner` (Assert.Equal() Failure: Values differ / Expected: {Width=476, Height=100} / Actual:   {Width=477, Height=101}) |
| G02 | `"-framerate", "4"` → `"5"` in `PreviewSpec.cs` | KILLED | `Monitor_two_uses_the_exact_architecture_arguments_and_bgra_frame_size` (Assert.Equal() Failure: Collections differ at index 3 / ↓ (pos 0) / Expected: "4") |
| G03 | drop `Math.Min(1.0, …)` clamp in `PreviewSpec.Thumbnail` | KILLED | `Small_and_odd_sources_are_never_upscaled` (Assert.Equal() Failure: Values differ / Expected: {Width=3, Height=5} / Actual:   {Width=160, Height=266}) |
| G04 | `Math.Round(bounds.Height * scale)` → `AwayFromZero` in `PreviewSpec.cs` | KILLED | `Thumbnail_rounding_is_midpoint_to_even_like_the_WPF_owner` (Assert.Equal() Failure: Values differ / Expected: {Width=476, Height=100} / Actual:   {Width=476, Height=101}) |
| G05 | `bounds.X` → `"0"` in `PreviewSpec.cs` | KILLED | `Negative_offsets_and_dimensions_are_formatted_invariantly` (Assert.Equal() Failure: Strings differ / ↓ (pos 3) / Expected: ":0+-1921,117"); `Monitor_two_uses_the_exact_architecture_arguments_and_bgra_frame_size` (Assert.Equal() Failure: Collections differ at index 9 / ↓ (pos 3) / Expected: ":0+1920,0") |
| G06 | `if (bounds.Width <= 0 || bounds.Height <= 0)` → `if (false)` in `PreviewSpec.cs` | KILLED | `Non_positive_capture_dimensions_are_rejected` (Assert.Throws() Failure: No exception was thrown / Expected: typeof(System.ArgumentOutOfRangeException)) |
| G07 | `if (string.IsNullOrEmpty(display))` → `if (false)` in `PreviewSpec.cs` | KILLED | `Empty_display_is_rejected_like_X11Grab` (Assert.Throws() Failure: No exception was thrown / Expected: typeof(System.ArgumentException)) |
| G08 | `"-pix_fmt", "bgra"` → `"rgba"` in `PreviewSpec.cs` | KILLED | `Monitor_two_uses_the_exact_architecture_arguments_and_bgra_frame_size` (Assert.Equal() Failure: Collections differ at index 15 / ↓ (pos 0) / Expected: "bgra") |
| G09 | `if (read == 0) return false` → `return true` in `PreviewFrameReader.cs` | KILLED | `Partial_final_frame_returns_false_without_padding_the_remainder` (Assert.False() Failure / Expected: False / Actual:   True); `Clean_eof_before_a_frame_returns_false` (Assert.False() Failure / Expected: False / Actual:   True) |
| G10 | `offset += read` → `offset = read` in `PreviewFrameReader.cs` | KILLED | `Complete_frames_are_assembled_across_short_reads` (Assert.True() Failure / Expected: True / Actual:   False) |
| G11 | `Kill(entireProcessTree: true)` → `false` in `FfmpegPreview.cs` | KILLED | `Disabling_stops_and_reenabling_starts_a_new_process` (disabled preview PID remained: 704541); `Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (the asynchronous preview condition was not reached within 5 s); `Start_passes_the_spec_verbatim_delivers_a_whole_frame_and_dispose_kills_the_tree` (preview PID remained: 704655) … +1 more |
| G12 | `if (changed || !_enabled) StopChild()` → `if (!_enabled) StopChild()` in `FfmpegPreview.cs` | KILLED | `Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (the fake preview did not log 38 lines); `Target_change_kills_the_old_tree_while_an_unchanged_target_does_not_restart` (the fake preview did not log 38 lines) |
| G13 | `if (changed || !_enabled) StopChild()` → `if (changed) StopChild()` in `FfmpegPreview.cs` | KILLED | `Disabling_stops_and_reenabling_starts_a_new_process` (disabled preview PID remained: 706199) |
| G14 | `if (!_disposed && _enabled) StartChild()` → `if (false)` in `FfmpegPreview.Tick` | KILLED | `A_failed_start_does_not_reuse_the_rewritten_process` (Xunit.MicrosoftTestingPlatform.XunitException: System.TimeoutException : The operation has timed out.); `Unexpected_exit_is_quiet_until_Tick_retries_with_a_new_process` (Assert.Equal() Failure: Values differ / Expected: 38 / Actual:   19) |
| G15 | stale exit check `IsCurrent(process, generation)` → `if (false)` in `FfmpegPreview.cs` | KILLED | `Unexpected_exit_is_quiet_until_Tick_retries_with_a_new_process` (Assert.Equal() Failure: Values differ / Expected: 38 / Actual:   19) |
| G16 | stale frame check `IsCurrent(process, generation)` → `if (true)` in `FfmpegPreview.cs` | KILLED | `Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (Assert.Equal() Failure: Values differ / Expected: 0 / Actual:   1) |
| G17 | stale exit check `IsCurrent(process, generation)` → `if (true)` in `FfmpegPreview.cs` | KILLED | `Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (Assert.All() Failure: 2 out of 2 items in the collection did not pass. / [0]: Item:  708838 / Error: a stale exit stopped the new preview) |
| G18 | reuse one `Process` across starts (`_startProcess ??= new Process …`) in `FfmpegPreview.cs` | KILLED | `Disabling_stops_and_reenabling_starts_a_new_process` (the fake preview did not log 38 lines); `Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (the fake preview did not log 38 lines); `A_failed_start_does_not_reuse_the_rewritten_process` (Xunit.MicrosoftTestingPlatform.XunitException: System.TimeoutException : The operation has timed out.) … +2 more |
| G19 | `var stderr = process.StandardError…CopyToAsync(Stream.Null)` → `Task.CompletedTask` in `FfmpegPreview.cs` | KILLED | `More_than_a_pipe_of_stderr_is_drained_before_the_frame` (Xunit.MicrosoftTestingPlatform.XunitException: System.TimeoutException : The operation has timed out.) |
| G20 | `RedirectStandardOutput = true` → `false` in `FfmpegPreview.cs` | KILLED | `Disabling_stops_and_reenabling_starts_a_new_process` (the resumed preview tree is not alive); `Stale_frame_and_exit_callbacks_cannot_affect_a_restarted_preview` (Assert.All() Failure: 2 out of 2 items in the collection did not pass. / [0]: Item:  710869 / Error: a stale exit stopped the new preview); `A_failed_start_does_not_reuse_the_rewritten_process` (Xunit.MicrosoftTestingPlatform.XunitException: System.TimeoutException : The operation has timed out.) … +4 more |
| G21 | `RedirectStandardInput = true` → `false` in `FfmpegPreview.cs` | KILLED | `A_failed_start_does_not_reuse_the_rewritten_process` (Assert.True() Failure / Expected: True / Actual:   False) |
| G22 | drop X11 from `LinuxStartupGate.CanPreview` | KILLED | `Preview_gate_requires_X11_capability_and_parent_death_signal_without_controller_state` (Assert.False() Failure / Expected: False / Actual:   True); `Wayland_disables_rec_and_has_the_exact_error_status` (Assert.False() Failure / Expected: False / Actual:   True); `No_display_disables_rec_even_though_the_process_normally_exits_before_composition` (Assert.False() Failure / Expected: False / Actual:   True) |
| G23 | drop `CapabilityError is null` from `LinuxStartupGate.CanPreview` | KILLED | `Capability_error_disables_rec_and_is_not_reworded` (Assert.False() Failure / Expected: False / Actual:   True); `Preview_gate_requires_X11_capability_and_parent_death_signal_without_controller_state` (Assert.False() Failure / Expected: False / Actual:   True); `Capability_query_failure_is_an_error_not_an_unsupported_claim` (Assert.False() Failure / Expected: False / Actual:   True) |
| G24 | drop `UsesParentDeathSignal` from `LinuxStartupGate.CanPreview` | KILLED | `Missing_parent_death_signal_disables_rec_and_shows_only_the_separate_warning` (Assert.False() Failure / Expected: False / Actual:   True); `Preview_gate_requires_X11_capability_and_parent_death_signal_without_controller_state` (Assert.False() Failure / Expected: False / Actual:   True) |
| G25 | drop `WindowState != WindowState.Minimized &&` from `MainWindow.SyncPreview` | KILLED | `Preview_follows_source_stops_on_minimize_and_dies_on_normal_close` (Assert.Empty() Failure: Collection was not empty / Collection: [PreviewProcess { Id = 720921, ParentId = 720920, Arguments = System.String[] }]) |
| G26 | XAML preview Border `Height="270"` → `"0"` in `MainWindow.axaml` | KILLED | `X11_window_is_full_size_starts_two_idle_default_captures_and_closes_cleanly` (Assert.Equal() Failure: Values differ / Expected: 618 / Actual:   348) |
| G27 | remove `SyncPreview();` from `MainWindow.OnOpened` | KILLED | `Preview_follows_source_stops_on_minimize_and_dies_on_normal_close` (the owned preview ffmpeg did not appear with the exact arguments; candidates:) |
| G28 | `buffer = new byte[spec.FrameBytes];` (per-frame) → `buffer = frame;` (reuse buffer) in `FfmpegPreview.cs` | KILLED | `Each_queued_frame_owns_a_distinct_buffer` (Assert.Equal() Failure: Collections differ / ↓ (pos 0) / Expected: [1, 2, 3, 4, 5, ···]) |

#### Manual probes M01–M05

M01–M05 were executed by planning on the verified reference (`/tmp/opencode/3-2-planning/probes/`) and are not xUnit tests; they confirm the live X11 behavior not fully covered by unit/Integration tests:

| # | Probe | Evidence / observation |
|---|---|---|
| M01 | Ready window preview (isolated HOME, X11) | Window 640×618 (`final-live-normal.log`), 480×270 panel between SOURCE/QUALITY, initial preview ffmpeg exact MON 1 args, screenshot `live/evidence/mon2.png` after source step |
| M02 | Source change to MON 2 + REC/PAUSE/RESUME/STOP coexistence + CPU | Old preview 681799 replaced by 681848 exact MON 2 args; in-app CPU 3.9 % (39 ticks/10 s); REC/PAUSE/RESUME/STOP kept preview 681957 alive; finalized `REC_2026-12-14_21-15-36.mp4` 230378 bytes, video 4.066 s/audio 4.026167 s, clean exit 0, empty stdout/stderr; direct 3.8 % `/proc`/4.0 % `top`, ALL 7.2 % informational (`mon2.cpu`, `mon2.top`, `all.cpu`, `all.top`) |
| M03 | Minimize/restore/normal close lifecycle | P3 and `final-live-normal.log`: minimize stops shim+ffmpeg, `wmctrl -a` restore starts a fresh process, close exits 0 and leaves no preview tree |
| M04 | App SIGKILL | `launcher-kill.log` + P4: shell and ffmpeg gone within 1 s after `kill -9` of the app |
| M05 | Negative gates and silent retry | `final-live-negative-copies.log`: missing-ffmpeg window 640×618 no preview, capability-fake window 640×634 no preview and only `-hide_banner -devices` call, clean exit; Wayland 640×614 and no-setpriv 640×662 no preview (planning script); FfmpegPreviewTests cover silent start/exit/read failure and 250 ms fresh retry; owned PIDs killed only by their own test |

L11 user smoke step names the exact manual checks (see Task 7); automated pre-handover checks do not replace it.

### Previous Story Intelligence

- Story 3-1 delivered the composer `MainWindow(Session)` over one launcher/catalog/factory/socket/X11Grab/locator/audio/session/controller, `LinuxStartupGate` (REC), `LinuxAudioStatus`, `Cycler`, `Meter`, `OutputFolderOpener`, `ConfirmCancelWindow`, `CrashWindow`/`LinuxCrashHandler`, `AvaloniaScreenCatalog`; its baseline counts were Debug/Release 0/0, solution non-Integration 452, Linux non-Integration 150, full Linux 165 incl. 15 Integration, Core 302. 3-1 explicitly had no preview/REGION/overlays and recorded hand-offs: reuse one launcher and `Target`; preview child `Process.Id` is the shim shell PID; stop with `Kill(entireProcessTree: true)` and on close; fresh `Process` per start.
- Story 2-2 launcher contract: `Start` requires rooted `FileName`, `ArgumentList` (empty `Arguments`), `UseShellExecute = false`; wrapped children are `/bin/sh` shim `pid`; a failed wrapped `Start` leaves `StartInfo` rewritten; `setpriv` with `--pdeathsig` and `/bin/sh` required for `UsesParentDeathSignal`; fallback kills only on normal `ProcessExit`.
- Story 2-3: `LinuxFfmpeg.CheckCapabilities` once after `Resolve()` path; `X11Grab` takes the `DISPLAY` string read once; `tools/linux/ffmpeg` copied beside app output through the conditioned csproj item (4-1 keeps it); ffmpeg is pinned BtbN; no `ffprobe` shipped.
- Story 1-4: controller owns targets/selection/settings/commands/status/meters; `Target` is a reference-typed `CaptureTarget` in `_targets[SourceIndex]`; `SelectSource`/`SetRegion`/`Refresh` raise `Changed`; `PrepareCloseAsync` vetoes while Finalizing; `Changed` marshalled through `Dispatcher.UIThread.Post`.
- Story 1-2/1-3/2-4: X11Grab formats numbers with `CultureInfo.InvariantCulture`; `DISPLAY` no screen number form `:0+1920,0`; PulseAudio captures run continuously idle (do not start a second capture for preview; preview uses ffmpeg x11grab only, no audio).

### Out of scope

- Region selection UI, REGION button, drawn region overlay, monitor badges/borders (stories 3-3/3-4). A future region target will restart preview automatically when `controller.Target` changes.
- WPF preview changes and Windows smoke (no WPF/Core change; backlog 5-1 adoption).
- Wayland preview/capture and any portal/PipeWire work (D1; future epic).
- Pixel-perfect screenshot/pixel-diff tests or xUnit CPU-threshold assertions; CPU/visual verification is manual (L11/M01–M05).
- Hot-plug monitor list refresh; preview size/panel resizing; audio in preview; recording configuration changes; open-folder/selection changes (5-3).
- Orphan ffmpeg sweep (5-2), process-group/session signal behavior (5-9), `.NET 11` `KillOnParentExit` (5-7).

### References

- Story/decisions: `docs/planning/linux-build-architecture.md` D1, D3, D5, D6, D7, D10, §5.1, §5.5–§5.7, §5.12, §6; `docs/planning/epics-linux-build.md` FR5, NFR2, NFR6, DoD, L11, story 3-2; `docs/implementation/3-1-linux-main-window.md`; `docs/implementation/2-2-linux-process-launcher.md`; `docs/implementation/2-3-ffmpeg-on-linux.md`.
- WPF reference: `src/MyScreenRecorder/Capture/PreviewGrabber.cs`; `src/MyScreenRecorder/MainWindow.xaml:24-27`; `src/MyScreenRecorder/MainWindow.xaml.cs:120-121,160-166,439-448`.
- Core/Platform contracts: `src/MyScreenRecorder.Core/Controller/RecorderController.cs`; `src/MyScreenRecorder.Core/Recording/X11Grab.cs`; `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs`; `src/MyScreenRecorder.Platform.Linux/LinuxChildProcessLauncher.cs`; `src/MyScreenRecorder.Platform.Linux/LinuxFfmpeg.cs`.
- Linux app: `src/MyScreenRecorder.Linux/MainWindow.axaml(.cs)`; `LinuxStartupGate.cs`; `PreviewSpec.cs`; `PreviewFrameReader.cs`; `FfmpegPreview.cs`; `AvaloniaScreenCatalog.cs`; `App.axaml.cs`.
- Tests: `tests/MyScreenRecorder.Platform.Linux.Tests/PreviewSpecTests.cs`; `PreviewFrameReaderTests.cs`; `FfmpegPreviewTests.cs`; `LinuxStartupGateTests.cs`; `LinuxAppProcessTests.cs`; `LinuxAppProcessPreviewTests.cs`; `LinuxChildProcessLauncherTests.cs`.
- Planning artifacts: `/tmp/opencode/3-2-planning/repo` (verified reference); `/tmp/opencode/3-2-planning/probes/` (final-verification, final-live-normal, final-live-negative-copies, live-preview-ui, launcher-kill, ffmpeg_edges, stderr_block, mon2, all); `/tmp/opencode/3-2-planning/guards/logs/results.json`; `/tmp/opencode/3-2-planning/baseline/`; `/tmp/opencode/3-2-planning/run_guards.py`.

## Dev Agent Record

### Agent Model Used

implementer (DeepSeek V4.1 Flash) under GLM-5.3 orchestrator; story planned by planner (Kimi K3.1 Pro).

Branch `feat/linux-3-2-live-preview`, base `5057c36`, pre-existing edits preserved (`docs/implementation/3-1-linux-main-window.md`, `docs/implementation/sprint-status.yaml`). Implementation copied the verified reference files exactly; no deviation from the plan; tests/guards/probes verified fresh.

### Debug Log References

Planning evidence (executed by planner on `/tmp/opencode/3-2-planning/repo`, not edited here):
- Baseline at 5057c36: `/tmp/opencode/3-2-planning/baseline/debug-build.log`, `/tmp/opencode/3-2-planning/baseline/tests.log` (Debug 0/0; solution non-Integration 452; Linux non-Integration 150; Integration 15; full Linux 165; Core 302).
- Planning final verification: `/tmp/opencode/3-2-planning/probes/final-verification.log` (Debug/Release 0/0; 170; 17; 187; 472; Core 302).
- Live probes: `/tmp/opencode/3-2-planning/probes/final-live-normal.log`, `final-live-negative-copies.log`, `live-preview-ui.log`, `launcher-kill.log`, `ffmpeg_edges.log`, `stderr_block.log`, `stderr_block_timed.log`, `stderr_block_unbuffered.log`, `mon2.cpu`, `mon2.top`, `all.cpu`, `all.top`, `live/evidence/mon2.png`.
- Planning guards: `/tmp/opencode/3-2-planning/guards/logs/results.json`, `G01..G28.log`, `/tmp/opencode/3-2-planning/run_guards.py` (all 28 KILLED; G28 harness replacement count corrected in implementation copy).

Implementation verification (this run, current branch):
- Builds: Debug and Release `dotnet build MyScreenRecorder.sln -c Debug|Release --no-incremental` each `0 Warning(s) / 0 Error(s)`.
- Fresh guard copy/logs: `/tmp/opencode/3-2-impl-guards/repo` (source copy), `/tmp/opencode/3-2-impl-guards/work` (mutation copy), `/tmp/opencode/3-2-impl-guards/run_guards.py`, `/tmp/opencode/3-2-impl-guards/run_g28.py`, `/tmp/opencode/3-2-impl-guards/rerun_g25.py`, `/tmp/opencode/3-2-impl-guards/guards-driver.out`, `/tmp/opencode/3-2-impl-guards/logs/G01..G28.log`, `/tmp/opencode/3-2-impl-guards/logs/results.json`, `/tmp/opencode/3-2-impl-guards/logs/unmutated-build.log`, `/tmp/opencode/3-2-impl-guards/logs/unmutated-full.log` (fresh unmutated copy forced rebuild 0/0 and 187/0/0).
- Post-review logs: `/tmp/opencode/3-2-review-logs/build-debug.log` (0 Warning(s)/0 Error(s)), `linux-full.log` (187/0/0, 57s 793ms), `solution-nonintegration.log` (472/0/0, 31s 374ms) after the P3 height assertion and documentation wording fixes.
- Implementation build/test logs: `/tmp/opencode/3-2-impl-logs/build-debug.log`, `build-release.log`, `linux-nonintegration.log`, `linux-integration-only.log`, `core.log`, `linux-full-{1,2,3}.log`, `solution-nonintegration-{1,2,3}.log` (also the first Integration-only run failing the pre-existing AC2 flake is noted in Completion Notes and error log 1034).

### Completion Notes List

- **Plan adherence.** Applied the verified reference files exactly from `/tmp/opencode/3-2-planning/repo` (`diff -q` clean for all 12 app/test files; `git diff` against HEAD shows only the intended 6 modified app/test files plus the new 4; no csproj/solution/Core/WPF/Platform.Linux/TestHost/README/build changes). No deviations from the plan or reference. Pre-existing document edits preserved; `docs/implementation/3-1-linux-main-window.md` untouched; only the `3-2-live-preview` line changed in sprint-status.
- **Builds (fresh actual outputs):** `dotnet build MyScreenRecorder.sln -c Debug --no-incremental` → `Build succeeded. 0 Warning(s) 0 Error(s)`; `-c Release --no-incremental` → `0 Warning(s) 0 Error(s)`. Logs: `/tmp/opencode/3-2-impl-logs/build-{debug,release}.log`.
- **Test counts (fresh actual runs, dev machine, DISPLAY=:0):**
  - `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-not-trait "Category=Integration"` → `Passed! total: 170, failed: 0, succeeded: 170, skipped: 0` (8.885 s).
  - `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-trait "Category=Integration"` → `Passed! total: 17, failed: 0, succeeded: 17, skipped: 0` (49.086 s). Note: the very first Integration-only attempt of this implementation failed the pre-existing `FfmpegSegmentIntegrationTests.AC2_three_seconds_of_sine_through_AudioEngine_make_a_real_segment_with_audio_within_400ms` (`audio 2.581 s ended more than 0.4 s before video 3.067 s`); the test and pipeline are untouched by 3-2. Immediate rerun passed 17/17, and all later Integration/full runs passed; recorded in error log 1034 as an unfixed pre-existing timing flake (expectations not weakened).
  - `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` (full) three times → `187` total, `0` failed, `0` skipped each: 56.800 s, 56.902 s, 57.399 s (`linux-full-{1,2,3}.log`).
  - `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` three times → `472` total, `0` failed, `0` skipped each: 31.614 s, 31.556 s, 31.556 s (`solution-nonintegration-{1,2,3}.log`).
  - `dotnet test --project tests/MyScreenRecorder.Core.Tests` → `302` total, `0` failed, `0` skipped (32.065 s).
  - New test groups all pass: `PreviewSpecTests` 8, `PreviewFrameReaderTests` 3, `FfmpegPreviewTests` 8, `LinuxStartupGateTests` 9, `LinuxAppProcessTests` 11 (including P3/P4).
- **Guard checks G01–G28:** On the fresh copy `/tmp/opencode/3-2-impl-guards/work` (no bin/obj), all 28 mutants compiled (0 warnings/0 errors) and were KILLED; results and actual killing test/failure message per guard are in the "Fresh guard run results" table above and logs `G01..G28.log`/`results.json`. G28 was run with the corrected per-frame-buffer mutation after the driver's replacement-count issue (planning error-log 1031); G25 was rerun after dismissing the idle desktop screensaver that blocked synthetic input, then failed at `WaitForNoPreview` `Assert.Empty` for the minimized-check guard. The fresh unmutated copy after a forced `--no-incremental` rebuild passed 187/187 with 0 skipped (`logs/unmutated-build.log`, `logs/unmutated-full.log`).
- **Live probes M01–M05:** Planning probe logs on the verified reference show: ready window 640×618, MON 1 preview exact args; source change to MON 2 kills old shim+ffmpeg and starts exact MON 2 args (in-app 3.9 % CPU; direct `/proc` 3.8 %, `top` 4.0 %, ALL 7.2 % informational); REC 4.066 s → PAUSE → RESUME → STOP with preview PID 681957 alive, finalized `REC_2026-12-14_21-15-36.mp4` 230378 bytes video 4.066 s/audio 4.026167 s, exit 0 with empty stdout/stderr; minimize stops preview and restore starts fresh process; normal close and app SIGKILL leave no preview ffmpeg/shim within 1 s (`launcher-kill.log`, P4); negative gates Wayland/no-setpriv/missing-ffmpeg/capability-fake show existing messages and no preview, capability fake only receives `-hide_banner -devices` (`final-live-negative-copies.log`). Implementation guard run left `pgrep -a ffmpeg` empty, no stray apphost/TestHost and no `msr-*` temp dirs from this run.
- **Comments:** `git diff -U0 -- src tests | grep -E '^\+\s*(//|///)'` prints nothing (tracked edits add no comments); a grep over the new untracked files finds only the added test native-wrapper summary comment on `LinuxAppProcessPreviewTests.X11Input` (`line 236`); new app files have no comments; no restating comments.
- **Forbidden-path check:** `git diff --stat -- src/MyScreenRecorder src/MyScreenRecorder.Core tests/MyScreenRecorder.Core.Tests src/MyScreenRecorder.Platform.Linux tests/MyScreenRecorder.Platform.Linux.TestHost MyScreenRecorder.sln .github build.ps1 README.md '*.csproj' global.json .gitignore` prints nothing.
- **DoD items (epics §3):**
  1. AC1–AC5, AC7 verified by tests/probes/builds/guards above; AC6 (L11) accepted by the user's 2026-12-15 attestation (evidence row above); all AC evidence named in Acceptance Criteria.
  2. Debug build 0 errors, 0 new warnings (`0 Warning(s) 0 Error(s)`); Release also 0/0.
  3. Solution non-Integration all pass (472/0/0 three times); full Linux project with Integration on dev machine 187/0/0 three times.
  4. Each new negative test/guard ran against a copy with the guard removed and failed for the guard's reason: G01–G28 all killed on fresh copy (see fresh guard results).
  5. Comments reviewed against D7; only the non-obvious `X11Input` native-wrapper summary comment remains.
  6. `CLAUDE.md` updated for preview composition, counts and P3 libXtst prerequisite; architecture/epics/tracker updated; README unchanged because no user-facing command/path changed.
  7. Windows smoke: not applicable (no WPF/Core/Core-test change; AC states Windows smoke NOT required).
  8. Linux smoke: L11 passed by the user's 2026-12-15 attestation (blanket, no failures named); L1–L10 belong to 3-1 and were accepted there. Story status follows to `done` (PR/commit pending; nothing committed without explicit permission).
  9. Nothing staged, committed, pushed or opened as MR.
- **Handover/review:** the orchestrator's cycle ran `reviewer` (independent bug hunt + `doc-claims-check` + `pre-handover-review` lenses members/premises/edges/state binding) on the working tree, reproducing Debug/Release 0/0, Linux non-Integration 170/0/0, Integration 17/0/0 incl. P3/P4, solution non-Integration 472/0/0, Core 302/0/0, the guard logs and the empty forbidden-path diff: no blockers or majors; all minor/nit outcomes are in Review Findings below. Error-log entry 1034 logged for the pre-existing AC2 flake; planning entries 1022–1033 stand; no new product error found in implementation.
- **Branch/base:** `feat/linux-3-2-live-preview` at `5057c36`; no commit/stage/push/MR performed.

### Review Findings

Independent review (read-only `reviewer`, 2026-12-14) found **no blockers and no majors**; it independently reproduced all builds/counts/guards and checked doc claims against code. Outcomes of every finding:

- **Minor 1 — AC3 close-request stop/veto-restore and AC4 preview-continues-during-REC are held by code shape and live probes, not by xUnit/guards.** Accepted as probe/code-only evidence: `_closePending` stop/restore in `MainWindow.axaml.cs` has no isolated Integration case (P3 closes for real, so `OnClosed` masks a removed `_closePending` line; the veto-restore branch is not executed by tests), and a mutant gating preview on `Controls.RecEnabled` would survive the suite. `SyncPreview` never reads `Controls.RecEnabled`/busy state (verified), and planning's live REC/PAUSE/RESUME/STOP probe kept the preview PID alive (`final-live-normal.log`, Completion Notes). No new test/guard is added; this residual is recorded here rather than claiming automated coverage. The close path was manually probed in planning (M03) and is covered by P3 for normal close.
- **Minor 2 — P3 synthetic click was calibrated to the pixel-font layout without asserting the window height.** Fixed: P3 now asserts `618` window height before the XTest click (`LinuxAppProcessPreviewTests.cs:40`, story Guardrail updated). The fixed dev-machine layout/font dependency remains a documented assumption; screensaver/input-grab during XTest is environmental and was dismissed before reruns (G25).
- **Nit 3 — CLAUDE.md said P3 "clicks `<`/`>`" though it clicks only `>`.** Fixed to "asserts the 640×618 window height, clicks `>` with XTest".
- **Nit 4 — architecture §5.7 wording "stops on minimize/close/minimize-then-restore transitions" was awkward.** Fixed to "stops on minimize and on a close request, and a fresh process starts on restore".
- **Nit 5 — `FfmpegPreview.StopChild` does not swallow a `Kill` failure while the child is still alive (e.g. EPERM).** Accepted residual: practically unreachable (same-user shim, no uid drop) and outside the documented silent-failure list; parent-death cleanup remains the final protection and orphan sweeping is backlog 5-2.
- **Observations (no action):** pre-existing uncommitted 3-1/tracker edits are factually correct for base `5057c36`; `SyncPreview` reading `_controller?.Target` is unreachable-empty on a live X11 session; `FfmpegPreviewTests` constructor fails (not skips) without `setpriv --pdeathsig` per existing launcher-test convention; the verbatim-args forwarding test relies on `PreviewSpecTests` for literal arg content.

After the fixes, re-ran Debug build, Linux full 187/0/0 and solution non-Integration 472/0/0 (see Debug Log References / Change Log); guard evidence is unchanged because the fixes touch test assertion and docs only.

### File List

Created:
- `src/MyScreenRecorder.Linux/PreviewSpec.cs`
- `src/MyScreenRecorder.Linux/PreviewFrameReader.cs`
- `src/MyScreenRecorder.Linux/FfmpegPreview.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PreviewSpecTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PreviewFrameReaderTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/FfmpegPreviewTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs`
- `docs/implementation/3-2-live-preview.md`

Updated by this story:
- `src/MyScreenRecorder.Linux/LinuxStartupGate.cs`
- `src/MyScreenRecorder.Linux/MainWindow.axaml`
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxStartupGateTests.cs`
- `CLAUDE.md`
- `docs/planning/linux-build-architecture.md`
- `docs/planning/epics-linux-build.md`
- `docs/implementation/sprint-status.yaml` (only `3-2-live-preview` line)

Preserved pre-existing uncommitted edits (not modified by this story beyond the 3-2 tracker line):
- `docs/implementation/3-1-linux-main-window.md`
- `docs/implementation/sprint-status.yaml` (pre-existing content; only 3-2 line changed)

Unchanged/forbidden paths verified empty diff: `src/MyScreenRecorder`, `src/MyScreenRecorder.Core`, `tests/MyScreenRecorder.Core.Tests`, `src/MyScreenRecorder.Platform.Linux`, `tests/MyScreenRecorder.Platform.Linux.TestHost`, `MyScreenRecorder.sln`, csproj files, `README.md`, `build.ps1`, `.github/`.

## Change Log

- 2026-12-14: Story 3.2 implemented from branch `feat/linux-3-2-live-preview` at base `5057c36` by applying the probe-verified planning reference exactly (`PreviewSpec`, `PreviewFrameReader`, `FfmpegPreview`, `LinuxStartupGate.CanPreview`, 480×270 preview panel in `MainWindow.axaml(.cs)`, new preview unit/Integration tests and P2 height 618). Verified builds 0/0, Linux non-Integration 170/0/0, Integration 17/0/0, full Linux 187/0/0 (three times), solution non-Integration 472/0/0 (three times), Core 302/0/0, fresh guard copy G01–G28 all killed and fresh unmutated copy 187/0/0; docs updated (`CLAUDE.md`, architecture §5.7/§5.12/§6, epics 3-2, tracker `review`). L11 user smoke and orchestrator review remain pending. Planning was red/green verified on the reference; implementation verification is green. Nothing staged, committed, pushed or opened as MR.
- 2026-12-14: Orchestrator review cycle (`reviewer`) completed with no blockers/majors; minor/nit outcomes recorded in Review Findings: P3 asserts 640×618 before clicking, CLAUDE.md and architecture §5.7 wording fixed, close-veto/preview-during-REC evidence recorded as code/probe-only, kill-failure propagation recorded as accepted residual. Post-fix Debug build 0/0, Linux full 187/0/0 and solution non-Integration 472/0/0 re-verified; L11 user smoke remains pending.
- 2026-12-15: User reported all L11 checks work (blanket attestation, no failures named); recorded in the Task 7 evidence table and DoD item 8. Status set to `done` after the orchestrator review cycle; changes remain uncommitted on `feat/linux-3-2-live-preview` pending explicit commit/PR permission.
