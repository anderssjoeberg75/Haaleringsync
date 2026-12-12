using System;
using System.Linq;

namespace HaaleSync.Tests
{
    /// <summary>
    /// Big data-ramar (0x25/0x27/0x2A) måste vara kompletta och ha giltig CRC-16/MODBUS
    /// innan de tolkas, annars kan halva nätter eller korrupta värden hamna i databasen.
    /// </summary>
    public static class BigFrameValidationTests
    {
        // Verkliga ramar från data/last_raw_dump.json.
        const string TemperatureFrame =
            "BC-25-32-00-7D-60-00-1E-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-A0-9F-9F-9A-99-9C-00-00-00-00-00-00-00-00";
        const string SleepFrame = "BC-27-01-00-BF-40-00";
        const string Spo2Frame =
            "BC-2A-31-00-1F-02-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-61-61-62-62-63-63-00-00-00-00-00-00-00-00";

        static byte[] Hex(string hex)
        {
            return hex.Split('-').Select(x => Convert.ToByte(x, 16)).ToArray();
        }

        [Test]
        public static void AcceptsRealTemperatureFrame()
        {
            int len;
            Assert.True(BigFrameValidator.TryGetPayloadLength(Hex(TemperatureFrame), 0x25, out len), "valid temp");
            Assert.Equal(50, len);
        }

        [Test]
        public static void AcceptsRealSleepFrame()
        {
            int len;
            Assert.True(BigFrameValidator.TryGetPayloadLength(Hex(SleepFrame), 0x27, out len), "valid sleep");
            Assert.Equal(1, len);
        }

        [Test]
        public static void AcceptsRealSpo2Frame()
        {
            int len;
            Assert.True(BigFrameValidator.TryGetPayloadLength(Hex(Spo2Frame), 0x2A, out len), "valid spo2");
            Assert.Equal(49, len);
        }

        [Test]
        public static void RejectsCorruptedCrc()
        {
            byte[] frame = Hex(TemperatureFrame);
            frame[4] = (byte)(frame[4] ^ 0xFF);

            int len;
            Assert.False(BigFrameValidator.TryGetPayloadLength(frame, 0x25, out len), "corrupt crc");
            Assert.Equal(0, len);
        }

        [Test]
        public static void RejectsTruncatedPayload()
        {
            byte[] frame = Hex(TemperatureFrame);
            byte[] truncated = new byte[frame.Length - 5];
            Array.Copy(frame, truncated, truncated.Length);

            int len;
            Assert.False(BigFrameValidator.TryGetPayloadLength(truncated, 0x25, out len), "truncated");
            Assert.Equal(0, len);
        }

        [Test]
        public static void RejectsWrongDataId()
        {
            int len;
            Assert.False(BigFrameValidator.TryGetPayloadLength(Hex(SleepFrame), 0x2A, out len), "wrong id");
            Assert.False(BigFrameValidator.TryGetPayloadLength(Hex(SleepFrame), 0x25, out len), "wrong id 2");
        }

        [Test]
        public static void RejectsNullAndShortFrames()
        {
            int len;
            Assert.False(BigFrameValidator.TryGetPayloadLength(null, 0x25, out len), "null");
            Assert.False(BigFrameValidator.TryGetPayloadLength(new byte[] { 0xBC, 0x25 }, 0x25, out len), "short");
        }

        [Test]
        public static void CrcMatchesProtocolExample()
        {
            // CRC-16/MODBUS över en enda nollbyte är 0x40BF, vilket är den verkliga
            // sömnramens CRC ovan.
            Assert.Equal((ushort)0x40BF, BigFrameValidator.Crc16Modbus(new byte[] { 0x00 }, 0, 1));
        }
    }
}
