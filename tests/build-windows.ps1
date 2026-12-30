$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$script = Get-Content -LiteralPath (Join-Path $root 'build.ps1') -Raw
$pins = @(
    'https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip'
    'ffmpeg-9.1-essentials_build/bin/ffmpeg.exe'
    'b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd'
    'ed8f66cb877087a96f5bbb40a2944f0e764f2ad8870d5cb647360d912e62bc07'
)
foreach ($pin in $pins) {
    if (-not $script.Contains($pin)) { throw "Missing production pin: $pin" }
}
Write-Host 'Production pins verified'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('msr windows ' + [guid]::NewGuid().ToString('N'))
try {
    $repo = Join-Path $temp 'repo with spaces [literal]'
    $tools = Join-Path $repo 'tools'
    $assets = Join-Path $repo 'src/MyScreenRecorder/Assets'
    New-Item -ItemType Directory -Path $tools, $assets, (Join-Path $repo 'dist') -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $assets 'PressStart2P-Regular.ttf'), 'font')
    [IO.File]::WriteAllText((Join-Path $repo 'dist/MyScreenRecorder.exe'), 'old output')
    New-Item -ItemType Directory -Path (Join-Path $tools 'ffmpeg_extract') | Out-Null
    [IO.File]::WriteAllText((Join-Path $tools 'ffmpeg_extract/ffmpeg.exe'), 'old decoy')
    [IO.File]::WriteAllText((Join-Path $tools 'ffmpeg.zip'), 'sentinel')
    $fixture = Join-Path $temp 'fixture.zip'
    $archive = [IO.Compression.ZipFile]::Open($fixture, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in @('other/ffmpeg.exe', 'ffmpeg-9.1-essentials_build/bin/ffmpeg.exe')) {
            $entry = $archive.CreateEntry($name)
            $writer = [IO.StreamWriter]::new($entry.Open())
            try { $writer.Write($(if ($name.StartsWith('other')) { 'decoy' } else { 'fixture executable' })) } finally { $writer.Dispose() }
        }
    } finally { $archive.Dispose() }
    $expectedExe = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes('fixture executable'))).ToLowerInvariant()
    $expectedZip = (Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash.ToLowerInvariant()
    foreach ($pair in @(@($pins[2], $expectedZip), @($pins[3], $expectedExe))) {
        if ([regex]::Matches($script, [regex]::Escape($pair[0])).Count -ne 1) { throw 'Expected one digest substitution' }
        $script = $script.Replace($pair[0], $pair[1])
    }
    [IO.File]::WriteAllText((Join-Path $repo 'build.ps1'), $script)
    $runner = @'
function Invoke-WebRequest {
    param($Uri, $OutFile, [switch]$UseBasicParsing)
    if ($Uri -like '*PressStart2P-Regular.ttf') {
        Add-Content -LiteralPath $env:MSR_LOG -Value 'font'
        [IO.File]::WriteAllText($OutFile, 'partial font')
        if ($env:MSR_MODE -eq 'font-remove-cache') { Remove-Item -LiteralPath $env:MSR_CACHE }
        throw 'font transfer failed'
    }
    Add-Content -LiteralPath $env:MSR_LOG -Value ("download|$Uri")
    if ($env:MSR_MODE -eq 'partial') {
        $bytes = [IO.File]::ReadAllBytes($env:MSR_FIXTURE)
        [IO.File]::WriteAllBytes($OutFile, $bytes[0..7])
        throw 'partial transfer'
    }
    Copy-Item -LiteralPath $env:MSR_FIXTURE -Destination $OutFile
    if ($env:MSR_MODE -eq 'compete') { [IO.File]::WriteAllText($env:MSR_CACHE, 'competitor') }
}
function Get-FileHash {
    param($LiteralPath, $Algorithm)
    if ($env:MSR_MODE -eq 'fifo' -and $LiteralPath -eq $env:MSR_CACHE) { throw 'FIFO hash attempted' }
    if ($env:MSR_MODE -eq 'corrupt-installed' -and $LiteralPath -eq $env:MSR_CACHE) { [IO.File]::WriteAllText($LiteralPath, 'corrupted after install') }
    Microsoft.PowerShell.Utility\Get-FileHash -LiteralPath $LiteralPath -Algorithm $Algorithm
}
function Add-Type {
    param($AssemblyName)
    Add-Content -LiteralPath $env:MSR_LOG -Value 'extract'
    Microsoft.PowerShell.Utility\Add-Type -AssemblyName $AssemblyName
}
function dotnet {
    Add-Content -LiteralPath $env:MSR_LOG -Value ($args -join '|')
    $expected = @('publish', $env:MSR_PROJECT, '-c', 'Release', '-o', $env:MSR_DIST, '--artifacts-path')
    if ($args.Count -ne 8) { throw 'Invalid publish arguments' }
    for ($i = 0; $i -lt $expected.Count; $i++) {
        if ($args[$i] -cne $expected[$i]) { throw 'Invalid publish arguments' }
    }
    $stage = Split-Path -Parent $args[7]
    if ((Split-Path -Leaf $args[7]) -cne 'artifacts' -or
        (Split-Path -Parent $stage) -cne $env:MSR_TOOLS -or
        -not (Split-Path -Leaf $stage).StartsWith('.build-windows-') -or
        -not (Test-Path -LiteralPath $stage -PathType Container)) { throw 'Invalid artifacts directory' }
    if ((Get-FileHash -LiteralPath $env:MSR_CACHE -Algorithm SHA256).Hash -ne $env:MSR_EXEHASH) { throw 'Incorrect publish payload' }
    $global:LASTEXITCODE = if ($env:MSR_MODE -eq 'publish') { 1 } else { 0 }
}
Set-Location -LiteralPath $env:MSR_WORK
try { & $env:MSR_SCRIPT } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }
'@
    $runnerPath = Join-Path $temp 'runner.ps1'
    [IO.File]::WriteAllText($runnerPath, $runner)
    $env:MSR_LOG = Join-Path $temp 'log'
    $env:MSR_FIXTURE = $fixture
    $env:MSR_CACHE = Join-Path $tools 'ffmpeg.exe'
    $env:MSR_SCRIPT = Join-Path $repo 'build.ps1'
    $env:MSR_EXEHASH = $expectedExe
    $env:MSR_WORK = $temp
    $env:MSR_PROJECT = Join-Path $repo 'src/MyScreenRecorder'
    $env:MSR_DIST = Join-Path $repo 'dist'
    $env:MSR_TOOLS = $tools
    $pwsh = (Get-Process -Id $PID).Path
    function Run-Build($mode, $success, $diagnostic) {
        $env:MSR_MODE = $mode
        Remove-Item -LiteralPath $env:MSR_LOG -Force -ErrorAction SilentlyContinue
        $output = & $pwsh -NoProfile -File $runnerPath 2>&1 | Out-String
        if (($LASTEXITCODE -eq 0) -ne $success) { throw "Unexpected exit for $mode`n$output" }
        if ($diagnostic -and $output -notmatch $diagnostic) { throw "Missing diagnostic for $mode`n$output" }
        if (-not $success -and $output -match 'Built:') { throw "Premature success for $mode" }
        if ([IO.File]::ReadAllText((Join-Path $repo 'dist/MyScreenRecorder.exe')) -ne 'old output') { throw 'Previous output changed' }
        if ([IO.File]::ReadAllText((Join-Path $tools 'ffmpeg.zip')) -ne 'sentinel' -or [IO.File]::ReadAllText((Join-Path $tools 'ffmpeg_extract/ffmpeg.exe')) -ne 'old decoy') { throw 'Unrelated files changed' }
        $events = @(if (Test-Path -LiteralPath $env:MSR_LOG) { Get-Content -LiteralPath $env:MSR_LOG })
        if (-not $success -and $mode -ne 'publish' -and @($events | Where-Object { $_ -like 'publish|*' }).Count) { throw "Unexpected publish for $mode" }
        if ($mode -in @('directory', 'link', 'wrong', 'empty', 'same-size', 'unreadable', 'fifo') -and $events.Count) { throw "Unexpected work for $mode" }
        if ($mode -in @('partial', 'archive') -and $events -contains 'extract') { throw "Unexpected extraction for $mode" }
        if (@(Get-ChildItem -LiteralPath $tools -Filter '.build-windows-*' -Force).Count) { throw "Staging remains for $mode" }
        Write-Host "Checked $mode"
        return $output
    }
    $null = Run-Build 'partial' $false 'download failed'
    if (Test-Path -LiteralPath $env:MSR_CACHE) { throw 'Partial download installed cache' }
    $wrongFixture = Join-Path $temp 'wrong.zip'
    Copy-Item -LiteralPath $fixture -Destination $wrongFixture
    $wrongZip = [IO.Compression.ZipFile]::Open($wrongFixture, [IO.Compression.ZipArchiveMode]::Update)
    try { $null = $wrongZip.CreateEntry('extra') } finally { $wrongZip.Dispose() }
    $env:MSR_FIXTURE = $wrongFixture
    $null = Run-Build 'archive' $false 'archive SHA-256 mismatch'
    if (Test-Path -LiteralPath $env:MSR_CACHE) { throw 'Wrong archive installed cache' }
    $env:MSR_FIXTURE = $fixture
    New-Item -ItemType Directory -Path $env:MSR_CACHE | Out-Null
    $null = Run-Build 'directory' $false 'Invalid ffmpeg cache'
    if (-not (Test-Path -LiteralPath $env:MSR_CACHE -PathType Container)) { throw 'Cache directory changed' }
    Remove-Item -LiteralPath $env:MSR_CACHE
    try { New-Item -ItemType SymbolicLink -Path $env:MSR_CACHE -Target (Join-Path $temp 'missing') -ErrorAction Stop | Out-Null }
    catch { Write-Host 'Symbolic link fixture unavailable' }
    if (Get-Item -LiteralPath $env:MSR_CACHE -Force -ErrorAction SilentlyContinue) {
        $null = Run-Build 'link' $false 'Invalid ffmpeg cache'
        if (-not (Get-Item -LiteralPath $env:MSR_CACHE -Force).LinkType) { throw 'Cache link changed' }
        Remove-Item -LiteralPath $env:MSR_CACHE
        $linkTarget = Join-Path $temp 'cache target'
        [IO.File]::WriteAllText($linkTarget, 'fixture executable')
        New-Item -ItemType SymbolicLink -Path $env:MSR_CACHE -Target $linkTarget -ErrorAction Stop | Out-Null
        $null = Run-Build 'link' $false 'Invalid ffmpeg cache'
        if (-not (Get-Item -LiteralPath $env:MSR_CACHE -Force).LinkType -or [IO.File]::ReadAllText($linkTarget) -cne 'fixture executable') { throw 'Cache link or target changed' }
        Remove-Item -LiteralPath $env:MSR_CACHE
        $realTools = Join-Path $temp 'real tools'
        Move-Item -LiteralPath $tools -Destination $realTools
        try {
            New-Item -ItemType SymbolicLink -Path $tools -Target $realTools -ErrorAction Stop | Out-Null
            foreach ($target in @($realTools, (Join-Path $temp 'missing-tools'))) {
                if ($target -ne $realTools) {
                    Remove-Item -LiteralPath $tools -Force
                    New-Item -ItemType SymbolicLink -Path $tools -Target $target -ErrorAction Stop | Out-Null
                }
                Remove-Item -LiteralPath $env:MSR_LOG -Force -ErrorAction SilentlyContinue
                $env:MSR_MODE = 'tools-link'
                $output = & $pwsh -NoProfile -File $runnerPath 2>&1 | Out-String
                if ($LASTEXITCODE -eq 0 -or $output -notmatch 'Invalid tools directory' -or $output -match 'Built:' -or (Test-Path -LiteralPath $env:MSR_LOG)) { throw 'Tools link accepted' }
                if (-not (Get-Item -LiteralPath $tools -Force).LinkType -or [IO.File]::ReadAllText((Join-Path $realTools 'ffmpeg.zip')) -cne 'sentinel' -or [IO.File]::ReadAllText((Join-Path $repo 'dist/MyScreenRecorder.exe')) -cne 'old output') { throw 'Tools link or existing files changed' }
                Write-Host 'Checked tools link'
            }
        } finally {
            Remove-Item -LiteralPath $tools -Force
            Move-Item -LiteralPath $realTools -Destination $tools
        }
    }
    if (-not $IsWindows) {
        [IO.File]::WriteAllText($env:MSR_CACHE, 'unreadable')
        & chmod 000 $env:MSR_CACHE
        try {
            try { $null = [IO.File]::ReadAllBytes($env:MSR_CACHE); $readable = $true } catch { $readable = $false }
            if (-not $readable) { $null = Run-Build 'unreadable' $false 'Cannot read ffmpeg cache' } else { Write-Host 'Unreadable fixture unavailable to current user' }
        } finally { & chmod 600 $env:MSR_CACHE }
        if (-not (Test-Path -LiteralPath $env:MSR_CACHE -PathType Leaf) -or [IO.File]::ReadAllText($env:MSR_CACHE) -cne 'unreadable') { throw 'Unreadable cache changed' }
        Remove-Item -LiteralPath $env:MSR_CACHE
    }
    if (-not $IsWindows -and (Get-Command mkfifo -ErrorAction SilentlyContinue)) {
        & mkfifo $env:MSR_CACHE
        try {
            $null = Run-Build 'fifo' $false 'Invalid ffmpeg cache'
            if (-not (Get-Item -LiteralPath $env:MSR_CACHE -Force).UnixMode.StartsWith('p')) { throw 'FIFO changed' }
        } finally { Remove-Item -LiteralPath $env:MSR_CACHE }
    }
    $null = Run-Build 'compete' $false 'installation failed'
    if ([IO.File]::ReadAllText($env:MSR_CACHE) -ne 'competitor') { throw 'Competing cache changed' }
    $actualWrong = (Get-FileHash -LiteralPath $env:MSR_CACHE -Algorithm SHA256).Hash
    $wrongOutput = Run-Build 'wrong' $false 'cache SHA-256 mismatch'
    if (-not (Test-Path -LiteralPath $env:MSR_CACHE -PathType Leaf) -or [IO.File]::ReadAllText($env:MSR_CACHE) -cne 'competitor') { throw 'Wrong cache changed' }
    foreach ($part in @($env:MSR_CACHE, $expectedExe, $actualWrong, 'Move it aside')) { if (-not $wrongOutput.Contains($part)) { throw "Mismatch diagnostic missing $part" } }
    [IO.File]::WriteAllText($env:MSR_CACHE, '')
    $null = Run-Build 'empty' $false 'cache SHA-256 mismatch'
    if (-not (Test-Path -LiteralPath $env:MSR_CACHE -PathType Leaf) -or [IO.File]::ReadAllText($env:MSR_CACHE) -cne '') { throw 'Empty cache changed' }
    [IO.File]::WriteAllText($env:MSR_CACHE, 'fixture executablE')
    $null = Run-Build 'same-size' $false 'cache SHA-256 mismatch'
    if (-not (Test-Path -LiteralPath $env:MSR_CACHE -PathType Leaf) -or [IO.File]::ReadAllText($env:MSR_CACHE) -cne 'fixture executablE') { throw 'Same-size cache changed' }
    Remove-Item -LiteralPath $env:MSR_CACHE
    foreach ($case in @('broken', 'missing', 'invalid', 'duplicate', 'wrong-member')) {
        $variant = Join-Path $temp ($case + '.zip')
        if ($case -eq 'broken') { [IO.File]::WriteAllText($variant, 'broken zip') }
        else {
            $zipVariant = [IO.Compression.ZipFile]::Open($variant, [IO.Compression.ZipArchiveMode]::Create)
            try {
                $name = if ($case -eq 'missing') { $pins[1].Replace('/bin/', "/b$([char]0x200b)in/") } elseif ($case -eq 'invalid') { $pins[1] + '/' } else { $pins[1] }
                $entry = $zipVariant.CreateEntry($name)
                $writer = [IO.StreamWriter]::new($entry.Open())
                try { $writer.Write('wrong executable') } finally { $writer.Dispose() }
                if ($case -eq 'duplicate') { $null = $zipVariant.CreateEntry($name) }
            } finally { $zipVariant.Dispose() }
        }
        $variantHash = (Get-FileHash -LiteralPath $variant -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText($env:MSR_SCRIPT, $script.Replace($expectedZip, $variantHash))
        $env:MSR_FIXTURE = $variant
        $diagnostic = if ($case -eq 'wrong-member') { 'Extracted ffmpeg SHA-256 mismatch' } else { 'ffmpeg extraction failed' }
        $null = Run-Build $case $false $diagnostic
        if (Test-Path -LiteralPath $env:MSR_CACHE) { throw "Installed invalid $case" }
    }
    [IO.File]::WriteAllText($env:MSR_SCRIPT, $script)
    $env:MSR_FIXTURE = $fixture
    $null = Run-Build 'corrupt-installed' $false 'cache SHA-256 mismatch'
    Remove-Item -LiteralPath $env:MSR_CACHE
    $null = Run-Build 'valid' $true 'Built:'
    if ([IO.File]::ReadAllText($env:MSR_CACHE) -ne 'fixture executable') { throw 'Wrong archive member installed' }
    $first = Get-Content -LiteralPath $env:MSR_LOG
    if ($first.Count -ne 3 -or $first[0] -ne "download|$($pins[0])" -or $first[1] -ne 'extract') { throw 'Invalid download or extraction sequence' }
    if (-not $first[2].StartsWith('publish|')) { throw 'Missing publish' }
    $null = Run-Build 'cached' $true 'Built:'
    $second = Get-Content -LiteralPath $env:MSR_LOG
    if (@($second).Count -ne 1 -or -not $second.StartsWith('publish|') -or $second -eq $first[2]) { throw 'Cache downloaded or artifacts path reused' }
    $null = Run-Build 'cached' $true 'Built:'
    $third = Get-Content -LiteralPath $env:MSR_LOG
    if (@($third).Count -ne 1 -or -not $third.StartsWith('publish|') -or $third -eq $second -or $third -eq $first[2]) { throw 'Cache downloaded or artifacts path reused' }
    $font = Join-Path $assets 'PressStart2P-Regular.ttf'
    Remove-Item -LiteralPath $font
    $fontOutput = Run-Build 'font-fail' $true 'Built:'
    if ($fontOutput -notmatch 'Font download failed' -or (Test-Path -LiteralPath $font) -or (Get-FileHash -LiteralPath $env:MSR_CACHE -Algorithm SHA256).Hash -ne $expectedExe) { throw 'Font fallback failed' }
    $fontEvents = Get-Content -LiteralPath $env:MSR_LOG
    if ($fontEvents.Count -ne 2 -or $fontEvents[0] -cne 'font' -or -not $fontEvents[1].StartsWith('publish|')) { throw 'Invalid font fallback sequence' }
    $null = Run-Build 'font-remove-cache' $false 'Installed ffmpeg is missing'
    if (Test-Path -LiteralPath $font) { throw 'Partial font retained' }
    if (Test-Path -LiteralPath $env:MSR_CACHE) { throw 'Removed cache unexpectedly restored' }
    [IO.File]::WriteAllText($font, 'font')
    [IO.File]::WriteAllText($env:MSR_CACHE, 'fixture executable')
    $null = Run-Build 'publish' $false 'dotnet publish failed'
    if ((Get-FileHash -LiteralPath $env:MSR_CACHE -Algorithm SHA256).Hash -ne $expectedExe) { throw 'Publish failure changed cache' }
    Write-Host 'Offline build checks passed'
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item Env:MSR_LOG, Env:MSR_FIXTURE, Env:MSR_CACHE, Env:MSR_SCRIPT, Env:MSR_MODE, Env:MSR_EXEHASH, Env:MSR_WORK, Env:MSR_PROJECT, Env:MSR_DIST, Env:MSR_TOOLS -ErrorAction SilentlyContinue
}
