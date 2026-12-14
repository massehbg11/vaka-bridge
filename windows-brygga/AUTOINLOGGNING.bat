@echo off
REM Forbereder automatisk inloggning i Windows sa att Vaka-bryggan startar efter omstart.
net session >nul 2>&1
if errorlevel 1 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
reg add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device" /v DevicePasswordLessBuildVersion /t REG_DWORD /d 0 /f >nul
echo.
echo I rutan som oppnas nu:
echo  1. Markera anvandaren Vasby.
echo  2. Bocka UR "Anvandarna maste ange anvandarnamn och losenord for att anvanda datorn".
echo  3. Klicka OK och skriv in Windows-losenordet for Vasby tva ganger.
echo.
start "" netplwiz
pause
