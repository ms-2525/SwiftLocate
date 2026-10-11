# Publishes the two SwiftLocate programs the owner keeps: the Release exe he
# runs (self-contained folder — the publish itself is owned by
# scripts\Build-Release.ps1) and the dev exe for diagnostics (Debug
# configuration — owned by scripts\Build-Dev.ps1). Retargets the Start-on-login
# shortcut to the Release exe when the owner has one, deletes every other
# SwiftLocate exe under the project folder (the old SwiftLocate.exe name
# included) plus the folder that copy sits in, and starts NOTHING (owner
# request 2026-10-11 — publish only).
$ErrorActionPreference = 'Stop'

$sourceRoot = Split-Path -Parent $PSScriptRoot
$scanRoot = $sourceRoot
if ((Split-Path -Leaf $sourceRoot) -eq 'ExplorerTypeSearch-V1-Source') {
    $parent = Split-Path -Parent $sourceRoot
    if ($parent) { $scanRoot = $parent }
}

# Canonical publish outputs (ONE EXE RULE): the Release exe the owner runs and
# the dev diagnostics exe. These are the only copies kept. If the project's
# TargetFramework or assembly names ever change again, update these two paths
# (see AI_LEDGER "Build").
$releaseExe = [System.IO.Path]::GetFullPath((Join-Path $sourceRoot 'src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe'))
$devExe = [System.IO.Path]::GetFullPath((Join-Path $sourceRoot 'src\ExplorerTypeSearch\bin\Debug\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Dev.exe'))
$keepers = @($releaseExe, $devExe)
# Both shipped names plus the pre-rename SwiftLocate.exe, so a locked old copy
# cannot block the publish/delete and the owner never runs a stale build.
$runningNames = @('SwiftLocate_Release', 'SwiftLocate_Dev', 'SwiftLocate')
$copyFilter = 'SwiftLocate*.exe'
$startupShortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'SwiftLocate.lnk'

