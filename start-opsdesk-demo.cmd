@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\start-opsdesk.ps1" -Fresh -RichDemo %*
if errorlevel 1 pause
