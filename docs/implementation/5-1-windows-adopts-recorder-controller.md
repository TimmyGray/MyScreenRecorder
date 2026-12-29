# Story 5.1: Windows MainWindow adopts RecorderController

Status: done

## Story

As a maintainer of MyScreenRecorder,
I want the Windows and Linux apps to use the same tested recording controls,
so that a fix to selection, recording or status logic reaches both apps while Windows users keep their familiar WPF interface.

<!-- Track: Windows UI — Covers: Epic 5 item 5-1, D3 — Preserves: D7, D8, D9, NFR2 — Windows smoke: W1–W9 on the new EXE — Needs: 1-4 -->

## Decision Record

- 2026-12-28 — Use `459675d` ([PR #15](https://github.com/TimmyGray/MyScreenRecorder/pull/15)) as the Windows baseline. Story 1-4 supplied the controller. The published `v1.2.0-rc.2` passed W1–W9 before adoption. Require a fresh Windows run for 5-1 because the WPF event handlers change.
- 2026-12-28 — Keep the six existing `PlatformServices` members. Pass a Windows `IScreenCatalog` directly to the controller as in architecture §4. Keep the two overlay enums and map them in the view. This limits the migration to the Windows application.
- 2026-12-28 — Adopt the 1-4 decisions on a single monitor snapshot per controller, rejected selections during startup and the overlay change before capture. Keep the existing close policy, including the pending-start case below. No settings migration, new window framework or change to recording formats.

## Acceptance Criteria

1. **One Windows composition root.** **Given** a WPF window, **when** it loads, **then** one controller uses the window's session, audio engine, device catalog and ffmpeg locator. It receives the Windows monitor list in the existing order. With valid devices and ffmpeg the initial status is `READY`. Missing ffmpeg gives `ERROR: ffmpeg not found` and disables REC. Startup and rendering leave the settings file untouched.

2. **Selections and persistence.** **Given** an idle window, **when** the user cycles SOURCE, VIDEO QUALITY, MIC, SPEAKER or AUDIO QUALITY, **then** the controller owns the displayed index, device change and saved settings. First run picks system defaults when their IDs appear in the device lists. Later runs restore saved devices, with `NONE` for null or unlisted IDs. Restore ALL or the chosen monitor, falling back to primary then first for a missing monitor. A refused selection snaps back without a write or device change.
   - **Given** an idle window with REGION open, **when** the user accepts a rectangle and the window is still eligible, **then** its physical bounds and monitor number go to `SetRegion` once. The new region replaces any earlier region in SOURCE and drives preview, overlay and capture. Restart restores its monitor. Escape or right-click leaves the selection and settings unchanged.

3. **Window feedback.** **Given** a selected target, **when** the user changes source, starts, pauses, resumes, stops or encounters a failed start, **then** preview follows the target and the window reflects the controller's controls, pause label, status and overlay. Hide badges before session start. Restore idle badges on failed start. Minimize hides overlays and restore shows the current state. Both armed meters respond to sound while idle and recording. No Windows overlay appears in the video.

4. **Recording and OPEN.** **Given** an active recording, **when** the user pauses, resumes and stops, **then** the result is one playable file with the selected qualities. CANCEL defaults to No and leaves the session running or paused on refusal. Yes discards the current recording on successful cancellation. **Given** a saved file, **when** OPEN is clicked, **then** Explorer selects the file if still present and otherwise opens the output folder. Use the same folder when there is no last file, including before the first save. Report launch exceptions through the controller.

5. **Close and cleanup.** **Given** a user close request, **when** the session is idle, recording, paused or finalizing, **then** follow the lifecycle table below. Closing an established recording or pause saves once on success. A rejected close leaves the window usable. Repeated requests during the same close cannot start another stop. No callback updates a closed window and no recording ffmpeg remains after normal exit.

6. **Windows acceptance.** **Given** a build from the 5-1 changes, **when** the local checks and the user's Windows checks below finish, **then** record their results against the tested revision in the Dev Agent Record. Require W1–W9 under the epic's W3 exception before marking the story done.

## Tasks / Subtasks

- [x] Task 1 — Establish the baseline and add the Windows catalog (AC: 1, 2, 6)
  - [x] Run the local commands below. Compare `src/MyScreenRecorder/MainWindow.xaml.cs` and `MainWindow.xaml` with `459675d` before editing. Use the current layout, button bindings and Windows services as the reference.
  - [x] Add `src/MyScreenRecorder/Platform/Windows/WindowsScreenCatalog.cs` in `MyScreenRecorder.Platform.Windows`. Implement `IScreenCatalog.GetMonitors()` by returning `ScreenInfo.GetMonitors()` from `src/MyScreenRecorder/Capture/ScreenInfo.cs`. Keep its Left/Top order, one-based numbering, primary flag and physical bounds.
- [x] Task 2 — Compose and bind in `src/MyScreenRecorder/MainWindow.xaml.cs` (AC: 1, 2, 3)
  - [x] Compute `firstRun` from file absence before `Settings.Load()`. Pass that settings instance and its `Save` method. Construct the controller once during Loaded initialization. On failure surface the exception through the existing WPF error path and keep recording unavailable. Start timers and preview only after successful construction. Preserve layout adjustment and trimmed tooltips.
  - [x] Pass a WPF dispatcher post for session notifications. Replace direct session subscriptions and the window's target, device and settings logic with a synchronous render on `Changed` plus an initial render. Bind all five cyclers, REGION, status, controls, preview, overlays and both timers as described below.
- [x] Task 3 — Delegate commands and finish the WPF lifecycle in `src/MyScreenRecorder/MainWindow.xaml.cs` (AC: 3, 4, 5)
  - [x] Wire the existing REC, PAUSE, STOP and CANCEL handlers to `StartAsync`, `PauseOrResumeAsync`, `StopAsync` and `CancelAsync`. Supply the existing owned Yes/No warning dialog as the confirmation delegate. Use `LastFile` and `ReportError` in OPEN.
  - [x] Use `PrepareCloseAsync` in `OnClosing` and release window-owned resources in `OnClosed`. Remove duplicate command flags, error strings, level smoothing and last-file tracking. Retain view guards for initialization, pending picker and close re-entry.
- [x] Task 4 — Verify and document the adoption (AC: 1, 2, 3, 4, 5, 6)
  - [x] Re-run the existing `tests/MyScreenRecorder.Core.Tests/RecorderController*Tests.cs` and `LevelMeterTests.cs` through the solution commands. Check the Windows wiring and the negative paths in Testing Requirements.
  - [x] Record the Windows user's result for this EXE in `docs/implementation/5-1-windows-adopts-recorder-controller.md`.
  - [x] Update the Core overview and UI paragraph in `CLAUDE.md` and the adoption wording in `docs/planning/linux-build-architecture.md` (D3, §§4, 7 and 8) for both consumers. Check `README.md` against unchanged usage. Keep the story and `docs/implementation/sprint-status.yaml` in sync through development and review.

## Dev Notes

### Read first (in this order)

1. Read [architecture](../planning/linux-build-architecture.md) §§2–4 and the [epic](../planning/epics-linux-build.md) §§2–4 and Epic 5.
2. Read the [1-4 decisions](1-4-recorder-controller.md#decision-record), then `src/MyScreenRecorder.Core/Controller/RecorderController.cs` with `ControlState.cs`, `StatusLine.cs` and `OverlayMode.cs`.
3. Compare the WPF files below with `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` for the controller wiring only. Keep the Windows visual and native behavior in WPF.

### Contract Guardrail

Keep `net10.0-windows`, `win-x64`, WPF, NAudio 2.2.1, nullable checks, explicit imports and D7. Reuse `WasapiAudioCaptureFactory`, `MmDeviceCatalog`, `JobObjectProcessLauncher`, `WindowsNamedPipeFactory`, `GdiGrab` and the existing locator options. Preserve `typeof(MainWindow).Assembly`, resource `ffmpeg.exe` and extraction under local application data. Share the locator between session and controller.

| Input or owner | WPF responsibility |
|---|---|
| `Cycler.Changed` | Send the current index to the matching `SelectSource`, `SelectVideoQuality`, `SelectMic`, `SelectSpeaker` or `SelectAudioQuality`. Render each controller list and index with `SetItems`, which does not raise `Changed`. |
| `RegionSelector.SelectAsync()` | Keep REGION disabled across renders while pending. Reject re-entry. Ignore a late result while closing or after disposal. Release the guard in `finally`. Let the controller enforce selection eligibility. |
| `Controls` | Apply each selector and transport flag and `PauseLabel`. Keep OPEN independent. Leave selection rejection during a pending start to the controller. |
| `Status` | Use `Tips.Set` with the full text. Map Normal to FgBrush, Recording and Error to RedBrush, Warning to YellowBrush and Success to GreenBrush. Leave formatting and message precedence to Core. |
| Dispatcher timers | At `MeterIntervalMs` (50 ms), call `TickMeters()` and copy both levels to the meters directly. At `StatusIntervalMs` (500 ms), call `UpdateStatus()`. |
| `Target` and `Overlay` | Start the GDI `PreviewGrabber` on load, keep it running across minimize and recording, then stop it on close. Map Idle, Recording and Paused to the corresponding WPF `OverlayState` for `OverlayManager.Update`. Keep `SetVisible` on window state changes and Win32 capture exclusion. |
| OPEN | Read `LastFile` once. Use Explorer's existing quoted `/select` argument or `AppPaths.OutputFolder`. Pass the raw exception message to `ReportError`. |

### ⚠️ Trap 1 — Two different notification paths

Pass a [dispatcher post](https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatcher.begininvoke?view=windowsdesktop-10.0) for session callbacks. Handle the controller's own `Changed` immediately on the UI thread. Posting that render again can delay the pre-start overlay update until after session startup. `TickMeters()` emits no `Changed`. Use the meter tick itself to paint the levels.

### ⚠️ Trap 2 — A completed close decision

`PrepareCloseAsync` can complete synchronously. WPF disallows calling `Close()` during [Closing](https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.closing?view=windowsdesktop-10.0) (WindowsDesktop 10 reference, `PresentationFramework.xml`, `E:System.Windows.Window.Closing`). Allow an immediate approval to finish the original close. For a pending decision, cancel the original event before yielding, guard repeat requests, then post one authorized close on approval. Release the guard on veto or exception. Preserve an existing cancellation.

| Starting state and event | Decision, result and retry |
|---|---|
| Idle or close requested before initialization | Allow an ordinary idle close. No recording to finalize before initialization. |
| Start pending while the session is still Idle | Preserve the 1-4 E10 decision to allow close. This case carries no promise of a saved file. |
| Recording or Paused, first close | The controller awaits its stop path. On success verify the saved file. On finalization failure preserve the session's error and recovery parts. The controller still allows close after the stop attempt. |
| Same close still pending | Suppress duplicate requests through the deferred close. Do not retry the stop. |
| Already Finalizing from STOP or confirmed CANCEL | Veto close. Let that operation finish. A later user request gets a fresh decision. |
| Closed, queued notification or late picker result | Stop both timers and preview, dispose overlays, controller, session and audio in that order. Ignore late work and leave settings unchanged. |

### File Structure Requirements

| File | Change |
|---|---|
| `src/MyScreenRecorder/Platform/Windows/WindowsScreenCatalog.cs` | Add the Windows catalog adapter. |
| `src/MyScreenRecorder/MainWindow.xaml.cs` | Replace duplicate state and actions with controller binding. |
| `CLAUDE.md`, `docs/planning/linux-build-architecture.md` | Describe the completed adoption during implementation. |
| This story and `docs/implementation/sprint-status.yaml` | Record progress and evidence. |
| `src/MyScreenRecorder/MainWindow.xaml`, `Theme.xaml`, `app.manifest` and native helpers | Preserve layout, styles, DPI handling and native behavior. |

### Testing Requirements

#### Local checks

Run from the repository root before and after the migration.

```sh
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
```

Require a successful build without new warnings and passing tests. Inspect the complete diff including new files. Confirm the WPF window calls no session transport methods directly, has no direct session event handlers and no longer writes selection fields itself. Check D7 and the epic §3 checklist. The Linux desktop suite is outside this Windows-only change.

| Existing coverage in `tests/MyScreenRecorder.Core.Tests/` | Guarantee to preserve |
|---|---|
| `RecorderControllerInitTests.cs`, `RecorderControllerSettingsTests.cs` | Defaults, unknown devices, missing ffmpeg, one screen read, no startup save, regions, refused edits during start and stale controls. |
| `RecorderControllerControlsTests.cs`, `RecorderControllerStatusTests.cs`, `LevelMeterTests.cs` | Enablement, severity, displayed text and level decay. |
| `RecorderControllerCommandTests.cs` | E2–E3 pre-start overlay and failure, E8–E10 confirmation and close, E11–E16 OPEN data, callbacks, disposal and levels. |
| `RecorderControllerSessionTests.cs` | Controller with a real session and test platform dependencies. Its W-prefixed test names are separate from the manual Windows checklist. |

Reserve new tests for uncovered behavior. For any new negative test, remove the relevant guard in an isolated copy, observe the intended failure, then confirm the unmodified version passes. Keep Core tests independent of WPF.

#### Real Windows acceptance

Build the candidate with `.\build.ps1`. Record the revision and the SHA-256 of `dist\MyScreenRecorder.exe` using `Get-FileHash`. Run that file without an adjacent or PATH copy of `ffmpeg.exe`. Start W1 with no app settings in a test profile, working mic and speakers and a stable monitor layout. Preserve the settings across W9. Run [W1–W9](../planning/epics-linux-build.md#4-windows-smoke-checklist-run-by-the-user) including both claps, REGION, ALL, cancel, WAV, close and restart. Missing tail claps alone follow the epic's 5-8 exception. Record any other failure against 5-1.

Check these WPF bindings during the same run.

- Before changing anything, check that startup creates no settings file. Cycle available monitors and ALL. Verify preview and idle border track the selection. Accept a region, cancel a replacement with Escape and check the original target stays selected. Restart after selecting REGION and verify its monitor is restored.
- Watch meter movement, the red recording and yellow paused states, PAUSE/RESUME text and overlay hide/restore on minimize. Decline CANCEL with the default No, continue and save. Check the green saved status and OPEN selection. Move that test output aside and check folder fallback.
- Close once while idle and once while paused. Repeat close during the same close-driven save and check for a single exit. Separately, click STOP and try to close while finalization is visible. Verify that this request is vetoed and a fresh close succeeds after the save. Check for a single playable result per successful save and no remaining recorder child process. Record any timing case that could not be observed separately from the Core test evidence.

### Previous Story Intelligence

Story 1-4 (`8055311`) put the control logic in Core. Its snapshot applies to controller targets, including ALL and region clamping. The native picker and overlay manager can still query Windows for their own windows. Story 3-1 demonstrates a second UI consuming the controller. Story 4-2 provides a Windows comparison build. No earlier story in Epic 5 supplies a Windows binding.

### Out of scope

Keep the recording pipeline, shared contracts, Linux app, native picker window lifetime, packaging and releases unchanged. Exclude hot-plug support, new persistence fields, a second view model, a Windows test framework and unrelated Epic 5 items. Do not copy X11-specific preview, process or overlay policy into WPF.

### References

- [Source: `docs/planning/epics-linux-build.md` - §§2–4, Epic 5 item 5-1 and W3 exception]
- [Source: `docs/planning/linux-build-architecture.md` - D3, D4, D7–D9 and §4]
- [Source: `docs/implementation/1-4-recorder-controller.md` - Decision Record and AC1–AC6]
- [Source: `docs/implementation/4-2-release-workflow.md` - Completion Notes List]
- [Source: `src/MyScreenRecorder/MainWindow.xaml.cs` at `459675d` - Initialize, RegionButton_Click, OpenButton_Click, UpdateUi, UpdateStatus and OnClosing]
- [Source: `src/MyScreenRecorder.Core/Controller/RecorderController.cs` - constructor, selection, commands, PrepareCloseAsync and Dispose]
- [Source: `src/MyScreenRecorder.Core/Recording/RecordingSession.cs` - StopAsync, FinalizeAsync and Dispose]

## Dev Agent Record

Baseline `459675df5a734e21c778a3d909f8df9bf997269e` on `timmy/linux-5-1-windows-adopts-recorder-controller`. The user confirmed Windows acceptance on 2026-12-29.

### Agent Model Used

Implementation by the development worker (`gpt-6.1-terra`). Independent review by `gpt-6.1-sol`.

### Debug Log References

Local verification on Linux, 2026-12-28. Logs, the source manifest and temporary probes are in the local plans folder under `5-1-windows-adopts-recorder-controller-verification-2026-12-28`.

- The Debug solution build and non-Integration suite passed before and after the migration. Final output from the commands in Testing Requirements follows.

```text
Build succeeded.
    0 Warning(s)
    0 Error(s)

Test run summary: Passed!
  total: 520
  failed: 0
  succeeded: 520
  skipped: 0
```

- **AC1–AC4** — An assembly metadata check first detected the missing Windows catalog, missing controller calls and direct session subscriptions and commands in the baseline. The new Debug and Release assemblies passed the same checks.
- **AC1–AC5** — A temporary Linux harness compiled the window code and catalog against the real Core controller, audio engine and settings. It substituted window controls, the dispatcher queue, timers, native services, Explorer and recording session. It exercised first run, failed startup, absent ffmpeg, settings restoration, all five cyclers, meter and status ticks, overlay order, picker results, cancellation, OPEN arguments and close races. Isolated changes to guards, rendering, timers and file selection failed their respective assertions. The unmodified code passed.
- **AC6** — PowerShell 7.7.1 ran `build.ps1` on Linux in an isolated copy of the candidate with the same Windows ffmpeg downloaded by the script in the first build. Both bundled application assemblies matched their Release outputs byte for byte. The embedded `ffmpeg.exe` matched the build input. This verifies packaging. WPF, Explorer, actual media and device behavior require Windows.

#### Windows acceptance

| Candidate | SHA-256 |
|---|---|
| `dist/MyScreenRecorder.exe` | `d7eeda43c122556bef31e4fce96624427a0eb753581e6131817e360ef3986826` |
| Build source manifest (`candidate.inputs`) | `6648ed3582d21d9826aca1f691dc34bbc9eb193ae13efe1566425234cc3df210` |
| Embedded Windows ffmpeg | `ed8f66cb877087a96f5bbb40a2944f0e764f2ad8870d5cb647360d912e62bc07` |

On 2026-12-29 the user confirmed that [W1–W9](../planning/epics-linux-build.md#4-windows-smoke-checklist-run-by-the-user) and the [additional window checks](#real-windows-acceptance) passed on Windows with the 5-1 EXE identified above. The requested setup excluded a separate `ffmpeg.exe` beside the app or on `PATH`.

### Review Findings

- [x] [Review][Patch] The first close handler granted approval before the dispatcher resumed. An intervening request could close the window early. `MainWindow.xaml.cs` now keeps the pending guard through the dispatcher yield and grants approval immediately before `Close()`. The competing request was suppressed in the retest.
- [x] [Review][Patch] A veto of the deferred close left REGION disabled. The same handler releases both flags in `finally` and refreshes the surviving window. The retest exercised a new recording command after the veto.
- [x] [Review][Patch] Replaced the initially unawaited dispatcher operation (CS4014) with an awaited yield. Independent follow-up review found no outstanding code defect. The stand-ins leave desktop timing and native behavior to Windows acceptance.

#### Agile QA · 2026-12-29

**PASS.** No findings detected. Reviewed the working tree against `459675d` for correctness, regressions, architecture and quality, edge cases and performance, and test coverage.

- The Debug solution build passed without warnings. `dotnet test --project tests/MyScreenRecorder.Core.Tests` and the non-Integration solution suite in [Local checks](#local-checks) passed without skips.
- **AC1–AC3** — The packaged WPF assembly passed the controller and catalog checks. The isolated window harness verified startup, settings, selection refusal, meters, overlay order and failed start. After replacing a region and cycling away and back, the preview and the session's start arguments both used the replacement bounds.
- **AC4–AC5** — The harness verified CANCEL, Explorer arguments and errors, a close during finalization, repeated close requests and recovery after a veto. Removing the close guards in isolated copies failed the corresponding assertions. The unmodified code passed. The harness used stand-ins for WPF and native services.
- **AC6** — Verified the source manifest and embedded ffmpeg. A separate Release publish with the source path mapped to the original build directory matched the tested EXE byte for byte. The [Windows result](#windows-acceptance) covers the real desktop and media checks.

### Completion Notes List

Both windows now use `RecorderController`. The WPF view keeps the native preview, overlays, region picker, Explorer and lifecycle. The controller takes a single monitor snapshot for its targets, rejects edits during startup and switches overlay mode before session start. Close while startup is still Idle retains the 1-4 decision.

#### Epic §3 checklist

| Item | Result |
|---|---|
| 1. Acceptance criteria | AC1–AC6 passed. See the [QA review](#review-findings). |
| 2. Build | Debug solution build passed without warnings. Windows publish succeeded. |
| 3. Tests | Non-Integration solution suite passed. No Linux UI or platform change. |
| 4. Failure controls | Isolated negative controls caught the removed guards and incorrect bindings. |
| 5. D7 | Reviewed the WPF close re-entry comment against WindowsDesktop 10.0.14 reference documentation. |
| 6. Documentation | Updated the architecture and CLAUDE. README commands and controls still apply. |
| 7. Windows | The user reported W1–W9 and the additional window checks passed on the 5-1 EXE. |
| 8. Linux | No Linux desktop smoke assigned to this WPF story. |
| 9. Git | The user authorized commit `91adc6c`, the branch push, PR #16 and the merge after review. |

### File List

- `src/MyScreenRecorder/MainWindow.xaml.cs` (UPDATED — WPF controller integration)
- `src/MyScreenRecorder/Platform/Windows/WindowsScreenCatalog.cs` (CREATED)
- `CLAUDE.md` (UPDATED — Windows composition)
- `docs/planning/linux-build-architecture.md` (UPDATED — D3 and §§4, 7, 8)
- `docs/implementation/4-2-release-workflow.md` (UPDATED — close the merged story)
- `docs/implementation/5-1-windows-adopts-recorder-controller.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — close Epic 4 and track 5-1)

## Change Log

- 2026-12-29 — [PR #16](https://github.com/TimmyGray/MyScreenRecorder/pull/16) merged into `main` as `b7a1bf1` after review. Its tree matches the tested `91adc6c`.
- 2026-12-29 — Agile QA passed. Recorded the user's Windows result and moved 5-1 to `review`.
- 2026-12-28 — Implemented the Windows binding, corrected both close cases and verified the packaged candidate locally. Requested real Windows acceptance.
- 2026-12-28 — Started the WPF migration from the reviewed 5-1 plan at `459675d`.
- 2026-12-28 — Expanded the one-line Epic 5 item into AC1–AC6 using D3, the 1-4 decisions and current WPF behavior. Added explicit Windows acceptance for this migration and separated the earlier release evidence.
