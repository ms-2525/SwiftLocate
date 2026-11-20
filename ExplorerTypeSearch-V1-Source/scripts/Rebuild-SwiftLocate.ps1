# Publishes the two SwiftLocate programs the owner keeps: the Release exe he
# runs (self-contained folder — the publish itself is owned by
# scripts\Build-Release.ps1) and the dev exe for diagnostics (Debug
# configuration — owned by scripts\Build-Dev.ps1). Retargets the Start-on-login
# shortcut to the Release exe when the owner has one, deletes only stale
# SwiftLocate copies and the build-only apphost/createdump/testhost files under
# the project folder (never an unrelated program), writes BOTH flat zips
# (SwiftLocate-Release-v<version>-win-x64.zip and
# SwiftLocate-Dev-v<version>-win-x64.zip; <version> is read from the csproj),
# and finally starts the Release program (owner request 2026-11-20, replacing
# the 2026-10-11 publish-only rule).
#
# The two publish FOLDERS stay complete: createdump.exe, the debug symbols and
# the rest of the self-contained runtime must sit beside the exe the owner runs,
# or the folder is not a working program. Only the ZIP leaves *.pdb (and any
# stray log.md/settings.json) out, so a public download cannot leak the build
# machine's paths or the owner's settings.
#
# Before the publish, the non-live test suite must pass: a red suite stops the
# rebuild before a single program file is replaced (owner preference: build
# first, but the running-copy lock still has to be released before any build).
$ErrorActionPreference = 'Stop'

# --- friendly console output (owner request 2026-11-17) -------------------
# The owner double-clicks Rebuild-SwiftLocate.cmd; every line below is written
# for him, not for a developer. The dotnet/MSBuild text is captured to one log
# file and shown only when a step fails.
$startedAt = Get-Date
$logRoot = if ($env:TEMP) { $env:TEMP } else { $PSScriptRoot }
$buildLog = Join-Path $logRoot 'SwiftLocate-rebuild.log'
try {
    if (Test-Path -LiteralPath $buildLog) { Remove-Item -LiteralPath $buildLog -Force }
} catch { }
$stepTotal = 8

trap {
    Write-Host ''
    Write-Host ('The rebuild stopped: ' + $_.Exception.Message) -ForegroundColor Red
    Write-Host 'Nothing else was changed. Fix the reason above and run it again.' -ForegroundColor Yellow
    if ($buildLog -and (Test-Path -LiteralPath $buildLog)) {
        Write-Host ('Technical log, for the agent: ' + $buildLog) -ForegroundColor DarkGray
    }
    exit 1
}

function Write-Banner([string]$title, [string]$subtitle) {
    Write-Host ''
    Write-Host ('=' * 74) -ForegroundColor DarkCyan
    Write-Host ('  ' + $title) -ForegroundColor Cyan
    if ($subtitle) { Write-Host ('  ' + $subtitle) -ForegroundColor Gray }
    Write-Host ('=' * 74) -ForegroundColor DarkCyan
}

function Write-Step([int]$number, [string]$title, [string]$detail) {
    Write-Host ''
    Write-Host ("[$number/$stepTotal] $title") -ForegroundColor Yellow
    if ($detail) { Write-Host ("        $detail") -ForegroundColor Gray }
}

function Write-Ok([string]$text) {
    Write-Host ("        OK  $text") -ForegroundColor Green
}

function Write-Info([string]$text) {
    Write-Host ("        $text") -ForegroundColor Gray
}

function Invoke-PublishScript([string]$file) {
    $path = Join-Path $PSScriptRoot $file
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $path 2>&1 |
        Tee-Object -FilePath $buildLog -Append | Out-Null
    return $LASTEXITCODE
}

