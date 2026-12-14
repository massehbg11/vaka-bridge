# brygga.ps1 - Vaka-brygga: hämtar uppdrag från WordPress och utför dem i Axema Vaka.
# Körs i bakgrunden som en schemalagd uppgift när användaren loggar in (se installera.ps1).
# Kräver inte Python. Måste köras i den inloggade användarens session (styr Vaka-fönstret).
param(
    [ValidateSet('tjanst', 'test')] [string]$Lage = 'tjanst'
)

$ErrorActionPreference = 'Stop'
$Version = '0.2.9'
$Mapp = Split-Path -Parent $MyInvocation.MyCommand.Path
$ConfigFil = Join-Path $Mapp 'config.json'
$LoggMapp = Join-Path $Mapp 'logg'
$TmpMapp = Join-Path $Mapp 'tmp'
New-Item -ItemType Directory -Force -Path $LoggMapp, $TmpMapp | Out-Null

# ------------------------------------------------------------------ logg

function Logg([string]$t) {
    $rad = '[{0}] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $t
    try {
        Add-Content -Path (Join-Path $LoggMapp ('brygga_{0}.log' -f (Get-Date -Format 'yyyy-MM-dd'))) -Value $rad -Encoding UTF8
    } catch {}
    Write-Host $rad
}

Get-ChildItem $LoggMapp -File -ErrorAction SilentlyContinue |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-30) } |
    Remove-Item -Force -ErrorAction SilentlyContinue
# kvarlämnade importfiler (innehåller PIN) raderas alltid
Get-ChildItem $TmpMapp -File -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

function Skarmbild([string]$namn) {
    try {
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds
        $bmp = New-Object Drawing.Bitmap $s.Width, $s.Height
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($s.Location, [Drawing.Point]::Empty, $s.Size)
        $fil = Join-Path $LoggMapp ('{0}_{1}.png' -f $namn, (Get-Date -Format 'yyyyMMdd_HHmmss'))
        $bmp.Save($fil, [Drawing.Imaging.ImageFormat]::Png)
        $g.Dispose(); $bmp.Dispose()
        Get-ChildItem $LoggMapp -Filter '*.png' | Sort-Object LastWriteTime -Descending | Select-Object -Skip 20 | Remove-Item -Force
        Logg "Skärmbild sparad: $fil"
    } catch { Logg "Kunde inte ta skärmbild: $($_.Exception.Message)" }
}

# ------------------------------------------------------------------ en brygga åt gången

if ($Lage -eq 'test') {
    # pausa bakgrundsbryggan medan testet körs
    Stop-ScheduledTask -TaskName 'Vaka-brygga' -ErrorAction SilentlyContinue
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -like '*brygga.ps1*' -and $_.CommandLine -notlike '*-Lage test*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 1
}

$mutex = New-Object Threading.Mutex($false, 'Local\VakaBrygga')
if (-not $mutex.WaitOne(0)) {
    Logg 'En annan brygga körs redan på den här datorn. Avslutar.'
    exit 1
}

# ------------------------------------------------------------------ inställningar

function Avkryptera([string]$s) {
    if (-not $s) { return '' }
    $ss = ConvertTo-SecureString $s
    $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($ss)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
}

if (-not (Test-Path $ConfigFil)) { Logg "Hittar inte $ConfigFil. Kör INSTALLERA.bat först."; exit 1 }
$cfg = Get-Content $ConfigFil -Raw -Encoding UTF8 | ConvertFrom-Json
$Nyckel = Avkryptera $cfg.nyckel_krypt
$Losen = Avkryptera $cfg.vaka_losen_krypt
$Bas = ([string]$cfg.wp_url).TrimEnd('/') + '/wp-json/vaka-brygga/v1/brygga/'
$Intervall = [Math]::Max(10, [int]$cfg.intervall_sek)
try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch {}

