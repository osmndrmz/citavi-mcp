@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install-macro.ps1"
if errorlevel 1 (
    echo.
    echo Setup failed. Review the error message above.
    pause
    exit /b 1
)
echo.
pause