function Same-Path([string]$left, [string]$right) {
    return [string]::Equals(
        [System.IO.Path]::GetFullPath($left).TrimEnd('\'),
        [System.IO.Path]::GetFullPath($right).TrimEnd('\'),
        [StringComparison]::OrdinalIgnoreCase)
}

function Is-Inside([string]$child, [string]$parent) {
    $c = [System.IO.Path]::GetFullPath($child).TrimEnd('\')
    $p = [System.IO.Path]::GetFullPath($parent).TrimEnd('\')
    return (Same-Path $c $p) -or $c.StartsWith($p + '\', [StringComparison]::OrdinalIgnoreCase)
}

function Is-Keeper([string]$path) {
    foreach ($keeper in $keepers) {
        if (Same-Path $path $keeper) { return $true }
    }
    return $false
}

function Can-DeleteFolder([string]$dir) {
    if (-not (Is-Inside $dir $scanRoot)) { return $false }
    foreach ($keeper in $keepers) {
        if (Is-Inside $keeper $dir) { return $false }
    }
    $protected = @(
        $scanRoot,
        $sourceRoot,
        (Join-Path $sourceRoot 'src'),
        (Join-Path $sourceRoot 'tests'),
        (Join-Path $sourceRoot 'scripts'),
        (Join-Path $sourceRoot 'docs'),
        (Join-Path $sourceRoot '.git'),
        (Join-Path $sourceRoot '.scratch'),
        (Join-Path $sourceRoot 'src\ExplorerTypeSearch')
    )
    foreach ($folder in $protected) {
        if (Same-Path $dir $folder) { return $false }
    }
    if (Get-ChildItem -LiteralPath $dir -Filter *.csproj -File -ErrorAction SilentlyContinue) { return $false }
    if (Get-ChildItem -LiteralPath $dir -Filter *.sln -File -ErrorAction SilentlyContinue) { return $false }
    return $true
}

# 1. Stop every running copy: a locked exe would keep the owner on the old
#    program and block the publish.
Get-Process -Name $runningNames -ErrorAction SilentlyContinue | Stop-Process -Force
$deadline = (Get-Date).AddSeconds(15)
while ((Get-Date) -lt $deadline) {
    if (-not (Get-Process -Name $runningNames -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 200
}
if (Get-Process -Name $runningNames -ErrorAction SilentlyContinue) {
    throw 'A SwiftLocate copy is still running, so the new programs could not replace it.'
}

# 2. Publish both through their canonical scripts. A non-zero exit means
#    nothing below runs and no copy is deleted.
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Build-Release.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "The Release publish failed ($LASTEXITCODE). No copies were deleted."
}
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Build-Dev.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "The Dev publish failed ($LASTEXITCODE). No copies were deleted."
}

foreach ($keeper in $keepers) {
    if (-not (Test-Path -LiteralPath $keeper)) {
        throw "The publish finished but a program file is missing: $keeper. No copies were deleted."
    }
    if (-not (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $keeper) 'Everything64.dll'))) {
        throw "The publish finished but Everything64.dll is missing beside $keeper. No copies were deleted."
    }
}

# 3. Retarget Start-on-login to the RELEASE exe BEFORE cleanup: if deletion
#    fails after this, login still points at the fresh copy. Fail-soft — the
#    app owns the real retarget when the owner toggles the switch.
if (Test-Path -LiteralPath $startupShortcut) {
    $shell = $null
    $shortcut = $null
    try {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($startupShortcut)
        $shortcut.TargetPath = $releaseExe
        $shortcut.WorkingDirectory = Split-Path -Parent $releaseExe
        $shortcut.Save()
        Write-Host 'Start-on-login shortcut retargeted to the new Release copy.'
    }
    catch {
        Write-Warning "The Start-on-login shortcut could not be retargeted: $($_.Exception.Message)"
    }
    finally {
        if ($shortcut) { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shortcut) }
        if ($shell) { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell) }
    }
}

# 4. Delete every other copy (folders that hold nothing else go too).
$copies = @(Get-ChildItem -LiteralPath $scanRoot -Filter $copyFilter -Recurse -File -ErrorAction SilentlyContinue)
$removed = New-Object System.Collections.Generic.List[string]
foreach ($copy in ($copies | Sort-Object { $_.FullName.Length } -Descending)) {
    if (Is-Keeper $copy.FullName) { continue }
    if (-not (Test-Path -LiteralPath $copy.FullName)) { continue }
    $dir = $copy.Directory.FullName
    if (Can-DeleteFolder $dir) {
        Remove-Item -LiteralPath $dir -Recurse -Force
        $removed.Add($dir)
        $parent = Split-Path -Parent $dir
        while ($parent -and (Can-DeleteFolder $parent) -and $parent -match '\\bin(\\|$)' -and -not (Get-ChildItem -LiteralPath $parent -Force -ErrorAction SilentlyContinue)) {
            Remove-Item -LiteralPath $parent -Force
            $removed.Add($parent)
            $parent = Split-Path -Parent $parent
        }
    }
    else {
        Remove-Item -LiteralPath $copy.FullName -Force
        $removed.Add($copy.FullName)
    }
}

$left = @(Get-ChildItem -LiteralPath $scanRoot -Filter $copyFilter -Recurse -File -ErrorAction SilentlyContinue)
if ($left.Count -ne $keepers.Count) {
    $names = ($left | ForEach-Object { $_.FullName }) -join '; '
    throw "Expected only the two published programs ($($keepers.Count)). Still found $($left.Count): $names"
}
foreach ($keeper in $keepers) {
    if (-not ($left | Where-Object { Same-Path $_.FullName $keeper })) {
        throw "A published program is missing after cleanup: $keeper"
    }
}

# 5. Publish only — start NOTHING here (owner request 2026-10-11). The owner
#    or an agent starts the Release exe deliberately when a run is wanted.
Write-Host "Published (nothing was started):"
Write-Host ("  Release: " + $releaseExe)
Write-Host ("           " + (Get-Item -LiteralPath $releaseExe).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
Write-Host ("  Dev:     " + $devExe)
Write-Host ("           " + (Get-Item -LiteralPath $devExe).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
if ($removed.Count -eq 0) {
    Write-Host "No other SwiftLocate copies were found."
}
else {
    Write-Host "Removed:"
    $removed | ForEach-Object { Write-Host $_ }
}
