@echo off
REM Testmeny for Vaka-bryggan. Bakgrundsbryggan pausas medan testet kors.
cd /d "%~dp0"
"%windir%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0brygga.ps1" -Lage test
