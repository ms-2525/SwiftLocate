$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$native = Join-Path $root 'src\ExplorerTypeSearch\Native'
New-Item -ItemType Directory -Force -Path $native | Out-Null

$url = 'https://ftp.voidtools.com/Everything-SDK.zip'
$zip = Join-Path $env:TEMP 'Everything-SDK.zip'
$extract = Join-Path $env:TEMP 'Everything-SDK-ExplorerTypeSearch'

Write-Host 'Downloading official Everything SDK...'
Invoke-WebRequest -Uri $url -OutFile $zip
if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
Expand-Archive -Path $zip -DestinationPath $extract -Force

$dll = Get-ChildItem $extract -Recurse -Filter 'Everything64.dll' | Select-Object -First 1
if (-not $dll) { throw 'Everything64.dll was not found in the SDK archive.' }

Copy-Item $dll.FullName (Join-Path $native 'Everything64.dll') -Force
Write-Host "Copied Everything64.dll to $native"
