# Story 4.1: build.sh and tarball

Status: done

## Story

As a Linux user on X11,
I want to unpack the recorder and run it with the matching ffmpeg,
so that I can record video and audio without installing .NET or finding a compatible system ffmpeg.

<!-- Track: Build — Covers: NFR5, D2, D6 — Also covers: FR5 — Preserves: FR1, FR2, FR3, FR9, NFR1, NFR4 — Tests: D10 — Linux smoke: L1, L3 on the extracted package — Needs: 3-1 -->

## Decision Record

- 2026-12-28 — Use the month-end archive already selected for 2-2. Its release metadata matches the recorded SHA-256. Keep a single pin in `build.sh` and fetch and verify the archive on each build. This costs a download on repeat builds and removes the need to trust a mutable tools directory or maintain cache state.
- 2026-12-28 — Keep the Linux project’s existing font link and external ffmpeg copy. Put the FFmpeg source pointers in the packaged `README.md`. Name the accompanying license `LICENSE-ffmpeg.txt` to identify its owner.
- 2026-12-28 — Use the solution’s non-integration test command in the script so a build can run without a desktop. Reserve hardware checks for the dev machine. Release automation belongs to 4-2.
- 2026-12-28 — During L1 the user observed that the preview stayed on the previous monitor until ALL was selected. The user approved extending this branch beyond the original build-only scope to fix the Linux preview, add a regression test, rebuild and repeat acceptance. Keep the 3-4 REC transition and the ffmpeg arguments unchanged.

## Acceptance Criteria

1. **Build a self-contained Linux x64 package.**
   **Given** a clean checkout on a Linux x64 build host with the prerequisites below,
   **when** the developer runs `./build.sh` from the repository root,
   **then** the command succeeds, installs the verified `tools/linux/ffmpeg` and `tools/linux/ffprobe`, runs the non-integration tests and publishes the Linux app.
   **And** `dist/MyScreenRecorder-linux-x64.tar.gz` extracts directly to the four regular files listed below. Both executables have mode `0755`. The bundled ffmpeg matches the verified tool. The README explains how to run it and identifies the corresponding FFmpeg source.

2. **Reject a tampered download.**
   **Given** a completed archive download whose SHA-256 differs from the pinned value, including on a machine with tools from a prior build,
   **when** `./build.sh` checks the archive,
   **then** it names the checksum failure on stderr and exits nonzero before extraction, tool replacement or `dotnet publish`.
   **And** it creates no new tarball, leaves any previous successful tarball unchanged and reports no success.

3. **Record from the extracted package.**
   **Given** the AC1 archive extracted into an empty directory outside the checkout on the reference X11 desktop with working audio,
   **when** the user starts the extracted `./MyScreenRecorder` and performs L1 and L3,
   **then** the expected sources and `READY` appear and the saved MP4 plays with both claps audible and the required audio duration. Confirm that recording used the extracted ffmpeg.

4. **Refresh every preview frame (FR5, approved during L1).**
   **Given** distinct content on monitors that produce the same preview dimensions,
   **when** the user switches SOURCE between those monitors,
   **then** the visible preview follows each selection without first visiting ALL.
   **And** it shows subsequent content changes on the selected monitor and still refreshes across ALL and back.

## Tasks / Subtasks

- [x] Task 1 — Establish the inputs and failure test (AC: 1, 2)
  - [x] Recheck the branch baseline against `docs/implementation/sprint-status.yaml` and the pin below against 2-2 Task 1. Inspect the verified archive’s three required members before relying on their paths.
  - [x] Create `tests/build-linux.sh` with the isolated tamper case below. Run it against a disposable copy of `build.sh` when the download path exists. Verify it detects a missing checksum guard for the intended reason.
- [x] Task 2 — Acquire the verified tools (AC: 1, 2)
  - [x] Create executable `build.sh` at the repository root. Resolve paths from its own directory, quote them and use a private temporary directory with cleanup on exit. Download the pinned asset over HTTPS with redirect and HTTP-error handling. Compare the archive to the hardcoded digest before extracting anything.
  - [x] In `build.sh`, extract only the two binaries and the license into clean staging. Require all three to be nonempty regular files. Refresh both executables under `tools/linux/` from that verified input. Ensure stale tools cannot bypass the check.
  - [x] Reuse `src/MyScreenRecorder/Assets/PressStart2P-Regular.ttf`. If absent, follow the download URL in `build.ps1`, placing a complete download at that path. On download failure warn, discard the partial download and allow the Linux app to use its default font.
