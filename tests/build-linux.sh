#!/usr/bin/env bash
set -euo pipefail
root=$(cd -- "$(dirname -- "$0")/.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT
asset=ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0
mkdir -p "$tmp/repo/tools/linux" "$tmp/repo/dist" "$tmp/bin" "$tmp/input/$asset/bin" "$tmp/repo/src/MyScreenRecorder/Assets"
printf old > "$tmp/repo/tools/linux/ffmpeg"
printf old > "$tmp/repo/tools/linux/ffprobe"
printf old > "$tmp/repo/dist/MyScreenRecorder-linux-x64.tar.gz"
printf executable > "$tmp/input/$asset/bin/ffmpeg"
printf probe > "$tmp/input/$asset/bin/ffprobe"
printf license > "$tmp/input/$asset/LICENSE.txt"
/bin/tar -cJf "$tmp/valid.tar.xz" -C "$tmp/input" "$asset"
mkdir "$tmp/work"
export TMPDIR="$tmp/work" FIXTURE="$tmp/valid.tar.xz" LOG="$tmp/log"
export PATH="$tmp/bin:$PATH"
cat > "$tmp/bin/curl" <<'STUB'
#!/usr/bin/env bash
printf 'curl\n' >> "$LOG"
while (($#)); do if [[ $1 == -o ]]; then out=$2; shift 2; else last=$1; shift; fi; done
if [[ $last == *PressStart2P* ]]; then printf partial > "$out"; exit 1; fi
cp "$FIXTURE" "$out"
[[ ${FAIL:-} != download ]] || exit 1
STUB
cat > "$tmp/bin/dotnet" <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$1" >> "$LOG"
case $1 in
  test)
    if [[ $# != 5 || $2 != --solution || $3 != MyScreenRecorder.sln ||
          $4 != --filter-not-trait || $5 != Category=Integration ]]; then
      printf 'invalid test arguments\n' >> "$LOG"; exit 1
    fi
    [[ ${FAIL:-} != test ]] || exit 1
    ;;
  publish)
    if [[ $# != 12 || $2 != src/MyScreenRecorder.Linux || $3 != -c || $4 != Release ||
          $5 != -r || $6 != linux-x64 || $7 != --self-contained ||
          $8 != -p:PublishSingleFile=true || $9 != -p:IncludeNativeLibrariesForSelfExtract=true ||
          ${10} != -p:EnableCompressionInSingleFile=true || ${11} != -o ||
          ${12} != "$TMPDIR"/tmp.*/publish || ! -d ${12%/publish} ||
          ${12%/publish} != "$TMPDIR"/"$(basename -- "${12%/publish}")" ]]; then
      printf 'invalid publish arguments\n' >> "$LOG"; exit 1
    fi
    mkdir -p "${12}"
    printf app > "${12}/MyScreenRecorder"
    cp tools/linux/ffmpeg "${12}/ffmpeg"
    if [[ ${FAIL:-} == wrong-published ]]; then printf wrong > "${12}/ffmpeg"; fi
    if [[ ${FAIL:-} == wrong-installed ]]; then printf wrong > tools/linux/ffmpeg; fi
    [[ ${FAIL:-} != publish ]] || exit 1
    ;;
  *) printf 'unexpected dotnet command\n' >> "$LOG"; exit 1 ;;
esac
STUB
cat > "$tmp/bin/tar" <<'STUB'
#!/usr/bin/env bash
printf 'tar %s\n' "$1" >> "$LOG"
if [[ ${FAIL:-} == archive && $1 == -czf ]]; then exit 1; fi
exec /bin/tar "$@"
STUB
chmod +x "$tmp/bin/"*
set_digest() {
  local digest
  digest=$(sha256sum "$1" | cut -d' ' -f1)
  sed -E "s/^sha=[0-9a-f]{64}$/sha=$digest/" "$root/build.sh" > "$tmp/repo/build.sh"
}
expect_failure() {
  local scenario=$1
  : > "$LOG"
  if bash "$tmp/repo/build.sh" > "$tmp/out" 2> "$tmp/err"; then
    echo "$scenario failure accepted" >&2
    exit 1
  fi
  if grep -qE "^(invalid .* arguments|unexpected dotnet command)$" "$LOG"; then cat "$LOG" >&2; exit 1; fi
  if grep -q 'Built:' "$tmp/out" "$tmp/err"; then
    echo "premature success: $scenario" >&2
    exit 1
  fi
}
cp "$root/build.sh" "$tmp/repo/build.sh"
expect_failure tamper
if ! grep -qi checksum "$tmp/err"; then echo 'missing checksum diagnostic' >&2; exit 1; fi
[[ $(cat "$LOG") == curl ]]
[[ $(cat "$tmp/repo/tools/linux/ffmpeg") == old && $(cat "$tmp/repo/tools/linux/ffprobe") == old && $(cat "$tmp/repo/dist/MyScreenRecorder-linux-x64.tar.gz") == old ]]
echo 'tamper check passed'
set_digest "$FIXTURE"
printf readme > "$tmp/repo/README.md"
for stage in download test publish archive wrong-published wrong-installed; do
  export FAIL=$stage
  expect_failure "$stage"
  unset FAIL
  [[ $(cat "$tmp/repo/dist/MyScreenRecorder-linux-x64.tar.gz") == old ]]
  if [[ $stage != download ]]; then
    if [[ -e $tmp/repo/src/MyScreenRecorder/Assets/PressStart2P-Regular.ttf ]]; then echo "partial font retained: $stage" >&2; exit 1; fi
    if ! grep -q 'WARNING: font download failed' "$tmp/err"; then echo "missing font warning: $stage" >&2; exit 1; fi
  fi
  case $stage in
    download) expected=$'curl' ;;
    test) expected=$'curl\ntar -xJf\ncurl\ntest' ;;
    publish) expected=$'curl\ntar -xJf\ncurl\ntest\npublish' ;;
    archive) expected=$'curl\ntar -xJf\ncurl\ntest\npublish\ntar -czf' ;;
    wrong-published|wrong-installed) expected=$'curl\ntar -xJf\ncurl\ntest\npublish' ;;
  esac
  if [[ $(cat "$LOG") != "$expected" ]]; then echo "unexpected sequence: $stage" >&2; exit 1; fi
