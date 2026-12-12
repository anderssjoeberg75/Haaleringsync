using System;
using System.Collections.Generic;
using HaaleSync.Gui;

namespace HaaleSync.Tests
{
    public static class RingSelectionTests
    {
        static RingCandidate Ring(string name, string mac, short rssi)
        {
            return new RingCandidate { Name = name, MacAddress = mac, Rssi = rssi };
        }

        [Test]
        public static void RecognisesHaaleRingNames()
        {
            Assert.True(RingSelection.IsHaaleRing("HAALE II"));
            Assert.True(RingSelection.IsHaaleRing("haale ii"));
            Assert.True(RingSelection.IsHaaleRing("R02"));
            Assert.True(RingSelection.IsHaaleRing("My R06 ring"));
            Assert.True(RingSelection.IsHaaleRing("R09-A"));
            Assert.False(RingSelection.IsHaaleRing("Garmin Forerunner"));
            Assert.False(RingSelection.IsHaaleRing(""));
            Assert.False(RingSelection.IsHaaleRing(null));
        }

        [Test]
        public static void FilterKeepsOnlyHaaleRings()
        {
            var rings = RingSelection.FilterHaaleRings(new List<RingCandidate>
            {
                Ring("HAALE II", "AA:BB:CC:DD:EE:01", -40),
                Ring("Garmin", "AA:BB:CC:DD:EE:02", -30),
                Ring("R06", "AA:BB:CC:DD:EE:03", -60),
                null,
            });

            Assert.Equal(2, rings.Count);
            Assert.Equal("AA:BB:CC:DD:EE:01", rings[0].MacAddress);
            Assert.Equal("AA:BB:CC:DD:EE:03", rings[1].MacAddress);
        }

        [Test]
        public static void FilterSortsStrongestSignalFirst()
        {
            var rings = RingSelection.FilterHaaleRings(new List<RingCandidate>
            {
                Ring("HAALE II", "AA:BB:CC:DD:EE:01", -80),
                Ring("HAALE II", "AA:BB:CC:DD:EE:02", -35),
                Ring("HAALE II", "AA:BB:CC:DD:EE:03", -55),
            });

            Assert.Equal("AA:BB:CC:DD:EE:02", rings[0].MacAddress);
            Assert.Equal("AA:BB:CC:DD:EE:03", rings[1].MacAddress);
            Assert.Equal("AA:BB:CC:DD:EE:01", rings[2].MacAddress);
        }

        [Test]
        public static void FilterRemovesDuplicatesKeepingStrongestDuplicate()
        {
            var rings = RingSelection.FilterHaaleRings(new List<RingCandidate>
            {
                Ring("HAALE II", "AA:BB:CC:DD:EE:01", -80),
                Ring("HAALE II", "aa:bb:cc:dd:ee:01", -40),
            });

            Assert.Equal(1, rings.Count);
            Assert.Equal((short)-40, rings[0].Rssi);
        }

        [Test]
        public static void DisplayTextShowsNameMacAndSignal()
        {
            string text = Ring("HAALE II", "32:32:43:33:BA:05", -47).DisplayText;

            Assert.Contains("HAALE II", text);
            Assert.Contains("32:32:43:33:BA:05", text);
            Assert.Contains("-47 dBm", text);
        }

        [Test]
        public static void SelectedRingRoundTrips()
        {
            string dir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "haale-ring-" + Guid.NewGuid().ToString("N"));

            try
            {
                System.IO.Directory.CreateDirectory(dir);

                Assert.Null(RingSelection.GetSelectedRing(dir), "before save");
                RingSelection.SaveSelectedRing(dir, "  32:32:43:33:BA:05 \r\n");
                Assert.Equal("32:32:43:33:BA:05", RingSelection.GetSelectedRing(dir));
            }
            finally
            {
                try { System.IO.Directory.Delete(dir, true); }
                catch { }
            }
        }

        [Test]
        public static void SavingEmptyMacIsRejected()
        {
            bool threw = false;

            try { RingSelection.SaveSelectedRing(System.IO.Path.GetTempPath(), "  "); }
            catch (ArgumentException) { threw = true; }

            Assert.True(threw);
        }

        [Test]
        public static void ParsesValidMacAddresses()
        {
            ulong address;
            Assert.True(RingSelection.TryParseMac("32:32:43:33:BA:05", out address), "colon");
            Assert.Equal((ulong)0x32324333BA05, address);
            Assert.True(RingSelection.TryParseMac("32324333BA05", out address), "no separators");
            Assert.Equal((ulong)0x32324333BA05, address);
            Assert.True(RingSelection.TryParseMac("aa-bb-cc-dd-ee-01", out address), "dashes");
            Assert.Equal((ulong)0xAABBCCDDEE01, address);
            Assert.True(RingSelection.TryParseMac(" 32:32:43:33:BA:05 \r\n", out address), "trimmed");
        }

        [Test]
        public static void RejectsInvalidMacAddresses()
        {
            ulong address;
            Assert.False(RingSelection.TryParseMac("inte-en-adress", out address), "text");
            Assert.False(RingSelection.TryParseMac("32:32:43:33:BA", out address), "too short");
            Assert.False(RingSelection.TryParseMac("32:32:43:33:BA:05:99", out address), "too long");
            Assert.False(RingSelection.TryParseMac("", out address), "empty");
            Assert.False(RingSelection.TryParseMac(null, out address), "null");
        }

        [Test]
        public static void FilterKeepsRingsWithHaaleServiceEvenWithoutName()
        {
            var ring = Ring("", "AA:BB:CC:DD:EE:04", -70);
            ring.ServiceUuids.Add("6e40fff0-b5a3-f393-e0a9-e50e24dcca9e");

            var rings = RingSelection.FilterHaaleRings(new List<RingCandidate>
            {
                ring,
                Ring("Garmin", "AA:BB:CC:DD:EE:05", -30),
            });

            Assert.Equal(1, rings.Count, "service uuid");
            Assert.Equal("AA:BB:CC:DD:EE:04", rings[0].MacAddress);
        }

        [Test]
        public static void FilterKeepsTheSavedRingEvenWithoutHaaleName()
        {
            var rings = RingSelection.FilterHaaleRings(new List<RingCandidate>
            {
                Ring("R02-abc", "AA:BB:CC:DD:EE:06", -70),
                Ring("Garmin", "AA:BB:CC:DD:EE:07", -30),
            }, "AA:BB:CC:DD:EE:06");

            Assert.Equal(1, rings.Count, "saved mac");
            Assert.Equal("AA:BB:CC:DD:EE:06", rings[0].MacAddress);
        }

        [Test]
        public static void ClearingSelectedRingRemovesTheFile()
        {
            string dir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "haale-ring-" + Guid.NewGuid().ToString("N"));

            try
            {
                System.IO.Directory.CreateDirectory(dir);
                RingSelection.SaveSelectedRing(dir, "32:32:43:33:BA:05");

                Assert.True(RingSelection.ClearSelectedRing(dir), "cleared");
                Assert.Null(RingSelection.GetSelectedRing(dir), "gone");
                Assert.False(RingSelection.ClearSelectedRing(dir), "nothing left to clear");
            }
            finally
            {
                try { System.IO.Directory.Delete(dir, true); }
                catch { }
            }
        }
    }
}
