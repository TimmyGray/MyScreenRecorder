# Story 5.3: OPEN selects the file

Status: done

## Story

As a Linux user who has just saved a recording,
I want OPEN to show the recording selected in its folder,
so that I can find the right file without comparing timestamps.

<!-- Track: Linux UI — Covers: Epic 5 item 5-3, FR8, NFR4 — Preserves: FR1, FR3, FR9, D1, D3, D7, D10 — Needs: 1-4, 3-1 — Linux smoke: L9 extended — Windows smoke: no Windows or Core change -->

## Decision Record

- 2026-12-29 — [PR #17](https://github.com/TimmyGray/MyScreenRecorder/pull/17) merged as `e4cd4e6`. Use the existing Linux OPEN button and preserve the recovery status precedence from 5-2.
- 2026-12-29 — Follow the Windows choice of target using `RecorderController.LastFile`. Keep desktop integration in the Linux UI. FR8 and the 3-1 decision on `xdg-open` still govern the folder path.
- 2026-12-29 — Use the session bus through `Tmds.DBus.Protocol` 0.94.1. Avalonia.FreeDesktop 12.1.4 already brings this version into the Linux app. Declare the direct use explicitly. This keeps the existing process-launch boundary and needs no additional desktop command.
- 2026-12-29 — The user chose to open the recordings folder automatically on timeout to preserve FR8. Use one two-second deadline for connecting and waiting for the reply. The private test service received `ShowItems` even when it withheld the reply. A file manager that acts late may therefore open a second window.

## Acceptance Criteria

1. **Show the saved recording.** **Given** a successful STOP and a still-existing MP4 or MKV in this app session, **when** the user presses OPEN, **then** take one snapshot of `_controller?.LastFile` and request selection of exactly that file through `org.freedesktop.FileManager1.ShowItems`. On success leave the status alone and skip `xdg-open`. On a supporting X11 desktop verify the file is highlighted in its parent folder without starting playback.

2. **Open the folder directly.** **Given** a null controller or null `LastFile`, **when** OPEN is pressed, **then** open `AppPaths.OutputFolder` once without contacting D-Bus. This covers startup, restart with old recordings on disk, a removed file, a new recording and a completed CANCEL. Keep OPEN available outside a pending OPEN or close, including when REC is disabled.

3. **Handle failed selection.** **Given** a saved target, **when** URI encoding, connection or `ShowItems` fails, **then** immediately try to open `AppPaths.OutputFolder` once. If connecting or waiting for the reply exhausts the shared two seconds, automatically try the same folder once, even if the request was already sent. Do not retry selection or act on a late reply. A successful folder launch adds no error. Release OPEN for the next click. Closing the window cancels the operation as specified in AC6.

4. **Preserve folder behavior.** **Given** either route to the folder, **when** the app starts `xdg-open`, **then** pass the original folder as the only argument and detach. A synchronous startup exception follows the existing view error path. A later exit code or stderr produces no new status. The previous-recording block retains its priority.

5. **Keep the window responsive.** **Given** an OPEN waiting for a connection or reply, **when** another OPEN arrives, **then** ignore it while the first is pending. Other commands, preview and status updates retain their own eligibility. REC starting during the wait does not retarget the request. The next accepted click reads a fresh snapshot.

6. **Respect close.** **Given** a pending OPEN, **when** closing begins, **then** invalidate that operation immediately without waiting for the desktop. Suppress any further request, folder launch, error or view update from it. If closing is vetoed, allow another OPEN. A late reply or cleanup from the old operation cannot affect the new one. An external request already delivered may still take effect.

## Tasks / Subtasks

- [x] Task 1 — Extend `tests/MyScreenRecorder.Platform.Linux.Tests/OutputFolderOpenerTests.cs` (AC: 1–4)
  - [x] Keep the existing verbatim argument, late exit and missing executable cases. Drive the new selection path with a controlled result and the existing fake opener. Assert the exact target and the number of selection and folder calls, including zero on the excluded path.
  - [x] Check the actual URI against the original Unix path. Include the literal escape sequences below, a null target, unavailable selection, an error reply and a failed fallback start.
  - [x] Expire the deadline during connection and again in a separate case after dispatch. Expect one folder launch in each case and zero or one selection request respectively. Deliver a late result and assert that neither the launch count nor the status changes. Cancel before expiry and expect no folder launch.
- [x] Task 2 — Implement the request in `src/MyScreenRecorder.Linux/OutputFolderOpener.cs` and declare the package in `src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` (AC: 1–4, 6)
  - [x] Keep `Open(string folder)` as the single detached folder launch. Isolate the typed D-Bus call beside it. Use one owned connection per selection, a shared deadline across both waits and separate knowledge of window cancellation. Observe faults and release owned resources on every exit.
  - [x] Verify the actual message and reply handling against a private session bus as described below. An injected success alone misses serialization and routing errors.
- [x] Task 3 — Wire `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` and cover the operation lifetime in `tests/MyScreenRecorder.Platform.Linux.Tests/OutputFolderOpenerTests.cs` (AC: 2–6)
  - [x] Use the existing `OpenButton_Click`, `OnClosing`, `OnClosed` and `Render` paths. Guard both click handling and button state, including the early return without a controller. Invalidate before the close await. Restore availability on veto. Keep the existing status routing.
  - [x] Exercise the same operation ownership logic the window uses. Pause each wait independently, inject the competing actions in the table below and resume both success and failure paths. Use a controllable completion source or a private bus fixture. Avoid timing-dependent sleeps.
- [x] Task 4 — Verify and document the Linux change (AC: 1–6)
  - [x] Run the local commands, isolation checks and extended L9 below. Record the observed desktop result separately from protocol evidence in `docs/implementation/5-3-open-selects-file.md`.
  - [x] Update `README.md` Linux requirements, `CLAUDE.md` Linux OPEN guidance and `docs/planning/linux-build-architecture.md` §§5.12 and 8. Keep the 3-1 history intact. Update this story and `docs/implementation/sprint-status.yaml` together.

## Dev Notes

### Read first (in this order)

1. Read the Epic 5 entry, FR8, L9 and Definition of Done in `docs/planning/epics-linux-build.md`, then architecture D3, D7, D10, §§3.3, 5.1, 5.11 and 5.12.
2. Compare `RecorderController.LastFile` with the Windows `OpenButton_Click`. Check the Linux handler, `OutputFolderOpener.Open` and its tests before changing any error behavior.
3. Read the [File Manager D-Bus interface](https://wiki.freedesktop.org/Specifications/file-manager-interface/) and the installed package's XML for `DBusConnection` and `MessageWriter`. Check the resolved version again if the base changes.

### Contract Guardrail

- Session bus destination and interface `org.freedesktop.FileManager1`, object path `/org/freedesktop/FileManager1`, member `ShowItems`. Signature `ass` means an array of strings followed by one string. Send one absolute `file:///` URI in the array and an empty startup ID. Expect a method return with no output values. Use the reply to decide whether to fall back. Do not set the no-reply flag.
- Keep the existing `ProcessStartInfo("xdg-open")`, `UseShellExecute = false` and one raw folder entry in `ArgumentList`. Keep this call outside the ffmpeg launcher. Never pass the recording to a player or the folder opener.
- On a fallback start exception use `ReportError(error.Message)` when the controller exists. Preserve the existing red status path when it is absent and recovery is not blocked. Keep `LinuxStartupGate.StatusOverride` precedence for idle sessions.

| Starting state | Event and owner | Observable result and next click |
|---|---|---|
| Idle OPEN | Click with no live target | Folder launch only. A later click takes a new snapshot. |
| Connecting | Second click, REC, or close | Ignore a duplicate. REC leaves the snapshot intact. Close cancels before sending a later request. |
| Awaiting reply | File disappears or another recording begins | Finish the original request by its outcome. Never switch to a newer file. |
| Connecting or awaiting reply | Two-second deadline expires or selection fails | If the click still owns the operation, try the folder once. Ignore late replies. |
| Either wait | Close, then veto while finalizing | Invalidate the old operation permanently. A new click owns its own cancellation and cleanup. |
| Completed or canceled | Late completion after another click | Only the current owner can clear pending state or report an error. |

### ⚠️ Trap 1 — An encoded-looking folder name can point elsewhere

In a .NET 10 planning probe, converting a raw Unix path directly with `new Uri(path, UriKind.Absolute)` lost the literal `%20` on round trip. Escape each component of the original absolute path once with `Uri.EscapeDataString`, preserve the slash separators and prepend `file://`. For example, `/tmp/a b/%20/Я.mkv` becomes `file:///tmp/a%20b/%2520/%D0%AF.mkv`. Check spaces, literal `%2e%2e`, `%2F`, `%41`, Unicode, quotes, backslash, `#` and `?`. Do not parse a filename as an already escaped URI.

### ⚠️ Trap 2 — A timeout cannot retract a delivered request

Use a private `DBusConnection` for the session address. Leave the shared `DBusConnection.Session` alone. Start the budget before connecting and use the remainder for the reply. Do not block the UI thread, including during setup or cleanup. Finish writing the message before awaiting the result. The writer is a ref struct. Build and finish the message in a synchronous scope. Canceling a task wait alone does not close an owned connection. Dispose the connection, observe outstanding failures and prevent late work from initiating another action.

### ⚠️ Trap 3 — The window can stay open after a close request

`RecorderController.PrepareCloseAsync` can veto closing while finalizing. Use the identity of the current OPEN operation, for example its cancellation source, in addition to window flags. After an await check ownership before dispatching or falling back. Serialize the final eligibility check and the folder launch with close on the UI thread. Put all potentially throwing work after acquiring the busy state inside `try/finally`. Only the owner releases its state. Keep cancellation distinct from timeout.

### File Structure Requirements

- Update `src/MyScreenRecorder.Linux/{MyScreenRecorder.Linux.csproj,OutputFolderOpener.cs,MainWindow.axaml.cs}` and `tests/MyScreenRecorder.Platform.Linux.Tests/OutputFolderOpenerTests.cs`. Keep Linux UI types in `MyScreenRecorder.Linux`. Reuse the named button in `MainWindow.axaml`.
- Update the five documentation and tracking files in Task 4. No new required project, CLI, persisted state or shared interface.
- Keep .NET 10, Avalonia 12.1.4, nullable analysis, explicit usings and xUnit v3 4.0.2 on Microsoft Testing Platform. Follow D7 for comments.

### Testing Requirements

#### Local checks

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
git diff --check
```

- Require a clean build with no new warnings and passing suites. Run Linux integration on X11 with PulseAudio or PipeWire, `tools/linux/ffmpeg` and `tools/linux/ffprobe`. Review new comments against D7. For each new negative test remove the relevant guard in an isolated copy, check that the intended assertion fails, then verify the restored version.
- Reuse `ProcessEnvironmentCollection` for environment changes. Skip unsupported platforms before creating resources. Use the existing executable writer, create private directories before redirecting paths and clean up before restoring variables. Keep real desktop checks out of the default test run.
- For the protocol check, run the real selection path on an isolated session bus with a test service owning the specified name before OPEN. Capture the route, signature, URI array and startup ID. Reply successfully, return an error, then withhold a reply in separate runs. Also stall connection establishment and exercise an unavailable service. Spend part of the two seconds connecting and verify the reply gets only the remaining time. Check release of the private connection and the app's folder launch count for each outcome. Use only the fixture service in automated protocol tests.

#### Extended L9 on X11

1. Use a disposable profile on an isolated X11 desktop with a file manager supporting `ShowItems`. Launch `dotnet run --project src/MyScreenRecorder.Linux`. Before recording, press OPEN and observe the configured recordings folder.
2. Record with AAC, STOP and press OPEN. Observe the exact saved MP4 highlighted. Repeat with WAV and verify the new MKV is highlighted among both files. Verify no playback starts.
3. Move only the test MKV out of its directory, press OPEN and observe the folder with no attempt to select the earlier MP4. Restart and confirm that an older file on disk does not become the target.
4. Record the desktop, file manager, paths and visible outcome. An accepted D-Bus message alone does not establish visible selection. Keep the protocol and lifecycle checks separate from this observation.

### Previous Story Intelligence

- Story 1-4 tests E11, C10, C10b, C14 and C14b cover last-file existence, starting and cancellation. Reuse those guarantees. Story 5-1 provides the Windows click-time reference.
- Story 3-1 distinguishes a launch failure from a later opener exit. Story 5-2 keeps recovery diagnostics visible and showed why tests should wait for fixture readiness and exercise the last check before an action.

### Out of scope

No recording history, directory scan, `.parts` selection, settings change, player launch, new shortcut or file-manager-specific command. Leave Core, Windows, the ffmpeg launcher, recovery, packaging and capture support unchanged.

### References

- [Source: `docs/planning/epics-linux-build.md` - FR8, NFR4, §§2–3, L9 and Epic 5 item 5-3]
- [Source: `docs/planning/linux-build-architecture.md` - D1, D3, D7, D10, §§3.3, 5.1, 5.11, 5.12 and 8]
- [Source: `docs/implementation/3-1-linux-main-window.md` - OQ4 and Trap 9]
- [Source: `docs/implementation/5-2-orphan-ffmpeg-sweep.md` - AC5 and Agile QA retest]
- [Source: `src/MyScreenRecorder.Core/Controller/RecorderController.cs` - LastFile, StartAsync, CancelAsync, StopRecordingAsync and PrepareCloseAsync]
- [Source: `src/MyScreenRecorder.Core/AppPaths.cs` - OutputFolder]
- [Source: `src/MyScreenRecorder/MainWindow.xaml.cs` and `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` - OpenButton_Click]
- [Source: `src/MyScreenRecorder.Linux/OutputFolderOpener.cs` and `tests/MyScreenRecorder.Platform.Linux.Tests/OutputFolderOpenerTests.cs` - folder launch contract]
- [Source: [File Manager D-Bus interface](https://wiki.freedesktop.org/Specifications/file-manager-interface/) - ShowItems and Activation]

## Dev Agent Record

Baseline `e4cd4e6abb724f7ce205b50cb007f170cee21174` on `timmy/linux-5-3-open-selects-file`.

### Agent Model Used

GPT-6 coordinated the work. GPT-6.1-terra (high) implemented the Linux changes and checked the protocol. GPT-6.1-sol (high) reviewed the changes.

### Debug Log References

Local run on 2026-12-29. The Linux suite used X11 and a temporary PipeWire microphone. The first test build stopped at missing `OpenOperation` and `FileUri` symbols (`worker/red.log`). With the deadline disabled, both wait cases reached the test timeout (`worker/followup-red.log`). The restored code passed.

```text
$ dotnet build MyScreenRecorder.sln -c Debug
Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:02.31

$ dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
Test run summary: Passed!
  total: 597
  failed: 0
  succeeded: 597
  skipped: 0
  duration: 31s 826ms

$ dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
Test run summary: Passed!
  total: 335
  failed: 0
  succeeded: 335
  skipped: 0
  duration: 1m 46s 393ms
```

### Completion Notes List

- **AC1–AC2, extended L9** — Ran `dotnet run --project src/MyScreenRecorder.Linux --no-build --no-restore` on a separate Xephyr X11 desktop with Nemo. In the temporary profile's `~/Videos/MyScreenRecorder`, Nemo highlighted `REC_2026-12-29_16-50-23.mp4` (H.264/AAC), then `REC_2026-12-29_16-50-31.mkv` (H.264/PCM) alongside the MP4. The selected URI copied from Nemo matched each saved path. No playback was observed. Before REC, after moving the MKV and after restart, OPEN launched the folder once per click. The bus log contained only the two saved-file requests (`final-l9.log`, `aac.png`, `wav.png`).
- **AC1–AC4, selection and fallback** — `OutputFolderOpenerTests` checks the snapshot, raw path escaping, null target, folder arguments, startup exceptions and late exit. A private bus probe compiled the same opener and checked the route, `ass` payload and reply. Success and cancellation produced no folder call. An error, absent service, stalled connection or missing reply produced one each. With dispatch at 1.10 s, fallback completed at 2.01 s. The late reply arrived after the sender disconnected and the count stayed at one (`protocol.log`).
- **Fixture isolation** — Discarded the first missing-service run because the temporary bus allowed activation of Nemo and desktop portals in the inherited desktop environment. The protocol rerun used a temporary profile, no display and a bus without service activation. Visible selection was checked separately.
- **AC5–AC6, window lifetime** — With a controlled service, another OPEN was ignored while REC and STOP produced a new file. The pending request kept the earlier path. The next click used the new one. The UI tried the folder once after 2.02 s, and promptly on an error. Closing suppressed a late fallback (`final-wire.log`). With concat deliberately held, closing was vetoed. A fresh OPEN reached the folder while saving and targeted the new file after saving. The old request did neither (`final-veto.log`). The operation tests also cover both waits, cancellation just before dispatch and late success or failure after a new click.

### Review Findings

- [x] [Patch] Keep synchronous folder errors visible without a controller. Refresh just the OPEN button when its state changes and preserve the recovery block in `ReportOpenError`.
- [x] [Patch] Invalidate the old click before waiting for close. Only its current owner may launch the folder, report an error or update the button after a wait.
- [x] [Patch] Exercise the production deadline during each wait and cancel between connection completion and dispatch. Removing either guard now fails the corresponding test. Pass the test cancellation token to bounded test waits.
- [x] [Patch] Replaced the outdated startup test count in `CLAUDE.md` with the preview and recovery checks covered by `LinuxStartupGateTests`.
- The final review checked seven groups of related paths, five runtime assumptions, five edge cases and four state transitions. No deferred or dismissed findings.

#### Agile QA · 2026-12-29

**PASS for 5-3.** Reviewed correctness, regressions, architecture, edge cases and test coverage against `e4cd4e6`. No findings detected in the OPEN change. The source and test hashes matched the development run.

| AC | QA evidence | Result |
|---|---|---|
| 1 | Extended L9 on a private X11 desktop with Nemo, in Debug and self-contained Release. Nemo highlighted the new MP4 and then the MKV alongside it. Each copied selection URI matched the recorded file. No playback was observed. | Pass |
| 2 | Before recording, after moving the MKV, after restart, during REC and after confirmed CANCEL, OPEN requested the folder without selecting an earlier file. With the Wayland flag simulated on X11, REC stayed disabled and OPEN still worked. | Pass |
| 3 | The isolated bus accepted the expected `ShowItems` payload. A failed or missing service, a stalled handshake and a withheld reply each triggered one folder call. With a one-second connection delay the call finished in 2.01 s. A late reply found the sender gone and caused no second fallback. | Pass |
| 4 | `OutputFolderOpenerTests` checked the single verbatim argument. In Release, missing `xdg-open` produced a red error on both routes. A launched helper that wrote to stderr and exited with code 13 left the saved status visible. | Pass |
| 5 | Repeated OPEN while waiting produced one selection request. REC and STOP completed without retargeting the pending request. The next click used the newer file. | Pass |
| 6 | Closing before timeout suppressed fallback. Holding concat forced a close veto. A new click reached the folder during saving and another targeted the new file afterwards. The invalidated click caused no extra folder launch. | Pass |

- [x] [Dismiss] **Address lookup at click time.** A standalone first call to `DBusAddress.Session` with no session address blocked on a deliberately stalled X11 handshake for 3.21 s. In the Release app the lookup happened during startup. The installed Tmds.DBus.Protocol 0.94.1 getter caches even an absent address. OPEN made no new X11 connection for that lookup. A folder launch and a change from AAC to WAV were both observed within 0.60 s of the click (`discovery-release.log`).
- **Linux suite.** The Debug build had no warnings. The targeted opener and solution non-integration runs passed. Extended L9 passed with a virtual microphone. No separate lint or coverage threshold is configured. The first two full Linux QA runs failed in [the REGION focus assertion](../../tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessRegionTests.cs#L71) before Escape. The same assertion failed on an unmodified export of `e4cd4e6` on the same monitors. A separate targeted run saw the pointer move away from its expected position during the drag. The final full Linux run passed without skips on unchanged code.

### Definition of Done

1. AC1–AC6 passed with the evidence above.
2. Debug solution build passed with no warnings. A local self-contained Linux single-file publish also succeeded with the cached packages. The bundled ffmpeg matched `tools/linux/ffmpeg` byte for byte (`publish.log`).
3. Both required test runs passed without skips.
4. Isolated changes to the null target guard, duplicate handling, owner checks, success and failure routing, encoding, timeout and pre-send cancellation failed at the intended checks. Restored runs passed.
5. D7 review found no new source comments.
6. Updated the Linux instructions in README and CLAUDE and the architecture in §§5.12 and 8.
7. Windows smoke does not apply. Core and WPF are unchanged.
8. Extended Linux L9 passed on X11 with Nemo.
9. The user authorized commit `9efd824`, the branch push and [PR #18](https://github.com/TimmyGray/MyScreenRecorder/pull/18), then approved merging after review. The merge commit is `9ac85a2`.

### File List

- `CLAUDE.md` (UPDATED — Linux OPEN behavior and test isolation)
- `README.md` (UPDATED — selection requirements and folder fallback)
- `docs/implementation/5-2-orphan-ffmpeg-sweep.md` (UPDATED — previous story closed after PR #17 during planning)
- `docs/implementation/5-3-open-selects-file.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — 5-2 done and 5-3 in review)
- `docs/planning/linux-build-architecture.md` (UPDATED — OPEN ownership, fallback and backlog)
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` (UPDATED — click snapshot, button state, errors and close)
- `src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` (UPDATED — direct protocol package reference)
- `src/MyScreenRecorder.Linux/OutputFolderOpener.cs` (UPDATED — private connection, selection deadline and click ownership)
- `tests/MyScreenRecorder.Platform.Linux.Tests/OutputFolderOpenerTests.cs` (UPDATED — selection, fallback and lifetime cases)

## Change Log

- 2026-12-29 — PR #18 passed review and merged into `main` as `9ac85a2`. The merged tree matches the reviewed commit. Marked 5-3 done.
- 2026-12-29 — Agile QA verified AC1–AC6 and extended L9, and reproduced the REGION focus failure on the base revision. The story remains in review.
- 2026-12-29 — Implemented Linux OPEN selection and automatic folder fallback. Completed review fixes, protocol checks and extended L9. Moved 5-3 to review.
- 2026-12-29 — Started implementation from the approved timeout and close behavior.
- 2026-12-29 — Resolved the timeout decision in AC3. Added checks for expiry before and after dispatch, late replies and cancellation. Marked 5-3 ready for development.
- 2026-12-29 — Expanded the one-line Epic 5 request into AC1–AC6. Kept the FR8 folder path, added selection and fallback cases, and extended L9 to check visible selection. The planning probes covered connection, message delivery and URI encoding. App acceptance belongs to development.