done
: > "$LOG"
PATH="$tmp/bin:$PATH" bash "$tmp/repo/build.sh" > "$tmp/out" 2> "$tmp/err"
grep -q 'WARNING: font download failed' "$tmp/err"
[[ ! -e "$tmp/repo/src/MyScreenRecorder/Assets/PressStart2P-Regular.ttf" ]]
mkdir "$tmp/package"
/bin/tar -xpzf "$tmp/repo/dist/MyScreenRecorder-linux-x64.tar.gz" -C "$tmp/package"
[[ $(find "$tmp/package" -mindepth 1 -maxdepth 1 -printf '%f\n' | LC_ALL=C sort) == $'LICENSE-ffmpeg.txt\nMyScreenRecorder\nREADME.md\nffmpeg' ]]
for file in MyScreenRecorder ffmpeg; do [[ -f $tmp/package/$file && ! -L $tmp/package/$file && $(stat -c %a "$tmp/package/$file") == 755 ]]; done
for file in README.md LICENSE-ffmpeg.txt; do [[ -f $tmp/package/$file && ! -L $tmp/package/$file && $(stat -c %a "$tmp/package/$file") == 644 ]]; done
printf app | cmp - "$tmp/package/MyScreenRecorder"
cmp "$tmp/input/$asset/bin/ffmpeg" "$tmp/package/ffmpeg"
cmp "$tmp/repo/README.md" "$tmp/package/README.md"
cmp "$tmp/input/$asset/LICENSE.txt" "$tmp/package/LICENSE-ffmpeg.txt"
echo 'failure and font checks passed'
cp "$tmp/repo/dist/MyScreenRecorder-linux-x64.tar.gz" "$tmp/previous.tar.gz"
for kind in empty symlink; do
  rm "$tmp/input/$asset/bin/ffprobe"
  if [[ $kind == empty ]]; then : > "$tmp/input/$asset/bin/ffprobe"; else ln -s ffmpeg "$tmp/input/$asset/bin/ffprobe"; fi
  /bin/tar -cJf "$tmp/invalid.tar.xz" -C "$tmp/input" "$asset"
  set_digest "$tmp/invalid.tar.xz"
  FIXTURE="$tmp/invalid.tar.xz" expect_failure "$kind member"
  grep -q 'invalid archive member' "$tmp/err"
  cmp "$tmp/previous.tar.gz" "$tmp/repo/dist/MyScreenRecorder-linux-x64.tar.gz"
  [[ $(cat "$LOG") == $'curl\ntar -xJf' ]]
done
rm "$tmp/input/$asset/bin/ffprobe"
printf probe > "$tmp/input/$asset/bin/ffprobe"
set_digest "$FIXTURE"
printf unrelated > "$tmp/repo/dist/linux/unrelated"
printf stale > "$tmp/repo/dist/linux/ffmpeg"
printf other > "$tmp/repo/dist/other"
PATH="$tmp/bin:$PATH" bash "$tmp/repo/build.sh" > "$tmp/out" 2> "$tmp/err"
[[ $(cat "$tmp/repo/dist/linux/unrelated") == unrelated && $(cat "$tmp/repo/dist/other") == other ]]
cmp "$tmp/repo/dist/linux/ffmpeg" "$tmp/input/$asset/bin/ffmpeg"
mv "$tmp/repo/dist/linux" "$tmp/repo/dist/owned-linux"
ln -s "$tmp/repo/dist/owned-linux" "$tmp/repo/dist/linux"
expect_failure "symlinked publish directory"
grep -q 'dist and dist/linux' "$tmp/err"
echo 'publish preservation and symlink checks passed'
