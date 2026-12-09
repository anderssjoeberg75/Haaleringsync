using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace HaaleSync
{
    public class DeviceInfoData
    {
        public string Name { get; set; }
        public string MacAddress { get; set; }
        public string HardwareRevision { get; set; }
        public string FirmwareRevision { get; set; }
        public string CapabilitiesVersion { get; set; }
        public string SystemId { get; set; }
        public string SerialNumber { get; set; }
    }

    public class BatteryData
    {
        public int Percent { get; set; }
        public bool Charging { get; set; }
        public string MeasuredAt { get; set; }
    }

    public class RingSettingsData
    {
        public bool HeartRateEnabled { get; set; }
        public int HeartRateIntervalMin { get; set; }
        public bool SpO2Enabled { get; set; }
        public int SpO2IntervalMin { get; set; }
        public bool StressEnabled { get; set; }
        public bool HrvEnabled { get; set; }
        public string RawHrSettings { get; set; }
        public string RawSpO2Settings { get; set; }
        public string RawStressSettings { get; set; }
        public string RawHrvSettings { get; set; }
        public string RawPreferences { get; set; }
    }

    public class MetricSample
    {
        public string Timestamp { get; set; }
        public string Date { get; set; }
        public string Time { get; set; }
        public double Value { get; set; }
        public int RawValue { get; set; }
    }

    public class StepInterval
    {
        public string Timestamp { get; set; }
        public string Date { get; set; }
        public string Time { get; set; }
        public int TimeIndex { get; set; }
        public int Steps { get; set; }
        public int Calories { get; set; }
        public int DistanceMeters { get; set; }
    }

    public class SleepSegment
    {
        public string Stage { get; set; }
        public int StageCode { get; set; }
        public int DurationMinutes { get; set; }
    }

    public class SleepNight
    {
        public string Date { get; set; }
        public int DaysAgo { get; set; }
        public int TotalMinutes { get; set; }
        public int DeepMinutes { get; set; }
        public int LightMinutes { get; set; }
        public int RemMinutes { get; set; }
        public int AwakeMinutes { get; set; }
        public List<SleepSegment> Segments { get; set; }
        public string RawHex { get; set; }
    }

    public class SyncDatabase
    {
        public string LastSyncedAt { get; set; }
        public DeviceInfoData Device { get; set; }
        public BatteryData Battery { get; set; }
        public RingSettingsData Settings { get; set; }
        public Dictionary<string, MetricSample> HeartRate { get; set; }
        public Dictionary<string, MetricSample> Stress { get; set; }
        public Dictionary<string, MetricSample> Hrv { get; set; }
        public Dictionary<string, MetricSample> SkinTemperature { get; set; }
        public Dictionary<string, MetricSample> SpO2 { get; set; }
        public Dictionary<string, StepInterval> Steps { get; set; }
        public Dictionary<string, SleepNight> Sleep { get; set; }

        public SyncDatabase()
        {
            Device = new DeviceInfoData();
            Battery = new BatteryData();
            Settings = new RingSettingsData();
            HeartRate = new Dictionary<string, MetricSample>();
            Stress = new Dictionary<string, MetricSample>();
            Hrv = new Dictionary<string, MetricSample>();
            SkinTemperature = new Dictionary<string, MetricSample>();
            SpO2 = new Dictionary<string, MetricSample>();
            Steps = new Dictionary<string, StepInterval>();
            Sleep = new Dictionary<string, SleepNight>();
        }
    }

    class Program
    {
        const string SMALL_SVC_UUID = "6e40fff0-b5a3-f393-e0a9-e50e24dcca9e";
        const string SMALL_TX_UUID  = "6e400002-b5a3-f393-e0a9-e50e24dcca9e";
        const string SMALL_RX_UUID  = "6e400003-b5a3-f393-e0a9-e50e24dcca9e";

        const string BIG_SVC_UUID   = "de5bf728-d711-4e47-af26-65e3012a5dc7";
        const string BIG_TX_UUID    = "de5bf72a-d711-4e47-af26-65e3012a5dc7";
        const string BIG_RX_UUID    = "de5bf729-d711-4e47-af26-65e3012a5dc7";

        const string GAP_SVC_UUID   = "00001800-0000-1000-8000-00805f9b34fb";
        const string DIS_SVC_UUID   = "0000180a-0000-1000-8000-00805f9b34fb";

        static T Await<T>(IAsyncOperation<T> op, int timeoutMs = 15000)
        {
            var ev = new ManualResetEventSlim(false);
            op.Completed = (info, status) => ev.Set();
            if (op.Status == AsyncStatus.Started)
                ev.Wait(timeoutMs);
            if (op.Status == AsyncStatus.Error)
                throw op.ErrorCode;
            if (op.Status != AsyncStatus.Completed)
                throw new TimeoutException("BLE-operationen tog för lång tid (" + op.Status + ").");
            return op.GetResults();
        }

        static byte[] BufferToBytes(IBuffer buf)
        {
            if (buf == null || buf.Length == 0) return new byte[0];
            using (var reader = DataReader.FromBuffer(buf))
            {
                byte[] b = new byte[buf.Length];
                reader.ReadBytes(b);
                return b;
            }
        }

        static IBuffer BytesToBuffer(byte[] data)
        {
            using (var writer = new DataWriter())
            {
                writer.WriteBytes(data);
                return writer.DetachBuffer();
            }
        }

        static byte[] MakeSmallCmd(byte cmd, params byte[] payload)
        {
            byte[] pkt = new byte[16];
            pkt[0] = cmd;
            for (int i = 0; i < payload.Length && i < 14; i++)
                pkt[1 + i] = payload[i];
            int sum = 0;
            for (int i = 0; i < 15; i++) sum += pkt[i];
            pkt[15] = (byte)(sum & 0xFF);
            return pkt;
        }

        static ushort Crc16Modbus(byte[] data, int offset, int len)
        {
            ushort crc = 0xFFFF;
            for (int i = offset; i < offset + len; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 1) != 0) crc = (ushort)((crc >> 1) ^ 0xA001);
                    else crc >>= 1;
                }
            }
            return crc;
        }

        static byte[] MakeBigCmd(byte dataId, params byte[] payload)
        {
            byte[] pkt = new byte[6 + payload.Length];
            pkt[0] = 0xBC;
            pkt[1] = dataId;
            pkt[2] = (byte)(payload.Length & 0xFF);
            pkt[3] = (byte)((payload.Length >> 8) & 0xFF);
            ushort crc = Crc16Modbus(payload, 0, payload.Length);
            pkt[4] = (byte)(crc & 0xFF);
            pkt[5] = (byte)((crc >> 8) & 0xFF);
            Array.Copy(payload, 0, pkt, 6, payload.Length);
            return pkt;
        }

        static byte ToBcd(int val)
        {
            return (byte)(((val / 10) << 4) | (val % 10));
        }

        static int FromBcd(byte b)
        {
            return ((b >> 4) * 10) + (b & 0x0F);
        }

        static string FormatMac(ulong addr)
        {
            string hex = addr.ToString("X12");
            return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
        }

        static ulong ParseMac(string mac)
        {
            string clean = mac.Replace(":", "").Replace("-", "").Trim();
            return Convert.ToUInt64(clean, 16);
        }

        class ScanHit
        {
            public ulong Address;
            public string Name;
            public short Rssi;
            public List<string> ServiceUuids = new List<string>();
        }

        static List<ScanHit> ScanBle(int seconds)
        {
            var dict = new ConcurrentDictionary<ulong, ScanHit>();
            var watcher = new BluetoothLEAdvertisementWatcher();
            watcher.ScanningMode = BluetoothLEScanningMode.Active;
            watcher.AllowExtendedAdvertisements = true;

            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> handler = (w, args) =>
            {
                var addr = args.BluetoothAddress;
                var name = args.Advertisement.LocalName ?? "";
                var rssi = args.RawSignalStrengthInDBm;
                var uuids = args.Advertisement.ServiceUuids.Select(u => u.ToString().ToLowerInvariant()).ToList();

                dict.AddOrUpdate(addr,
                    k => new ScanHit { Address = k, Name = name, Rssi = rssi, ServiceUuids = uuids },
                    (k, existing) =>
                    {
                        if (!string.IsNullOrEmpty(name) && string.IsNullOrEmpty(existing.Name)) existing.Name = name;
                        if (rssi > existing.Rssi) existing.Rssi = rssi;
                        foreach (var u in uuids)
                            if (!existing.ServiceUuids.Contains(u)) existing.ServiceUuids.Add(u);
                        return existing;
                    });
            };

            watcher.Received += handler;
            watcher.Start();
            Thread.Sleep(seconds * 1000);
            watcher.Stop();
            watcher.Received -= handler;

            return dict.Values
                .OrderByDescending(x => !string.IsNullOrEmpty(x.Name))
                .ThenByDescending(x => x.Rssi)
                .ToList();
        }

        static ulong? FindHaaleRing(int seconds)
        {
            Console.WriteLine("Söker efter HAALE II via Bluetooth (" + seconds + "s)...");
            var hits = ScanBle(seconds);
            var match = hits.FirstOrDefault(h =>
                h.Name.IndexOf("HAALE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                h.Name.IndexOf("R02", StringComparison.OrdinalIgnoreCase) >= 0 ||
                h.Name.IndexOf("R06", StringComparison.OrdinalIgnoreCase) >= 0 ||
                h.Name.IndexOf("R09", StringComparison.OrdinalIgnoreCase) >= 0);

            if (match != null)
            {
                Console.WriteLine("Hittade: " + match.Name + " (" + FormatMac(match.Address) + ", RSSI " + match.Rssi + " dBm)");
                return match.Address;
            }
            return null;
        }

        class BleSession : IDisposable
        {
            public BluetoothLEDevice Device;
            GattDeviceService smallSvc, bigSvc, gapSvc, disSvc;
            public GattCharacteristic SmallTx, SmallRx, BigTx, BigRx;
            TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> smallHandler, bigHandler;

            readonly object rxLock = new object();
            readonly List<byte[]> smallQueue = new List<byte[]>();
            readonly List<byte[]> bigQueue = new List<byte[]>();

            public BleSession(ulong addr)
            {
                Device = Await(BluetoothLEDevice.FromBluetoothAddressAsync(addr));
                if (Device == null)
                    throw new Exception("Kunde inte ansluta till BLE-enheten " + FormatMac(addr));

                var svcsRes = Await(Device.GetGattServicesAsync(BluetoothCacheMode.Uncached));
                if (svcsRes.Status != GattCommunicationStatus.Success)
                    throw new Exception("Kunde inte läsa GATT-tjänster: " + svcsRes.Status);

                foreach (var s in svcsRes.Services)
                {
                    string u = s.Uuid.ToString().ToLowerInvariant();
                    if (u == SMALL_SVC_UUID) smallSvc = s;
                    else if (u == BIG_SVC_UUID) bigSvc = s;
                    else if (u == GAP_SVC_UUID) gapSvc = s;
                    else if (u == DIS_SVC_UUID) disSvc = s;
                    else s.Dispose();
                }

                if (smallSvc == null)
                    throw new Exception("Hittade inte ringens kommandotjänst (" + SMALL_SVC_UUID + ").");

                var sChs = Await(smallSvc.GetCharacteristicsAsync(BluetoothCacheMode.Uncached));
                foreach (var c in sChs.Characteristics)
                {
                    string u = c.Uuid.ToString().ToLowerInvariant();
                    if (u == SMALL_TX_UUID) SmallTx = c;
                    else if (u == SMALL_RX_UUID) SmallRx = c;
                }

                if (bigSvc != null)
                {
                    var bChs = Await(bigSvc.GetCharacteristicsAsync(BluetoothCacheMode.Uncached));
                    foreach (var c in bChs.Characteristics)
                    {
                        string u = c.Uuid.ToString().ToLowerInvariant();
                        if (u == BIG_TX_UUID) BigTx = c;
                        else if (u == BIG_RX_UUID) BigRx = c;
                    }
                }

                smallHandler = (s, e) =>
                {
                    var b = BufferToBytes(e.CharacteristicValue);
                    lock (rxLock) { smallQueue.Add(b); }
                };
                bigHandler = (s, e) =>
                {
                    var b = BufferToBytes(e.CharacteristicValue);
                    lock (rxLock) { bigQueue.Add(b); }
                };

                if (SmallRx != null)
                {
                    SmallRx.ValueChanged += smallHandler;
                    Await(SmallRx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify));
                }
                if (BigRx != null)
                {
                    BigRx.ValueChanged += bigHandler;
                    Await(BigRx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify));
                }
            }

            public DeviceInfoData ReadDeviceInfo(ulong addr)
            {
                var info = new DeviceInfoData
                {
                    Name = Device.Name,
                    MacAddress = FormatMac(addr)
                };

                Action<GattDeviceService> readService = (svc) =>
                {
                    if (svc == null) return;
                    var chs = Await(svc.GetCharacteristicsAsync(BluetoothCacheMode.Uncached));
                    if (chs.Status != GattCommunicationStatus.Success) return;
                    foreach (var ch in chs.Characteristics)
                    {
                        if (!ch.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read)) continue;
                        var rr = Await(ch.ReadValueAsync(BluetoothCacheMode.Uncached));
                        if (rr.Status != GattCommunicationStatus.Success || rr.Value == null || rr.Value.Length == 0) continue;
                        byte[] bytes = BufferToBytes(rr.Value);
                        string u = ch.Uuid.ToString().ToLowerInvariant();
                        string str = Encoding.UTF8.GetString(bytes).TrimEnd('\0');
                        if (u.StartsWith("00002a00")) info.Name = str;
                        else if (u.StartsWith("00002a25")) info.SerialNumber = str;
                        else if (u.StartsWith("00002a26")) info.FirmwareRevision = str;
                        else if (u.StartsWith("00002a27")) info.HardwareRevision = str;
                        else if (u.StartsWith("00002a23")) info.SystemId = BitConverter.ToString(bytes);
                    }
                };

                readService(gapSvc);
                readService(disSvc);
                return info;
            }

            public List<byte[]> SendSmall(byte[] pkt, int initialWaitMs = 600, int idleWaitMs = 350, int maxPackets = 256)
            {
                lock (rxLock) { smallQueue.Clear(); }
                var st = Await(SmallTx.WriteValueAsync(BytesToBuffer(pkt), GattWriteOption.WriteWithResponse));
                if (st != GattCommunicationStatus.Success)
                    throw new Exception("Write misslyckades: " + st);

                int elapsed = 0;
                int lastCount = 0;
                int idle = 0;
                while (elapsed < 10000)
                {
                    Thread.Sleep(50);
                    elapsed += 50;
                    int cur;
                    lock (rxLock) { cur = smallQueue.Count; }
                    if (cur != lastCount)
                    {
                        lastCount = cur;
                        idle = 0;
                        if (cur >= maxPackets) break;
                    }
                    else
                    {
                        idle += 50;
                        if (cur == 0 && elapsed >= initialWaitMs) break;
                        if (cur > 0 && idle >= idleWaitMs) break;
                    }
                }
                lock (rxLock) { return new List<byte[]>(smallQueue); }
            }

            public byte[] SendBigAndReassemble(byte dataId, byte[] payload = null, int timeoutMs = 4000)
            {
                if (BigTx == null || BigRx == null) return new byte[0];
                byte[] pkt = MakeBigCmd(dataId, payload ?? new byte[0]);
                lock (rxLock) { bigQueue.Clear(); }
                var st = Await(BigTx.WriteValueAsync(BytesToBuffer(pkt), GattWriteOption.WriteWithResponse));
                if (st != GattCommunicationStatus.Success)
                    throw new Exception("BigData write misslyckades: " + st);

                int elapsed = 0;
                int lastBytes = 0;
                int idle = 0;
                int expectedTotal = -1;

                while (elapsed < timeoutMs)
                {
                    Thread.Sleep(60);
                    elapsed += 60;
                    byte[] combined;
                    lock (rxLock)
                    {
                        combined = bigQueue.SelectMany(x => x).ToArray();
                    }
                    if (combined.Length != lastBytes)
                    {
                        lastBytes = combined.Length;
                        idle = 0;
                        if (combined.Length >= 6 && combined[0] == 0xBC && combined[1] == dataId)
                        {
                            int payloadLen = combined[2] | (combined[3] << 8);
                            expectedTotal = 6 + payloadLen;
                            if (combined.Length >= expectedTotal)
                                return combined;
                        }
                    }
                    else
                    {
                        idle += 60;
                        if (combined.Length == 0 && elapsed >= 1200) break;
                        if (combined.Length > 0 && idle >= 500) break;
                    }
                }
                lock (rxLock) { return bigQueue.SelectMany(x => x).ToArray(); }
            }

            public void Dispose()
            {
                try
                {
                    if (SmallRx != null && smallHandler != null)
                    {
                        SmallRx.ValueChanged -= smallHandler;
                        Await(SmallRx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None), 3000);
                    }
                }
                catch { }
                try
                {
                    if (BigRx != null && bigHandler != null)
                    {
                        BigRx.ValueChanged -= bigHandler;
                        Await(BigRx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None), 3000);
                    }
                }
                catch { }
                if (smallSvc != null) smallSvc.Dispose();
                if (bigSvc != null) bigSvc.Dispose();
                if (gapSvc != null) gapSvc.Dispose();
                if (disSvc != null) disSvc.Dispose();
                if (Device != null) Device.Dispose();
            }
        }

        // --- Parsers ---

        static void ParseHeartRateLog(List<byte[]> packets, DateTime dayDate, Dictionary<string, MetricSample> target)
        {
            if (packets.Count == 0) return;
            var header = packets.FirstOrDefault(p => p.Length >= 16 && p[0] == 0x15 && p[1] == 0x00);
            if (header == null) return;
            int intervalMin = header[3];
            if (intervalMin <= 0) intervalMin = 5;

            var values = new List<byte>();
            foreach (var p in packets.Where(x => x.Length >= 16 && x[0] == 0x15 && x[1] >= 1 && x[1] != 0xFF).OrderBy(x => x[1]))
            {
                int startIdx = (p[1] == 1) ? 6 : 2;
                for (int i = startIdx; i < 15; i++)
                    values.Add(p[i]);
            }

            for (int slot = 0; slot < values.Count; slot++)
            {
                byte bpm = values[slot];
                if (bpm == 0 || bpm == 0xFF) continue;
                int minutes = slot * intervalMin;
                if (minutes >= 1440) break;
                var ts = dayDate.Date.AddMinutes(minutes);
                string key = ts.ToString("yyyy-MM-dd HH:mm");
                target[key] = new MetricSample
                {
                    Timestamp = ts.ToString("yyyy-MM-ddTHH:mm:ss"),
                    Date = ts.ToString("yyyy-MM-dd"),
                    Time = ts.ToString("HH:mm"),
                    Value = bpm,
                    RawValue = bpm
                };
            }
        }

        static void ParseHalfHourSmallLog(List<byte[]> packets, byte cmdId, DateTime dayDate, Dictionary<string, MetricSample> target)
        {
            if (packets.Count == 0) return;
            var header = packets.FirstOrDefault(p => p.Length >= 16 && p[0] == cmdId && p[1] == 0x00);
            if (header == null) return;
            int intervalMin = header[3];
            if (intervalMin <= 0) intervalMin = 30;

            var values = new List<byte>();
            foreach (var p in packets.Where(x => x.Length >= 16 && x[0] == cmdId && x[1] >= 1 && x[1] != 0xFF).OrderBy(x => x[1]))
            {
                // Packet 1 carries day offset at byte[2], so readings start at byte[3] (12 values).
                // Subsequent packets start at byte[2] (13 values each). Total: 12 + 13 + 13 + 10 = 48.
                int startIdx = (p[1] == 1) ? 3 : 2;
                for (int i = startIdx; i < 15; i++)
                    values.Add(p[i]);
            }

            for (int slot = 0; slot < values.Count; slot++)
            {
                byte v = values[slot];
                if (v == 0 || v == 0xFF) continue;
                int minutes = slot * intervalMin;
                if (minutes >= 1440) break;
                var ts = dayDate.Date.AddMinutes(minutes);
                string key = ts.ToString("yyyy-MM-dd HH:mm");
                target[key] = new MetricSample
                {
                    Timestamp = ts.ToString("yyyy-MM-ddTHH:mm:ss"),
                    Date = ts.ToString("yyyy-MM-dd"),
                    Time = ts.ToString("HH:mm"),
                    Value = v,
                    RawValue = v
                };
            }
        }

        static void ParseStepsDetail(List<byte[]> packets, Dictionary<string, StepInterval> target)
        {
            foreach (var p in packets)
            {
                if (p.Length < 16 || p[0] != 0x43) continue;
                if (p[1] == 0xFF || p[1] == 0xF0) continue; // no data / header marker
                // Colmi 0x43 detail packet:
                // [1]=year(BCD), [2]=month(BCD), [3]=day(BCD), [4]=timeIndex(0..95, 15-min slots)
                // [5]=packetIndex, [6]=totalPackets
                // [7..8]=calories (LE), [9..10]=steps (LE), [11..12]=distance (LE)
                int year = 2000 + FromBcd(p[1]);
                int month = FromBcd(p[2]);
                int day = FromBcd(p[3]);
                int timeIdx = p[4];
                if (month < 1 || month > 12 || day < 1 || day > 31 || timeIdx > 95) continue;

                int calories = p[7] | (p[8] << 8);
                int steps = p[9] | (p[10] << 8);
                int distance = p[11] | (p[12] << 8);
                if (steps == 0 && calories == 0 && distance == 0) continue;

                DateTime dt;
                try { dt = new DateTime(year, month, day).AddMinutes(timeIdx * 15); }
                catch { continue; }

                string key = dt.ToString("yyyy-MM-dd HH:mm");
                target[key] = new StepInterval
                {
                    Timestamp = dt.ToString("yyyy-MM-ddTHH:mm:ss"),
                    Date = dt.ToString("yyyy-MM-dd"),
                    Time = dt.ToString("HH:mm"),
                    TimeIndex = timeIdx,
                    Steps = steps,
                    Calories = calories,
                    DistanceMeters = distance
                };
            }
        }

        static void ParseBigTemperature(byte[] frame, DateTime todayLocal, Dictionary<string, MetricSample> target)
        {
            // Frame: BC 25 <lenLE 2B> <crcLE 2B> <payload>
            // Payload: blocks of 50 bytes -> [0]=daysAgo, [1]=intervalMin(0x1E=30), [2..49]=48 readings
            if (frame == null || frame.Length < 8 || frame[0] != 0xBC || frame[1] != 0x25) return;
            int payloadLen = frame[2] | (frame[3] << 8);
            if (frame.Length < 6 + payloadLen) payloadLen = frame.Length - 6;

            int pos = 6;
            while (pos + 2 <= 6 + payloadLen)
            {
                int daysAgo = frame[pos];
                int intervalMin = frame[pos + 1];
                if (intervalMin <= 0) intervalMin = 30;
                int slots = 1440 / intervalMin;
                if (pos + 2 + slots > 6 + payloadLen)
                    slots = (6 + payloadLen) - (pos + 2);

                var dayDate = todayLocal.Date.AddDays(-daysAgo);
                for (int i = 0; i < slots; i++)
                {
                    byte raw = frame[pos + 2 + i];
                    if (raw == 0 || raw == 0xFF) continue;
                    double celsius = Math.Round(20.0 + raw * 0.1, 1);
                    var ts = dayDate.AddMinutes(i * intervalMin);
                    string key = ts.ToString("yyyy-MM-dd HH:mm");
                    target[key] = new MetricSample
                    {
                        Timestamp = ts.ToString("yyyy-MM-ddTHH:mm:ss"),
                        Date = ts.ToString("yyyy-MM-dd"),
                        Time = ts.ToString("HH:mm"),
                        Value = celsius,
                        RawValue = raw
                    };
                }
                pos += 2 + slots;
            }
        }

        static void ParseBigSpO2(byte[] frame, DateTime todayLocal, Dictionary<string, MetricSample> target)
        {
            // Frame: BC 2A <lenLE 2B> <crcLE 2B> <payload>
            // Payload: [0]=daysCount, then per day: [0]=daysAgo, [1..48]=48 values (min/max per hour or 30-min slots)
            if (frame == null || frame.Length < 8 || frame[0] != 0xBC || frame[1] != 0x2A) return;
            int payloadLen = frame[2] | (frame[3] << 8);
            if (payloadLen <= 1) return;
            if (frame.Length < 6 + payloadLen) payloadLen = frame.Length - 6;

            int pos = 6;
            // Some firmwares prefix with daysCount byte if (payloadLen - 1) % 49 == 0
            if ((payloadLen - 1) % 49 == 0) pos += 1;

            while (pos + 49 <= 6 + payloadLen)
            {
                int daysAgo = frame[pos];
                var dayDate = todayLocal.Date.AddDays(-daysAgo);
                for (int i = 0; i < 48; i++)
                {
                    byte val = frame[pos + 1 + i];
                    if (val == 0 || val == 0xFF || val < 50 || val > 100) continue;
                    var ts = dayDate.AddMinutes(i * 30);
                    string key = ts.ToString("yyyy-MM-dd HH:mm");
                    target[key] = new MetricSample
                    {
                        Timestamp = ts.ToString("yyyy-MM-ddTHH:mm:ss"),
                        Date = ts.ToString("yyyy-MM-dd"),
                        Time = ts.ToString("HH:mm"),
                        Value = val,
                        RawValue = val
                    };
                }
                pos += 49;
            }
        }

        static string SleepStageName(int code)
        {
            switch (code)
            {
                case 2: return "Light";
                case 3: return "Deep";
                case 4: return "REM";
                case 5: return "Awake";
                default: return "Unknown(" + code + ")";
            }
        }

        static void ParseBigSleep(byte[] frame, DateTime todayLocal, Dictionary<string, SleepNight> target)
        {
            // Frame: BC 27 <lenLE 2B> <crcLE 2B> <payload>
            // Payload: [0]=sleepDaysCount, then per day: [0]=daysAgo, [1]=curDayBytes, [2..3]=startMinLE, [4..5]=endMinLE, then (stage, durationMin) pairs
            if (frame == null || frame.Length < 8 || frame[0] != 0xBC || frame[1] != 0x27) return;
            int payloadLen = frame[2] | (frame[3] << 8);
            if (payloadLen <= 1) return;
            if (frame.Length < 6 + payloadLen) payloadLen = frame.Length - 6;

            int daysCount = frame[6];
            int pos = 7;
            for (int d = 0; d < daysCount && pos + 2 <= 6 + payloadLen; d++)
            {
                int daysAgo = frame[pos];
                int curLen = frame[pos + 1];
                int blockStart = pos;
                pos += 2;
                if (pos + curLen > 6 + payloadLen) break;

                var night = new SleepNight
                {
                    DaysAgo = daysAgo,
                    Date = todayLocal.Date.AddDays(-daysAgo).ToString("yyyy-MM-dd"),
                    Segments = new List<SleepSegment>(),
                    RawHex = BitConverter.ToString(frame, blockStart, Math.Min(curLen + 2, 6 + payloadLen - blockStart))
                };

                // Skip 4 header bytes (start/end minute offsets) if present, then read (stage, minutes) pairs
                int segPos = pos + 4;
                int segEnd = pos + curLen;
                while (segPos + 1 < segEnd)
                {
                    int stage = frame[segPos];
                    int mins = frame[segPos + 1];
                    segPos += 2;
                    if (mins <= 0) continue;
                    night.Segments.Add(new SleepSegment { Stage = SleepStageName(stage), StageCode = stage, DurationMinutes = mins });
                    night.TotalMinutes += mins;
                    if (stage == 2) night.LightMinutes += mins;
                    else if (stage == 3) night.DeepMinutes += mins;
                    else if (stage == 4) night.RemMinutes += mins;
                    else if (stage == 5) night.AwakeMinutes += mins;
                }

                target[night.Date] = night;
                pos = segEnd;
            }
        }

        // --- Persistence & Exports ---

        static SyncDatabase LoadDatabase(string jsonPath)
        {
            if (!File.Exists(jsonPath)) return new SyncDatabase();
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
                var db = ser.Deserialize<SyncDatabase>(File.ReadAllText(jsonPath, Encoding.UTF8));
                return db ?? new SyncDatabase();
            }
            catch
            {
                return new SyncDatabase();
            }
        }

        static void SaveDatabase(string jsonPath, SyncDatabase db)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
            string json = ser.Serialize(db);
            File.WriteAllText(jsonPath, json, Encoding.UTF8);
        }

        static void WriteMetricCsv(string path, string valueHeader, Dictionary<string, MetricSample> map)
        {
            var sb = new StringBuilder();
            sb.AppendLine("timestamp,date,time," + valueHeader + ",raw_value");
            foreach (var kv in map.OrderBy(k => k.Key))
            {
                var s = kv.Value;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4}",
                    s.Timestamp, s.Date, s.Time, s.Value, s.RawValue));
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        static void WriteStepsCsv(string path, Dictionary<string, StepInterval> map)
        {
            var sb = new StringBuilder();
            sb.AppendLine("timestamp,date,time,steps,calories,distance_m");
            foreach (var kv in map.OrderBy(k => k.Key))
            {
                var s = kv.Value;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5}",
                    s.Timestamp, s.Date, s.Time, s.Steps, s.Calories, s.DistanceMeters));
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        static void WriteSleepCsv(string path, Dictionary<string, SleepNight> map)
        {
            var sb = new StringBuilder();
            sb.AppendLine("date,total_min,deep_min,light_min,rem_min,awake_min");
            foreach (var kv in map.OrderBy(k => k.Key))
            {
                var n = kv.Value;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5}",
                    n.Date, n.TotalMinutes, n.DeepMinutes, n.LightMinutes, n.RemMinutes, n.AwakeMinutes));
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        static void GenerateDashboardHtml(string htmlPath, SyncDatabase db)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
            string embeddedJson = ser.Serialize(db);

            string html = @"<!DOCTYPE html>
