# Publishes the one SwiftLocate program the owner runs (Release, self-contained
# folder — the publish itself is owned by scripts\Build-Release.ps1), retargets
# the Start-on-login shortcut when the owner has one, deletes every other
# SwiftLocate.exe under the project folder plus the folder that copy sits in,
# and starts the fresh copy.
$ErrorActionPreference = 'Stop'

$sourceRoot = Split-Path -Parent $PSScriptRoot
$scanRoot = $sourceRoot
if ((Split-Path -Leaf $sourceRoot) -eq 'ExplorerTypeSearch-V1-Source') {
    $parent = Split-Path -Parent $sourceRoot
    if ($parent) { $scanRoot = $parent }
}

# Canonical publish output (scripts\Build-Release.ps1; ONE EXE RULE). This is
# the only copy that is kept. If the project's TargetFramework ever changes
# again, update this single path (see AI_LEDGER "Build").
$keeper = [System.IO.Path]::GetFullPath((Join-Path $sourceRoot 'src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate.exe'))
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

function Can-DeleteFolder([string]$dir) {
    if (-not (Is-Inside $dir $scanRoot)) { return $false }
    if (Is-Inside $keeper $dir) { return $false }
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
Get-Process -Name SwiftLocate -ErrorAction SilentlyContinue | Stop-Process -Force
$deadline = (Get-Date).AddSeconds(15)
while ((Get-Date) -lt $deadline) {
    if (-not (Get-Process -Name SwiftLocate -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 200
}
if (Get-Process -Name SwiftLocate -ErrorAction SilentlyContinue) {
    throw 'SwiftLocate is still running, so the new program could not replace it.'
}

# 2. Publish Release through the canonical script. A non-zero exit means
#    nothing below runs and no copy is deleted.
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Build-Release.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "The Release publish failed ($LASTEXITCODE). No copies were deleted."
}

if (-not (Test-Path -LiteralPath $keeper)) {
    throw 'The publish finished but the program file is missing. No copies were deleted.'
}
if (-not (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $keeper) 'Everything64.dll'))) {
    throw 'The publish finished but Everything64.dll is missing beside it. No copies were deleted.'
}

# 3. Retarget Start-on-login BEFORE cleanup: if deletion fails after this,
#    login still points at the fresh copy. Fail-soft — the app owns the real
#    retarget when the owner toggles the switch.
if (Test-Path -LiteralPath $startupShortcut) {
    $shell = $null
    $shortcut = $null
    try {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($startupShortcut)
        $shortcut.TargetPath = $keeper
        $shortcut.WorkingDirectory = Split-Path -Parent $keeper
        $shortcut.Save()
        Write-Host 'Start-on-login shortcut retargeted to the new copy.'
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
$copies = @(Get-ChildItem -LiteralPath $scanRoot -Filter SwiftLocate.exe -Recurse -File -ErrorAction SilentlyContinue)
$removed = New-Object System.Collections.Generic.List[string]
foreach ($copy in ($copies | Sort-Object { $_.FullName.Length } -Descending)) {
    if (Same-Path $copy.FullName $keeper) { continue }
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

$left = @(Get-ChildItem -LiteralPath $scanRoot -Filter SwiftLocate.exe -Recurse -File -ErrorAction SilentlyContinue)
if ($left.Count -ne 1 -or -not (Same-Path $left[0].FullName $keeper)) {
    $names = ($left | ForEach-Object { $_.FullName }) -join '; '
    throw "Expected only the new program. Still found: $names"
}

# 5. Started outside this script's process, so closing the script window
#    does not close SwiftLocate.
$started = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
    CommandLine = '"' + $keeper + '"'
    CurrentDirectory = (Split-Path -Parent $keeper)
}
if ($started.ReturnValue -ne 0) {
    throw "The new program was published but did not start (code $($started.ReturnValue))."
}
Write-Host "Published and started:"
Write-Host $keeper
Write-Host ("Written " + (Get-Item -LiteralPath $keeper).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
if ($removed.Count -eq 0) {
    Write-Host "No other SwiftLocate copies were found."
}
else {
    Write-Host "Removed:"
    $removed | ForEach-Object { Write-Host $_ }
}
