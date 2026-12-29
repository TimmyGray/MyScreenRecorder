# Story 4.2: Release workflow for both OS

Status: done

## Story

As a Windows or Linux user,
I want both downloads on the same GitHub Release for my version,
so that I can get the right recorder without finding a separate build or guessing whether the other platform shipped.

<!-- Track: Build — Covers: FR10, D11 — Preserves: D2, D4, NFR1, NFR4, NFR5 — Windows smoke: W1–W9 on the downloaded release exe — Needs: 4-1 -->

## Decision Record

- 2026-12-28 — PR #14 merged as `7381075`. Reuse the two build scripts and the Linux archive from 4-1. Keep the existing tag trigger, title and generated release notes. The workflow owns the handoff between jobs and the publication decision.
- 2026-12-28 — The user chose a visible **pre-release in TimmyGray/MyScreenRecorder** for acceptance. Use fresh `-rc` tags and leave the stable Latest release unchanged. No fork is needed. This decision covers the plan only. Obtain separate approval for the exact commits, remote tags, workflow runs and public test release before performing those operations.
- 2026-12-28 — Use a new draft for a new tag. Fail on a pre-existing draft or published release for that tag. Do not repair, replace, delete or publish an existing release on retry.
- 2026-12-28 — The user approved publishing by the verified release ID. In the local replacement test, `gh release edit` resolved the tag again and published a different draft with a single asset. Keep the existing creation command and change the final write to the GitHub Releases API for the verified ID.

## Acceptance Criteria

1. **One tag delivers both downloads, or no public release.** (FR10, D2, D11)
   - **Given** a fresh approved `v*` tag on the candidate commit, **when** both builds succeed and their files arrive, **then** the release job creates a draft, verifies it and publishes one release for that tag with exactly `MyScreenRecorder.exe` and `MyScreenRecorder-linux-x64.tar.gz` as uploaded assets. Both downloads match their producing builds. Preserve the tag as title and request generated notes.
   - **Given** the approved `-rc` test tag, **when** publication succeeds, **then** the release is visible as a pre-release and the stable Latest release ID is unchanged. For an ordinary stable version tag, preserve the normal non-prerelease behavior.
   - **Given** a different fresh test tag and successful builds, **when** the Linux artifact is missing at download, **then** the release job fails before creating a draft. No public release exists for that tag. Include this run in the evidence even if build-failure handling works.
   - **Given** either build fails or is skipped, **when** the workflow finishes, **then** no publication runs. A missing, empty or invalid handoff, failed asset upload or failed draft check must stop before publication and leave at most an unpublished draft. An existing release for the tag remains untouched.

2. **The downloaded Windows executable still works.** (NFR1, D4)
   **Given** the EXE downloaded from the successful AC1 release on a real Windows machine without `ffmpeg.exe` beside it or on PATH, **when** the user performs W1–W9 in the epic’s §4, **then** record their result against that exact asset. Apply the existing W3 exception for missing final claps. The story cannot be marked done without the user's Windows result.

## Tasks / Subtasks

- [x] Task 1 — Split the existing tag workflow in `.github/workflows/release.yml` (AC: 1, 2)
  - [x] Keep the single `push.tags` filter `v*`. Ignore deletion events. Use separate Windows and Linux jobs, both checking out the triggering revision and installing .NET SDK `10.0.x`.
  - [x] Run the build scripts, check their outputs and upload one explicit file per platform as defined below. Keep the build jobs read-only.
- [x] Task 2 — Gate publication in `.github/workflows/release.yml` (AC: 1)
  - [x] Give `release` both dependencies, download the corresponding artifacts and check both paths. Bind publication to the repository, tag, commit and new draft. Apply the RC policy at creation and publication.
  - [x] Handle an existing release, interruption and rerun as described in the failure table. Report the resulting release URL and the asset identities on success.
