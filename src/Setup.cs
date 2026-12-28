// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using KeePassLib.Security;
namespace OtpBridge
{
internal static partial class Decoder
{
    const string SetupPrefix = "otpauth://totp/";
    static void CheckSetup(bool ok)
    {
        Refusal.Require(
            ok, I18n.T("Einrichtungs-QR nicht unterstützt. Erwartet: TOTP, 5–300 Sekunden, 6 bis 8 Stellen.",
                       "Unsupported setup QR code. Expected TOTP with a 5–300 second period and 6 to 8 digits."));
    }
    static string Component(string raw)
    {
        for (int i = 0; i < raw.Length; i++)
            if (raw[i] == '%')
            {
                CheckSetup(i + 2 < raw.Length && Uri.IsHexDigit(raw[i + 1]) && Uri.IsHexDigit(raw[i + 2]));
                i += 2;
            }
        string s = Uri.UnescapeDataString(raw);
        CheckSetup(s.Length <= 512 &&
                   !s.Any(ch => Char.IsControl(ch) || ch == '{' || ch == '}' || ch == '\uFFFD' ||
                                Char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ||
                                Char.IsSeparator(ch) && ch != ' '));
        return s;
    }
    internal static ProtectedString SetupKey(string encoded)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        int len = encoded.TrimEnd('=').Length;
        int rem = len % 8;
        CheckSetup(len >= 16 && len <= 410 && (rem == 0 || rem == 2 || rem == 4 || rem == 5 || rem == 7) &&
                   (len == encoded.Length || encoded.Length == ((len + 7) / 8) * 8));
        var bytes = new byte[len * 5 / 8];
        try
        {
            int acc = 0, bits = 0, j = 0;
            for (int i = 0; i < len; i++)
            {
                CheckSetup(encoded[i] < 128);
                int next = alphabet.IndexOf(Char.ToUpperInvariant(encoded[i]));
                CheckSetup(next >= 0);
                acc = (acc << 5) | next;
                bits += 5;
                if (bits >= 8)
                {
                    bits -= 8;
                    bytes[j++] = (byte)(acc >> bits);
                    acc &= (1 << bits) - 1;
                }
            }
            CheckSetup(acc == 0 && j == bytes.Length);
            return Base32(bytes);
        }
        finally
        {
            Array.Clear(bytes, 0, bytes.Length);
        }
    }
    static Page Setup(string uri)
    {
        int q = uri.IndexOf('?');
        CheckSetup(q > SetupPrefix.Length && uri.IndexOf('#') < 0 && uri.Length <= 4096);
        string label = Component(uri.Substring(SetupPrefix.Length, q - SetupPrefix.Length)).Trim();
        int colon = label.IndexOf(':');
        string issuer = colon < 0 ? "" : label.Substring(0, colon).Trim();
        var a = new Account { Issuer = issuer, Name = label.Substring(colon + 1).Trim(), Length = 6,
                              Algorithm = "HMAC-SHA-1" };
        CheckSetup(colon != 0 && a.Name.Length > 0 && a.Name.Length <= 200 && issuer.Length <= 200);
        var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string secret = null;
        foreach (string part in uri.Substring(q + 1).Split('&'))
        {
            int sep = part.IndexOf('=');
            CheckSetup(sep > 0);
            string key = part.Substring(0, sep).ToLowerInvariant();
            CheckSetup(fields.Add(key));
            string val = Component(part.Substring(sep + 1));
            switch (key)
            {
            case "issuer":
                val = val.Trim();
                CheckSetup(val.Length > 0 && val.Length <= 200 &&
                           (issuer.Length == 0 || String.Equals(issuer, val, StringComparison.OrdinalIgnoreCase)));
                a.Issuer = val;
                break;
            case "secret":
                secret = val;
                break;
            case "period":
                CheckSetup(Int32.TryParse(val, System.Globalization.NumberStyles.None,
                                          System.Globalization.CultureInfo.InvariantCulture, out a.Period) &&
                           a.Period >= 5 && a.Period <= 300);
                break;
            case "digits":
                CheckSetup(val == "6" || val == "7" || val == "8");
                a.Length = val[0] - '0';
                break;
            case "algorithm":
                string alg = val.ToUpperInvariant();
                CheckSetup(alg == "SHA1" || alg == "SHA256" || alg == "SHA512");
                a.Algorithm = "HMAC-SHA-" + alg.Substring(3);
                break;
            default:
                CheckSetup(false);
                break;
            }
        }
        CheckSetup(secret != null);
        a.Key = SetupKey(secret);
        var page = new Page { Version = 3, Total = 1, Index = 0 };
        page.Accounts.Add(a);
        return page;
    }
}
}