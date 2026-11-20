# Builds the traymirror spike with the installed MSVC toolset.
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1 [-Probe]
param([switch]$Probe)
$ErrorActionPreference = 'Stop'
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'MSVC x64 toolset not found.' }
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
$app = Join-Path $PSScriptRoot 'app'
$flags = '/nologo /std:c++20 /O2 /MT /EHsc /DUNICODE /D_UNICODE /W4 /WX'
Push-Location $PSScriptRoot
try {
    if ($Probe) {
        cmd /c "call `"$vcvars`" >nul && cl $flags app\probe.cpp /Fe:app\probe.exe /Fo:app\probe.obj /link user32.lib"
        if ($LASTEXITCODE -ne 0) { throw 'probe build failed' }
        return
    }
    cmd /c "call `"$vcvars`" >nul && cl $flags app\geometry.cpp app\geometry_test.cpp /Fe:app\geometry_test.exe /Fo:app\ /link user32.lib"
    if ($LASTEXITCODE -ne 0) { throw 'tests did not build' }
    & (Join-Path $app 'geometry_test.exe')
    if ($LASTEXITCODE -ne 0) { throw 'tests failed' }
    cmd /c "call `"$vcvars`" >nul && cl $flags app\geometry.cpp app\main.cpp /Fe:app\traymirror.exe /Fo:app\ /link user32.lib dwmapi.lib ole32.lib"
    if ($LASTEXITCODE -ne 0) { throw 'app build failed' }
    Write-Host 'BUILD OK: app\traymirror.exe'
}
finally { Pop-Location }