- [x] Task 3 — Update the release instructions (AC: 1, 2)
  - [x] In `README.md`, replace the Windows-only release directions with both download names, the stable vs RC distinction and how to find the test EXE. Keep the Linux extraction instructions and the Windows launch prerequisites.
  - [x] In `CLAUDE.md` under Commands and in `docs/planning/linux-build-architecture.md` §5.13, describe the implemented triggers, jobs, files, release gate and recovery limits.
- [x] Task 4 — Verify the workflow and record acceptance (AC: 1, 2)
  - [x] Exercise the local checks below against `.github/workflows/release.yml` and record the results.
  - [x] Record the missing-artifact and successful pair runs in this story’s Dev Agent Record.
  - [x] Collect the Windows result on the released asset. Record the deferred check in `docs/implementation/2-3-ffmpeg-on-linux.md` and update its comment in `docs/implementation/sprint-status.yaml` only after that result. Keep the original waiver as history.
  - [x] Walk the epic’s §3 checklist and keep this story and `docs/implementation/sprint-status.yaml` in sync.

## Dev Notes

### Read first (in this order)

1. `docs/planning/linux-build-architecture.md` §2 D2/D4/D11 and §5.13, then `docs/planning/epics-linux-build.md` §§1–4 and Epic 4. FR10 and NFR1 are the release contract.
2. `docs/implementation/4-1-build-sh-and-tarball.md` → Review Findings and `docs/implementation/epic-2-retro-2026-12-04.md` → Action item 1.
3. `.github/workflows/release.yml`, `build.ps1`, `build.sh`, `README.md` and `CLAUDE.md`. At `7381075` the workflow has one Windows job and workflow-wide write access. Its release command names only the EXE.

### Build inputs and handoff

| Job | Runner and command | Exact upload path | Download destination in the release job |
|---|---|---|---|
| `build-windows` | `windows-latest`, pwsh, `./build.ps1` | `dist/MyScreenRecorder.exe` | `windows/MyScreenRecorder.exe` |
| `build-linux` | `ubuntu-latest`, Bash, `./build.sh` | `dist/MyScreenRecorder-linux-x64.tar.gz` | `linux/MyScreenRecorder-linux-x64.tar.gz` |

- Keep the EXE self-contained with embedded ffmpeg. The Linux script already verifies its pinned download, runs the non-integration suite and packages the Linux app with its adjacent ffmpeg, README and license. Pass the finished tarball through unchanged.
- Use distinct artifact names, e.g. `windows-${{ github.run_attempt }}` and `linux-${{ github.run_attempt }}`. Use the same names at download. Use standard archived Actions artifacts, one exact file each, with `if-no-files-found: error`. Check for a nonempty regular file before upload and after download. Record each build file's SHA-256 for comparison with the final download.
- Use the default current-run artifact scope. Download each by name into its own empty directory. Keep digest mismatch handling at `error`. Release only the two paths in the table. GitHub’s automatic source archives are outside the uploaded asset list.

Use these reviewed action revisions on GitHub-hosted runners. Pin the full commits in the workflow.

