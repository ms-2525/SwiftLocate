@echo off
rem Publishes the Release + Dev SwiftLocate copies into their publish folders,
rem keeps only those two, and starts nothing. All logic lives in
rem Rebuild-SwiftLocate.ps1 beside this file.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Rebuild-SwiftLocate.ps1"
if errorlevel 1 (
    echo.
    echo The rebuild did not finish. The exact reason is on the lines above.
    pause
)
