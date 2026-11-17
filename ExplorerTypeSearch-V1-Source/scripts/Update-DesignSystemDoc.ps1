<#
.SYNOPSIS
    Regenerates the token table in docs/DESIGN-SYSTEM.md from the real
    token list in UI/Design/Tokens.xaml.

.DESCRIPTION
    The design contract must never be typed by hand. This script reads every
    x:Key declared in Tokens.xaml and rewrites the block between the
    GENERATED TOKENS markers. DesignSystemDocTests fails when the file on
    disk disagrees with the dictionary, so run this after adding or changing
    a token:

        scripts\Update-DesignSystemDoc.ps1
#>
[CmdletBinding()]
param(
    [string] $RepoRoot
)

$ErrorActionPreference = 'Stop'

if (-not $RepoRoot) {
    $RepoRoot = if ($PSScriptRoot) { Split-Path -Parent $PSScriptRoot } else { (Get-Location).Path }
}

$tokensPath = Join-Path $RepoRoot 'src\ExplorerTypeSearch\UI\Design\Tokens.xaml'
$docPath    = Join-Path $RepoRoot 'docs\DESIGN-SYSTEM.md'

if (-not (Test-Path $tokensPath)) { throw "Token dictionary not found: $tokensPath" }
if (-not (Test-Path $docPath))    { throw "Design contract not found: $docPath" }

$pattern = '<(?<type>[A-Za-z:]+)\s+x:Key="(?<key>[^"]+)"(?<rest>[^>]*?)(?:/>|>(?<inner>.*?)</[A-Za-z:]+>)'
$rows = [System.Collections.Generic.List[string]]::new()

foreach ($m in [regex]::Matches([System.IO.File]::ReadAllText($tokensPath), $pattern, 'Singleline')) {
    $type = $m.Groups['type'].Value
    $key  = $m.Groups['key'].Value
    $rest = $m.Groups['rest'].Value

    if ($type.EndsWith('SolidColorBrush')) {
        $color = [regex]::Match($rest, 'Color="([^"]+)"').Groups[1].Value
        $value = if ($color) { $color } else { '(complex)' }
    }
    elseif (-not $m.Groups['inner'].Success) {
        $value = '(empty)'
    }
    elseif ($m.Groups['inner'].Value.Contains('<')) {
        $value = '(complex)'
    }
    else {
        $value = $m.Groups['inner'].Value.Trim()
    }

    $rows.Add("| ``$key`` | ``$value`` |")
}

$block = @(
    '<!-- BEGIN GENERATED TOKENS -->'
    '| Token | Value |'
    '|---|---|'
) + $rows + @(
    '<!-- END GENERATED TOKENS -->'
)

$doc = [System.IO.File]::ReadAllText($docPath)
$marker = '(?s)<!-- BEGIN GENERATED TOKENS -->.*?<!-- END GENERATED TOKENS -->'
if (-not [regex]::IsMatch($doc, $marker)) {
    throw "The GENERATED TOKENS markers are missing from $docPath"
}

$updated = [regex]::Replace($doc, $marker, [System.Text.RegularExpressions.MatchEvaluator]{
    param($match)
    ($block -join "`r`n")
})

[System.IO.File]::WriteAllText($docPath, $updated, [System.Text.UTF8Encoding]::new($false))
Write-Host "Wrote $($rows.Count) tokens to docs/DESIGN-SYSTEM.md"
