# Story 2.4: PulseAudio capture and device catalog

Status: done

## Story

As the maintainer of MyScreenRecorder,
I want Linux microphone and speaker-monitor capture plus the PulseAudio device catalog implemented behind the existing Core audio seams,
so that the unchanged recording pipeline can capture wall-clock audio from any selectable source into a real segment, and story 3-1 can wire the catalog and the capture factory into the Linux composition root.

<!-- Track: Linux — Covers: FR2, FR6 (NFR4 for the new code) — Decisions: D7 (native-wrapper docstring), D9, D10; architecture §3.2, §3.3, §4 (audio contracts), §5.2, §5.3 — Windows smoke: NOT required (no file under src/MyScreenRecorder/, src/MyScreenRecorder.Core/ or tests/MyScreenRecorder.Core.Tests/ changes) — Linux smoke: none of L1–L13 is reachable before 3-1; the epic AC3 is the automated Integration test -->

## Decision Record

Decisions D1–D11 of the architecture document are not reopened here. The entries below are the decisions this story adds; the reviewer may challenge any of them before development starts. Every new probe named here was run during planning on the dev machine (Mint 22.3, kernel 6.8.0-149, glibc 2.39, X11 `DISPLAY=:0`, .NET SDK 10.0.403/runtime 10.0.14 in `~/.dotnet`, util-linux 2.39.3, dash `/bin/sh`, `pactl 16.1` speaking to `PulseAudio (on PipeWire 1.0.5)`) in `/tmp/opencode/2-4-planning`: standalone probes plus a copy of the repository (the working tree state of the 2-3 branch, which is the post-2-3 baseline) with a reference implementation (Debug and Release builds 0 warnings / 0 errors; solution non-Integration 431; Linux project 142 including 13 Integration, all green, 0 skipped; the G01–G41 mutation driver run to completion). The repository was not modified by planning. The single planning open question (OQ1) was decided by the user on 2026-11-30 (the recommendation: the redundant catch is removed); the reference texts use it.