- [x] Task 3 — Test, publish and pack (AC: 1, 2, 3)
  - [x] In `build.sh` run the test and publish commands below in order. Start from fresh publish output and expose the resulting app and its verified sibling ffmpeg under `dist/linux/`. Compare the published ffmpeg with the newly installed one.
  - [x] In `build.sh` assemble just the specified payload with explicit modes. Finish the archive in a temporary path on the destination filesystem, then replace the named archive. Fail on any required step and print the built path only after success. Preserve unrelated files under `dist/`.
- [x] Task 4 — Make the package usable (AC: 1, 3)
  - [x] Update `README.md` before producing the acceptance archive. Add the build, extraction, startup, dependencies and source information below. Scope existing download, release and Windows paths to Windows. Keep the current Windows commands intact.
  - [x] Update `CLAUDE.md` project, commands and Linux test setup. Replace the manual tool placement guidance with `./build.sh` and distinguish test-only ffprobe from the shipped ffmpeg.
- [x] Task 5 — Correct the preview and verify the deliverable (AC: 1, 2, 3, 4)
  - [x] Extend the X11 preview check in `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs` to assert rendered pixels. Demonstrate the failure before correcting `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` and rerun with the fix.
  - [x] Rebuild and verify MON 1 → MON 2 → MON 3 → ALL → MON 1 and a content change on the same monitor in the extracted build.
  - [x] Run `tests/build-linux.sh`, the clean and repeat builds, and the archive checks below. Record the extracted binary paths, modes, hashes and license comparison. Confirm the previous package survives a failed rebuild.
  - [x] Complete the project checks and run L1 and L3 from the same extracted package. Record observations in `docs/implementation/4-1-build-sh-and-tarball.md`. Keep `docs/implementation/sprint-status.yaml` synchronized with the actual stage.

## Dev Notes

### Read first (in this order)

1. Read 4-1 and L1/L3 in `docs/planning/epics-linux-build.md`, then D2, D6, D10 and §§5.10, 5.13 in `docs/planning/linux-build-architecture.md`.
2. Compare 2-2 Task 1 with `build.ps1`, `global.json`, the Linux project items below and `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs`.
3. Check the 3-4 smoke prerequisites and `CLAUDE.md` before starting an installed copy.

### Build inputs

Use Linux x64, Bash, .NET 10 SDK, curl, GNU tar with xz and gzip, coreutils including `sha256sum`, and the repository’s Linux test prerequisites including util-linux `setpriv --pdeathsig` and `/bin/sh`. A clean build needs access to NuGet, the pinned asset and, only if the tracked font is absent, its fallback download. The app targets `net10.0` and `linux-x64` with Avalonia 12.1.4. Keep the existing Microsoft Testing Platform runner.

