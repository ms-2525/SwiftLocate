# Rebuilds the one SwiftLocate program the owner runs, then deletes every
# other SwiftLocate.exe under the project folder and the folder that copy
# sits in. Does not publish to GitHub and does not build a Release copy.
$ErrorActionPreference = 'Stop'

$sourceRoot = Split-Path -Parent $PSScriptRoot
$scanRoot = $sourceRoot
if ((Split-Path -Leaf $sourceRoot) -eq 'ExplorerTypeSearch-V1-Source') {
    $parent = Split-Path -Parent $sourceRoot
    if ($parent) { $scanRoot = $parent }
}

$keeper = [System.IO.Path]::GetFullPath((Join-Path $sourceRoot 'src\ExplorerTypeSearch\bin\x64\Debug\net10.0-windows\win-x64\SwiftLocate.exe'))
$project = Join-Path $sourceRoot 'src\ExplorerTypeSearch\ExplorerTypeSearch.csproj'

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

Get-Process -Name SwiftLocate -ErrorAction SilentlyContinue | Stop-Process -Force
$deadline = (Get-Date).AddSeconds(15)
while ((Get-Date) -lt $deadline) {
    if (-not (Get-Process -Name SwiftLocate -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 200
}
if (Get-Process -Name SwiftLocate -ErrorAction SilentlyContinue) {
    throw 'SwiftLocate is still running, so the new program could not replace it.'
}

Push-Location $sourceRoot
try {
    # Rebuild, not an incremental build: an up-to-date skip would leave the
    # previous exe in place, and the owner asked for a new file.
    & dotnet build $project -t:Rebuild -p:Platform=x64 -warnaserror
    if ($LASTEXITCODE -ne 0) { throw "The build failed ($LASTEXITCODE). No copies were deleted." }
}
finally {
    Pop-Location
}

if (-not (Test-Path -LiteralPath $keeper)) {
    throw 'The build finished but the program file is missing. No copies were deleted.'
}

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

# Started outside this script's process, so closing the script window
# does not close SwiftLocate.
$started = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
    CommandLine = '"' + $keeper + '"'
    CurrentDirectory = (Split-Path -Parent $keeper)
}
if ($started.ReturnValue -ne 0) {
    throw "The new program was built but did not start (code $($started.ReturnValue))."
}
Write-Host "Built and started:"
Write-Host $keeper
Write-Host ("Written " + (Get-Item -LiteralPath $keeper).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
if ($removed.Count -eq 0) {
    Write-Host "No other SwiftLocate copies were found."
}
else {
    Write-Host "Removed:"
    $removed | ForEach-Object { Write-Host $_ }
}
