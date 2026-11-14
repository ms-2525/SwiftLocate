# Publishes the two SwiftLocate programs the owner keeps: the Release exe he
# runs (self-contained folder — the publish itself is owned by
# scripts\Build-Release.ps1) and the dev exe for diagnostics (Debug
# configuration — owned by scripts\Build-Dev.ps1). Retargets the Start-on-login
# shortcut to the Release exe when the owner has one, deletes every other exe
# under the project folder (the old SwiftLocate.exe name included, plus the
# build-only apphost/createdump/testhost copies), zips the Release publish
# folder to the repo-root SwiftLocate-Release-win-x64.zip, and starts NOTHING
# (owner request 2026-10-11 — publish only).
#
# The two publish FOLDERS stay complete: createdump.exe and the rest of the
# self-contained runtime must sit beside the exe the owner runs, or the zip is
# not a working program.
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
$startupShortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'SwiftLocate.lnk'
$releaseZip = [System.IO.Path]::GetFullPath((Join-Path $sourceRoot 'SwiftLocate-Release-win-x64.zip'))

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

# 4. Delete every other exe under the project folder. Two kinds:
#    - a stale SwiftLocate copy (`SwiftLocate*.exe`): the old one-exe rule, so
#      the folder that copy sits in goes too when it holds nothing else;
#    - a build-only exe that is never the owner's program: apphost.exe (the
#      obj\ scratch copy of the apphost), createdump.exe (crash-dump helper) and
#      testhost.exe (test runner). Only the file is removed — its folder holds
#      live runtime files that belong to a build.
#    The two publish folders are exempt as a whole, so their createdump.exe and
#    the rest of the self-contained runtime stay byte-complete for the zip. A
#    deleted build-only exe comes back on the next documented build
#    (`dotnet build -p:Platform=x64`), verified 2026-11-13.
$publishFolders = @($keepers | ForEach-Object { Split-Path -Parent $_ })

function Is-InPublishFolder([string]$path) {
    foreach ($folder in $publishFolders) {
        if (Is-Inside $path $folder) { return $true }
    }
    return $false
}

$exes = @(Get-ChildItem -LiteralPath $scanRoot -Filter *.exe -Recurse -File -ErrorAction SilentlyContinue)
$removed = New-Object System.Collections.Generic.List[string]
foreach ($exe in ($exes | Sort-Object { $_.FullName.Length } -Descending)) {
    if (-not (Test-Path -LiteralPath $exe.FullName)) { continue }
    if (Is-InPublishFolder $exe.FullName) { continue }
    if ($exe.Name -notlike 'SwiftLocate*.exe') {
        Remove-Item -LiteralPath $exe.FullName -Force
        $removed.Add($exe.FullName)
        continue
    }
    $dir = $exe.Directory.FullName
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
        Remove-Item -LiteralPath $exe.FullName -Force
        $removed.Add($exe.FullName)
    }
}

$left = @(Get-ChildItem -LiteralPath $scanRoot -Filter *.exe -Recurse -File -ErrorAction SilentlyContinue | Where-Object { -not (Is-InPublishFolder $_.FullName) })
if ($left.Count -ne 0) {
    $names = ($left | ForEach-Object { $_.FullName }) -join '; '
    throw "Expected no exe outside the two publish folders. Still found $($left.Count): $names"
}
foreach ($keeper in $keepers) {
    if (-not (Test-Path -LiteralPath $keeper)) {
        throw "A published program is missing after cleanup: $keeper"
    }
}

# 5. Zip the RELEASE publish FOLDER (never a lone exe) to the repo-root
#    SwiftLocate-Release-win-x64.zip, overwriting it in place. The archive is
#    git-ignored: 81 MB belongs in a GitHub Release, never in a commit.
#
#    Entries are written explicitly so the names use '/' separators. This
#    Windows PowerShell 5.1 ships Compress-Archive and
#    ZipFile.CreateFromDirectory, and BOTH write '\' on this machine, which
#    makes a non-compliant archive that other unzip tools mis-read. Only the
#    explicit CreateEntry form matches the shipped zip.
$releasePublish = Split-Path -Parent $releaseExe
$zipFiles = @(Get-ChildItem -LiteralPath $releasePublish -Recurse -File)
if ($zipFiles.Count -eq 0) {
    throw "The Release publish folder is empty, so there is nothing to zip: $releasePublish"
}
if (Test-Path -LiteralPath $releaseZip) { Remove-Item -LiteralPath $releaseZip -Force }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zipStream = [IO.File]::Open($releaseZip, [IO.FileMode]::CreateNew)
try {
    $archive = New-Object IO.Compression.ZipArchive($zipStream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $zipFiles) {
            $name = $file.FullName.Substring($releasePublish.Length + 1).Replace('\', '/')
            $entry = $archive.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
            $target = $entry.Open()
            try {
                $source = [IO.File]::OpenRead($file.FullName)
                try { $source.CopyTo($target) } finally { $source.Dispose() }
            }
            finally { $target.Dispose() }
        }
    }
    finally { $archive.Dispose() }
}
finally { $zipStream.Dispose() }
if (-not (Test-Path -LiteralPath $releaseZip)) {
    throw "The zip was not created: $releaseZip"
}
$zip = Get-Item -LiteralPath $releaseZip

# 6. Publish only — start NOTHING here (owner request 2026-10-11). The owner
#    or an agent starts the Release exe deliberately when a run is wanted.
Write-Host "Published (nothing was started):"
Write-Host ("  Release: " + $releaseExe)
Write-Host ("           " + (Get-Item -LiteralPath $releaseExe).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
Write-Host ("  Dev:     " + $devExe)
Write-Host ("           " + (Get-Item -LiteralPath $devExe).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
Write-Host ("  Zip:     " + $zip.FullName)
Write-Host ("           " + $zip.Length + " bytes, " + $zipFiles.Count + " files, " + $zip.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
if ($removed.Count -eq 0) {
    Write-Host "No other exe copies were found."
}
else {
    Write-Host "Removed:"
    $removed | ForEach-Object { Write-Host $_ }
}
