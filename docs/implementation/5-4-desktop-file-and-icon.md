# Story 5.4: Desktop file and icon

Status: done

## Story

As a Linux user who downloaded the portable recorder,
I want a desktop entry and an application icon in the archive,
so that I can launch the extracted recorder from my applications menu without creating those files myself.

<!-- Track: Linux packaging — Covers: Epic 5 item 5-4 — Preserves: FR10, NFR5, D1, D2, D6, D7, D10, D11 — Needs: 4-1, 4-2 — Linux smoke: L1 via the X11 applications menu — Windows smoke: no Windows or Core change -->

## Decision Record

- 2026-12-29 — [PR #18](https://github.com/TimmyGray/MyScreenRecorder/pull/18) merged into `main` as `9ac85a2`. The user approved `timmy/linux-5-4-desktop-file-and-icon` from that revision of `origin/main`. Keep 5-3's OPEN behavior and the single-instance rule intact.
- 2026-12-29 — Extend the Linux archive from 4-1. Reuse its staged payload and explicit member list. Keep the two downloads from 4-2. D2 rules out an installer. Neither extraction nor launching the recorder should register an application.
- 2026-12-29 — Use one static entry and one original 256 × 256 PNG under `packaging/linux/`. Use the same reverse-domain basename for both. Match the recorder's pixel styling with a light monitor outline, dark screen and red recording dot. Use the palette from `src/MyScreenRecorder.Linux/App.axaml`.
- 2026-12-29 — The user made launch from the X11 applications menu a required acceptance check. The README must let a user register the launcher for their own account without administrator rights. Use absolute paths in the installed copy so the desktop can find the chosen extraction. Menu setup stays optional for anyone who runs `./MyScreenRecorder` directly.

## Acceptance Criteria

1. **Ship the pair.** **Given** a clean checkout and the 4-1 build prerequisites, **when** `./build.sh` succeeds and the archive is unpacked, **then** `dist/MyScreenRecorder-linux-x64.tar.gz` has the six regular files in the contract below at its root, each exactly once. Preserve their modes even under `umask 077`. Keep the two executable outputs in `dist/linux/` and leave unrelated files alone.

2. **Provide usable metadata and artwork.** **Given** the extracted entry and PNG, **when** the developer validates the entry, decodes the image and compares the files with their sources, **then** the entry passes `desktop-file-validate`, its keys match the contract, the icon decodes as a 256 × 256 PNG and each asset matches its tracked source byte for byte. The README identifies both assets and explains direct startup with `./MyScreenRecorder` and adjacent `ffmpeg` without any menu setup.

3. **Keep the last good package.** **Given** a previously successful build, **when** either required asset is absent, empty, a symlink or cannot be staged, **then** the build exits nonzero, identifies the offending asset, emits no `Built:` success line and leaves the previous archive byte for byte intact. Exercise each asset separately. Keep the existing download, checksum, extraction, test, publish and archive failure checks passing.

4. **Launch from the applications menu.** **Given** the reference X11 desktop with `desktop-file-utils`, no running recorder and a persistent extraction directory containing a space, **when** the user follows the README and selects MyScreenRecorder in the applications menu, **then** the menu shows the supplied icon and opens the extracted recorder without a terminal or a change to `PATH`. Verify `READY`, the L1 sources and the adjacent preview ffmpeg. An unsupported path must leave an existing launcher unchanged. Moving the extraction and repeating setup must point the same entry at the new location. Removing the entry must preserve the extraction, settings and recordings.

## Tasks / Subtasks

- [x] Task 1 — Extend `tests/build-linux.sh` (AC: 1–3)
  - [x] Reuse the temporary checkout, download and publish fixtures. Copy both tracked assets into the fixture at their real relative paths. Check the tar member list before extraction, including duplicates. Extend the extracted type, mode and byte checks to all six files.
  - [x] Use the existing `expect_failure` helper and a saved good archive. Vary one asset at a time in the fixture, restoring the good input after each case. Include a symlink to readable nonempty data. Assert the asset diagnostic and previous archive bytes. Retain the existing failure ordering and preservation checks.
- [x] Task 2 — Create `packaging/linux/io.github.timmygray.MyScreenRecorder.desktop` and `packaging/linux/io.github.timmygray.MyScreenRecorder.png` (AC: 2)
  - [x] Add the entry and original artwork. Record the icon's provenance here. Validate the keys, decode and inspect the icon at menu size. With the new assets present, run Task 1 against the old packager and observe the missing archive members.
- [x] Task 3 — Extend `build.sh` (AC: 1–3)
  - [x] Require both inputs to be nonempty regular files and reject symlinks before copying. Use the existing `install -m 644` pattern in the private payload and name both new members explicitly in the tar command. Preserve the order of the existing download and publish failure checks when adding the asset guard. Keep the FFmpeg pin, publish arguments, executable installs, final archive replacement and cleanup.
- [x] Task 4 — Update `README.md`, `CLAUDE.md` and `docs/planning/linux-build-architecture.md` (AC: 1–4)
  - [x] In Linux build and run, explain the two assets, the unchanged direct command and the difference between extracting a package and installing a menu entry. For AC4 include the user-only setup, move and removal procedure below.
  - [x] Update the Linux package guidance in `CLAUDE.md`, the current layout in architecture §5.13 and the desktop backlog wording in §8. Retain the exclusions for AppImage and .deb. Leave the historical 4-1 acceptance record intact.
- [x] Task 5 — Verify the archive and record evidence in `docs/implementation/5-4-desktop-file-and-icon.md` (AC: 1–4)
  - [x] Run the local checks below on the candidate. Record the archive SHA-256, modes, failures and applicable DoD outcomes. Separate the offline fixture results from the real build.
  - [x] Follow the packaged `README.md` and complete AC4 on X11. Record the visible menu icon, the recorder path, L1 and the preview ffmpeg path separately from the `gio launch` check. Update `docs/implementation/sprint-status.yaml` alongside this story.

## Dev Notes

### Read first (in this order)

1. `docs/planning/epics-linux-build.md` §§1–3, L1 and Epic 5 item 5-4, then `docs/planning/linux-build-architecture.md` D1, D2, D6, D7, D10, D11 and §§5.10, 5.13 and 8.
2. `docs/implementation/4-1-build-sh-and-tarball.md` Contract Guardrail and QA-1, then `build.sh` and `tests/build-linux.sh` side by side.
3. `.github/workflows/release.yml` jobs `build-linux` and `release`, `README.md` Linux build and run, `CLAUDE.md` Commands and `src/MyScreenRecorder.Linux/App.axaml` application resources.

### Contract Guardrail

| Archive root member | Mode | Source |
|---|---|---|
| `MyScreenRecorder` | `0755` | Self-contained linux-x64 publish |
| `ffmpeg` | `0755` | Published binary compared with the verified download |
| `README.md` | `0644` | Repository README |
| `LICENSE-ffmpeg.txt` | `0644` | Verified FFmpeg archive's LICENSE.txt |
| `io.github.timmygray.MyScreenRecorder.desktop` | `0644` | Matching file in `packaging/linux/` |
| `io.github.timmygray.MyScreenRecorder.png` | `0644` | Matching file in `packaging/linux/` |

Keep the desktop entry in UTF-8 with the following fields. A bare command and icon name carry no extraction path. The packaged entry supplies defaults for installation. Do not promise that double-clicking it in place starts the adjacent executable.

```ini
[Desktop Entry]
Type=Application
Name=MyScreenRecorder
Exec=MyScreenRecorder
Icon=io.github.timmygray.MyScreenRecorder
Terminal=false
Categories=AudioVideo;Video;Recorder;
```

Use a transparent background outside the monitor, with a silhouette that remains legible at small sizes on light and dark menus. The Linux app defines foreground `#F0F0F0`, background `#000000` and red `#FF2244`. Keep the menu artwork separate from window and taskbar icons.

### ⚠️ Trap 1 — Installing an entry does not set the working directory

A bare executable name uses the desktop session's search path. A non-absolute icon name uses icon lookup. Avoid `./MyScreenRecorder`, shell substitutions, `TryExec`, a guessed `StartupWMClass` or D-Bus activation. Never embed the build directory.

#### README procedure for AC4

- Start in the final extraction directory in Bash. Take its absolute path from `$PWD`. Keep `MyScreenRecorder`, `ffmpeg` and the PNG together. Check the inputs and destination before writing. Require an absolute user data directory, defaulting to `$HOME/.local/share` if `XDG_DATA_HOME` is unset or empty.
- Use `desktop-file-install` with `DESKTOP_FILE_VENDOR` unset for that command, `--dir` pointing to the `applications/` subdirectory of the user data directory, and `--mode=0644`. Use `--set-key=Exec` followed by `--set-value` containing the absolute executable path enclosed in literal double quotes. Use `--set-icon` with the absolute PNG path and no stored quote characters. Keep the original entry unchanged. Do not write to a system directory or follow a destination file symlink.
- Support spaces. Reject unsupported extraction paths before writing and explain how to move the folder. For the simple quoted recipe, exclude control characters, double quotes, backslashes, dollar signs, backticks, percent signs and equals signs. These restrictions apply to this recipe only. Desktop entry quoting and field expansion differ from Bash argument quoting.
- Explain that repeating the procedure replaces the user's launcher with the same ID. Provide removal instructions for that exact entry only. Keep the binaries and icon in the extraction. No profile edits, root access, executable desktop file or automatic registration.
- Keep the extraction separate from the menu directory. Reject setup if the packaged entry and the destination are the same file. On removal, preserve the original even if an earlier setup rewrote it beside the executable.

### ⚠️ Trap 2 — A successful extraction can hide duplicate or incorrect members

An extracted directory shows one final file per name. Check the tar listing as well. Compare both assets with the tracked inputs and retain the independent executable, README and license comparisons. Keep `ffprobe`, build outputs and unrelated files out of the archive.

### File Structure Requirements

- New — `packaging/linux/io.github.timmygray.MyScreenRecorder.desktop` and `packaging/linux/io.github.timmygray.MyScreenRecorder.png`.
- Update — `build.sh`, `tests/build-linux.sh`, `README.md`, `CLAUDE.md`, `docs/planning/linux-build-architecture.md`, this story and `docs/implementation/sprint-status.yaml`.

### Testing Requirements

#### Local checks

```bash
bash -n build.sh
bash -n tests/build-linux.sh
bash tests/build-linux.sh
(umask 077 && bash tests/build-linux.sh)
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
./build.sh
tar -tvzf dist/MyScreenRecorder-linux-x64.tar.gz
sha256sum dist/MyScreenRecorder-linux-x64.tar.gz
git diff --check
```

- Use the .NET 10 SDK. Run the real build in a clean candidate snapshot with the actual pin and without pre-existing ignored outputs. Compare the extracted six members with the contract. Run these checks from the repository root with `package_dir` set to the absolute path of a fresh extraction. Require PNG, 256 × 256, and successful decoding. Use the validator only for local verification.

```bash
desktop-file-validate "$package_dir/io.github.timmygray.MyScreenRecorder.desktop"
tools/linux/ffprobe -v error -select_streams v:0 -show_entries stream=codec_name,width,height "$package_dir/io.github.timmygray.MyScreenRecorder.png"
tools/linux/ffmpeg -v error -xerror -i "$package_dir/io.github.timmygray.MyScreenRecorder.png" -frames:v 1 -f null -
```

- For each new negative test, remove its protection in a disposable copy and show that the test fails for the intended reason. A missing input can also fail at `install`. Check the specific diagnostic to distinguish that failure from the explicit input check. Run the good case again.
- Apply epic §3. Capture AC evidence and review comments under D7. Verify documentation changes. Packaging alone requires neither Windows smoke nor the full Linux platform/UI integration suite. No commit, push or release is implied by this story.

#### Required X11 acceptance for AC4

- Test the README commands verbatim in a disposable profile with existing private HOME and XDG directories. Cover the default data home and an absolute override with spaces. Use a package path with spaces. Validate the installed entry, check its ID, absolute paths and mode, then invoke it from another directory with `gio launch`. Verify the path of the launched process and its adjacent preview ffmpeg. Keep the package directory off `PATH`.
- On the reference X11 desktop, use the menu's own session and user data directory. Verify the icon in the menu and select MyScreenRecorder there. Confirm the recorder and its preview ffmpeg run from the extraction. Check `READY` and the monitor list against L1. Close each owned instance normally before the next launch. A parser, a stub or `gio launch` alone cannot demonstrate this menu interaction.
- Repeat setup after moving the directory. Check there is one entry at the same user path and launch again to verify the new paths. Test refusal with a literal `%f` in the path and with a destination symlink to a fixture in the disposable profile. Compare the original entry and target bytes. Remove only the test entry. Verify direct startup still works. Never close an existing recorder or overwrite an unrelated launcher.

### Previous Story Intelligence

- Story 4-1 QA-1 exposed false positives from accepting the wrong payload bytes. Retain its stand-in argument checks and compare the real assets. Story 4-2 consumes the named archive as one release asset.
- Story 5-3 verified the visible file manager separately from the protocol reply. Apply the same distinction to a visible menu icon and a successful launcher invocation.

### Out of scope

No installer or bundled setup script, automatic registration, icon theme hierarchy, window branding, app or project code changes, Windows packaging, AppImage, .deb, new runtime dependency, release workflow change, tag or public release.

### References

- [Source: `docs/planning/epics-linux-build.md` - FR10, NFR5, §§2–3, L1 and Epic 5 item 5-4]
- [Source: `docs/planning/linux-build-architecture.md` - decisions D1, D2, D6, D7, D10, D11 and §§5.10, 5.13, 8]
- [Source: `build.sh` and `tests/build-linux.sh` - staging, archive replacement and fixture checks]
- [Source: `docs/implementation/4-1-build-sh-and-tarball.md` - Contract Guardrail and QA-1]
- [Source: `.github/workflows/release.yml` - build-linux and release jobs]
- [Source: `docs/implementation/5-3-open-selects-file.md` - Agile QA, extended L9]
- [Source: `src/MyScreenRecorder.Linux/App.axaml` - Application.Resources]
- [Source: [Desktop Entry Specification](https://specifications.freedesktop.org/desktop-entry/latest/exec-variables.html) - [file naming](https://specifications.freedesktop.org/desktop-entry/latest/file-naming.html), Exec and [Icon](https://specifications.freedesktop.org/desktop-entry/latest/recognized-keys.html)]
- [Source: [XDG Base Directory Specification](https://specifications.freedesktop.org/basedir/latest/) - user data and [Desktop Menu Specification](https://specifications.freedesktop.org/menu-spec/latest/paths.html) - application entries]

## Dev Agent Record

Baseline `9ac85a20a71a52595830df51f498fe36ec96a6a3` on `timmy/linux-5-4-desktop-file-and-icon`.

### Agent Model Used

GPT-6 coordinated implementation and verified the package and menu launch. GPT-6.1-terra implemented the change and ran isolated checks. GPT-6.1-sol reviewed acceptance, failure paths and the existing packaging contract.

### Debug Log References

The local verification directory is `5-4-desktop-file-and-icon-verification-2026-12-29` under the MyScreenRecorder plans directory.

- `red.log` — The expanded fixture with both inputs failed against `9ac85a2:build.sh` with `incorrect archive members`.
- `offline.log` and `controls.log` — Both scripts passed `bash -n`. The updated harness passed with the default mask and with `umask 077` in a temporary directory containing spaces. For each asset, disposable controls bypassed missing, empty and symlink rejection or ignored the staging failure. All were detected. Appending a duplicate tar member also failed. The unchanged script passed again.
- `build.log` and `unit.log` — .NET SDK 10.0.403. The solution Debug build and non-Integration suite ran on the task checkout.

```text
Build succeeded.
    0 Warning(s)
    0 Error(s)

Test run summary: Passed!
  total: 597
  failed: 0
  succeeded: 597
  skipped: 0
```

- `package.log`, `inspect.log` and `dist.sha256` — A clean copy of candidate sources, with no ignored tools or build outputs, ran `./build.sh` under `umask 077` with the original download and checksum. The build's solution tests passed. The archive SHA-256 was `33f32740a4b64535f4e9e27684ee03d5ec73f4f8751c07b5e54ce03b82d411b6`. The checked archive and executables were copied to the checkout's ignored `dist/` paths and compared byte for byte.
- `private.log` — The packaged README commands were run in a disposable profile. A separate initial harness retained an old working directory across a move and stopped before launch. The subsequent run used the actual directory for each step. Both `gio launch` runs opened the real recorder from an unrelated working directory. Reinstalling after the move preserved one ID and changed the executable and icon paths. Both previews used the corresponding adjacent ffmpeg. Direct startup worked after removing the entry.
- `menu.log`, `menu.png`, `ready.png`, `l1-1.png` through `l1-4.png` — Cinnamon displayed the packaged monitor and red dot in the search result on the reference X11 desktop. The test activated the visible menu item. The matching recorder process ran from the extracted `Screen Recorder` directory with the home directory as its working directory. The test used temporary settings, closed its own window normally and removed its launcher. Cinnamon no longer listed the test entry.

### Completion Notes List

- **AC1 and AC2** — The real tar listing contained exactly the six regular members and modes above. The app and ffmpeg matched `dist/linux/`, ffmpeg also matched the verified tool, and the README and desktop assets matched the checkout. The fixture separately compared the license with its own source. The entry passed `desktop-file-validate`. The original PNG was drawn for this story with pixel rectangles and the app palette, without external artwork. ffprobe reported PNG at 256 × 256 and ffmpeg decoded it successfully.
- **AC3** — The fixture checked the diagnostic, nonzero exit, lack of a success line and preservation of the prior archive for each asset failure. The original download, test, publish, font fallback, binary comparison and output preservation checks also passed.
- **AC4** — Checked default and custom user data locations, spaces in paths, unsupported paths including a literal `%f` and a newline, and a symlink destination. Refusal preserved the existing launcher or symlink target. The Cinnamon launch reached `READY`. Cycling SOURCE showed `MON 1 1920x1080`, `MON 2 2560x1440`, `MON 3 1920x1080` and `ALL 6400x1440`. Each preview process used the extracted ffmpeg with the matching X11 dimensions and offset. No recording was started.

### Review Findings

- [x] [Review][Patch] The first README check missed newlines because grep split the path into lines. A Bash pattern now checks the entire value. The original failing path was refused without changing the existing entry.
- [x] [Review][Patch] The first fixture matched a filename even when a missing file failed later at `install`. It now distinguishes invalid input from a failed staging command. Both missing-file controls failed the revised check.
- [x] [Review][Patch] Added a dark edge to the original icon's light silhouette and made the recording dot symmetrical. Checked the resulting icon in Cinnamon.
- The development checks above covered installation into a directory separate from the extraction.

#### Initial Agile QA · 2026-12-29

**AC4 failed on the initial archive.** Reviewed correctness, regressions, architecture, edge cases and test coverage against `9ac85a2`.

- [x] [Review][Patch] **QA-1 · Medium · 4/10.** In a disposable profile with `XDG_DATA_HOME` unset, QA extracted archive `33f32740…` into an empty `$HOME/.local/share/applications`. Its setup command rewrote the original `.desktop` in place. Removal deleted it, so repeating setup failed with `Invalid data directory or missing package files.` The other package files, test settings and recording retained their original bytes (`same-dir.log`). The retest below covers the corrected commands.

| AC | QA evidence | Result |
|---|---|---|
| 1 | A clean `./build.sh` under `umask 077` and the submitted archive both had the six expected regular members and modes. The executables matched their respective `dist/linux/` outputs. The offline fixture preserved unrelated files. | Pass |
| 2 | The desktop entry matched the required keys and passed `desktop-file-validate`. The PNG decoded at 256 × 256. Both assets matched the checkout byte for byte. | Pass |
| 3 | `bash tests/build-linux.sh` passed with both masks. Bypassing each asset guard, ignoring a staging failure or adding a duplicate member made the corresponding check fail. The unmodified script passed again. | Pass |
| 4 | Cinnamon showed the supplied icon. Selecting it opened the submitted recorder at `READY`. All L1 sources used the adjacent preview ffmpeg. In a separate profile, moving and reinstalling the package, refusing unsupported paths and a symlink, and direct launch after removal passed. The same-directory case failed. | Fail · QA-1 |

The local QA evidence is in `5-4-agile-qa-2026-12-29` under the MyScreenRecorder plans directory. The menu run used the submitted archive (`33f32740…`). The independent build (`981c0a3c…`) ran in a clean copy. The Debug build, non-Integration suite and Bash syntax checks passed. The project has no separate lint or coverage threshold.

#### Agile QA retest · 2026-12-29

**PASS. QA-1 closed.** The corrected archive has SHA-256 `57ccd43734eddc19e49e86d49224412a4d14417308eefa3e7630a058d963561d`. Local evidence is in `5-4-qa1-retest-2026-12-29` under the MyScreenRecorder plans directory.

- **AC1–AC3.** A clean build with `umask 077` preserved all six members and modes. The packaged README matched the corrected instructions. Desktop validation, PNG decoding and the offline failure checks passed. The [regression test](../../tests/build-linux.sh#L182) runs the README blocks with a stand-in installer. It failed on the old instructions and detected missing identity and removal guards in disposable copies (`qa1-controls.log`).
- **AC4, setup and removal.** The [setup check](../../README.md#L90) refused the same file through a direct path, a directory alias and a hard link. The [removal check](../../README.md#L110) preserved the original and a copy previously rewritten beside the executable. With the real installer, moving the package to a separate directory allowed setup, replacement and removal. The original, settings and recording fixtures survived. Default, empty and custom `XDG_DATA_HOME` passed (`alias-check.log`, `histories.json`).
- **AC4, X11.** The first Cinnamon screenshot showed the name without the icon. The repeat run verified the monitor and red dot before activating the visible result. A fresh extraction in another folder also displayed the icon. The recorder reached `READY` and all L1 sources used the adjacent ffmpeg. Direct launch succeeded after removing the test entry (`menu.log`, `fresh-menu.png`, `private.log`).
- **Test environment.** An initial build stopped in [the socket path fixtures](../../tests/MyScreenRecorder.Platform.Linux.Tests/UnixSocketPipeFactoryTests.cs#L173). The long temporary directory left no space for padding. The same test assembly reproduced the failure with that path and passed under `/tmp`. The final clean build and solution tests passed under the normal temporary directory.

### Definition of Done

1. AC1–AC4 passed on the corrected archive.
2. Debug solution build passed without warnings.
3. Non-Integration solution tests passed. The extra platform/UI integration suite does not apply to packaging-only changes.
4. The disposable negative controls failed as intended and the unchanged run passed.
5. D7 reviewed. The new shell fixture uses a shebang and adds no source commentary.
6. README, CLAUDE and architecture §§5.13 and 8 updated.
7. Windows smoke does not apply. Windows and Core are unchanged.
8. Linux L1 passed via the reference X11 applications menu.
9. The user authorized commit `cbda297`, the branch push and [PR #19](https://github.com/TimmyGray/MyScreenRecorder/pull/19), then approved merging after review. The tree of merge commit `ed4721f` matches the reviewed head.

### File List

- `packaging/linux/io.github.timmygray.MyScreenRecorder.desktop` (CREATED)
- `packaging/linux/io.github.timmygray.MyScreenRecorder.png` (CREATED)
- `build.sh` (UPDATED — validate and stage both assets)
- `tests/build-linux.sh` (UPDATED — package contents, failed staging and menu command regression)
- `README.md` (UPDATED — user registration, move and removal)
- `CLAUDE.md` (UPDATED — Linux archive guidance)
- `docs/planning/linux-build-architecture.md` (UPDATED — package layout and backlog)
- `docs/implementation/5-3-open-selects-file.md` (UPDATED — PR #18 closure)
- `docs/implementation/5-4-desktop-file-and-icon.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — 5-3 and 5-4 statuses)

## Change Log

- 2026-12-30 — Closed 5-4 after [PR #19](https://github.com/TimmyGray/MyScreenRecorder/pull/19) merged into `main` as `ed4721f`. Review passed, including packaging checks with the default permissions and with `umask 077`.
- 2026-12-29 — Closed QA-1 after the real installer and Cinnamon retest. Returned 5-4 to review.
- 2026-12-29 — Reopened QA-1 on the working tree at `9ac85a2`. Cover the original desktop entry during setup and removal, then retest the packaged instructions and X11 menu launch.
- 2026-12-29 — Agile QA confirmed L1 from Cinnamon and opened QA-1 for the case where setup and removal target the packaged desktop entry.
- 2026-12-29 — Packaged the desktop assets locally, verified registration and launch from Cinnamon, and moved 5-4 to review.
- 2026-12-29 — Started implementation with the approved per-user menu launch check.
- 2026-12-29 — Expanded Epic 5 item 5-4 into archive, metadata and failure checks. Added the user-approved X11 menu launch and L1 as AC4. Marked 5-4 ready for development.
