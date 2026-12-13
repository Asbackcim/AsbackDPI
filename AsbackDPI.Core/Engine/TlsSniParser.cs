using System;
using System.Text;

namespace AsbackDPI.Core.Engine
{
    public class TlsSniParser
    {
        public class SniParseResult
        {
            public bool IsTlsHandshake { get; set; }
            public string? ServerName { get; set; }
            public int SniHostOffset { get; set; }
            public int SniHostLength { get; set; }
            public int RecommendedSplitOffset { get; set; }
        }

        public static SniParseResult Parse(byte[] buffer, int length)
        {
            var result = new SniParseResult();

            // En az TLS Record Header (5 byte) + Handshake Header (4 byte) olmalı
            if (length < 9) return result;

            // TLS Handshake kontrolü (0x16 = Handshake, 0x03 = SSL/TLS Major)
            if (buffer[0] != 0x16 || buffer[1] != 0x03) return result;

            result.IsTlsHandshake = true;

            int recordLength = (buffer[3] << 8) | buffer[4];
            if (buffer[5] != 0x01) return result; // 0x01 = Client Hello

            int pos = 5 + 4; // Record Header + Handshake Header
            if (pos + 34 > length) return result; // Version(2) + Random(32)

            pos += 34; // Session ID uzunluğuna git
            if (pos >= length) return result;
            int sessionIdLen = buffer[pos++];
            pos += sessionIdLen;

            if (pos + 2 > length) return result;
            int cipherSuitesLen = (buffer[pos] << 8) | buffer[pos + 1];
            pos += 2 + cipherSuitesLen;

            if (pos >= length) return result;
            int compressionMethodsLen = buffer[pos++];
            pos += compressionMethodsLen;

            if (pos + 2 > length) return result;
            int extensionsLen = (buffer[pos] << 8) | buffer[pos + 1];
            pos += 2;

            int extensionsEnd = Math.Min(pos + extensionsLen, length);

            while (pos + 4 <= extensionsEnd)
            {
                int extType = (buffer[pos] << 8) | buffer[pos + 1];
                int extLen = (buffer[pos + 2] << 8) | buffer[pos + 3];
                pos += 4;

                if (extType == 0x0000) // 0x0000 = server_name (SNI)
                {
                    if (pos + 5 <= extensionsEnd)
                    {
                        // Server Name List Length (2 byte) + Name Type (1 byte: 0x00=host_name) + Host Name Length (2 byte)
                        int nameType = buffer[pos + 2];
                        int hostNameLen = (buffer[pos + 3] << 8) | buffer[pos + 4];
                        int hostOffset = pos + 5;

                        if (nameType == 0 && hostOffset + hostNameLen <= length)
                        {
                            result.ServerName = Encoding.ASCII.GetString(buffer, hostOffset, hostNameLen);
                            result.SniHostOffset = hostOffset;
                            result.SniHostLength = hostNameLen;

                            // SNI'ın 2. veya 3. baytından bölmek DPI filtrelerini kesin olarak atlatır
                            result.RecommendedSplitOffset = hostOffset + Math.Min(2, hostNameLen / 2);
                            return result;
                        }
                    }
                }

                pos += extLen;
            }

            return result;
        }
    }
}