<html lang=""sv"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>HAALE II — Lokal Sync Dashboard</title>
<style>
  :root {
    --bg: #0d1117; --card: #161b22; --border: #262c36;
    --text: #e6edf3; --muted: #8b949e;
    --accent: #58a6ff; --green: #3fb950; --red: #f85149; --amber: #d29922; --purple: #bc8cff; --teal: #39d353;
  }
  * { box-sizing: border-box; }
  body { margin: 0; font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; background: var(--bg); color: var(--text); line-height: 1.5; }
  .wrap { max-width: 1120px; margin: 0 auto; padding: 28px 20px 60px; }
  header { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: baseline; gap: 12px; border-bottom: 1px solid var(--border); padding-bottom: 16px; margin-bottom: 24px; }
  h1 { margin: 0; font-size: 1.6rem; font-weight: 600; letter-spacing: -0.02em; }
  .sub { color: var(--muted); font-size: 0.9rem; }
  .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 14px; margin-bottom: 24px; }
  .card { background: var(--card); border: 1px solid var(--border); border-radius: 12px; padding: 16px 18px; }
  .label { color: var(--muted); font-size: 0.78rem; text-transform: uppercase; letter-spacing: 0.06em; margin-bottom: 6px; }
  .val { font-size: 1.75rem; font-weight: 600; }
  .meta { color: var(--muted); font-size: 0.82rem; margin-top: 4px; }
  .pill { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 0.75rem; font-weight: 500; background: rgba(63,185,80,.15); color: var(--green); }
  .pill.off { background: rgba(139,148,158,.15); color: var(--muted); }
  section { margin-bottom: 24px; }
  h2 { font-size: 1.05rem; font-weight: 600; margin: 0 0 12px; color: var(--text); }
  table { width: 100%; border-collapse: collapse; font-size: 0.88rem; }
  th, td { text-align: left; padding: 8px 10px; border-bottom: 1px solid var(--border); }
  th { color: var(--muted); font-weight: 500; font-size: 0.8rem; }
  .empty { color: var(--muted); font-style: italic; padding: 12px 0; font-size: 0.9rem; }
  .two-col { display: grid; grid-template-columns: repeat(auto-fit, minmax(340px, 1fr)); gap: 16px; }
  .bar-row { display: flex; align-items: center; gap: 10px; margin: 6px 0; font-size: 0.85rem; }
  .bar-bg { flex: 1; height: 8px; background: #21262d; border-radius: 4px; overflow: hidden; }
  .bar-fill { height: 100%; border-radius: 4px; }
  code { background: #21262d; padding: 2px 6px; border-radius: 5px; font-size: 0.82rem; }
</style>
</head>
<body>
<div class=""wrap"">
  <header>
    <div>
      <h1 id=""title"">HAALE II</h1>
      <div class=""sub"" id=""deviceMeta""></div>
    </div>
    <div class=""sub"" id=""syncTime""></div>
  </header>

  <div class=""grid"" id=""summaryCards""></div>

  <div class=""two-col"">
    <section class=""card"">
      <h2>Puls (BPM)</h2>
      <div id=""hrBox""></div>
    </section>
    <section class=""card"">
      <h2>Stress &amp; HRV</h2>
      <div id=""stressHrvBox""></div>
    </section>
    <section class=""card"">
      <h2>Hudtemperatur (&deg;C)</h2>
      <div id=""tempBox""></div>
    </section>
    <section class=""card"">
      <h2>Steg &amp; Aktivitet</h2>
      <div id=""stepsBox""></div>
    </section>
    <section class=""card"">
      <h2>Sömn</h2>
      <div id=""sleepBox""></div>
    </section>
    <section class=""card"">
      <h2>Syremättnad (SpO2)</h2>
      <div id=""spo2Box""></div>
    </section>
  </div>

  <section class=""card"" style=""margin-top:16px;"">
    <h2>Ringens inställningar &amp; enhetsinfo</h2>
    <div id=""settingsBox""></div>
  </section>
</div>
<script>
const DATA = __EMBEDDED_JSON__;

function sortedValues(obj) {
  return Object.keys(obj || {}).sort().reverse().map(k => obj[k]);
}

document.getElementById('title').textContent = (DATA.Device && DATA.Device.Name) || 'HAALE II';
document.getElementById('deviceMeta').innerHTML =
  `MAC: <code>${DATA.Device.MacAddress || '-'}</code> &middot; HW: <code>${DATA.Device.HardwareRevision || '-'}</code> &middot; FW: <code>${DATA.Device.FirmwareRevision || '-'}</code>`;
document.getElementById('syncTime').textContent = 'Senast synkad: ' + (DATA.LastSyncedAt || '-');

const hrList = sortedValues(DATA.HeartRate);
const stressList = sortedValues(DATA.Stress);
const hrvList = sortedValues(DATA.Hrv);
const tempList = sortedValues(DATA.SkinTemperature);
const spo2List = sortedValues(DATA.SpO2);
const stepsList = sortedValues(DATA.Steps);
const sleepList = sortedValues(DATA.Sleep);

const totalStepsToday = stepsList
  .filter(s => s.Date === (DATA.LastSyncedAt || '').slice(0, 10))
  .reduce((a, b) => a + b.Steps, 0);

const cards = [
  {
    label: 'Batteri',
    val: (DATA.Battery ? DATA.Battery.Percent + '%' : '-'),
    meta: DATA.Battery && DATA.Battery.Charging ? '<span class=""pill"">Laddar</span>' : '<span class=""pill off"">Ej på laddning</span>'
  },
  {
    label: 'Senaste puls',
    val: hrList.length ? hrList[0].Value + ' bpm' : '–',
    meta: hrList.length ? `${hrList[0].Date} kl ${hrList[0].Time} (${hrList.length} mätningar)` : 'Inga lagrade pulsmätningar'
  },
  {
    label: 'Senaste HRV / Stress',
    val: (hrvList.length ? hrvList[0].Value + ' ms' : '–') + ' / ' + (stressList.length ? stressList[0].Value : '–'),
    meta: hrvList.length ? `${hrvList[0].Date} kl ${hrvList[0].Time}` : 'Inga mätningar'
  },
  {
    label: 'Hudtemperatur',
    val: tempList.length ? tempList[0].Value.toFixed(1) + ' °C' : '–',
    meta: tempList.length ? `${tempList[0].Date} kl ${tempList[0].Time} (råvärde ${tempList[0].RawValue})` : 'Inga temperaturmätningar'
  },
  {
    label: 'Steg idag',
    val: totalStepsToday.toLocaleString('sv-SE'),
    meta: `${stepsList.length} lagrade 15-min intervall`
  }
];

document.getElementById('summaryCards').innerHTML = cards.map(c =>
  `<div class=""card""><div class=""label"">${c.label}</div><div class=""val"">${c.val}</div><div class=""meta"">${c.meta}</div></div>`
).join('');

function renderMetricTable(elId, list, unit, color) {
  const el = document.getElementById(elId);
  if (!list.length) { el.innerHTML = '<div class=""empty"">Ingen data synkad ännu.</div>'; return; }
  const rows = list.slice(0, 20).map(x =>
    `<tr><td>${x.Date}</td><td>${x.Time}</td><td style=""color:${color};font-weight:600"">${x.Value} ${unit}</td></tr>`
  ).join('');
  el.innerHTML = `<table><thead><tr><th>Datum</th><th>Tid</th><th>Värde</th></tr></thead><tbody>${rows}</tbody></table>`;
}

renderMetricTable('hrBox', hrList, 'bpm', 'var(--red)');
renderMetricTable('tempBox', tempList, '°C', 'var(--amber)');
renderMetricTable('spo2Box', spo2List, '%', 'var(--accent)');

// Stress & HRV combined
(function() {
  const el = document.getElementById('stressHrvBox');
  const keys = Array.from(new Set([...Object.keys(DATA.Stress || {}), ...Object.keys(DATA.Hrv || {})])).sort().reverse();
  if (!keys.length) { el.innerHTML = '<div class=""empty"">Ingen stress-/HRV-data synkad ännu.</div>'; return; }
  const rows = keys.slice(0, 20).map(k => {
    const st = DATA.Stress[k];
    const hv = DATA.Hrv[k];
    const d = (st || hv).Date, t = (st || hv).Time;
    return `<tr><td>${d}</td><td>${t}</td><td style=""color:var(--purple);font-weight:600"">${hv ? hv.Value + ' ms' : '–'}</td><td style=""color:var(--accent);font-weight:600"">${st ? st.Value : '–'}</td></tr>`;
  }).join('');
  el.innerHTML = `<table><thead><tr><th>Datum</th><th>Tid</th><th>HRV</th><th>Stress</th></tr></thead><tbody>${rows}</tbody></table>`;
})();

// Steps
(function() {
  const el = document.getElementById('stepsBox');
  if (!stepsList.length) { el.innerHTML = '<div class=""empty"">Ingen stegdata synkad ännu.</div>'; return; }
  const rows = stepsList.slice(0, 20).map(s =>
    `<tr><td>${s.Date}</td><td>${s.Time}</td><td style=""color:var(--green);font-weight:600"">${s.Steps}</td><td>${s.DistanceMeters} m</td><td>${s.Calories} kcal</td></tr>`
  ).join('');
  el.innerHTML = `<table><thead><tr><th>Datum</th><th>Tid</th><th>Steg</th><th>Distans</th><th>Kalorier</th></tr></thead><tbody>${rows}</tbody></table>`;
})();

// Sleep
(function() {
  const el = document.getElementById('sleepBox');
  if (!sleepList.length) { el.innerHTML = '<div class=""empty"">Ingen sömndata synkad ännu.</div>'; return; }
  const rows = sleepList.map(n =>
    `<tr><td>${n.Date}</td><td>${Math.floor(n.TotalMinutes/60)}h ${n.TotalMinutes%60}m</td><td>${n.DeepMinutes}m</td><td>${n.LightMinutes}m</td><td>${n.RemMinutes}m</td><td>${n.AwakeMinutes}m</td></tr>`
  ).join('');
  el.innerHTML = `<table><thead><tr><th>Datum</th><th>Totalt</th><th>Djup</th><th>Lätt</th><th>REM</th><th>Vaken</th></tr></thead><tbody>${rows}</tbody></table>`;
})();

// Settings
(function() {
  const s = DATA.Settings || {};
  const badge = b => b ? '<span class=""pill"">På</span>' : '<span class=""pill off"">Av</span>';
  document.getElementById('settingsBox').innerHTML = `
    <table>
      <tbody>
        <tr><th>Automatisk pulsmätning</th><td>${badge(s.HeartRateEnabled)} (var ${s.HeartRateIntervalMin || '?'} min)</td></tr>
        <tr><th>Automatisk SpO2-mätning</th><td>${badge(s.SpO2Enabled)} (var ${s.SpO2IntervalMin || '?'} min)</td></tr>
        <tr><th>Stressmätning</th><td>${badge(s.StressEnabled)} (30 min intervall)</td></tr>
        <tr><th>HRV-mätning</th><td>${badge(s.HrvEnabled)} (30 min intervall)</td></tr>
        <tr><th>System ID</th><td><code>${(DATA.Device && DATA.Device.SystemId) || '-'}</code></td></tr>
      </tbody>
    </table>`;
})();
</script>
</body>
</html>";

            html = html.Replace("__EMBEDDED_JSON__", embeddedJson);
            File.WriteAllText(htmlPath, html, Encoding.UTF8);
        }

        // --- Commands ---

        static void RunSync(ulong addr, int days, string baseDir, bool openDashboard)
        {
            string dataDir = Path.Combine(baseDir, "data");
            Directory.CreateDirectory(dataDir);
            string dbPath = Path.Combine(dataDir, "haale_data.json");
            string rawPath = Path.Combine(dataDir, "last_raw_dump.json");
            string dashPath = Path.Combine(baseDir, "dashboard.html");

            var db = LoadDatabase(dbPath);
            var rawDump = new Dictionary<string, object>();
            var nowLocal = DateTime.Now;
            var todayUtc = DateTime.UtcNow.Date;

            Console.WriteLine("Ansluter till HAALE II (" + FormatMac(addr) + ")...");
            using (var ble = new BleSession(addr))
            {
                Console.WriteLine("Ansluten till: " + ble.Device.Name);

                // 1. Device Information
                db.Device = ble.ReadDeviceInfo(addr);
                var capPkts = ble.SendSmall(MakeSmallCmd(0x93));
                rawDump["capabilities_0x93"] = capPkts.Select(x => BitConverter.ToString(x)).ToList();
                foreach (var p in capPkts)
                {
                    if (p.Length >= 16 && p[0] == 0x93 && p[1] >= 32)
                        db.Device.CapabilitiesVersion = Encoding.ASCII.GetString(p, 1, 14).TrimEnd('\0');
                }
                Console.WriteLine("  Enhet:    " + db.Device.Name + " | HW: " + db.Device.HardwareRevision + " | FW: " + db.Device.FirmwareRevision);

                // 2. Battery
                var batPkts = ble.SendSmall(MakeSmallCmd(0x03));
                rawDump["battery_0x03"] = batPkts.Select(x => BitConverter.ToString(x)).ToList();
                var bp = batPkts.FirstOrDefault(p => p.Length >= 3 && p[0] == 0x03);
                if (bp != null)
                {
                    db.Battery = new BatteryData
                    {
                        Percent = bp[1],
                        Charging = bp[2] == 1,
                        MeasuredAt = nowLocal.ToString("yyyy-MM-ddTHH:mm:ss")
                    };
                    Console.WriteLine("  Batteri:  " + db.Battery.Percent + "% (" + (db.Battery.Charging ? "Laddar" : "Ej på laddning") + ")");
                }

                // 3. Settings
                var prefPkts = ble.SendSmall(MakeSmallCmd(0x04, 0x01));
                var hrSetPkts = ble.SendSmall(MakeSmallCmd(0x16, 0x01));
                var spo2SetPkts = ble.SendSmall(MakeSmallCmd(0x2C, 0x01));
                var stressSetPkts = ble.SendSmall(MakeSmallCmd(0x36, 0x01));
                var hrvSetPkts = ble.SendSmall(MakeSmallCmd(0x38, 0x01));

                rawDump["preferences_0x04"] = prefPkts.Select(x => BitConverter.ToString(x)).ToList();
                rawDump["hr_settings_0x16"] = hrSetPkts.Select(x => BitConverter.ToString(x)).ToList();
                rawDump["spo2_settings_0x2C"] = spo2SetPkts.Select(x => BitConverter.ToString(x)).ToList();
                rawDump["stress_settings_0x36"] = stressSetPkts.Select(x => BitConverter.ToString(x)).ToList();
                rawDump["hrv_settings_0x38"] = hrvSetPkts.Select(x => BitConverter.ToString(x)).ToList();

                var hrS = hrSetPkts.FirstOrDefault(p => p.Length >= 5 && p[0] == 0x16);
                var spS = spo2SetPkts.FirstOrDefault(p => p.Length >= 4 && p[0] == 0x2C);
                var stS = stressSetPkts.FirstOrDefault(p => p.Length >= 3 && p[0] == 0x36);
                var hvS = hrvSetPkts.FirstOrDefault(p => p.Length >= 3 && p[0] == 0x38);

                db.Settings = new RingSettingsData
                {
                    HeartRateEnabled = hrS != null && hrS[2] == 1,
                    HeartRateIntervalMin = hrS != null ? (hrS[4] > 0 ? hrS[4] : hrS[3]) : 0,
                    SpO2Enabled = spS != null && spS[2] == 1,
                    SpO2IntervalMin = spS != null ? spS[3] : 0,
                    StressEnabled = stS != null && stS[2] == 1,
                    HrvEnabled = hvS != null && hvS[2] == 1,
                    RawPreferences = prefPkts.Count > 0 ? BitConverter.ToString(prefPkts[0]) : "",
                    RawHrSettings = hrS != null ? BitConverter.ToString(hrS) : "",
                    RawSpO2Settings = spS != null ? BitConverter.ToString(spS) : "",
                    RawStressSettings = stS != null ? BitConverter.ToString(stS) : "",
                    RawHrvSettings = hvS != null ? BitConverter.ToString(hvS) : ""
                };
                Console.WriteLine("  Mätning:  HR=" + (db.Settings.HeartRateEnabled ? "På/" + db.Settings.HeartRateIntervalMin + "m" : "Av")
                    + " | SpO2=" + (db.Settings.SpO2Enabled ? "På/" + db.Settings.SpO2IntervalMin + "m" : "Av")
                    + " | Stress=" + (db.Settings.StressEnabled ? "På" : "Av")
                    + " | HRV=" + (db.Settings.HrvEnabled ? "På" : "Av"));

                // 4. Today summary (0x48)
                var sumPkts = ble.SendSmall(MakeSmallCmd(0x48));
                rawDump["today_summary_0x48"] = sumPkts.Select(x => BitConverter.ToString(x)).ToList();

                // 5. Daily logs across requested days
                Console.WriteLine("Hämtar historik för senaste " + days + " dagarna...");
                for (int d = 0; d < days; d++)
                {
                    var localDay = nowLocal.Date.AddDays(-d);
                    var utcDay = todayUtc.AddDays(-d);
                    uint ts = (uint)(utcDay - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

                    // Heart rate (0x15)
                    var hrPkts = ble.SendSmall(MakeSmallCmd(0x15,
                        (byte)(ts & 0xFF), (byte)((ts >> 8) & 0xFF), (byte)((ts >> 16) & 0xFF), (byte)((ts >> 24) & 0xFF)), 700, 350);
                    rawDump["hr_day_" + d] = hrPkts.Select(x => BitConverter.ToString(x)).ToList();
                    ParseHeartRateLog(hrPkts, localDay, db.HeartRate);

                    // Steps detail (0x43)
                    var stepPkts = ble.SendSmall(MakeSmallCmd(0x43, (byte)d, 0x0F, 0x00, 0x5F, 0x01), 700, 350);
                    rawDump["steps_day_" + d] = stepPkts.Select(x => BitConverter.ToString(x)).ToList();
                    ParseStepsDetail(stepPkts, db.Steps);

                    // Stress (0x37)
                    var stressPkts = ble.SendSmall(MakeSmallCmd(0x37, (byte)d), 700, 350);
                    rawDump["stress_day_" + d] = stressPkts.Select(x => BitConverter.ToString(x)).ToList();
                    ParseHalfHourSmallLog(stressPkts, 0x37, localDay, db.Stress);

                    // HRV (0x39)
                    var hrvPkts = ble.SendSmall(MakeSmallCmd(0x39, (byte)d), 700, 350);
                    rawDump["hrv_day_" + d] = hrvPkts.Select(x => BitConverter.ToString(x)).ToList();
                    ParseHalfHourSmallLog(hrvPkts, 0x39, localDay, db.Hrv);
                }

                // 6. Big Data: Sleep (0x27), SpO2 (0x2A), Temperature (0x25)
                Console.WriteLine("Hämtar Big Data (sömn, SpO2, hudtemperatur)...");
                var sleepFrame = ble.SendBigAndReassemble(0x27);
                rawDump["big_sleep_0x27"] = BitConverter.ToString(sleepFrame);
                ParseBigSleep(sleepFrame, nowLocal, db.Sleep);

                var spo2Frame = ble.SendBigAndReassemble(0x2A);
                rawDump["big_spo2_0x2A"] = BitConverter.ToString(spo2Frame);
                ParseBigSpO2(spo2Frame, nowLocal, db.SpO2);

                var tempFrame = ble.SendBigAndReassemble(0x25);
                rawDump["big_temp_0x25"] = BitConverter.ToString(tempFrame);
                ParseBigTemperature(tempFrame, nowLocal, db.SkinTemperature);

                db.LastSyncedAt = nowLocal.ToString("yyyy-MM-dd HH:mm:ss");
            }

            // Save outputs
            SaveDatabase(dbPath, db);
            var ser = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
            File.WriteAllText(rawPath, ser.Serialize(rawDump), Encoding.UTF8);

            WriteMetricCsv(Path.Combine(dataDir, "heart_rate.csv"), "bpm", db.HeartRate);
            WriteMetricCsv(Path.Combine(dataDir, "stress.csv"), "stress", db.Stress);
            WriteMetricCsv(Path.Combine(dataDir, "hrv.csv"), "hrv_ms", db.Hrv);
            WriteMetricCsv(Path.Combine(dataDir, "temperature.csv"), "celsius", db.SkinTemperature);
            WriteMetricCsv(Path.Combine(dataDir, "spo2.csv"), "spo2_pct", db.SpO2);
            WriteStepsCsv(Path.Combine(dataDir, "steps.csv"), db.Steps);
            WriteSleepCsv(Path.Combine(dataDir, "sleep.csv"), db.Sleep);
            GenerateDashboardHtml(dashPath, db);

            Console.WriteLine();
            Console.WriteLine("=== Synkronisering klar ===");
            Console.WriteLine("  Pulsmätningar:       " + db.HeartRate.Count);
            Console.WriteLine("  Stressmätningar:     " + db.Stress.Count);
            Console.WriteLine("  HRV-mätningar:       " + db.Hrv.Count);
            Console.WriteLine("  Temperaturmätningar: " + db.SkinTemperature.Count);
            Console.WriteLine("  SpO2-mätningar:      " + db.SpO2.Count);
            Console.WriteLine("  Stegintervall:       " + db.Steps.Count);
            Console.WriteLine("  Sömnnätter:          " + db.Sleep.Count);
            Console.WriteLine("  Sparat i:            " + dataDir);
            Console.WriteLine("  Dashboard:           " + dashPath);

            if (openDashboard)
                System.Diagnostics.Process.Start(dashPath);
        }

        static void RunSetTime(ulong addr)
        {
            var now = DateTime.Now;
            byte[] cmd = MakeSmallCmd(0x01,
                ToBcd(now.Year % 100),
                ToBcd(now.Month),
                ToBcd(now.Day),
                ToBcd(now.Hour),
                ToBcd(now.Minute),
                ToBcd(now.Second),
                0x01); // 0x01 = Swedish/English language flag default

            using (var ble = new BleSession(addr))
            {
                var resp = ble.SendSmall(cmd);
                Console.WriteLine("Satte ringens klocka till " + now.ToString("yyyy-MM-dd HH:mm:ss"));
                foreach (var r in resp) Console.WriteLine("  Svar: " + BitConverter.ToString(r));
            }
        }

        static void RunBlink(ulong addr)
        {
            using (var ble = new BleSession(addr))
            {
                var resp = ble.SendSmall(MakeSmallCmd(0x10));
                Console.WriteLine("Skickade blink-kommando (0x10) till " + ble.Device.Name + "!");
                foreach (var r in resp) Console.WriteLine("  Svar: " + BitConverter.ToString(r));
            }
        }

        static void RunLiveMeasurement(ulong addr, byte type, string label, int seconds)
        {
            // 0x69: byte1 = type (0x01=HR, 0x03=SpO2), byte2 = action (0x01=start, 0x02=continue, 0x03=stop)
            using (var ble = new BleSession(addr))
            {
                Console.WriteLine("Startar live-mätning (" + label + ") i " + seconds + "s. Håll ringen på fingret...");
                var startResp = ble.SendSmall(MakeSmallCmd(0x69, type, 0x01), 1500, 500);
                foreach (var r in startResp) PrintLivePacket(label, r);

                for (int i = 0; i < seconds / 3; i++)
                {
                    var cont = ble.SendSmall(MakeSmallCmd(0x69, type, 0x02), 2500, 600);
                    foreach (var r in cont) PrintLivePacket(label, r);
                }

                ble.SendSmall(MakeSmallCmd(0x6A, type, 0x00), 400, 200);
                Console.WriteLine("Avslutade live-mätning.");
            }
        }

        static void PrintLivePacket(string label, byte[] r)
        {
            if (r.Length < 4 || r[0] != 0x69) return;
            int val = r[3];
            Console.WriteLine("  [" + DateTime.Now.ToString("HH:mm:ss") + "] " + label + ": " + (val > 0 ? val.ToString() : "mäter...") + " (rå: " + BitConverter.ToString(r) + ")");
        }

        static void PrintUsage()
        {
            Console.WriteLine("HAALE II Sync App");
            Console.WriteLine("Användning:");
            Console.WriteLine("  HaaleSync.exe sync [--address MAC] [--days 7] [--open]");
            Console.WriteLine("  HaaleSync.exe scan");
            Console.WriteLine("  HaaleSync.exe set-time [--address MAC]");
            Console.WriteLine("  HaaleSync.exe blink [--address MAC]");
            Console.WriteLine("  HaaleSync.exe live-hr [--address MAC]");
            Console.WriteLine("  HaaleSync.exe live-spo2 [--address MAC]");
        }

        static int Main(string[] args)
        {
            try
            {
                string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "sync";
                string macArg = null;
                int days = 7;
                bool openDash = false;

                for (int i = 1; i < args.Length; i++)
                {
                    if ((args[i] == "--address" || args[i] == "-a") && i + 1 < args.Length)
                        macArg = args[++i];
                    else if ((args[i] == "--days" || args[i] == "-d") && i + 1 < args.Length)
                        int.TryParse(args[++i], out days);
                    else if (args[i] == "--open")
                        openDash = true;
                }

                if (cmd == "help" || cmd == "--help" || cmd == "-h")
                {
                    PrintUsage();
                    return 0;
                }

                if (cmd == "scan")
                {
                    var hits = ScanBle(8);
                    Console.WriteLine("Hittade " + hits.Count + " BLE-enheter:");
                    foreach (var h in hits)
                        Console.WriteLine(string.Format("  {0}  {1,-22}  {2,4} dBm", FormatMac(h.Address), h.Name, h.Rssi));
                    return 0;
                }

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string cfgPath = Path.Combine(baseDir, "ring_address.txt");
                ulong? addr = null;

                if (!string.IsNullOrEmpty(macArg))
                {
                    addr = ParseMac(macArg);
                }
                else if (File.Exists(cfgPath))
                {
                    string saved = File.ReadAllText(cfgPath).Trim();
                    if (!string.IsNullOrEmpty(saved)) addr = ParseMac(saved);
                }

                if (!addr.HasValue)
                {
                    addr = FindHaaleRing(8);
                    if (!addr.HasValue)
                    {
                        Console.WriteLine("Hittade ingen HAALE II-ring. Kontrollera att den inte är ansluten till mobilen eller ange --address MAC.");
                        return 1;
                    }
                }

                File.WriteAllText(cfgPath, FormatMac(addr.Value));

                switch (cmd)
                {
                    case "sync":
                        RunSync(addr.Value, Math.Max(1, Math.Min(days, 14)), baseDir, openDash);
                        break;
                    case "set-time":
                        RunSetTime(addr.Value);
                        break;
                    case "blink":
                        RunBlink(addr.Value);
                        break;
                    case "live-hr":
                        RunLiveMeasurement(addr.Value, 0x01, "Puls (BPM)", 24);
                        break;
                    case "live-spo2":
                        RunLiveMeasurement(addr.Value, 0x03, "SpO2 (%)", 30);
                        break;
                    default:
                        PrintUsage();
                        return 1;
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Fel: " + ex.Message);
                return 1;
            }
        }
    }
}
