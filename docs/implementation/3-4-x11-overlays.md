# Story 3.4: X11 overlays

Status: done

## Story

As a Linux user with several monitors,
I want to identify each monitor before recording and see the boundary of a selected region during recording and pause,
so that I can work inside the right area, click through the indicators and keep them out of the saved video. A second launch must leave the running recorder and its capture undisturbed.

<!-- Track: Linux UI — Covers: FR7, NFR4 — Preserves: FR1, FR3, FR5, FR9 and NFR2 — Decisions: D1, D3, D5, D7, D9, D10 — Linux smoke: L13 — Windows smoke: not required for this Linux-only scope -->

## Decision Record

- 2026-12-28 — The user approved clearing the displayed frame and restarting live preview on REC. Hiding the native windows alone left a miniature number inside the recorder when it was visible in MON 2 or ALL. This supersedes 3-2’s uninterrupted preview at recording start. A brief blank panel is acceptable. Do not wait for a new ffmpeg frame or change the crop.
- 2026-12-28 — [PR #12](https://github.com/TimmyGray/MyScreenRecorder/pull/12) brought 3-3 into `main` at `c36f585`. Its tree matches the reviewed `c53a364` snapshot. Reuse the region selector, catalog and preview already on this base.
- 2026-12-25 — Follow FR7 and architecture §5.8. Use the existing Windows measurements and Linux colours as visual defaults. Use the existing Linux screen snapshot and the final even capture rectangle. Keep Xlib in Platform.Linux, presentation in the Linux app and state transitions in Core.
- 2026-12-25 — Require both idle signals before showing numbers. The controller publishes its pre-start change before session entry, but maps finalization to idle while the last segment may still be open. Cover both ends of a recording.
- 2026-12-26 — The user ruled out simultaneous recorder instances. A second copy could otherwise put idle monitor numbers inside the first copy’s recording. Supersede the multiple-instance assumption in architecture §5.1 for the Linux app.
- 2026-12-26 — AC7 covers one Linux app per effective user in the same Linux network namespace. A second launch exits without activating or controlling the first window. Preserve the existing no-display check before testing ownership.
- 2026-12-26 — The user approved recording with a warning when X11 indicators are unavailable and no recorder overlay can remain visible. Keep the existing REC checks. If an overlay may still be visible, block the start to keep it out of the video.

## Acceptance Criteria

1. **Identify monitors (AC1)**
   **Given** a working controller and overlays on X11 with the main window open, visible and idle, **when** the user starts the app or cycles MON, ALL and REGION, **then** each monitor shows one badge with its SOURCE number. Use an 88×88 physical pixel black square, green 4 px outline and centred white pixel-font number, inset 14 px from the upper left of that monitor. Fit the number inside the square. No idle border. Changing source or refreshing status leaves the same badges in place.

2. **Keep the start and end of every capture clean (AC2)**
   **Given** visible numbers, **when** REC starts, **then** remove every badge synchronously before entering `RecordingSession.StartAsync`. Discard old preview frames, clear the visible image before capture and restart preview without waiting for new video data. Keep them hidden through recording, pause, resume, STOP and confirmed CANCEL until both the actual session and the controller overlay are idle. A failed start returning to idle restores the numbers and preserves the recording error. A rejected cancellation leaves the current indicators unchanged. During finalization show no overlay.

3. **Mark only the selected region (AC3)**
   **Given** a REGION target, working overlays and a visible owner, **when** recording starts, pauses and resumes, **then** show a 6 px red (`#FF2244`), yellow (`#FFCC00`), then red border outside the even capture bounds. Omit a side with less than 6 px of available space on its own monitor. Keep the remaining sides. Every piece must have positive area, stay within that monitor and be disjoint from the captured pixels. A region filling its monitor has no pieces. For MON and ALL keep the normal status line and draw no border.

4. **Preserve input and visibility (AC4)**
   **Given** an owned test window under an indicator, **when** a number or border appears, **then** focus stays put. A click through its visible pixels reaches the underlying receiver exactly once. Covering and revealing a badge or remapping it preserves the numeral.
   **Given** an active selection, a minimized owner or a pending close, **when** a render arrives, **then** hide every piece. After selection completes or is cancelled, restore from current state. Do the same on restore or vetoed close. During finalization a veto still leaves the desktop clear. Closing or killing the app leaves no owned overlay window on the X server.

5. **Handle missing capabilities and failures safely (AC5)**
   **Given** Wayland, a missing controller or an unusable display, **when** the app starts, **then** preserve the existing startup behaviour and create no overlay windows. With a working X11 controller, a missing recording prerequisite alone must leave idle monitor identification available.
   **Given** failed native setup, partial construction or an update error, **when** the failure is detected, **then** clean up all acquired resources. Never map a window that might intercept input. Preserve the original session, preview and audio status channels. Apply the failure policy below to the REC control and the command itself.
   **Given** unavailable X11 overlays and no remaining visible indicator, **when** the usual REC checks pass, **then** show a separate yellow `WARNING: X11 overlays unavailable` and allow recording without badges or a border. STOP must still save a playable recording. A failing REC prerequisite must still block the start.
   **Given** an overlay that may still be visible, **when** the user attempts to record, **then** show `ERROR: Could not hide X11 overlays` and do not enter the recording session.

6. **Verify the saved video (AC6, L13)**
   **Given** a test pattern under a known badge position and a marked region, **when** recording MON, ALL and REGION through the L13 procedure, **then** no recorder badge or border appears in its output, including during an attempted second launch. Inspect the first frame, the pause/resume boundary and the last frame. Confirm the intended crop and click delivery independently. Record the user's verdict against the same build.

7. **Allow only one Linux recorder (AC7)**
   **Given** concurrent launches by the same user on the same Linux desktop, **when** they compete to start, **then** only one may enter Avalonia. For a healthy desktop exactly one main window opens. A losing launch exits immediately with code 1, empty stdout and one stderr line, `ERROR: MyScreenRecorder instance lock is already in use.`
   **Given** the first app is starting, idle, selecting, minimized, recording, paused or finalizing, **when** another launch competes, **then** the same rejection applies. It opens no window or overlay, starts no audio capture or ffmpeg, writes no app settings or media, and sends no focus or activation request. The first app retains its target, recording and controls.
   **Given** an owner has exited normally, failed to start or been killed, **when** a new launch tries again, **then** it may acquire ownership without manual cleanup. A close request that the app vetoes keeps ownership.

## Tasks / Subtasks

- [x] Task 1 — Confirm the baseline (AC: 1–7)
  - [x] Check the branch and dependencies against `docs/implementation/sprint-status.yaml` and `docs/planning/epics-linux-build.md` §2. Recheck the anchors below on the actual base. Preserve unrelated work. If the agreed mechanism or its owner changed, stop and surface the discrepancy before implementing.
  - [x] Check the exact native signatures, the installed Avalonia 12.1.4 overloads and their deprecation status before use. Verify the X11 and media prerequisites in Testing Requirements. Keep evidence outside the checkout.
- [x] Task 2 — Cover the rules where they live (AC: 1–5, 7)
  - [x] Add `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxOverlayManagerTests.cs` for the geometry and lifecycle tables, an interrupted start/stop, duplicate updates and failure cleanup. Use a small recording fake at the native boundary. Keep this suite independent of DISPLAY.
  - [x] Extend the partial `LinuxAppProcessTests` in `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessOverlayTests.cs` for actual placement, input delivery, colour, remapping and teardown. Check the missing behaviour before implementing it where executable.
  - [x] Add `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessInstanceTests.cs` to the same partial class. Exercise the real startup path and its competing processes as specified below.
- [x] Task 3 — Enforce single-instance startup (AC: 6, 7)
  - [x] In `src/MyScreenRecorder.Platform.Linux/LinuxInstanceLock.cs` acquire the per-user address atomically. In `src/MyScreenRecorder.Linux/Program.cs` guard the entire desktop lifetime after the no-display return. Keep acquisition errors separate from display and overlay failures.
- [x] Task 4 — Provide click-through windows (AC: 1, 2, 4, 5)
  - [x] Add `src/MyScreenRecorder.Platform.Linux/X11OverlayWindows.cs`. Own the display, windows and image resources. Support safe creation, painting, showing, synchronized hiding and idempotent cleanup. Verify empty input, remap and the pre-start hide on X11 before relying on them.
- [x] Task 5 — Project existing state onto the desktop (AC: 1–5)
  - [x] Add `src/MyScreenRecorder.Linux/LinuxOverlayManager.cs` for the state and geometry rules, badge rendering and reuse of unchanged pieces. Use existing resources from `src/MyScreenRecorder.Linux/App.axaml`.
  - [x] Add the failure notice in `src/MyScreenRecorder.Linux/MainWindow.axaml`. Wire `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` through the existing composition, synchronous render and lifecycle hooks. Handle the failure path below. Preserve selection, startup messages and the healthy window layout. Apply the approved preview restart on REC and preserve the other preview transitions.
- [x] Task 6 — Verify startup and actual capture (AC: 1–7)
  - [x] Execute the guard checks and integration cases below, then the epic §3 commands. Run L13 with `src/MyScreenRecorder.Linux`. Record the build, commands, visual evidence, any unmet prerequisites and user verdict in `docs/implementation/3-4-x11-overlays.md`.
- [x] Task 7 — Update the owners of the changed facts (AC: 1–7)
  - [x] Replace the several-instances statement in `docs/planning/linux-build-architecture.md` §5.1. Keep the one-spawn-thread rule. Document the startup order and error precedence in §§5.6 and 5.12. Include AC7 in the 3-4 entry of `docs/planning/epics-linux-build.md` §6 and the app test prerequisites in `CLAUDE.md`.
  - [x] Update `docs/planning/linux-build-architecture.md` §§5.8 and 5.12 with actual start/finalization ordering, lifetime, native dependencies and failure policy. Replace the stale timing sentence in §5.8. Update `docs/planning/epics-linux-build.md` §6 with the 3-4 result and hand the X11 dependencies to 4-1.
  - [x] Document Linux overlay behaviour and test prerequisites in `CLAUDE.md`. Check the Windows instructions in `README.md` for affected claims. Keep the Linux distribution guide with 4-1. Update the story and `docs/implementation/sprint-status.yaml` together as work progresses.

## Dev Notes

### Read first (in this order)

1. `docs/planning/epics-linux-build.md` §§1–3, L13 and §6. FR7 defines the visible result.
2. `docs/planning/linux-build-architecture.md` §§2, 3.2, 5.1, 5.6–5.9 and 5.12. These define the platform boundary and the X11 design.
3. `docs/implementation/3-3-region-selector.md` → Review Findings and `docs/implementation/3-2-live-preview.md` → Decision Record. Preserve the mixed-scale and preview guarantees with the REC exception in the Decision Record.
4. The controller, session, screen snapshot and main window below. Use the Windows files for visual measurements.

### Boundaries

Keep .NET 10, Avalonia 12.1.4 and xUnit v3 4.0.2 on Microsoft Testing Platform. Keep explicit imports and nullable checks. Use D7 for native wrapper documentation. A single Linux UI owner can derive the view from existing state. A single native owner can manage the pieces on its own connection. No second state machine, polling timer, per-monitor class hierarchy, new package or persisted option is needed.

### Baseline contract anchors

- `src/MyScreenRecorder.Core/Controller/RecorderController.cs` → `StartAsync`, `Refresh`, `ComputeOverlay`. After the start guard, `_starting` makes the overlay Recording. The synchronous `Changed` notification precedes session entry. The controller clears the pending-start override before its final refresh. See E2, E3 and E3b in `tests/MyScreenRecorder.Core.Tests/RecorderControllerCommandTests.cs`.
- `src/MyScreenRecorder.Core/Recording/RecordingSession.cs` → `StopAsync`, `CancelAsync`, `ResumeAsync`. STOP and confirmed CANCEL set Finalizing before awaiting the current segment's stop. Resume starts a segment from Paused. The controller maps Finalizing to an idle overlay.
- `src/MyScreenRecorder.Linux/AvaloniaScreenCatalog.cs` → `Snapshot` sorts physical bounds by X then Y. `src/MyScreenRecorder.Core/Capture/CaptureTarget.cs` → `ForRegion` handles clipping for the selected monitor and rounds width and height down to even values. Use the resulting target for drawing.
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` → the constructor subscribes `Render` to `Changed`. `RegionButton_Click` renders before showing the selector. `OnClosing` invalidates the operation before awaiting `PrepareCloseAsync`. `RegionSelectionGuard.Current` in `src/MyScreenRecorder.Linux/RegionSelector.cs` identifies the active operation.

### Single-instance startup

At `c36f585`, `src/MyScreenRecorder.Linux/Program.cs` evaluates the session and returns early for missing DISPLAY. It then calls the separate `StartAvalonia` method. Keep that method boundary so a rejected launch can exit without loading Avalonia. Apply the rules in this order.

| Input or event | Result |
|---|---|
| Missing or empty DISPLAY | Preserve the existing stderr and exit 1 even if another instance is open. Do not acquire the lock. |
| Nonempty DISPLAY, address occupied | Return the AC7 rejection before trying to open the display. This includes a different DISPLAY, a different profile or another copy of the binary. |
| Other failure to establish ownership | Report `ERROR: Could not acquire MyScreenRecorder instance lock: <cause>` on stderr and exit 1. Never continue unlocked. |
| Address acquired | Hold it throughout `StartAvalonia`, including a Wayland warning window, all transitions and teardown. Preserve the current unreachable-display diagnostic and exit 1 if opening the display fails. |
| Return, exception or process death | Dispose on every managed exit. The next launch attempts fresh ownership. Verify that surviving child processes do not keep the address reserved. |

Use one Linux abstract Unix-domain datagram socket. Bind once using `AddressFamily.Unix`, `SocketType.Dgram`, `ProtocolType.Unspecified` and a `UnixDomainSocketEndPoint` with a leading NUL, the fixed prefix `MyScreenRecorder.` and the invariant decimal effective UID from `geteuid()` (unsigned 32-bit on the target). Keep the native call and socket in Platform.Linux. Only `SocketError.AddressAlreadyInUse` from the bind means occupied. Dispose the socket on every failure, including partial setup. Keep the successful handle alive in `Program.Main`. The startup guard must never enable address reuse, exchange messages, enumerate or terminate other processes, or remove lock files.

The address is independent of DISPLAY, executable path, build, working directory and profile. It coordinates participating builds within one [Linux network namespace](https://man7.org/linux/man-pages/man7/network_namespaces.7.html). The [Linux Unix socket contract](https://www.man7.org/linux/man-pages/man7/unix.7.html) ties the abstract address to open references. Any process able to reserve that address can block startup. Occupancy does not authenticate the holder. Older unguarded binaries, separate namespaces and other users’ desktop content are outside this guarantee.

**Planning probe, 2026-12-26.** In isolated console processes on Linux .NET 10.0.14, a named mutex scoped to the current user across sessions admitted both processes when only `XDG_RUNTIME_DIR` differed. With the abstract socket exactly one contender acquired the address, including across separate process sessions and different profiles. A fresh process acquired it after normal exit and after SIGKILL. Repeat these checks in the actual application. Lock release alone cannot establish that the previous ffmpeg process has finished.

### Reference map — Windows to Linux

| Reference under `src/MyScreenRecorder/` | Linux application |
|---|---|
| `Overlay/MonitorOverlay.cs` → dimensions and margin | Reuse physical measurements. Filter each side at the monitor boundary. |
| `Overlay/OverlayPiece.cs` → `BuildBadge` | Use `PixelFont`, a black background, green trim and a fitted white number. Preserve the Linux font fallback. |
| `Overlay/OverlayManager.cs` → recording and pause colours | Use the matching Linux resources. Idle shows numbers only. Only REGION receives active borders. |
| `MainWindow.xaml.cs` → `OnStateChanged` | Honor minimize using Avalonia's existing `OnPropertyChanged(WindowStateProperty)` path. |

### ⚠️ Trap 1 — Both ends of the recording matter

At the 3-3 baseline, architecture §5.8 described an older start order. Use the controller's existing pre-start notification. Complete the native hide on the same thread before returning. Posting work to the dispatcher or sleeping for a fixed time can race capture. [Xlib's XSync contract](https://www.x.org/releases/current/doc/libX11/libX11/libX11.html) covers processing by the X server. Use real recorded pixels to establish what the compositor and ffmpeg delivered. On STOP, guard the last frames with the actual session state even if the overlay has already returned to Idle.

### ⚠️ Trap 2 — Physical pixels and thin gaps

Use `_screenCatalog.Monitors` and the target's monitor number. Keep root coordinates throughout. Never multiply by screen or window scale. The Windows fixed-width strips can intrude into a region after clamping. Omit each side independently. Do not shift it inward, move it to a neighbour or shrink the capture.

### ⚠️ Trap 3 — Visible windows can still break input

Keep the interactive selector distinct from these passive indicators. Use the existing display name and a dedicated `XOpenDisplay` connection, following `src/MyScreenRecorder.Platform.Linux/X11Pointer.cs` for ownership. Create raw override-redirect windows. Require a supported [SHAPE input region](https://www.x.org/releases/current/doc/xextproto/shape.html) and set it empty using `XShapeCombineRectangles` with `ShapeInput`, zero rectangles and `ShapeSet` before mapping each window. Check actual input delivery. Keep Avalonia's connection and process-wide error handling intact.

### Contract Guardrail

Apply the visibility rules in order on the UI thread. Derive a fresh decision after each event. Reuse an unchanged successful presentation.

| Input or event | Expected presentation or action |
|---|---|
| Before open, controller missing, non-X11, selector active, minimized, closing or disposed | No pieces. Suppress before awaiting selection or close. Ignore late notifications after teardown. |
| Session Finalizing, regardless of controller overlay | No pieces until the actual state changes. A close veto clears the pending-close flag and recomputes this same rule. |
| Overlay support unavailable | Keep indicators off. Follow AC5 for warning versus blocked start. |
| Both states idle | One number per monitor. Remove any remaining border first. |
| Controller Recording, session still Idle during start | Remove and synchronize all badges before allowing session entry. REGION may show its safe red strips. |
| Recording or Paused | Only safe REGION strips in the current colour. Keep numbers hidden while a transition is pending. Recompute after a failed resume or failed start. |
| Other transient combinations | Keep numbers hidden. Do not retain obsolete geometry. |
| Actual close, initialization failure or repeated disposal | Release owned resources once, before disposing the controller, session and audio on close. Do not let stale callbacks repopulate windows. |

For a region `[L,R) × [T,B)`, allow the left side only if `L - monitor.Left >= 6`. Apply the symmetric check on the right, top and bottom. Vertical strips span `[T,B)`. Horizontal strips span `[L,R)` extended by 6 px only at each eligible vertical side to fill the corners. The top strip ends at T and the bottom strip starts at B. Left ends at L and right starts at R. Never emit a rectangle with a positive-area intersection with the capture. One active region needs at most four strips in total.

Render each badge with Avalonia `RenderTargetBitmap` on the UI thread. Transfer pixels through `XPutImage` and retain a painted background pixmap for remapping and exposure. Pass only managed pixel data and physical geometry across the platform boundary. Respect XImage byte order, masks, depth and row stride. Reject unsupported layouts before mapping. Pair each image, pixel buffer, graphics context, pixmap, window and display with exactly one owner. Protect every acquisition from the next throwing call, including partial setup. Avoid double-freeing image storage.

### Failure policy

When overlay support fails, show the AC5 warning only if no indicator was mapped or every mapped indicator is confirmed hidden or destroyed. Keep the warning visible while overlays remain unavailable and recording is safe. Preserve the controller, selection, close and Linux startup checks in both the REC button state and its click handler. Put it in an initially hidden row beside the other notices in `src/MyScreenRecorder.Linux/MainWindow.axaml`. Keep the healthy window at its existing size. Suppress repeat setup on status updates. Do not overwrite capture errors, startup warnings or SAVED, and avoid re-entering `Render` through `ReportError`.

In `RecButton_Click`, after the existing guards, synchronously prepare a clear desktop before calling the controller. If a previously mapped piece cannot be confirmed hidden or destroyed, block that start before the session is entered. On this unsafe path, replace the warning with the AC5 error and keep REC blocked until safe cleanup is established or the app is restarted. Use the same idempotent hide operation for the controller’s pre-start render. Never abandon an active recording or disable STOP and CANCEL because of an overlay update failure. Keep this failure local to Linux. Distinguish an unavailable renderer from an unsafe hide in tests.

### File Structure Requirements

| Action | Paths |
|---|---|
| Create | `src/MyScreenRecorder.Platform.Linux/LinuxInstanceLock.cs`, `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessInstanceTests.cs` |
| Update | `src/MyScreenRecorder.Linux/Program.cs` |
| Create | `src/MyScreenRecorder.Linux/LinuxOverlayManager.cs`, `src/MyScreenRecorder.Platform.Linux/X11OverlayWindows.cs` |
| Update | `src/MyScreenRecorder.Linux/MainWindow.axaml.cs`, `src/MyScreenRecorder.Linux/MainWindow.axaml` |
| Create | `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxOverlayManagerTests.cs`, `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessOverlayTests.cs` |
| Update | `CLAUDE.md`, `docs/planning/linux-build-architecture.md`, `docs/planning/epics-linux-build.md`, `docs/implementation/3-4-x11-overlays.md`, `docs/implementation/sprint-status.yaml` |

### Testing Requirements

#### Single-instance process checks

- Reuse the serialized `LinuxAppProcessTests` fixtures, `CreateStartInfo` and the copied-app setup in `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs`. Start distinct child processes together, keep the winner open and verify exactly one owner and the AC7 result for every loser. Check the original window and its child process identities. A profile change alone must never bypass the guard.
- Repeat with a copied app missing `Avalonia*.dll`, a separate OS process session and different HOME, XDG directories (including `XDG_RUNTIME_DIR`) and DISPLAY. Vary the runtime directory alone as a regression case. Preserve the missing-DISPLAY result even with an owner. With no owner, recheck Wayland and the exact unreachable-DISPLAY outcome. Verify startup succeeds after the failed launch.
- Observe a duplicate during a real recording and confirm the same recording continues to a playable file. Check a vetoed close, normal owner exit and SIGKILL of the test-owned app with preview running. Start the replacement without deleting files. Independently verify that an exec’d child still running after owner death does not retain the bound socket. Keep the existing preview shutdown checks. Exercise an operational bind failure through a controlled failing acquisition and check the distinct error and absence of UI startup.
- If an unrelated instance already holds the address, report the unmet prerequisite. Never stop that instance or add a production bypass for tests. Use only owned processes and existing isolated profiles.

#### Geometry and guard checks

Use physical pixels, half-open intervals and original monitor bounds. Assert the exact surviving sides as well as containment and disjointness. An empty result must fail the interior case.

| Input | Expected |
|---|---|
| MON 3 at `(4480,143) 1920×1080`, accepted 641×361 drag from `(4600,250)` | Final target `(4600,250) 640×360`. Top `(4594,244) 652×6`, bottom `(4594,610) 652×6`, left `(4594,250) 6×360`, right `(5240,250) 6×360`. |
| REGION separated from any one side by 0 to 5 px, then exactly 6 px and more | Omit that side for every gap below 6, include it at 6 and above. Preserve the other eligible sides. Exercise every corner. |
| MON 3 drag from `(6399,1222)` to `(5758,861)` | Even target `(5758,861) 640×360` leaves 2 px at right and bottom. Only top and left survive. |
| Full even monitor, or an odd-sized monitor trimmed by one pixel per odd axis | No border for the full-area selection. Also cover an interior region with a negative monitor origin in pure tests. |
| MON or ALL in each active state | No strips. All idle numbers must be absent as well. |

- Reuse the Core order tests. Add Linux checks observing native calls and actual presentation. Hold the start and stop transitions open. Trigger status refresh, minimize/restore and close before and after the relevant notification and while the operation is pending. Check entry ordering, a failed start, pause/resume, rejected and confirmed cancel, stop, segment fault finalization, close veto and repeated teardown. Verify the state after each competing event.
- Simulate an unavailable display connection, missing SHAPE input support, unsupported image, failure after one mapped window and failure to clear it. Assert resource release, no input-blocking fallback, warning or error, and whether the recording start was reached. Inject failures through the narrowest callable seam that actually exercises the guard.
- In the safe failure case check both an otherwise eligible REC and a blocked prerequisite. Verify the warning survives status refreshes without masking recording errors or SAVED. Exercise REC → STOP with unavailable indicators on an isolated X11 fixture and check playback. In the unsafe case assert no recording start, including a direct invocation of the disabled command.
- For every new negative test, remove its specific guard in an isolated copy. Require the intended assertion to fail with the right input, then retest intact code. Never inject an input-blocking overlay on a shared desktop. Use an isolated X server or the fake for unsafe variants. Preserve the original checkout.

#### Integration and manual L13

- Extend the existing serialized Integration collection through the partial test class. Reuse `CreateStartInfo`, `WaitForOwnWindow`, `AssertOwnedWindow` and `X11Input`. Check prerequisites before allocating fixtures. Create the redirected HOME, Videos and XDG config directories before use. Clean only the test's own files, processes and windows in failure-safe teardown.
- Discover override-redirect pieces in the X root tree. Bind each to the launched PID and overlay-specific class and retain its XID. Use `wmctrl` only for managed windows. Verify geometry, colour, empty input region and focus. Put a receiver owned by the test underneath an actual badge and each border orientation. Confirm the pointer resolves to that receiver before sending a click. Check press and release there. Never click unknown desktop content. Check normal close and forced exit using the launched process identity.
- On the §5.6 reference layout compare badge origins `(14,130)`, `(1934,14)`, `(4494,157)` with root coordinates. Run at uniform scale and again with `AVALONIA_SCREEN_SCALE_FACTORS='HDMI-0=1;HDMI-1=1.5;DP-1=1.25'` scoped to the child app. Check physical placement after selector cancellation and window restore. Also exercise same-target renders and source replacement without duplicates or unexpected preview restarts.
- Run from the repository root with .NET 10 on PATH. The full Linux run needs the X11 desktop, audio prerequisites in `CLAUDE.md`, `xwininfo`, `xprop`, `wmctrl`, `libX11.so.6`, `libXext.so.6`, the SHAPE input extension, `libXtst.so.6`, `tools/linux/ffmpeg` and `tools/linux/ffprobe`. Record missing prerequisites and skipped cases as unverified.

```sh
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
dotnet run --project src/MyScreenRecorder.Linux
```

For L13 use a disposable profile and a desktop prepared for recording. Keep unrelated windows and private information out of the picture. Start with the instance address free. Record the build, monitor layout, scale factors, selected source and output path for each run.

1. With one visible number per monitor, verify focus and click delivery. Put contrasting content beneath a number. Choose that MON, record for about three seconds and STOP. Repeat with ALL. Include a run with the app preview inside the captured desktop. Check the picture at the badge locations and inside the preview for a stale copy. Repeat quick starts and stops. Preserve evidence of any leaked frame.
2. Place a known pattern inside and just outside the interior 640×360 example. Move the recorder outside it. Choose 720P and AAC. Record, attempt a second launch, pause, resume, then stop. Check the AC7 rejection, uninterrupted recording and absence of a second set of numbers. Expect red, yellow, red and finally the idle numbers. Confirm input under both border colours. Repeat the edge example and check the omitted sides.
3. For each run set `file` to its saved video and `frames` to a new empty directory owned by the check. Inspect playback and the decoded sequence. Check landmarks on each side, the former badge locations, the first and last frames and both sides of the resume join. The two example REGION outputs must measure 640×360. Allow the existing quality downscale on larger targets.

```sh
tools/linux/ffprobe -v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0:s=x "$file"
tools/linux/ffmpeg -v error -i "$file" -map 0:v:0 -fps_mode passthrough "$frames/%06d.png"
```

If an indicator is still visible after the approved preview reset, retain the exact recording and timing and stop for a decision on the affected contract. Do not substitute a delay, a changed capture rectangle or a weaker L13 check.

#### Definition of Done

Walk epic §3 in the Dev Agent Record. Record AC evidence, a clean Debug build without new warnings, both test runs, negative guard evidence, D7 review of added comments, updated documentation, Windows smoke marked inapplicable for this Linux-only scope, L13 on the development machine and explicit permission for any Git publication. Inspect `git diff --check` and the complete story diff including new files before handover. Keep evidence outside the repository.

### Previous Story Intelligence

3-1 introduced the composition in `fd872ad`. 3-2 added preview in `bc02119`. Preserve the existing healthy 640×618 check on the reference setup before synthetic input. 3-3 QA-1 found that screen scale and effective window scale could differ. Repeat the physical rightmost-pixel case from `LinuxAppProcessRegionTests.cs`. Keep real-time integration checks serialized as in the Epic 2 retrospective.

### Out of scope

Core and WPF changes, a new preview or recording pipeline, capture exclusion APIs for arbitrary desktop windows, selector rewrites, hot-plug refresh, Wayland capture, packaging, new processes and settings. Forwarding launch arguments or activating an existing window is outside this story.

### References

- [Source: `docs/planning/epics-linux-build.md` - FR7, NFR4, §§2–3, L13, §6 stories 1-4 and 3-1 through 3-4]
- [Source: `docs/planning/linux-build-architecture.md` - D1/D3/D5/D7/D9/D10, §§3.2, 5.1, 5.6–5.9 and 5.12]
- [Source: `docs/implementation/3-3-region-selector.md` - QA-1 correction and Agile QA retest] [Source: `docs/implementation/epic-2-retro-2026-12-04.md` - Lessons]
- [Source: `src/MyScreenRecorder.Core/Controller/RecorderController.cs` - StartAsync, Refresh and ComputeOverlay] [Source: `src/MyScreenRecorder.Core/Recording/RecordingSession.cs` - StopAsync, CancelAsync and OnSegmentFaulted]
- [Source: `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` - Render, OnOpened, OnPropertyChanged, OnClosing and OnClosed] [Source: `src/MyScreenRecorder.Linux/App.axaml` - colour and font resources]
- [Source: `src/MyScreenRecorder/Overlay/MonitorOverlay.cs` - dimensions] [Source: `src/MyScreenRecorder/Overlay/OverlayPiece.cs` - BuildBadge] [Source: `src/MyScreenRecorder/Overlay/OverlayManager.cs` - colours]
- [Source: `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs` - process fixture] [Source: `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs` - P3, X11Input] [Source: `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessRegionTests.cs` - scale cases and ownership]
- [Source: `src/MyScreenRecorder.Linux/Program.cs` - Main and StartAvalonia] [Source: `src/MyScreenRecorder.Platform.Linux/SessionCheck.cs` - Evaluate and NoDisplayMessage]

## Dev Agent Record

Baseline: `c36f585d3e96dfb8779c0c6de161d8bf058ded75` on `timmy/linux-3-4-x11-overlays`. PR #12 is included. The existing 3-3 closing record, this story and the tracker were prepared before implementation.

### Agent Model Used

- Implementation and automated tests — gpt-6.1-terra. Independent ownership and edge checks — gpt-6.1-sol.

### Debug Log References

- `Occupied_instance_address_rejects_before_opening_display` first reported a DISPLAY failure instead of the occupied address error. It passed after binding the abstract socket. The isolated test for repeated cleanup initially counted two disposals. It passed after guarding the native owner.
- Build and test logs, guard checks and selected recordings are kept outside the repository. The test target is the Debug apphost produced by the Linux project. L13 runs used separate profiles with no audio devices selected.

- 2026-12-28 — The development machine reports .NET SDK 10.0.403, X11 6400×1440 with the three monitors from §5.6, SHAPE 1.1, XTEST and PulseAudio on PipeWire. The local ffmpeg and ffprobe binaries report n9.0.2-39-g7adfbe40dc-20261031.

- Negative checks used disposable copies. Removing each 6 px side test, owner visibility, the pre-start or finalization guard, setup-failure cleanup, the unsafe REC guard, repeated-disposal protection, the startup diagnostic or missing-DISPLAY precedence caused the intended assertion to fail. Removing only the REGION kind check did not change valid MON or ALL output. Those targets already cover the monitor to within the even-pixel trim. A mutant showing numbers while actively recording MON was detected. Removing only the idle session check left the separate Finalizing guard intact. Bypassing both protections failed the close-veto test.

#### Verification on 2026-12-28

The Debug binaries for the corrected build have SHA-256 prefixes `edd1ea36` (app) and `ca5a173a` (Platform.Linux). The command lines below are from the repository root. Full logs and selected media are in the local project plan directory under `3-4-x11-overlays-verification-2026-12-28/agile-qa-edd1ea36/`. Test fixtures used the Debug apphost directly to control their environment.

```text
dotnet build MyScreenRecorder.sln -c Debug
Build succeeded.
    0 Warning(s)
    0 Error(s)

dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
  total: 520
  failed: 0
  succeeded: 520
  skipped: 0
  duration: 39s 215ms

dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
  Xunit.MicrosoftTestingPlatform.XunitException: System.TimeoutException : The operation has timed out.
Test run summary: Failed!
  total: 251
  failed: 1
  succeeded: 250
  skipped: 0
  duration: 1m 32s 633ms
```

The only failure in this full Linux run was `PulseSimpleCaptureIntegrationTests.AC3_default_source_and_sink_monitor_deliver_float32_48khz_stereo_within_100ms(loopback: False)`. The first sample did not arrive within the one-second wait at line 78. Repeating the full suite separately on the same binaries produced the same timeout with no other failures or skips. The same microphone check exceeded its 100 ms target before this fix (982 ms), as well as on both sides of PR #12. No audio code, device settings or test limits were changed.

The corrected transition tests passed before and after the isolated negative checks. Removing the reentry check, the render wait, invalidation, the second eligibility check, guard release on failure, the no-frame shortcut, the overlay hide or the REC prerequisites failed the corresponding tests. Adding a late guard reset after the session task completed failed `Earlier_session_completion_does_not_release_a_later_transition`.

#### Epic §3 checklist

1. AC1–AC5 and AC7 have automated or isolated X11 evidence below. The corrected recordings passed the AC6 pixel checks and the user confirmed L13.
2. Debug solution build passed without warnings.
3. Non-integration tests passed. The full Linux run executed the X11 cases at uniform and mixed scale, including the 3-3 regression. The microphone check failed as recorded above.
4. The guard checks above used isolated changes. In a separate Xephyr run, removing the empty input region failed the pointer destination check before the click. Accepting a presentation after disposal failed the exception assertion. Including the runtime directory in the address admitted concurrent owners. Skipping socket disposal blocked reacquisition. The same tests passed before and after the temporary changes.
5. Reviewed the added comments against D7. The native summaries explain ownership or input assumptions. The pixmap comment explains an asynchronous Xlib failure.
6. Updated the Linux sections of `CLAUDE.md`, the architecture and the epic. The Windows instructions in `README.md` still apply.
7. Windows smoke does not apply to this Linux-only change.
8. The user confirmed L13 on 2026-12-28 for the corrected Debug build (app DLL SHA-256 prefix `edd1ea36`).
9. The user authorized the 3-4 commit, branch push and pull request into `main` on 2026-12-28.

### Completion Notes List

- AC1–AC4, AC6 (partial) — Isolated Xephyr, Metacity without compositing, 6400×1440 with the three reference monitor bounds. In a disposable profile with MIC and SPEAKER set to NONE, the recorded REGION run used app DLL `79aff412` (SHA-256 prefix), with no scale override. Each number was at its expected physical origin. The test-owned receiver received a press and release through each badge and the red and yellow strips. The interior region had four strips. The lower-right region had only top and left. The second launch was rejected during recording and pause. Both recordings decoded as 640×360. The four corner markers and colour checks passed in every frame, including the joins at 43→44 and 36→37. The moving mark stayed inside the recorded area. See `region0.mp4` and `region1.mp4` in the evidence directory.
- AC5 — With app DLL `beb69bd7`, a process-local test fixture returned failure from `XShapeQueryVersion`. The app displayed the yellow warning, recorded MON 1, saved a playable H.264 file and kept the warning alongside SAVED. In a separate fixture, suppressing the overlay destroy request left the XIDs present at the removal check. REC showed the red error and stayed disabled. No session directory or output file appeared.
- AC7 — Concurrent launches from separate process sessions and profiles admitted one owner. Changing only the runtime directory did not admit another. With an owner, empty DISPLAY kept its original error. A new process acquired the address after normal close and after SIGKILL. A controlled preview child running `/bin/sleep` survived the original owner while a replacement opened a main window.
- AC2/AC4/AC7 — A controlled ffmpeg wrapper held concat open after STOP. Closing at that point left the main window open with no badges and a second launch was rejected. After release the file was saved and the badges returned. A rejected cancellation kept the strips, a confirmed cancellation discarded the recording. Minimize and restore, selector cancellation and duplicate launch while selecting or minimized were checked on the same isolated X server.
- AC5 — A fixture changed the second XImage mask to an unsupported layout after the first badge had been mapped. The app cleared all pieces, warned, and saved a decodable recording.
- Before the preview fix, the repeat at default scale kept the REGION crops clean and reproduced the preview issue on MON 2 and ALL. The `latest/` evidence folder contains `region0.mp4`, `region1.mp4`, `second.mp4` (MON 2), `all.mp4`, `unavailable.mp4`, the first and last MON 2 frames, the notices, logs and hashes. The user approved the preview restart.

### Review Findings

- [x] [Review][Patch] QA-1, L13 — The physical badge locations were clear, including during quick starts. When the main window was inside the target, its preview still showed a miniature badge in the saved video. App DLL `beb69bd7`, MON 2 1280×720 (3.532 s), ALL 3200×720 (3.266 s). The first and last MON 2 frames retained the copy. Evidence is stored outside the repository in `3-4-x11-overlays-verification-2026-12-28/before-preview-fix`. The approved fix invalidates queued preview frames, disposes the previous bitmap and waits for the cleared panel to render if an image was visible. See the corrected-build retest below.
- [x] [Review][Patch] The X server can reject a pixmap request even when Xlib returns a nonzero ID. A controlled zero-width second pixmap left an empty badge without a warning. The wrapper now reads its own pixmap back and checks mapping. Repeating the fault showed the yellow warning with no surviving indicators.
- [x] [Review][Patch] The badge integration check previously accepted any nonempty set. It now compares the complete set of physical origins on the reference display, including a mixed-scale run. The border test compares focus before and after mapping.
- [x] [Review][Patch] Repeated disposal after a partial setup failure is guarded. The re-entry test fails immediately if the session callback is entered twice.

#### Agile QA retest · 2026-12-28

**CONCERNS** — The user confirmed L13 on the corrected build. The stale preview defect is fixed on the tested X11 setup. The full Linux suite still has the pre-existing microphone timeout recorded above.

The corrected build ran in Xephyr under Metacity without compositing, at the reference 6400×1440 layout with default scale, 720P, AAC and both audio sources set to NONE. The independent run checked the hashes before and after recording. The same pixel check detected the miniature numbers on the original recordings.

| AC | Corrected-build evidence | Result |
|---|---|---|
| AC1 | `Reference_desktop_badges_are_owned_and_preserve_physical_positions` covers monitor origins and the selection round trip. The isolated desktop showed all three numbered badges before REC and after STOP. | Pass |
| AC2 | `Held_render_blocks_reentry_and_session_until_cleared_batch_renders` holds the render acknowledgement. The held-ffmpeg run started a segment while the replacement preview was still blocked, then restored a live image of the same size without a second restart. The concat fixture kept the badges hidden during finalization. | Pass |
| AC3 | `region0.mp4` and `region1.mp4` decoded at 640×360. The first selection had four outside strips and the lower-right selection had only the top and left. The colours changed from red to yellow and back. | Pass |
| AC4 | The owned receiver got the pointer events through badges and both border colours. The isolated run covered minimization, restore, cancelling selection, rejecting and confirming cancellation, and a close veto during finalization. | Pass |
| AC5 | Missing SHAPE support and partial native setup produced a warning and a playable file. Failed removal prevented session creation. The failed pixmap case left no indicators. | Pass |
| AC6 | Checked every decoded frame of `mon2.mp4` and `all.mp4` at the physical badge positions and inside the visible preview. The panel was blank for the first seven frames of each recording, then live. No badge appeared. Both REGION outputs retained corner markers and movement with no border at the start, pause/resume joins or end. | Pass, confirmed by the user |
| AC7 | Duplicate starts were rejected during REGION recording and pause and during the finalization veto. The saved files remained playable. See also `Simultaneous_launches_have_exactly_one_owner` and `Exec_child_does_not_inherit_the_instance_socket`. | Pass |

The review covered correctness, regressions, architecture, edge cases and test coverage. The project specifies no separate lint or coverage threshold for this change. No new defect was confirmed in the REC change. A separate diagnostic build temporarily paused the handler after the dispatcher wait and, in a second scenario, after the composition batch rendered. At each point, minimizing and restoring cancelled the pending start. The next explicit REC saved a new video. Closing at either point exited without creating a recording. The temporary waits were confined to a disposable copy and removed after the checks.

### File List

- `src/MyScreenRecorder.Linux/Program.cs` (UPDATED — hold the instance lock through Avalonia shutdown)
- `src/MyScreenRecorder.Platform.Linux/LinuxInstanceLock.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/X11OverlayWindows.cs` (CREATED)
- `src/MyScreenRecorder.Linux/LinuxOverlayManager.cs` (CREATED)
- `src/MyScreenRecorder.Linux/LinuxOverlayRenderer.cs` (CREATED — keep Avalonia drawing out of the display-independent rules)
- `src/MyScreenRecorder.Linux/MainWindow.axaml` (UPDATED — separate overlay notice)
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` (UPDATED — display lifetime, REC guard and preview reset)
- `src/MyScreenRecorder.Linux/PreviewStartTransition.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/PreviewStartTransitionTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxOverlayManagerTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessOverlayTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessInstanceTests.cs` (CREATED)
- `docs/planning/linux-build-architecture.md` (UPDATED — single instance, overlay contract and ordering)
- `docs/planning/epics-linux-build.md` (UPDATED — 3-4 acceptance and 4-1 dependencies)
- `CLAUDE.md` (UPDATED — Linux behaviour and test prerequisites)
- `docs/implementation/3-3-region-selector.md` (UPDATED — record merged PR #12)
- `docs/implementation/3-4-x11-overlays.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — 3-3 done, 3-4 in review)

## Change Log

- 2026-12-28 — [PR #13](https://github.com/TimmyGray/MyScreenRecorder/pull/13) merged into `main` as `0ba3920` after review and the user’s L13 confirmation. Debug build, non-integration and X11 tests passed. The full Linux run on `4284e6c` failed the default microphone check (1003 ms to first data against 100 ms). The same check timed out on the pre-merge `main` at `c36f585`.
- 2026-12-28 — The user confirmed L13 after the preview fix. Moved 3-4 to `review` with the microphone timeout documented in the QA results.
- 2026-12-28 — Cleared and restarted preview on REC after reproducing the miniature number. Agile QA verified physical badge positions and the captured preview on the corrected build.
- 2026-12-28 — Began implementation and exercised the native windows, single-instance guard and recording paths. Identified a stale badge in the preview during L13.
- 2026-12-28 — Verified the 3-3 dependency on `main` and prepared 3-4 for development with the approved single-instance and recording warning decisions.
- 2026-12-25 — Expanded FR7 and L13 into explicit monitor, recording, input, failure and lifecycle checks. Added physical measurements from the Windows reference, whole-side omission from §5.8 and the finalization guard from the actual session order. Added first-frame, resume and last-frame evidence to distinguish a clean crop from a missed badge.
- 2026-12-26 — Added AC7 following the user’s single-instance decision. Specified duplicate startup, release on exit, recovery and the check during recording. Kept the overlay failure policy separate.
- 2026-12-26 — Confirmed the warning policy in AC5. Added acceptance checks for recording without indicators, unchanged REC prerequisites and a failed hide that must block capture.
