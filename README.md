# MyScreenRecorder

Record your screen, microphone and speaker audio in one file on Windows or Linux.

## Downloads

Open the [latest stable release](https://github.com/TimmyGray/MyScreenRecorder/releases/latest) and choose the file for your system under **Assets**.

- **Windows** — Download `MyScreenRecorder.exe` and double-click it. Requires 64-bit Windows 10 version 2004 or newer. The exe is unsigned, so SmartScreen may ask you to click *More info* then *Run anyway*.
- **Linux x64 with X11** — Download `MyScreenRecorder-linux-x64.tar.gz` and follow [Linux build and run](#linux-build-and-run). Older Windows-only releases do not include this archive.

For a release candidate, open [all releases](https://github.com/TimmyGray/MyScreenRecorder/releases), find the requested `-rc` tag marked **Pre-release** and download the asset from that entry. For Windows testing, use the EXE from that exact tag.

## Releasing

Push a fresh version tag matching `v*` on the commit to release. GitHub Actions builds Windows and Linux separately and publishes one release after both downloads have been verified in a draft. Tags matching `v*-rc*` produce public pre-releases and leave the stable **Latest** selection unchanged.

If publication is interrupted, check the tag on GitHub before retrying. The workflow stops if a draft or published release already exists for that tag. If neither exists and the tag still points to the intended commit, rerun **all jobs** so both files come from the same attempt.

## Windows build

Requires the .NET 10 SDK. Run:

```powershell
.\build.ps1
```

The script embeds [Gyan FFmpeg 9.1 Essentials](https://github.com/GyanD/codexffmpeg/releases/tag/9.1) in the self-contained `dist\MyScreenRecorder.exe`. Each publish uses fresh build intermediates.

- On the first download, the script checks the ZIP's SHA-256 before extraction and verifies the exact `ffmpeg.exe` member before installing it in `tools/`.
- The script reuses a matching `tools/ffmpeg.exe`. If it rejects the cache, move the file aside and rerun `.\build.ps1`. Use a real directory for `tools` and a regular file for `ffmpeg.exe`. Leave the build inputs unchanged until publishing finishes.
- Even with ffmpeg cached, NuGet restore or a missing pixel font can require network access. The script tries to download the missing font into `src/MyScreenRecorder/Assets/` and warns if that download fails.

To update ffmpeg, review the upstream release, asset and published digest. Verify the downloaded ZIP, inspect the exact member and calculate its digest. Update the version, URL, member, both pins, tests and these instructions together, then repeat the [package checks](docs/implementation/5-6-pin-windows-ffmpeg.md#required-windows-package-verification). Keep the expected hashes in the script so a build never takes them from the download.

## Controls

On Windows, double-click `dist\MyScreenRecorder.exe`.

- SOURCE: one monitor, ALL monitors, or a drawn REGION
- MIC / SPEAKER: pick a device or NONE; both are mixed into the recording
- QUALITY: video 480P / 720P / 1080P (never upscaled), audio AAC 128K / AAC 256K / WAV
- REC / PAUSE / STOP / CANCEL: pause and resume any number of times into one output file; CANCEL discards the recording after a confirmation

## Windows files

- Recordings: `%USERPROFILE%\Videos\MyScreenRecorder\REC_yyyy-MM-dd_HH-mm-ss.mp4` (`.mkv` for WAV audio)
- In-progress segments: `%USERPROFILE%\Videos\MyScreenRecorder\.parts\<timestamp>\` (crash-tolerant MKV chunks, merged and deleted on STOP)
- Settings: `%APPDATA%\MyScreenRecorder\settings.json`
- Extracted ffmpeg: `%LOCALAPPDATA%\MyScreenRecorder\`

## Linux build and run

If you already have the archive, extract it into an empty directory, keep `ffmpeg` beside `MyScreenRecorder` and run `./MyScreenRecorder` from there. The archive includes the .NET runtime. Direct startup needs no menu setup or menu tool.

To build from source on x86-64 Linux, use the .NET 10 SDK, Bash, curl, GNU tar with xz and gzip, coreutils (including `sha256sum`), `cmp` from diffutils, util-linux `setpriv` with `--pdeathsig`, and `/bin/sh`. Each build downloads FFmpeg and verifies its SHA-256 before extraction. A clean build also needs NuGet access. The script downloads the font only if the local copy is missing.

```bash
./build.sh
package_dir=$(mktemp -d)
tar -xzf dist/MyScreenRecorder-linux-x64.tar.gz -C "$package_dir"
cd "$package_dir"
./MyScreenRecorder
```

### Applications menu

The archive also contains `io.github.timmygray.MyScreenRecorder.desktop` and the matching `io.github.timmygray.MyScreenRecorder.png` icon. Extracting it outside the applications directory does not register a menu entry. To add one for your account, install `desktop-file-utils`, extract to a separate persistent directory such as `~/Apps/MyScreenRecorder` and run this Bash block from that directory. Keep the executable, `ffmpeg` and icon together.

The recipe supports spaces but rejects control characters, double quotes, backslashes, dollar signs, backticks, percent signs and equals signs in the extraction path. Move the folder to a supported path if needed.

```bash
(
  set -e
  package_dir=$PWD
  entry=io.github.timmygray.MyScreenRecorder.desktop
  icon=io.github.timmygray.MyScreenRecorder.png
  data_dir=${XDG_DATA_HOME:-$HOME/.local/share}
  case $package_dir in
    *[[:cntrl:]]*|*'"'*|*'\'*|*'$'*|*'`'*|*'%'*|*'='*)
      echo 'Unsupported extraction path. Move the folder and retry.' >&2
      exit 1
      ;;
  esac
  if [[ $data_dir != /* || ! -x $package_dir/MyScreenRecorder ||
        ! -x $package_dir/ffmpeg || ! -s $package_dir/$entry ||
        ! -s $package_dir/$icon ]]; then
    echo 'Invalid data directory or missing package files.' >&2
    exit 1
  fi
  if [[ -L $data_dir || -L $data_dir/applications ||
        -L $data_dir/applications/$entry ]]; then
    echo 'Symlink destination refused.' >&2
    exit 1
  fi
  if [[ $package_dir/$entry -ef $data_dir/applications/$entry ]]; then
    echo 'Use a separate extraction directory and retry.' >&2
    exit 1
  fi
  mkdir -p -- "$data_dir/applications"
  if [[ ! -O $data_dir || ! -O $data_dir/applications ]]; then
    echo 'Data directory must belong to you.' >&2
    exit 1
  fi
  env -u DESKTOP_FILE_VENDOR desktop-file-install --dir="$data_dir/applications" --mode=0644 \
    --set-key=Exec --set-value="\"$package_dir/MyScreenRecorder\"" \
    --set-icon="$package_dir/$icon" "$package_dir/$entry"
)
```

Repeating the block after moving the folder updates the same launcher. To remove the launcher without removing the extracted files, settings or recordings, run the following. It recognizes the installed copy by its quoted absolute executable path and leaves it alone if a `MyScreenRecorder` file is beside it in the applications directory.

```bash
data_dir=${XDG_DATA_HOME:-$HOME/.local/share}
entry="$data_dir/applications/io.github.timmygray.MyScreenRecorder.desktop"
if [[ $data_dir == /* && -f $entry && ! -L $entry &&
      ! -e $data_dir/applications/MyScreenRecorder && ! -L $data_dir/applications/MyScreenRecorder ]] &&
   grep -Eq '^Exec="/.*/MyScreenRecorder"$' "$entry"; then
  rm -- "$entry"
fi
```

### Linux requirements

- **Desktop** — x86-64 Linux with glibc 2.28 or newer, Xorg/X11, libX11, libxcb and fontconfig. Wayland sessions are unsupported. Without `DISPLAY` the application exits with an error. Only one instance can run per effective user in a Linux network namespace.
- **Recording and live preview** — `setpriv` with `--pdeathsig` and `/bin/sh`.
- **Monitor numbers and REGION borders** — libXext and SHAPE input support 1.1 or later. If indicators are unavailable and the app confirms they are gone, it warns you and keeps recording available when the other requirements are met. If removal is uncertain, it blocks starting a recording.
- **Audio** — PulseAudio or PipeWire with PulseAudio compatibility, `libpulse.so.0` for device discovery and `libpulse-simple.so.0` for capture. The recorder works without `pactl`. If device discovery fails, the window shows `ERROR: PulseAudio device discovery failed`. You can still record video with both audio selectors set to `NONE`.
- **OPEN** — Install `xdg-open` for opening the recordings folder. File selection also needs a desktop file manager that supports `org.freedesktop.FileManager1.ShowItems` on the session bus.

Recordings normally go to `~/Videos/MyScreenRecorder`. Settings are stored in `$XDG_CONFIG_HOME/MyScreenRecorder/settings.json` (usually `~/.config/MyScreenRecorder/settings.json`).

After STOP, press **OPEN** to highlight the saved file in its folder. The app remembers that file until you start another recording or restart the app. If there is no saved file to select or the file is gone, OPEN takes you straight to the folder. If selection fails or the app gets no reply within two seconds, it tries to open the folder automatically. A delayed response may leave you with two windows.

### Restarting after a crash

On X11 the app checks once for a recording left running by a previous instance. It allows up to two seconds for recovery, including time for ffmpeg to finish on its own. It can ask a marked recording to quit only when the previous owner is gone, the user, namespaces, ffmpeg file and recording folder match, and the original input pipe is still available. Older unmarked recordings are left alone. Recovery leaves your files in place. Check the hidden `.parts` folder for unfinished recordings.

- **Could not check for a previous recording** means inspection was incomplete. Check for an earlier capture before using REC. The warning alone leaves the controls available.
- **Previous recording may still be active** means the app could not confirm that an earlier capture or its launch has ended. REC, preview, REGION and monitor indicators stay off. Check the previous recording, wait for it to finish and restart MyScreenRecorder to check again.

The package uses this [FFmpeg build](https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/tag/autobuild-2026-10-31-12-59), based on [n9.0.2](https://github.com/FFmpeg/FFmpeg/tree/n9.0.2) at [revision 7adfbe40dc](https://github.com/FFmpeg/FFmpeg/commit/7adfbe40dcde598f93a6963d2f7b22cd75202ccc). The archive includes its GPLv3 license in `LICENSE-ffmpeg.txt`.
