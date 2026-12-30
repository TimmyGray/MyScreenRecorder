#!/usr/bin/env bash
set -euo pipefail

root=$(cd -- "$(dirname -- "$0")" && pwd)
cd "$root"

asset=ffmpeg-n9.0.2-39-g7adfbe40dc-linux64-gpl-9.0
sha=73e29a56974ae5a651133a04584c7483b21afe941e17dc91d79814a758b608d3
url="https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/autobuild-2026-10-31-12-59/$asset.tar.xz"

tmp=$(mktemp -d)
archive_tmp=
cleanup() {
    rm -rf -- "$tmp"
    if [[ -n $archive_tmp ]]; then
        rm -f -- "$archive_tmp"
    fi
}
trap cleanup EXIT

curl -q -fL --proto '=https' --proto-redir '=https' -o "$tmp/archive.tar.xz" "$url"
if ! printf '%s  %s\n' "$sha" "$tmp/archive.tar.xz" | sha256sum -c --status; then
    echo 'ERROR: ffmpeg archive checksum failed' >&2
    exit 1
fi

mkdir "$tmp/extract"
tar -xJf "$tmp/archive.tar.xz" -C "$tmp/extract" "$asset/bin/ffmpeg" "$asset/bin/ffprobe" "$asset/LICENSE.txt"
for file in "$tmp/extract/$asset/bin/ffmpeg" "$tmp/extract/$asset/bin/ffprobe" "$tmp/extract/$asset/LICENSE.txt"; do
    if [[ ! -f $file || -L $file || ! -s $file ]]; then
        echo "ERROR: invalid archive member: $file" >&2
        exit 1
    fi
done

if [[ -L tools || -L tools/linux || -L tools/linux/ffmpeg || -L tools/linux/ffprobe ]]; then
    echo "ERROR: tool paths must not be symlinks" >&2
    exit 1
fi
mkdir -p tools/linux
install -m 755 -T "$tmp/extract/$asset/bin/ffmpeg" tools/linux/ffmpeg
install -m 755 -T "$tmp/extract/$asset/bin/ffprobe" tools/linux/ffprobe

font=src/MyScreenRecorder/Assets/PressStart2P-Regular.ttf
if [[ ! -f $font ]]; then
    if curl -q -fL --proto '=https' --proto-redir '=https' -o "$tmp/font" 'https://github.com/google/fonts/raw/main/ofl/pressstart2p/PressStart2P-Regular.ttf' && [[ -s $tmp/font ]]; then
        mkdir -p "$(dirname -- "$font")"
        install -m 644 "$tmp/font" "$font"
    else
        echo 'WARNING: font download failed; using the default font' >&2
    fi
fi

dotnet test --solution MyScreenRecorder.sln --filter-not-trait 'Category=Integration'
dotnet publish src/MyScreenRecorder.Linux -c Release -r linux-x64 --self-contained \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:EnableCompressionInSingleFile=true -o "$tmp/publish"
cmp "$tmp/publish/ffmpeg" "$tmp/extract/$asset/bin/ffmpeg"
cmp tools/linux/ffmpeg "$tmp/extract/$asset/bin/ffmpeg"

if [[ -L dist || -L dist/linux || ( -e dist/linux && ! -d dist/linux ) ]]; then
    echo "ERROR: dist and dist/linux must be directories, not symlinks" >&2
    exit 1
fi
mkdir -p "$tmp/payload" dist/linux
install -m 755 "$tmp/publish/MyScreenRecorder" "$tmp/payload/MyScreenRecorder"
install -m 755 "$tmp/publish/ffmpeg" "$tmp/payload/ffmpeg"
install -m 644 README.md "$tmp/payload/README.md"
install -m 644 "$tmp/extract/$asset/LICENSE.txt" "$tmp/payload/LICENSE-ffmpeg.txt"

assets=(io.github.timmygray.MyScreenRecorder.{desktop,png})
for name in "${assets[@]}"; do
    file="packaging/linux/$name"
    if [[ ! -f $file || -L $file || ! -s $file ]]; then
        echo "ERROR: invalid asset: $file" >&2
        exit 1
    fi
    install -m 644 "$file" "$tmp/payload/$name"
done

archive_tmp=$(mktemp "$root/dist/.MyScreenRecorder-linux-x64.XXXXXXXX")
tar -czf "$archive_tmp" -C "$tmp/payload" MyScreenRecorder ffmpeg README.md LICENSE-ffmpeg.txt "${assets[@]}"
install -m 755 -T "$tmp/publish/MyScreenRecorder" dist/linux/MyScreenRecorder
install -m 755 -T "$tmp/publish/ffmpeg" dist/linux/ffmpeg
mv -fT -- "$archive_tmp" dist/MyScreenRecorder-linux-x64.tar.gz
archive_tmp=
echo "Built: $root/dist/MyScreenRecorder-linux-x64.tar.gz"
