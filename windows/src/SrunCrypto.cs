using System;
using System.Security.Cryptography;
using System.Text;

namespace INenuPortable
{
    public static class SrunCrypto
    {
        public const string CustomBase64Alpha = "LVoJPiCN2R8G90yg+hmFHuacZ1OWMnrsSTXkYpUq/3dlbfKwv6xztjI7DeBE45QA";
        public const string EncVersion = "srun_bx1";
        public const int N = 200;
        public const int Type = 1;

        public static string HmacMd5Hex(string password, string token)
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(token ?? "");
            byte[] msgBytes = Encoding.UTF8.GetBytes(password ?? "");
            using (var hmac = new HMACMD5(keyBytes))
            {
                return BytesToLowerHex(hmac.ComputeHash(msgBytes));
            }
        }

        public static string Sha1Hex(string input)
        {
            byte[] data = Encoding.UTF8.GetBytes(input ?? "");
            using (var sha1 = SHA1.Create())
            {
                return BytesToLowerHex(sha1.ComputeHash(data));
            }
        }

        public static byte[] XEncode(string str, string key)
        {
            if (string.IsNullOrEmpty(str)) return new byte[0];

            uint[] v = StringToUInt32Array(str, true);
            uint[] k = StringToUInt32Array(key ?? "", false);
            if (k.Length < 4) Array.Resize(ref k, 4);

            int n = v.Length - 1;
            uint z = v[n];
            uint y = v[0];
            const uint c = 0x86014019u | 0x183639A0u;
            int q = 6 + 52 / (n + 1);
            uint d = 0;

            unchecked
            {
                while (q-- > 0)
                {
                    d = d + c;
                    uint e = (d >> 2) & 3u;
                    int p;
                    for (p = 0; p < n; p++)
                    {
                        y = v[p + 1];
                        uint m = (z >> 5) ^ (y << 2);
                        m += ((y >> 3) ^ (z << 4)) ^ (d ^ y);
                        m += k[((uint)p & 3u) ^ e] ^ z;
                        z = v[p] = v[p] + m;
                    }

                    y = v[0];
                    uint mLast = (z >> 5) ^ (y << 2);
                    mLast += ((y >> 3) ^ (z << 4)) ^ (d ^ y);
                    mLast += k[((uint)p & 3u) ^ e] ^ z;
                    z = v[n] = v[n] + mLast;
                }
            }

            byte[] output = new byte[v.Length * 4];
            for (int i = 0; i < v.Length; i++)
            {
                uint word = v[i];
                output[i * 4 + 0] = (byte)(word & 0xFFu);
                output[i * 4 + 1] = (byte)((word >> 8) & 0xFFu);
                output[i * 4 + 2] = (byte)((word >> 16) & 0xFFu);
                output[i * 4 + 3] = (byte)((word >> 24) & 0xFFu);
            }
            return output;
        }

        private static uint[] StringToUInt32Array(string a, bool includeLength)
        {
            int len = a.Length;
            int wordCount = (len + 3) / 4;
            uint[] v = new uint[includeLength ? wordCount + 1 : wordCount];

            for (int i = 0; i < len; i += 4)
            {
                uint w = (uint)(a[i] & 0xFF);
                if (i + 1 < len) w |= (uint)(a[i + 1] & 0xFF) << 8;
                if (i + 2 < len) w |= (uint)(a[i + 2] & 0xFF) << 16;
                if (i + 3 < len) w |= (uint)(a[i + 3] & 0xFF) << 24;
                v[i >> 2] = w;
            }

            if (includeLength) v[v.Length - 1] = (uint)len;
            return v;
        }

        public static string CustomBase64Encode(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            const char pad = '=';
            int len = data.Length;
            int imax = len - (len % 3);
            var sb = new StringBuilder((len + 2) / 3 * 4);

            for (int i = 0; i < imax; i += 3)
            {
                int b10 = (data[i] << 16) | (data[i + 1] << 8) | data[i + 2];
                sb.Append(CustomBase64Alpha[(b10 >> 18) & 63]);
                sb.Append(CustomBase64Alpha[(b10 >> 12) & 63]);
                sb.Append(CustomBase64Alpha[(b10 >> 6) & 63]);
                sb.Append(CustomBase64Alpha[b10 & 63]);
            }

            int rem = len - imax;
            if (rem == 1)
            {
                int b10 = data[imax] << 16;
                sb.Append(CustomBase64Alpha[(b10 >> 18) & 63]);
                sb.Append(CustomBase64Alpha[(b10 >> 12) & 63]);
                sb.Append(pad);
                sb.Append(pad);
            }
            else if (rem == 2)
            {
                int b10 = (data[imax] << 16) | (data[imax + 1] << 8);
                sb.Append(CustomBase64Alpha[(b10 >> 18) & 63]);
                sb.Append(CustomBase64Alpha[(b10 >> 12) & 63]);
                sb.Append(CustomBase64Alpha[(b10 >> 6) & 63]);
                sb.Append(pad);
            }
            return sb.ToString();
        }

        public static string BuildInfoJson(string username, string password, string ip, string acId)
        {
            var sb = new StringBuilder();
            sb.Append("{\"username\":");
            AppendJsonString(sb, username ?? "");
            sb.Append(",\"password\":");
            AppendJsonString(sb, password ?? "");
            sb.Append(",\"ip\":");
            AppendJsonString(sb, ip ?? "");
            sb.Append(",\"acid\":");
            AppendJsonString(sb, acId ?? "4");
            sb.Append(",\"enc_ver\":");
            AppendJsonString(sb, EncVersion);
            sb.Append("}");
            return sb.ToString();
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            foreach (char ch in value)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20) sb.AppendFormat("\\u{0:x4}", (int)ch);
                        else sb.Append(ch);
                        break;
                }
            }
            sb.Append('"');
        }

        public static string EncodeUserInfo(string username, string password, string ip, string acId, string token)
        {
            string json = BuildInfoJson(username, password, ip, acId);
            return "{SRBX1}" + CustomBase64Encode(XEncode(json, token));
        }

        public static string BuildChecksum(string token, string username, string hmd5, string acId, string ip, string info)
        {
            string chkstr =
                token + username +
                token + hmd5 +
                token + acId +
                token + ip +
                token + N.ToString() +
                token + Type.ToString() +
                token + info;
            return Sha1Hex(chkstr);
        }

        private static string BytesToLowerHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
            return sb.ToString();
        }
    }
}
