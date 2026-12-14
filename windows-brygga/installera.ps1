# installera.ps1 - installerar Vaka-bryggan för den inloggade användaren.
# Kör som den användare som kör Vaka (inte som administratör).
$ErrorActionPreference = 'Stop'
$Kalla = Split-Path -Parent $MyInvocation.MyCommand.Path
$Mal = Join-Path $env:LOCALAPPDATA 'VakaBrygga'
$Uppgift = 'Vaka-brygga'

function Fraga([string]$text, [string]$standard) {
    $svar = Read-Host ("{0}{1}" -f $text, $(if ($standard) { " [$standard]" } else { '' }))
    if ([string]::IsNullOrWhiteSpace($svar)) { return $standard }
    return $svar.Trim()
}
function Krypt([Security.SecureString]$s) { return ConvertFrom-SecureString $s }
function Klartext([Security.SecureString]$s) {
    $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
}

Write-Host ''
Write-Host '=== Installera Vaka-brygga ===' -ForegroundColor Cyan
Write-Host "Användare: $env:USERDOMAIN\$env:USERNAME"
Write-Host 'Uppgifterna för WordPress finns under Vaka-brygga > Anläggningar.'
Write-Host ''

# befintliga inställningar (vid ominstallation)
$gammal = $null
if (Test-Path (Join-Path $Mal 'config.json')) {
    $gammal = Get-Content (Join-Path $Mal 'config.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Write-Host 'Befintliga inställningar hittades. Tryck Enter för att behålla ett värde.' -ForegroundColor Yellow
}

$wp = Fraga 'WordPress-adress' $(if ($gammal) { $gammal.wp_url } else { 'https://nvskontorshotell.se' })
$anl = Fraga 'Anläggning-ID' $(if ($gammal) { [string]$gammal.anlaggning } else { '' })
$nyckelSs = Read-Host 'Nyckel (visas inte)' -AsSecureString
if ($nyckelSs.Length -eq 0 -and $gammal) { $nyckelKrypt = $gammal.nyckel_krypt } else { $nyckelKrypt = Krypt $nyckelSs }

# testa anslutningen innan något sparas
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $nyckel = Klartext (ConvertTo-SecureString $nyckelKrypt)
    $svar = Invoke-RestMethod -Method Post -Uri ($wp.TrimEnd('/') + '/wp-json/vaka-brygga/v1/brygga/ping') -UseBasicParsing `
        -Headers @{ 'X-Vaka-Anlaggning' = $anl; 'Authorization' = 'Bearer ' + $nyckel } `
        -ContentType 'application/json' -Body '{"status":{"vaka":"installeras"}}' -TimeoutSec 30
    Write-Host "Anslutning OK – anläggning: $($svar.anlaggning)" -ForegroundColor Green
} catch {
    Write-Host "Kunde inte ansluta till WordPress: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host 'Kontrollera adress, anläggning-ID och nyckel och försök igen.'
    exit 1
}

$anv = Fraga 'Användarnamn i Vaka' $(if ($gammal) { $gammal.vaka_anvandare } else { '' })
$losSs = Read-Host 'Lösenord i Vaka (visas inte)' -AsSecureString
if ($losSs.Length -eq 0 -and $gammal) { $losKrypt = $gammal.vaka_losen_krypt } else { $losKrypt = Krypt $losSs }

