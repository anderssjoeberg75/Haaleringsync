using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace HaaleSync
{
    /// <summary>En HAALE-ring som hittats vid BLE-skanning.</summary>
    public class RingCandidate
    {
        public string Address;
        public string Name;
        public int Rssi;
    }

    /// <summary>
    /// Delad logik för "Sök ring": vilka BLE-namn som räknas som HAALE-ringar och
    /// det radformat som HaaleSync.exe ("scan --rings") skriver och GUI:t läser.
    /// Format: RING&lt;tab&gt;MAC&lt;tab&gt;RSSI&lt;tab&gt;Namn
    /// </summary>
    public static class HaaleRingScan
    {
        private const string Prefix = "RING\t";
        private static readonly string[] NameMarkers = { "HAALE", "R02", "R06", "R09" };
        private static readonly Regex MacPattern = new Regex("^([0-9A-F]{2}:){5}[0-9A-F]{2}$");

        public static bool IsHaaleName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return NameMarkers.Any(m => name.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>HAALE-ringar bland skanningsträffarna, en per MAC, starkast signal först.</summary>
        public static List<RingCandidate> SelectRings(IEnumerable<RingCandidate> hits)
        {
            return hits
                .Where(h => IsHaaleName(h.Name))
                .GroupBy(h => h.Address.ToUpperInvariant())
                .Select(g =>
                {
                    var best = g.OrderByDescending(h => h.Rssi).First();
                    return new RingCandidate { Address = g.Key, Name = best.Name, Rssi = best.Rssi };
                })
                .OrderByDescending(r => r.Rssi)
                .ToList();
        }

        public static string FormatRingLine(RingCandidate ring)
        {
            return Prefix + ring.Address + "\t" + ring.Rssi.ToString(CultureInfo.InvariantCulture) + "\t" + ring.Name;
        }

        public static RingCandidate TryParseRingLine(string line)
        {
            if (line == null) return null;
            string trimmed = line.TrimStart();
            if (!trimmed.StartsWith(Prefix, StringComparison.Ordinal)) return null;

            string[] parts = trimmed.Substring(Prefix.Length).Split(new[] { '\t' }, 3);
            if (parts.Length < 3) return null;

            string mac = parts[0].Trim().ToUpperInvariant();
            int rssi;
            if (!MacPattern.IsMatch(mac) ||
                !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out rssi))
                return null;

            return new RingCandidate { Address = mac, Rssi = rssi, Name = parts[2].Trim() };
        }

        public static string DisplayText(RingCandidate ring)
        {
            return ring.Name + "  (" + ring.Address + ")  " + ring.Rssi.ToString(CultureInfo.InvariantCulture) + " dBm";
        }
    }
}
