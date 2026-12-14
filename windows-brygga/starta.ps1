# starta.ps1 - startar Vaka-bryggan i bakgrunden.
$t = Get-ScheduledTask -TaskName 'Vaka-brygga' -ErrorAction SilentlyContinue
if (-not $t) { Write-Host 'Vaka-bryggan är inte installerad. Kör INSTALLERA.bat.' -ForegroundColor Red; exit 1 }
Start-ScheduledTask -TaskName 'Vaka-brygga'
Start-Sleep -Seconds 3
$k = @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -like '*brygga.ps1*' })
if ($k.Count -gt 0) { Write-Host 'Vaka-bryggan körs.' -ForegroundColor Green } else { Write-Host 'Bryggan startade inte – se loggen i %LOCALAPPDATA%\VakaBrygga\logg' -ForegroundColor Red }
