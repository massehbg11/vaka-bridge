@echo off
cd /d "%~dp0"
"%windir%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0avinstallera.ps1"
echo.
pause
