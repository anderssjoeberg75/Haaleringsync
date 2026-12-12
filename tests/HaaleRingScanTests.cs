using System.Collections.Generic;

namespace HaaleSync.Tests
{
    public static class HaaleRingScanTests
    {
        [Test]
        public static void IsHaaleName_KänneIgenHaaleOchR0xNamn()
        {
            Assert.True(HaaleRingScan.IsHaaleName("HAALE II"), "HAALE II");
            Assert.True(HaaleRingScan.IsHaaleName("haale ring"), "gemener");
            Assert.True(HaaleRingScan.IsHaaleName("R02_1A2B"), "R02");
            Assert.True(HaaleRingScan.IsHaaleName("R06_C0FF"), "R06");
            Assert.True(HaaleRingScan.IsHaaleName("R09_0001"), "R09");
        }

        [Test]
        public static void IsHaaleName_AvvisarAndraEnheterOchTomtNamn()
        {
            Assert.False(HaaleRingScan.IsHaaleName(""), "tomt");
            Assert.False(HaaleRingScan.IsHaaleName(null), "null");
            Assert.False(HaaleRingScan.IsHaaleName("JBL Flip 5"), "högtalare");
        }

        [Test]
        public static void RingLine_GårFramOchTillbaka()
        {
            var ring = new RingCandidate { Address = "32:32:43:33:BA:05", Name = "HAALE II", Rssi = -52 };
            var parsed = HaaleRingScan.TryParseRingLine(HaaleRingScan.FormatRingLine(ring));
            Assert.Equal("32:32:43:33:BA:05", parsed.Address, "Address");
            Assert.Equal("HAALE II", parsed.Name, "Name");
            Assert.Equal(-52, parsed.Rssi, "Rssi");
        }

        [Test]
        public static void TryParseRingLine_TålInledandeBlankstegFrånLoggen()
        {
            var parsed = HaaleRingScan.TryParseRingLine("  RING\t0C:4E:A0:DA:1B:0A\t-78\tR02_1B0A");
            Assert.Equal("0C:4E:A0:DA:1B:0A", parsed.Address, "Address");
            Assert.Equal("R02_1B0A", parsed.Name, "Name");
        }

        [Test]
        public static void TryParseRingLine_ReturnerarNullFörVanligaLoggrader()
        {
            Assert.Null(HaaleRingScan.TryParseRingLine("Hittade 12 BLE-enheter:"), "text");
            Assert.Null(HaaleRingScan.TryParseRingLine("  4F:D6:47:EC:DB:7E   -52 dBm"), "scanrad");
            Assert.Null(HaaleRingScan.TryParseRingLine("RING\tinte-en-mac\t-50\tHAALE"), "ogiltig mac");
            Assert.Null(HaaleRingScan.TryParseRingLine(null), "null");
        }

        [Test]
        public static void SelectRings_FiltrerarSorterarPåSignalOchTarBortDubbletter()
        {
            var hits = new List<RingCandidate>
            {
                new RingCandidate { Address = "4F:D6:47:EC:DB:7E", Name = "", Rssi = -40 },
                new RingCandidate { Address = "0C:4E:A0:DA:1B:0A", Name = "R02_1B0A", Rssi = -78 },
                new RingCandidate { Address = "32:32:43:33:BA:05", Name = "HAALE II", Rssi = -52 },
                new RingCandidate { Address = "32:32:43:33:ba:05", Name = "HAALE II", Rssi = -60 },
            };
            var rings = HaaleRingScan.SelectRings(hits);
            Assert.Equal(2, rings.Count, "antal");
            Assert.Equal("32:32:43:33:BA:05", rings[0].Address, "starkast först");
            Assert.Equal(-52, rings[0].Rssi, "bästa RSSI behålls");
            Assert.Equal("0C:4E:A0:DA:1B:0A", rings[1].Address, "svagast sist");
        }

        [Test]
        public static void DisplayText_VisarNamnMacOchSignal()
        {
            var ring = new RingCandidate { Address = "32:32:43:33:BA:05", Name = "HAALE II", Rssi = -52 };
            Assert.Equal("HAALE II  (32:32:43:33:BA:05)  –52 dBm".Replace("–", "-"), HaaleRingScan.DisplayText(ring));
        }
    }
}
