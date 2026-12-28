// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using KeePassLib;
using KeePassLib.Security;

namespace OtpBridge
{
internal sealed class Legacy
{
    internal readonly Account Account;
    internal readonly string Format;
    internal readonly string[] Fields;

    Legacy(Account account, string format, params string[] fields)
    {
        Account = account;
        Format = format;
        Fields = fields;
    }

    // ReadString would leave the original ProtectedString backed by plaintext.
    internal static string Value(ProtectedString field, int limit)
    {
        Refusal.Require(field.Length > 0 && field.Length <= limit);
        var chars = field.ReadChars();
        try
        {
            return new string(chars);
        }
        finally
        {
            Array.Clear(chars, 0, chars.Length);
        }
    }

    internal static Legacy Read(PwEntry entry)
    {
        if (entry == null)
            return null;
        ProtectedString otp = null, seed = null, settings = null;
        foreach (var pair in entry.Strings)
        {
            if (pair.Key == "otp")
                otp = pair.Value;
            else if (pair.Key == "TOTP Seed")
                seed = pair.Value;
            else if (pair.Key == "TOTP Settings")
                settings = pair.Value;
            else if (Vault.IsOtpField(pair.Key))
                return null;
        }
        if (otp != null && (seed != null || settings != null))
            return null;
        if (otp == null && seed == null)
            return null;
        if (Vault.HasSidecar(entry))
            return null;
        bool trayPreference = entry.CustomData.Get("KeePassOTP.ShowInTray") != null;
        try
        {
            if (seed != null)
                return trayPreference ? null : FromTray(seed, settings);
            string value = Value(otp, 4096);
            if (value.StartsWith("otpauth://totp", StringComparison.OrdinalIgnoreCase))
                return FromUri(value);
            return trayPreference ? null : FromKeeOtp(value);
        }
        catch (Refusal)
        {
            return null;
        }
    }

    // KeeOtp / KeeOtp2 compatibility mode: exactly one key; no counters,
    // encoders or alternate secret encodings. Only Base32 padding may be escaped.
    static Legacy FromKeeOtp(string value)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string key = null, step = "30", size = "6", hash = "SHA1";
        foreach (string part in value.Split('&'))
        {
            int sep = part.IndexOf('=');
            if (sep <= 0 || sep == part.Length - 1)
                return null;
            string name = part.Substring(0, sep), val = part.Substring(sep + 1);
            if (!seen.Add(name))
                return null;
            switch (name)
            {
            case "key":
                key = val.Replace("%3d", "=").Replace("%3D", "=");
                break;
            case "step":
                step = val;
                break;
            case "size":
                size = val;
                break;
            case "otpHashMode":
                hash = val.ToUpperInvariant();
                break;
            case "type":
                if (!String.Equals(val, "Totp", StringComparison.OrdinalIgnoreCase))
                    return null;
                break;
            case "encoding":
                if (!String.Equals(val, "Base32", StringComparison.OrdinalIgnoreCase))
                    return null;
                break;
            default:
                return null;
            }
        }
        return new Legacy(Parameters(key, step, size, hash), "KeeOtp / KeeOtp2", "otp");
    }

    // KeeTrayTOTP defaults apply only when the settings field is absent.
    // A third component would require external time correction; never request it.
    static Legacy FromTray(ProtectedString seed, ProtectedString settings)
    {
        string key = Value(seed, 1024).Replace(" ", "");
        if (settings == null)
            return new Legacy(Parameters(key, "30", "6", "SHA1"), "KeeTrayTOTP", "TOTP Seed");
        var parts = Value(settings, 5).Split(';');
        if (parts.Length != 2)
            return null;
        return new Legacy(Parameters(key, parts[0], parts[1], "SHA1"), "KeeTrayTOTP", "TOTP Seed", "TOTP Settings");
    }

    static Account Parameters(string key, string step, string size, string hash)
    {
        Refusal.Require(key != null && (hash == "SHA1" || hash == "SHA256" || hash == "SHA512"));
        Refusal.Require(size == "6" || size == "7" || size == "8");
        Refusal.Require(step.Length > 0 && step.Length <= 3 && step[0] != '0' && step.All(c => c >= '0' && c <= '9'));
        int period = Int32.Parse(step, System.Globalization.CultureInfo.InvariantCulture);
        Refusal.Require(period >= 5 && period <= 300);
        return new Account { Name = "",
                             Issuer = "",
                             Key = Decoder.SetupKey(key),
                             Period = period,
                             Length = size[0] - '0',
                             Algorithm = "HMAC-SHA-" + hash.Substring(3) };
    }

    // KeePassXC and KeePassOTP share the same 'otp' URI field. KeePassOTP also
    // permits no label, with or without the slash. Never invent a login in that case.
    static Legacy FromUri(string value)
    {
        const string prefix = "otpauth://totp";
        int q = value.IndexOf('?');
        if (q < prefix.Length || value.LastIndexOf('?') != q || value.Contains(";") || value.Contains("\\"))
            return null;
        if (q > prefix.Length && value[prefix.Length] != '/')
            return null;
        bool noLabel = q <= prefix.Length + 1;
        if (!noLabel && value.IndexOf('/', prefix.Length + 1, q - prefix.Length - 1) >= 0)
            return null;
        // KeePassXC uses case-sensitive query names. A capitalized setting may
        // otherwise be silently ignored there and change meaning on migration.
        foreach (string part in value.Substring(q + 1).Split('&'))
        {
            int sep = part.IndexOf('=');
            if (sep <= 0 || sep == part.Length - 1)
                return null;
            switch (part.Substring(0, sep))
            {
            case "secret":
            case "issuer":
                break;
            case "period":
            case "digits":
                if (part[sep + 1] == '0' || part.Skip(sep + 1).Any(c => c < '0' || c > '9'))
                    return null;
                break;
            case "algorithm":
                break;
            default:
                return null;
            }
        }
        if (noLabel)
            value = prefix + "/_" + value.Substring(q);
        var account = Decoder.Parse(value).Accounts[0];
        if (noLabel)
            account.Name = "";
        // Reject failed UTF-8 percent decoding, double escapes and Steam labels.
        if (UnsafeLabel(account.Issuer) || UnsafeLabel(account.Name))
            return null;
        return new Legacy(account, "KeePassXC / KeePassOTP", "otp");
    }
    static bool UnsafeLabel(string label)
    {
        return label.Contains("%") || label.StartsWith("Steam", StringComparison.OrdinalIgnoreCase) ||
               label.StartsWith("HOTP", StringComparison.OrdinalIgnoreCase);
    }
}
}
