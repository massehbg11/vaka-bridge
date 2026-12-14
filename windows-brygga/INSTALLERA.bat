@echo off
REM Installerar Vaka-bryggan. Kor som den vanliga anvandaren som kor Vaka (inte som administrator).
cd /d "%~dp0"
"%windir%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0installera.ps1"
echo.
pause
