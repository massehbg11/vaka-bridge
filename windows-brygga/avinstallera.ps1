# avinstallera.ps1 - tar bort Vaka-bryggan.
$Mal = Join-Path $env:LOCALAPPDATA 'VakaBrygga'
Stop-ScheduledTask -TaskName 'Vaka-brygga' -ErrorAction SilentlyContinue
Unregister-ScheduledTask -TaskName 'Vaka-brygga' -Confirm:$false -ErrorAction SilentlyContinue
Get-Process vakaklick* -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*VakaBrygga\brygga.ps1*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Start-Sleep -Seconds 1
Remove-Item $Mal -Recurse -Force -ErrorAction SilentlyContinue
$skriv = [Environment]::GetFolderPath('Desktop')
Remove-Item (Join-Path $skriv 'Stoppa Vaka-brygga.lnk'), (Join-Path $skriv 'Starta Vaka-brygga.lnk') -Force -ErrorAction SilentlyContinue
Write-Host 'Vaka-bryggan är borttagen. Vaka och personerna i Vaka påverkas inte.' -ForegroundColor Green
