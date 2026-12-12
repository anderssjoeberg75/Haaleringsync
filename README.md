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

```powershell
# Synka all data från ringen (hittar automatiskt HAALE II eller använder sparad MAC)
.\HaaleSync.exe sync

# Synka och öppna dashboard.html automatiskt
.\HaaleSync.exe sync --open

# Ange specifik MAC-adress och antal dagar (1–14)
.\HaaleSync.exe sync --address 32:32:43:33:BA:05 --days 7

# Skanna efter närliggande BLE-enheter
.\HaaleSync.exe scan

# Lista bara HAALE-ringar (maskinläsbart: RING<tab>MAC<tab>RSSI<tab>Namn)
.\HaaleSync.exe scan --rings

# Synka ringens klocka till datorns tid
.\HaaleSync.exe set-time

# Få ringens LED att blinka ("hitta ringen")
.\HaaleSync.exe blink

# Starta realtidsmätning av puls eller SpO2
.\HaaleSync.exe live-hr
.\HaaleSync.exe live-spo2
```

Du kan även dubbelklicka på `sync.bat` för att synka och öppna `dashboard.html` direkt, eller starta det grafiska gränssnittet:

```powershell
.\HaaleSyncGui.exe
```

I GUI:t kan du ange och spara din inloggning till `app.roburformaai.app` (krypterat lokalt med Windows DPAPI) samt starta synkronisering via knappen **Synka nu**.

**Sök ring (BLE)** skannar efter alla HAALE-ringar i närheten och visar dem i en lista (namn, MAC och signalstyrka). Ringen du väljer sparas i `ring_address.txt` och är den som synkas med **Synka nu**.

### Molnsynk till RoburformaAI

**Synka nu** gör två steg:

1. Läser ringen via BLE (`HaaleSync.exe sync`) och uppdaterar `data/haale_data.json`.
2. Loggar in på `app.roburformaai.app` (`POST /api/auth/login`; har kontot tvåfaktor frågar appen efter koden), laddar upp de senaste 7 dagarnas **dygnsvärden** till `POST /api/datasources/haale_ring/ingest` och loggar sedan ut.

Dygnsvärdena räknas fram ur ringens mätpunkter (`src/HaaleDailyAggregator.cs`) och servern skriver dem i samma tabeller och på samma sätt som Garmin-datakällan i Healthchat:

| Ringdata | Skickas som | Sparas i (som Garmin) |
|---|---|---|
| Steg, kalorier, distans (summa) | `steps`, `calories`, `distance_m` | `daily_summary` (steg, aktiva kalorier), `daily_metrics.distance_m` |
| Puls | `resting_hr` (snitt av lägsta 10 %), `avg_hr`, `max_hr` | `daily_summary.resting_hr`, `daily_metrics.hr_avg/hr_max` |
| HRV (snitt) | `hrv_avg` | `hrv_data` (status "HAALE II") |
| Stress (snitt/max) | `stress_avg`, `stress_max` | `stress_data` |
| Hudtemperatur (snitt) | `skin_temp_avg` | `daily_metrics.skin_temperature_avg` |
| SpO2 (snitt/lägsta) | `spo2_avg`, `spo2_lowest` | `daily_metrics.spo2_avg/spo2_lowest` |
| Sömn (djup, lätt, REM, vaken) | `sleep.*_min` | `sleep_data` med beräknad sömnpoäng |

Ringen fyller bara luckor: värden som Garmin eller en annan källa redan har skrivit för samma dag skrivs aldrig över.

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
