$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = $PSScriptRoot
$tools = Join-Path $root 'tools'
$ffmpeg = Join-Path $tools 'ffmpeg.exe'
$font = Join-Path $root 'src\MyScreenRecorder\Assets\PressStart2P-Regular.ttf'
$url = 'https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip'
$archiveHash = 'b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd'
$member = 'ffmpeg-9.1-essentials_build/bin/ffmpeg.exe'
$exeHash = 'ed8f66cb877087a96f5bbb40a2944f0e764f2ad8870d5cb647360d912e62bc07'

function Get-Entry($path) {
    try { Get-Item -LiteralPath $path -Force -ErrorAction Stop }
    catch [System.Management.Automation.ItemNotFoundException] { return $null }
}
function Assert-Cache($path, $expected) {
    $entry = Get-Entry $path
    if ($null -eq $entry) { return $false }
    if ($entry.LinkType -or $entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -or ($entry.UnixMode -and -not $entry.UnixMode.StartsWith('-'))) {
        throw "Invalid ffmpeg cache at $path. Move it aside and rerun."
    }
    try { $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
    catch { throw "Cannot read ffmpeg cache at ${path}: $_" }
    if ($actual -ne $expected) {
        throw "ffmpeg cache SHA-256 mismatch at $path. Expected $expected, actual $actual. Move it aside and rerun."
    }
    return $true
}

$toolsEntry = Get-Entry $tools
if ($null -ne $toolsEntry -and ($toolsEntry.LinkType -or -not $toolsEntry.PSIsContainer -or ($toolsEntry.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
    throw "Invalid tools directory at $tools"
}
New-Item -ItemType Directory -Force -Path $tools | Out-Null
$cached = Assert-Cache $ffmpeg $exeHash
$stage = Join-Path $tools ('.build-windows-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -ErrorAction Stop | Out-Null
try {
    if ($PSVersionTable.PSEdition -eq 'Desktop') { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 }
    if (-not $cached) {
        $zip = Join-Path $stage 'ffmpeg.zip'
        $stagedExe = Join-Path $stage 'ffmpeg.exe'
        Write-Host 'Downloading ffmpeg...'
        try { Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing }
        catch { throw "ffmpeg download failed: $_" }
        try { $actual = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash }
        catch { throw "Cannot hash ffmpeg archive: $_" }
        if ($actual -ne $archiveHash) { throw "ffmpeg archive SHA-256 mismatch. Expected $archiveHash, actual $actual" }
        try {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $archive = [IO.Compression.ZipFile]::OpenRead($zip)
            try {
                $entries = @($archive.Entries | Where-Object { [string]::Equals($_.FullName, $member, [StringComparison]::Ordinal) })
                if ($entries.Count -ne 1) { throw 'Expected ffmpeg archive member is missing or invalid' }
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], $stagedExe)
            } finally { $archive.Dispose() }
        } catch { throw "ffmpeg extraction failed: $_" }
        if ((Get-FileHash -LiteralPath $stagedExe -Algorithm SHA256).Hash -ne $exeHash) { throw 'Extracted ffmpeg SHA-256 mismatch' }
        try { [IO.File]::Move($stagedExe, $ffmpeg) }
        catch { throw "ffmpeg installation failed at ${ffmpeg}: $_" }
    }
    $fontMissing = -not (Test-Path -LiteralPath $font)
    if ($fontMissing) {
        Write-Host 'Downloading font...'
        try {
            Invoke-WebRequest -Uri 'https://github.com/google/fonts/raw/main/ofl/pressstart2p/PressStart2P-Regular.ttf' -OutFile $font -UseBasicParsing
        } catch {
            Write-Warning 'Font download failed; the UI will fall back to Consolas.'
            if (Test-Path -LiteralPath $font) { Remove-Item -LiteralPath $font -Force }
        }
    }
    if (-not $cached -or $fontMissing) {
        if (-not (Assert-Cache $ffmpeg $exeHash)) { throw 'Installed ffmpeg is missing' }
    }
    dotnet publish (Join-Path $root 'src\MyScreenRecorder') -c Release -o (Join-Path $root 'dist') --artifacts-path (Join-Path $stage 'artifacts')
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
} finally {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
Write-Host ('Built: ' + (Join-Path $root 'dist\MyScreenRecorder.exe'))
