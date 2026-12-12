using System;

namespace HaaleSync
{
    /// <summary>
    /// Validerar stora BLE-ramar innan de tolkas. Ramformatet är
    /// <c>BC &lt;dataId&gt; &lt;payloadLength LE2&gt; &lt;crc16/modbus LE2&gt; &lt;payload&gt;</c>.
    /// En ofullständig ram eller en ram med fel CRC ska aldrig bli mätvärden.
    /// </summary>
    public static class BigFrameValidator
    {
        public const int HeaderLength = 6;

        /// <summary>CRC-16/MODBUS, samma algoritm som ringen använder i båda riktningarna.</summary>
        public static ushort Crc16Modbus(byte[] data, int offset, int length)
        {
            if (data == null || offset < 0 || length < 0 || offset + length > data.Length)
                return 0;

            ushort crc = 0xFFFF;
            for (int i = offset; i < offset + length; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 1) != 0)
                        crc = (ushort)((crc >> 1) ^ 0xA001);
                    else
                        crc >>= 1;
                }
            }
            return crc;
        }

        /// <summary>
        /// Kontrollerar magic byte, data-id, att hela payloaden finns med och att CRC stämmer.
        /// Returnerar payloadens längd när ramen är giltig.
        /// </summary>
        public static bool TryGetPayloadLength(byte[] frame, byte expectedDataId, out int payloadLength)
        {
            payloadLength = 0;
            if (frame == null || frame.Length < HeaderLength)
                return false;
            if (frame[0] != 0xBC || frame[1] != expectedDataId)
                return false;

            int length = frame[2] | (frame[3] << 8);
            if (frame.Length < HeaderLength + length)
                return false;

            ushort stored = (ushort)(frame[4] | (frame[5] << 8));
            ushort computed = Crc16Modbus(frame, HeaderLength, length);
            if (stored != computed)
                return false;

            payloadLength = length;
            return true;
        }
    }
}
