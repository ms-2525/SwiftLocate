@echo off
title SwiftLocate - rebuild
rem Publishes the Release + Dev SwiftLocate copies into their publish folders,
rem keeps only those two, and starts the Release program at the end. All logic
rem lives in Rebuild-SwiftLocate.ps1 beside this file.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Rebuild-SwiftLocate.ps1"
rem `set` zeroes ERRORLEVEL, so read the code from %rc%: `if errorlevel 1`
rem here would always take the success branch.
set rc=%errorlevel%
if not "%rc%"=="0" (
    echo.
    echo The rebuild did not finish. The red line above says why.
) else (
    echo.
    echo The rebuild finished. The two programs and their zips are listed above.
)
echo.
pause
exit /b %rc%