function Stop-OnBuildFailure([string]$what, [int]$code) {
    Write-Host ''
    Write-Host ("The $what build did not finish. The last lines are below.") -ForegroundColor Red
    if (Test-Path -LiteralPath $buildLog) {
        Get-Content -LiteralPath $buildLog -Tail 30 |
            ForEach-Object { Write-Host ("        " + $_) -ForegroundColor DarkGray }
    }
    throw "The $what publish failed ($code). No copies were deleted."
}

$sourceRoot = Split-Path -Parent $PSScriptRoot
# The project folder, never its parent: a sibling folder can hold an
# unrelated portable program, and this script must never delete it.
$scanRoot = $sourceRoot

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
$csprojPath = Join-Path $sourceRoot 'src\ExplorerTypeSearch\ExplorerTypeSearch.csproj'
$versionLine = Select-String -LiteralPath $csprojPath -Pattern '<Version>([^<]+)</Version>' | Select-Object -First 1
if (-not $versionLine) {
    throw "No <Version> was found in $csprojPath, so the zip names cannot be built."
}
$version = $versionLine.Matches[0].Groups[1].Value.Trim()
# Two flat zips, one per shipped program. The version comes from the csproj, so
# a release can never be uploaded with a stale name.
$releaseZip = [System.IO.Path]::GetFullPath((Join-Path $sourceRoot ("SwiftLocate-Release-v{0}-win-x64.zip" -f $version)))
$devZip = [System.IO.Path]::GetFullPath((Join-Path $sourceRoot ("SwiftLocate-Dev-v{0}-win-x64.zip" -f $version)))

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
Write-Banner 'SwiftLocate - rebuild both programs' 'This builds the Release program you run and the Dev diagnostics copy, keeps only those two, updates the zip, and starts the Release program at the end.'

Write-Step 1 'Close any running SwiftLocate copy' 'A running program locks its own file, so it must close before the new one can replace it.'
$running = @(Get-Process -Name $runningNames -ErrorAction SilentlyContinue)
if ($running.Count -eq 0) {
    Write-Info 'No SwiftLocate copy was running.'
}
else {
    $running | Stop-Process -Force
    Write-Info ("Closed {0} running copy." -f $running.Count)
}
$deadline = (Get-Date).AddSeconds(15)
while ((Get-Date) -lt $deadline) {
    if (-not (Get-Process -Name $runningNames -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 200
}
if (Get-Process -Name $runningNames -ErrorAction SilentlyContinue) {
    throw 'A SwiftLocate copy is still running, so the new programs could not replace it.'
}
Write-Ok 'No SwiftLocate copy is running now.'

# 2. Non-live test gate. Runs before any publish, so a red suite can never
#    replace the program the owner runs. The live category needs the real
#    Everything index and is excluded here (it is still part of the manual
#    full gate in AGENTS.md).
Write-Step 2 'Run the automatic checks' 'This proves the code still behaves before a single program file is replaced. It takes a few minutes.'
Push-Location $sourceRoot
try {
    $testOutput = & dotnet test -p:Platform=x64 --filter 'Category!=Live' 2>&1
    $testCode = $LASTEXITCODE
}
finally {
    Pop-Location
}
try { $testOutput | Out-File -FilePath $buildLog -Append -Encoding utf8 } catch { }
if ($testCode -ne 0) {
    Write-Host ''
    Write-Host 'The automatic checks failed, so nothing was replaced. The last lines are below.' -ForegroundColor Red
    if (Test-Path -LiteralPath $buildLog) {
        Get-Content -LiteralPath $buildLog -Tail 30 |
            ForEach-Object { Write-Host ("        " + $_) -ForegroundColor DarkGray }
    }
    throw "The automatic checks failed ($testCode). Nothing was published and no copies were deleted."
}
$testSummary = @($testOutput | Select-String -Pattern 'Passed!|Failed!' | Select-Object -Last 1)
if ($testSummary.Count -gt 0) {
    Write-Ok (($testSummary[0].Line.Trim()))
}
else {
    Write-Ok 'All automatic checks passed.'
}

# 3. Publish both through their canonical scripts. A non-zero exit means
#    nothing below runs and no copy is deleted.
Write-Step 3 'Build the Release program' 'This is the program you run every day. It takes the longest; the technical build text is hidden and saved to one log file.'
$releaseCode = Invoke-PublishScript 'Build-Release.ps1'
if ($releaseCode -ne 0) { Stop-OnBuildFailure 'Release' $releaseCode }
Write-Ok 'Release program published.'

Write-Step 4 'Build the Dev diagnostics program' 'The second copy is for tracing problems. Same code, with detailed logging switched on.'
$devCode = Invoke-PublishScript 'Build-Dev.ps1'
if ($devCode -ne 0) { Stop-OnBuildFailure 'Dev' $devCode }
Write-Ok 'Dev diagnostics program published.'

Write-Step 5 'Check both programs are complete' 'Each program needs its exe and the Everything64.dll file beside it.'
foreach ($keeper in $keepers) {
    if (-not (Test-Path -LiteralPath $keeper)) {
        throw "The publish finished but a program file is missing: $keeper. No copies were deleted."
    }
    if (-not (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $keeper) 'Everything64.dll'))) {
        throw "The publish finished but Everything64.dll is missing beside $keeper. No copies were deleted."
    }
}
Write-Ok 'Both programs and Everything64.dll are present.'

