@echo off
cd /d "%~dp0"
"%windir%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0starta.ps1"
echo.
echo Fonstret stangs av sig sjalvt om 8 sekunder.
timeout /t 8 >nul
