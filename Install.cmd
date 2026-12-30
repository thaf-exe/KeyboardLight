@echo off
rem Installs or updates Keyboard Light. Windows asks for admin permission once.
if not exist "%~dp0tools\Install.ps1" (
    echo Please extract the whole zip file first, then run Install.cmd from the extracted folder.
    pause
    exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\Install.ps1"
pause
