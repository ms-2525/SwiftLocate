# Builds the spike and runs its pure-rule self-test.
# The gate's only command: a non-zero exit means the slice is not done.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet build app\traymirror.csproj -c Release --nologo | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'build failed' }
    & (Join-Path $PSScriptRoot 'app\bin\Release\net10.0-windows\traymirror.exe') '--selftest'
    if ($LASTEXITCODE -ne 0) { throw 'selftest failed' }
}
finally { Pop-Location }