| Action | Release and commit |
|---|---|
| `actions/checkout` | [v7.0.1](https://github.com/actions/checkout/commit/3d3c42e5aac5ba805825da76410c181273ba90b1) |
| `actions/setup-dotnet` | [v6.1.0](https://github.com/actions/setup-dotnet/commit/0f4a354dd5547a28c70b7853dbd95d5b67886e73) |
| `actions/upload-artifact` | [v7.0.2](https://github.com/actions/upload-artifact/commit/cf430e030ddbb5b0abf93d22962f4752f3646cd9) |
| `actions/download-artifact` | [v8.0.2](https://github.com/actions/download-artifact/commit/9000827ccba6bdab643e8b6fd33ac0654aef8333) |

### Contract Guardrail

- Use `contents: read` for builds. Give only `release` on `ubuntu-latest` the `contents: write` permission. It needs `[build-windows, build-linux]` with the default success condition. Do not use `always()` or ignore a failed step. It has no checkout and never executes the downloaded programs.
- Scope `GH_TOKEN` from `github.token` to the release commands. Supply the repository explicitly via `GH_REPO` or `--repo`. Pass the tag as data via `GITHUB_REF_NAME` and quote it in Bash. Do not interpolate a tag expression into shell source. Use a fail-fast shell and check command results, including queries.
- Serialize release jobs for the same tag without cancelling a running publisher. Keep the tag and draft unchanged by other writers during the run. Publishing by ID prevents a replacement draft from receiving the write. It cannot prevent another writer changing assets on that same ID after verification.
- Before creation, resolve the remote tag to its commit and compare with the triggering commit. Reject a missing or moved tag. Check authenticated release listings for the exact tag, including drafts and all pages. Stop on query errors or any match.
- Create a draft using `gh release create "$GITHUB_REF_NAME"` with the two explicit file paths, `--draft --verify-tag --generate-notes` and `--title "$GITHUB_REF_NAME"`. For tags matching `v*-rc*`, explicitly set `--prerelease --latest=false` and preserve both choices when publishing. For stable versions, keep normal Latest selection.
- After successful creation, identify the new draft from the create result and its repository record. Record its release ID. Recheck tag binding, unique draft identity, draft state, expected prerelease flag and exactly the two uploaded names with successful upload states and nonzero sizes matching the local files. Publish with `gh api --method PATCH` against `repos/{owner}/{repo}/releases/{release_id}`, passing `draft=false`. For an RC send the boolean `prerelease=true` and the string `make_latest="false"`. Confirm that same ID is published with both assets.

### ⚠️ Trap 1 — A successful build can lose its artifact

A green build alone cannot prove the next job received its output. A missing upload must fail the producing job. A lost artifact after upload must stop the consumer. Downloading everything or selecting the latest successful run could mask this failure.

### ⚠️ Trap 2 — A retry can find a different state

| State or event | Required outcome and next step |
|---|---|
| Either build fails, is cancelled or skipped | No release job publishes. If retrying, rerun all jobs to produce a matching pair for the new attempt. |
| File missing at download, empty file, failed validation or changed tag | Stop before creation. On a partial rerun, refuse to use an earlier attempt's artifacts. |
| Existing draft or public release for the tag | Fail without uploading, editing or deleting it. A competing run must check again after obtaining the tag’s publication slot. |
| Creation, upload or verification interrupted | At most a draft from this attempt may remain. Inspect it and stop. No automatic resume, overwrite, retag or cleanup. |
| Final edit has an ambiguous result | Inspect that release ID and its assets. A published pair may already exist. Record the observed state or mark it unknown. Never retry a write blindly. |

### ⚠️ Trap 3 — A release candidate is public

A pre-release is visible. Preserve Latest for stable downloads and compare its ID before and after the rehearsal. Use unique tags for the two scenarios. Never recycle a stable tag or modify a previous release to manufacture a negative case.

### File Structure Requirements

| Action | Paths |
|---|---|
| Update during implementation | `.github/workflows/release.yml`, `README.md`, `CLAUDE.md`, `docs/planning/linux-build-architecture.md` §5.13 |
| Record status and evidence | `docs/implementation/4-2-release-workflow.md`, `docs/implementation/sprint-status.yaml`, and the Windows result in `docs/implementation/2-3-ffmpeg-on-linux.md` |
| Reuse unchanged | `build.ps1`, `build.sh`, `tests/build-linux.sh`, both application projects and their output formats |
| Keep outside the delivered change | Disposable failure simulations, downloaded assets, build output and raw logs |

### Testing Requirements

#### Local verification before any tag

Run from the root of the implementation branch.

```bash
dotnet build MyScreenRecorder.sln -c Debug
dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
bash -n build.sh
bash tests/build-linux.sh
git diff --check origin/main...HEAD
git diff --check
```

- Review the actual workflow graph, tag trigger, permissions, script paths, action pins and final command order. Check that a failed or skipped build cannot reach publication. Inspect both stable and RC command arguments in a disposable copy using a recording `gh` stand-in. Never give the stand-in a live token.
- Exercise the actual release shell steps with temporary files and recorded responses for a missing/empty file, moved tag, existing draft, query failure, interrupted upload and incomplete remote asset list. The failing step must be identifiable. Assert no publish call, and no create call when the failure precedes creation. Verify that the valid fixture reaches publish only after draft verification.
- For each new negative test, remove its guard in an isolated copy and confirm that the expected assertion catches the change. Restore it and rerun. Keep the tests focused on release behavior. A mock cannot establish real Actions permissions, file transfer or public visibility.

#### GitHub acceptance (AC1)

Get explicit approval before any remote write. Agree on two unused `v…-rc…` tag names, their exact commit SHAs and the effects of each push. For each run, record the repository, tag, commit, run URL and attempt. Verify the starting tag and release are absent, including drafts. Capture the stable Latest ID before and after each run.

1. **Missing Linux artifact.** Use a disposable test-only revision of the candidate. Omit only the Linux upload step after a successful Linux build, leaving the release consumer untouched. This simulates the missing artifact without deleting anyone’s data. Confirm both builds finish successfully, the named Linux download fails, creation and publication never run, and the tag has no public release. Check the release listing after the run. A failed build, invalid token or pre-existing tag does not demonstrate this guard. Keep that test-only change out of the PR.
2. **Successful pair.** Use the unmodified candidate and the other fresh RC tag. Inspect the released pair, draft-to-public transition, title, generated notes and prerelease flag. Download both files into a fresh directory, compare SHA-256 with the producing jobs and inspect the tar listing against 4-1. Compare Latest IDs. Retain the release URL and EXE digest for AC2.

For the approved runs use the following inspection commands. Set `RUN_ID` and `ATTEMPT` from Actions and `TAG` to the actual successful test tag. Use the paginated list for absence checks. A failed request is inconclusive.

```bash
repo=TimmyGray/MyScreenRecorder
gh run view "$RUN_ID" --attempt "$ATTEMPT" --repo "$repo" --json headSha,conclusion,jobs,url
gh api "repos/$repo/releases/latest" --jq .id
gh api --paginate "repos/$repo/releases" --jq '.[] | [.id, .tag_name, .draft, .prerelease]'
gh release view "$TAG" --repo "$repo" --json tagName,name,isDraft,isPrerelease,assets,url
out=$(mktemp -d)
gh release download "$TAG" --repo "$repo" --dir "$out" --pattern MyScreenRecorder.exe --pattern MyScreenRecorder-linux-x64.tar.gz
sha256sum "$out/MyScreenRecorder.exe" "$out/MyScreenRecorder-linux-x64.tar.gz"
tar -tvzf "$out/MyScreenRecorder-linux-x64.tar.gz"
```

#### Windows smoke and Definition of Done (AC2)

Use the EXE from the successful test release. Verify its digest on Windows with `Get-FileHash .\MyScreenRecorder.exe -Algorithm SHA256`. Ask the user to run [W1–W9](../planning/epics-linux-build.md#4-windows-smoke-checklist-run-by-the-user) on real Windows, including launch with embedded ffmpeg, meters, pause/resume and both claps, REGION, ALL, cancel, WAV, close during REC and restored settings. Missing final claps alone follow the epic’s 5-8 exception. Record that observation separately.

Apply §3 of the epic. Keep the local build free of new warnings and the non-integration suite green. Record the negative controls, D7 review, documentation checks, real tag evidence and Windows report. This workflow-only story has no new Linux desktop smoke designation. No commit, push, tag, PR or release operation follows from this planning document alone.

### Previous Story Intelligence

- Story 4-1 verified names, modes and file bytes, rejected a bad FFmpeg checksum and fixed stale preview frames. Its offline checks cover packaging. The GitHub checks below cover delivery of the pair.
- PR #14 merged into `main` on 2026-12-28. The default microphone timing case also failed on its base. Keep that issue separate from the headless build and retain the existing audio thresholds.
- Epic 2 deferred Windows verification of the shared ffmpeg locator. Use the AC2 report for that follow-up and retain the original date of the waiver.

### Out of scope

No new release service, installer, alternate packaging path, permanent failure switch, automatic rollback or new CI trigger. Do not change the app, audio timing, the pinned Linux FFmpeg build or Windows packaging. Stable release publication requires its own approved tag.

### References

- [Source: `docs/planning/epics-linux-build.md` - §§1–4, Epic 4 and 5-8]
- [Source: `docs/planning/linux-build-architecture.md` - D2, D4, D11 and §5.13]
- [Source: `docs/implementation/4-1-build-sh-and-tarball.md` - AC1, Review Findings and QA retest] [Source: `docs/implementation/epic-2-retro-2026-12-04.md` - Action item 1]
- [Source: `.github/workflows/release.yml` at `7381075` - trigger and release command] [Source: `build.ps1`, `build.sh`, `src/MyScreenRecorder/MyScreenRecorder.csproj` - outputs and embedded ffmpeg]
- [Source: [GitHub workflow syntax](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax) - needs, concurrency and permissions] [Source: [contexts](https://docs.github.com/en/actions/reference/workflows-and-actions/contexts) - run attempt and event ref]
- [Source: [upload](https://github.com/actions/upload-artifact/blob/v7.0.2/action.yml) and [download](https://github.com/actions/download-artifact/blob/v8.0.2/action.yml) - artifact inputs]
- [Source: [gh release create](https://cli.github.com/manual/gh_release_create), [gh api](https://cli.github.com/manual/gh_api) and [gh release view](https://cli.github.com/manual/gh_release_view) - drafts, field types and asset inspection]
- [Source: [GitHub Releases API](https://docs.github.com/en/rest/releases/releases) - draft listings, update by ID and Latest] [Source: [Git references](https://docs.github.com/en/rest/git/refs#get-a-reference) and [tag objects](https://docs.github.com/en/rest/git/tags#get-a-tag) - commit binding]

## Dev Agent Record

Baseline `7381075d4075da7fde9375d5d1d8d886e976aacf` on `timmy/linux-4-2-release-workflow`. Local verification and both GitHub scenarios are complete. The user confirmed W1–W9 on the Windows release asset.

### Agent Model Used

Codex coordinated development. The implementation used `gpt-6.1-terra` and the independent review used `gpt-6.1-sol`.

### Debug Log References

Local verification on Linux, 2026-12-28. Logs and disposable fixtures are outside the repository in `4-2-release-workflow-verification-2026-12-28`.

```text
dotnet build MyScreenRecorder.sln -c Debug
Build succeeded.
    0 Warning(s)
    0 Error(s)

dotnet test --solution MyScreenRecorder.sln --filter-not-trait "Category=Integration"
Test run summary: Passed!
  total: 520
  failed: 0
  succeeded: 520
  skipped: 0

bash tests/build-linux.sh
tamper check passed
failure and font checks passed
publish preservation and symlink checks passed
```

- `bash -n` on both shell scripts, `actionlint` 1.7.12 on the workflow, the diff whitespace checks and the comparison of action inputs with the pinned manifests passed.
- Separate clean source trees produced a Linux archive via `./build.sh` and a win-x64 PE executable via `build.ps1` under PowerShell on Linux. The workflow's hash steps agreed with an independent SHA-256 calculation for each file. The archive had the expected four root entries and modes.
- The original Windows-only job failed the graph check. The new graph passed. Removing a dependency, making publication unconditional, changing attempt names, granting write access to a build or weakening artifact checks caused the corresponding checks to fail.
- The extracted release step ran with a recording CLI stand-in. Invalid files and hashes, a moved or missing tag, an existing release on a later page, invalid responses and failed queries stopped before creation. Incomplete uploads, changed draft identity or metadata and incorrect asset sets stopped before publication. Simulated ambiguous responses issued one PATCH and reported the verified public state or an unknown outcome.
- The real `gh` 2.108.0 client ran against a local HTTPS fixture with synthetic credentials. Stable and RC requests published the verified pair. RC requests passed `make_latest` as the string `"false"`. An interrupted upload left a draft. The replacement test attempted only the original ID and left the replacement unpublished.

### Review Findings

- [x] [Review][Patch] Publishing by tag could select a replacement draft after the last check. The original CLI published ID 13 with one file after checking ID 12. The approved ID-based PATCH received 404 for ID 12 in the same scenario. ID 13 stayed a draft.
- [x] [Review][Patch] A failed Linux hash command inside `echo` produced an empty output and a successful step. A separate assignment now stops the job before upload. The failing-command control and both real local files passed on retest.
- [x] [Review][Patch] Strengthened the disposable checks for each platform's file guards, attempt and permission settings, changed draft fields and an ambiguous publication response. Guard removals were tested in isolated copies.
- [x] [Review][Verify] Checked hosted artifact transfer, public visibility and Latest selection on GitHub. Windows runtime verification is tracked separately under AC2.

#### Agile QA · 2026-12-28

**PASS.** No findings detected in correctness, regressions, architecture, edge cases or test coverage for the agreed scope. Reviewed `381eea2` against `7381075`. The control commit `0896540` removes only the Linux upload step.

- Rechecked both existing Actions runs and their job logs. Downloaded the `rc.2` files separately from Actions and Releases. Both pairs matched byte for byte with `cmp`. The published SHA-256 values matched the job outputs. The archive had the expected contents and permissions.
- Ran the release step with a recording CLI stand-in and the real `gh` client against local HTTPS fixtures. A pre-existing draft on the second page blocked creation. An interrupted upload left the draft unpublished. A replacement draft did not receive the publication request. An ambiguous response did not trigger a second write.
- Verified stable release parameters locally. Only the RC scenarios ran on GitHub. The workflow checks used disposable fixtures as specified in this story.

### GitHub acceptance — 2026-12-28

The user approved both tag pushes in order in `TimmyGray/MyScreenRecorder`. Before each push the corresponding tag was absent and the authenticated release listing contained no matching draft or public release. The stable Latest was [v1.1.0](https://github.com/TimmyGray/MyScreenRecorder/releases/tag/v1.1.0), ID `417708516`, before and after each run.

| Tag and commit | Actions run | Observed outcome |
|---|---|---|
| `v1.2.0-rc.1` · [`0896540f716d680d650169d8891793d7a8d663c9`](https://github.com/TimmyGray/MyScreenRecorder/commit/0896540f716d680d650169d8891793d7a8d663c9) | [52323358676, attempt 1](https://github.com/TimmyGray/MyScreenRecorder/actions/runs/52323358676/attempts/1) | Expected failure. Both builds passed. The [release job](https://github.com/TimmyGray/MyScreenRecorder/actions/runs/52323358676/job/161824476652) downloaded `windows-1` and failed with `Artifact not found for name: linux-1`. The publication step was skipped. No draft or release appeared for this tag. |
| `v1.2.0-rc.2` · [`381eea2311c0aae4933b2c1e1a4bf6a7f3be88ef`](https://github.com/TimmyGray/MyScreenRecorder/commit/381eea2311c0aae4933b2c1e1a4bf6a7f3be88ef) | [52323921572, attempt 1](https://github.com/TimmyGray/MyScreenRecorder/actions/runs/52323921572/attempts/1) | Both builds and both downloads passed. The [release job](https://github.com/TimmyGray/MyScreenRecorder/actions/runs/52323921572/job/161826431009) published draft ID `501057757` as a [public pre-release](https://github.com/TimmyGray/MyScreenRecorder/releases/tag/v1.2.0-rc.2) with the tag as title, generated notes and exactly the two assets below. |

Both downloads from the published release matched their producing jobs' SHA-256 values.

| File | Bytes | SHA-256 |
|---|---:|---|
| `MyScreenRecorder.exe` | 109915891 | `28f0e6653f60132acd9f315f6363c516fc8f015da7152e45b5b7b64f6188f41e` |
| `MyScreenRecorder-linux-x64.tar.gz` | 109547434 | `50166f0af1b20eb97f89c78ef658d1f31756a50bfe387fbb641c9be33002f44b` |

The tar contained only `MyScreenRecorder` and `ffmpeg` (0755), plus `README.md` and `LICENSE-ffmpeg.txt` (0644). The archived README matched the tagged checkout byte for byte.

### Completion Notes List

- **AC1** — Passed locally and on GitHub. The missing artifact blocked publication and the complete pair reached the pre-release.
- **AC2** — On 2026-12-28 the user confirmed [W1–W9](../planning/epics-linux-build.md#4-windows-smoke-checklist-run-by-the-user) passed on Windows using the [EXE from v1.2.0-rc.2](https://github.com/TimmyGray/MyScreenRecorder/releases/download/v1.2.0-rc.2/MyScreenRecorder.exe). This closes the deferred Windows check from [story 2-3](2-3-ffmpeg-on-linux.md#debug-log-references). The hash above is from the independently downloaded release file.

#### Epic §3 checklist

| Item | Result |
|---|---|
| 1. Acceptance criteria | AC1 and AC2 passed as recorded above. |
| 2. Build | The Debug solution build passed without warnings. Both hosted builds also passed on each tag. |
| 3. Tests | The solution suite excluding Integration passed. This workflow-only change does not require the Linux desktop suite. |
| 4. Failure controls | Isolated copies with altered job dependencies, file, tag, digest, draft ID or asset checks failed the corresponding controls. |
| 5. D7 | No new source comments to review. |
| 6. Documentation | Updated the release instructions in README, CLAUDE and architecture §5.13. |
| 7. Windows | User confirmed W1–W9 on the published RC executable. |
| 8. Linux | No Linux desktop smoke is assigned to this story. Both packaging checks and the archive inspection passed. |
| 9. Git | The user authorized both local commits and the two sequential tag pushes. QA created no commits, tags or releases. |

### File List

- `.github/workflows/release.yml` (UPDATED — build, transfer, verify and publish both downloads)
- `README.md` (UPDATED — download, RC and retry instructions)
- `CLAUDE.md` (UPDATED — release commands and failure behavior)
- `docs/planning/linux-build-architecture.md` (UPDATED — §5.13 release and recovery contract)
- `docs/implementation/2-3-ffmpeg-on-linux.md` (UPDATED — record the deferred Windows result)
- `docs/implementation/4-1-build-sh-and-tarball.md` (UPDATED — record the merged prerequisite)
- `docs/implementation/4-2-release-workflow.md` (CREATED)
- `docs/implementation/sprint-status.yaml` (UPDATED — record the 2-3 follow-up, close 4-1 and track 4-2)

## Change Log

- 2026-12-28 — [PR #15](https://github.com/TimmyGray/MyScreenRecorder/pull/15) merged into `main` as `459675d` after review. Closed 4-2 and Epic 4.
- 2026-12-28 — Agile QA passed. Recorded the user’s Windows report and moved 4-2 to `review`.
- 2026-12-28 — Verified the missing-artifact case and the public RC pair on GitHub. Recorded the hashes for the Windows follow-up.
- 2026-12-28 — Implemented the two-platform workflow, changed publication to the verified release ID with user approval and recorded local verification.
- 2026-12-28 — Started implementation from the reviewed 4-2 plan. Real tag runs and Windows acceptance remain pending.
- 2026-12-28 — Prepared 4-2 from `7381075`. AC1 distinguishes a missing artifact from a failed build and records the user’s RC and Latest policy. AC2 makes D4 and the deferred 2-3 check explicit.
