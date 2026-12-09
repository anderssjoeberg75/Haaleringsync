# HAALE II — BLE-protokolldokumentation

Verifierad direkt mot **HAALE II Smart Ring** (`32:32:43:33:BA:05`), hårdvara `RT01HI_V1.0`, firmware `RT01HI_1.00.08_251217`.

## 1. BLE-annonsering (Advertising)

- **Local Name:** `HAALE II`
- **Bluetooth Address Type:** Public (`32:32:43:33:BA:05`)
- **Manufacturer Company ID:** `0x1234`
- **Annonserad Service UUID:** `0000fee7-0000-1000-8000-00805f9b34fb`
- **OBS:** Ringen slutar annonsera när den är aktivt ansluten till en telefon/annan central enhet. Den kan väckas genom att placeras på laddkabeln.

## 2. GATT-tjänster och karakteristika

| Tjänst (UUID) | Beskrivning | Karakteristika | Egenskaper |
| :--- | :--- | :--- | :--- |
| `00001800-...` | Generic Access (GAP) | `00002a00` (Device Name = `"HAALE II"`) | Read |
| `00001801-...` | Generic Attribute | `00002a05` (Service Changed) | Indicate |
| `0000180a-...` | Device Information | `00002a25` (Serial, tom)<br>`00002a27` (HW = `"RT01HI_V1.0"`)<br>`00002a26` (FW = `"RT01HI_1.00.08_251217"`)<br>`00002a23` (System ID = `05-BA-33-00-00-43-32-32`) | Read |
| `6e40fff0-b5a3-f393-e0a9-e50e24dcca9e` | **Small Data / Command UART** | `6e400002-...` (TX / Write)<br>`6e400003-...` (RX / Notify) | Write, WriteWithoutResponse<br>Notify |
| `de5bf728-d711-4e47-af26-65e3012a5dc7` | **Big Data / Bulk History** | `de5bf72a-...` (TX / Write)<br>`de5bf729-...` (RX / Notify) | Write, WriteWithoutResponse<br>Notify |
| `0000fee7-...` | WeChat / Stegräknare | `0000fea1`, `0000fea2`, `0000fec9` | Read / Notify / Write |
| `00001812-...` | HID (geststyrning) | *(kräver parkoppling i Windows)* | AccessDenied utan pairing |

---

## 3. Small Data-protokollet (`6e40fff0`)

Alla paket (både skickade till `6e400002` och mottagna via Notify på `6e400003`) är **exakt 16 byte**:

- **Byte `0`:** Kommando-ID
- **Byte `1..14`:** Payload (nollutfylld)
- **Byte `15`:** Checksumma = `sum(byte[0..14]) & 0xFF`

### Verifierade kommandon