# 4. Retarget Start-on-login to the RELEASE exe BEFORE cleanup: if deletion
#    fails after this, login still points at the fresh copy. Fail-soft — the
#    app owns the real retarget when the owner toggles the switch.
Write-Step 6 'Update Start-on-login (if you use it)' 'If a SwiftLocate shortcut sits in your Startup folder, point it at the new Release program.'
if (Test-Path -LiteralPath $startupShortcut) {
    $shell = $null
    $shortcut = $null
    try {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($startupShortcut)
        $shortcut.TargetPath = $releaseExe
        $shortcut.WorkingDirectory = Split-Path -Parent $releaseExe
        $shortcut.Save()
        Write-Ok 'Start-on-login now points at the new Release program.'
    }
    catch {
        Write-Host ("        Could not update Start-on-login: " + $_.Exception.Message) -ForegroundColor Yellow
    }
    finally {
        if ($shortcut) { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shortcut) }
        if ($shell) { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell) }
    }
}
else {
    Write-Info 'No Start-on-login shortcut was found; nothing to update.'
}

Write-Step 7 'Remove old copies of the program' 'Keeps only the two publish folders above, so you cannot open an old build by mistake.'
# 5. Delete stale SwiftLocate copies and the three build-only helpers under
#    the PROJECT folder. Two kinds:
#    - a stale SwiftLocate copy (`SwiftLocate*.exe`): the old one-exe rule, so
#      the folder that copy sits in goes too (build output is rebuildable, so
#      the test project's own output folder can go with it);
#    - a build-only exe that is never the owner's program: apphost.exe (the
#      obj\ scratch copy of the apphost), createdump.exe (crash-dump helper) and
#      testhost.exe (test runner). Only the file is removed — its folder holds
#      live runtime files that belong to a build.
#    Every OTHER .exe is left alone: it may be an unrelated portable tool, and
#    this script must never delete one.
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

