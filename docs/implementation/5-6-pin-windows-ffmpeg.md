# Story 5.6: Pin Windows ffmpeg

Status: review

## Story

As a maintainer building the Windows recorder,
I want `build.ps1` to embed a known, verified copy of ffmpeg,
so that a changed download or a stale local build cannot silently change what users receive.

<!-- Track: Windows build — Covers: Epic 5 item 5-6 — Preserves: FR10, D6, D11 — Conventions: D7, D10 — Precedents: 4-1, 4-2, 5-1 — Verification: Windows packaging -->

## Decision Record

- 2026-12-30 — Baseline `8e82b84` on `main` after [PR #20](https://github.com/TimmyGray/MyScreenRecorder/pull/20). Use Epic 5 item 5-6 as the requirement. NFR5 describes the Linux pin and serves as a precedent.
- 2026-12-30 — Keep the Gyan Essentials distribution. Its versioned 9.1 ZIP contains the same Windows executable as the accepted [5-1 build](5-1-windows-adopts-recorder-controller.md#windows-acceptance). Verify the ZIP before extraction and the EXE before use. The EXE digest also covers builds that reuse the local file.
- 2026-12-30 — Preserve a matching cache to avoid downloading ffmpeg again. Stop on an unexpected existing file and explain how to move it aside. Automatic replacement could discard a developer's custom build.
- 2026-12-30 — Use a fresh SDK artifacts directory for each scripted publish. A repeat publish on the baseline kept an obsolete embedded resource even with a verified input. The isolated publish passed the same resource check. The extra compilation cost is confined to the Windows packaging command.

## Acceptance Criteria

1. **Verify a fresh download.** **Given** a checkout without `tools/ffmpeg.exe`, **when** the developer runs `build.ps1`, **then** download the versioned ZIP below, match its SHA-256 before extraction, and take only the exact expected executable from the verified contents. Check the EXE digest before installing it at `tools/ffmpeg.exe`. The installed file must match the pin before publish.

2. **Verify a reused file.** **Given** an existing `tools/ffmpeg.exe`, **when** the script runs, **then** reuse a regular file with the exact EXE digest without fetching or extracting ffmpeg. A mismatched or unreadable cache, a directory in place of the file, or a link at the cache file or tools directory stops the build before downloads or publish. Preserve the existing object. For a digest mismatch report the path, expected and actual SHA-256 and how to move the file aside and rerun.

3. **Stop safely on failure.** **Given** a failed or partial transfer, wrong archive digest, extraction failure, missing or invalid expected member, wrong EXE digest or failed installation, **when** the fault occurs, **then** fail with a nonzero exit and a diagnostic identifying the stage. A wrong archive digest must prevent extraction. Do not retry with a rolling URL or accept a digest obtained during the download. Do not invoke publish, alter a previous output, replace a competing file or print `Built:`. Remove only this run's temporary files on normal and exceptional exits. A failed publish must also propagate failure without a success message.

4. **Verify the shipped bytes.** **Given** a clean checkout or one with a newer, stale Release assembly and an older valid ffmpeg, **when** the real script completes successfully, **then** `dist/MyScreenRecorder.exe` is the self-contained `win-x64` single-file application. The embedded `ffmpeg.exe` resource in its bundled `MyScreenRecorder.dll` has the pinned EXE digest in both cases. Keep the existing command and release asset name, with no companion ffmpeg required. Document the version, cache handling, recovery and update procedure.

## Tasks / Subtasks

- [x] Task 1 — Cover the download and cache contract in `tests/build-windows.ps1` (AC: 1, 2, 3, 4).
  - [x] Follow the process isolation pattern of `tests/build-linux.sh`. Run a disposable copy of `build.ps1` in a path containing spaces, from a different working directory. Supply the font fixture. Use small real ZIPs, real hashing and extraction, a local download stub and a publish spy with a controlled exit code.
  - [x] Check the actual production URL, member and both digest constants against the table first. For positive fixture cases change only the expected digests in the disposable copy and require each substitution to match once. Keep production free of test switches and hash overrides.
  - [x] Exercise the matrix below. Confirm a baseline failure for the intended reason and record the failing assertion.
- [x] Task 2 — Pin the Windows input in `build.ps1` (AC: 1, 2, 3).
  - [x] Replace the rolling URL, existence-only shortcut, shared ZIP/extraction paths and recursive first-match selection. Keep the pin together in the script and evaluate cache validity before any download.
  - [x] Stage downloads and extraction in a fresh private directory. Verify the archive, exact member and installed bytes. Install without overwriting an entry that appeared during the download. Cover acquired paths with `try/finally`.
- [x] Task 3 — Ensure a fresh Windows publish in `build.ps1` (AC: 3, 4).
  - [x] Keep the existing .NET 10 project, Release configuration and `-o` destination rooted at the script directory. Supply a fresh `--artifacts-path` per invocation, including cache hits. Keep font fallback, native exit-code handling and the existing success message. Clean up the private intermediates.
  - [x] Prove AC4 on real bundles for a clean run, cache reuse and the stale-resource scenario. Record the archive, tool, embedded resource and final application digests separately.
- [x] Task 4 — Update the build instructions and record verification (AC: 1, 2, 3, 4).
  - [x] Update `README.md` §Windows build, `CLAUDE.md` build and test commands and `docs/planning/linux-build-architecture.md` §§5.10, 5.13 and 8. Replace the backlog statement with the implemented behavior.
  - [x] Run Testing Requirements. Record observations and limitations in `docs/implementation/5-6-pin-windows-ffmpeg.md`. Synchronize `docs/implementation/sprint-status.yaml` with the actual stage.

## Dev Notes

### Read first (in this order)

1. `docs/planning/epics-linux-build.md` §§1–4 and Epic 5 item 5-6. Read `docs/planning/linux-build-architecture.md` D4, D6, D7, D10, D11 and §§5.10, 5.13 and 8.
2. Follow `build.ps1` from its script-relative paths through `dotnet publish`. In `src/MyScreenRecorder/MyScreenRecorder.csproj` check the conditional resource, Windows target and single-file settings. Check the Windows job in `.github/workflows/release.yml`.
3. Compare `build.sh` and `tests/build-linux.sh` for the order of verification and offline checks. Read the 4-1 QA findings, 5-1 Windows acceptance and 5-5 QA evidence.

### Build inputs

| Item | Pinned value |
|---|---|
| Distribution | [Gyan FFmpeg 9.1 Essentials for Windows x64](https://github.com/GyanD/codexffmpeg/releases/tag/9.1) |
| HTTPS URL | `https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip` |
| ZIP SHA-256 | `b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd` |
| ZIP member | `ffmpeg-9.1-essentials_build/bin/ffmpeg.exe` |
| EXE SHA-256 | `ed8f66cb877087a96f5bbb40a2944f0e764f2ad8870d5cb647360d912e62bc07` |

Planning compared the [release metadata](https://api.github.com/repos/GyanD/codexffmpeg/releases/tags/9.1) for asset `770807296` with a fresh download. The archive was 119,467,219 bytes. Its single ffmpeg executable was 110,590,976 bytes and matched the 5-1 resource. Sizes aid diagnosis. Use hashes for acceptance.

For a future upgrade review the upstream release, asset and published digest, verify the downloaded archive, inspect the member and compute its digest. Update the version, URL, member, both pins, tests and build instructions together, then repeat the real package checks. Never refresh the expected digest from the network during a build. If the recorded asset no longer agrees with its pin, stop and resolve the discrepancy with the maintainer.

### Contract Guardrail

- The boundary is the Windows build script in a trusted checkout. Resolve paths from `$PSScriptRoot`. Keep the script usable through the documented PowerShell invocation and the existing `pwsh` release job. Use literal file paths and SHA-256 comparisons insensitive to hex letter case.
- A cache hit skips only the ffmpeg transfer. The independent optional font download and NuGet restore can still need network access. Keep the existing font warning and fallback.
- Use an invocation-owned staging directory on the tools volume for installing the verified executable. A no-overwrite move avoids publishing a partially copied file. If another file wins that destination, leave it alone and fail this invocation. An interrupted run must not cause another attempt to trust a leftover ZIP or extraction directory. No support for concurrent publishers writing the same output or a hostile writer modifying the checkout is assumed.
- Preserve the existing `net10.0-windows` WPF project, `win-x64`, embedded logical name `ffmpeg.exe`, and `dist/MyScreenRecorder.exe`. The release job hashes the final app for transfer. That digest has a different purpose from either input pin.

### ⚠️ Trap 1 — A valid filename can hide the wrong file

At the baseline, `Test-Path` bypasses the download for an existing file. The shared `tools/ffmpeg_extract` directory and recursive search can also reuse leftovers. Use a fresh extraction root and the exact member even when an unrelated `ffmpeg.exe` exists. Never delete an old `tools/ffmpeg.zip`, `tools/ffmpeg_extract` or `tools/linux` as part of this cleanup.

### ⚠️ Trap 2 — A correct tool can still yield a stale bundle

On the exported baseline with SDK 10.0.403, a Release publish embedded a 33-byte test marker. Replacing the input with the verified EXE and giving it an older modification time left the same marker in a second publish. Adding a fresh `--artifacts-path` to the same command produced the correct resource. Use a separate directory for each build. Avoid clearing the developer's `bin`, `obj` or `dist` trees.

### File Structure Requirements

- Create `tests/build-windows.ps1`. Update `build.ps1`, `README.md`, `CLAUDE.md`, `docs/planning/linux-build-architecture.md`, this story and `docs/implementation/sprint-status.yaml` during development.
- Planning also closes `docs/implementation/5-5-libpulse-introspection.md` after the verified merge of PR #20. No executable files change during planning.

### Testing Requirements

#### Local checks

Run from the repository root with .NET 10 and PowerShell 7. Use the existing xUnit v3 / Microsoft Testing Platform configuration in `global.json`. Run the real Windows packaging checks in disposable source copies.

```powershell
pwsh -NoProfile -File ./tests/build-windows.ps1
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
git diff --check
```

| Offline input | Required observation |
|---|---|
| Valid ZIP and no cache, with decoys in an old extraction directory and elsewhere in the ZIP | Only the exact member is installed. Publish sees its expected bytes, the real project, Release, a fresh artifacts directory and the correct output. |
| Correct cache, followed by another run | No ffmpeg fetch or extraction. Both publishes get different fresh intermediate paths. |
| Wrong cache of the same size, empty file, directory or linked path | Refuse before download and publish. Preserve the object and any target. Use an owned link fixture on a host that supports it. |
| Partial download or a valid ZIP with an incorrect digest | Fail before extraction. Record the absence of an extraction attempt and publish. |
| Approved fixture digest with a broken ZIP, a missing member plus a decoy, or a wrong member digest | Fail at the corresponding stage without installing a file or publishing. |
| Destination appears between the initial miss and installation | The competing file remains byte-identical. No publish occurs. |
| Nonzero publish exit | Propagate failure and omit `Built:`. Retain the verified cache for the next run. |

For every pre-publish failure assert the previous output is untouched, the diagnostic identifies the failing step and no success is reported. Check cleanup on success and failure with unrelated sentinel files present. Prove negative tests by removing each relevant guard in a disposable copy, verifying the expected failure and restoring the original. Apply epic §3, including D7 and checking new files for whitespace. No separate lint or coverage threshold is configured.

#### Required Windows package verification

1. Use a clean export of the candidate with the actual pin and a separate output directory from the working checkout. Run `pwsh -NoProfile -File ./build.ps1`. Verify the downloaded cache with `Get-FileHash -LiteralPath ./tools/ffmpeg.exe -Algorithm SHA256`. Repeat with the cache present and the ffmpeg download disabled in the test harness.
2. In another disposable copy, seed `tools/ffmpeg.exe` with a harmless marker. Use plain `dotnet publish src/MyScreenRecorder -c Release -o dist` once to create stale outputs. Confirm that the bundle contains the marker. Replace the marker input with verified bytes, backdate that input before the compiled assembly, retain the old outputs and run the real `build.ps1`.
3. For each successful scripted build inspect the actual `dist/MyScreenRecorder.exe`. Read the bundled `MyScreenRecorder.dll`, decompressing its bundle entry if necessary, then inspect the managed manifest with `PEReader`. Require the single embedded resource named `ffmpeg.exe` and hash its content excluding the resource length prefix. Compare with the EXE pin. Record the app hash for identification. Different builds can have different application hashes.
4. Use the 5-1 packaging probe approach as a local verification aid. Do not ship a bundle parser or execute the marker. Cross-publishing on Linux verifies packaging only. D4 names Epic 1 and story 4-2. This build-only story uses the package checks above and does not add a new W1–W9 gate. Revisit Windows acceptance with the maintainer if the selected ffmpeg bytes or runtime behavior must change.

### Previous Story Intelligence

- 4-1 found that a green stub could miss wrong publish arguments or payloads. Validate the command and inspect the real shipped file. Keep test inputs separate from pre-existing outputs.
- 5-1 recorded the embedded Windows ffmpeg digest and the user's W1–W9 result. Use that digest to preserve the known binary. 5-5 paired deliberate guard failures with restored runs and independent observations.

### Out of scope

No changes to the runtime locator or its extracted-file cache, the project files, Linux packaging, capture and encoding, font source, release workflow or published asset set. Plain `dotnet build` keeps its existing conditional resource behavior. No release, tag, new dependency or automatic updater. Preserving the embedded bytes does not change the runtime preference for an adjacent executable.

### References

- [Source: `docs/planning/epics-linux-build.md` - §§1–4 and Epic 5 item 5-6]
- [Source: `docs/planning/linux-build-architecture.md` - D4, D6, D7, D10, D11 and §§5.10, 5.13, 8]
- [Source: `build.ps1` - cache, download and publish at the baseline]
- [Source: `src/MyScreenRecorder/MyScreenRecorder.csproj` - publish properties and embedded resource]
- [Source: `src/MyScreenRecorder.Core/Recording/FfmpegLocator.cs` - ResolveCore and ExtractEmbedded]
- [Source: `.github/workflows/release.yml` - build-windows and release]
- [Source: `tests/build-linux.sh` - isolated fixtures and process checks]
- [Source: `docs/implementation/4-1-build-sh-and-tarball.md` - Review Findings]
- [Source: `docs/implementation/5-1-windows-adopts-recorder-controller.md` - Windows acceptance]
- [Source: `docs/implementation/5-5-libpulse-introspection.md` - Agile QA]
- [Source: [Get-FileHash](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/get-filehash) and [dotnet publish](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-publish) - SHA-256 and isolated build output]

## Dev Agent Record

### Agent Model Used

Agile Dev with GPT-6.1 Terra for implementation and GPT-6.1 Sol for review. Baseline `8e82b84bae145c7f9efadf51c2128d81b8f138c8` on `timmy/linux-5-6-pin-windows-ffmpeg`.

### Debug Log References

The first offline check failed on the baseline with `Missing production pin` for the versioned Gyan 9.1 URL. A separate control run of plain `dotnet publish src/MyScreenRecorder -c Release -o dist` embedded a 33-byte marker. Even after replacing the input with the verified executable dated 2002-01-02, a second plain publish kept the marker. Its resource SHA-256 was `8487281e55225e67c5b3f2214563f84336213d9dfde6786f237303940663e61f`.

Final command output excerpts

```text
$ pwsh -NoProfile -File ./tests/build-windows.ps1
Checked cached
Checked cached
Checked font-fail
Checked font-remove-cache
Checked publish
Offline build checks passed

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
  duration: 42s 304ms
```

#### Windows package checks

PowerShell 7.7.1 and .NET SDK 10.0.403 on Linux built the Windows application in separate exports. The script SHA-256 was `eaca416f4cfb01c6c58978e2c1c8376c623ec9c2bedb4a136f93631f0704377d`. The clean run used the actual GitHub download. An independent reader held the ZIP open to hash it after the script removed its staging directory. The cache run rejected any attempt to call `Invoke-WebRequest`. The stale-output run kept the old Release assembly and output directory.

| Input or output | Observed SHA-256 |
|---|---|
| Downloaded ZIP, 119,467,219 bytes | `b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd` |
| Installed `tools/ffmpeg.exe` | `ed8f66cb877087a96f5bbb40a2944f0e764f2ad8870d5cb647360d912e62bc07` |
| Embedded `ffmpeg.exe`, 110,590,976 bytes in every scripted build | `ed8f66cb877087a96f5bbb40a2944f0e764f2ad8870d5cb647360d912e62bc07` |
| Clean `dist/MyScreenRecorder.exe` | `3a31bee8853c246b2ba4705f64a750dfc60be9c36464ea30b9983b3ac1da9985` |
| Cache reuse `dist/MyScreenRecorder.exe` | `aaec0a8e571d753b5c43b99af09b10be48d3d53accc1ffbc8986cde4dbbc8bb8` |
| Stale-output `dist/MyScreenRecorder.exe` | `0bbf1232168f748a6284ab0a2470b8132fe81d4931e50afffeed0e79a6acab31` |

Each PE executable targeted `win-x64`. Its bundle included the .NET and Windows Desktop frameworks. The local probe read the bundled `MyScreenRecorder.dll` and used `PEReader` to hash the single embedded `ffmpeg.exe` without its length prefix. The resource matches the [accepted 5-1 binary](5-1-windows-adopts-recorder-controller.md#windows-acceptance). No Windows application or marker was executed.

### Completion Notes List

- **AC1** — The offline test verifies both production hashes, the URL and the exact member. Small real ZIPs put a decoy first. The live download and bundle checks above used the unchanged production pins.
- **AC2** — Repeated cache hits skipped transfer and extraction. Unreadable, empty and same-size incorrect files, a directory, a FIFO and links at the file or tools directory were rejected. The mismatch diagnostic included both hashes, the path and recovery advice.
- **AC3** — The isolated script rejected a partial transfer, a valid ZIP with the wrong digest, a broken ZIP, missing, invalid and duplicate members, a wrong executable and a changed installed file. A competing destination survived. The publish spy returned a failure and the script kept the verified cache without printing `Built:`. The missing-font probe produced the fallback warning and continued to the publish spy.
- **AC4** — Each real publish used its own SDK artifacts path. The marker was absent from the embedded ffmpeg resource after rebuilding with the verified older input. The original Release assembly remained intact. The Windows application, runtime locator and release workflow are unchanged.

### Review Findings

- [Review][Patch] Removing the verified cache during the optional font transfer allowed the conditional project resource to be omitted. The script now checks the installed file before publish after a fresh install or a font transfer attempt. The removal probe stopped before publish. With an unchanged cache the font warning still allowed publish. The checkout must remain stable while the SDK reads the inputs.
- [Review][Patch] The first ZIP check used PowerShell's linguistic comparison. A zero-width space in the path compared equal. The script now compares names ordinally. A duplicate-entry fixture also catches removal of the single-match check.
- [Review][Patch] Deleting an empty cache just before reporting a mismatch escaped the first offline suite. The tests now check preservation before replacing a fixture. The reviewer's altered copy failed with `Empty cache changed`.
- [Review][Patch] The transfer cases now write partial bytes and a separate valid ZIP with a changed digest. The publish spy checks the command, paths and executable contents on every call, including repeated cache hits.
- Each negative case was exercised against a disposable copy with its guard bypassed or its failure handling altered. The affected assertions failed. The restored offline suite passed. No deferred findings from the Agile Dev review.

#### Agile QA · 2026-12-30

**PASS. No findings detected.** The review covered correctness, regressions, architecture, edge cases and test coverage. The diff against `8e82b84` matched the verified development diff byte for byte before this entry.

| AC | Independent QA evidence | Result |
|---|---|---|
| 1 | A clean `build.ps1` run downloaded the 9.1 ZIP. An independent ZIP reader confirmed the archive digest, the unique expected member and its pinned EXE digest. The installed file matched. | PASS |
| 2 | A second publish succeeded with `Invoke-WebRequest` blocked. The cache retained its inode, timestamp, size and digest. The offline checks rejected invalid files, unreadable entries, directories and links before publish. | PASS |
| 3 | Additional fixtures with a bad CRC or damaged compressed data failed during extraction. Replacing the cache during either a successful or a failed font transfer stopped the build before publish. A native `dotnet` stub exiting 23 caused a nonzero script exit without a success message. | PASS |
| 4 | Plain `dotnet publish` retained a 43-byte marker after the verified older input replaced it. On the same checkout `build.ps1` embedded the pinned executable. Clean, cached and stale-output bundles each contained both frameworks for `win-x64` and one `ffmpeg.exe` resource of 110,590,976 bytes with the pinned SHA-256. | PASS |

The Debug solution build passed with no warnings. The non-Integration suite and `tests/build-windows.ps1` passed without skips. The offline checks caught the deliberately altered guards in disposable copies and passed again on the original scripts. Packaging was checked on Linux. Native Windows and NTFS behavior and the GitHub Actions release job were outside this run.

### Definition of Done

1. AC1–AC4 passed with the offline and package evidence above.
2. The Debug solution build passed without warnings or errors.
3. The non-Integration suite passed. Linux platform and UI integration checks do not apply to the Windows build script.
4. The negative controls failed as expected, including separate cases for the same cache guard.
5. Reviewed the added lines under D7 and checked whitespace in tracked and new files. No new C# comments or native wrappers.
6. Updated [Windows build](../../README.md#windows-build), [commands](../../CLAUDE.md#commands) and architecture §§5.10, 5.13 and 8.
7. Windows smoke is not required for this item under D4. Linux cross-publishing does not establish Windows or NTFS behavior.
8. No Linux smoke case is assigned to this Windows packaging change.
9. No commit, push, tag or release for 5-6.

### File List

- `build.ps1` (UPDATED — verify the archive, exact member and cache, then publish with fresh intermediates)
- `tests/build-windows.ps1` (CREATED)
- `README.md` (UPDATED — Windows build, recovery and update procedure)
- `CLAUDE.md` (UPDATED — build and offline test commands)
- `docs/planning/linux-build-architecture.md` (UPDATED — Windows delivery and publish behavior)
- `docs/implementation/5-5-libpulse-introspection.md` (UPDATED — record PR #20 closure during planning)
- `docs/implementation/5-6-pin-windows-ffmpeg.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — close 5-5 and track 5-6)

## Change Log

- 2026-12-30 — Agile QA passed AC1–AC4, including inspection of the embedded resource in clean, cached and stale-output builds.
- 2026-12-30 — Implemented the Windows pin and isolated publish. Verified clean, cached and stale-output packages, strengthened the failure tests and moved 5-6 to `review`.
- 2026-12-30 — Expanded the 5-6 backlog item into AC1–AC4, including cache verification, failure behavior and final bundle inspection. Recorded the verified Gyan 9.1 pin and the stale resource reproduction. Closed 5-5 after PR #20.
