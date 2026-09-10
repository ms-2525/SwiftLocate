# Creates/resets the deterministic E2E fixture (TEST-STRATEGY.md section 4).
# Safe by design: only ever touches C:\ExplorerTypeSearch-Test\.
param([string]$Root = 'C:\ExplorerTypeSearch-Test\')
$ErrorActionPreference = 'Stop'

if (-not $Root.StartsWith('C:\ExplorerTypeSearch-Test')) {
    throw "Refusing to touch anything outside C:\ExplorerTypeSearch-Test\ (got: $Root)"
}
if (Test-Path -LiteralPath $Root) { Remove-Item -LiteralPath $Root -Recurse -Force }
New-Item -ItemType Directory -Force -Path $Root | Out-Null

$files = @(
    'Alpha.txt',
    'Alpha Report.pdf',
    'Annual Report 2026.pdf',
    'Invoice March.pdf',
    'Invoice April.pdf',
    'invoice-final.pdf',
    'Notes.txt',
    '12345.txt',
    'file with spaces.txt',
    'Unicode-टेस्ट.txt',
    'Project X\README.txt',
    'Project X\invoice.docx'
)
foreach ($f in $files) {
    $p = Join-Path $Root $f
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $p) | Out-Null
    New-Item -ItemType File -Force -Path $p | Out-Null
}
New-Item -ItemType Directory -Force -Path (Join-Path $Root 'Empty Folder') | Out-Null

$missing = @($files | Where-Object { -not (Test-Path -LiteralPath (Join-Path $Root $_)) })
if ($missing.Count -gt 0) { throw "Fixture incomplete, missing: $($missing -join ', ')" }
echo "Fixture ready at $Root ($($files.Count) files + 'Empty Folder')"
