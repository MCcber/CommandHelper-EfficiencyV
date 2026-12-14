# Fetch MCJE registry / block-state assets for every release version and mirror them
# into the three deployment directories the app and the probe gates read from.
# Convention (CBHK\Utility\Data\Mcdoc\README.md, --case registries-bundle):
#   file name = version key, CRLF, no trailing blank line, UTF-8 without BOM.
# Usage: pwsh -File CBHK.Probe\fetch-mcje-assets.ps1 [-SkipRegistries] [-SkipBlockState] [-SkipExisting]
param(
    [switch]$SkipRegistries,
    [switch]$SkipBlockState,
    [switch]$SkipExisting
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$versions = @(
    '1.14', '1.14.1', '1.14.2', '1.14.3', '1.14.4', '1.15', '1.15.1', '1.15.2',
    '1.16', '1.16.1', '1.16.2', '1.16.3', '1.16.4', '1.16.5', '1.17', '1.17.1',
    '1.18', '1.18.1', '1.18.2', '1.19', '1.19.1', '1.19.2', '1.19.3', '1.19.4',
    '1.20', '1.20.1', '1.20.2', '1.20.3', '1.20.4', '1.20.5', '1.20.6',
    '1.21', '1.21.1', '1.21.2', '1.21.3', '1.21.4', '1.21.5', '1.21.6', '1.21.7',
    '1.21.8', '1.21.9', '1.21.10', '1.21.11',
    '26.1', '26.1.1', '26.1.2', '26.2', '26.3'
)
$roots = @(
    (Join-Path $repo 'CBHK\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries'),
    (Join-Path $repo 'CBHK\bin\Release\net8.0-windows10.0.22621.0\Resource\Registries'),
    (Join-Path $repo 'CBHK.Probe\bin\Debug\net8.0-windows10.0.22621.0\Resource\Registries')
)
$curl = (Get-Command curl.exe -ErrorAction SilentlyContinue)
if ($null -eq $curl) { throw 'curl.exe not found on PATH' }
$tempFile = Join-Path $env:TEMP 'mcje-asset.tmp'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$written = 0
$skipped = 0
$failed = @()

function Convert-ToAssetText([string]$path) {
    $text = [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
    $text = ($text -replace "`r`n", "`n").TrimEnd([char[]]"`r`n")
    return ($text -replace "`n", "`r`n")
}

function Get-Asset([string]$version, [string]$kind, [string]$relativeDir, [string]$marker, [int]$minMatches = 1) {
    $targets = @()
    foreach ($root in $roots) {
        $dir = if ($relativeDir) { Join-Path $root $relativeDir } else { $root }
        $targets += (Join-Path $dir ($version + '.json'))
    }
    if ($SkipExisting -and ($targets | Where-Object { -not (Test-Path $_) }).Count -eq 0) {
        $script:skipped += $targets.Count
        return
    }

    $url = 'https://api.spyglassmc.com/mcje/versions/' + $version + '/' + $kind
    & curl.exe -4 -sS --fail --max-time 180 -o $tempFile $url
    if ($LASTEXITCODE -ne 0) { throw ('curl exit ' + $LASTEXITCODE) }
    $asset = Convert-ToAssetText $tempFile
    if ($asset.Length -lt 10000) { throw ('suspicious payload (' + $asset.Length + ' chars)') }
    $hits = [regex]::Matches($asset, $marker).Count
    if ($hits -lt $minMatches) { throw ('payload has ' + $hits + ' x ' + $marker + ', want ' + $minMatches) }

    foreach ($target in $targets) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
        [IO.File]::WriteAllText($target, $asset, $utf8NoBom)
        $script:written++
    }
}

if (-not $SkipRegistries) {
    foreach ($version in $versions) {
        try {
            Get-Asset $version 'registries' '' '"entity_type"'
            Write-Host ('[ok] registries ' + $version)
        } catch {
            $failed += ('registries/' + $version + ': ' + $_.Exception.Message)
            Write-Host ('[fail] registries ' + $version + ': ' + $_.Exception.Message)
        }
    }
}

if (-not $SkipBlockState) {
    foreach ($version in $versions) {
        try {
            Get-Asset $version 'block_states' 'BlockState' '":\s*\[' 300
            Write-Host ('[ok] block_states ' + $version)
        } catch {
            $failed += ('block_states/' + $version + ': ' + $_.Exception.Message)
            Write-Host ('[fail] block_states ' + $version + ': ' + $_.Exception.Message)
        }
    }
}

Remove-Item $tempFile -ErrorAction SilentlyContinue
Write-Host ('[summary] versions=' + $versions.Length + ' written=' + $written + ' skipped=' + $skipped + ' failed=' + $failed.Count)
foreach ($line in $failed) { Write-Host ('[error] ' + $line) }
if ($failed.Count -gt 0) { exit 1 }
exit 0
