# Measures the RUNNING SwiftLocate app so a performance claim is a number, not an opinion.
#
# Reports, for the process named by -Name (default the shipped Release exe):
#   * idle CPU  — four 3-second windows with no interaction, so an idle tick is
#                 distinguishable from a one-off warmup. Percentages are of ONE core.
#   * memory    — working set and private bytes (what Task Manager shows).
#   * threads   — a count that keeps climbing across runs means a leak.
#   * handles   — same test, for native handles.
#   * managed heap — read from the GC counters when dotnet-counters is installed;
#                 skipped (and said so) when it is not, never guessed.
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File scripts\Measure-SwiftLocate.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\Measure-SwiftLocate.ps1 -Name SwiftLocate_Dev
#   powershell -ExecutionPolicy Bypass -File scripts\Measure-SwiftLocate.ps1 -Windows 8 -Seconds 3
#
# This script only reads counters. It never starts, stops, or reconfigures anything.
param(
    [string]$Name = 'SwiftLocate_Release',
    [int]$Windows = 4,
    [int]$Seconds = 3
)

$ErrorActionPreference = 'Stop'

$proc = Get-Process -Name $Name -ErrorAction SilentlyContinue | Select-Object -First 1

if (-not $proc) {
    Write-Host "SwiftLocate is not running ('$Name'). Start the exe, then run this again."
    Write-Host 'Nothing measured.'
    exit 2
}

$id = $proc.Id
$proc.Refresh()

Write-Host ''
Write-Host "SwiftLocate performance snapshot - $($proc.ProcessName) (PID $id)"
Write-Host ('=' * 64)

# ---- one core = 100%. A window of N seconds is N*10 ms of one core per 1%. ----
$samples = @()
for ($i = 1; $i -le $Windows; $i++) {
    $before = $proc.TotalProcessorTime.TotalMilliseconds
    Start-Sleep -Seconds $Seconds
    $proc.Refresh()
    $after = $proc.TotalProcessorTime.TotalMilliseconds
    $spent = $after - $before
    $percent = $spent / ($Seconds * 10)
    $samples += $percent
    Write-Host ("  idle window {0}: {1,7:N0} ms busy over {2} s  => {3,6:N2}% of one core" -f `
        $i, $spent, $Seconds, $percent)
}

if ($samples.Count -gt 0) {
    $avg = ($samples | Measure-Object -Average).Average
    $peak = ($samples | Measure-Object -Maximum).Maximum
    Write-Host ''
    Write-Host ("  idle average : {0:N2}% of one core" -f $avg)
    Write-Host ("  idle peak    : {0:N2}% of one core" -f $peak)
}

Write-Host ''
$proc.Refresh()
Write-Host ("  working set  : {0,8:N1} MB" -f ($proc.WorkingSet64 / 1MB))
Write-Host ("  private bytes: {0,8:N1} MB" -f ($proc.PrivateMemorySize64 / 1MB))
Write-Host ("  threads      : {0,8:N0}" -f $proc.Threads.Count)
Write-Host ("  handles      : {0,8:N0}" -f $proc.HandleCount)
Write-Host ("  CPU total    : {0,8:N1} s since start" -f $proc.TotalProcessorTime.TotalSeconds)

# ---- managed heap: only when the diagnostic tool is actually installed ----
$counters = Get-Command dotnet-counters -ErrorAction SilentlyContinue
Write-Host ''
if ($counters) {
    Write-Host '  managed heap (dotnet-counters, 1 sample):'
    try {
        $out = & dotnet-counters collect --process-id $id `
            --counters System.Runtime/`gc-heap-size`,System.Runtime/`gen-0-gc-count`,System.Runtime/`gen-2-gc-count` `
            --format csv --output ([System.IO.Path]::Combine($env:TEMP, 'swiftlocate-counters.csv')) `
            --duration 00:00:03 2>&1
        $csv = [System.IO.Path]::Combine($env:TEMP, 'swiftlocate-counters.csv')
        if (Test-Path $csv) {
            $row = Get-Content $csv -ErrorAction SilentlyContinue |
                Where-Object { $_ -match '\d' } |
                Select-Object -Last 1
            if ($row) { Write-Host "    $row" }
        }
    }
    catch {
        Write-Host '    could not collect (skipped).'
    }
}
else {
    Write-Host '  managed heap : not measured (dotnet-counters is not installed).'
    Write-Host '                 Install it with:  dotnet tool install -g dotnet-counters'
}

# ---- top modules, to see what the working set actually belongs to ----
Write-Host ''
Write-Host '  largest loaded modules (mapped memory):'
$proc.Modules |
    Sort-Object ModuleMemorySize -Descending |
    Select-Object -First 8 |
    ForEach-Object {
        Write-Host ("    {0,-34} {1,7:N1} MB" -f $_.ModuleName, ($_.ModuleMemorySize / 1MB))
    }

Write-Host ''
Write-Host 'Note: run this idle (no search box open) for the startup/idle picture,'
Write-Host '      and again straight after typing to see the cost of a search.'
Write-Host ''
exit 0
