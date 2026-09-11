$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not (Test-Path 'src\ExplorerTypeSearch\Native\Everything64.dll')) {
    & powershell -ExecutionPolicy Bypass -File 'scripts\Get-EverythingSdk.ps1'
}

dotnet restore
dotnet build ExplorerTypeSearch.sln -c Release -p:Platform=x64
# NOTE (2026-09-10): PublishSingleFile MUST stay false. Single-file Release
# crashes deterministically at startup inside WPF HwndSubclass
# (DllNotFoundException in SetWindowLongPtrWndProc — 5 Event Viewer hits,
# including a pre-existing build) while identical code as folder-publish and
# Debug runs clean. Do not re-enable without a verified startup run.
dotnet publish src\ExplorerTypeSearch\ExplorerTypeSearch.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false
