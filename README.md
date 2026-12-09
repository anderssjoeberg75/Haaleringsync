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

## Bygga om från källkod

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