# hitta genvägen som startar Vaka (skrivbord, OneDrive-skrivbord, startmeny)
Write-Host 'Letar efter Vaka-genvägar ...'
$platser = @(
    [Environment]::GetFolderPath('Desktop'),
    [Environment]::GetFolderPath('CommonDesktopDirectory'),
    [Environment]::GetFolderPath('Programs'),
    [Environment]::GetFolderPath('CommonPrograms'),
    (Join-Path $env:USERPROFILE 'Desktop'),
    (Join-Path $env:USERPROFILE 'Skrivbord')
)
$platser += Get-ChildItem $env:USERPROFILE -Directory -Filter 'OneDrive*' -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName }
$platser += Get-ChildItem 'C:\Users' -Directory -ErrorAction SilentlyContinue | ForEach-Object { Join-Path $_.FullName 'Desktop' }
$skal = New-Object -ComObject WScript.Shell
$kandidater = @()
foreach ($m in ($platser | Where-Object { $_ -and (Test-Path $_) } | Select-Object -Unique)) {
    foreach ($l in (Get-ChildItem $m -Filter '*.lnk' -Recurse -Depth 3 -ErrorAction SilentlyContinue)) {
        $lankMal = ''
        try { $g = $skal.CreateShortcut($l.FullName); $lankMal = $g.TargetPath + ' ' + $g.Arguments } catch {}
        if ($l.Name -like '*Vaka*' -or $lankMal -like '*javaws*' -or $lankMal -like '*pico.run*') { $kandidater += $l.FullName }
    }
}
$kandidater = @($kandidater | Select-Object -Unique)
if ($gammal -and $gammal.vaka_start -and (Test-Path $gammal.vaka_start)) { $kandidater = @($gammal.vaka_start) + @($kandidater | Where-Object { $_ -ne $gammal.vaka_start }) }

$start = ''
if ($kandidater.Count -gt 0) {
    Write-Host 'Hittade:'
    for ($i = 0; $i -lt $kandidater.Count; $i++) { Write-Host ("  {0}  {1}" -f ($i + 1), $kandidater[$i]) }
    $val = Fraga 'Välj genväg (siffra) eller klistra in en sökväg' '1'
    if ($val -match '^\d+$' -and [int]$val -ge 1 -and [int]$val -le $kandidater.Count) { $start = $kandidater[[int]$val - 1] } else { $start = $val }
} else {
    # ingen genväg: leta upp Vakas JNLP-adress i Javas cache
    Write-Host 'Hittade ingen Vaka-genväg – letar i Javas cache ...' -ForegroundColor Yellow
    $jnlp = @()
    $cache = Join-Path $env:USERPROFILE 'AppData\LocalLow\Sun\Java\Deployment\cache'
    foreach ($idx in (Get-ChildItem $cache -Filter '*.idx' -Recurse -ErrorAction SilentlyContinue)) {
        $txt = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($idx.FullName))
        foreach ($m in [regex]::Matches($txt, 'https?://[\x21-\x7e]*pico\.run[\x21-\x7e]*jnlp')) { $jnlp += $m.Value }
    }
    $jnlp = @($jnlp | Select-Object -Unique)
    $forslag = if ($jnlp.Count -gt 0) { $jnlp[0] } else { '' }
    if ($forslag) { Write-Host "Hittade Vakas startadress: $forslag" -ForegroundColor Green }
    $start = Fraga 'Startadress (Enter för att använda den) eller sökväg till genväg' $forslag
}
$start = $start.Trim().Trim('"').Trim("'")
$javaws = ''
if ($start -match '^https?://') {
    $javaws = Get-ChildItem "${env:ProgramFiles(x86)}\Java\*\bin\javaws.exe", "$env:ProgramFiles\Java\*\bin\javaws.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $javaws) { Write-Host 'Hittar inte javaws.exe (Java Web Start).' -ForegroundColor Red; exit 1 }
    Write-Host "Vaka startas med: $javaws $start" -ForegroundColor Green
} elseif (-not $start -or -not (Test-Path -LiteralPath $start)) {
    Write-Host "Hittar inte: $start" -ForegroundColor Red
    Write-Host 'Tips: håll ned Skift, högerklicka på Vaka-ikonen och välj "Kopiera som sökväg". Kör sedan INSTALLERA.bat igen.'
    exit 1
}
if (-not $javaws) { Write-Host "Vaka startas med: $start" -ForegroundColor Green }

