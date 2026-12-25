# Run with pwsh -File CBHK.Probe/regress.ps1 -Mode Quick or Full.
[CmdletBinding()]
param(
    [string]$Mode = 'Full',
    [string]$Configuration = 'Debug',
    [string]$MSBuildPath,
    [switch]$SkipBuild,
    [string]$TimeoutSeconds = '300'
)
$ErrorActionPreference = 'Stop'
$seconds = 0
if ($Mode -notin 'Quick','Full' -or $Configuration -notin 'Debug','Release' -or
    ![int]::TryParse($TimeoutSeconds, [ref]$seconds) -or $seconds -lt 1 -or $seconds -gt 2147483) {
    Write-Host 'Expected Quick or Full, Debug or Release and a positive timeout in seconds.'
    exit 2
}
$root = Split-Path -Parent $PSScriptRoot
$logs = Join-Path $root ('.probe-tmp\regress\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$bin = Join-Path $PSScriptRoot "bin\$Configuration\net8.0-windows10.0.22621.0"
$exe = Join-Path $bin 'CBHK.Probe.exe'
$check = Join-Path $PSScriptRoot 'check-env.ps1'
$results = [System.Collections.Generic.List[object]]::new()
try {
    New-Item $logs -ItemType Directory -Force | Out-Null
    Write-Host "Logs: $logs"
    $build = & $check -MSBuildPath $MSBuildPath -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) { exit 2 }
    if (!$SkipBuild) {
        $buildLog = Join-Path $logs 'build.txt'
        & $build (Join-Path $root 'CBHK.sln') /nologo /v:m /t:Rebuild "/p:Configuration=$Configuration" *> $buildLog
        if ($LASTEXITCODE -ne 0) { Write-Host "Build failed: $buildLog"; exit 1 }
    }
    & $check -MSBuildPath $build -Configuration $Configuration -AfterBuild | Out-Null
    if ($LASTEXITCODE -ne 0) { exit 2 }
    $source = Join-Path $PSScriptRoot 'Program.cs'
    $cases = @(Select-String -LiteralPath $source -Pattern '"--case ([a-z0-9-]+)"\s*=>' -AllMatches |
        ForEach-Object { $_.Matches } | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    if ($Mode -eq 'Quick') {
        $cases = @($cases | Where-Object { $_ -match '^(mcdoc-open-tree-public$|list-drag-swap$|generator-entry-pages$|generator-view-load$|variant-resource$|mcdoc-color-picker$|display-scene-document$|display-scene-session$|display-preset-groups$|display-scene-evaluator$|display-snbt-format$|display-command-golden$|display-datapack$|display-preview-scene$|display-block-textures$|display-file-tree$|display-editor-view$)' })
    }
    if ('mcdoc-open-tree-public' -notin $cases -or 'generator-entry-pages' -notin $cases) { throw 'Missing required probes' }
    $jobs = @($cases | ForEach-Object { "--case $_" })
    if ($Mode -eq 'Full') { $jobs += '--gate sync','--gate parse','--gate caret' }

    foreach ($job in $jobs) {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $name = $job.Substring(2).Replace(' ','-')
        $out = Join-Path $logs "$name.txt"
        $err = Join-Path $logs "$name.err"
        $process = Start-Process -FilePath $exe -ArgumentList $job -WorkingDirectory $bin -WindowStyle Hidden -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
        $timeout = !$process.WaitForExit($seconds * 1000)
        if ($timeout) { $process.Kill() }
        $process.WaitForExit()
        $code = if ($timeout -or $process.ExitCode -notin 0,1,2) { 1 } else { $process.ExitCode }
        $process.Dispose()
        $row = [pscustomobject]@{ Probe=$job; Exit=$code; Timeout=$timeout; Milliseconds=$watch.ElapsedMilliseconds; Log=$out; ErrorLog=$err }
        $results.Add($row)
        Write-Host ("{0} exit={1} {2}ms" -f $job,$code,$row.Milliseconds)
        $row | Export-Csv -LiteralPath (Join-Path $logs 'results.csv') -Append -Encoding utf8
    }
    $failed = @($results | Where-Object { $_.Exit -ne 0 })
    $failed | Format-Table Probe,Exit,Timeout,Milliseconds -AutoSize | Out-Host
    $missing = @($failed | Where-Object { $_.Exit -eq 2 }).Count
    $summary = [ordered]@{
        Mode = $Mode
        Configuration = $Configuration
        Rebuilt = !$SkipBuild
        Total = $results.Count
        Succeeded = $results.Count - $failed.Count
        Failed = $failed.Count - $missing
        MissingPrerequisites = $missing
        ProbeMilliseconds = ($results | Measure-Object -Property Milliseconds -Sum).Sum
        Exit = if ($failed.Count -gt $missing) { 1 } elseif ($missing) { 2 } else { 0 }
    }
    $summary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $logs 'summary.json') -Encoding utf8
    Write-Host ("Total {0}, succeeded {1}, failed {2}, missing {3}, logs {4}" -f $summary.Total,$summary.Succeeded,$summary.Failed,$missing,$logs)
    exit $summary.Exit
}
catch { Write-Host $_.Exception.Message; exit 2 }
