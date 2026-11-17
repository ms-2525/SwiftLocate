# Canonical Release publish (self-contained FOLDER). Rebuild-SwiftLocate.ps1
# calls this script, so every failure must exit non-zero (the caller deletes
# nothing and starts nothing unless this exits 0).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not (Test-Path 'src\ExplorerTypeSearch\Native\Everything64.dll')) {
    & powershell -ExecutionPolicy Bypass -File 'scripts\Get-EverythingSdk.ps1'
    if ($LASTEXITCODE -ne 0) { Write-Host "Could not obtain Everything64.dll ($LASTEXITCODE)."; exit 1 }
}

dotnet restore
if ($LASTEXITCODE -ne 0) { Write-Host "dotnet restore failed ($LASTEXITCODE)."; exit 1 }

dotnet build ExplorerTypeSearch.sln -c Release -p:Platform=x64 -warnaserror
if ($LASTEXITCODE -ne 0) { Write-Host "The Release build failed ($LASTEXITCODE)."; exit 1 }

# NOTE (2026-09-10): PublishSingleFile MUST stay false. Single-file Release
# crashes deterministically at startup inside WPF HwndSubclass
# (DllNotFoundException in SetWindowLongPtrWndProc — 5 Event Viewer hits,
# including a pre-existing build) while identical code as folder-publish and
# Debug runs clean. Do not re-enable without a verified startup run.
# -p:Platform=x64 (AGENTS.md rule 1) on its own moves the output under
# bin\x64; -o pins it to the one publish folder the Start-on-login shortcut
# and AGENTS.md rule 2 name.
dotnet publish src\ExplorerTypeSearch\ExplorerTypeSearch.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:Platform=x64 -warnaserror -o src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish
exit $LASTEXITCODE
