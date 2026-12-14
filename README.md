# Vaka-brygga

Kopplar ett WordPress-bokningssystem till passersystemet **Axema Vaka** (testat med PC-klienten 3.77.01).
WordPress lägger till, uppdaterar och tar bort personer, taggar och PIN-koder, och en brygga på datorn med
Vaka-klienten för in ändringarna i Vaka.

```
WordPress (tillägget vaka-brygga)  <──  bryggan hämtar jobb över HTTPS  ──  Windows-dator med Vaka-klienten
   kö, personer, krypterade PIN                                             styr Vaka via Java Access Bridge
```

Bryggan frågar WordPress efter jobb, så datorn vid anläggningen behöver inga öppna portar. Flera anläggningar
kan köras parallellt: varje anläggning får ett eget ID och en egen nyckel i WordPress.

## Innehåll

| Mapp | Vad |
|---|---|
| `wordpress-plugin/vaka-brygga/` | WordPress-tillägg: tabeller, REST-API för bryggan, adminsidor och PHP-funktioner för bokningssystemet |
| `windows-brygga/` | Bryggan för Windows (PowerShell + C#, ingen Python). Läs `LASMIG.txt` |

## WordPress-tillägget

Kopiera `wordpress-plugin/vaka-brygga` till `wp-content/plugins/` och aktivera det. Menyn **Vaka-brygga** har
sidorna Personer, Kö och logg och Anläggningar. Skapa en anläggning för att få anläggnings-ID och nyckel.

Funktioner för bokningssystemet (`includes/api.php`):

- `vakab_spara_kund($anlaggning_id, $ref, $forrad, $namn, $pin = null, $tagg = null)`: lägg till eller uppdatera
- `vakab_satt_tagg($anlaggning_id, $ref, $tagg)`: tagg vid utlämning
- `vakab_ny_pin($anlaggning_id, $ref, $pin = null)`
- `vakab_ta_bort_kund($anlaggning_id, $ref)`: när bokningen är slut
- `vakab_kund_status($anlaggning_id, $ref)`

Kunder spärras aldrig, de tas bort. PIN-koder lagras krypterade (AES-256-GCM) och lämnas bara ut till bryggan.

## Bryggan

Kör `INSTALLERA.bat` som vanlig användare på datorn med Vaka. Installationen frågar efter WordPress-adress,
anläggnings-ID, nyckel och Vakas användarnamn och lösenord. Nyckel och lösenord sparas krypterade med Windows
DPAPI. Bryggan startar vid inloggning (schemalagd aktivitet "Vaka-brygga") och loggar själv in Vaka igen efter
automatisk utloggning.

- `STOPPA.bat`, `STARTA.bat`, `OMSTART.bat`: stoppa och starta bryggan
- `TEST.bat`: testmeny
- `AUTOINLOGGNING.bat`: förbereder automatisk Windows-inloggning (krävs för att bryggan ska starta efter omstart)
- `DIAG.bat`: listar bryggprocesser och Vaka-fönster till `logg\diag.txt`
- Loggar: `%LOCALAPPDATA%\VakaBrygga\logg`

Krav: Java Access Bridge påslaget (`jabswitch -enable`) och 64-bitars `WindowsAccessBridge-64.dll`.
Medan bryggan arbetar tar den musen och lägger Vaka överst i några sekunder per steg, så datorn bör stå orörd.

Bryggan startar när användaren loggar in. För att den ska starta av sig själv efter en omstart måste Windows logga in
automatiskt: kör `AUTOINLOGGNING.bat`, bocka ur kravet på lösenord i rutan som öppnas och skriv in Windows-lösenordet.
Stäng också av skärmlås och viloläge.
