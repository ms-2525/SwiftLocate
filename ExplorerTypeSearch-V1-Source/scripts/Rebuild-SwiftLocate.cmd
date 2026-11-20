@echo off
title SwiftLocate - rebuild
rem Publishes the Release + Dev SwiftLocate copies into their publish folders,
rem keeps only those two, and starts the Release program at the end. All logic
rem lives in Rebuild-SwiftLocate.ps1 beside this file.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Rebuild-SwiftLocate.ps1"
set rc=%errorlevel%
if errorlevel 1 (
    echo.
    echo The rebuild did not finish. The red line above says why.
) else (
    echo.
    echo The rebuild finished. The two programs and the zip are listed above.
)
echo.
pause
exit /b %rc%
