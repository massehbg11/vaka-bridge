# stoppa.ps1 - stoppar Vaka-bryggan tills den startas igen (STARTA.bat eller omstart av datorn).
Stop-ScheduledTask -TaskName 'Vaka-brygga' -ErrorAction SilentlyContinue
$p = @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*brygga.ps1*' })
foreach ($x in $p) { Stop-Process -Id $x.ProcessId -Force -ErrorAction SilentlyContinue }
Get-Process vakaklick* -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
& taskkill.exe /F /T /IM "vakaklick*" 2>&1 | Out-Null
Get-ChildItem (Join-Path $env:LOCALAPPDATA 'VakaBrygga\tmp') -File -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
if ($p.Count -gt 0) { Write-Host 'Vaka-bryggan är stoppad.' -ForegroundColor Yellow } else { Write-Host 'Vaka-bryggan var redan stoppad.' }
Write-Host 'Ändringar från WordPress väntar i kön tills bryggan startas igen.'
Write-Host 'Om en importguide eller dialog ligger kvar öppen i Vaka kan du stänga den (Avbryt).'