# kopiera filer
$Mal = Join-Path $env:LOCALAPPDATA 'VakaBrygga'
if (-not $Mal.StartsWith($env:LOCALAPPDATA)) { Write-Host "Fel målmapp: $Mal" -ForegroundColor Red; exit 1 }
Stop-ScheduledTask -TaskName $Uppgift -ErrorAction SilentlyContinue
Get-Process vakaklick -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*VakaBrygga\brygga.ps1*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
New-Item -ItemType Directory -Force -Path $Mal | Out-Null
foreach ($f in 'brygga.ps1', 'vaka.cs', 'TEST.bat', 'LASMIG.txt', 'stoppa.ps1', 'starta.ps1', 'STOPPA.bat', 'STARTA.bat', 'avinstallera.ps1', 'AVINSTALLERA.bat') { Copy-Item (Join-Path $Kalla $f) $Mal -Force }

# genvägar på skrivbordet för att stoppa och starta bryggan
try {
    $skal2 = New-Object -ComObject WScript.Shell
    $skriv = [Environment]::GetFolderPath('Desktop')
    foreach ($g in @(@('Stoppa Vaka-brygga', 'STOPPA.bat'), @('Starta Vaka-brygga', 'STARTA.bat'))) {
        $lnk = $skal2.CreateShortcut((Join-Path $skriv ($g[0] + '.lnk')))
        $lnk.TargetPath = Join-Path $Mal $g[1]
        $lnk.WorkingDirectory = $Mal
        $lnk.IconLocation = "$env:windir\System32\shell32.dll," + $(if ($g[1] -eq 'STOPPA.bat') { '131' } else { '137' })
        $lnk.Save()
    }
    Write-Host 'Genvägar "Stoppa Vaka-brygga" och "Starta Vaka-brygga" finns på skrivbordet.' -ForegroundColor Green
} catch { Write-Host "Kunde inte skapa genvägar: $($_.Exception.Message)" -ForegroundColor Yellow }

$cfg = [ordered]@{
    wp_url           = $wp.TrimEnd('/')
    anlaggning       = [int]$anl
    nyckel_krypt     = $nyckelKrypt
    vaka_anvandare   = $anv
    vaka_losen_krypt = $losKrypt
    vaka_start       = $start
    vaka_javaws      = $javaws
    vaka_ip          = $(if ($gammal -and $gammal.vaka_ip) { $gammal.vaka_ip } elseif ($start -match '^https?://([^/:]+)') { $Matches[1] } else { '192.168.0.201' })
    intervall_sek    = 20
}
$cfg | ConvertTo-Json | Set-Content -Path (Join-Path $Mal 'config.json') -Encoding UTF8

# schemalagd uppgift: startar när användaren loggar in, startas om vid fel
$anvandare = "$env:USERDOMAIN\$env:USERNAME"
$a = New-ScheduledTaskAction -Execute "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" `
    -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$Mal\brygga.ps1`""
$t = New-ScheduledTaskTrigger -AtLogOn -User $anvandare
$p = New-ScheduledTaskPrincipal -UserId $anvandare -LogonType Interactive -RunLevel Limited
$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable `
    -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $Uppgift -Action $a -Trigger $t -Principal $p -Settings $s -Force | Out-Null

Write-Host ''
$testa = Fraga 'Vill du testa bryggan nu innan den startar i bakgrunden? (J/N)' 'J'
if ($testa -match '^[jJ]') {
    & "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$Mal\brygga.ps1" -Lage test
}
Start-ScheduledTask -TaskName $Uppgift

Write-Host ''
Write-Host '==================================================================' -ForegroundColor Green
Write-Host ' Vaka-bryggan är installerad och körs i bakgrunden.' -ForegroundColor Green
Write-Host ' Den startar automatiskt när du loggar in i Windows.' -ForegroundColor Green
Write-Host '==================================================================' -ForegroundColor Green
Write-Host " Mapp:  $Mal"
Write-Host " Logg:  $Mal\logg"
Write-Host " Test:  $Mal\TEST.bat"
Write-Host ''
Write-Host ' Låt datorn vara på, inloggad och nätansluten, och stäng av viloläget.'
Write-Host ''