function WP([string]$vag, $data) {
    $json = ConvertTo-Json -InputObject $data -Depth 6 -Compress
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    $rubriker = @{ 'X-Vaka-Anlaggning' = [string]$cfg.anlaggning; 'Authorization' = 'Bearer ' + $Nyckel }
    return Invoke-RestMethod -Method Post -Uri ($Bas + $vag) -Headers $rubriker `
        -ContentType 'application/json; charset=utf-8' -Body $bytes -TimeoutSec 30 -UseBasicParsing
}

# ------------------------------------------------------------------ Vaka-styrning (C#)

if (-not [Environment]::Is64BitProcess) { Logg 'Bryggan måste köras i 64-bitars PowerShell.'; exit 1 }
$dll = Join-Path $env:windir 'System32\WindowsAccessBridge-64.dll'
if (-not (Test-Path $dll)) {
    $dll = Get-ChildItem "$env:ProgramFiles\Java\*\bin\WindowsAccessBridge-64.dll" -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty FullName
}
if (-not $dll) { Logg 'Hittar inte WindowsAccessBridge-64.dll. Är 64-bitars Java installerat?'; exit 1 }

# vaka.cs kompileras till vakaklick.exe, som både bryggan och klick-hjälpprogrammet använder
$kalla = Join-Path $Mapp 'vaka.cs'
Get-Process vakaklick* -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
$kod = (Get-Content $kalla -Raw -Encoding UTF8).Replace('DLLSOKVAG', $dll)
# filnamnet bygger på innehållet, så en låst gammal fil aldrig hindrar en ny kompilering
$sha = [Security.Cryptography.SHA256]::Create()
$hash = -join ($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($kod))[0..5] | ForEach-Object { $_.ToString('x2') })
$exe = Join-Path $Mapp ("vakaklick_$hash.exe")
foreach ($gammal in Get-ChildItem (Join-Path $Mapp 'vakaklick*.exe') -ErrorAction SilentlyContinue) {
    if ($gammal.FullName -ne $exe) { Remove-Item $gammal.FullName -Force -ErrorAction SilentlyContinue }
}
if (-not (Test-Path $exe)) {
    Logg 'Kompilerar Vaka-styrningen ...'
    try {
        Add-Type -TypeDefinition $kod -Language CSharp -OutputAssembly $exe -OutputType ConsoleApplication -ErrorAction Stop
    } catch {
        Logg ("FEL vid kompilering: " + $_.Exception.Message)
        Remove-Item $exe -Force -ErrorAction SilentlyContinue
        exit 1
    }
    Logg "Kompilerat: $exe"
}
if (-not ('VakaRobot' -as [type])) { [Reflection.Assembly]::LoadFrom($exe) | Out-Null }
[Jab]::Starta()
$loggare = [Action[string]] { param($m) Logg $m }
$robot = New-Object VakaRobot -ArgumentList ([string]$cfg.vaka_start), ([string]$cfg.vaka_anvandare), $Losen, $loggare
if ($cfg.vaka_javaws) { $robot.JavawsSokvag = [string]$cfg.vaka_javaws }
if ($cfg.vaka_ip) { $robot.VakaVard = [string]$cfg.vaka_ip }

# ------------------------------------------------------------------ jobb

$CsvHuvud = 'Namn;Identitetstyp (0=em 1=kod 2=rf 3=mifare);Identitetsid;Identitetsstatus (0=på 1=av);PIN;Starttid;Sluttid;Behörighetsgrupp;Email;Person Telefonnr;Person Snabbnr;Person Linje (0=lokal 1=analog 2=extern);Placering;OrgGrupp;Telefonnr;Snabbnr;Anteckning 1;Anteckning 2;Frinummer;Utökad fritext;Linje (0=lokal 1=analog 2=extern);Dörrstyrning;Relästyrning;Floor;Apartment'

function SkapaCsv($j) {
    $f = @('') * 25
    $f[0] = [string]$j.vaka_namn
    $f[1] = '0'                      # EM-bricka
    $f[2] = [string]$j.tagg
    $f[3] = '0'                      # identitet på (spärras aldrig)
    $f[4] = [string]$j.pin
    $f[7] = [string]$j.grupp
    $f[10] = '0'
    $f[13] = [string]$j.orggrupp
    foreach ($v in $f) { if ($v -match '[;\r\n"]') { throw "Ogiltigt tecken i importdata." } }
    $text = $CsvHuvud + "`r`n" + ($f -join ';') + "`r`n"
    $fil = Join-Path $TmpMapp ('import_' + [guid]::NewGuid().ToString('N') + '.csv')
    [IO.File]::WriteAllBytes($fil, [Text.Encoding]::GetEncoding(1252).GetBytes($text))
    return $fil
}

function UtforJobb($j) {
    $fil = $null
    try {
        $robot.SakerstallInloggad()
        if ($j.typ -eq 'spara') {
            $fil = SkapaCsv $j
            $robot.Importera($fil, [string]$j.vaka_namn, [string]$j.tagg, [string]$j.grupp)
            return @{ ok = $true; info = 'Inlagd och kontrollerad i Vaka' }
        }
        if ($j.typ -eq 'ta_bort') {
            $r = $robot.TaBort([string]$j.vaka_namn)
            return @{ ok = $true; info = $r }
        }
        return @{ ok = $false; fel = "Okänd jobbtyp: $($j.typ)"; permanent = $true }
    } catch {
        $ex = $_.Exception
        while ($ex.InnerException -and -not ($ex -is [VakaFel])) { $ex = $ex.InnerException }
        $perm = ($ex -is [VakaFel]) -and $ex.Permanent
        Logg "FEL: $($ex.Message)"
        Skarmbild 'fel'
        try { $robot.StangDialoger() } catch {}
        return @{ ok = $false; fel = $ex.Message; permanent = [bool]$perm }
    } finally {
        if ($fil -and (Test-Path $fil)) { Remove-Item $fil -Force -ErrorAction SilentlyContinue }
    }
}

function FelText($e) {
    $ex = $e.Exception
    while ($ex.InnerException) { $ex = $ex.InnerException }
    return $ex.Message
}

function Status {
    $l = 'okänt'
    try { $l = $robot.Lage() } catch {}
    return @{ vaka = $l; version = $Version; dator = $env:COMPUTERNAME; anvandare = $env:USERNAME }
}

# ------------------------------------------------------------------ testläge

if ($Lage -eq 'test') {
    $testJobb = @{ typ = 'spara'; vaka_namn = 'TEST BRYGGA'; tagg = ''; pin = '9999'; grupp = ''; orggrupp = '' }
    while ($true) {
        Write-Host ''
        Write-Host '=== Vaka-brygga – test ===' -ForegroundColor Cyan
        Write-Host ' 1  Testa anslutningen till WordPress'
        Write-Host ' 2  Kontrollera Vaka (startar och loggar in vid behov)'
        Write-Host ' 3  Lägg till TEST BRYGGA i Vaka (utan behörighetsgrupp, kan inte öppna dörrar)'
        Write-Host ' 4  Lägg till TEST BRYGGA igen (testar Ersätt)'
        Write-Host ' 5  Ta bort TEST BRYGGA ur Vaka'
        Write-Host ' 6  Utför ett väntande jobb från WordPress'
        Write-Host ' Q  Avsluta'
        $val = (Read-Host 'Val').Trim().ToUpper()
        try {
            switch ($val) {
                '1' { $s = WP 'ping' @{ status = (Status) }; Write-Host "OK – anläggning '$($s.anlaggning)', $($s.vantande_jobb) väntande jobb." -ForegroundColor Green }
                '2' { $robot.SakerstallInloggad(); Write-Host 'Vaka är inloggad.' -ForegroundColor Green }
                { $_ -in '3', '4' } { $r = UtforJobb $testJobb; if ($r.ok) { Write-Host $r.info -ForegroundColor Green } else { Write-Host "FEL: $($r.fel)" -ForegroundColor Red } }
                '5' { $r = UtforJobb @{ typ = 'ta_bort'; vaka_namn = 'TEST BRYGGA' }; if ($r.ok) { Write-Host $r.info -ForegroundColor Green } else { Write-Host "FEL: $($r.fel)" -ForegroundColor Red } }
                '6' {
                    $svar = WP 'hamta' @{ status = (Status) }
                    $j = @($svar.jobb) | Select-Object -First 1
                    if (-not $j) { Write-Host 'Inga väntande jobb.' }
                    else {
                        Logg ("Jobb {0}: {1} '{2}'" -f $j.id, $j.typ, $j.vaka_namn)
                        $r = UtforJobb $j; $r.id = $j.id
                        WP 'resultat' $r | Out-Null
                        if ($r.ok) { Write-Host $r.info -ForegroundColor Green } else { Write-Host "FEL: $($r.fel)" -ForegroundColor Red }
                    }
                }
                'Q' {
                    Write-Host 'Startar bakgrundsbryggan igen.'
                    $mutex.ReleaseMutex()
                    Start-ScheduledTask -TaskName 'Vaka-brygga' -ErrorAction SilentlyContinue
                    exit 0
                }
            }
        } catch { Write-Host "FEL: $(FelText $_)" -ForegroundColor Red }
    }
}

# ------------------------------------------------------------------ tjänst

Logg "Vaka-brygga $Version startar (anläggning $($cfg.anlaggning), $($cfg.wp_url))"
$senastKoll = [datetime]::MinValue
while ($true) {
    $paus = $Intervall
    try {
        $svar = WP 'hamta' @{ status = (Status) }
        $j = @($svar.jobb) | Select-Object -First 1
        if ($j) {
            Logg ("Jobb {0}: {1} '{2}' (försök {3})" -f $j.id, $j.typ, $j.vaka_namn, $j.forsok)
            $r = UtforJobb $j
            $r.id = $j.id
            WP 'resultat' $r | Out-Null
            if ($r.ok) { Logg ("Jobb {0}: klart – {1}" -f $j.id, $r.info) } else { Logg ("Jobb {0}: fel – {1}" -f $j.id, $r.fel) }
            $paus = 2
        } elseif (((Get-Date) - $senastKoll).TotalMinutes -ge 5) {
            # håll Vaka inloggad även när inget händer
            $senastKoll = Get-Date
            try { $robot.SakerstallInloggad() } catch { Logg "Vaka: $(FelText $_)" }
        }
    } catch {
        Logg "Kunde inte nå WordPress: $(FelText $_)"
        $paus = 60
    }
    [Jab]::Pumpa($paus * 1000)
}