| Kommando | Request (hex) | Verifierat svar & tolkning |
| :--- | :--- | :--- |
| **Batteri (`0x03`)** | `03 00 ... 03` | `03 [pct] [charging] ...` — t.ex. `03-55-01-...` → `85%`, `charging = 1` |
| **Klocka (`0x01`)** | `01 [YY] [MM] [DD] [hh] [mm] [ss] 01 ... [crc]` | Sätter ringens tid i BCD-format |
| **Preferenser (`0x04`)** | `04 01 ... 05` | `04 00 ... 04` |
| **Blink LED (`0x10`)** | `10 00 ... 10` | Blinkar ringens LED två gånger ("hitta ringen") |
| **Pulshistorik (`0x15`)** | `15 [tsLE 4B] ... [crc]` | `tsLE` = UTC midnatt (Unix-sekunder, little-endian). Svar: pkt `0x00` = `[15, 00, totalPkts, intervalMin]` (`0x18`=24 pkt, `0x05`=5 min). Pkt `0x01` har `[tsLE]` i byte `2..5` + 9 värden i `6..14`. Pkt `0x02..0x17` har 13 värden i `2..14` (totalt 288 fem-minutersintervall/dygn). `15-FF-...` = ingen data. |
| **Pulsinställning (`0x16`)** | `16 01 ... 17` | `16-01-01-0F-05-...` → `enabled=1`, `interval=5 min` |
| **SpO2-inställning (`0x2C`)** | `2C 01 ... 2D` | `2C-01-01-1E-...` → `enabled=1`, `interval=30 min` (`0x1E`) |
| **Stressinställning (`0x36`)** | `36 01 ... 37` | `36-01-01-...` → `enabled=1` |
| **Stresshistorik (`0x37`)** | `37 [dayOffset] ... [crc]` | `dayOffset`: `0`=idag, `1`=igår osv. Pkt `0x00` = `[37, 00, 05, 1E]` (5 pkt, 30 min). Pkt `0x01` har `dayOffset` i byte `2` och 12 värden i `3..14`. Pkt `0x02..0x04` har 13 värden i `2..14` (totalt 48 värden/dygn). `37-FF-...` = ingen data. |
| **HRV-inställning (`0x38`)** | `38 01 ... 39` | `38-01-01-...` → `enabled=1` |
| **HRV-historik (`0x39`)** | `39 [dayOffset] ... [crc]` | Samma paketformat som `0x37` (48 värden/dygn i 30-minutersintervall, enhet ms). |
| **Stegdetaljer (`0x43`)** | `43 [dayOffset] 0F 00 5F 01 ... [crc]` | 15-minutersintervall (`0..95`): `[43, YY(BCD), MM(BCD), DD(BCD), timeIdx, pktIdx, totalPkts, kcal(LE 2B), steps(LE 2B), distM(LE 2B), ...]`. `43-FF-...` = ingen data. |
| **Dagens summering (`0x48`)** | `48 00 ... 48` | Returnerar dagens samlade aktivitetsstatus. |
| **Live-mätning (`0x69` / `0x6A`)** | `69 [type] [action] ...` | `type`: `0x01`=Puls, `0x03`=SpO2. `action`: `0x01`=starta, `0x02`=fortsätt. Stoppa med `0x6A`. |
| **Kapabiliteter (`0x93`)** | `93 00 ... 93` | Returnerar bl.a. firmware-sträng (`1.00.08_251217`). |

---

## 4. Big Data-protokollet (`de5bf728`)

Skrivs till `de5bf72a`, tas emot via Notify (eventuellt uppdelat över flera BLE-paket) på `de5bf729`.

### Ramformat (`0xBC`)
- **Byte `0`:** `0xBC` (magic byte)
- **Byte `1`:** `dataId`
- **Byte `2..3`:** `payloadLength` (uint16 little-endian)
- **Byte `4..5`:** `CRC-16/MODBUS` (uint16 little-endian, beräknad över `payload`; för tom payload = `0xFFFF`)
- **Byte `6..`:** `payload`

### Verifierade Big Data-typer

| Data ID | Request | Verifierat svar & tolkning |
| :--- | :--- | :--- |
| **Hudtemperatur (`0x25`)** | `BC 25 00 00 FF FF` | Returnerar 50-bytes dagblock: `[daysAgo, intervalMin(0x1E=30), 48 × rawByte]`. Exempel från ringen: `0xA0` (160) på slot 34 (kl. 17:00) → `20.0 + raw * 0.1 = 36.0 °C`. |
| **Sömn (`0x27`)** | `BC 27 00 00 FF FF` | `[daysCount]` följt av per natt: `[daysAgo, len, startMin(LE 2B), endMin(LE 2B), (stage, durationMin)...]`. Stadier: `2`=Light, `3`=Deep, `4`=REM, `5`=Awake. Tomt svar: `BC-27-01-00-BF-40-00`. |
| **SpO2-historik (`0x2A`)** | `BC 2A 00 00 FF FF` | 49-bytes dagblock: `[daysAgo, 48 × spo2Pct]`. Tomt svar: `BC-2A-00-00-FF-FF`. |