- 2026-11-30: 2-3 sits in `review` (its Windows smoke is pending), so `main` does not yet contain 2-3. 2-4 needs only 1-3 and 2-1 (both merged), but its branch starts from `origin/main` **after 2-3 merges**, per the epics working rule: branch with `--no-track` from `origin/main`, and if 2-3 is not merged yet, stop and ask. The 2-4 baseline is therefore the post-2-3 state: solution non-Integration 385, Linux project 94 (11 Integration), Core 302. The reference in this story was verified against that baseline plus the story's own additions.
- 2026-11-30: **No Core change, no Windows smoke.** The story implements the existing Core interfaces `IAudioCapture`, `IAudioCaptureFactory`, `IAudioDeviceCatalog` (`src/MyScreenRecorder.Core/Platform/`, seam docstrings from 1-3) without changing them; nothing under `src/MyScreenRecorder/`, `src/MyScreenRecorder.Core/`, `tests/MyScreenRecorder.Core.Tests/`, `src/MyScreenRecorder.Linux/` or `MyScreenRecorder.sln` changes, and `README.md`, `build.ps1` and `.github/` stay untouched (Linux packaging and runtime-dependency docs are 4-1's). The planning copy's Core tree was byte-identical to the repository's. If a Core change turns out to be needed: stop and ask — it would need the user's Windows smoke.
- 2026-11-30: **The live server was measured, not assumed.** `pactl 16.1` (`--format=json` supported) on `PulseAudio (on PipeWire 1.0.5)`, socket `/run/user/1000/pulse/native`. Default source `alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo` (live signal: peak 0.025–0.034, 99 reads per second); default sink `alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40` (a 4.0 s32le sink), its monitor `…-analog-surround-40.monitor`. The requested `float32le / 48000 / 2` stream arrives normally from both the analog-stereo source and the 4-channel monitor — the server converts (§5.2), so the tests never assert a device's native format. `pa_simple_new` took 10.7–12.0 ms; the first `pa_simple_read` returned data 17.4–21.1 ms after `pa_simple_new` (three source runs, one monitor run) — well inside AC3's 100 ms.
- 2026-11-30: **The `pipewire-pulse` silent-connect trap is real on this machine.** `pa_simple_new` with the device `definitely-not-a-real-msr-device` SUCCEEDED and delivered 99 reads (peak 0.0036) — a nonexistent name silently connects to the default device. AC2 therefore lives in `PulseSimpleCaptureFactory`, which checks the id against the catalog before opening; the native layer has no name check to offer (§5.2 trap text). A dead server is different: `pa_simple_new` fails with error 6 `Connection refused`, and `pactl` against a dead server prints `Connection failure: Connection refused` on stderr and exits 1, which the catalog's exit-code path already handles.
- 2026-11-30: **`libpulse-simple.so.0` P/Invoke ABI, probed against the installed library.** `pa_sample_spec` marshals to 12 bytes (int format at 0, uint rate at 4, byte channels at 8) and `pa_buffer_attr` to 20 bytes (five uint32 at 0/4/8/12/16); the versioned library name is mandatory (`libpulse-simple.so` does not exist; probe: `NativeLibrary.TryLoad("libpulse-simple.so.0")` succeeds, the bare name fails). `PA_STREAM_RECORD = 2`, `PA_SAMPLE_FLOAT32LE = 5`, and `fragsize = 3840` bytes (480 frames × 2 channels × 4 bytes = 10 ms; corrected 2026-12-04 by the review — the earlier 20 ms figure counted 960 frames; §5.2 states that without a fragment size the first read takes about 2 s — confirmed 2026-12-04 by a NULL-attr probe).
- 2026-11-30: **The capture-thread design (§5.2).** `PulseSimpleCapture` starts one background thread per capture; every `pa_simple_*` call for the stream — `New`, every `Read`, `Free` — happens on that thread (probe: the PulseAudio simple API has no cross-thread guarantees; the tests assert `NewThreadId == ReadThreadIds[i] == FreeThreadId != caller`). `Start` blocks until `pa_simple_new` returned and rethrows the open error with its original stack (`ExceptionDispatchInfo`); a failed open frees nothing and reads nothing. `Stop` flips `_running`, joins the thread, and is idempotent; a `Stop` from inside a `DataAvailable` or `Stopped` handler never joins its own thread. `Dispose` stops, clears the class's own events (the repo convention) and makes a later `Start` throw `ObjectDisposedException`. Handler exceptions are contained (a `DataAvailable` throw ends the capture through the `finally`; a `Stopped` throw is swallowed); a `DllNotFoundException` from a missing library propagates out of `Start` after one `Stopped`.
- 2026-11-30: **The catalog design (§5.3), with a testable process seam.** `PactlDeviceCatalog` takes `Func<string[], PactlResult>` (internal constructor; the public one uses `RunProcess`), so every parsing and failure case is testable without a live server; `RunProcess` starts `pactl` with `ArgumentList`, `UseShellExecute=false`, both streams drained, and `LC_ALL=C` (the dev machine runs `LC_NUMERIC=ru_RU.UTF-8`; the fake-pactl test asserts the child sees `C`). `Inputs` = sources whose `properties."device.class"` is not `monitor` **and** whose `monitor_source` is empty; `Outputs` = sinks with id = the sink's `monitor_source` field (never a computed `.monitor` suffix); `DefaultOutputId` = the default sink's monitor; a malformed entry is skipped per entry without failing the list. Any failure (missing `pactl`, exit ≠ 0, malformed JSON, a thrown exception) empties the affected result and sets `LastError = "ERROR: pactl not found (install pulseaudio-utils)"`; `LastError` is never cleared by a later success (the UI must not forget a failure; the sticky member is Linux-only — on Windows the failure surface is `AudioEngine.LastError`, `AudioEngine.cs:38`). The UI wiring of `LastError` is 3-1's.
- 2026-11-30: **Fixtures are committed dev-machine captures.** `tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures/` holds `pactl-sources.json` (15 128 bytes), `pactl-sinks.json` (8 576 bytes), `default-source.txt` (56 bytes), `default-sink.txt` (62 bytes) — regenerated 2026-12-04, see that entry; the 2026-11-30 planning capture was 13 960 / 7 444 bytes — captured with the exact commands in Task 2 (with `LC_ALL=C`). AC1 asserts the exact ids and names these files produce; a machine whose defaults differ regenerates the four files and updates AC1's expected lists together (Trap 8). Committed fixtures are the chosen alternative to a live-server snapshot in tests, because the parsing rules are pure functions of this JSON.
- 2026-11-30 (**decided by the user**, OQ1): **The redundant `RunProcess` catch was removed from the reference.** The G16 mutant (the catch rethrowing) SURVIVED the two process tests: every caller (`ReadList`, `ReadDefault`, `DefaultOutputId`) already catches and produces the same empty/null result plus `LastError`, so no input distinguishes the inner catch — it is an untestable guard. The repo rule says a guard no test reaches is dead and gets deleted (stop and ask when no input exists — that is this question). The reference therefore has no `try` around the `Process.Start` body. Rejected: keep the catch and record G16 as an equivalent survivor (dead weight contradicting the rule; the deletion is verified: `PactlProcessTests` 2/2 and `PactlDeviceCatalogTests` 25/25 stay green, including `Missing_pactl_returns_an_empty_list_and_the_exact_error`).
- 2026-11-30: **OQ1 follow-up — G41 replaced the array-based I1 with reflection.** The array-based `IntegrationCollectionTests` from 2-3 cannot catch a new Integration class left out of its list (G41 removed `PulseSimpleCaptureIntegrationTests` from the array and the test still passed). `IntegrationCollectionTests.cs` is UPDATED to enumerate every type in the test assembly carrying `[Trait("Category", "Integration")]` and assert each has `[Collection(typeof(IntegrationCollection))]`; a forgotten class now fails, a missing `[Collection]` fails, `DisableParallelization=false` fails. Verified: the file passes with the four Integration classes, and removing `[Collection]` from `PulseSimpleCaptureIntegrationTests` fails it with `Assert.All() Failure: 1 out of 4 items in the collection did not pass.` (re-verified 2026-11-30). The file is UPDATED, not created — 2-3's file gets the reflection enumeration.
- 2026-11-30: **The red step records actual compiler codes, not prescribed ones.** Story 2-3's plan predicted `CS0234` where the compiler actually said `CS0246`/`CS0103` (error-log 550). Task 2 therefore says: hold the product files back, build, and RECORD the codes the compiler prints; no exact codes are written into this story.
- 2026-11-30: Acceptance-criteria numbering: AC1–AC3 preserve the epic's three criteria and add exact fixtures, ids, texts and measurements. AC4 (capture semantics and the native ABI), AC5 (catalog failure modes), AC6 (the pactl process contract and the OQ1 removal) and AC7 (projects, files, build, counts, boundaries) are added. Every wording extension beyond the epic is recorded in the Change Log.
- 2026-11-30: **Test groups and counts.** New non-Integration tests: `PactlDeviceCatalogTests` 25 (P), `PactlProcessTests` 2 (PC), `PulseSimpleCaptureTests` 13 (C), `PulseSimpleCaptureFactoryTests` 6 (F); `IntegrationCollectionTests` stays 1 (I, UPDATED, reflection). New Integration tests: `PulseSimpleCaptureIntegrationTests` 2 (H, the AC3 theory). Resulting totals, verified in the planning copy: solution non-Integration 431 (385 + 46), Linux project 142 (94 + 46 + 2), Integration-only 13 (11 + 2), Core 302 unchanged, no skipped tests on the dev machine.
- 2026-12-04 (**decided by the user**): **The dev machine gained a fourth sink after planning; the fixtures were regenerated and AC1 extended.** When Task 2 ran, the live server reported the same two defaults and the same five planning sources and three planning sinks, plus `combined` ("Combined", monitor_source `combined.monitor`) and its source `combined.monitor`, created at runtime by module ids 536870916 (module-null-sink `sink_name=combined`) and 536870917/536870918 (two module-loopbacks); no PulseAudio/PipeWire config recreates them. The planning capture (`/tmp/opencode/2-4-planning/probes`) has 5 sources / 3 sinks (13 960 / 7 444 bytes); the new capture has 6 / 4 (15 128 / 8 576 bytes; `default-source.txt` 56 and `default-sink.txt` 62 bytes unchanged). Per Trap 8 the four fixture files were captured from the current server and AC1/P1's expected outputs extended with `combined.monitor` ("Combined"); the two defaults, all five planning sources and all three planning sinks are unchanged. The user chose regeneration over unloading the runtime modules. This is the only deviation from the planning-verified fixture contract.

## Acceptance Criteria

1. **Socket — no; devices: catalog over the committed dev-machine fixtures (epic AC1)**
   **Given** the four fixtures in `tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures/` (capture commands in Task 2), **when** a `PactlDeviceCatalog` with the faked runner is queried, **then** `Inputs()` equals exactly the two entries `alsa_input.usb-Generic_FULL_HD_1080P_Webcam_200901010001-02.analog-stereo` ("FULL HD 1080P Webcam Analog Stereo") and `alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo` ("UMC204HD 192k Analog Stereo"); `Outputs()` equals exactly `alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40.monitor` ("UMC204HD 192k Analog Surround 4.0"), `Recording.monitor` ("Recording"), `alsa_output.pci-0000_01_00.1.hdmi-stereo.monitor` ("HDA NVidia Digital Stereo (HDMI)") and `combined.monitor` ("Combined"); `DefaultInputId()` is the BEHRINGER analog-stereo source; `DefaultOutputId()` is the BEHRINGER monitor; `LastError` is null; the runner saw exactly `--format=json list sources`, `--format=json list sinks`, `get-default-source`, `get-default-sink`, `--format=json list sinks` in that order (P1).
2. **Unknown id throws; membership is checked on every open (epic AC2)**
   **Given** a factory over a catalog that does not contain the id, **when** `Open("missing", false)` runs, **then** it throws `InvalidOperationException` with the message `Unknown PulseAudio device id: missing` and the native seam saw zero `New` calls (F1). Clearing a previously present id and opening again throws the same error (F3). `loopback` is ignored: ids from `Inputs()` and from `Outputs()` open for both `loopback` values without starting anything (F2).
3. **Default source and default sink monitor deliver float 48 kHz stereo within 100 ms (epic AC3, Integration)**
   **Given** a live PulseAudio/PipeWire server, `pactl` 16-or-later with `--format=json`, `libpulse-simple.so.0`, a default source and a default sink with a monitor, **when** the theory runs with `loopback` false and true, **then** the catalog's default id equals `get-default-source`'s trimmed output (false) or the default sink's `monitor_source` (true); the factory opens it; the format is `IeeeFloat` 48 000 Hz, 32 bits, 2 channels, block align 8; the first `DataAvailable` arrives within 100 ms of `Start`; at least 300 000 bytes arrive in the 1 s capture; every chunk's byte count is a nonzero multiple of 8; `Stopped` fires exactly once after `Stop`; `LastError` stays null (H×2). It skips only with the exact texts `PulseAudio capture needs Linux` (Windows), `needs pactl 16 or later on PATH with --format=json` (no `pactl`; also when either list query fails), `needs libpulse-simple.so.0` (no library), `needs a running PulseAudio/PipeWire server` (`pactl info` fails), `needs a default source and a default sink monitor` (no defaults or a missing monitor). On the dev machine it must run, not skip.
4. **Capture semantics and the native ABI**
   **Given** `PulseSimpleCapture` over the fake native seam, **then** `Marshal.SizeOf<PaSampleSpec>() == 12` with fields at 0/4/8 and `Marshal.SizeOf<PaBufferAttr>() == 20` with fields at 0/4/8/12/16 (C2); `New` receives the device id, direction 2, spec (float32le, 48 000, 2) and buffer attr `uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue, 3840`, and every `Read` asks for 3840 bytes (C5); `New`, all `Read`s and `Free` run on one thread that is not the caller's (C5); `Stop` during a read suppresses that buffer (C2b); `Stop` is idempotent and a capture restarts with a fresh `New`/`Free` pair (C6); a second `Start` while running throws `InvalidOperationException` "PulseAudio capture is already started." (C9); an open failure throws `InvalidOperationException` "pa_simple_new failed for 'missing': pulse error -6", reads nothing, frees nothing, raises `Stopped` once, and a later successful `Start` works (C7); a read failure frees and raises `Stopped` exactly once after the successful reads (C8); `Dispose` stops, empties the `DataAvailable`/`Stopped` event fields, ignores a second `Dispose` and makes `Start` throw `ObjectDisposedException` (C10); a `Stop` from a `DataAvailable` handler does not deadlock (C11); a throwing `Stopped` handler is contained (C13); a `DllNotFoundException` propagates out of `Start` after one `Stopped` (C12); a throwing `DataAvailable` handler ends the capture through `finally` with one `Free` (C3); `Format` is `IeeeFloat` 48 000 / 32 / 2 with block align 8 (C1).
5. **Catalog failure modes**
   **Given** the faked runner, **then** a malformed list body, a nonzero list exit, or a thrown runner exception each yield an empty list and exactly `ERROR: pactl not found (install pulseaudio-utils)` in `LastError` (P5×4); seven default-id failure modes (nonzero exit, empty/whitespace output, a failed sinks query, a failing sinks list, an unknown sink name, a case-different sink name, a malformed sinks body) yield null and the same message (P6×7); an incomplete entry (missing/empty name, description, monitor or class) is skipped without setting `LastError` (P4×8); `ParseInputs` includes a source only when its class is not `monitor` AND its `monitor_source` is empty (P2×3); `ParseOutputs` takes the sink's `monitor_source` verbatim, not `name + ".monitor"` (P3); a later success does not clear an earlier failure (P7).
6. **The pactl process contract**
   **Given** a PATH without `pactl`, **when** a default-constructed catalog lists inputs, **then** the result is empty and `LastError` is the exact failure message — the start failure flows through the caller's catch, because `RunProcess` carries no catch of its own (PC1, OQ1); **given** a fake `pactl` script on PATH (written through the cp-child helper), **then** the catalog really spawns it and the child's log shows `LC_ALL=C` followed by `--format=json`, `list`, `sources` (PC2).
7. **Projects, files, build, counts and boundaries**
   **Given** exactly the files in File Structure Requirements, **then** no new project, no `MyScreenRecorder.sln` change, no WPF/Core/Linux-app source change appears; `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build MyScreenRecorder.sln -c Debug --no-incremental` and `-c Release --no-incremental` each report 0 warnings / 0 errors; solution non-Integration tests total **431** (385 + 46; groups P25, PC2, C13, F6; I 1 updated), failed 0 / skipped 0; `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` totals **142** (94 + 46 + 2; 0 skipped on the dev machine); `--filter-trait "Category=Integration"` totals **13**; Core alone stays **302**; `git diff --stat -- src/MyScreenRecorder src/MyScreenRecorder.Core tests/MyScreenRecorder.Core.Tests src/MyScreenRecorder.Linux .github build.ps1 README.md` prints nothing.

## Tasks / Subtasks

- [x] Task 1: Branch, prerequisites and baseline (AC: all)
  - [x] `git fetch origin`; confirm 2-3 is merged (`git log origin/main --oneline | grep "Merge pull request.*2-3"` or the story hand-off record); create `feat/linux-2-4-pulseaudio-capture` with `git switch -c feat/linux-2-4-pulseaudio-capture --no-track origin/main`; `git config branch.feat/linux-2-4-pulseaudio-capture.merge` prints nothing. If 2-3 is not merged: stop and ask.
  - [x] `git status --short` is clean apart from this story file and its tracker line (planning edits). Do not revert or absorb them.
  - [x] Prerequisites: `pactl --version` is 16 or later and `pactl --format=json list sources` works (a live server); `ldconfig -p | grep libpulse-simple.so.0` prints a line; `pactl get-default-source` and `pactl get-default-sink` print ids. Any mismatch: stop and ask (the Integration test's skip texts name each prerequisite).
  - [x] Baseline from the repository root: `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build MyScreenRecorder.sln -c Debug` → 0/0; `... dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` → 385; `... dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` → 94 (11 Integration), 0 skipped. Record outputs.
- [x] Task 2: Fixtures and tests first (AC: 1–6)
  - [x] CREATE `tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures/` with the four dev-machine captures, exactly:
    ```bash
    mkdir -p tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures
    cd tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures
    LC_ALL=C pactl --format=json list sources  > pactl-sources.json
    LC_ALL=C pactl --format=json list sinks    > pactl-sinks.json
    LC_ALL=C pactl get-default-source          > default-source.txt
    LC_ALL=C pactl get-default-sink            > default-sink.txt
    cd -
    ```
    The pointed-test values in AC1 are what these files must produce; if `pactl` reports different devices (another machine), update the fixture files and AC1's expected lists **together** (Trap 8) and note it in the Completion Notes.
  - [x] CREATE `PactlDeviceCatalogTests.cs` (P1–P7, 25 cases), `PactlProcessTests.cs` (PC1–PC2, 2), `PulseSimpleCaptureTests.cs` (C1–C13, 13), `PulseSimpleCaptureFactoryTests.cs` (F1–F3, 6), `FakePulseSimpleNative.cs` (the seam fake), `PulseSimpleCaptureIntegrationTests.cs` (H×2, `[Trait("Category", "Integration")]`, `[Collection(typeof(IntegrationCollection))]`). UPDATE `IntegrationCollectionTests.cs` to the reflection enumeration (Contract Guardrail text). Use the reference texts in the Contract Guardrail; every test class that creates temp dirs or fakes does so in the constructor after its first-statement Windows skip (where one exists); the fake `pactl` script is written through `LinuxChildProcessLauncherTests.WriteExecutable` (cp-child, `ETXTBSY` rule); PATH-mutating tests carry `[Collection(typeof(ProcessEnvironmentCollection))]` and use `EnvironmentScope`.
  - [x] Red step: hold back the four product files, run `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build tests/MyScreenRecorder.Platform.Linux.Tests/MyScreenRecorder.Platform.Linux.Tests.csproj -c Debug --no-incremental`; RECORD the actual compiler codes and messages (do not expect prescribed codes; 2-3's error-log 550). A red caused by an incorrect test expectation is not the intended red.
- [x] Task 3: Product code (AC: 1–6)
  - [x] CREATE `src/MyScreenRecorder.Platform.Linux/PulseSimpleNative.cs`, `PulseSimpleCapture.cs`, `PulseSimpleCaptureFactory.cs`, `PactlDeviceCatalog.cs` verbatim from the Contract Guardrail. No change to any Core file, the Linux app, the solution or any project file. No `InternalsVisibleTo` addition is needed: `PulseSimpleCapture`, `PulseSimpleNative` and `PaSampleSpec`/`PaBufferAttr` are internal and the test project already has access through the existing attribute; the factory and the catalog are public because the Linux app is another assembly.
- [x] Task 4: Green, then the counts (AC: 1–7)
  - [x] `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests --filter-not-trait "Category=Integration"` → 129/129 (83 + 46); then the whole project → 142/142, 0 skipped; `--filter-trait "Category=Integration"` → 13. Fix code, never an expectation, unless the expectation contradicts its named source (then stop and ask).
  - [x] `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` → 431/431.
- [x] Task 5: Guard checks and leftover checks (AC: 1–6)
  - [x] On a copy of the repository (copy without bin/obj; the dev machine's real server is available to the copy), apply every Testing Requirements Guard checks mutation (G01–G41) one at a time with `dotnet build --no-incremental` and the named class plus the whole affected project, each under `timeout 900` (a hang/crash with evidence counts; a build failure does not). Restore the source before the next mutant; record the killing test and the actual failure message. G16's row is retired (decided by the user, OQ1: the reference has no such catch — do not reintroduce it). G41 is the revised mutant: remove `[Collection(typeof(IntegrationCollection))]` from one Integration class and expect the reflection test's `Assert.All()` failure.
  - [x] After unmutated full runs: `pgrep -af '[M]yScreenRecorder.Platform.Linux.TestHost|[x]11grab|[p]actl'` prints nothing and `find /tmp -maxdepth 1 -name 'msr-pactl-tests-*' -print` is empty; delete only identities created by this run.
- [x] Task 6: Documents and later-story contracts (AC: 5–7)
  - [x] UPDATE `CLAUDE.md`: the Linux-test bullet gains the five classes (`PactlDeviceCatalogTests` 25, `PactlProcessTests` 2 — fake `pactl` scripts via PATH and `EnvironmentScope`; `PulseSimpleCaptureTests` 13, `PulseSimpleCaptureFactoryTests` 6) and the Integration additions (`PulseSimpleCaptureIntegrationTests` H×2, ~2 s, skips with the exact prerequisite texts; Integration-only now 13); the fixture files and their capture commands pointer; the `IntegrationCollectionTests` reflection enumeration; the Architecture paragraph notes `PulseSimpleCapture`/`PactlDeviceCatalog`/`PulseSimpleCaptureFactory` in Platform.Linux and the Linux audio path (`libpulse-simple.so.0`, 48 kHz float stereo, `pactl` catalog with `LastError`); keep every still-true launcher/socket sentence.
  - [x] Architecture: the reference was verified against §5.2/§5.3 during planning (they match); amend only what the implementation departs from, with a dated amendment note. Do not weaken D6/D8 or the launcher contract.
  - [x] UPDATE `docs/planning/epics-linux-build.md` 2-4 with the outcomes and the 3-1 hand-off: one `PactlDeviceCatalog` and one `PulseSimpleCaptureFactory` at startup; the catalog's `LastError` surfaces as the mic/speaker status text; device lists/defaults come from the catalog; the factory checks membership per `Open` (a stale id after a device disappears throws). Tracker 2-4 → `review` only after implementation verification; no Windows smoke is needed (no Core change), so `done` follows the orchestrator's review cycle.
  - [x] Do not touch `README.md`, `build.ps1`, `.github/`, `global.json`, `.gitignore`. Comments: only `PulseSimpleNative`'s docstring (D7 native wrapper); nothing else.
- [x] Task 7: Verification and handover (AC: all)
  - [x] `PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet dotnet build MyScreenRecorder.sln -c Debug --no-incremental` and `-c Release --no-incremental`: 0/0. `dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"` three times → 431/0/0; `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` three times → 142/0/0 with 0 skipped; `--filter-trait "Category=Integration"` → 13/0/0. Verify AC7's exact file/diff boundaries.
  - [x] Comment check: `git diff -U0 | grep -E '^\+\s*(#|//|--)'` shows only the `PulseSimpleNative` docstring.
  - [x] Walk epic §3 DoD item by item: AC evidence; builds; both test commands with counts; every guard check; comments; docs; Windows smoke not applicable (state why: no Core/WPF file changed, empty diff stat); Linux §5 smoke not applicable before 3-1 (the Integration test is the automated AC3); nothing committed or pushed. Run `doc-claims-check` and `pre-handover-review` (four lenses: members, premises, edges, state binding) and give every finding an outcome. Log every implementation error with the global `error_log.py add` rule (a mid-development change of direction that no check disputed and no rule prescribed is a decision, not an error-log entry). Nothing is staged, committed, pushed or opened as a PR without explicit user permission.

## Dev Notes

### Read first (in this order)

1. `CLAUDE.md`: build/test commands, project boundaries, Windows-skip/temp-dir rules, the resource/`finally` and event-clearing conventions.
2. `docs/planning/linux-build-architecture.md`: §2 (D7, D9, D10), §3.2/§3.3, §4 (the audio contracts), §5.2, §5.3.
3. `docs/planning/epics-linux-build.md`: §1 (FR2, FR6, NFR4), §2 working rules, §3 DoD, story 2-4 and its 3-1/4-1 consumers.
4. This story, including OQ1's answer copied into the Decision Record. If code or a tool differs, stop and ask.
5. Reference code in this order: Core `Platform/IAudioCapture.cs`, `IAudioCaptureFactory.cs`, `IAudioDeviceCatalog.cs`, `Audio/AudioDeviceInfo.cs`, `Audio/AudioSource.cs`, `Audio/AudioEngine.cs`; Windows `Platform/Windows/WasapiAudioCapture.cs`, `WasapiAudioCaptureFactory.cs`, `MmDeviceCatalog.cs`; Platform.Linux `LinuxChildProcessLauncher.cs`, `UnixSocketPipeFactory.cs`; the test project's `ProcessEnvironmentCollection.cs`, `SessionCheckTests.cs` (`EnvironmentScope`), `LinuxChildProcessLauncherTests.cs` (`WriteExecutable`).
6. Previous stories: 1-3 (the seams), 2-1 (project/test patterns), 2-2 (fake-writer and process-test lessons), 2-3 (the franchise le format, the four-lens review division, error-log discipline).

### Boundaries (documented: architecture §3.2/§3.3, D9; nothing crosses)

| Boundary | Status | Holds for this story |
|---|---|---|
| `src/MyScreenRecorder.Core` (`net10.0`, BCL + NAudio.Core) | documented | **Unchanged.** The audio interfaces, `AudioDeviceInfo`, `AudioSource`, `AudioEngine` are read-only contracts. If a Core member must change: stop and ask (it needs the Windows smoke). |
| `src/MyScreenRecorder` (WPF) | documented | **Unchanged.** `WasapiAudioCapture`, `WasapiAudioCaptureFactory`, `MmDeviceCatalog` are read-only references. |
| `src/MyScreenRecorder.Platform.Linux` | documented | **Gains three product types**: public `PulseSimpleCaptureFactory : IAudioCaptureFactory`, public `PactlDeviceCatalog : IAudioDeviceCatalog`, internal `PulseSimpleCapture : IAudioCapture` with internal `PulseSimpleNative : IPulseSimpleNative` and the marshalling structs. BCL + Core + NAudio.Core only; `[SupportedOSPlatform("linux")]` on the types. |
| `src/MyScreenRecorder.Linux` | documented composition root | **Unchanged.** Constructing the catalog/factory and wiring them into `PlatformServices`, the device lists and the meters is 3-1. |
| `tests/MyScreenRecorder.Platform.Linux.Tests` | documented | Five new test classes, `FakePulseSimpleNative`, the four fixtures, and the reflection update of `IntegrationCollectionTests.cs`. Reuses `ProcessEnvironmentCollection`, `EnvironmentScope`, `WriteExecutable`, the assembly `SupportedOSPlatform` and the `RepositoryRoot` metadata. |

Dependency direction after the story is unchanged: `Platform.Linux → Core`; tests → Platform.Linux/Core. No new project, no new package.

### Technical Requirements

- `net10.0`, `Nullable enable`, `ImplicitUsings disable`; no package/version changes. xunit.v3 4.0.2 on Microsoft Testing Platform; run `dotnet test` from the repo root. Pass `TestContext.Current.CancellationToken` to every test call that accepts one (xUnit1051).
- The integration test needs the real server, `pactl` 16+, `libpulse-simple.so.0`; it skips with the exact texts of AC3, each named by the prerequisite it misses. The theory's two cases take about 2 s total; the class carries `[Collection(typeof(IntegrationCollection))]` so it never competes with the ffmpeg/window Integration tests for the audio/encode budget.
- The fake native seam (`FakePulseSimpleNative`) is internal in the test project; `PulseSimpleCapture`, `PulseSimpleNative`, `PaSampleSpec` and `PaBufferAttr` are internal in Platform.Linux and reachable through the existing `InternalsVisibleTo`.
- `pactl` is spawned with `ArgumentList`, `UseShellExecute=false`, both streams drained and `LC_ALL=C`; the catalog's public surface is thread-safe enough for the UI thread (it spawns a short-lived process per call — the same shape as 2-1's `MmDeviceCatalog`; 3-1 decides caching).
- The tests write POSIX fakes through `LinuxChildProcessLauncherTests.WriteExecutable` (cp-child; `ETXTBSY` rule, 2-2) and redirect `PATH`/env variables through `EnvironmentScope` inside `ProcessEnvironmentCollection` classes only.

### ⚠️ Trap 1 — An unknown device name is not an error
`pipewire-pulse` silently connects a nonexistent device name to the default device (probe: `definitely-not-a-real-msr-device` produced 99 reads). AC2 therefore holds only because `PulseSimpleCaptureFactory.Open` checks the id against the catalog; do not add a native-name check or expect `pa_simple_new` to fail for a bad name, and never test AC2 through the native layer.

### ⚠️ Trap 2 — The stream belongs to its capture thread
Every `pa_simple_*` call for one stream — `New`, each `Read`, `Free` — runs on the capture thread; the fake seam records thread ids and the test asserts they are all the same and not the caller's. Crossing threads "works" on this server but is not the contract (§5.2) and the mutant that frees on a pool thread (G25) is killed by the test.

### ⚠️ Trap 3 — `fragsize = 3840` is required
Without a fragment size the first read takes about 2 s (§5.2); with it, 20 ms buffers arrive from the first read (17–21 ms measured). The buffer attr's other four fields are `uint.MaxValue` (the server default); the test asserts the exact struct.

### ⚠️ Trap 4 — `Stop` from a handler must not join its own thread
`Stop` joins the capture thread unless it is running on it (`thread == Thread.CurrentThread`). The two callback-stop tests (`Stop_requested_during_a_read`, `Stop_from_a_data_callback`) deadlock or lose a buffer when the check is dropped (G26/G27). Known residual (pre-handover review 2026-12-04): a `Stop` issued only from a `DataAvailable` handler returns early on its own thread and leaves `_thread` set, so a later `Start` throws `PulseAudio capture is already started.` although the thread is dead (probed). Unreachable from the Core chain — `AudioSource` never stops from its handler; 3-1 must not either (hand-off). Amend this guardrail only with a user decision and a killing test.

### ⚠️ Trap 5 — The device's native format is not yours
The default sink is a 4-channel `s32le` surround sink; the monitor still arrives as the requested `float32le/48000/2` because PulseAudio converts. Never assert a device's native format, and never "fix" the requested spec to match one.

### ⚠️ Trap 6 — `LC_ALL=C` and the fake-pactl script
The dev machine runs `LC_NUMERIC=ru_RU.UTF-8`; the catalog's child gets `LC_ALL=C` and the fake-pactl test asserts the child saw it (G15). The fake `pactl` script is a POSIX shell script written by the cp-child helper — writing it from the test process races parallel children with `ETXTBSY` (2-2's measured 43/300 vs 0/300).

### ⚠️ Trap 7 — PATH-mutating tests need the environment collection
`Missing_pactl_returns_an_empty_list_and_the_exact_error` and `Real_process_uses_json_list_sources_and_C_locale` change the process `PATH`; they live in `[Collection(typeof(ProcessEnvironmentCollection))]` and restore through `EnvironmentScope`. Clearing PATH outside that window breaks parallel process tests.

### ⚠️ Trap 8 — The fixtures are machine captures, not decorations
AC1 asserts the exact ids and descriptions the four fixture files produce. A machine with different devices regenerates the files with Task 2's commands and updates AC1's lists in the same change; keeping one side only turns a machine difference into a red test that blames the code.

### ⚠️ Trap 9 — Dead server versus missing tool are different paths
A dead server: `pa_simple_new` error 6 `Connection refused` → `Start` throws the exact `InvalidOperationException`; `pactl` exits 1 with `Connection failure: Connection refused` on stderr → the catalog's exit path. A missing `pactl`: the start itself fails, and the caller's catch turns it into the empty list + `LastError` (the reference has no inner catch — OQ1).

### ⚠️ Trap 10 — Do not go back to a hand-kept class list
`IntegrationCollectionTests` enumerates types by `[Trait("Category", "Integration")]`; G41 proved a hand-kept array cannot catch a forgotten new class. Keep the reflection enumeration and the `Assert.NotEmpty` guard.

### Reference map: Windows audio types step by step

| Reference step (`src/MyScreenRecorder/Platform/Windows/`) | 2-4 | Kept/changed and reason |
|---|---|---|
| `WasapiAudioCapture` opens the device on `Start`, raises `DataAvailable` from a capture thread, `Stop`/`Dispose` release the handle | `PulseSimpleCapture`: open on the capture thread, blocking reads, `Stop` joins, `Dispose` clears events | kept semantics per `IAudioCapture`'s docstring; the thread affinity is PulseAudio-specific (§5.2) |
| `WasapiAudioCaptureFactory.Open(deviceId, loopback)` opens WASAPI in capture or loopback mode | `PulseSimpleCaptureFactory.Open(deviceId, loopback)`: ignores `loopback`, validates the id against the catalog, constructs the capture | changed: on Linux the "speaker" id is already a monitor source (§5.2); the validation is new (Trap 1) |
| `MmDeviceCatalog`: device lists and defaults (on Windows the failure surface is `AudioEngine.LastError`, `AudioEngine.cs:38`) | `PactlDeviceCatalog`: the same lists and defaults over `pactl --format=json`, plus a sticky `LastError` (Linux-only member) | kept shape; the failure message text is the UI contract (§5.3) |

### Contract Guardrail

Public shape and message texts are the contract. If a member seems missing or reality differs, stop and ask. All texts below were compiled and run during planning (Debug and Release 0/0; 431/142/13; G01–G41 driver complete).

`src/MyScreenRecorder.Platform.Linux/PulseSimpleNative.cs` (CREATED):

```csharp
using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MyScreenRecorder.Platform.Linux;

[StructLayout(LayoutKind.Sequential)]
internal struct PaSampleSpec
{
    public PaSampleSpec(int format, uint rate, byte channels)
    {
        Format = format;
        Rate = rate;
        Channels = channels;
    }

    public int Format;
    public uint Rate;
    public byte Channels;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PaBufferAttr
{
    public PaBufferAttr(uint maxLength, uint tLength, uint preBuf, uint minReq, uint fragSize)
    {
        MaxLength = maxLength;
        TLength = tLength;
        PreBuf = preBuf;
        MinReq = minReq;
        FragSize = fragSize;
    }

    public uint MaxLength;
    public uint TLength;
    public uint PreBuf;
    public uint MinReq;
    public uint FragSize;
}

internal interface IPulseSimpleNative
{
    IntPtr New(string deviceId, int direction, ref PaSampleSpec sampleSpec, ref PaBufferAttr bufferAttr, out int error);

    int Read(IntPtr stream, byte[] data, UIntPtr bytes, out int error);

    void Free(IntPtr stream);

    string ErrorString(int error);
}

/// <summary>
/// Native libpulse-simple calls for one record stream. The requested sample specification and fragment size are
/// supplied by the caller; opening returns a null handle and reading returns a negative result on a PulseAudio
/// failure. Callers keep every method for one stream on its capture thread and free that handle on the same thread.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class PulseSimpleNative : IPulseSimpleNative
{
    internal const int StreamRecord = 2;
    internal const int SampleFloat32Le = 5;

    public IntPtr New(string deviceId, int direction, ref PaSampleSpec sampleSpec, ref PaBufferAttr bufferAttr, out int error)
    {
        return pa_simple_new(null, "MyScreenRecorder", direction, deviceId, "MyScreenRecorder capture", ref sampleSpec, IntPtr.Zero, ref bufferAttr, out error);
    }

    public int Read(IntPtr stream, byte[] data, UIntPtr bytes, out int error) => pa_simple_read(stream, data, bytes, out error);

    public void Free(IntPtr stream) => pa_simple_free(stream);

    public string ErrorString(int error) => Marshal.PtrToStringUTF8(pa_strerror(error)) ?? "Unknown PulseAudio error";

    [DllImport("libpulse-simple.so.0", EntryPoint = "pa_simple_new", CharSet = CharSet.Ansi)]
    private static extern IntPtr pa_simple_new(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? server,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        int direction,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? device,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string streamName,
        ref PaSampleSpec sampleSpec,
        IntPtr channelMap,
        ref PaBufferAttr bufferAttr,
        out int error);

    [DllImport("libpulse-simple.so.0", EntryPoint = "pa_simple_read")]
    private static extern int pa_simple_read(IntPtr stream, [Out] byte[] data, UIntPtr bytes, out int error);

    [DllImport("libpulse-simple.so.0", EntryPoint = "pa_simple_free")]
    private static extern void pa_simple_free(IntPtr stream);

    [DllImport("libpulse.so.0", EntryPoint = "pa_strerror")]
    private static extern IntPtr pa_strerror(int error);
}
```

`src/MyScreenRecorder.Platform.Linux/PulseSimpleCapture.cs` (CREATED):

```csharp
using System;
using System.Runtime.ExceptionServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
internal sealed class PulseSimpleCapture : IAudioCapture
{
    internal const int FragmentBytes = 3840;
    private readonly string _deviceId;
    private readonly IPulseSimpleNative _native;
    private readonly object _gate = new();
    private volatile bool _running;
    private Thread? _thread;
    private bool _disposed;

    internal PulseSimpleCapture(string deviceId, IPulseSimpleNative native)
    {
        _deviceId = deviceId;
        _native = native;
        Format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
    }

    public WaveFormat Format { get; }

    public event Action<byte[], int>? DataAvailable;

    public event Action? Stopped;

    public void Start()
    {
        Thread thread;
        var started = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(PulseSimpleCapture));
            }
            if (_thread is not null)
            {
                throw new InvalidOperationException("PulseAudio capture is already started.");
            }

            _running = true;
            thread = new Thread(() => Capture(started)) { IsBackground = true, Name = "PulseSimpleCapture" };
            _thread = thread;
            thread.Start();
        }

        var error = started.Task.GetAwaiter().GetResult();
        if (error is not null)
        {
            thread.Join();
            lock (_gate)
            {
                if (ReferenceEquals(_thread, thread))
                {
                    _thread = null;
                }
            }
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }

    public void Stop()
    {
        Thread? thread;
        lock (_gate)
        {
            _running = false;
            thread = _thread;
        }

        if (thread is null || thread == Thread.CurrentThread)
        {
            return;
        }

        thread.Join();
        lock (_gate)
        {
            if (ReferenceEquals(_thread, thread))
            {
                _thread = null;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
        }

        Stop();
        DataAvailable = null;
        Stopped = null;
    }

    private void Capture(TaskCompletionSource<Exception?> started)
    {
        var stream = IntPtr.Zero;
        try
        {
            var sampleSpec = new PaSampleSpec(PulseSimpleNative.SampleFloat32Le, 48000, 2);
            var bufferAttr = new PaBufferAttr(uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue, FragmentBytes);
            stream = _native.New(_deviceId, PulseSimpleNative.StreamRecord, ref sampleSpec, ref bufferAttr, out var error);
            if (stream == IntPtr.Zero)
            {
                started.TrySetResult(new InvalidOperationException("pa_simple_new failed for '" + _deviceId + "': " + _native.ErrorString(error)));
                return;
            }

            started.TrySetResult(null);
            var buffer = new byte[FragmentBytes];
            while (_running)
            {
                if (_native.Read(stream, buffer, (UIntPtr)buffer.Length, out _) < 0 || !_running)
                {
                    break;
                }
                DataAvailable?.Invoke(buffer, buffer.Length);
            }
        }
        catch (Exception error)
        {
            started.TrySetResult(error);
        }
        finally
        {
            if (stream != IntPtr.Zero)
            {
                _native.Free(stream);
            }
            _running = false;
            try
            {
                Stopped?.Invoke();
            }
            catch (Exception)
            {
            }
        }
    }
}
```

`src/MyScreenRecorder.Platform.Linux/PulseSimpleCaptureFactory.cs` (CREATED):

```csharp
using System;
using System.Linq;
using System.Runtime.Versioning;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
public sealed class PulseSimpleCaptureFactory : IAudioCaptureFactory
{
    private readonly IAudioDeviceCatalog _catalog;
    private readonly IPulseSimpleNative _native;

    public PulseSimpleCaptureFactory()
        : this(new PactlDeviceCatalog())
    {
    }

    public PulseSimpleCaptureFactory(IAudioDeviceCatalog catalog)
        : this(catalog, new PulseSimpleNative())
    {
    }

    internal PulseSimpleCaptureFactory(IAudioDeviceCatalog catalog, IPulseSimpleNative native)
    {
        _catalog = catalog;
        _native = native;
    }

    public IAudioCapture Open(string deviceId, bool loopback)
    {
        _ = loopback;
        if (!_catalog.Inputs().Concat(_catalog.Outputs()).Any(device => device.Id == deviceId))
        {
            throw new InvalidOperationException("Unknown PulseAudio device id: " + deviceId);
        }

        return new PulseSimpleCapture(deviceId, _native);
    }
}
```

`src/MyScreenRecorder.Platform.Linux/PactlDeviceCatalog.cs` (CREATED; no `try` around `Process.Start` — OQ1):

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading.Tasks;
using MyScreenRecorder.Audio;

namespace MyScreenRecorder.Platform.Linux;

internal readonly record struct PactlResult(int ExitCode, string Output);

[SupportedOSPlatform("linux")]
public sealed class PactlDeviceCatalog : IAudioDeviceCatalog
{
    public const string FailureMessage = "ERROR: pactl not found (install pulseaudio-utils)";
    private readonly Func<string[], PactlResult> _run;

    public PactlDeviceCatalog()
        : this(RunProcess)
    {
    }

    internal PactlDeviceCatalog(Func<string[], PactlResult> run)
    {
        _run = run;
    }

    public string? LastError { get; private set; }

    public IReadOnlyList<AudioDeviceInfo> Inputs()
    {
        return ReadList(new[] { "--format=json", "list", "sources" }, ParseInputs);
    }

    public IReadOnlyList<AudioDeviceInfo> Outputs()
    {
        return ReadList(new[] { "--format=json", "list", "sinks" }, ParseOutputs);
    }

    public string? DefaultInputId()
    {
        return ReadDefault(new[] { "get-default-source" });
    }

    public string? DefaultOutputId()
    {
        var sink = ReadDefault(new[] { "get-default-sink" });
        if (sink is null)
        {
            return null;
        }

        try
        {
            var result = _run(new[] { "--format=json", "list", "sinks" });
            if (result.ExitCode != 0)
            {
                return Fail<string?>(null);
            }
            var id = FindMonitor(result.Output, sink);
            return id is null ? Fail<string?>(null) : id;
        }
        catch (Exception)
        {
            return Fail<string?>(null);
        }
    }

    internal static IReadOnlyList<AudioDeviceInfo> ParseInputs(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<AudioDeviceInfo>();
        foreach (var source in document.RootElement.EnumerateArray())
        {
            try
            {
                var name = RequiredString(source, "name");
                var description = RequiredString(source, "description");
                var monitorSource = RequiredString(source, "monitor_source", allowEmpty: true);
                var deviceClass = RequiredString(source.GetProperty("properties"), "device.class");
                if (deviceClass != "monitor" && monitorSource! == string.Empty)
                {
                    result.Add(new AudioDeviceInfo(name!, description!));
                }
            }
            catch (Exception)
            {
            }
        }
        return result;
    }

    internal static IReadOnlyList<AudioDeviceInfo> ParseOutputs(string json)
    {
        return ParseSinks(json).Select(sink => new AudioDeviceInfo(sink.MonitorSource, sink.Description)).ToArray();
    }

    private static string? FindMonitor(string json, string sinkName)
    {
        return ParseSinks(json).Where(sink => sink.Name == sinkName).Select(sink => (string?)sink.MonitorSource).SingleOrDefault();
    }

    private static List<(string Name, string Description, string MonitorSource)> ParseSinks(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<(string, string, string)>();
        foreach (var sink in document.RootElement.EnumerateArray())
        {
            try
            {
                var name = RequiredString(sink, "name");
                var description = RequiredString(sink, "description");
                var monitorSource = RequiredString(sink, "monitor_source");
                result.Add((name!, description!, monitorSource!));
            }
            catch (Exception)
            {
            }
        }
        return result;
    }

    private static string RequiredString(JsonElement element, string name, bool allowEmpty = false)
    {
        var value = element.GetProperty(name).GetString();
        if (value is null || !allowEmpty && value.Length == 0)
        {
            throw new JsonException("missing or empty " + name);
        }
        return value;
    }

    private IReadOnlyList<AudioDeviceInfo> ReadList(string[] arguments, Func<string, IReadOnlyList<AudioDeviceInfo>> parse)
    {
        try
        {
            var result = _run(arguments);
            return result.ExitCode == 0 ? parse(result.Output) : Fail<IReadOnlyList<AudioDeviceInfo>>(Array.Empty<AudioDeviceInfo>());
        }
        catch (Exception)
        {
            return Fail<IReadOnlyList<AudioDeviceInfo>>(Array.Empty<AudioDeviceInfo>());
        }
    }

    private string? ReadDefault(string[] arguments)
    {
        try
        {
            var result = _run(arguments);
            var id = result.ExitCode == 0 ? result.Output.Trim() : string.Empty;
            return id.Length == 0 ? Fail<string?>(null) : id;
        }
        catch (Exception)
        {
            return Fail<string?>(null);
        }
    }

    private T Fail<T>(T result)
    {
        LastError = FailureMessage;
        return result;
    }

    private static PactlResult RunProcess(string[] arguments)
    {
        var start = new ProcessStartInfo("pactl")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["LC_ALL"] = "C";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Task.WhenAll(output, error).GetAwaiter().GetResult();
        return new PactlResult(process.ExitCode, output.Result);
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/FakePulseSimpleNative.cs` (CREATED):

```csharp
using System;
using System.Collections.Generic;
using System.Threading;

namespace MyScreenRecorder.Platform.Linux.Tests;

internal sealed class FakePulseSimpleNative : IPulseSimpleNative
{
    public string? DeviceId { get; private set; }
    public int Direction { get; private set; }
    public PaSampleSpec SampleSpec { get; private set; }
    public PaBufferAttr BufferAttr { get; private set; }
    public int NewThreadId { get; private set; }
    public int FreeThreadId { get; private set; }
    public int NewCalls { get; private set; }
    public int ReadCalls { get; private set; }
    public int FreeCalls { get; private set; }
    public int NewError { get; set; } = -6;
    public int ReadError { get; set; } = -7;
    public int SuccessfulReadsBeforeFailure { get; set; } = -1;
    public bool ReturnNullStream { get; set; }
    public Exception? NewException { get; set; }
    public Action? ReadCallback { get; set; }
    public UIntPtr LastReadSize { get; private set; }
    public List<int> ReadThreadIds { get; } = new();

    public IntPtr New(string deviceId, int direction, ref PaSampleSpec sampleSpec, ref PaBufferAttr bufferAttr, out int error)
    {
        NewCalls++;
        NewThreadId = Environment.CurrentManagedThreadId;
        DeviceId = deviceId;
        Direction = direction;
        SampleSpec = sampleSpec;
        BufferAttr = bufferAttr;
        if (NewException is not null)
        {
            throw NewException;
        }
        error = NewError;
        return ReturnNullStream ? IntPtr.Zero : new IntPtr(123);
    }

    public int Read(IntPtr stream, byte[] data, UIntPtr bytes, out int error)
    {
        ReadCalls++;
        ReadThreadIds.Add(Environment.CurrentManagedThreadId);
        LastReadSize = bytes;
        ReadCallback?.Invoke();
        if (SuccessfulReadsBeforeFailure >= 0 && ReadCalls > SuccessfulReadsBeforeFailure)
        {
            error = ReadError;
            return -1;
        }

        for (var offset = 0; offset < data.Length; offset += sizeof(float))
        {
            BitConverter.TryWriteBytes(data.AsSpan(offset, sizeof(float)), offset == 0 ? 0.25f : 0f);
        }
        error = 0;
        Thread.Sleep(1);
        return 0;
    }

    public void Free(IntPtr stream)
    {
        FreeCalls++;
        FreeThreadId = Environment.CurrentManagedThreadId;
    }

    public string ErrorString(int error) => "pulse error " + error;
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/PactlDeviceCatalogTests.cs` (CREATED):

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MyScreenRecorder.Audio;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PactlDeviceCatalogTests
{
    [Fact]
    public void Dev_machine_fixture_has_exact_inputs_outputs_and_defaults()
    {
        var runner = new FakePactlRunner()
            .Reply(Sources, Fixture("pactl-sources.json"))
            .Reply(Sinks, Fixture("pactl-sinks.json"))
            .Reply(DefaultSource, Fixture("default-source.txt"))
            .Reply(DefaultSink, Fixture("default-sink.txt"));
        var catalog = new PactlDeviceCatalog(runner.Run);

        Assert.Equal(new[]
        {
            new AudioDeviceInfo("alsa_input.usb-Generic_FULL_HD_1080P_Webcam_200901010001-02.analog-stereo", "FULL HD 1080P Webcam Analog Stereo"),
            new AudioDeviceInfo("alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo", "UMC204HD 192k Analog Stereo"),
        }, catalog.Inputs());
        Assert.Equal(new[]
        {
            new AudioDeviceInfo("alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40.monitor", "UMC204HD 192k Analog Surround 4.0"),
            new AudioDeviceInfo("Recording.monitor", "Recording"),
            new AudioDeviceInfo("alsa_output.pci-0000_01_00.1.hdmi-stereo.monitor", "HDA NVidia Digital Stereo (HDMI)"),
            new AudioDeviceInfo("combined.monitor", "Combined"),
        }, catalog.Outputs());
        Assert.Equal("alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo", catalog.DefaultInputId());
        Assert.Equal("alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40.monitor", catalog.DefaultOutputId());
        Assert.Null(catalog.LastError);
        Assert.Equal(new[] { Sources, Sinks, DefaultSource, DefaultSink, Sinks }, runner.Calls.Select(Key).ToArray());
    }

    [Theory]
    [InlineData("monitor", "", 0)]
    [InlineData("sound", "sink-name", 0)]
    [InlineData("sound", "", 1)]
    public void Inputs_require_a_nonmonitor_class_and_an_empty_monitor_source(string deviceClass, string monitorSource, int expected)
    {
        var json = "[{\"name\":\"source\",\"description\":\"Source\",\"monitor_source\":\"" + monitorSource + "\",\"properties\":{\"device.class\":\"" + deviceClass + "\"}}]";

        var result = PactlDeviceCatalog.ParseInputs(json);

        Assert.Equal(expected, result.Count);
    }

    [Fact]
    public void Output_id_is_the_sink_monitor_source_not_a_computed_suffix()
    {
        var json = "[{\"name\":\"sink-name\",\"description\":\"Sink\",\"monitor_source\":\"custom-monitor\"}]";

        var output = Assert.Single(PactlDeviceCatalog.ParseOutputs(json));

        Assert.Equal(new AudioDeviceInfo("custom-monitor", "Sink"), output);
    }

    [Theory]
    [InlineData("source-name")]
    [InlineData("source-description")]
    [InlineData("source-monitor")]
    [InlineData("source-class")]
    [InlineData("sink-name")]
    [InlineData("sink-description")]
    [InlineData("sink-monitor")]
    [InlineData("sink-empty-monitor")]
    public void A_single_incomplete_entry_is_omitted_without_a_catalog_error(string kind)
    {
        var source = kind switch
        {
            "source-name" => "{\"description\":\"Bad\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"sound\"}}",
            "source-description" => "{\"name\":\"bad\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"sound\"}}",
            "source-monitor" => "{\"name\":\"bad\",\"description\":\"Bad\",\"properties\":{\"device.class\":\"sound\"}}",
            "source-class" => "{\"name\":\"bad\",\"description\":\"Bad\",\"monitor_source\":\"\",\"properties\":{}}",
            _ => "{\"name\":\"bad\",\"description\":\"Bad\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"monitor\"}}",
        };
        var validSource = "{\"name\":\"good-source\",\"description\":\"Good source\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"sound\"}}";
        var sink = kind switch
        {
            "sink-name" => "{\"description\":\"Bad\",\"monitor_source\":\"bad.monitor\"}",
            "sink-description" => "{\"name\":\"bad\",\"monitor_source\":\"bad.monitor\"}",
            "sink-monitor" => "{\"name\":\"bad\",\"description\":\"Bad\"}",
            "sink-empty-monitor" => "{\"name\":\"bad\",\"description\":\"Bad\",\"monitor_source\":\"\"}",
            _ => "{\"name\":\"bad\",\"description\":\"Bad\",\"monitor_source\":\"bad.monitor\"}",
        };
        var validSink = "{\"name\":\"good-sink\",\"description\":\"Good sink\",\"monitor_source\":\"good.monitor\"}";
        var runner = new FakePactlRunner()
            .Reply(Sources, "[" + source + "," + validSource + "]")
            .Reply(Sinks, kind.StartsWith("sink-", StringComparison.Ordinal) ? "[" + sink + "," + validSink + "]" : "[" + validSink + "]");
        var catalog = new PactlDeviceCatalog(runner.Run);

        Assert.Equal("good-source", Assert.Single(catalog.Inputs()).Id);
        Assert.Equal("good.monitor", Assert.Single(catalog.Outputs()).Id);
        Assert.Null(catalog.LastError);
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("root-object")]
    [InlineData("exit")]
    [InlineData("throw")]
    public void A_failed_list_query_is_empty_and_sets_the_exact_error(string kind)
    {
        var runner = new FakePactlRunner();
        var catalog = new PactlDeviceCatalog(runner.Run);
        IReadOnlyList<AudioDeviceInfo> result;
        if (kind == "throw")
        {
            runner.Exception = new IOException("pactl missing");
            result = catalog.Outputs();
        }
        else
        {
            runner.Reply(Sources, kind == "malformed" ? "{" : kind == "exit" ? "[{\"name\":\"mic\",\"description\":\"Microphone\",\"monitor_source\":\"\",\"properties\":{\"device.class\":\"sound\"}}]" : "{}", kind == "exit" ? 7 : 0);
            result = kind == "exit" ? EmptyWithExit(catalog) : catalog.Inputs();
        }

        Assert.Empty(result);
        Assert.Equal(PactlDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Theory]
    [InlineData("input-exit")]
    [InlineData("input-empty")]
    [InlineData("output-query-exit")]
    [InlineData("output-list-exit")]
    [InlineData("output-unknown")]
    [InlineData("output-case")]
    [InlineData("output-malformed")]
    public void Failed_or_inconsistent_defaults_are_null_and_set_the_exact_error(string kind)
    {
        var runner = new FakePactlRunner();
        if (kind == "input-exit")
        {
            runner.Reply(DefaultSource, "mic\n", 1);
        }
        else if (kind == "input-empty")
        {
            runner.Reply(DefaultSource, " \n");
        }
        else if (kind == "output-query-exit")
        {
            runner.Reply(DefaultSink, "sink\n", 1);
            runner.Reply(Sinks, "[{\"name\":\"sink\",\"description\":\"Sink\",\"monitor_source\":\"sink.monitor\"}]");
        }
        else
        {
            runner.Reply(DefaultSink, kind == "output-unknown" ? "missing\n" : kind == "output-case" ? "SINK\n" : "sink\n");
            runner.Reply(Sinks, kind == "output-malformed" ? "{" : "[{\"name\":\"sink\",\"description\":\"Sink\",\"monitor_source\":\"sink.monitor\"}]", kind == "output-list-exit" ? 7 : 0);
        }
        var catalog = new PactlDeviceCatalog(runner.Run);

        var result = kind.StartsWith("input", StringComparison.Ordinal) ? catalog.DefaultInputId() : catalog.DefaultOutputId();

        Assert.Null(result);
        Assert.Equal(PactlDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Fact]
    public void A_later_success_does_not_hide_an_earlier_catalog_failure()
    {
        var runner = new FakePactlRunner().Reply(Sources, "{");
        var catalog = new PactlDeviceCatalog(runner.Run);
        Assert.Empty(catalog.Inputs());
        runner.Reply(Sinks, "[]");

        Assert.Empty(catalog.Outputs());

        Assert.Equal(PactlDeviceCatalog.FailureMessage, catalog.LastError);
    }

    private static IReadOnlyList<AudioDeviceInfo> EmptyWithExit(PactlDeviceCatalog catalog)
    {
        return catalog.Inputs();
    }

    private const string Sources = "--format=json list sources";
    private const string Sinks = "--format=json list sinks";
    private const string DefaultSource = "get-default-source";
    private const string DefaultSink = "get-default-sink";

    private static string Fixture(string name)
    {
        var root = typeof(PactlDeviceCatalogTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepositoryRoot").Value!;
        return File.ReadAllText(Path.Combine(root, "tests", "MyScreenRecorder.Platform.Linux.Tests", "Fixtures", name));
    }

    private static string Key(string[] arguments) => string.Join(' ', arguments);

    private sealed class FakePactlRunner
    {
        private readonly Dictionary<string, PactlResult> _replies = new();
        public List<string[]> Calls { get; } = new();
        public Exception? Exception { get; set; }

        public FakePactlRunner Reply(string arguments, string output, int exitCode = 0)
        {
            _replies[arguments] = new PactlResult(exitCode, output);
            return this;
        }

        public PactlResult Run(string[] arguments)
        {
            Calls.Add(arguments);
            if (Exception is not null)
            {
                throw Exception;
            }
            return _replies.TryGetValue(Key(arguments), out var result) ? result : new PactlResult(99, string.Empty);
        }
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/PactlProcessTests.cs` (CREATED):

```csharp
using System;
using System.IO;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Collection(typeof(ProcessEnvironmentCollection))]
public sealed class PactlProcessTests : IDisposable
{
    private readonly DirectoryInfo _root;

    public PactlProcessTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the fake pactl is a POSIX shell script");
        _root = Directory.CreateTempSubdirectory("msr-pactl-tests-");
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Fact]
    public void Missing_pactl_returns_an_empty_list_and_the_exact_error()
    {
        using var scope = new EnvironmentScope(("PATH", _root.FullName));
        var catalog = new PactlDeviceCatalog();

        Assert.Empty(catalog.Inputs());
        Assert.Equal(PactlDeviceCatalog.FailureMessage, catalog.LastError);
    }

    [Fact]
    public void Real_process_uses_json_list_sources_and_C_locale()
    {
        var log = Path.Combine(_root.FullName, "arguments.txt");
        var pactl = Path.Combine(_root.FullName, "pactl");
        var script = "#!/bin/sh\n" +
            "printf '%s\\n' \"$LC_ALL\" \"$@\" > \"$MSR_PACTL_LOG\"\n" +
            "printf '[]'\n";
        LinuxChildProcessLauncherTests.WriteExecutable(pactl, script);
        using var scope = new EnvironmentScope(("PATH", _root.FullName), ("MSR_PACTL_LOG", log));
        var catalog = new PactlDeviceCatalog();

        Assert.Empty(catalog.Inputs());
        Assert.Null(catalog.LastError);
        Assert.Equal(new[] { "C", "--format=json", "list", "sources" }, File.ReadAllLines(log));
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/PulseSimpleCaptureTests.cs` (CREATED):

```csharp
using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PulseSimpleCaptureTests
{
    [Fact]
    public void Format_is_float32_48khz_stereo()
    {
        using var capture = new PulseSimpleCapture("mic", new FakePulseSimpleNative());

        Assert.Equal(WaveFormatEncoding.IeeeFloat, capture.Format.Encoding);
        Assert.Equal(48000, capture.Format.SampleRate);
        Assert.Equal(32, capture.Format.BitsPerSample);
        Assert.Equal(2, capture.Format.Channels);
        Assert.Equal(8, capture.Format.BlockAlign);
    }


    [Fact]
    public void Native_struct_layout_matches_the_pulse_c_abi()
    {
        Assert.Equal(12, Marshal.SizeOf<PaSampleSpec>());
        Assert.Equal(0, (int)Marshal.OffsetOf<PaSampleSpec>("Format"));
        Assert.Equal(4, (int)Marshal.OffsetOf<PaSampleSpec>("Rate"));
        Assert.Equal(8, (int)Marshal.OffsetOf<PaSampleSpec>("Channels"));
        Assert.Equal(20, Marshal.SizeOf<PaBufferAttr>());
        Assert.Equal(0, (int)Marshal.OffsetOf<PaBufferAttr>("MaxLength"));
        Assert.Equal(4, (int)Marshal.OffsetOf<PaBufferAttr>("TLength"));
        Assert.Equal(8, (int)Marshal.OffsetOf<PaBufferAttr>("PreBuf"));
        Assert.Equal(12, (int)Marshal.OffsetOf<PaBufferAttr>("MinReq"));
        Assert.Equal(16, (int)Marshal.OffsetOf<PaBufferAttr>("FragSize"));
    }

    [Fact]
    public async Task A_data_handler_exception_frees_and_stops_the_capture()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        capture.DataAvailable += (_, _) => throw new InvalidOperationException("handler failed");
        capture.Stopped += () => stopped.TrySetResult();

        capture.Start();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(1, native.FreeCalls);
    }

    [Fact]
    public async Task Stop_requested_during_a_read_suppresses_that_buffer()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var data = 0;
        native.ReadCallback = capture.Stop;
        capture.DataAvailable += (_, _) => data++;
        capture.Stopped += () => stopped.TrySetResult();

        capture.Start();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(0, data);
        Assert.Equal(1, native.FreeCalls);
    }

    [Fact]
    public async Task Capture_uses_record_spec_and_fragment_on_one_native_thread()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var callerThread = Environment.CurrentManagedThreadId;
        var data = new TaskCompletionSource<(byte[] Buffer, int Bytes)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = 0;
        capture.DataAvailable += (buffer, bytes) => data.TrySetResult(((byte[])buffer.Clone(), bytes));
        capture.Stopped += () => stopped++;

        capture.Start();
        var first = await data.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(1, native.NewCalls);
        Assert.Equal("mic", native.DeviceId);
        Assert.Equal(2, native.Direction);
        Assert.Equal(new PaSampleSpec(5, 48000, 2), native.SampleSpec);
        Assert.Equal(uint.MaxValue, native.BufferAttr.MaxLength);
        Assert.Equal(uint.MaxValue, native.BufferAttr.TLength);
        Assert.Equal(uint.MaxValue, native.BufferAttr.PreBuf);
        Assert.Equal(uint.MaxValue, native.BufferAttr.MinReq);
        Assert.Equal(3840u, native.BufferAttr.FragSize);
        Assert.Equal((UIntPtr)3840, native.LastReadSize);
        Assert.Equal(3840, first.Bytes);
        Assert.Equal(0.25f, BitConverter.ToSingle(first.Buffer, 0));
        Assert.NotEqual(callerThread, native.NewThreadId);
        Assert.All(native.ReadThreadIds, id => Assert.Equal(native.NewThreadId, id));
        Assert.Equal(native.NewThreadId, native.FreeThreadId);
        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(1, stopped);
    }

    [Fact]
    public void Stop_is_idempotent_and_a_capture_can_restart()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = 0;
        capture.Stopped += () => stopped++;

        capture.Start();
        capture.Stop();
        capture.Stop();
        capture.Start();
        capture.Stop();

        Assert.Equal(2, native.NewCalls);
        Assert.Equal(2, native.FreeCalls);
        Assert.Equal(2, stopped);
    }

    [Fact]
    public void Open_failure_has_an_exact_error_and_never_reads_or_frees()
    {
        var native = new FakePulseSimpleNative { ReturnNullStream = true, NewError = -6 };
        using var capture = new PulseSimpleCapture("missing", native);
        var stopped = 0;
        capture.Stopped += () => stopped++;

        var error = Assert.Throws<InvalidOperationException>(capture.Start);

        Assert.Equal("pa_simple_new failed for 'missing': pulse error -6", error.Message);
        Assert.Equal(0, native.ReadCalls);
        Assert.Equal(0, native.FreeCalls);
        Assert.Equal(1, stopped);

        native.ReturnNullStream = false;
        capture.Start();
        capture.Stop();
        Assert.Equal(2, native.NewCalls);
        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(2, stopped);
    }

    [Fact]
    public async Task Read_failure_frees_and_raises_stopped_once()
    {
        var native = new FakePulseSimpleNative { SuccessfulReadsBeforeFailure = 1 };
        using var capture = new PulseSimpleCapture("mic", native);
        var data = 0;
        var stopped = 0;
        var stoppedEvent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        capture.DataAvailable += (_, _) => data++;
        capture.Stopped += () => { stopped++; stoppedEvent.TrySetResult(); };

        capture.Start();
        await stoppedEvent.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(1, data);
        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(1, stopped);
    }

    [Fact]
    public void Second_start_while_running_throws()
    {
        using var capture = new PulseSimpleCapture("mic", new FakePulseSimpleNative());
        capture.Start();
        try
        {
            var error = Assert.Throws<InvalidOperationException>(capture.Start);
            Assert.Equal("PulseAudio capture is already started.", error.Message);
        }
        finally
        {
            capture.Stop();
        }
    }

    [Fact]
    public void Dispose_stops_clears_events_and_rejects_start()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = 0;
        capture.DataAvailable += (_, _) => { };
        capture.Stopped += () => stopped++;
        capture.Start();

        capture.Dispose();
        capture.Dispose();

        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(1, stopped);
        Assert.Null(EventField(capture, "DataAvailable"));
        Assert.Null(EventField(capture, "Stopped"));
        Assert.Throws<ObjectDisposedException>(capture.Start);
    }

    private static object? EventField(PulseSimpleCapture capture, string name)
    {
        return typeof(PulseSimpleCapture).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture);
    }

    [Fact]
    public async Task Stop_from_a_data_callback_does_not_join_its_own_thread()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var data = 0;
        capture.DataAvailable += (_, _) => { data++; capture.Stop(); };
        capture.Stopped += () => stopped.TrySetResult();

        capture.Start();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        capture.Stop();

        Assert.Equal(1, data);
        Assert.Equal(1, native.FreeCalls);
    }

    [Fact]
    public async Task A_stopped_handler_exception_is_contained()
    {
        var native = new FakePulseSimpleNative();
        using var capture = new PulseSimpleCapture("mic", native);
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        capture.Stopped += () => { called.TrySetResult(); throw new InvalidOperationException("stopped handler failed"); };

        capture.Start();
        capture.Stop();

        await called.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        Assert.Equal(1, native.FreeCalls);
    }

    [Fact]
    public void Native_load_failure_propagates_and_raises_stopped()
    {
        var native = new FakePulseSimpleNative { NewException = new DllNotFoundException("libpulse-simple.so.0") };
        using var capture = new PulseSimpleCapture("mic", native);
        var stopped = 0;
        capture.Stopped += () => stopped++;

        Assert.Throws<DllNotFoundException>(capture.Start);
        Assert.Equal(1, stopped);
        Assert.Equal(0, native.FreeCalls);
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/PulseSimpleCaptureFactoryTests.cs` (CREATED):

```csharp
using System;
using System.Collections.Generic;
using MyScreenRecorder.Audio;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PulseSimpleCaptureFactoryTests
{
    [Fact]
    public void Unknown_id_throws_the_exact_error_without_touching_libpulse()
    {
        var native = new FakePulseSimpleNative();
        var factory = new PulseSimpleCaptureFactory(new FakeCatalog(), native);

        var error = Assert.Throws<InvalidOperationException>(() => factory.Open("missing", false));

        Assert.Equal("Unknown PulseAudio device id: missing", error.Message);
        Assert.Equal(0, native.NewCalls);
    }

    [Theory]
    [InlineData("mic", false)]
    [InlineData("mic", true)]
    [InlineData("sink.monitor", false)]
    [InlineData("sink.monitor", true)]
    public void Loopback_is_ignored_and_both_catalog_id_kinds_open_without_starting(string id, bool loopback)
    {
        var native = new FakePulseSimpleNative();
        var catalog = new FakeCatalog();
        catalog.InputList.Add(new AudioDeviceInfo("mic", "Microphone"));
        catalog.OutputList.Add(new AudioDeviceInfo("sink.monitor", "Speaker"));
        var factory = new PulseSimpleCaptureFactory(catalog, native);

        using var capture = factory.Open(id, loopback);

        Assert.IsType<PulseSimpleCapture>(capture);
        Assert.Equal(0, native.NewCalls);
    }

    [Fact]
    public void Membership_is_checked_again_on_every_open()
    {
        var catalog = new FakeCatalog();
        catalog.InputList.Add(new AudioDeviceInfo("mic", "Microphone"));
        var factory = new PulseSimpleCaptureFactory(catalog, new FakePulseSimpleNative());
        using (var capture = factory.Open("mic", false))
        {
        }

        catalog.InputList.Clear();
        var error = Assert.Throws<InvalidOperationException>(() => factory.Open("mic", false));

        Assert.Equal("Unknown PulseAudio device id: mic", error.Message);
    }

    private sealed class FakeCatalog : IAudioDeviceCatalog
    {
        public List<AudioDeviceInfo> InputList { get; } = new();
        public List<AudioDeviceInfo> OutputList { get; } = new();
        public IReadOnlyList<AudioDeviceInfo> Inputs() => InputList;
        public IReadOnlyList<AudioDeviceInfo> Outputs() => OutputList;
        public string? DefaultInputId() => null;
        public string? DefaultOutputId() => null;
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/PulseSimpleCaptureIntegrationTests.cs` (CREATED):

```csharp
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Trait("Category", "Integration")]
[Collection(typeof(IntegrationCollection))]
public sealed class PulseSimpleCaptureIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC3_default_source_and_sink_monitor_deliver_float32_48khz_stereo_within_100ms(bool loopback)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "PulseAudio capture needs Linux");
        Assert.SkipUnless(LinuxAppProcessTests.OnPath("pactl"), "needs pactl 16 or later on PATH with --format=json");
        Assert.SkipUnless(PulseSimpleLoaded(), "needs libpulse-simple.so.0");
        var info = await RunPactl("info");
        Assert.SkipUnless(info.ExitCode == 0, "needs a running PulseAudio/PipeWire server");
        var sources = await RunPactl("--format=json", "list", "sources");
        var sinks = await RunPactl("--format=json", "list", "sinks");
        Assert.SkipUnless(sources.ExitCode == 0 && sinks.ExitCode == 0, "needs pactl 16 or later on PATH with --format=json");
        var defaultSource = await RunPactl("get-default-source");
        var defaultSink = await RunPactl("get-default-sink");
        var sourceName = defaultSource.Output.Trim();
        var sinkName = defaultSink.Output.Trim();
        Assert.SkipUnless(defaultSource.ExitCode == 0 && defaultSink.ExitCode == 0 && sourceName.Length > 0 && sinkName.Length > 0, "needs a default source and a default sink monitor");
        var sourcePresent = JsonDocument.Parse(sources.Output).RootElement.EnumerateArray().Any(source => source.GetProperty("name").GetString() == sourceName);
        string? monitor = null;
        using (var document = JsonDocument.Parse(sinks.Output))
        {
            monitor = document.RootElement.EnumerateArray()
                .Where(sink => sink.GetProperty("name").GetString() == sinkName)
                .Select(sink => sink.GetProperty("monitor_source").GetString())
                .SingleOrDefault();
        }
        Assert.SkipUnless(sourcePresent && !string.IsNullOrEmpty(monitor), "needs a default source and a default sink monitor");

        var catalog = new PactlDeviceCatalog();
        var id = loopback ? catalog.DefaultOutputId() : catalog.DefaultInputId();
        Assert.Equal(loopback ? monitor : sourceName, id);
        Assert.Null(catalog.LastError);
        var factory = new PulseSimpleCaptureFactory(catalog);
        using var capture = factory.Open(id!, loopback);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, capture.Format.Encoding);
        Assert.Equal(48000, capture.Format.SampleRate);
        Assert.Equal(32, capture.Format.BitsPerSample);
        Assert.Equal(2, capture.Format.Channels);
        Assert.Equal(8, capture.Format.BlockAlign);

        var watch = Stopwatch.StartNew();
        var first = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        long totalBytes = 0;
        var invalidChunks = 0;
        var stopped = 0;
        capture.DataAvailable += (_, bytes) =>
        {
            if (bytes == 0 || bytes % 8 != 0)
            {
                invalidChunks++;
            }
            Interlocked.Add(ref totalBytes, bytes);
            first.TrySetResult(watch.ElapsedMilliseconds);
        };
        capture.Stopped += () => stopped++;
        long firstMilliseconds;
        try
        {
            capture.Start();
            firstMilliseconds = await first.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            var remaining = Math.Max(0, 1000 - (int)watch.ElapsedMilliseconds);
            await Task.Delay(remaining, TestContext.Current.CancellationToken);
        }
        finally
        {
            capture.Stop();
        }

        Assert.InRange(firstMilliseconds, 0, 100);
        Assert.True(totalBytes >= 300000, $"only {totalBytes} audio bytes arrived during the 1 s capture");
        Assert.Equal(0, invalidChunks);
        Assert.Equal(1, stopped);
    }

    private static bool PulseSimpleLoaded()
    {
        if (!NativeLibrary.TryLoad("libpulse-simple.so.0", out var library))
        {
            return false;
        }

        NativeLibrary.Free(library);
        return true;
    }

    private static async Task<(int ExitCode, string Output)> RunPactl(params string[] arguments)
    {
        var start = new ProcessStartInfo("pactl")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["LC_ALL"] = "C";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        await Task.WhenAll(output, error);
        return (process.ExitCode, output.Result);
    }
}
```

`tests/MyScreenRecorder.Platform.Linux.Tests/IntegrationCollectionTests.cs` (UPDATED — reflection enumeration, replaces 2-3's hand list):

```csharp
using System.Linq;
using System.Reflection;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class IntegrationCollectionTests
{
    [Fact]
    public void Real_time_integration_classes_share_a_nonparallel_collection()
    {
        Assert.True(typeof(IntegrationCollection).GetCustomAttribute<CollectionDefinitionAttribute>()!.DisableParallelization);
        var integrationClasses = typeof(IntegrationCollectionTests).Assembly.GetTypes()
            .Where(type => type.GetCustomAttributes(false).OfType<TraitAttribute>().Any(trait => trait.Name == "Category" && trait.Value == "Integration"))
            .OrderBy(type => type.Name)
            .ToArray();
        Assert.NotEmpty(integrationClasses);
        Assert.All(integrationClasses, type => Assert.Equal(typeof(IntegrationCollection), type.GetCustomAttribute<CollectionAttribute>()!.Type));
    }
}
```

### File Structure Requirements

- CREATE `src/MyScreenRecorder.Platform.Linux/PulseSimpleNative.cs`, `PulseSimpleCapture.cs`, `PulseSimpleCaptureFactory.cs`, `PactlDeviceCatalog.cs`
- CREATE `tests/MyScreenRecorder.Platform.Linux.Tests/FakePulseSimpleNative.cs`, `PactlDeviceCatalogTests.cs`, `PactlProcessTests.cs`, `PulseSimpleCaptureTests.cs`, `PulseSimpleCaptureFactoryTests.cs`, `PulseSimpleCaptureIntegrationTests.cs`, `Fixtures/pactl-sources.json`, `Fixtures/pactl-sinks.json`, `Fixtures/default-source.txt`, `Fixtures/default-sink.txt`
- UPDATE `tests/MyScreenRecorder.Platform.Linux.Tests/IntegrationCollectionTests.cs` (reflection enumeration)
- UPDATE `CLAUDE.md`, `docs/planning/linux-build-architecture.md` (only if the implementation departs from §5.2/§5.3), `docs/planning/epics-linux-build.md` (2-4 outcomes and the 3-1 hand-off), `docs/implementation/sprint-status.yaml` (2-4 `review` after verification)
- NOT changed: `src/MyScreenRecorder/**`, `src/MyScreenRecorder.Core/**`, `tests/MyScreenRecorder.Core.Tests/**`, `src/MyScreenRecorder.Linux/**`, `MyScreenRecorder.sln`, `README.md`, `build.ps1`, `.github/**`, `global.json`, `.gitignore`

### Testing Requirements

Sources: **§5.2/§5.3** = architecture sections; **§4** = the Core audio contracts and their seam docstrings; **epic** = `docs/planning/epics-linux-build.md` story 2-4; **probe N** = Probe log item N; **caller** = the Core line that consumes the seam.

#### Group P — `PactlDeviceCatalogTests` (25 cases; not Integration)

| # | Input | Expected | Source |
|---|---|---|---|
| P1 | the four committed fixtures via the faked runner | exact input/output lists, defaults and call order of AC1; `LastError` null | epic AC1; probe 3 |
| P2 ×3 | a source with class `monitor` + empty monitor_source; class `sound` + monitor_source `sink-name`; class `sound` + empty | 0, 0, 1 entries | §5.3 ("not `monitor` **and** empty `monitor_source`") |
| P3 | sink `sink-name` with `monitor_source` `custom-monitor` | id `custom-monitor` (not `sink-name.monitor`) | §5.3; probe 3 (the field is the value) |
| P4 ×8 | one incomplete entry per case (missing/empty name, description, monitor or `device.class` on sources; missing/empty name, description, monitor on sinks) + a valid neighbour | the incomplete entry is skipped, the valid one listed, `LastError` null | §5.3; "a gap is skipped, not fatal" |
| P5 ×4 | malformed body; JSON object root; list exit 7 with a valid-looking body; the runner throwing | empty list + `FailureMessage` | §5.3 ("if pactl is missing or fails, both lists are empty and the UI shows …"); probe 7 |
| P6 ×7 | default-source exit 1; whitespace output; get-default-sink exit 1; sinks list exit 7; unknown sink name; case-different sink name; malformed sinks body | null + `FailureMessage` | §5.3; probe 2 |
| P7 | a failing `Inputs()` then a successful empty `Outputs()` | `LastError` still `FailureMessage` | §5.3 (the UI must not forget the failure); `MmDeviceCatalog` shape |

#### Group PC — `PactlProcessTests` (2; not Integration; `ProcessEnvironmentCollection`)

| # | Input | Expected | Source |
|---|---|---|---|
| PC1 | `PATH` set to an empty temp dir, default-constructed catalog | empty list + exact `FailureMessage`; the start failure flows through the caller's catch (the reference has no catch of its own) | OQ1; probe 7 (missing pactl → exit 127 / start failure) |
| PC2 | fake `pactl` script on PATH writing its env and argv to a log | child saw `LC_ALL=C` and `--format=json list sources`; empty result; `LastError` null | §5.3; probe 8 |

#### Group C — `PulseSimpleCaptureTests` (13; not Integration)

| # | Input | Expected | Source |
|---|---|---|---|
| C1 | fake seam | `Format` = IeeeFloat/48000/32/2, block align 8 | §5.2; `IAudioCapture.Format` contract |
| C2 | `Marshal.SizeOf`/`OffsetOf` | 12 (0/4/8) and 20 (0/4/8/12/16) | probe 4 (C ABI) |
| C3 | a `DataAvailable` handler that throws | capture ends through `finally`, one `Free`, `Stopped` once | §5.2 (handler errors end the capture); caller `AudioSource` |
| C4 | `Stop` from a `Read` callback (during a read) | that buffer is suppressed, one `Free` | Trap 4 |
| C5 | normal start; first buffer | spec (5, 48000, 2); attr (max×4, 3840); read size 3840; buffer 3840 bytes starting 0.25f; New/Reads/Free on one non-caller thread | §5.2; probes 5, 6 |
| C6 | Start, Stop ×2, Start, Stop | 2 New/2 Free/2 Stopped | §5.2 (stop idempotent, restart allowed); callers restart per segment |
| C7 | `ReturnNullStream` + error −6, then a working start | exact message `pa_simple_new failed for 'missing': pulse error -6`; no reads, no free, one `Stopped`; the second start works | probe 7; caller `AudioEngine` |
| C8 | one successful read, then a failing read | one data event, one `Free`, one `Stopped` | caller `AudioEngine` (device failure) |
| C9 | Start twice | exact message `PulseAudio capture is already started.` | `IAudioCapture` contract |
| C10 | Start, Dispose ×2 | one `Free`/`Stopped`, both event fields null, `Start` throws `ObjectDisposedException` | repo convention (Dispose clears own events) |
| C11 | `Stop` from a `DataAvailable` handler | no deadlock; one `Free` | Trap 4 |
| C12 | `New` throws `DllNotFoundException` | propagates out of `Start`; one `Stopped`; no `Free` | probe (`libpulse-simple.so.0` absence); §5.2 |
| C13 | a `Stopped` handler that throws | contained; one `Free` | repo convention |

#### Group F — `PulseSimpleCaptureFactoryTests` (6; not Integration)

| # | Input | Expected | Source |
|---|---|---|---|
| F1 | id absent from the catalog | exact `Unknown PulseAudio device id: missing`; zero `New` calls | epic AC2; Trap 1 |
| F2 ×4 | `mic`/`sink.monitor` × `loopback` false/true | `PulseSimpleCapture` returned, zero `New` calls (the capture does not start in `Open`) | §5.2 (loopback ignored); `IAudioCaptureFactory` contract |
| F3 | open, remove the id from the catalog, open again | throws the exact message | Trap 1 (devices disappear) |

#### Group I — `IntegrationCollectionTests` (1; UPDATED; not Integration itself)

| # | Input | Expected | Source |
|---|---|---|---|
| I1 | reflection over the assembly | `DisableParallelization` true; every type with `[Trait("Category", "Integration")]` carries `[Collection(typeof(IntegrationCollection))]`; the set is non-empty | 2-3 I1; G41 |

#### Group H — `PulseSimpleCaptureIntegrationTests` (2; `[Trait("Category", "Integration")]`)

| # | Input | Expected | Source |
|---|---|---|---|
| H ×2 | theory `loopback` false/true; live server, `pactl` 16+, `libpulse-simple.so.0`; defaults | AC3 of the plan: the catalog default id matches, the factory opens it, format assertions, first data ≤ 100 ms, ≥ 300 000 bytes in 1 s, chunks are nonzero multiples of 8, `Stopped` exactly once; skip texts exactly as AC3 | epic AC3; probes 2, 5, 6 |

#### Guard checks (run each once on a copy; each must fail the named test for that reason; record the actual failure message; "planning run" = the 41-mutant driver of the planning copy)

| # | Mutation | Must fail | Planning run |
|---|---|---|---|
| G01 | ParseInputs: `deviceClass != "monitor" &&` dropped | P2 (monitor class with empty monitor_source included) | killed: dc |
| G02 | ParseInputs: `monitorSource! == string.Empty` dropped | P2 (sound class with a monitor_source included) | killed: dc |
| G03 | ParseOutputs: id = `sink.Name + ".monitor"` | P3 | killed: dc |
| G04 | ParseInputs per-entry catch rethrows | P4 (an incomplete source throws instead of being skipped) | killed: dc |
| G05 | ParseSinks per-entry catch rethrows | P4 (sinks half) | killed: dc |
| G06 | ReadList catch rethrows | P5 (`throw` case) | killed: dc |
| G07 | ReadList: exit code not checked (`return parse(...)`) | P5 (`exit` case parses the exit-7 output) | killed: dc |
| G08 | ReadDefault: `Trim()` dropped | P6 (`input-empty`; the newline keeps the id wrong) | killed: dc |
| G09 | ReadDefault: `result.ExitCode == 0` dropped | P6 (`input-exit`; the exit-1 output becomes an id) | killed: dc |
| G10 | DefaultOutputId: `FindMonitor(...)` replaced by the sink name | P1/P6 (`output-*` cases get the sink id) | killed: dc |
| G11 | DefaultOutputId: `if (result.ExitCode != 0)` → `if (false)` | P6 (`output-list-exit` returns an id) | killed: dc |
| G12 | FindMonitor: `.Where(sink => sink.Name == sinkName)` dropped | P6 (`output-unknown`/`output-case` return the first sink's monitor) | killed: dc |
| G13 | DefaultOutputId: `Fail` on a null id dropped | P6 (`output-unknown` returns null without the message) | killed: dc |
| G14 | ReadList: clear `LastError` before the call | P7 (the later success hides the earlier failure) | killed: dc |
| G15 | RunProcess: `LC_ALL=C` removed | PC2 (`"C"` missing in the child log) | killed: pc |
| G16 | RunProcess: a catch returning `PactlResult(-1, "")` added | — | **retired (decided by the user, OQ1)**: the catch is absent by design; with it rethrowing (the old G16) no input distinguishes it — every caller catches identically (PC1/PC2 both pass through the caller's catch). Do not reintroduce the guard |
| G17 | RunProcess: `RedirectStandardOutput = false` | PC2 (the redirected read throws → `LastError` set) | killed: pc |
| G18 | Factory membership check → `if (false)` | F1 (an unknown id opens) | killed: fc |
| G19 | Factory checks `Inputs()` only | F2 (`sink.monitor` rejected) | killed: fc |
| G20 | `WaveFormat` rate 44100 | C1 | killed: cc |
| G21 | spec rate 44100 | C5 | killed: cc |
| G22 | `FragmentBytes` 7680 | C5 (read size and buffer) | killed: cc |
| G23 | `StreamRecord` 1 | C5 (direction 2) | killed: cc |
| G24 | `Start`: the TCS result ignored | C7 (`Start` does not throw) | killed: cc |
| G25 | `Free` on a pool thread | C5 (`FreeThreadId`) | killed: cc |
| G26 | read loop: `Read(...) < 0` dropped | C8 (reads continue after the failure) | killed: cc |
| G27 | read loop: `! _running` dropped | C4 (the stopped buffer is delivered) | killed: cc |
| G28 | second-start check dropped | C9 | killed: cc |
| G29 | `_disposed = true` dropped | C10 (`Start` after Dispose does not throw) | killed: cc |
| G30 | `DataAvailable = null` in Dispose dropped | C10 (event field not null) | killed: cc |
| G31 | `Stopped = null` in Dispose dropped | C10 | killed: cc |
| G32 | `stream != IntPtr.Zero` guard dropped | C7/C8 (no `Free`) | killed: cc |
| G33 | `Stopped?.Invoke()` dropped | C6/C8 (stopped counts) | killed: cc |
| G34 | Capture catch rethrows when the TCS is already completed | C3 (crash on a handler exception; counts as killed) | killed: cc |
| G35 | finally's `catch` around `Stopped?.Invoke` rethrows | C13 | killed: cc |
| G36 | `_thread = null` in Stop dropped (occurrence 2) | C6 (restart throws already-started) | killed: cc |
| G37 | `_thread = null` in the Start-error path dropped (occurrence 1) | C7 (restart after a failed open throws) | killed: cc |
| G38 | `libpulse-simple.so.0` → `libpulse-simple.so` (all occurrences) | H (DllNotFound → the Integration case fails, not skips) | killed: ic |
| G39 | `PaSampleSpec` `LayoutKind.Sequential, Pack = 1` | C2 (9 ≠ 12) | killed: cc |
| G40 | `RequiredString`: `!allowEmpty && value.Length == 0` dropped | P4 (`sink-empty-monitor` accepted) | killed: dc |
| G41 | remove `[Collection(typeof(IntegrationCollection))]` from one Integration class | I1 (`Assert.All`: the reflection enumeration finds the class without a collection — verified 2026-11-30: `Assert.All() Failure: 1 out of 4 items in the collection did not pass.`) | killed (re-verified after the reflection redesign) |

A guard that no test reaches is either dead or untested: build the input before deleting it; "stop and ask" when none exists (OQ1 is the one case of this story). Survivors allowed only with a reason recorded in Review Findings.

### Previous Story Intelligence (1-3, 2-1, 2-2, 2-3, done)

- 1-3 defined the audio seams (`IAudioCapture`: `Format`, `DataAvailable(byte[], int)` with buffer reuse, `Stopped`, `Dispose`; `IAudioCaptureFactory.Open(deviceId, loopback)`; `IAudioDeviceCatalog` with `Inputs/Outputs/DefaultInputId/DefaultOutputId`; on Windows the failure surface is `AudioEngine.LastError`, `AudioEngine.cs:38`) — this story implements them without edits.
- 2-1: the project/test skeleton, `SupportedOSPlatform` via csproj `AssemblyAttribute`, `ProcessEnvironmentCollection` and `EnvironmentScope`, temp dirs after the first-statement Windows skip, `RepositoryRoot` metadata for fixtures.
- 2-2: the cp-child fake writer (`WriteExecutable`) and the `ETXTBSY` reasoning; kill/wait cleanup by identity; dedicated-thread patterns; Windows skips first in constructors.
- 2-3: the four-lens review division (dev verifies with the real commands; the orchestrator runs `doc-claims-check` and `pre-handover-review`, now with the state-binding lens); the error-log discipline including the course-change rule (a mid-development decision no check disputed is not an error-log entry); red-step codes are recorded, not prescribed (error-log 550).
- Test-first and guard-on-a-copy worked in every previous story; run `dotnet` from the repo root with the user's `PATH`/`DOTNET_ROOT` prefix; no VSTest packages.

### Git Intelligence Summary

- Baseline for this story: `origin/main` after 2-3's merge (2-3 is in `review` at planning time; the merge adds the socket/ffmpeg/platform files). Before that merge, the last commits are `0b0e368` (PR #7, 2-2) and the 1-x extraction commits. No commit touched the audio seam files (`IAudioCapture*.cs`, `IAudioDeviceCatalog.cs`, `AudioDeviceInfo.cs`, `WasapiAudioCapture*.cs`, `MmDeviceCatalog.cs`) after 1-3/1-2.

### Latest Stack Information

- .NET SDK 10.0.403 / runtime 10.0.14, `net10.0`; xunit.v3 4.0.2 on MTP; NAudio.Core 2.2.1 (the seam's `WaveFormat` and the chain below). `pactl 16.1` on `PulseAudio (on PipeWire 1.0.5)`; `libpulse-simple.so.0` from libpulse 16.1.0; kernel 6.8.0-149, glibc 2.39; live X11 `DISPLAY=:0`; `XDG_RUNTIME_DIR=/run/user/1000`. The default audio devices are the BEHRINGER UMC204HD pair named in AC1.

### Probe log (all under `/tmp/opencode/2-4-planning`; the repository was not modified by planning)

1. Server: `pactl --version` → `pactl 16.1`, compiled/linked with libpulse 16.1.0; `pactl info` → `Server Name: PulseAudio (on PipeWire 1.0.5)`, `Server String: /run/user/1000/pulse/native`, protocol 35.
2. Defaults: `pactl get-default-source` → `alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo`; `pactl get-default-sink` → `alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40`.
3. Fixtures: `LC_ALL=C pactl --format=json list sources|sinks` and `get-default-*` captured to the four files (13 960 / 7 444 / 56 / 62 bytes). Sources: the FULL HD webcam and the UMC204HD analog-stereo; sinks: UMC204HD surround-40 (`s32le 4ch`), `Recording`, and the HDMI stereo sink.
4. Native ABI: a probe console measured `Marshal.SizeOf<PaSampleSpec>() == 12` (offsets 0/4/8) and `PaBufferAttr == 20` (0/4/8/12/16) and loaded the real symbols (codepage: the same layout the test asserts).
5. Format and latency (probe console with the real library): `spec-size=12 attr-size=20 new-ms=10.298 first-ms=18.400 read-ms=4.014 bytes=3840`; three 1 s source runs: first-ms 19.3/20.1/21.1, read 2.2–3.2 ms, peak 0.025–0.034, 99 reads × 3840 B; one 1 s monitor run: first-ms 17.482, 99 reads, peak 0.
6. Unknown device: `pa_simple_new` with `definitely-not-a-real-msr-device` succeeded (99 reads, 1 s, peak 0.0036) — the silent-connect trap; AC2 lives in the factory.
7. Failures: dead server → `pa_simple_new` error 6 `Connection refused`; `pactl` to a dead server → stderr `Connection failure: Connection refused`, exit 1; missing `pactl` → `No such file or directory`, exit 127.
8. Locale: `locale` shows `LC_NUMERIC=ru_RU.UTF-8`; the catalog child runs with `LC_ALL=C`; the fake-pactl test asserts `C` in the child's log.
9. Sink format: the default sink is `s32le 4ch` (surround 4.0); the requested `float32le/48000/2` monitor stream read normally (server conversion, §5.2).
10. Mutation driver: G01–G41 one at a time on a copy, `--no-incremental` builds and class-filtered runs under a 900 s timeout; 39 killed; G16 survived (equivalent; the guard was removed — OQ1); G41 survived the array-based I1 and is killed after the reflection redesign (verified again: `Assert.All() Failure: 1 out of 4 items in the collection did not pass.`); the unmutated copy stayed green.
11. Final verification after the two fixes: Debug and Release `--no-incremental` builds 0 warnings / 0 errors; solution non-Integration 431/0/0; Linux project 142/0/0 with 0 skipped (~48 s); Integration-only 13/0/0.

### Out of scope

- The Linux app composition, `PlatformServices` wiring, device lists and meters in the UI, the `LastError` surface and Linux smoke L1–L13 (3-1); preview, region, overlays (3-x).
- `build.sh`/tarball, the ffmpeg pin replacement, release packaging and the README runtime-dependency section (4-1 — the epics already name `libpulse-simple` and `pactl` there); the release workflow (4-2).
- Any Core or WPF change (needs the Windows smoke); backlog 5-5 (`libpulse` introspection) stays post-release.
- Real-microphone/speaker manual verification beyond the automated AC3; cross-user server sessions; Bluetooth headset switching mid-session.

### References

- [Source: `docs/planning/epics-linux-build.md` - §1 FR2, FR6, NFR4; §2 working rules; §3 DoD; story 2-4 and the 3-1/4-1 entries; §7 sequencing]
- [Source: `docs/planning/linux-build-architecture.md` - §2 D7, D9, D10; §3.2/§3.3; §4 audio contracts; §5.2; §5.3; §5.11]
- [Source: `docs/implementation/1-3-audio-capture-seam.md` - the seam contracts, their docstrings and the test fakes; `docs/implementation/2-1-linux-projects-skeleton.md` - project/test patterns, `ProcessEnvironmentCollection`, `EnvironmentScope`; `docs/implementation/2-2-linux-process-launcher.md` - `WriteExecutable`, `ETXTBSY`, Windows skips; `docs/implementation/2-3-ffmpeg-on-linux.md` - `IntegrationCollection`/I1, the review division, error-log 550]
- [Source: `src/MyScreenRecorder.Core/Platform/IAudioCapture.cs` (`DataAvailable(byte[], int)`, buffer reuse), `IAudioCaptureFactory.cs`, `IAudioDeviceCatalog.cs`; `src/MyScreenRecorder.Core/Audio/AudioDeviceInfo.cs` (`record AudioDeviceInfo(string Id, string Name)`), `AudioSource.cs`, `AudioEngine.cs`; `src/MyScreenRecorder/Platform/Windows/WasapiAudioCapture.cs`, `WasapiAudioCaptureFactory.cs`, `MmDeviceCatalog.cs` at the post-2-3 baseline]
- [Source: `tests/MyScreenRecorder.Platform.Linux.Tests/ProcessEnvironmentCollection.cs`, `SessionCheckTests.cs` (`EnvironmentScope`), `LinuxChildProcessLauncherTests.cs` (`WriteExecutable`), `LinuxAppProcessTests.cs` (`OnPath`), `IntegrationCollection.cs`, `IntegrationCollectionTests.cs`]
- [Source: `CLAUDE.md` - Commands, test rules, Architecture (Linux, Audio path), Conventions (event-clearing, resource/`finally`)]

## Dev Agent Record

### Agent Model Used

- Model: DeepSeek V4.1 Flash 1017 (`deepseek-v4.1-flash`, provider `opencode-go`), implementer subagent.
- Branch `feat/linux-2-4-pulseaudio-capture`, created `--no-track` from `origin/main` at `8b2626d` (Merge PR #8, 2-3 done); `git config branch.feat/linux-2-4-pulseaudio-capture.merge` prints nothing and `git branch -vv` shows no upstream for the branch.
- Baseline recorded before any change: `dotnet build MyScreenRecorder.sln -c Debug` 0 warnings / 0 errors; solution non-Integration 385/385, 0 failed, 0 skipped; Linux project 94/94, 0 skipped. The working tree kept the two planning edits (this story file, its tracker line) and the 2-3 closure edits (2-3 Status done + Change Log, tracker 2-3 done) untouched.

### Debug Log References

- Red step: `/tmp/opencode/2-4-red.txt` — the test-project build failed with 9 × `CS0246` (types `IPulseSimpleNative`, `PactlDeviceCatalog`, `PactlResult`, `PaSampleSpec`, `PaBufferAttr`, `PulseSimpleCapture`; no code was prescribed or assumed).
- Fixtures: captured with Task 2's exact commands in `tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures/` — `pactl-sources.json` 15 128 bytes, `pactl-sinks.json` 8 576 bytes, `default-source.txt` 56 bytes, `default-sink.txt` 62 bytes; defaults `alsa_input.usb-BEHRINGER_UMC204HD_192k-00.analog-stereo` / `alsa_output.usb-BEHRINGER_UMC204HD_192k-00.analog-surround-40`.
- Green checkpoints: Linux non-Integration 129/129; Linux project 142/142 (0 skipped); Integration-only 13/13; solution non-Integration 431/431.
- Guard checks: `/tmp/opencode/2-4-guards/logs/G01..G41-{build,test}.txt`, `/tmp/opencode/2-4-guards/logs/results-main.json` (G01–G40) and `results.json` (G41), unmutated copy build/test in `unmutated-build.txt` / `unmutated-test.txt` (142/142, 0 skipped).
- Final runs: `/tmp/opencode/2-4-solution-{1,2,3}.txt` (431/0/0 each), `/tmp/opencode/2-4-linux-{1,2,3}.txt` (142/0/0 each, 0 skipped), `/tmp/opencode/2-4-integration.txt` (13/0/0), `/tmp/opencode/2-4-core.txt` (302/0/0). Debug `--no-incremental` 0/0 (14.5 s), Release `--no-incremental` 0/0 (1 m 42 s). Leftover checks empty (`pgrep -af '[M]yScreenRecorder.Platform.Linux.TestHost|[x]11grab|[p]actl'`, `find /tmp -maxdepth 1 -name 'msr-pactl-tests-*'`).

### Completion Notes List

- **Deviation (the only one): the fixtures were regenerated and AC1/P1 extended.** The live server now carries a runtime `combined` null sink (module ids 536870916–18: `module-null-sink sink_name=combined` plus two `module-loopback`s) and its source `combined.monitor`, which planning did not have. Authorized by Task 2's Trap 8 sentence ("if `pactl` reports different devices ... update the fixture files and AC1's expected lists **together**") and the user's 2026-12-04 decision in the Decision Record. Updated normatively: AC1's `Outputs()` list (four entries, adding `combined.monitor` ("Combined")), P1's Contract Guardrail code block (the same entry), the new 2026-12-04 Decision Record entry and Change Log. All planning defaults, all five planning sources and all three planning sinks are unchanged.
- No other deviation: the four product files, `FakePulseSimpleNative.cs`, `PactlProcessTests.cs`, `PulseSimpleCaptureTests.cs`, `PulseSimpleCaptureFactoryTests.cs`, `PulseSimpleCaptureIntegrationTests.cs` and `IntegrationCollectionTests.cs` are byte-identical to the Contract Guardrail (checked by extracting the fences and diffing); `PactlDeviceCatalogTests.cs` is byte-identical to its fence too (the P1 Contract Guardrail block itself carries the authorized `combined.monitor` line).
- Architecture: no amendment. The implementation matches §5.2/§5.3 (thread affinity, fragment size, monitor-source ids, failure message), so the document was not edited; this note records the check.
- Docs updated: `CLAUDE.md` (Linux-test bullet with the five classes and exact counts, fixtures pointer, reflection I1, Platform.Linux contents, Linux audio path), `docs/planning/epics-linux-build.md` (2-4 delivered outcomes and the 3-1 hand-off), `docs/implementation/sprint-status.yaml` (2-4 → `review`; 2-3 closure lines preserved). `README.md`, `build.ps1`, `.github/`, `global.json`, `.gitignore` untouched; the forbidden-path diff stat is empty.
- Guard checks: all 40 live mutants (G01–G41 without G16) were killed; G16 stays retired (OQ1); G41 is killed by the reflection I1 with the exact expected message. Each mutant ran on `/tmp/opencode/2-4-guards/repo` (copy without bin/obj/.git, real audio server) with `dotnet build ... --no-incremental` + `dotnet test --filter-class <named class>`, each under `timeout 900`; the unmutated copy then passed the whole Linux test project 142/142, 0 skipped.
- Harness error (self-corrected, no product effect): the first G41 run pointed at `IntegrationCollectionTests.cs` and stopped with `G41: occurrence 1 absent, count 0` before mutating anything; re-running against `PulseSimpleCaptureIntegrationTests.cs` produced the kill. Logged in the global error log.
- No product or test defect was found during development; no other error-log entries.
- Windows smoke: not applicable — no file under `src/MyScreenRecorder/`, `src/MyScreenRecorder.Core/`, `tests/MyScreenRecorder.Core.Tests/`, `src/MyScreenRecorder.Linux/`, `MyScreenRecorder.sln`, `.github/`, `build.ps1` or `README.md` changed (empty `git diff --stat`), and the user deferred Windows work; the story therefore needs no Windows run.
- Linux smoke L1–L13: not reachable before 3-1; the Integration theory is the automated AC3 on the dev machine (it ran, not skipped).
- Nothing is staged, committed, pushed or opened as a PR; no attribution text was added anywhere.

### Review Findings

**Pre-handover review** (fresh subagent, four lenses: members/premises/edges/state binding, 2026-12-04; probes in its own copy: Debug/Release 0/0, Linux 142/142 live incl. both H cases, solution 431/431, boundaries and leftovers clean): **no product-code defect.** Findings and outcomes: (1) doc defect fixed — three sentences claimed `MmDeviceCatalog` carries the same `LastError` semantics; it has none (Windows' failure surface is `AudioEngine.LastError`) — reworded in the catalog entry, the reference map and Previous Story Intelligence; (2) doc defect fixed — the `fragsize` arithmetic (3840 B = 480 frames × 8 B = 10 ms, not 20 ms); the story entry and architecture §5.2 corrected with a dated note; (3) designed residual recorded — a `Stop` issued only from a `DataAvailable` handler leaves `_thread` set, so a later `Start` throws "already started" although the thread is dead (probed); unreachable from the Core chain (`AudioSource` never stops from its handler); recorded in Trap 4 and the 3-1 hand-off; (4) hand-off overstatement fixed — the per-`Open` membership catches a removal only up to the `Open` snapshot; a device removed after `Open` but before `Start` still records the default (Trap 1 re-probed) — the epics sentence narrowed and the residual noted. Observations without action: case-sensitive `device.class` compare (real `pactl` emits lowercase only); `factory.Open(null/"")` unreachable from Core (guarded upstream); all catalog failures collapse into one message (AC5's design); no `pactl` timeout (consistent with 2-3's OQ3; 3-1 owns caching/threading). Unverifiable: the rendered skip-reason strings in the MTP console (the predicates were verified live; a TRX/display-capable runner would decide) and a full G01–G41 re-run (G27 was spot-checked killed for the guard's reason; the recorded logs stand).

**Doc claims check** (fresh subagent, 451 listed items, 2026-12-04; probes in its own copy): all 11 Contract Guardrail fences byte-identical to the working tree; every re-measured claim agrees (431, 129+13, 302, Debug+Release 0/0, 13 Integration enumerated, both H cases live ~3.5 s, the NULL-attr 2.0 s first-read probe, the 12/20-byte ABI against the live library, the silent-connect trap); the affected-documents pass found no falsified statement in README.md, build.ps1, `.github/` or the tracker, and the 2-3 closure diff is two additions. Fixes applied: (1) the 2026-11-30 entry's fixture sizes were stale (the committed files are 15 128 / 8 576 after the 2026-12-04 regeneration) — corrected with a pointer to the regeneration entry; (2) AC3's skip fires when either list query fails, not only both; (3) the P4 row now lists the missing-`device.class` source case; (4) the deviation note now says `PactlDeviceCatalogTests.cs` is byte-identical to its fence (the P1 block itself carries the `combined.monitor` line); (5) the "once once" typo fixed. Unverifiable: the dead-server response facts (`pa_simple_new` error 6, `pactl` exit 1 with "Connection failure") — the deciding probe is briefly stopping the live server, deliberately not done; the code paths are covered by C7/P5/P6.

- Guard survivors: **none**. G16 is retired by the user's OQ1 decision (the reference has no `RunProcess` catch; do not reintroduce it); G41 is killed after the reflection redesign (`Assert.All() Failure: 1 out of 4 items in the collection did not pass.`).
- Guard-check table (all on the copy; the killing-test cell names the class and the first failing test, and the mutation is the story's row):

| # | Mutation | Killing test | Actual failure |
|---|---|---|---|
| G01 | ParseInputs: class check dropped | PactlDeviceCatalogTests.A_single_incomplete_entry_is_omitted_without_a_catalog_error(kind: "sink-monitor") | Assert.Single() Failure: The collection contained 2 items |
| G02 | ParseInputs: monitor_source check dropped | PactlDeviceCatalogTests.Inputs_require_a_nonmonitor_class_and_an_empty_monitor_source(deviceClass: "sound", monitorSource: "sink-name", expected: 0) | Assert.Equal() Failure: Values differ |
| G03 | ParseOutputs: id = name + ".monitor" | PactlDeviceCatalogTests.Output_id_is_the_sink_monitor_source_not_a_computed_suffix | Assert.Equal() Failure: Values differ |
| G04 | ParseInputs entry catch rethrows | PactlDeviceCatalogTests.A_single_incomplete_entry_is_omitted_without_a_catalog_error(kind: "source-name") | Assert.Single() Failure: The collection was empty |
| G05 | ParseSinks entry catch rethrows | PactlDeviceCatalogTests.A_single_incomplete_entry_is_omitted_without_a_catalog_error(kind: "sink-monitor") | Assert.Single() Failure: The collection was empty |
| G06 | ReadList catch rethrows | PactlDeviceCatalogTests.A_later_success_does_not_hide_an_earlier_catalog_failure | Xunit.MicrosoftTestingPlatform.XunitException: System.Text.Json.JsonReaderException : Expected depth to be zero at th... |
| G07 | ReadList exit code unchecked | PactlDeviceCatalogTests.A_failed_list_query_is_empty_and_sets_the_exact_error(kind: "exit") | Assert.Empty() Failure: Collection was not empty |
| G08 | ReadDefault Trim dropped | PactlDeviceCatalogTests.Failed_or_inconsistent_defaults_are_null_and_set_the_exact_error(kind: "input-empty") | Assert.Null() Failure: Value is not null |
| G09 | ReadDefault exit code unchecked | PactlDeviceCatalogTests.Failed_or_inconsistent_defaults_are_null_and_set_the_exact_error(kind: "input-exit") | Assert.Null() Failure: Value is not null |
| G10 | DefaultOutputId returns the sink name | PactlDeviceCatalogTests.Failed_or_inconsistent_defaults_are_null_and_set_the_exact_error(kind: "output-case") | Assert.Null() Failure: Value is not null |
| G11 | DefaultOutputId list exit unchecked | PactlDeviceCatalogTests.Failed_or_inconsistent_defaults_are_null_and_set_the_exact_error(kind: "output-list-exit") | Assert.Null() Failure: Value is not null |
| G12 | FindMonitor name filter dropped | PactlDeviceCatalogTests.Failed_or_inconsistent_defaults_are_null_and_set_the_exact_error(kind: "output-case") | Assert.Null() Failure: Value is not null |
| G13 | DefaultOutputId null-id Fail dropped | PactlDeviceCatalogTests.Failed_or_inconsistent_defaults_are_null_and_set_the_exact_error(kind: "output-case") | Assert.Equal() Failure: Strings differ |
| G14 | ReadList clears LastError | PactlDeviceCatalogTests.A_later_success_does_not_hide_an_earlier_catalog_failure | Assert.Equal() Failure: Strings differ |
| G15 | RunProcess LC_ALL removed | PactlProcessTests.Real_process_uses_json_list_sources_and_C_locale | Assert.Equal() Failure: Collections differ at index 0 |
| G17 | RunProcess stdout not redirected | PactlProcessTests.Real_process_uses_json_list_sources_and_C_locale | Assert.Null() Failure: Value is not null |
| G18 | Factory membership check disabled | PulseSimpleCaptureFactoryTests.Membership_is_checked_again_on_every_open | Assert.Throws() Failure: No exception was thrown |
| G19 | Factory checks Inputs only | PulseSimpleCaptureFactoryTests.Loopback_is_ignored_and_both_catalog_id_kinds_open_without_starting(id: "sink.monitor", loopback: True) | Xunit.MicrosoftTestingPlatform.XunitException: System.InvalidOperationException : Unknown PulseAudio device id: sink.... |
| G20 | WaveFormat 44100 | PulseSimpleCaptureTests.Format_is_float32_48khz_stereo | Assert.Equal() Failure: Values differ |
| G21 | spec rate 44100 | PulseSimpleCaptureTests.Capture_uses_record_spec_and_fragment_on_one_native_thread | Assert.Equal() Failure: Values differ |
| G22 | FragmentBytes 7680 | PulseSimpleCaptureTests.Capture_uses_record_spec_and_fragment_on_one_native_thread | Assert.Equal() Failure: Values differ |
| G23 | StreamRecord 1 | PulseSimpleCaptureTests.Capture_uses_record_spec_and_fragment_on_one_native_thread | Assert.Equal() Failure: Values differ |
| G24 | Start ignores the open error | PulseSimpleCaptureTests.Open_failure_has_an_exact_error_and_never_reads_or_frees | Assert.Throws() Failure: No exception was thrown |
| G25 | Free on a pool thread | PulseSimpleCaptureTests.Capture_uses_record_spec_and_fragment_on_one_native_thread | Assert.Equal() Failure: Values differ |
| G26 | read failure check dropped | PulseSimpleCaptureTests.Read_failure_frees_and_raises_stopped_once | Xunit.MicrosoftTestingPlatform.XunitException: System.TimeoutException : The operation has timed out. |
| G27 | running check dropped | PulseSimpleCaptureTests.Stop_requested_during_a_read_suppresses_that_buffer | Assert.Equal() Failure: Values differ |
| G28 | second-start check dropped | PulseSimpleCaptureTests.Second_start_while_running_throws | Assert.Throws() Failure: No exception was thrown |
| G29 | _disposed not set | PulseSimpleCaptureTests.Dispose_stops_clears_events_and_rejects_start | Assert.Throws() Failure: No exception was thrown |
| G30 | DataAvailable not cleared | PulseSimpleCaptureTests.Dispose_stops_clears_events_and_rejects_start | Assert.Null() Failure: Value is not null |
| G31 | Stopped not cleared | PulseSimpleCaptureTests.Dispose_stops_clears_events_and_rejects_start | Assert.Null() Failure: Value is not null |
| G32 | null-stream guard dropped | PulseSimpleCaptureTests.Read_failure_frees_and_raises_stopped_once | Assert.Equal() Failure: Values differ |
| G33 | Stopped not invoked | PulseSimpleCaptureTests.Read_failure_frees_and_raises_stopped_once | Xunit.MicrosoftTestingPlatform.XunitException: System.TimeoutException : The operation has timed out. |
| G34 | Capture catch rethrows after completion | (test host crashed) | Unhandled exception in the test process; exit code 134, `error: 1` |
| G35 | Stopped catch rethrows | (test host crashed) | Unhandled exception in the test process; exit code 134, `error: 1` |
| G36 | Stop leaves _thread set | PulseSimpleCaptureTests.Stop_is_idempotent_and_a_capture_can_restart | Xunit.MicrosoftTestingPlatform.XunitException: System.InvalidOperationException : PulseAudio capture is already started. |
| G37 | Start error path leaves _thread set | PulseSimpleCaptureTests.Open_failure_has_an_exact_error_and_never_reads_or_frees | Xunit.MicrosoftTestingPlatform.XunitException: System.InvalidOperationException : PulseAudio capture is already started. |
| G38 | library name without .0 | PulseSimpleCaptureIntegrationTests.AC3_default_source_and_sink_monitor_deliver_float32_48khz_stereo_within_100ms(loopback: False) | Xunit.MicrosoftTestingPlatform.XunitException: System.DllNotFoundException : Unable to load shared library 'libpulse-... |
| G39 | PaSampleSpec Pack = 1 | PulseSimpleCaptureTests.Native_struct_layout_matches_the_pulse_c_abi | Assert.Equal() Failure: Values differ |
| G40 | RequiredString empty check dropped | PactlDeviceCatalogTests.A_single_incomplete_entry_is_omitted_without_a_catalog_error(kind: "sink-empty-monitor") | Assert.Single() Failure: The collection contained 2 items |
| G41 | [Collection] removed from an Integration class | IntegrationCollectionTests.Real_time_integration_classes_share_a_nonparallel_collection | Assert.All() Failure: 1 out of 4 items in the collection did not pass. |

- `doc-claims-check` and `pre-handover-review` (four lenses: members, premises, edges, state binding) are **not run by this implementation step**; the orchestrator runs them on this diff after the report and records each finding with an outcome here.
- Epic §3 DoD walk: (1) AC1–AC7 pass with the evidence above — AC1 the fixture test, AC2 the factory tests, AC3 the 2-case Integration theory (run, 0 skipped), AC4 the 13 capture tests, AC5 the 25 catalog tests, AC6 the 2 process tests, AC7 the counts/boundaries below; (2) Debug build 0 errors, no new warnings; (3) solution 431/0/0 three times, Linux 142/0/0 three times with 0 skipped, Integration 13/0/0; (4) every guard mutant failed for its guard's reason (table; G34/G35 crash the test process with exit 134, which the story counts as killed); (5) comments: only the `PulseSimpleNative` docstring is added (plus the pre-existing YAML `# generated:` line whose date changed — not a new comment); (6) `CLAUDE.md` and the epics doc updated, architecture not amended because nothing departed from §5.2/§5.3; (7) Windows smoke not applicable (empty forbidden-path diff, user-deferred); (8) Linux smoke not applicable before 3-1, AC3 automated; (9) nothing committed/pushed.
- AC7 counts and boundaries: Debug and Release `--no-incremental` 0/0; solution non-Integration 431 three times (0 failed, 0 skipped); Linux project 142 three times (0 skipped, 13 Integration included); Integration-only 13; Core alone 302; `git diff --stat -- src/MyScreenRecorder src/MyScreenRecorder.Core tests/MyScreenRecorder.Core.Tests src/MyScreenRecorder.Linux .github build.ps1 README.md` empty; no new project and no solution change.

### File List

CREATED:
- `src/MyScreenRecorder.Platform.Linux/PulseSimpleNative.cs`
- `src/MyScreenRecorder.Platform.Linux/PulseSimpleCapture.cs`
- `src/MyScreenRecorder.Platform.Linux/PulseSimpleCaptureFactory.cs`
- `src/MyScreenRecorder.Platform.Linux/PactlDeviceCatalog.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/FakePulseSimpleNative.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PactlDeviceCatalogTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PactlProcessTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PulseSimpleCaptureTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PulseSimpleCaptureFactoryTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/PulseSimpleCaptureIntegrationTests.cs`
- `tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures/pactl-sources.json` (15 128 bytes)
- `tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures/pactl-sinks.json` (8 576 bytes)
- `tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures/default-source.txt` (56 bytes)
- `tests/MyScreenRecorder.Platform.Linux.Tests/Fixtures/default-sink.txt` (62 bytes)

UPDATED:
- `tests/MyScreenRecorder.Platform.Linux.Tests/IntegrationCollectionTests.cs` (reflection enumeration)
- `CLAUDE.md`
- `docs/planning/epics-linux-build.md`
- `docs/implementation/sprint-status.yaml` — final line `  2-4-pulseaudio-capture: review                  # Linux; no Core change, no Windows smoke needed; needs 1-3, 2-1` (the 2-3 `done` line and its comment are the pre-existing 2-3 closure edit, preserved)
- `docs/implementation/2-4-pulseaudio-capture.md` — story file: Status `review`, AC1/P1/Contract Guardrail fixture update, 2026-12-04 Decision Record + Change Log entries, task ticks, this record.

## Change Log

- 2026-11-30: Story created ready-for-dev with blocking OQ1. Epic AC1–AC3 retained and sharpened: AC1 adds the committed fixtures and the exact lists/defaults/call order; AC2 adds the exact message and the per-open membership; AC3 adds the exact prerequisites, skip texts, measurements and assertions. AC4–AC7 added for capture semantics/native ABI, catalog failure modes, the pactl process contract and files/build/counts/boundaries. The live server was probed (PulseAudio on PipeWire 1.0.5, pactl 16.1, BEHRINGER defaults, 17–21 ms first data, the silent-connect trap, the 12/20-byte ABI). The reference implementation and all tests were verified in `/tmp/opencode/2-4-planning/repo`: Debug and Release 0/0, solution non-Integration 431, Linux 142 including 13 Integration, 0 skipped; G01–G41 driver complete (39 killed; G16 retired with OQ1; G41 killed after the reflection I1 redesign, re-verified). No repository file was edited.
- 2026-11-30: Open Question OQ1 answered by the user (the recommendation): the untestable `RunProcess` catch stays deleted — every caller already catches and yields the same empty/null result plus `LastError`, so no input distinguishes the guard. The Open Questions section is removed; the OQ1 Decision Record entry is a user decision.
- 2026-12-04: Implementation started on `feat/linux-2-4-pulseaudio-capture` (from `origin/main` 8b2626d, PR #8 / 2-3 merged). The four fixtures were regenerated from the live server because it now carries the runtime `combined` null sink (Task 2 device check; user decision in the Decision Record): sizes 15 128 / 8 576 / 56 / 62 bytes, and AC1's `Outputs()` list gained `combined.monitor` ("Combined"). Red step: 9 × `CS0246`. Green: Linux non-Integration 129, Linux project 142 (13 Integration, 0 skipped), solution non-Integration 431.
- 2026-12-04: Implementation verified on `feat/linux-2-4-pulseaudio-capture`: all 40 live guard mutants killed (G16 retired by OQ1; G41 killed after the redesign); Debug and Release `--no-incremental` 0/0; solution non-Integration 431/0/0 three times; Linux project 142/0/0 three times (0 skipped); Integration-only 13; Core 302; forbidden-path diff empty; docs updated; Status `review`. The only deviation is the fixture regeneration recorded in the 2026-12-04 Decision Record entry.
- 2026-12-04: Orchestrator review cycle: pre-handover (four lenses) and doc-claims check found no code defect; nine documentation corrections applied (the `MmDeviceCatalog`/`LastError` wording in three places, the `fragsize` arithmetic in this story and in architecture §5.2 with a dated note, the stale fixture sizes in the 2026-11-30 entry, "either list query" in AC3, the P4 row's missing-`device.class` case, the deviation note's byte-identical statement, the "once once" typo, and the narrowed 3-1 membership hand-off in the epics), the handler-stop restart residual recorded in Trap 4 and the 3-1 hand-off, and both reviews' outcomes recorded in Review Findings. Status stays `review` until the PR merges.
- 2026-12-04: Status done: PR #9 merged into `main` (`dbd0c2b`); Epic 2 is complete (4/4 stories).
