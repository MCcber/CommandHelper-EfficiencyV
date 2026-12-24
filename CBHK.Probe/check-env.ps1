[CmdletBinding()]
param([switch]$AfterBuild, [string]$MSBuildPath, [string]$Configuration='Debug')
$ErrorActionPreference = 'Stop'
if ($Configuration -notin 'Debug','Release') { exit 2 }
$root = Split-Path -Parent $PSScriptRoot
$missing = [System.Collections.Generic.List[string]]::new()

function Confirm-Requirement([string]$Name, [bool]$Present) {
    if ($Present) { Write-Host "[OK] $Name" }
    else { Write-Host "[MISSING] $Name"; $missing.Add($Name) }
}

if (!$MSBuildPath) {
    $MSBuildPath = 'D:\VisualStudioProject2026\MSBuild\Current\Bin\MSBuild.exe'
    if (!(Test-Path -LiteralPath $MSBuildPath)) {
        $locator = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
        if (Test-Path -LiteralPath $locator) {
            $MSBuildPath = & $locator -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\MSBuild.exe' | Select-Object -First 1
        }
        if (!$MSBuildPath -or !(Test-Path -LiteralPath $MSBuildPath)) {
            $MSBuildPath = (Get-Command MSBuild.exe -ErrorAction SilentlyContinue).Source
        }
    }
}
Confirm-Requirement 'Visual Studio MSBuild' ($MSBuildPath -and (Test-Path -LiteralPath $MSBuildPath -PathType Leaf))
$dotnet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
Confirm-Requirement '.NET SDK 8+' ($dotnet -and ((& dotnet.exe --list-sdks) -match '^([89]|[1-9][0-9]+)\.'))
Confirm-Requirement '.NET 8 Windows Desktop Runtime' ($dotnet -and ((& dotnet.exe --list-runtimes) -match '^Microsoft.WindowsDesktop.App 8\.0\.'))
$kits = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue).KitsRoot10
Confirm-Requirement 'Windows SDK 10.0.22621.0+' ($kits -and @(Get-ChildItem -Path (Join-Path $kits 'Include') -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^10\.0\.\d+\.0$' -and [version]$_.Name -ge [version]'10.0.22621.0' }).Count -gt 0)
Confirm-Requirement 'IWshRuntimeLibrary' (Test-Path 'Registry::HKEY_CLASSES_ROOT\TypeLib\{F935DC20-1CF0-11D0-ADB9-00C04FD58A0B}')
foreach ($project in 'MinecraftLanguageModelLibrary','MinecraftLanguageServer') {
    Confirm-Requirement $project (Test-Path -LiteralPath (Join-Path $root "..\$project\$project.csproj"))
}
if ($AfterBuild) {
    $bin = Join-Path $PSScriptRoot "bin\$Configuration\net8.0-windows10.0.22621.0"
    foreach ($file in 'CBHK.Probe.exe','MinecraftLanguageServer.exe','MinecraftLanguageServer.runtimeconfig.json',
        'MinecraftLanguageModelLibrary.dll','Resource\Registries','Resource\vanilla-mcdoc\java','Resource\Configs\WrittenBook') {
        Confirm-Requirement $file (Test-Path -LiteralPath (Join-Path $bin $file))
    }
    $git = Get-ChildItem -Path (Join-Path $bin 'Utility\MinGit-*\cmd\git.exe') -ErrorAction SilentlyContinue
    Confirm-Requirement 'MinGit or Git on PATH' ($git -or (Get-Command git.exe -ErrorAction SilentlyContinue))
    $app = Join-Path $root "CBHK\bin\$Configuration\net8.0-windows10.0.22621.0\Resource\Configs"
    foreach ($generator in 'DimensionType','CustomWorldGenerator\Biome') {
        $template = Join-Path $app "$generator\Data\Template\empty.json"
        if (!(Test-Path -LiteralPath $template)) {
            Write-Warning "Full regression needs this local resource. Affected probes return 2: $template"
        }
    }
}
if ($missing.Count) { exit 2 }
Write-Output $MSBuildPath
exit 0
