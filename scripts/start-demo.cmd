@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-demo.ps1" %*
echo.
echo Demo windows are open. Close them to stop the demo.
pause