$buildOnlyNames = @('apphost.exe', 'createdump.exe', 'testhost.exe')
$exes = @(Get-ChildItem -LiteralPath $scanRoot -Filter *.exe -Recurse -File -ErrorAction SilentlyContinue)
$removed = New-Object System.Collections.Generic.List[string]
foreach ($exe in ($exes | Sort-Object { $_.FullName.Length } -Descending)) {
    if (-not (Test-Path -LiteralPath $exe.FullName)) { continue }
    if (Is-InPublishFolder $exe.FullName) { continue }
    if ($exe.Name -notlike 'SwiftLocate*.exe') {
        if ($buildOnlyNames -contains $exe.Name) {
            Remove-Item -LiteralPath $exe.FullName -Force
            $removed.Add($exe.FullName)
        }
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

$left = @(Get-ChildItem -LiteralPath $scanRoot -Filter *.exe -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object {
        -not (Is-InPublishFolder $_.FullName) -and
        ($_.Name -like 'SwiftLocate*.exe' -or $buildOnlyNames -contains $_.Name)
    })
if ($left.Count -ne 0) {
    $names = ($left | ForEach-Object { $_.FullName }) -join '; '
    throw "Expected no stale SwiftLocate copy or build-only exe outside the two publish folders. Still found $($left.Count): $names"
}
foreach ($keeper in $keepers) {
    if (-not (Test-Path -LiteralPath $keeper)) {
        throw "A published program is missing after cleanup: $keeper"
    }
}
if ($removed.Count -eq 0) { Write-Ok 'No old build files were found.' }
else {
    Write-Ok ("Removed {0} old build file(s) and folder(s)." -f $removed.Count)
    try {
        Add-Content -LiteralPath $buildLog -Value ''
        Add-Content -LiteralPath $buildLog -Value 'Old build files removed:'
        $removed | ForEach-Object { Add-Content -LiteralPath $buildLog -Value ("  " + $_) }
    } catch { }
}

Write-Step 8 'Write both zips for sharing' 'One flat zip of each program folder, ready for a GitHub Release. Debug symbols stay in the folder but never enter a zip.'
# 6. Zip each publish FOLDER (never a lone exe) to the repo root, overwriting
#    in place. The archives are git-ignored: ~80 MB belongs in a GitHub
#    Release, never in a commit.
#
#    Entries are written explicitly so the names use '/' separators. This
#    Windows PowerShell 5.1 ships Compress-Archive and
#    ZipFile.CreateFromDirectory, and BOTH write '\' on this machine, which
#    makes a non-compliant archive that other unzip tools mis-read. Only the
#    explicit CreateEntry form matches the shipped zip.
#
#    *.pdb is skipped (the PDB carries absolute build paths such as
#    C:\Users\<owner>\... and is useless to anyone downloading the program).
#    A stray log.md / settings.json is skipped too, so the owner's log or
#    preferences can never ride out in a public download.
function Write-ProgramZip([string]$publishFolder, [string]$zipPath) {
    $files = @(Get-ChildItem -LiteralPath $publishFolder -Recurse -File |
        Where-Object { $_.Extension -ne '.pdb' -and $_.Name -ne 'log.md' -and $_.Name -ne 'settings.json' })
    if ($files.Count -eq 0) {
        throw "The publish folder is empty, so there is nothing to zip: $publishFolder"
    }
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    $zipStream = [IO.File]::Open($zipPath, [IO.FileMode]::CreateNew)
    try {
        $archive = New-Object IO.Compression.ZipArchive($zipStream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in $files) {
                $name = $file.FullName.Substring($publishFolder.Length + 1).Replace('\', '/')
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
    if (-not (Test-Path -LiteralPath $zipPath)) {
        throw "The zip was not created: $zipPath"
    }
    # Read the finished archive back: every entry uses '/', and no symbol or
    # personal file slipped in. A bad archive stops the rebuild here.
    $check = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        foreach ($entry in $check.Entries) {
            if ($entry.FullName.Contains('\')) {
                throw ("The zip has a backslash entry, which other tools mis-read: {0} in {1}" -f $entry.FullName, $zipPath)
            }
            if ($entry.FullName -match '(?i)\.pdb$') {
                throw ("A debug symbol entered the zip: {0} in {1}" -f $entry.FullName, $zipPath)
            }
            if ($entry.FullName -match '(?i)(^|/)(log\.md|settings\.json)$') {
                throw ("A personal file entered the zip: {0} in {1}" -f $entry.FullName, $zipPath)
            }
        }
        $entryCount = $check.Entries.Count
    }
    finally { $check.Dispose() }
    $item = Get-Item -LiteralPath $zipPath
    return [pscustomobject]@{ Path = $item.FullName; Length = $item.Length; Files = $entryCount }
}

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$releasePublish = Split-Path -Parent $releaseExe
$devPublish = Split-Path -Parent $devExe
$releaseZipInfo = Write-ProgramZip $releasePublish $releaseZip
$devZipInfo = Write-ProgramZip $devPublish $devZip
$releaseSymbols = @(Get-ChildItem -LiteralPath $releasePublish -Filter *.pdb -Recurse -File -ErrorAction SilentlyContinue).Count
$devSymbols = @(Get-ChildItem -LiteralPath $devPublish -Filter *.pdb -Recurse -File -ErrorAction SilentlyContinue).Count
Write-Ok ("Release zip written: {0:0.0} MB, {1} files ({2} symbol file(s) left in the folder)." -f ($releaseZipInfo.Length / 1MB), $releaseZipInfo.Files, $releaseSymbols)
Write-Ok ("Dev zip written: {0:0.0} MB, {1} files ({2} symbol file(s) left in the folder)." -f ($devZipInfo.Length / 1MB), $devZipInfo.Files, $devSymbols)

# The old unversioned zip (written by the pre-v13 script) would be mistaken for
# this release. It is a generated, git-ignored artifact, so it is removed.
$legacyZip = Join-Path $sourceRoot 'SwiftLocate-Release-win-x64.zip'
if (Test-Path -LiteralPath $legacyZip) {
    Remove-Item -LiteralPath $legacyZip -Force
    Write-Info 'Removed the old unversioned Release zip.'
}

# 7. Publish, then start the Release program (owner request 2026-11-20; this
#    replaced the earlier publish-only rule). A failed start is reported and
#    never fails the rebuild — the publish itself already succeeded.
Write-Host ''
Write-Host ('=' * 74) -ForegroundColor DarkCyan
Write-Host '  Finished. Both programs published.' -ForegroundColor Cyan
Write-Host ('=' * 74) -ForegroundColor DarkCyan
Write-Host ''
Write-Host '  Release program (this is the one you run):' -ForegroundColor Yellow
Write-Host ("    " + $releaseExe)
Write-Host ("    Built " + (Get-Item -LiteralPath $releaseExe).LastWriteTime.ToString('dd\/MM\/yyyy HH:mm'))
Write-Host ''
Write-Host '  Dev diagnostics program (for tracing problems):' -ForegroundColor Yellow
Write-Host ("    " + $devExe)
Write-Host ("    Built " + (Get-Item -LiteralPath $devExe).LastWriteTime.ToString('dd\/MM\/yyyy HH:mm'))
Write-Host ''
Write-Host '  Zips (for sharing or a GitHub Release):' -ForegroundColor Yellow
foreach ($zipInfo in @($releaseZipInfo, $devZipInfo)) {
    Write-Host ("    " + $zipInfo.Path)
    Write-Host ("    " + ('{0:0.0} MB, {1} files' -f ($zipInfo.Length / 1MB), $zipInfo.Files))
}
Write-Host ''
if ($removed.Count -eq 0) {
    Write-Host '  Old build files cleaned: none were found.'
}
else {
    Write-Host ("  Old build files cleaned: {0} item(s). The two publish folders above were kept." -f $removed.Count)
}
Write-Host ''
Write-Host ("  Took {0:0} sec." -f ((Get-Date) - $startedAt).TotalSeconds) -ForegroundColor Gray
Write-Host '  Starting the Release program now.' -ForegroundColor Cyan
try {
    Start-Process -FilePath $releaseExe
    Write-Ok 'Release program started (its tray icon is now in the notification area).'
}
catch {
    Write-Host ('  Could not start it: ' + $_.Exception.Message) -ForegroundColor Red
    Write-Host '  Double-click the Release program above instead.' -ForegroundColor Yellow
}
Write-Host ''
