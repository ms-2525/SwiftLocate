@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Rebuild-SwiftLocate.ps1"
if errorlevel 1 (
    echo.
    echo The new program was not published. Other copies were left as they were.
    pause
)
