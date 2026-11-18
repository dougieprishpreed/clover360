using System;

namespace Unity360.Engine
{
    /// <summary>
    /// SHA-1 and SHA-256 in managed code. System.Security.Cryptography is a PlatformNotSupported stub on
    /// wasi; the patcher (ReplaceHashes) turns game code's SHA1.Create()/new SHA256Managed() into null and
    /// its HashAlgorithm.ComputeHash(byte[]) into these (Rewired hashes its device names at start).
    /// </summary>
    public static class Hashes
    {
        static bool checkedOnce;

        static uint Rol(uint x, int n) => (x << n) | (x >> (32 - n));
        static uint Ror(uint x, int n) => (x >> n) | (x << (32 - n));

        /// <summary>The message padded to whole 64-byte blocks, its bit length big-endian at the end.</summary>
        static byte[] Pad(byte[] data)
        {
            int padded = ((data.Length + 8) / 64 + 1) * 64;
            var msg = new byte[padded];
            Buffer.BlockCopy(data, 0, msg, 0, data.Length);
            msg[data.Length] = 0x80;
            long bits = (long)data.Length * 8;
            for (int i = 0; i < 8; i++) msg[padded - 1 - i] = (byte)(bits >> (8 * i));
            return msg;
        }

        static uint Word(byte[] b, int at) => (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]);

        static byte[] BigEndian(uint[] h)
        {
            var o = new byte[h.Length * 4];
            for (int i = 0; i < h.Length; i++)
            {
                o[i * 4] = (byte)(h[i] >> 24); o[i * 4 + 1] = (byte)(h[i] >> 16);
                o[i * 4 + 2] = (byte)(h[i] >> 8); o[i * 4 + 3] = (byte)h[i];
            }
            return o;
        }

        public static byte[] Sha1(object algorithm, byte[] data)
        {
            if (data == null) throw new ArgumentNullException("buffer");
            var msg = Pad(data);
            var h = new uint[] { 0x67452301, 0xEFCDAB89, 0x98BADCFE, 0x10325476, 0xC3D2E1F0 };
            var w = new uint[80];
            for (int off = 0; off < msg.Length; off += 64)
            {
                for (int i = 0; i < 16; i++) w[i] = Word(msg, off + i * 4);
                for (int i = 16; i < 80; i++) w[i] = Rol(w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1);
                uint a = h[0], b = h[1], c = h[2], d = h[3], e = h[4];
                for (int i = 0; i < 80; i++)
                {
                    uint f, k;
                    if (i < 20) { f = (b & c) | (~b & d); k = 0x5A827999; }
                    else if (i < 40) { f = b ^ c ^ d; k = 0x6ED9EBA1; }
                    else if (i < 60) { f = (b & c) | (b & d) | (c & d); k = 0x8F1BBCDC; }
                    else { f = b ^ c ^ d; k = 0xCA62C1D6; }
                    uint t = Rol(a, 5) + f + e + k + w[i];
                    e = d; d = c; c = Rol(b, 30); b = a; a = t;
                }
                h[0] += a; h[1] += b; h[2] += c; h[3] += d; h[4] += e;
            }
            var r = BigEndian(h);
            SelfCheck();
            return r;
        }

        static readonly uint[] K256 =
        {
            0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
            0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
            0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
            0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
            0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
            0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
            0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
            0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
        };

        public static byte[] Sha256(object algorithm, byte[] data)
        {
            if (data == null) throw new ArgumentNullException("buffer");
            var msg = Pad(data);
            var h = new uint[] { 0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19 };
            var w = new uint[64];
            for (int off = 0; off < msg.Length; off += 64)
            {
                for (int i = 0; i < 16; i++) w[i] = Word(msg, off + i * 4);
                for (int i = 16; i < 64; i++)
                {
                    uint s0 = Ror(w[i - 15], 7) ^ Ror(w[i - 15], 18) ^ (w[i - 15] >> 3);
                    uint s1 = Ror(w[i - 2], 17) ^ Ror(w[i - 2], 19) ^ (w[i - 2] >> 10);
                    w[i] = w[i - 16] + s0 + w[i - 7] + s1;
                }
                uint a = h[0], b = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], hh = h[7];
                for (int i = 0; i < 64; i++)
                {
                    uint S1 = Ror(e, 6) ^ Ror(e, 11) ^ Ror(e, 25);
                    uint ch = (e & f) ^ (~e & g);
                    uint t1 = hh + S1 + ch + K256[i] + w[i];
                    uint S0 = Ror(a, 2) ^ Ror(a, 13) ^ Ror(a, 22);
                    uint maj = (a & b) ^ (a & c) ^ (b & c);
                    uint t2 = S0 + maj;
                    hh = g; g = f; f = e; e = d + t1; d = c; c = b; b = a; a = t1 + t2;
                }
                h[0] += a; h[1] += b; h[2] += c; h[3] += d; h[4] += e; h[5] += f; h[6] += g; h[7] += hh;
            }
            var r = BigEndian(h);
            SelfCheck();
            return r;
        }

        /// <summary>On Windows (the JIT player), once: these against the BCL's, so a slip shows in the log.</summary>
        static void SelfCheck()
        {
            if (checkedOnce || !OperatingSystem.IsWindows()) return;
            checkedOnce = true;
            var probe = new byte[300];
            for (int i = 0; i < probe.Length; i++) probe[i] = (byte)(i * 7 + 3);
            bool ok = true;
            foreach (int len in new[] { 0, 3, 55, 56, 63, 64, 65, 119, 300 })
            {
                var part = new byte[len];
                Array.Copy(probe, part, len);
                ok &= Convert.ToHexString(Sha1(null, part)) == Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(part));
                ok &= Convert.ToHexString(Sha256(null, part)) == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(part));
            }
            Log.Line(ok ? "HASHES self-check ok (SHA-1, SHA-256 match the BCL)" : "HASHES self-check FAILED: managed SHA differs from the BCL");
        }
    }
}