| Input | Value |
|---|---|
| Release | [autobuild-2026-10-31-12-59](https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/tag/autobuild-2026-10-31-12-59) |
| Asset | [ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz](https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/autobuild-2026-10-31-12-59/ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0.tar.xz) |
| Archive SHA-256 | `73e29a56974ae5a651133a04584c7483b21afe941e17dc91d79814a758b608d3` |
| Members under the asset name without `.tar.xz` | `bin/ffmpeg`, `bin/ffprobe`, `LICENSE.txt` |
| Source references for the README | The build release above, FFmpeg base tag [n9.0.2](https://github.com/FFmpeg/FFmpeg/tree/n9.0.2) and exact [revision 7adfbe40dc](https://github.com/FFmpeg/FFmpeg/commit/7adfbe40dcde598f93a6963d2f7b22cd75202ccc) |

### Contract Guardrail

The Linux project already has these items in `src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj`.

```xml
    <AvaloniaResource Include="..\MyScreenRecorder\Assets\PressStart2P-Regular.ttf" Link="Assets\Fonts\PressStart2P-Regular.ttf" Condition="Exists('..\MyScreenRecorder\Assets\PressStart2P-Regular.ttf')" />
    <None Include="..\..\tools\linux\ffmpeg" Link="ffmpeg" CopyToOutputDirectory="PreserveNewest" ExcludeFromSingleFile="true" Condition="Exists('..\..\tools\linux\ffmpeg')" />
```

Place the tools and any optional font before the test and publish invocations evaluate those conditions. Keep the current locator and project items. Use these commands at the root. A fresh private directory may stand in for the final `-o` path while staging the published files.

```bash
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
dotnet publish src/MyScreenRecorder.Linux -c Release -r linux-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -o dist/linux
```

| Archive root entry | Mode | Content |
|---|---|---|
| `MyScreenRecorder` | `0755` | Self-contained Linux x64 app |
| `ffmpeg` | `0755` | External executable from the verified release |
| `README.md` | `0644` | Repository README with Linux instructions and source links |
| `LICENSE-ffmpeg.txt` | `0644` | Unmodified FFmpeg GPLv3 license from the verified archive |

### ⚠️ Trap 1 — A previously installed tool can hide a broken download

The Windows script skips an existing executable. Linux NFR5 requires the pinned archive check even on repeat builds. Do not fetch a mutable checksum at build time or switch to `latest` or a PATH executable on failure. If the pin, digest or required members differ, stop and report the discrepancy. Never run unverified tools.

### ⚠️ Trap 2 — The publish folder can contain unrelated output

`PreserveNewest` and an old publish directory can leave a stale ffmpeg. Use clean staging and compare bytes. Archive only the listed files, excluding ffprobe, debug symbols, test hosts and any unrelated output. Do not clear the shared `dist/` or reuse an interrupted run’s temporary directory. If the real self-contained publish needs another file to start, report the discrepancy before changing the layout.

### ⚠️ Trap 3 — A working desktop can mask a broken package

The Linux locator prefers the executable directory and can fall back to PATH. For smoke, put a failing, invocation-logging `ffmpeg` stub first on PATH and keep the normal system utilities available. Check the actual recorder child executable during REC. The shell shim may be the immediate child. A successful launch alone cannot establish that the package records with its own binary.

### README contract

- Document `./build.sh`, the local archive location, extraction into an empty directory, `./MyScreenRecorder` and keeping its sibling `ffmpeg` in place. Include the release and source references above. Describe the existing Windows download separately. Do not advertise a published Linux asset in 4-1.
- Separate build prerequisites from runtime dependencies. List x86-64 Linux, the documented glibc ≥ 2.28 baseline, Xorg/X11, libX11, libxcb and fontconfig. Explain unsupported Wayland and the missing-`DISPLAY` exit. Mention one running instance per effective user in a Linux network namespace.
- Explain that recording and live preview need `setpriv` with `--pdeathsig` and `/bin/sh`. The monitor badges and REGION borders need libXext and SHAPE input support ≥ 1.1. When indicators are unavailable and the desktop is confirmed clear, the warning allows otherwise eligible REC. Uncertain removal blocks starting a recording.
- List PulseAudio or PipeWire with PulseAudio compatibility, `libpulse-simple.so.0` and JSON-capable `pactl` for audio, and `xdg-open` for OPEN. Explain the Linux settings directory and the Videos folder using `AppPaths`, including the usual `~/.config/MyScreenRecorder/settings.json` and `~/Videos/MyScreenRecorder` paths.

### File Structure Requirements

| Action | Paths |
|---|---|
| Create | `build.sh` (executable), `tests/build-linux.sh` (Bash checks) |
| Update for preview and build | `src/MyScreenRecorder.Linux/MainWindow.axaml.cs`, `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs`, `docs/planning/linux-build-architecture.md` §§5.7, 5.10 and 5.13 |
| Update | `README.md`, `CLAUDE.md`, `docs/implementation/4-1-build-sh-and-tarball.md`, `docs/implementation/sprint-status.yaml` |
| Generate locally, keep ignored | `tools/linux/ffmpeg`, `tools/linux/ffprobe`, `dist/linux/`, `dist/MyScreenRecorder-linux-x64.tar.gz` |

### Testing Requirements

#### Build and failure cases

- Run `bash -n build.sh`, `bash -n tests/build-linux.sh` and `bash tests/build-linux.sh`. Keep the shell checks offline with a private directory, a copy of the script, local fixtures and command stand-ins on PATH. No production URL override or new test framework is needed.
- **AC2** — Have a successful download stub return a valid local tar.xz with a different digest. Use real SHA-256 verification. Record extraction and publish attempts. Run with prior tools and an earlier tarball containing identifiable bytes. Require the checksum diagnostic, nonzero exit, no extraction or publish attempt and unchanged files. A transport error or an invalid tar stream alone cannot prove this guard.
- **AC1 failure paths** — Exercise failed download, test, publish and archive creation with isolated stand-ins. Verify each failure reaches its intended stage, prevents later steps and leaves the previous archive intact. For post-verification cases, substitute the fixture digest only in the private script copy. Exercise missing font plus failed font download separately. Expect a warning, no partial font and continued build. For every new negative test remove the relevant guard in a private copy and show that the test fails for the intended reason, then restore and rerun.
- **AC1 real package** — Start in a clean source snapshot that includes the candidate scripts with their intended modes and no ignored outputs. Run `./build.sh` with the original pin. Repeat with a stale file under `dist/linux/`, a distinguishable pre-existing tool and a restrictive umask. Check the refreshed tools and absence of extra archive entries. Inspect `tar -tvzf dist/MyScreenRecorder-linux-x64.tar.gz`, extract into a fresh directory preserving archive permissions, and verify exact entry names, types, modes and contents. Compare the app with its published copy and the tools and license with the verified input. Record the archive SHA-256.

#### Extracted Linux smoke (AC3)

Run on the reference X11 desktop with real microphone input, separately from integration tests. Ensure the recorder instance address is free. Never close another user process. Start the extracted app directly in a fresh profile with pre-created writable HOME and XDG config directories, preserving access to X11 and the audio server. Keep the session’s runtime directory available. Use a disposable output location and retain the evidence for the tested archive.

| Check | Action and required result |
|---|---|
| L1 | Launch the extracted app and cycle SOURCE. Confirm `READY`, `MON 1 1920x1080`, `MON 2 2560x1440`, `MON 3 1920x1080` and `ALL 6400x1440` on the reference layout. |
| L3 | Select a monitor, working microphone and AAC. REC 5 s with a clap in the last second → PAUSE 3 s → RESUME 5 s with a clap in the last second → STOP. Confirm `SAVED: REC_*.mp4` in `~/Videos/MyScreenRecorder` on the reference profile. Play it and hear both claps. Verify audio duration ≥ video duration − 0.8 s. |
| Package identity | Confirm the recorder’s segment writer used the extracted ffmpeg path during L3 and the PATH stub logged no calls. Record the observed paths and both stream durations. |

Use the build host’s `tools/linux/ffprobe -v error -show_entries stream=codec_type,duration -of json` followed by the actual saved MP4 path. Compare audio and video streams individually. A container duration or visual inspection cannot establish the bound. If a device, the layout or audible confirmation is unavailable, record the missing evidence and keep AC3 open.

#### Definition of Done

Walk §3 of the epic in the Dev Agent Record. Run `dotnet build MyScreenRecorder.sln -c Debug` with no new warnings and the non-integration command above. Run `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` separately on the dev machine with the real tools. Report failures or skips and preserve the existing timing thresholds. Record AC evidence, negative checks, D7 comment review, documentation changes and L1/L3. The scope remains Linux-only and has no Windows smoke designation. No commit, push or PR without explicit authorization.

### Previous Story Intelligence

- This is the first story in Epic 4. The Epic 2 retrospective assigns the manual tools setup to 4-1. Compare `64f6cef` (launcher), `9194c4d` (Linux ffmpeg) and `fd872ad` (Linux window). The tracked pixel font already exists in the source tree.
- PR #13 merged as `0ba3920`. Changing HOME, XDG profile or DISPLAY does not isolate a competing recorder. The default microphone timing check failed on the PR and on its base. Preserve the threshold and verify the actual saved audio independently.

### Out of scope

Limit runtime changes to AC4. Leave project references, Windows packaging, installers and `.github/workflows/release.yml` unchanged. The two-platform release, tag and Windows release smoke belong to 4-2 (FR10, D11). No tag or release is needed to verify 4-1.

### References

- [Source: `docs/planning/epics-linux-build.md` - §§1–3, §5 L1/L3, §6 stories 3-4, 4-1 and 4-2]
- [Source: `docs/planning/linux-build-architecture.md` - D2, D6, D10, D11 and §§5.8, 5.10, 5.13]
- [Source: `docs/implementation/2-2-linux-process-launcher.md` - Task 1] [Source: `docs/implementation/epic-2-retro-2026-12-04.md` - Action items and Lessons]
- [Source: `docs/implementation/3-4-x11-overlays.md` - Acceptance Criteria and Review Findings] [Source: `CLAUDE.md` - Commands and Architecture]
- [Source: `build.ps1` - font and publish steps] [Source: `src/MyScreenRecorder.Linux/MyScreenRecorder.Linux.csproj` - conditional resource and ffmpeg items]
- [Source: `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs` - ResolveCore] [Source: `src/MyScreenRecorder.Platform.Linux/LinuxFfmpeg.cs` - LocatorOptions] [Source: `src/MyScreenRecorder.Core/AppPaths.cs` - SettingsFile and OutputFolder]
- [Source: [upstream packaging](https://github.com/FFmpeg-Builds/FFmpeg-Builds/blob/autobuild-2026-10-31-12-59/build.sh#L68-L80) - license and archive root] [Source: [GPL variant](https://github.com/FFmpeg-Builds/FFmpeg-Builds/blob/autobuild-2026-10-31-12-59/variants/defaults-gpl.sh#L1-L6) - COPYING.GPLv3]

## Dev Agent Record

Baseline: `0ba39201937b664367952b5e7efa9a401c1ef579` on `timmy/linux-4-1-build-sh-and-tarball`. The branch includes PR #13 and matches the fetched `origin/main`.

### Agent Model Used

- Implementation and offline tests — gpt-6.1-terra. Independent review — gpt-6.1-sol.

### Debug Log References

- 2026-12-28 — Checked the 2-2 pin before extracting the release. SHA-256 matched. The archive contained regular files `bin/ffmpeg`, `bin/ffprobe` and `LICENSE.txt` under the expected directory. Both binaries matched the existing test tools. The license identifies GNU GPL version 3.
- Built with .NET SDK 10.0.403. `dotnet build MyScreenRecorder.sln -c Debug` reported `Build succeeded.` with no warnings or errors. The non-integration solution tests passed without DISPLAY in both the clean and repeat builds.
- AC1 — The clean source snapshot had no ignored tools or build output. The repeat run used `umask 077`, stale tools and stale published ffmpeg. It refreshed both tools and preserved unrelated files inside and outside `dist/linux/`. Both archives had exactly the four specified regular files and modes. The executable and bundled ffmpeg matched the published files. The license matched the upstream member.
- AC2 — `bash -n` passed on both scripts. `bash tests/build-linux.sh` passed with a default environment and with `umask 077` and spaces in the temporary path. A valid local tar.xz with a different digest failed before extraction. No test or publish command ran. The previous tools and archive were unchanged.
- `dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` ran the X11 and audio cases. The default microphone failed at `PulseSimpleCaptureIntegrationTests.cs:87` with `Actual: 1006` ms against `Range: (0 - 100)`. All other cases passed. The same issue was present on the mainline before 4-1. After the preview fix, the Debug solution build again passed with no warnings. In the full Linux suite the same microphone case measured 978 ms against the 100 ms limit. No tests were skipped and the X11 cases passed. The audio code and timing assertion are unchanged.
- Checked each negative case in an isolated copy. The expected assertion failed when skipping checksum or member validation, permitting a symlink member, ignoring a failed download, test, publish or tar command, removing either ffmpeg comparison, keeping a partial font, omitting the font warning, accepting a symlinked publish directory or reporting success early. The unmodified suite passed before and after the checks.

#### First archive and extracted launch before the preview fix

The initial workspace build printed `Built:` with the path to `dist/MyScreenRecorder-linux-x64.tar.gz`. The archive contains 109535808 bytes. Its SHA-256 is `cfb289533689992cac1e720f9d15db86212457580424d6fa3e49c71e83f18a41`. All entries are regular files at the extraction root.

| Path | Mode | SHA-256 |
|---|---|---|
| `./MyScreenRecorder` | `0755` | `b6eb9a8c35e0678e177d62e3d5ef325974536cee856701911c1645a7935ac798` |
| `./ffmpeg` | `0755` | `384742b75419584d065bbf372613f9f7e8ccf22525b421c16a2ee679a78ee748` |
| `./README.md` | `0644` | `add26bddd5725f984adf6fc176367516dd7eea7b9ead534eed4bb898ade576a8` |
| `./LICENSE-ffmpeg.txt` | `0644` | `8ceb4b9ee5adedde47b31e975c1d90c73ad27b6b165a1dcd80c7c545eb65b903` |

The extracted app matched `dist/linux/MyScreenRecorder`. The accompanying ffmpeg and license matched the verified upstream files. The test-only `tools/linux/ffprobe` matched `bin/ffprobe` with SHA-256 `ae9051af68f52e7ad5706b442577689c74c02da618ca1590caf1ac7199f2931c`.

A separate extraction with no dotnet on PATH and no DISPLAY returned exit 1 with the expected Xorg diagnostic. The host trace identified a self-contained app rooted in the extraction directory. The supplied ffmpeg listed the x11grab device and unix input protocol. On the X11 desktop the extracted application opened in a fresh profile with `READY` and `MON 1 1920x1080`. The preview process ran the adjacent ffmpeg.

#### Corrected package and preview

- The strengthened P3 test (`Preview_follows_source_stops_on_minimize_and_dies_on_normal_close`) observes the same pixel inside the app window on both targets. Before the fix it expected green (`0x00ff00`) for MON 2 and got the red MON 1 marker (`0xff0000`). After `ShowPreviewFrame` began requesting a repaint after each bitmap unlock, P3 passed, including minimize, restore and close.
- `./build.sh` ran without DISPLAY. The non-integration solution tests passed and the script printed `Built:` with the archive path. The replacement `dist/MyScreenRecorder-linux-x64.tar.gz` has 109536649 bytes and SHA-256 `c60c6ae6b37bf99e8d4c520073e80db783c68b79ab62a4ca4afdaa8dea25622b`. The extracted application matches `dist/linux/MyScreenRecorder` with SHA-256 `c2a308f95465039aa50a7011bdecb0b27e079aa77d986175eb6a7bddcc6ea598`. The four paths and modes and the hashes of the other three files match the table above.
- The replacement app ran with an empty PATH directory and no DISPLAY. Its host trace confirmed a self-contained application. It exited with code 1 and the expected missing-DISPLAY diagnostic. The bundled ffmpeg advertised `x11grab` and the `unix` input protocol.
- AC4 — In a separate X11 session, the original package showed red on MON 2 and MON 3 and missed a same-source content change. With the corrected package, sampled pixels followed red (MON 1) → green (MON 2) → blue (MON 3) → all three colors (ALL) → red (MON 1). Repainting MON 1 purple without touching SOURCE updated the preview in 0.493 s. Both comparisons sampled outside the recorder’s own image on MON 2.
- AC3 — The corrected executable started as `/tmp/msr41.dDWvvQqh/MyScreenRecorder-corrected/MyScreenRecorder` with a fresh profile on the reference X11 desktop. The initial display read `MON 1 1920x1080` and `READY`. The preview used `/tmp/msr41.dDWvvQqh/MyScreenRecorder-corrected/ffmpeg`.
- L1 and L3 on the reference desktop — The user confirmed that the preview updates and both claps are audible on playback. The desktop observer logged previews through MON 3. No saved MP4 was available in that temporary profile for inspection. After learning this, the user indicated no further manual repeat was necessary. The duration and segment checks below apply only to the separate recording from the same corrected package.
- Package verification — In isolated X11 with the reference layout the source labels were `MON 1 1920x1080`, `MON 2 2560x1440`, `MON 3 1920x1080` and `ALL 6400x1440`. After returning to MON 1, the app recorded a virtual PipeWire microphone with AAC 256K and SPEAKER set to NONE. The test sent one short signal near the end of each recording interval (5 s, pause 3 s, resume 5 s). For both `seg_000.mkv` and `seg_001.mkv`, the child executable was `/tmp/msr41.dDWvvQqh/MyScreenRecorder-corrected/ffmpeg`. The PATH stub was never invoked.
- The window displayed `SAVED: REC_2026-12-28_14-37-04.mp4`. For `/tmp/msr41.dDWvvQqh/run-prwn756w/Videos/MyScreenRecorder/REC_2026-12-28_14-37-04.mp4`, `tools/linux/ffprobe` measured H.264 1280×720 at 11.066000 s and AAC stereo at 10.674833 s. The audio was 0.391167 s shorter than video, within the 0.8 s allowance. Both streams decoded with `ffmpeg -xerror` and the two signal intervals started at 4.216 s and 9.788 s using a −40 dB silence threshold.

#### Epic §3 checklist

1. AC1, AC2 and AC4 passed. AC3 combines user confirmation with the independent package recording described above.
2. Debug solution build passed with no warnings.
3. Non-integration tests passed. The full Linux run reproduced the microphone timing failure above.
4. The isolated guard checks detected the intended failures.
5. D7 review found no new C# comments, platform interfaces or native wrappers. The shell directives select Bash.
6. README and CLAUDE describe the Linux build and runtime. Architecture §5.7 records when the image repaints.
7. Windows smoke belongs to 4-2. The Windows build and release workflow are unchanged.
8. L1 and L3 were confirmed by the user. The measured MP4 was recorded separately using a virtual microphone.
9. No commit, push or pull request was made for 4-1.

### Completion Notes List

- The script downloads the pinned archive on each run, checks it before extraction, and publishes only after the solution tests pass. The previous archive stays in place until the replacement is complete.
- The package contains the self-contained Linux app, the verified ffmpeg executable, the README and the upstream GPLv3 license. ffprobe stays in `tools/linux/` for local checks.
- The existing preview bitmap is reused and repainted after each write. No change was needed to ffmpeg arguments, REC clearing, process lifetime or Core.
- The full Linux suite still reports the pre-existing default microphone latency failure. The separate recording checks do not resolve that timing issue.

### Review Findings

- [x] [Review][Patch] Qualified the .NET runtime lookup as applying to Debug, clarified the independent Wayland and setpriv messages, and limited the historical preview claim to what the logs show.
- [x] [Review][Patch] The user reported a stale preview during L1. Isolated X11 runs reproduced it on the first package and in Debug before the fix. In P3, the MON 2 ffmpeg arguments already matched while the preview still showed the MON 1 marker. In the first package the visible pixels retained MON 1 on MON 2 and MON 3. ALL changed the thumbnail dimensions and refreshed the image. A color change on a single source also stayed invisible. Explicit repaint after unlocking fixed both cases. P3 and the extracted-package checks above cover the regression.
- [x] [Review][Patch] The first draft removed an entire publish directory. The script now installs only the named app and ffmpeg there. A repeat build preserved both unrelated sentinels.
- [x] [Review][Patch] Negated grep commands could fail silently under Bash errexit. The offline checks now compare observed stage sequences and explicitly reject any premature success message.
- [x] [Review][Patch] Valid-only fixtures missed removal of member checks and byte comparisons. Empty and symlinked members and mismatches in both installed and published ffmpeg now exercise these guards.

#### Agile QA · 2026-12-28

**CONCERNS** — The submitted archive and preview passed the package and isolated X11 checks. The review found two gaps in automated regression coverage. No new runtime defect or high-risk finding was confirmed. The microphone timing issue below predates 4-1.

Reviewed correctness, regressions, architecture, edge cases and test coverage against `0ba3920` plus the working changes in the File List. The submitted archive SHA-256 was `c60c6ae6b37bf99e8d4c520073e80db783c68b79ab62a4ca4afdaa8dea25622b`. Both build runs used a disposable source snapshot. The release workflow and Windows build were outside this Linux story.

| AC | Independent QA evidence | Result |
|---|---|---|
| AC1 | `./build.sh` succeeded without DISPLAY on a clean snapshot and again with stale tools, a newer stale published ffmpeg, unrelated files and `umask 077`. The two executable modes were 0755 and both documents were 0644. The app matched its publish output. The tools and license matched the verified BtbN archive. Unrelated files survived. With an empty PATH, the submitted and freshly built apps both loaded their bundled runtime and returned the expected exit 1 for missing DISPLAY. | Pass |
| AC2 | A successful download stub supplied a valid tar.xz with a different digest. The script reported a checksum error on stderr, exited 1 before tar or dotnet ran and preserved the existing archive, published files and tools. Bypassing the digest check in a private copy made the offline test fail. | Pass |
| AC3 | The user previously confirmed playback and both claps. QA checked a fresh extraction of the submitted archive on private X11 with a virtual microphone. Both segments used the adjacent ffmpeg. The PATH stub was unused. After pause and resume, `REC_2026-12-28_14-45-03.mp4` decoded with both test signals. AAC lasted 10.674833 s and H.264 lasted 11.066000 s, within the 0.8 s allowance. The original physical microphone recording was unavailable for same-file measurements. | Separate manual and measured evidence |
| AC4 | P3 passed on the candidate. A separate Xephyr run showed red → green → blue → all three → red across MON 1 → MON 2 → MON 3 → ALL → MON 1. Changing the first monitor to purple without switching SOURCE updated the thumbnail in 0.493 s. | Pass |

`bash -n` passed on both scripts. `bash tests/build-linux.sh` passed normally and with a restrictive umask and spaces in the temporary path. The Debug solution build reported no warnings or errors. Both builds passed the non-integration suite. No project lint or coverage threshold applies.

`dotnet test --project tests/MyScreenRecorder.Platform.Linux.Tests` initially reported a REGION focus mismatch before Escape and a pointer-position mismatch during a drag on mixed scales. All REGION cases passed in isolation and in the full `--no-build` rerun. In both full runs, the default microphone case timed out at `PulseSimpleCaptureIntegrationTests.cs:78` waiting one second for the first sample, before the 100 ms assertion. It was the only failure on the rerun. No cases were skipped. The prior 3-4 results document the same timeout.

- [x] [Review][Patch] QA-1 (medium, 5/10) — The offline test previously accepted README as the license, ffmpeg as the app and a framework-dependent publish. `tests/build-linux.sh` now checks the arguments to `dotnet test` and `dotnet publish` and compares each extracted file with the expected fixture bytes.
- [x] [Review][Patch] QA-2 (medium, 4/10) — P3 previously passed when the preview displayed only the first frame per process. In `LinuxAppProcessPreviewTests.cs`, P3 now replaces the green marker on MON 2 with blue without switching SOURCE. It waits for the blue preview pixel and checks that the sole preview ffmpeg still has the same PID.

#### Agile QA retest · 2026-12-28

**QA-1 and QA-2 passed.** Review of correctness, regressions, architecture, edge cases and coverage found no new defects. The overall result remains **CONCERNS** because of the existing microphone timing failure. This follow-up changed tests and documentation only.

- **AC1 and AC2** — Both scripts passed `bash -n`. The offline suite passed normally and with `umask 077` and spaces in the temporary path, including rejection of a download with the wrong digest. Private copies that substituted any of the four payloads or changed the solution, filter, project, configuration, runtime or bundling options passed the old test and failed the revised one. A clean headless `./build.sh` passed the non-integration suite and produced archive SHA-256 `b5e3c5f04bdeb88c765091798698f27da371b51bf64096427dd6f1785a37d58d`. Both this archive and the unchanged submitted archive had the expected files and modes. Each app matched its own publish output.
- **AC3** — On private X11, both recording segments used the submitted package’s adjacent ffmpeg. After a three-second pause and resume, `REC_2026-12-28_16-34-28.mp4` decoded cleanly. The virtual microphone signals began at 4.219 s and 9.784 s. AAC lasted 10.674833 s and H.264 lasted 11.066000 s, within the 0.8 s allowance. The earlier user playback confirmation applies to a separate recording.
- **AC4** — P3 passed on the candidate. With only the first frame displayed, it expected blue and found stale green. A second control displayed blue after restarting ffmpeg and failed the PID assertion. On the submitted package, an independent Xephyr run passed MON 1 → MON 2 → MON 3 → ALL → MON 1 and showed a new color on MON 1 after 0.352 s without changing SOURCE.

The Debug solution build passed without warnings. In the full Linux run with `--no-build`, all X11 cases passed and no tests were skipped. Only the default microphone case failed at `PulseSimpleCaptureIntegrationTests.cs:87`. The first sample arrived after 982 ms against the unchanged 100 ms limit.

### File List

- `build.sh` (CREATED) — Linux tools, tests, publish and archive.
- `tests/build-linux.sh` (CREATED) — offline checks for build arguments, package contents and failure paths.
- `README.md` (UPDATED) — Linux build, extraction, runtime and FFmpeg sources.
- `CLAUDE.md` (UPDATED) — Linux build commands, test tool setup and P3 pixel checks.
- `src/MyScreenRecorder.Linux/MainWindow.axaml.cs` (UPDATED) — request a repaint after each completed frame.
- `tests/MyScreenRecorder.Platform.Linux.Tests/LinuxAppProcessPreviewTests.cs` (UPDATED) — check the preview after a source switch and a color change on the same source.
- `docs/planning/linux-build-architecture.md` (UPDATED) — document repainting in §5.7 and the verified build and staged publish in §§5.10 and 5.13.
- `docs/implementation/3-4-x11-overlays.md` (UPDATED) — PR #13 merge and verification outcome.
- `docs/implementation/4-1-build-sh-and-tarball.md` (CREATED) — story, tasks and evidence.
- `docs/implementation/sprint-status.yaml` (UPDATED) — close Epic 3 and track Epic 4.

## Change Log

- 2026-12-28 — [PR #14](https://github.com/TimmyGray/MyScreenRecorder/pull/14) merged into `main` as `7381075`. The merge tree matched `f17f8a6`. Debug, packaging, non-integration and X11 checks passed. The full Linux run failed only the default microphone timing check (980 ms against 100 ms). The same case timed out waiting one second on the pre-merge `main` at `0ba3920`.
- 2026-12-28 — Closed QA-1 and QA-2 after the faulty copies failed the revised checks and the candidate passed them. Returned 4-1 to `review`.
- 2026-12-28 — Reopened 4-1 for QA-1 and QA-2 at `0ba3920` plus the reviewed working changes. Strengthen the existing package and preview tests, then repeat Agile QA against both the candidate and the faulty controls.
- 2026-12-28 — Agile QA recorded the package and X11 results, the existing microphone timeout and the QA-1 and QA-2 coverage gaps. Status remains `review`.
- 2026-12-28 — Moved 4-1 to review with the user’s playback confirmation and separate measurements from the virtual microphone recording. The default microphone timing failure remains documented.
- 2026-12-28 — Corrected the preview, strengthened P3 and verified the rebuilt archive on three virtual monitors.
- 2026-12-28 — Added AC4 after the user approved fixing the preview in 4-1. Reopened the extracted-package checks for the corrected build.
- 2026-12-28 — Implemented the Linux package and offline tests. Verified clean and repeat builds, tightened failure checks and preserved unrelated output.
- 2026-12-28 — Started implementation after verifying the baseline and the pinned archive.
- 2026-12-28 — Prepared 4-1 from `0ba3920`. AC1 identifies the exact package contents and source notice from D2/D6. AC2 adds an observable failure boundary and covers repeat builds. AC3 ties L1/L3 to the extracted binaries and the saved MP4. Release workflow scope stays in 4-2.
