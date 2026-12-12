using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HaaleSync.Gui
{
    /// <summary>En BLE-enhet som kan vara en HAALE-ring.</summary>
    public class RingCandidate
    {
        public string Name { get; set; }
        public string MacAddress { get; set; }
        public short Rssi { get; set; }
        public List<string> ServiceUuids { get; set; }

        public RingCandidate()
        {
            ServiceUuids = new List<string>();
        }

        /// <summary>Texten som visas i ringväljaren.</summary>
        public string DisplayText
        {
            get
            {
                string name = string.IsNullOrWhiteSpace(Name) ? "HAALE-ring" : Name.Trim();
                string signal = Rssi == 0 ? "signal okänd" : Rssi + " dBm";
                return name + "  —  " + (MacAddress ?? "?") + "  —  " + signal;
            }
        }

        public override string ToString()
        {
            return DisplayText;
        }
    }

    /// <summary>
    /// Hittar HAALE-ringar bland skannade BLE-enheter och sparar vilken ring som valts.
    /// Ren logik utan WinRT så att den kan enhetstestas.
    /// </summary>
    public static class RingSelection
    {
        public const string SelectedRingFileName = "ring_address.txt";
        public const string SmallServiceUuid = "6e40fff0-b5a3-f393-e0a9-e50e24dcca9e";
        public const string BigServiceUuid = "de5bf728-d711-4e47-af26-65e3012a5dc7";

        public static bool IsHaaleRing(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            return name.IndexOf("HAALE", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("R02", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("R06", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("R09", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>True om en annonserad BLE-tjänst tillhör HAALE-ringen.</summary>
        public static bool HasHaaleService(IEnumerable<string> serviceUuids)
        {
            if (serviceUuids == null)
                return false;

            foreach (var uuid in serviceUuids)
            {
                if (string.IsNullOrWhiteSpace(uuid))
                    continue;
                string value = uuid.Trim().ToLowerInvariant();
                if (value == SmallServiceUuid || value == BigServiceUuid)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// En enhet är en HAALE-ring om namnet matchar, om den annonserar ringens
        /// BLE-tjänster eller om det är den MAC-adress användaren redan har valt.
        /// </summary>
        public static bool IsHaaleCandidate(RingCandidate candidate, string savedMac)
        {
            if (candidate == null)
                return false;
            if (IsHaaleRing(candidate.Name))
                return true;
            if (HasHaaleService(candidate.ServiceUuids))
                return true;

            return !string.IsNullOrWhiteSpace(savedMac)
                && string.Equals(candidate.MacAddress, savedMac.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Filtrerar fram HAALE-ringar, tar bort dubbletter (samma MAC) och sorterar
        /// starkaste signal först så att närmaste ring hamnar överst i listan.
        /// </summary>
        public static List<RingCandidate> FilterHaaleRings(IEnumerable<RingCandidate> candidates)
        {
            return FilterHaaleRings(candidates, null);
        }

        /// <summary>
        /// Som <see cref="FilterHaaleRings(IEnumerable{RingCandidate})"/> men behåller även
        /// den redan valda ringen om den annonserar utan HAALE-namn.
        /// </summary>
        public static List<RingCandidate> FilterHaaleRings(IEnumerable<RingCandidate> candidates, string savedMac)
        {
            var result = new List<RingCandidate>();
            if (candidates == null)
                return result;

            var byMac = new Dictionary<string, RingCandidate>(StringComparer.OrdinalIgnoreCase);
            foreach (var candidate in candidates)
            {
                if (candidate == null || string.IsNullOrEmpty(candidate.MacAddress))
                    continue;
                if (!IsHaaleCandidate(candidate, savedMac))
                    continue;

                RingCandidate existing;
                if (!byMac.TryGetValue(candidate.MacAddress, out existing) || candidate.Rssi > existing.Rssi)
                    byMac[candidate.MacAddress] = candidate;
            }

            result.AddRange(byMac.Values);
            result.Sort(delegate(RingCandidate a, RingCandidate b)
            {
                int bySignal = b.Rssi.CompareTo(a.Rssi);
                if (bySignal != 0)
                    return bySignal;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static string GetSelectedRing(string baseDir)
        {
            if (string.IsNullOrEmpty(baseDir))
                return null;

            string path = Path.Combine(baseDir, SelectedRingFileName);
            if (!File.Exists(path))
                return null;

            string mac = File.ReadAllText(path).Trim();
            return mac.Length == 0 ? null : mac;
        }

        public static void SaveSelectedRing(string baseDir, string macAddress)
        {
            if (string.IsNullOrEmpty(baseDir))
                throw new ArgumentException("Mappen saknas.", "baseDir");
            if (string.IsNullOrWhiteSpace(macAddress))
                throw new ArgumentException("MAC-adress saknas.", "macAddress");

            File.WriteAllText(
                Path.Combine(baseDir, SelectedRingFileName),
                macAddress.Trim(),
                new UTF8Encoding(false));
        }

        /// <summary>
        /// Tolkar en MAC-adress med kolon, bindestreck eller utan separatorer.
        /// Returnerar false i stället för att kasta när den sparade adressen är trasig.
        /// </summary>
        public static bool TryParseMac(string macAddress, out ulong address)
        {
            address = 0;
            if (string.IsNullOrWhiteSpace(macAddress))
                return false;

            string cleaned = macAddress.Trim()
                .Replace(":", "")
                .Replace("-", "")
                .Replace(" ", "");

            if (cleaned.Length != 12)
                return false;
            return ulong.TryParse(cleaned, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address);
        }

        /// <summary>Tar bort ett sparat ringval. Returnerar true om en fil fanns.</summary>
        public static bool ClearSelectedRing(string baseDir)
        {
            if (string.IsNullOrEmpty(baseDir))
                return false;

            string path = Path.Combine(baseDir, SelectedRingFileName);
            if (!File.Exists(path))
                return false;

            File.Delete(path);
            return true;
        }
    }
}
