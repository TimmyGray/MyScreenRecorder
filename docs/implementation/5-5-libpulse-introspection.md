# Story 5.5: Libpulse introspection

Status: done

## Story

As a Linux user with PulseAudio or the PulseAudio compatibility service of PipeWire,
I want to select my microphone and system audio without installing `pactl`,
so that I can record with the audio libraries already used by the recorder.

<!-- Track: Linux audio — Covers: Epic 5 item 5-5, FR2 — Preserves: FR1, FR3, FR6, FR8, NFR3, NFR4, D3, D5, D7, D10 — Needs: 2-4, 3-1 — Linux smoke: L1, L2, L3, L10 -->

## Decision Record

- 2026-12-30 — [PR #19](https://github.com/TimmyGray/MyScreenRecorder/pull/19) merged into `main` as `ed4721f`. The user approved `timmy/linux-5-5-libpulse-introspection` from that revision for the planning documents.
- 2026-12-30 — Replace device discovery in the recorder. Use the asynchronous introspection API of `libpulse.so.0` behind the synchronous Linux catalog. Keep `libpulse-simple.so.0` for capture. Allow `pactl` only in tests as an independent way to check the actual defaults and connected streams. No fallback to a command-line tool.
- 2026-12-30 — The user chose **500 ms per public catalog call**. Use one monotonic deadline for connection and all operations in that call. A completely stalled server can consume about two seconds of waiting across the four initial calls. This is a wait budget, adjustable in one place. A slow reply can be discarded. Other startup work and fresh checks when opening selected devices add time.
- 2026-12-30 — Keep the sticky audio warning and video-only recording from 3-1. Replace the obsolete installation hint with `ERROR: PulseAudio device discovery failed`. Use one short-lived context per call to preserve fresh reads without a connection manager, cache or subscription.

## Acceptance Criteria

1. **Select the same devices.** **Given** a mixture of ordinary and virtual devices, monitors and incomplete records, **when** the application queries inputs, outputs and defaults through libpulse, **then** the ordered IDs, labels and defaults match the mapping below. Skip only unreadable entries in a successful query. A valid empty list succeeds. On first run select matching defaults. On later starts restore matching saved IDs and preserve an explicit `NONE` choice. An unavailable saved ID selects `NONE`.

2. **Handle failure without blocking recording.** **Given** a missing library or symbol, rejected connection, failed operation, interrupted list or expired deadline, **when** discovery runs, **then** return an empty affected list or `null` default without throwing or exposing partial data. Set `LastError` to the exact warning above. Later calls may return data but the warning stays on that catalog and takes precedence over a capture error. With no available devices, both selectors offer `NONE` and an otherwise eligible X11 session can record and save video.

3. **Bound each native operation by its caller.** **Given** success, failure at any acquisition step, cancellation or a stalled server, **when** a public call completes, **then** it has used a single 500 ms wait budget, accepted only complete results before expiry and released every resource it acquired exactly once. No callback may use released data, leak an exception through C or affect the next call. The default output lookup must share the same deadline across server and sink queries.

4. **Preserve capture safeguards.** **Given** a known ID, an unknown ID or a device removed since a previous open, **when** `PulseSimpleCaptureFactory.Open` runs, **then** check the current union of input and output IDs for either value of `loopback`. Reject an absent ID with `InvalidOperationException` and `Unknown PulseAudio device id: <id>` before opening a stream. For the default source and sink monitor, the live capture checks from 2-4 must still pass.

5. **Run without the utility.** **Given** the reference X11 session and both audio libraries, **when** the recorder starts without `pactl` on its search path, **then** no discovery subprocess is needed. Verify the default idle captures, both meters, a playable recording across pause and resume, and restored selections after restart. A separate run with a failing `pactl` first on the recorder's path must show zero invocations. The Linux runtime instructions must work without installing `pulseaudio-utils` for the recorder.

## Tasks / Subtasks

- [x] Task 1 — Port the catalog tests under `tests/MyScreenRecorder.Platform.Linux.Tests/` (AC: 1, 2, 4)
  - [x] Move `PactlDeviceCatalogTests.cs` to `PulseDeviceCatalogTests.cs`. Feed native-shaped data through the new internal seam. Reuse the four committed files under `Fixtures/` as historical inputs through a test-only converter. Keep the existing exact device, order and default assertions. Replace command argument assertions with the edge cases under Contract Guardrail.
  - [x] Change the literal in `LinuxAudioStatusTests.cs` and assert the catalog's actual failure text separately. Keep the precedence and capture-only cases. Run `PulseSimpleCaptureFactoryTests.cs` for removal between opens, unknown IDs and both loopback values.
- [x] Task 2 — Own the native lifetime in `src/MyScreenRecorder.Platform.Linux/PulseIntrospection.cs` and test it in `tests/MyScreenRecorder.Platform.Linux.Tests/PulseIntrospectionTests.cs` (AC: 1–3)
  - [x] Replace the obsolete `PactlProcessTests.cs` with the native tests. Verify the ABI below. Use a controllable native boundary and clock to exercise the real callback, completion, timeout and cleanup code. Include a positive control for each failure family.
  - [x] Implement only the source list, sink list and server information calls needed by the catalog. Keep handles, callback data and the deadline local to the query. Follow the lifetime rules below.
- [x] Task 3 — Switch the Linux composition (AC: 1, 2, 4, 5)
  - [x] Move `src/MyScreenRecorder.Platform.Linux/PactlDeviceCatalog.cs` to `PulseDeviceCatalog.cs`. Implement `IAudioDeviceCatalog` over the new boundary. Remove the process runner, JSON parsing, `PactlResult` and installation hint from production.
  - [x] Update the parameterless constructor in `src/MyScreenRecorder.Platform.Linux/PulseSimpleCaptureFactory.cs`. In `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` change the field type and construction site. Keep one catalog instance shared by the factory, controller and error display.
- [x] Task 4 — Prove live capture and application independence in `tests/MyScreenRecorder.Platform.Linux.Tests/` (AC: 2, 4, 5)
  - [x] In `PulseSimpleCaptureIntegrationTests.cs` use the production catalog. Keep the independent default-ID comparison and the existing assertions on data, format, latency and shutdown. A failing native query on a qualified host must fail the test.
  - [x] In `LinuxAppProcessTests.cs` extend P2 using `LinuxChildProcessLauncherTests.WriteExecutable` for a failing `pactl` that records calls in the test's own temporary directory. Prepend it only to the recorder child's `PATH`. Preserve the parent's observer, startup, routing and close checks. Verify the marker is absent through exit and check the trap separately as a positive control.
- [x] Task 5 — Update current documentation and collect evidence (AC: 1–5)
  - [x] Update `README.md` Linux audio requirements, `CLAUDE.md` composition and test prerequisites, and `docs/planning/linux-build-architecture.md` §§3.2, 5.1–5.3, 7 and 8. Separate runtime libraries from optional test tooling. Preserve dated probes and earlier story records.
  - [x] Run Testing Requirements. Record results, skips and smoke evidence in `docs/implementation/5-5-libpulse-introspection.md` and update `docs/implementation/sprint-status.yaml` to match actual progress.

## Dev Notes

### Read first (in this order)

1. `docs/planning/epics-linux-build.md` §§1–3, §5 and item 5-5. Read `docs/planning/linux-build-architecture.md` §§3–5, especially §§5.2–5.3. This story supersedes the `pactl` transport and error text in §5.3.
2. `docs/implementation/2-4-pulseaudio-capture.md` AC1–AC5 and `docs/implementation/3-1-linux-main-window.md` Decision Record on device failure and REC.
3. At `ed4721f` trace `IAudioDeviceCatalog` → `PactlDeviceCatalog` → `RecorderController` construction and `InitialDeviceIndex` → `PulseSimpleCaptureFactory.Open`. Check `MainWindow.axaml.cs` and `LinuxAudioStatus.Text` for error display.
4. Read the upstream headers and callback contract linked below before declaring native fields. Target `net10.0`, Linux x64, explicit usings, nullable enabled, xUnit v3 4.0.2 with Microsoft Testing Platform.

### Contract Guardrail

| Method | Required result |
|---|---|
| `Inputs()` | In server order, require nonempty source `name`, `description` and `device.class` from the property list. Exclude class `monitor` and any source whose `monitor_of_sink` differs from `PA_INVALID_INDEX`, including sink index zero. Return source name as ID and description as label. Accept suspended and virtual sources under the same rules. |
| `Outputs()` | Require nonempty sink `name`, `description` and `monitor_source_name`. Return that monitor name as ID and the sink description as label in server order. Test a custom monitor name that cannot be inferred from the sink name. |
| `DefaultInputId()` | Return the nonblank default source name. A default monitor absent from the input list leads to `NONE` in the controller. Absence from the list alone is not a discovery error. |
| `DefaultOutputId()` | Resolve the default sink name to exactly one usable sink with an ordinal, case-sensitive match. Return its monitor name. A missing, ambiguous or case-mismatched match fails the call. |

A missing or blank requested default fails that lookup. A malformed individual device is omitted without setting an error. Query failures affect only the current result. Keep `LastError` sticky across later successful reads. Keep the existing validation on every `Open`, even when another device was just opened.

### ⚠️ Trap 1 — Native fields and JSON keys differ

Use the [source](https://www.freedesktop.org/software/pulseaudio/doxygen/structpa__source__info.html), [sink](https://www.freedesktop.org/software/pulseaudio/doxygen/structpa__sink__info.html) and [server](https://www.freedesktop.org/software/pulseaudio/doxygen/structpa__server__info.html) definitions. The sink's native `monitor_source` is an index. Read `monitor_source_name` for the ID. A microphone can have a null `monitor_of_sink_name`. Check its owning index against `uint.MaxValue`.

For Linux x64, C `offsetof` against Ubuntu `libpulse-dev` `1:16.1+dfsg1-2ubuntu10.1` gave these byte offsets. Verify the managed layout against this independent reference. Only read the fields needed.

| C type | Fields in bytes |
|---|---|
| `pa_source_info` | `name` 0, `description` 16, `monitor_of_sink` 308, `proplist` 344 |
| `pa_sink_info` | `name` 0, `description` 16, `monitor_source_name` 312 |
| `pa_server_info` | `default_sink_name` 48, `default_source_name` 56 |

Check C calling conventions and the selected declarations against the versioned headers. Copy UTF-8 strings and `pa_proplist_gets` values inside the callback. Test non-ASCII labels and null fields. Contain conversion errors in managed code. Keep the callback and its state alive through the last possible native use.

### ⚠️ Trap 2 — A list can fail after delivering valid devices

- Follow the [introspection callback contract](https://www.freedesktop.org/software/pulseaudio/doxygen/introspect.html). Buffer list items until positive `eol` and successful completion. Negative `eol`, an interrupted operation or completion without the required terminal callback discards the buffer. A server-info call uses a single information callback. Reject a null result.
- Drive one context to ready on the calling thread. Use [mainloop prepare, poll and dispatch](https://www.freedesktop.org/software/pulseaudio/doxygen/mainloop_8h.html) with the remaining budget in **microseconds** for `pa_mainloop_prepare`. Check failure, disconnection and time before starting another operation and before accepting results. Never wait indefinitely or abandon a running worker.
- In cleanup, [cancel](https://www.freedesktop.org/software/pulseaudio/doxygen/operation_8h.html) any outstanding operation before releasing its reference. Disconnect a connected context, unref it and free the mainloop. Release only acquired handles. A subsequent call starts fresh.
- Exercise a null operation, partial list then error, missing end, null server data, context loss, a callback conversion failure and repeated calls. Simulate connection plus queries exhausting one budget, including success just before expiry and expiry as the terminal callback arrives. Assert resource ownership and isolation after each outcome. Use a disposable local unresponsive socket for a bounded real-library check. Point only the test process at it and leave the desktop server alone.

### File Structure Requirements

- `src/MyScreenRecorder.Platform.Linux/` — replace `PactlDeviceCatalog.cs` with `PulseDeviceCatalog.cs`, add `PulseIntrospection.cs` and update `PulseSimpleCaptureFactory.cs`. Keep native details internal. Use `PulseSimpleNative.cs` as the existing interop example.
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` — type and construction only.
- `tests/MyScreenRecorder.Platform.Linux.Tests/` — replace the catalog and process tests with `PulseDeviceCatalogTests.cs` and `PulseIntrospectionTests.cs`. Update `LinuxAudioStatusTests.cs`, `PulseSimpleCaptureIntegrationTests.cs` and `LinuxAppProcessTests.cs`. Keep Integration cases in `IntegrationCollection`.
- `README.md`, `CLAUDE.md`, `docs/planning/linux-build-architecture.md`, this story and `docs/implementation/sprint-status.yaml` — Task 5. Planning also closes `docs/implementation/5-4-desktop-file-and-icon.md` after its merge.

### Testing Requirements

#### Local checks

Run from the repository root with .NET 10, the X11 and audio prerequisites, and the 4-1 ffmpeg tools. Keep the existing independent `pactl` 16+ JSON checks available to the test runner on the acceptance machine.

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
git diff --check
git diff -U0 | grep -E '^\+\s*(//|///)'
git grep -niE 'pactl|pulseaudio-utils' -- src
```

- Apply epic §3. Require a clean build with no new warnings, passing suites, no production dependency hits and actual execution of the routing and capture checks. Record any missing prerequisite separately. Run each new negative test against a disposable copy with its guard removed and verify the reason for failure. Review added comments including new files under D7 and check the changed documentation.
- Keep the 2-4 default-source and monitor assertions for float32 stereo at 48 kHz, first data within 100 ms, at least 300,000 bytes in one second, complete frames and a single stop notification. Check P2 against the actual source indexes. Keep the test observer's environment separate from the child's.

#### Required X11 acceptance

1. Use a disposable profile with existing temporary `HOME`, `Videos` and `XDG_CONFIG_HOME` directories. Preserve session and audio access. Start the built `src/MyScreenRecorder.Linux/bin/Debug/net10.0/linux-x64/MyScreenRecorder` with a child-only `PATH` containing the required helpers such as `setpriv` and no `pactl`. Verify the child search path and adjacent ffmpeg. Keep system packages and user settings intact.
2. Run L1 and L2. Check `READY`, the reference monitor choices, first-run audio defaults and both meters with speech and system sound. Select working devices and AAC. Run L3 with five seconds of recording, three seconds paused and another five seconds of recording. Clap near the end of each recording interval. Stop and play the saved MP4. Check both claps and system sound. Run `tools/linux/ffprobe -v error -show_entries stream=codec_type,duration -of json "$recording"` on that file. Require audio duration ≥ video duration − 0.8 s.
3. For L10 restart with the same profile and check the saved IDs. Include an explicit `NONE` selection and a missing saved ID in the selection checks. A device outside the saved selection must not silently take its place.
4. In a separate profile point only the child at a nonexistent PulseAudio socket with `PULSE_SERVER=unix:<absolute-path>`. Confirm the warning, both `NONE` selections and a playable video after REC → STOP. Capture the result and the deadline evidence separately. Clean up only the test-owned paths and processes.

### Previous Story Intelligence

- Story 2-4 found that a missing device name can silently select a default stream. Keep fresh membership checks. Device loss between `Open` and `Start` remains the accepted limitation from 3-1. Compare live defaults with the observer on that run. Use the committed fixtures for deterministic mapping checks.
- Story 5-4 QA-1 exposed a collision between package and installation paths. Keep the temporary test profile, helper directory and build outputs separate. Verify the actual recorder process in its own environment.

### Out of scope

No Core or Windows changes, Windows smoke, new dependencies or project files, changes to sample capture or mixing, hot-plug UI, retries, packaging changes, release, commit or push. Use the existing X11 recording gates. Keep test-only dependencies out of the product.

### References

- [Source: `docs/planning/epics-linux-build.md` - §§1–3, §5, Epic 5 item 5-5]
- [Source: `docs/planning/linux-build-architecture.md` - D3, D5, D7, D10 and §§5.2–5.3]
- [Source: `src/MyScreenRecorder.Core/Platform/IAudioDeviceCatalog.cs` - failure and omission contract]
- [Source: `src/MyScreenRecorder.Core/Controller/RecorderController.cs` - constructor, InitialDeviceIndex and SaveSettings]
- [Source: `src/MyScreenRecorder.Platform.Linux/PulseSimpleCaptureFactory.cs` - Open]
- [Source: `docs/implementation/2-4-pulseaudio-capture.md` - AC1–AC5 and Decision Record]
- [Source: `docs/implementation/3-1-linux-main-window.md` - Decision Record on device failure and REC]
- [Source: `docs/implementation/epic-2-retro-2026-12-04.md` - Hurt, fixture drift and integration isolation]
- [Source: `docs/implementation/5-4-desktop-file-and-icon.md` - QA-1 and retest]
- [Source: [PulseAudio 16.1 headers](https://github.com/pulseaudio/pulseaudio/tree/v16.1/src/pulse) - introspect.h, def.h, proplist.h, context.h, mainloop.h and operation.h]

## Dev Agent Record

Baseline `ed4721fde661a3e634fc4771854e666b79b65bff` on `timmy/linux-5-5-libpulse-introspection`.

### Agent Model Used

GPT-6 with GPT-6.1 Terra for implementation and verification, and GPT-6.1 Sol for review.

### Debug Log References

Local evidence directory under the MyScreenRecorder plans folder: `5-5-libpulse-verification-2026-12-30`.

- On the same private X11 and PipeWire setup, `ed4721f` opened both idle captures with `pactl` available and none when it was removed from the child search path. The first catalog test command stopped at build without a useful diagnostic. The first native test build reported missing `PaSourceInfo` before implementation (`native-red.log`). A sandbox restriction prevented the initial test runner socket from binding. The direct xUnit checks and subsequent standard test runs used the built projects.
- A separate read-only comparison against the desktop audio server checked ordered device IDs, descriptions and defaults before and after the native reads. The recorder library ran with an empty search path. All values matched the independent observer (`observer.log`).
- With an isolated, nonresponding Unix socket and the real `libpulse.so.0`, the four connections lasted 500, 500, 501 and 506 ms as measured by the server (`stall.log`). The catalog returned two empty lists, two null defaults and the expected sticky warning. The deadline bounds the wait. Thread scheduling and cleanup add wall time.
- The first full run on a nested X11 display failed existing preview and REGION checks that expect `:0` and skipped the reference badge checks. The segment timing check also missed its limit during concurrent negative controls. A separate run on `:0` missed the border test's unchanged-focus assertion. The final checks run serially with the original assertions.

```text
$ dotnet build MyScreenRecorder.sln -c Debug
Build succeeded.
    0 Warning(s)
    0 Error(s)

$ dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
Test run summary: Passed!
  total: 622
  failed: 0
  succeeded: 622
  skipped: 0
  duration: 32s 607ms

$ dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests
Test run summary: Passed!
  total: 360
  failed: 0
  succeeded: 360
  skipped: 0
  duration: 1m 55s 653ms
```

### Completion Notes List

- **AC1 and AC4** — `PulseDeviceCatalogTests` verifies the fixture IDs, labels, order, custom monitors, unusable records, empty lists and defaults. The unchanged controller and factory tests cover saved selections and removal between opens. `PulseSimpleCaptureIntegrationTests` passed for both default streams with the independent observer.
- **AC2 and AC3** — `PulseIntrospectionTests` exercises native layouts, callback data, incomplete results, deadline boundaries, failed acquisition and cleanup. The disposable live socket check used the installed library. The isolated window showed `ERROR: PulseAudio device discovery failed` and `NONE` for both selectors with an absent socket. REC → STOP produced a playable 2.532 s H.264 file without an audio stream. With a stalled server the window appeared after 2.588 s including application startup.
- **AC5 and L1/L2** — P2 passed with a failing child-only `pactl` and an independent parent observer. In a separate acceptance run on private Xephyr and PipeWire the app had no `pactl` on its search path. It showed `READY`, the three reference monitors and `ALL`. The two meters responded independently to synthesized speech on the virtual microphone and a separate playback signal.
- **L3** — Both segments used the adjacent ffmpeg. After a three-second pause between five-second recording intervals, ffprobe reported 11.066 s of H.264 and 10.7065 s of AAC. The difference was 0.3595 s. Decoded samples matched speech, system sound and a synthetic clap in each interval. The claps were at 4.329 s and 9.461 s. GStreamer played both the audio and video-only files to completion.
- **L10** — With the sink default changed, the original IDs were restored. A saved `NONE` and an unavailable ID gave two `NONE` selections with no active captures. This run used virtual devices. The desktop comparison covered discovery only.
- Evidence includes `final-build.log`, `final-unit.log`, `reference2.log`, `accept.log`, `audio.log` and the isolated acceptance captures. No change to Core, the Windows client or the sample capture pipeline.

### Review Findings

- [Review][Patch] The original native tests returned empty sink lists and the mapping tests used preconverted rows. Added a native sink callback with different ID, UTF-8 description and monitor name plus null native field cases.
- [Review][Patch] An exhausted fake event queue could throw the same exception as a rejected query. Bypassing error handling could also repeat a failed dispatch with the fake clock stopped. The fake now checks the queue and wait sequence. The disabled guards failed immediately at each wait stage and the restored tests passed.
- [Review][Dismiss] The real socket and X11 checks were still pending in the review snapshot. They are acceptance probes outside the shipped app. Their observations are recorded separately from the fake-clock tests.
- The owner review covered eight entry points and consumers, eight runtime assumptions, twelve input and failure families and five resource ownership cases. No product defect was identified. Discovery uses `PA_CONTEXT_NOAUTOSPAWN` to avoid starting a daemon from the synchronous lookup. The server must already be available for audio discovery.

#### Agile QA · 2026-12-30

**PASS. No findings detected.** Reviewed correctness, regressions, architecture, edge cases and test coverage on the working tree against `ed4721f`. The diff and Debug application hashes matched the development evidence before this QA entry.

| AC | Independent QA evidence | Result |
|---|---|---|
| 1 | `PulseDeviceCatalogTests` and `RecorderControllerInitTests` passed. Desktop device order, IDs, labels and defaults matched the independent observer with no `pactl` on the native probe's path. L10 restored the saved devices after a default change. An explicit `NONE` and a missing ID opened no streams. | Pass |
| 2 | Injected library and symbol lookup failures returned empty lists, null defaults and the expected warning. With a missing socket the window showed both selectors at `NONE`. The saved 2.532 s H.264 file played to completion without an audio stream. | Pass |
| 3 | `PulseIntrospectionTests` passed. The stalled socket measured 501, 500, 500 and 500 ms per connection. The window appeared in 2.586 s in the separate X11 run. After restoring the server, fresh queries on the same catalog succeeded and retained the warning. The probe counted 42 open file descriptors both before and after 50 further rounds. | Pass |
| 4 | `PulseSimpleCaptureFactoryTests` covered removal between opens. `PulseSimpleCaptureIntegrationTests` passed the format, first data, throughput, frame alignment and stop checks for both default streams. | Pass |
| 5 | P2 passed with the failing `pactl` first on the child path. On isolated X11 with no `pactl` on the recorder's path, L1 and L2 showed all reference sources and independent meter activity. L3 preserved speech, system sound and both claps through pause and resume. Video ran 11.066 s and AAC ran 10.7005 s, a difference of 0.3655 s within the 0.8 s limit. | Pass |

The Debug build produced no warnings. Targeted, solution non-Integration and full Linux runs passed without skips. QA checked the development guard-removal logs, including the deliberate P2 invocation and restored runs. No separate lint or coverage threshold is configured. Recordings used virtual PipeWire devices and synthetic signals. Physical devices were checked for discovery only. Local logs and recordings are in `5-5-agile-qa-2026-12-30` under the MyScreenRecorder plans folder.

### Definition of Done

1. AC1–AC5 passed with the evidence above.
2. Debug solution build passed without warnings.
3. Non-Integration solution and full Linux runs passed without skips. The full run used the reference X11 display and a private PipeWire server.
4. Disposable guard checks rejected changes to device filtering, default resolution, error retention, callback completion, wait budgets and release paths. P2 failed with `the recorder invoked pactl` on a deliberately inserted call. The restored checks passed.
5. D7 reviewed. The native wrapper documents scope, wait budget, failure and ownership.
6. README, CLAUDE and the current Linux architecture describe the native catalog and test observer.
7. Windows smoke does not apply to this Linux-only change.
8. Linux L1, L2, L3 and L10 passed as described above.
9. The user authorized commit `49f4502`, the branch push and [PR #20](https://github.com/TimmyGray/MyScreenRecorder/pull/20), then approved merging after review. The tree of merge commit `8e82b84` matches the reviewed head.

### File List

- `src/MyScreenRecorder.Platform.Linux/PulseDeviceCatalog.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/PulseIntrospection.cs` (CREATED)
- `src/MyScreenRecorder.Platform.Linux/PactlDeviceCatalog.cs` (REMOVED — command-based discovery)
- `src/MyScreenRecorder.Platform.Linux/PulseSimpleCaptureFactory.cs` (UPDATED — default catalog)
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` (UPDATED — shared catalog)
- `tests/MyScreenRecorder.Platform.Linux.Tests/PulseDeviceCatalogTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/PulseIntrospectionTests.cs` (CREATED)
- `tests/MyScreenRecorder.Platform.Linux.Tests/PactlDeviceCatalogTests.cs` (REMOVED — mapping assertions moved to native data)
- `tests/MyScreenRecorder.Platform.Linux.Tests/PactlProcessTests.cs` (REMOVED — obsolete process contract)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAudioStatusTests.cs` (UPDATED — warning)
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessTests.cs` (UPDATED — P2 trap)
- `tests/MyScreenRecorder.Platform.Linux.Tests/PulseSimpleCaptureIntegrationTests.cs` (UPDATED — production catalog)
- `README.md` (UPDATED — runtime requirements)
- `CLAUDE.md` (UPDATED — composition and test prerequisites)
- `docs/planning/linux-build-architecture.md` (UPDATED — catalog ownership, transport and dependencies)
- `docs/implementation/5-4-desktop-file-and-icon.md` (UPDATED — merge closure)
- `docs/implementation/5-5-libpulse-introspection.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — 5-4 and 5-5)

## Change Log

- 2026-12-30 — Closed 5-5 after [PR #20](https://github.com/TimmyGray/MyScreenRecorder/pull/20) merged into `main` as `8e82b84`. The Debug build, non-Integration suite and full Linux suite passed on `49f4502`.
- 2026-12-30 — Agile QA passed AC1–AC5 and L1, L2, L3 and L10. The story remains in review.
- 2026-12-30 — Implemented native discovery, verified device selection and failure paths, completed the review fixes and moved 5-5 to review.
- 2026-12-30 — Started development on the approved baseline. Confirmed the Linux x64 field offsets against the matching Ubuntu 16.1 headers.
- 2026-12-30 — Expanded the single backlog item into AC1–AC5. Recorded the user's wait budget, the runtime boundary, the revised warning and X11 acceptance. Closed 5-4 after PR #19.
