@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Rebuild-SwiftLocate.ps1"
if errorlevel 1 (
    echo.
    echo The rebuild did not finish. The exact reason is on the lines above.
    pause
)
