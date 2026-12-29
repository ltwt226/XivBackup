@echo off
setlocal
set "SCRIPT_DIR=%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File "%SCRIPT_DIR%XivBackup-UI.ps1"
if errorlevel 1 (
    echo.
    echo XivBackup failed to start (exit code %errorlevel%).
    echo See the error message above for details.
    pause
)
endlocal
