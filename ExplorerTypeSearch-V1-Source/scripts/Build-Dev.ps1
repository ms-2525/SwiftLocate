# Canonical Dev publish (self-contained FOLDER, Debug configuration). The dev
# exe is the diagnostics copy: a Debug build logs Debug by default (owner split
# 2026-10-11 — the shipped Release exe stays Information-only). Mirrors
# Build-Release.ps1; Rebuild-SwiftLocate.ps1 calls this script, so every
# failure must exit non-zero.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not (Test-Path 'src\ExplorerTypeSearch\Native\Everything64.dll')) {
    & powershell -ExecutionPolicy Bypass -File 'scripts\Get-EverythingSdk.ps1'
    if ($LASTEXITCODE -ne 0) { Write-Host "Could not obtain Everything64.dll ($LASTEXITCODE)."; exit 1 }
}

dotnet restore
if ($LASTEXITCODE -ne 0) { Write-Host "dotnet restore failed ($LASTEXITCODE)."; exit 1 }

dotnet build ExplorerTypeSearch.sln -c Debug -p:Platform=x64 -warnaserror
if ($LASTEXITCODE -ne 0) { Write-Host "The Debug build failed ($LASTEXITCODE)."; exit 1 }

# Folder publish only. PublishSingleFile MUST stay false — the single-file
# Release crash inside WPF HwndSubclass (proven 2026-09-10) applies to any
# configuration; see Build-Release.ps1.
# -p:Platform=x64 (AGENTS.md rule 1) on its own moves the output under
# bin\x64; -o pins it to the one publish folder AGENTS.md rule 2 names.
dotnet publish src\ExplorerTypeSearch\ExplorerTypeSearch.csproj -c Debug -r win-x64 --self-contained true -p:PublishSingleFile=false -p:Platform=x64 -warnaserror -o src\ExplorerTypeSearch\bin\Debug\net10.0-windows10.0.19041.0\win-x64\publish
exit $LASTEXITCODE
