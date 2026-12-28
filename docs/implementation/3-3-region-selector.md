# Story 3.3: Region selector

Status: done

## Story

As a Linux user of MyScreenRecorder,
I want to draw a rectangle on one X11 monitor and see that selection in the live preview,
so that I can record just that part of the screen and leave the rest of my desktop out of the video.

<!-- Track: Linux UI — Covers: FR1 (REGION), preserves FR3–FR5, FR8, FR9 and NFR2 — Decisions: D1, D3, D5, D7, D9, D10 — Linux smoke: L12 — Windows smoke: not required for this Linux-only scope -->

## Decision Record

- 2026-12-25 — Plan against `origin/main` at `e244983` (PR #11). The required main window (3-1) and the preview (3-2) are present. Keep the existing Linux app, Platform.Linux and Linux test project. No change to Core, Windows, dependencies or file formats.
- 2026-12-25 — Follow the Windows selector for the interaction, including a minimum of 64 physical pixels on **each** axis after clipping. This is the existing WPF threshold. Core owns the even output dimensions and region source label. Keep the existing quality limit when defining L12.
- 2026-12-25 — The §5.9 placement check passed on all three development monitors. Use transparent Avalonia windows for selection. The click-through badges and recording borders belong to 3-4.
- 2026-12-25 — Treat REGION as a source choice on X11. Keep selection available when only recording prerequisites are missing. Preserve the existing REC and preview gates. Cancel without changing the source if the main window closes. Report an operational selector failure through the existing error path.
- 2026-12-25 — After the mixed-scale placement failure was reported, the user requested a fix and a QA rerun. Keep the existing per-monitor Avalonia windows and verify their physical bounds with different scale factors in the same process.

## Acceptance Criteria

1. **Open REGION (AC1)**
   **Given** a working controller on X11, an idle recorder with no start pending and a main window that is not closing, **when** the user chooses REGION to the right of SOURCE, **then** one borderless selector per monitor covers its full physical bounds, including any panel area. Dim each display and show a crosshair. Give the selector under the pointer focus so Escape works before the first drag. Use the first monitor if a valid pointer position lies in a gap. Keep the main window and its preview panel at their existing sizes on the development setup.

2. **Draw and accept (AC2)**
   **Given** an open selector, **when** the user holds the left button and drags in any direction, **then** show a clear opening in the dim layer and a white dashed outline. Capture the pointer for that drag. On left release, normalize the two root-pixel endpoints, intersect with the monitor where the press began and accept only a result at least 64×64. Close every selector before handing the clipped rectangle and starting monitor number to `RecorderController.SetRegion` exactly once. A drag across a monitor boundary cannot include pixels from the neighbour.

3. **Retry or cancel (AC3)**
   **Given** an active selection, **when** the user clicks without dragging or releases a rectangle narrower or shorter than 64 pixels after clipping, **then** clear the outline, release the drag and allow another attempt without reopening REGION.
   **Given** a pending selection, **when** the user presses Escape, right-clicks, closes one selector or unexpectedly loses pointer capture mid-drag, **then** cancel the operation, close all its windows and allow another selection if the owner stays open. Neither a rejected drag nor cancellation changes the source, replaces the preview target or saves settings.

4. **Use one source for preview, settings and recording (AC4)**
   **Given** the reference layout below and a healthy preview on `:0`, **when** the user drags from `(4600,250)` to `(5241,611)` on MON 3, **then** SOURCE shows `REGION 640x360 @MON 3`. The old preview child and its shell exit. The replacement uses `-video_size 640x360 -i :0+4600,250 -vf scale=473:266:flags=fast_bilinear`. A second accepted region replaces the first. Switching to another source and cycling back reselects the current region. After saving a region in a writable profile, restarting with the same screens restores its monitor. The rectangle stays session-local.

5. **Protect the operation (AC5)**
   **Given** Wayland, a missing controller, a pending start, recording, pause, finalization or a closing owner, **when** REGION is rendered or invoked, **then** the control is disabled and no selector starts. Keep the existing Wayland and no-display behaviour.
   **Given** an open or completing selector, **when** another REGION, source change or REC command arrives, **then** ignore it until the operation completes. Owner close invalidates the operation before teardown. A late result must never reach the controller or affect a later attempt. Preserve normal preview updates, including stop on owner close.
   **Given** a failed display open, pointer query or partial window setup, **when** the failure is handled, **then** release every acquired resource, keep the old target and let the user retry. On a live owner call `ReportError` with the cause once. Retain the existing startup status precedence. Never interpret a failed native query as a pointer at `(0,0)`.

6. **Record the selected rectangle (AC6, L12)**
   **Given** an even 640×360 region at a known offset, 720P video and AAC audio quality, **when** the user records for about three seconds and presses STOP, **then** the saved MP4 plays, `ffprobe` reports `640x360` and the picture shows only the intended area. The drawing layer is absent, including in the first frame. Record the user's L12 result against this build. A region taller than the chosen quality continues to follow the normal downscale rule.

## Tasks / Subtasks

- [x] Task 1 — Check the starting point and placement (AC: 1, 5)
  - [x] Read `docs/planning/linux-build-architecture.md` §5.9 and compare the actual base and screen layout with the evidence below. Use the authorized story branch from current `origin/main`. Preserve unrelated work. If placement differs, stop and present the requested and measured bounds before changing the window mechanism.
- [x] Task 2 — Cover the new behaviour first (AC: 1–5)
  - [x] In `tests/MyScreenRecorder.Platform.Linux.Tests/RegionSelectorTests.cs` cover the drag table, single completion, retry, failure and owner-close races below. Keep pure checks independent of a display. Use the existing Core tests for unchanged target and settings rules.
  - [x] In `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessRegionTests.cs` extend the partial `LinuxAppProcessTests` with the owned-window success and cancellation scenarios below. Extend the XTest helper in `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs` only for missing gestures. Record a failing assertion for the missing behaviour where executable.
- [x] Task 3 — Implement selection in its existing layers (AC: 1–3, 5)
  - [x] In `src/MyScreenRecorder.Linux/AvaloniaScreenCatalog.cs` expose the same ordered physical monitor snapshot supplied to the controller. Retain it when composing `src/MyScreenRecorder.Linux/MainWindow.axaml.cs`. Keep the single `IScreenCatalog.GetMonitors` call per controller. Match display scaling by the corresponding screen, never by unsorted array index.
  - [x] Add `src/MyScreenRecorder.Platform.Linux/X11Pointer.cs` for the initial root pointer lookup. Keep the display connection local to the query. Follow D7 for the native wrapper. Return a checked coordinate or an explicit failure.
  - [x] In `src/MyScreenRecorder.Linux/RegionSelector.cs` coordinate one operation, focus, completion and cleanup. Keep the pure drag calculation near its caller. In `src/MyScreenRecorder.Linux/RegionSelectWindow.cs` handle drawing, press, move, release, cancellation and lost capture.
- [x] Task 4 — Wire the source row (AC: 1, 3–5)
  - [x] Add `RegionButton` in `src/MyScreenRecorder.Linux/MainWindow.axaml` after `SourceCycler` in an auto-sized column with the existing button style. Keep the 480×270 preview below the row.
  - [x] In `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` apply the same selection guard when rendering and handling a click. Include `DisableControls`, REC, source changes, owner closing and disposal. Recheck ownership and state after awaiting the result. Call `SetRegion` once on success. Use `Render` and `SyncPreview` as they stand for target propagation.
  - [x] In `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs` recalibrate the SOURCE arrow using the new layout. Keep P3's geometry and preview-process assertions. Verify the REGION click independently.
- [x] Task 5 — Verify the completed slice (AC: 1–6)
  - [x] Run the build, automated tests, negative guard checks and X11 probes below. Check the actual selector windows again. Record commands and outcomes in this story's Dev Agent Record.
  - [x] Update `CLAUDE.md`, `docs/planning/linux-build-architecture.md` §5.9/§5.12 and `docs/planning/epics-linux-build.md` §6 with verified behaviour and the 3-4 handoff. Keep `docs/implementation/sprint-status.yaml` and this file consistent. Update `README.md` only if its current instructions change.
  - [x] Walk the epic Definition of Done, check new comments against D7 and run the applicable documentation and handover reviews. Collect L12 evidence before marking the story done. No commit, push or PR without explicit authorization.

## Dev Notes

### Read first (in this order)

1. `CLAUDE.md` and applicable `AGENTS.md` for conventions, process identity and test isolation.
2. `docs/planning/linux-build-architecture.md` §2, §3.2–3.3, §5.6–5.9 and §5.12.
3. `docs/planning/epics-linux-build.md` §1–3, §5 L12 and §6 stories 3-1 through 3-4.
4. The Windows reference, existing controller and process tests listed under References.

### Boundaries

| Owner | Responsibility |
|---|---|
| `MyScreenRecorder.Linux` | Avalonia 12.1.4, `net10.0`, `linux-x64`. Compose selectors and own their UI lifetime on the UI thread. |
| `MyScreenRecorder.Platform.Linux` | Xlib access through `libX11.so.6`. Mark the platform class with `SupportedOSPlatform("linux")`. Keep the public signature free of Avalonia types. |
| `MyScreenRecorder.Core` | Existing source, persistence, quality and recording rules. No new platform interface. |
| Linux test project | Existing xUnit v3 4.0.2 and Microsoft Testing Platform. Use the app's existing internal visibility. |

### Baseline contract anchors

- `RecorderController` snapshots monitors during construction. `CaptureTarget.ForMonitor` evenizes the target's width and height. Preserve the original monitor bounds for selector placement, including the last pixel of an odd-sized monitor.
- `SetRegion` checks `CanSelect`, rebuilds targets, selects the region, saves settings and refreshes the UI on acceptance. `SaveSettings` stores a region as `Monitor` with its number. `FfmpegPreview.Update` compares target references.
- `Controls.RegionEnabled` follows idle state. It can still be true while `StartAsync` is pending. In that interval `Overlay` is already `Recording`. Use `Controls.RegionEnabled` together with `Overlay == OverlayMode.Idle`, the X11 session and the local selection/close guards. Keep `LinuxStartupGate.CanStart` on REC. Do not equate missing ffmpeg with a pending start.

### Reference map — Windows to Linux

| Windows interaction | Linux requirement |
|---|---|
| `MainWindow.xaml` SOURCE row and `RegionButton_Click` | Put REGION beside the cycler. Leave source list ownership with the controller. |
| `RegionSelectWindow` dim layer, clear hole, white dashed outline | Use a full-window input surface. Keep the opening interactive. The Windows reference uses black at alpha `0x66`, a 2-unit white stroke and a 4/3 dash pattern. |
| `RegionSelector.SelectAsync` and `Finish` | Focus the monitor under the cursor. Complete one selection for the entire group of windows. |

### ⚠️ Trap 1 — Physical pixels and UI units

Use `XQueryPointer` on the root for initial focus. Read the coordinates of the press and release events themselves for the rectangle. Convert event positions to physical screen pixels once. Use local logical coordinates for drawing. Keep the drag bound to its starting pointer and monitor. Reject an empty intersection before calling Core.

### ⚠️ Trap 2 — Completion can re-enter through window close

Mark the operation finished before releasing capture or closing any of its windows. Distinguish intentional release from unexpected capture loss. Close all owned windows even if showing a later one failed. Ignore repeated close notifications and stale results. An old continuation must not clear the next operation's guard.

### ⚠️ Trap 3 — The SOURCE arrow moves

At `e244983`, P3 clicked at window-relative `(616,54)`. With REGION added, the arrow click is `(530,54)` and the REGION click is `(590,54)` on the reference desktop. Measure the new positions after activation and check the owned window geometry before XTest input. Retain the 640×618 check on the reference desktop. Verify the arrow still changes MON 1 to MON 2 and that REGION opens the selector.

### Contract Guardrail

- One selector operation may be pending. Put all throwing work after acquiring the guard inside `try` with cleanup in `finally`. Invalidate pending acceptance on owner close before `PrepareCloseAsync`. Avoid rendering or saving through a disposed owner.
- In the platform wrapper use a dedicated `XOpenDisplay` connection, `XDefaultRootWindow`, `XQueryPointer` and `XCloseDisplay` in cleanup after a successful open. Check the Boolean result before reading root coordinates. Do not close Avalonia's connection. Check installed declarations for obsolete APIs before use.
- Leave the preview running under its existing conditions. Start no additional ffmpeg process for the selector. No controller change is needed for cycling or replacing a region.

### File Structure Requirements

| Action | Paths relative to the repository |
|---|---|
| Create | `src/MyScreenRecorder.Platform.Linux/X11Pointer.cs`, `src/MyScreenRecorder.Linux/RegionSelector.cs`, `src/MyScreenRecorder.Linux/RegionSelectWindow.cs` |
| Update | `src/MyScreenRecorder.Linux/AvaloniaScreenCatalog.cs`, `src/MyScreenRecorder.Linux/MainWindow.axaml`, `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` |
| Test | Create `tests/MyScreenRecorder.Platform.Linux.Tests/RegionSelectorTests.cs` and `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessRegionTests.cs`. Update `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs`. |
| Document | The files listed under Task 5 and this story, `docs/implementation/3-3-region-selector.md`. |

### Testing Requirements

#### Placement evidence and repeat procedure

On 2026-12-25 a stand-alone Avalonia 12.1.4 probe showed transparent windows on the development X11 desktop. It used manual position at the screen origin, logical dimensions from physical bounds divided by scale, `WindowDecorations.None`, `Topmost`, no resize, no taskbar entry and no activation on show. Compare `xrandr --listmonitors` with `Screens.All` sorted by X then Y. Read each window's own XID with `TryGetPlatformHandle()` and use `xwininfo -id "$xid"` after mapping and again once settled.

| Source | Requested X,Y and physical size | Both observations | Scale |
|---|---|---|---|
| MON 1 | (0,116) 1920×1080 | (0,116) 1920×1080 | 1 |
| MON 2 | (1920,0) 2560×1440 | (1920,0) 2560×1440 | 1 |
| MON 3 | (4480,143) 1920×1080 | (4480,143) 1920×1080 | 1 |

All windows were viewable and reported transparent rendering. This checks placement on this layout only. Verify focus, input, rendering and recording with the implemented UI. A mismatch on any monitor requires the user's decision per §5.9.

#### Geometry and guard checks

Use MON 3 above. Coordinates are physical root pixels. Width and height are endpoint differences.

| Press → release | Expected before Core |
|---|---|
| (4600,250) → (5241,611) or reverse | (4600,250) 641×361 on MON 3 |
| (4544,260) → (4400,360) | (4480,260) 64×100 on MON 3 |
| (4543,260) → (4400,360) | 63 pixels wide after clipping, retry |
| (4600,250) → (4664,313) | 63 pixels high, retry |
| (4600,250) → (4664,314) | 64×64, accept |
| (4600,250) → (4600,250) | Empty, retry |

- Test the new geometry rule with these inputs and a synthetic negative monitor origin. Reuse `CaptureTargetTests` and `RecorderControllerSettingsTests` B3–B5 for even sizes, replacement and reselection.
- Exercise competing REC, repeated REGION and owner close while awaiting selection and again after success is signalled but before the UI continuation runs. Simulate an initial pointer lookup failure and a failure after one window opens. Verify cleanup, unchanged target/settings on rejection and successful retry on a live owner.
- For each new negative test remove the relevant guard in a disposable copy. Require the named assertion to fail for its intended reason. A compiler failure, skipped case or setup error proves nothing about that guard.

#### Integration and manual L12

- Reuse `CreateStartInfo`, `WaitForOwnWindow`, `X11Input`, `PreviewArguments` and `WaitForPreview` in the partial test class. Use isolated, existing HOME, Videos and XDG config directories. Always clean only the test's own files, processes and windows. Verify the launched PID and each owned XID before acting. Never send input to a window selected only by title.
- On the reference X11 desktop, exercise the REGION button, a rejected drag followed by a valid drag and the AC4 preview arguments. Test cancellation with an existing region and verify the same preview target and unchanged settings. Check for remaining selector windows after success, cancellation and owner close. Keep the Integration collection serialized. Report missing prerequisites as unverified.
- Run the following from the repository root with .NET 10 on PATH, the project's ffmpeg and ffprobe, a reachable X11 desktop, `xwininfo`, `xprop`, `wmctrl`, XTest and the audio prerequisites described in `CLAUDE.md`.

```sh
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
dotnet run --project src/MyScreenRecorder.Linux
```

For L12 use a disposable profile and a visible test pattern with distinctive marks inside and immediately outside the intended rectangle. Keep the main window outside it. Check Escape before pressing the mouse and right-click during a drag. Then select the AC4 rectangle on MON 3, check the label and preview, record and stop. Set `file` to the exact recording saved in this run and inspect it.

```sh
tools/linux/ffprobe -v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0:s=x "$file"
```

Expect `640x360`. Check playback against the marks to catch a shifted crop of the correct size. Record the build, monitor, selected label, output dimensions, visual result and user verdict. Keep the region below the quality cap for this exact-size check.

### Previous Story Intelligence

3-1 introduced the Linux main window in `fd872ad`. 3-2 added preview in `bc02119` and its P3 review retained a height assertion before synthetic input. Preserve that assertion and the existing minimize, restore and close checks.

### Out of scope

Monitor badges and the red/yellow recording border (3-4), cross-monitor rectangles, hot-plug refresh, saved region coordinates, Wayland capture, Windows changes, packaging and any new capture or preview pipeline.

### References

- [Source: `docs/planning/epics-linux-build.md` - FR1, FR4, §3, L12 and §6 stories 3-1 to 3-4]
- [Source: `docs/planning/linux-build-architecture.md` - §2 D1/D3/D5/D7/D9/D10, §3.2, §5.6–5.9 and §5.12]
- [Source: `src/MyScreenRecorder/MainWindow.xaml` - SOURCE row] [Source: `src/MyScreenRecorder/Overlay/RegionSelectWindow.cs` - SelectAsync, mouse and Escape handlers]
- [Source: `src/MyScreenRecorder.Core/Controller/RecorderController.cs` - SetRegion, CanSelect, ComputeControls, ComputeOverlay and SaveSettings]
- [Source: `src/MyScreenRecorder.Core/Capture/CaptureTarget.cs` - ForRegion] [Source: `src/MyScreenRecorder.Core/Recording/Quality.cs` - VideoArgList]
- [Source: `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` - Render, SyncPreview and OnClosing] [Source: `src/MyScreenRecorder.Linux/FfmpegPreview.cs` - Update]
- [Source: `docs/implementation/3-2-live-preview.md` - Review Findings, Minor 2] [Source: `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs` - P3 and X11Input]

## Dev Agent Record

### Agent Model Used

Implementation on `timmy/linux-3-3-region-selector` started at `e2449837314031a86c2e9c9aef33c6b18648d032` with gpt-6.1-terra. The approved story and sprint tracker were already in the working tree.

### Debug Log References

- 2026-12-25 — Repeated the §5.9 probe before development. Both readings for every XID matched the placement table above. The implemented windows also matched all three rectangles on X11.
- 2026-12-25 — The first test build failed on the missing selector. After implementation the target tests and live X11 cases passed. Moving the 64-pixel threshold to 65 failed the boundary assertions. The missing type produced CS0103. Only failures of executable assertions count towards the guard checks.
- 2026-12-25 — On the development desktop a drag from (4544,260) to (4400,360) produced `64x100` at `:0+4480,260`. A reverse drag replaced it with `640x360` at `:0+4600,250`. Cycling to MON 1 and back restored the new region. Restart restored MON 3. Right-click during a drag and closing a selector both preserved the settings file.
- 2026-12-25 — A local probe invoked the actual Avalonia `MainWindow` handlers on the UI thread, substituting a controllable `IRecordingSession` and counting saves. REC, SOURCE and repeated REGION were rejected both while the selector was open and between its success signal and the UI continuation. The successful continuation applied the region and invoked the save callback once. Closing the owner in that interval discarded the result. The probe also exercised a held start, recording, pause, finalization, Wayland and absent controller inputs, a capability error, a failed `XOpenDisplay` followed by retry, and capture loss via `IPointer.Capture(null)`.
- 2026-12-25 — L12 passed on the Debug build based on `e244983` with these changes (`MyScreenRecorder.dll` SHA-256 `6e85d33a1ecb93f7b8a5b24501c3fb48c64a74504f8c98478cb8bf1330add051`). The independent X11 run used a disposable profile, 720P, AAC 256 and both audio sources set to NONE. The app showed `REGION 640x360 @MON 3` and started preview at `:0+4600,250` with `scale=473:266:flags=fast_bilinear`. REC then STOP produced `REC_2026-12-25_14-14-16.mp4`. ffprobe reported H.264, `640x360` and 3.399 s. Every frame decoded. Corner samples, asymmetric marks and the moving square matched the test pattern. The outside stripe, dim layer and selection outline were absent from the first frame onwards. The user separately confirmed on 2026-12-25 that the selected area recorded correctly.
- 2026-12-25 — Guard checks used disposable copies. G01–G04 changed clipping or thresholds and failed geometry assertions. G05–G21 changed focus, re-entry, cleanup, ownership, command eligibility or publication order and failed the corresponding `RegionSelectorTests` assertions. G22–G31 changed command guards, capture-loss handling, error reporting or result acceptance. The dispatcher probe failed at the expected assertion for each change. With intentional release treated as capture loss (G32), retry failed to produce the region preview. Ignoring right-click (G33) or Escape (G34) left a selector XID alive. The unmodified cases passed.

- 2026-12-25 — During the first full Linux run the REGION case failed in `WaitForRegionWindow` after `wmctrl -lp` exited 1. The updated test ignores output from failed listings and waits for a successful read within its existing deadline. A one-off injected failure recovered. Repeated failures, even with valid-looking stdout, produced the expected timeout with the exit code and stderr. The full Linux rerun passed.
- 2026-12-25 — Ran the commands under **Integration and manual L12** with the installed .NET 10 SDK and cached NuGet packages. `dotnet run --project src/MyScreenRecorder.Linux` opened a 640×618 window, accepted the clipped and replacement regions and exited 0. Local verification artifacts are kept outside the repository in `3-3-region-selector-verification-2026-12-25` alongside the development plan. The local `verification.log` contains the build and test output.

| Command | Final output |
|---|---|
| `dotnet build MyScreenRecorder.sln -c Debug` | `Build succeeded.` · `0 Warning(s)` · `0 Error(s)` |
| `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` | `Test run summary: Passed!` · `duration: 38s 577ms` |
| `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` | `Test run summary: Passed!` · `duration: 1m 01s 313ms` |

- 2026-12-25 — Reproduced QA-1 on the same branch and baseline `e244983`. At 150% both opens of MON 3 showed 1280×720 at (4480,143). After the fix the Debug build reported `0 Warning(s)` and `0 Error(s)`. Both test commands above reported `Test run summary: Passed!` with no skips. Final durations were `32s 808ms` and `1m 08s 636ms` respectively. The application DLL hash matched the corrected L12 build before and after the tests.

### Completion Notes List

- AC1–AC3. The X11 case `Region_retry_acceptance_and_cancel_preserve_preview_and_settings` checked the three selector rectangles, retry after a short drag, Escape, right-click and owner close. The selector drawable had alpha 102 outside the drag, alpha 0 inside, and alternating opaque white and clear samples along its top edge. `RegionSelectorTests` covers the drag table, negative origins, focus fallback, re-entry and cleanup failures.
- AC4–AC5. The same process test checked the old preview shell and ffmpeg exited, the new arguments matched the region, and cancellation preserved the settings bytes and preview PID. The real-handler probe supplements unit coverage of ownership and the Core settings tests. The probe controlled session states. The recording check used the built app and actual ffmpeg.
- AC6. L12 passed locally and the user confirmed the result. Playback checks cover the video crop. Both audio devices were disabled for this recording.

#### Epic §3 checklist

1. AC1–AC6 passed on the reference setup. See the observations above and the L12 confirmation.
2. The Debug solution build passed without errors or warnings.
3. The solution run without Integration and the full Linux run passed without skips.
4. Removing guards in isolated copies failed the intended assertions. See G01–G34 above.
5. The D7 review found one new native-wrapper summary describing its connection and failure contract.
6. Updated the Linux test and architecture notes in `CLAUDE.md` and the planning documents. The Windows build and run instructions in `README.md` did not change.
7. Windows smoke does not apply to this Linux-only story. Core and WPF are unchanged.
8. Linux smoke L12 passed on the development desktop and the user confirmed it.
9. After QA, the user authorized a commit for story 3-3, a push of `timmy/linux-3-3-region-selector` and a pull request targeting `main`.

### Review Findings

- [x] [Review][Patch] The original completion test inspected the windows only after the callback returned. `RegionSelectorTests` now records the task state during each close. Publishing before cleanup failed the strengthened assertion. A failure during one close also checks that cleanup reaches its sibling.
- [x] [Review][Patch] The initial X11 test counted large windows and treated an unmapped window as closed. `LinuxAppProcessRegionTests.cs` now verifies each rectangle, waits for the specific missing-XID error, checks the original preview and settings after rejection, and checks both process IDs after acceptance.
- [x] [Review][Patch] AC5 initially had isolated guard coverage. The renderer and handlers now share the command check. A separate dispatcher probe exercised the handlers before and after the success signal. The probe saw a single error notification on failed display open and the next attempt succeeded.
- [x] [Review][Patch] One ordered screen snapshot supplies monitor numbers and scales, including identical bounds. Capture release uses `finally` to attempt window close. Removed the duplicate preview update after a close veto.
- [x] [Review][Dismiss] The stricter window check initially reported a surviving XID. On this host `xwininfo` reports `No such window with id` for a destroyed window. Checking that text with a nonzero exit distinguished destruction from an unmapped window. The live check passed.
- [x] [Review][Dismiss] The original placement check covered only the scale-1 layout. The synthetic scale association test missed the difference between screen and window scaling. The mixed-scale run below supersedes this initial assessment.
- The independent follow-up checked seven groups of members, five assumptions, five groups of edge inputs and three groups of state transitions. The handler and capture-loss probes closed the execution gaps. The adversarial pass found no additional application defect.
- [x] [Review][Patch] The L12 checklist now specifies a 640×360 crop at 720P. This keeps the test below the encoder’s height limit. Architecture §5.9 distinguishes this placement check from the earlier panel issue recorded in §5.8.
- [x] [Review][Patch] The full run exposed an intermittent failure reading the X11 window list. The test retries the read, keeps the original PID and expected bounds, and never retries the input gesture. Both injected failure cases and the normal run gave the expected results.

#### Initial Agile QA · 2026-12-25 · before QA-1 fix

**FAIL — AC1 failed on the original build.** The Debug build based on `e244983` matched the application DLL hash recorded for the initial L12. Correctness, regressions, architecture, edge cases and test coverage were reviewed. The solution build was clean. Both project test commands above passed without skips on the default desktop. The additional mixed-scale run below failed.

- [x] [Review][Patch] **3-3/QA-1 · High · risk 7/10 on the original build.** On MON 3 at 150% the selector covered only 1280×720 of the required 1920×1080 at (4480,143). Users could not start a selection in the uncovered 640 pixels on the right or 360 pixels at the bottom. See the corrected-build evidence below.

**Reproduction on the original build.** Use the three-monitor X11 layout in the placement table, build Debug and run from the repository root with .NET 10 available. The scale override applies only to the test process and its children.

```sh
AVALONIA_SCREEN_SCALE_FACTORS='HDMI-0=1;HDMI-1=1.5;DP-1=1' \
  tests/MyScreenRecorder.Platform.Linux.Tests/bin/Debug/net10.0/MyScreenRecorder.Platform.Linux.Tests \
  -method 'MyScreenRecorder.Platform.Linux.Tests.LinuxAppProcessTests.Region_retry_acceptance_and_cancel_preserve_preview_and_settings'
```

`WaitForRegionWindow` timed out before the first drag. In separate runs of the app, `xwininfo` confirmed the undersized window on both opens. With the override removed, the same display and app produced 1920×1080 on both opens. A dispatcher probe measured the mismatch between the scale from `AvaloniaScreenCatalog` and the selector's actual `RenderScaling`.

| MON 3 screen scale | Window scale | Physical window at (4480,143) |
|---|---|---|
| 1 | 1 | 1920×1080 |
| 1.25 | 1 | 1536×864 |
| 1.5 | 1 | 1280×720 |

**Cause.** The original [RegionSelectWindow](../../src/MyScreenRecorder.Linux/RegionSelectWindow.cs) used the catalog scale alone to size the window. For MON 3 this disagreed with the effective window scale. The [X11 regression](../../tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessRegionTests.cs) now exercises both the 100% control and a drag from the last pixel of MON 3 at 150%.

| AC | QA evidence on this build | Result |
|---|---|---|
| AC1 | X11 process test and independent window measurements above | Fail at mixed scales |
| AC2 | `RegionSelectorTests` and a live reverse drag across the MON 3 edge produced a clipped 64×100 target | Pass at 100% |
| AC3 | Short-drag retry, Escape, right-click during drag, selector close and induced capture loss | Pass at 100% |
| AC4 | Preview arguments, old shell and child exit, replacement, cycling and restart on MON 3 | Pass at 100% |
| AC5 | Guard tests and a local dispatcher probe with a controlled recording session, competing commands, display-open failure and owner close before continuation | Pass at 100% |
| AC6 | Independent L12 recording with a moving test pattern. The 640×360 MP4 decoded with the expected marks from the first frame | Pass at 100% |

The dispatcher and video checks were local probes. The repository's guard tests exercise the helper directly. Keeping the competing-command scenario in the automated suite would also detect a handler that bypasses the helper.

#### QA-1 correction · 2026-12-25

- [x] [Review][Patch] `RegionSelectWindow` starts with the screen scale. On `Opened` and `ScalingChanged` it computes both logical dimensions from the original monitor bounds and the window's effective `RenderScaling`. On MON 3 with a screen scale of 1.5 and a window scale of 1, the mapped window settled at (4480,143) 1920×1080. MON 1 rendered at 1.25 with a 1536×864 logical client and a 1920×1080 physical window. In a separate local probe, moving one open selector between outputs triggered both 1.25 → 1 and 1 → 1.25. Its physical size after each move was 1920×1080.
- The X11 theory `Region_retry_acceptance_and_cancel_preserve_preview_and_settings` sets output scales inside the launched app's environment. Use the same `-method` command above without the environment prefix to run the matrix. The 100% control retains AC4. Mixed-scale cases drag from (6399,1222) to (5758,861) and expect a 640×360 preview at `:0+5758,861`. Restoring the old selector in a disposable copy passed the control and failed `WaitForRegionWindow` on MON 3 at 125%, 150% and 150% with MON 1 at 125%.
- [x] [Review][Patch] An early 125% run produced `1158x610` at `:0+4600,250`, consistent with joining two gestures. `X11Input.Drag` now waits for the expected X11 position and button state at each step. One repeat stopped when X11 reported the pointer elsewhere with the button up. Run these checks on an idle desktop. The final targeted and full Linux runs passed. A separate Avalonia event trace at 125% confirmed the rejected drag had cleared before the second press. The operation returned only (5758,861) 641×361 on MON 3 and closed its selector. The cause of the earlier unexpected rectangle was not established.
- Corrected Debug build on `e244983`, `MyScreenRecorder.dll` SHA-256 `71ed28893fba9d748f3a47d1d2f2b3971092b651e97aa11c6c1b3d21bb0ad286`. With MON 1 at 125% and MON 3 at 150%, `dotnet run --project src/MyScreenRecorder.Linux` accepted a reverse drag from (6361,1181) to (5720,820). SOURCE showed `REGION 640x360 @MON 3`. Preview used `:0+5720,820`. REC → STOP at 720P with AAC 256 selected and both audio devices disabled produced `REC_2026-12-25_15-13-40.mp4`. ffprobe reported H.264, 640×360, 3.399 s. Every frame decoded with the expected marks, including the first. The moving square changed and the outer band and drawing layer were absent. The user separately confirmed a successful personal check of the corrected build.

#### Agile QA retest · 2026-12-25

**PASS — QA-1 resolved.** Correctness, regressions, architecture, edge cases and test coverage were reviewed. No open product findings. The checks below used the corrected build. Logs and the test-card recording are stored outside the repository in `3-3-region-selector-qa1-2026-12-25` beside the development plan.

| AC | Corrected-build evidence | Result |
|---|---|---|
| AC1 | X11 theory and repeated `xwininfo` measurements on the reference layout. MON 3 covered 1920×1080 at 100%, 125% and 150%. | Pass |
| AC2 | Geometry tests, live reverse drags from both outer monitors and a cross-monitor drag clipped to 64×100. | Pass |
| AC3 | Short-drag retry, Escape, right-click during a drag, selector close and induced capture loss. Cancellation preserved the previous source. | Pass |
| AC4 | Exact preview arguments, old process and shell exit, replacement, cycling and restart on MON 3. | Pass |
| AC5 | Operation tests and the local dispatcher probe with competing commands, a display-open failure and owner close before the continuation. | Pass |
| AC6 | Independent 150% run at the original AC4 offset, lower-right recording above and the user's corrected-build L12 confirmation. | Pass |

The open-window scale transition, dispatcher races, capture loss and video-content checks used local probes. The repository integration test checks the mapped windows and preview processes. It does not record video.

### File List

- `src/MyScreenRecorder.Linux/AvaloniaScreenCatalog.cs` (UPDATED — pair ordered monitor bounds with display scales)
- `src/MyScreenRecorder.Linux/MainWindow.axaml` (UPDATED — add REGION beside SOURCE)
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` (UPDATED — own selection and guard commands and close)
- `src/MyScreenRecorder.Linux/RegionSelectWindow.cs` (CREATED)
- `src/MyScreenRecorder.Linux/RegionSelector.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/X11Pointer.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/RegionSelectorTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessRegionTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs` (UPDATED — adjust the arrow coordinate and check owned-window input and drag state)
- `CLAUDE.md` (UPDATED — Linux behaviour and test prerequisites)
- `docs/planning/linux-build-architecture.md` (UPDATED — §§5.6, 5.9 and 5.12)
- `docs/planning/epics-linux-build.md` (UPDATED — region selection and 3-4 handoff)
- `docs/implementation/3-3-region-selector.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — track Epic 3 and the story)

## Change Log

- 2026-12-28 — [PR #12](https://github.com/TimmyGray/MyScreenRecorder/pull/12) merged into `main` as `c36f585` after review and the corrected-build L12 confirmation. The Debug build and non-integration tests passed. The full Linux suite passed on repeat. The default webcam microphone exceeded the first-data threshold on both `c53a364` and the previous `main` at `e244983` in isolated checks.
- 2026-12-25 — Fixed QA-1, verified mixed-scale placement and recording, and returned 3-3 to `review` after the Agile QA retest.
- 2026-12-25 — Implemented the Linux REGION control, per-monitor selection, operation guards and coverage. Recorded the local and user L12 results and moved the story to `review`.
- 2026-12-25 — Prepared story 3-3 for development. Expanded FR1/L12 with the WPF drag threshold, clipping, cancellation, preview and settings outcomes. Specified a crop below the quality cap to distinguish source size from encoder scaling. Added the placement evidence and checks for re-entry, owner close and P3.
