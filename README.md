# HAALE II Sync App

En lokal, fristående synkroniseringsapplikation för **HAALE II Smart Ring** på Windows (kräver inga externa bibliotek – bygger direkt på Windows inbyggda Bluetooth LE / WinRT API och .NET Framework).

## Vad applikationen hämtar ur ringen

- **Enhetsinformation:** Namn, MAC-adress, hårdvarurevision, firmware-version och System ID
- **Batteri:** Batterinivå (%) och laddstatus
- **Inställningar:** Status och intervall för automatisk puls-, SpO2-, stress- och HRV-mätning
- **Historik (senaste 7 dagarna per synk, sparas permanent lokalt):**
  - **Puls (BPM)** – 5-minutersintervall (`0x15`)
  - **Stress** – 30-minutersintervall (`0x37`)
  - **HRV (ms)** – 30-minutersintervall (`0x39`)
  - **Hudtemperatur (°C)** – 30-minutersintervall (`0xBC 0x25`)
  - **Steg, kalorier och distans** – 15-minutersintervall (`0x43`)
  - **Sömn (djup, lätt, REM, vaken)** – (`0xBC 0x27`)
  - **Syremättnad (SpO2)** – (`0xBC 0x2A`)

All data slås ihop och sparas lokalt i:
- `data/haale_data.json` – komplett samlad databas över tid
- `data/*.csv` – separata CSV-filer för Excel/analys (`heart_rate.csv`, `stress.csv`, `hrv.csv`, `temperature.csv`, `steps.csv`, `sleep.csv`, `spo2.csv`)
- `data/last_raw_dump.json` – råa BLE-svar från senaste synken för felsökning
- `dashboard.html` – lokal visuell översikt som öppnas direkt i webbläsaren

## Användning

Starta applikationen genom att dubbelklicka på `HaaleSync.exe` eller köra:

```powershell
.\HaaleSync.exe
```

I gränssnittet kan du:
- Ange och spara din inloggning till `app.roburformaai.app` (krypterat lokalt med Windows DPAPI)
- Starta synkronisering via knappen **Synka nu**
- Söka efter alla närliggande HAALE-ringar och välja vilken ring som ska synkas (valet sparas i `ring_address.txt` och används vid nästa synk)

Den lokala översikten skapas som `dashboard.html` vid varje synk och kan öppnas direkt i webbläsaren.

**Sök ring (BLE)** skannar efter alla HAALE-ringar i närheten och visar dem i en lista (namn, MAC och signalstyrka). Ringen du väljer sparas i `ring_address.txt` och är den som synkas med **Synka nu**.

### Molnsynk till RoburformaAI

**Synka nu** gör två steg:

1. Läser ringen via BLE och uppdaterar `data/haale_data.json`, CSV-filerna och `dashboard.html`.
2. Loggar in på `app.roburformaai.app` (`POST /api/auth/login`; har kontot tvåfaktor frågar appen efter koden), laddar upp **alla dagar som finns i `haale_data.json`** (max 400 dagar, automatiskt batchat) som dygnsvärden till `POST /api/datasources/haale_ring/ingest` och loggar sedan ut.

Uppladdningen delas automatiskt i flera anrop vid behov (högst 31 dagar och 256 kB per anrop), loggar in igen om sessionen går ut och försöker om vid 429/5xx. Loggen visar varje batch och serverns svar (`dagar sparade`, `överhoppade`, `konflikter`). Dagar räknas i lokal tid, sömn/HRV/nattlig SpO2 hör till dagen du vaknar och värden som ringen saknar utelämnas helt (aldrig `0` eller `null` som platshållare). Kalorier skickas som **aktiva** kcal och sömnens `total_min` är djup + lätt + REM utan vaken tid.

> **Ringen har begränsat historikdjup.** Puls, steg, stress och HRV finns för de senaste dagarna (oftast ca 5), medan sömn, SpO2 och hudtemperatur bara returneras för **senaste dygnet** i big data-svaret. Äldre sömn/SpO2/temperatur kan därför inte hämtas i efterhand – appen måste köras löpande för att bygga historik. Allt som väl finns i `haale_data.json` laddas nu upp.

Dygnsvärdena räknas fram ur ringens mätpunkter (`src/HaaleDailyAggregator.cs`):

| Ringdata | Skickas som | Sparas i (som Garmin) |
|---|---|---|
| Steg, kalorier, distans (summa) | `steps`, `calories`, `distance_m` | `daily_summary` (steg, aktiva kalorier), `daily_metrics.distance_m` |
| Puls | `resting_hr` (snitt av lägsta 10 %), `avg_hr`, `max_hr` | `daily_summary.resting_hr`, `daily_metrics.hr_avg/hr_max` |
| HRV (snitt) | `hrv_avg` | `hrv_data` (status "HAALE II") |
| Stress (snitt/max) | `stress_avg`, `stress_max` | `stress_data` |
| Hudtemperatur (snitt) | `skin_temp_avg` | `daily_metrics.skin_temperature_avg` |
| SpO2 (snitt/lägsta) | `spo2_avg`, `spo2_lowest` | `daily_metrics.spo2_avg/spo2_lowest` |
| Sömn (djup, lätt, REM, vaken) | `sleep.*_min` | `sleep_data` med beräknad sömnpoäng |

Ringen fyller bara luckor så länge användaren inte har valt ringen som källa. Skiljer sig ringens och Garmins värden visas en konflikt i RoburformaAI under **Datakällor**, där användaren väljer vilken enhet som gäller. Antalet konflikter visas också i appens logg efter synken.

### Felsäkerhet i synken

- Stora BLE-ramar (sömn, SpO2, hudtemperatur) kontrolleras mot **CRC-16/MODBUS och full payload-längd** innan de tolkas. En trasig eller halv ram loggas och hoppas över i stället för att bli felaktiga mätvärden.
- Ett sparat ringval som inte kan tolkas tas bort och loggas, varefter appen söker efter en ny ring.
- Om den sparade inloggningen inte kan dekrypteras (t.ex. efter profilflytt) visas en varning i stället för tomma fält.
- Aggregeringen loggar hur många värden som filtrerats bort utanför tillåtna intervall, varnar för misstänkt hög HRV och talar om när en natt bara innehåller vaken tid.

## Tester

Logiken (dygnsaggregering, inloggning, tvåfaktor, uppladdning och utloggning) täcks av enhetstester i `tests/` utan nätverk (en fejkad `HttpMessageHandler`).

```powershell
powershell -ExecutionPolicy Bypass -File .\tests\run-tests.ps1
```

På Linux/macOS med Mono:

```bash
tests/run-tests.sh
```

## Bygga om från källkod

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
