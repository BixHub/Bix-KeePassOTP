// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using KeePassLib;
using KeePassLib.Security;
using OtpBridge;

partial class Tests
{
    const string LegacyKey = "JBSWY3DPEHPK3PXP";
    static PwEntry LegacyEntry(params string[] fields)
    {
        var e = new PwEntry(true, true);
        for (int i = 0; i < fields.Length; i += 2)
            e.Strings.Set(fields[i], new ProtectedString(true, fields[i + 1]));
        return e;
    }
    static void LegacyTests()
    {
        const string uri = "otpauth://totp/Demo%3Aalex?secret=" + LegacyKey;
        var e = LegacyEntry("otp", uri + "&issuer=Demo&digits=7&period=45&algorithm=SHA256", "Notes", "preserve",
                            "Custom", "preserve");
        var before = e.Strings.Get("otp");
        var got = Legacy.Read(e);
        Check(got != null && got.Format.Length > 0 && got.Fields.SequenceEqual(new[] { "otp" }) &&
                  got.Account.Length == 7 && got.Account.Period == 45 && got.Account.Algorithm == "HMAC-SHA-256" &&
                  got.Account.Key.IsProtected && got.Account.Key.ReadString() == LegacyKey &&
                  got.Account.Name == "alex" && got.Account.Issuer == "Demo",
              "legacy: KeePassXC URI");
        Check(Object.ReferenceEquals(before, e.Strings.Get("otp")) && e.Strings.ReadSafe("Notes") == "preserve" &&
                  e.Strings.ReadSafe("Custom") == "preserve" && e.Strings.UCount == 3 && e.History.UCount == 0,
              "legacy: no writes");

        const string query = "key=" + LegacyKey;
        got = Legacy.Read(LegacyEntry("otp", query));
        Check(got != null && got.Format == "KeeOtp / KeeOtp2" && got.Fields.SequenceEqual(new[] { "otp" }) &&
                  got.Account.Length == 6 && got.Account.Period == 30 && got.Account.Algorithm == "HMAC-SHA-1" &&
                  got.Account.Key.IsProtected && got.Account.Key.ReadString() == LegacyKey,
              "legacy: KeeOtp defaults");
        got = Legacy.Read(LegacyEntry("otp", query + ("&type=Totp&encoding=Base32&size=8&step=300&otpHashMode=" +
                                                      "Sha512")));
        Check(got != null && got.Account.Length == 8 && got.Account.Period == 300 &&
                  got.Account.Algorithm == "HMAC-SHA-512",
              "legacy: KeeOtp2 parameters");
        got = Legacy.Read(LegacyEntry("otp", "size=7&step=5&otpHashMode=SHA256&" + query + "AA%3d%3d%3d%3d%3d%3d"));
        Check(got != null && got.Account.Length == 7 && got.Account.Period == 5 &&
                  got.Account.Algorithm == "HMAC-SHA-256" && got.Account.Key.ReadString() == LegacyKey + "AA======",
              "legacy: KeeOtp parameter order and URL-encoded padding");
        foreach (string bad in new[] { "key=",
                                       "key=A",
                                       "key={S:Seed}",
                                       "type=Totp&step=5",
                                       query + "A",
                                       query + "AB",
                                       query + "AA=",
                                       query + "&",
                                       query + "&size=6&size=6",
                                       query + "&Size=7",
                                       query + "&" + query,
                                       query + "&counter=0",
                                       query + "&type=Hotp",
                                       query + "&type=Steam",
                                       query + "&type=TOTP&encoder=steam",
                                       query + "&encoding=Hex",
                                       query + "&otpHashMode=Sha384",
                                       query + "&algorithm=Sha1",
                                       query + "&step=4",
                                       query + "&step=301",
                                       query + "&size=9",
                                       query + "&size=5",
                                       query + "&step=30&digits=6",
                                       query + "&step=+5",
                                       query + "&step=030",
                                       query + "&step=999999999999999999",
                                       query + "&size=",
                                       query + "&x=1" })
            Check(Legacy.Read(LegacyEntry("otp", bad)) == null, "legacy: reject invalid KeeOtp parameters");

        got = Legacy.Read(LegacyEntry("TOTP Seed", LegacyKey));
        Check(got != null && got.Format == "KeeTrayTOTP" && got.Fields.SequenceEqual(new[] { "TOTP Seed" }) &&
                  got.Account.Period == 30 && got.Account.Length == 6 && got.Account.Algorithm == "HMAC-SHA-1",
              "legacy: KeeTrayTOTP defaults for missing settings only");
        got = Legacy.Read(LegacyEntry("TOTP Seed", "jbsw y3dp ehpk 3pxp", "TOTP Settings", "60;7"));
        Check(got != null && got.Fields.SequenceEqual(new[] { "TOTP Seed", "TOTP Settings" }) &&
                  got.Account.Period == 60 && got.Account.Length == 7 && got.Account.Algorithm == "HMAC-SHA-1" &&
                  got.Account.Key.IsProtected && got.Account.Key.ReadString() == LegacyKey,
              "legacy: KeeTrayTOTP settings");
        foreach (string bad in new[] { "", "30;S", "30;5", "30;6;https://example.invalid", "30;8;SHA256",
                                       "30;{PASSWORD}", "30;06", "303;8", "5", "30;9", "30;;6", "+30;6", "30;6\n",
                                       "30&size=8;6" })
            Check(Legacy.Read(LegacyEntry("TOTP Seed", LegacyKey, "TOTP Settings", bad)) == null,
                  "legacy: reject invalid KeeTrayTOTP settings");
        Check(Legacy.Read(LegacyEntry("TOTP Settings", "30;6")) == null &&
                  Legacy.Read(LegacyEntry("TOTP Seed", "{S:Secret}")) == null &&
                  Legacy.Read(LegacyEntry("TOTP Seed", LegacyKey, "otp", query)) == null &&
                  Legacy.Read(LegacyEntry("TOTP Seed", LegacyKey, "TimeOtp-Length", "6")) == null &&
                  Legacy.Read(LegacyEntry("TOTP Seed", LegacyKey, "TOTP Algorithm", "SHA1")) == null,
              "legacy: reject partial, dynamic, mixed, and extended Tray fields");

        e = LegacyEntry("otp", "otpauth://totp/?secret=" + LegacyKey + "&issuer=Demo");
        e.CustomData.Set("KeePassOTP.ShowInTray", "True");
        got = Legacy.Read(e);
        Check(got != null && got.Account.Issuer == "Demo" && got.Fields.SequenceEqual(new[] { "otp" }) &&
                  e.CustomData.Get("KeePassOTP.ShowInTray") == "True",
              "legacy: leave known tray preference intact");
        e.CustomData.Set("KeePassOTP.ShowInTray", "other");
        Check(Legacy.Read(e) == null, "legacy: invalid tray preference");

        got = Legacy.Read(
            LegacyEntry("otp", "otpauth://totp/My%20Service:alex%40example.invalid?secret=" + LegacyKey +
                                   "AA%3D%3D%3D%3D%3D%3D&period=5&digits=8&issuer=My%20Service&algorithm=SHA512"));
        Check(got != null && got.Account.Algorithm == "HMAC-SHA-512" && got.Account.Period == 5 &&
                  got.Account.Length == 8 && got.Account.Name == "alex@example.invalid" &&
                  got.Account.Issuer == "My Service" && got.Account.Key.ReadString() == LegacyKey + "AA======",
              "legacy: KeePassXC escaped URI components");
        foreach (string prefix in new[] { "otpauth://totp?", "otpauth://totp/?" })
        {
            got = Legacy.Read(LegacyEntry("otp", prefix + "secret=" + LegacyKey));
            Check(got != null && got.Account.Name == "" && got.Account.Issuer == "" && got.Account.Length == 6 &&
                      got.Account.Period == 30 && got.Account.Algorithm == "HMAC-SHA-1" &&
                      got.Fields.SequenceEqual(new[] { "otp" }),
                  "legacy: label-free KeePassOTP URI defaults");
        }
        Check(Legacy.Read(null) == null && Legacy.Read(LegacyEntry()) == null &&
                  Legacy.Read(LegacyEntry("OTP", uri)) == null && Legacy.Read(LegacyEntry("Other", uri)) == null,
              "legacy: only explicit field names");
        foreach (string key in new[] { "TimeOtp-Secret-Base32", "TIMEOTP-Period", "HmacOtp-Counter", "2FA",
                                       "TOTP Settings", "otp2", "MFA", "TOTP Seed", "KeePassOTP.TimeCorrection" })
            Check(Legacy.Read(LegacyEntry("otp", uri, key, "")) == null, "legacy: reject mixed fields");
        foreach (string key in new[] { "KeePassOTP.DB", "KeePassOTP.TimeCorrection", "KeePassOTP.RecoveryCodes",
                                       "TOTP" })
        {
            e = LegacyEntry("otp", uri);
            e.CustomData.Set(key, "true");
            Check(Legacy.Read(e) == null, "legacy: reject plugin sidecars");
        }
        foreach (string bad in new[] { "otpauth://totp//x?secret=" + LegacyKey,
                                       "otpauth://totp/HOTP:alex?secret=" + LegacyKey,
                                       "otpauth://totp/../x?secret=" + LegacyKey,
                                       "otpauth://totp/x?secret=" + LegacyKey + "&issuer=Demo;encoder=steam",
                                       "otpauth://totp/x?secret=" + LegacyKey +
                                           "&issuer=Demo&algorithm=SHA1&digits=6&period=030",
                                       "",
                                       LegacyKey,
                                       "{REF:P@T:Example}",
                                       "otpauth://hotp/x?secret=" + LegacyKey,
                                       "otpauth://totp/Steam:x?secret=" + LegacyKey,
                                       "otpauth://totp/x?secret=" + LegacyKey + "&issuer=Steam",
                                       "otpauth://totp/%7BREF%7D?secret=" + LegacyKey,
                                       "otpauth://totp/%FF?secret=" + LegacyKey,
                                       "otpauth://totp/%257BREF%257D?secret=" + LegacyKey,
                                       "otpauth://totp/x?secret=" + new string('A', 5000),
                                       "otpauth://totp/x?secret=invalid!",
                                       "otpauth://totp/x?secret={PASSWORD}",
                                       "otpauth://totp/x?SECRET=" + LegacyKey,
                                       uri + "&counter=0",
                                       uri + "&encoder=steam",
                                       uri + "&secret=" + LegacyKey,
                                       uri + "&issuer=other",
                                       uri + "&algorithm=MD5",
                                       uri + "&digits=5",
                                       uri + "&period=301",
                                       uri + "&period=5&period=5",
                                       uri + "&type=totp",
                                       uri + "&unknown=x",
                                       uri + "#x",
                                       uri + "&digits=6\n",
                                       uri + "&" })
            Check(Legacy.Read(LegacyEntry("otp", bad)) == null, "legacy: reject malformed or ambiguous URI");
    }
}
