// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using KeePassLib;
using KeePassLib.Security;
using KeePass.Util.Spr;
using KeePass.App;
namespace OtpBridge
{
internal static class Live
{
    const string Key = "TimeOtp-Secret-Base32";
    internal static bool Belongs(PwDatabase db, PwEntry e)
    {
        if (db == null || !db.IsOpen || e == null || e.ParentGroup == null || db.RootGroup == null)
            return false;
        var parent = e.ParentGroup;
        for (var g = parent; g != null; g = g.ParentGroup)
        {
            if (g.IsVirtual || g.Uuid.Equals(db.RecycleBinUuid) || g.Uuid.Equals(db.EntryTemplatesGroup))
                return false;
            if (g == db.RootGroup)
                return parent.FindEntry(e.Uuid, false) == e;
        }
        return false;
    }
    // Check object identity, not text equality: replacing even a protected field disarms a pending action.
    internal static Func<bool> Unchanged(PwEntry e)
    {
        var parent = e.ParentGroup;
        var modified = e.LastModificationTime;
        var fields = e.Strings;
        var snapshot = fields.ToArray();
        return () => parent == e.ParentGroup && modified == e.LastModificationTime && e.Strings == fields &&
                     snapshot.Length == fields.UCount &&
                     snapshot.All(f => Object.ReferenceEquals(f.Value, fields.Get(f.Key)));
    }
    internal static bool Has(PwEntry e)
    {
        return e != null && e.Strings.Exists(Key);
    }
    static string Read(PwEntry e, string field, string fallback)
    {
        string name = "TimeOtp-" + field;
        return e.Strings.Exists(name) ? e.Strings.ReadSafe(name) : fallback;
    }
    // ProtectedString is immutable. Cache only the validation result, never the clear key.
    sealed class KeyCheck
    {
        internal readonly bool Valid;
        internal KeyCheck(ProtectedString key)
        {
            try
            {
                Decoder.SetupKey(Legacy.Value(key, 416));
                Valid = true;
            }
            catch (Refusal)
            {
            }
        }
    }
    static readonly ConditionalWeakTable<ProtectedString, KeyCheck> checks =
        new ConditionalWeakTable<ProtectedString, KeyCheck>();
    internal static int Period(PwEntry e)
    {
        if (e == null || !e.Strings.Exists("TimeOtp-Period"))
            return 30;
        var value = Read(e, "Period", "");
        int n;
        return value.Length <= 3 && Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) &&
                       n >= 5 && n <= 300 && n.ToString(CultureInfo.InvariantCulture) == value
                   ? n
                   : 0;
    }
    internal static bool Supported(PwEntry e)
    {
        if (!Has(e) || e.Strings.Exists("TimeOtp-Secret") || e.Strings.Exists("TimeOtp-Secret-Hex") ||
            e.Strings.Exists("TimeOtp-Secret-Base64"))
            return false;
        string len = Read(e, "Length", "6"), alg = Read(e, "Algorithm", "HMAC-SHA-1");
        var key = e.Strings.GetSafe(Key);
        return key.Length >= 16 && key.Length <= 416 && (len == "6" || len == "7" || len == "8") && Period(e) != 0 &&
               (alg == "HMAC-SHA-1" || alg == "HMAC-SHA-256" || alg == "HMAC-SHA-512") &&
               checks.GetValue(key, k => new KeyCheck(k)).Valid;
    }
    internal static int Remaining(long unix)
    {
        return Remaining(unix, 30);
    }
    internal static int Remaining(long unix, int period)
    {
        return period - (int)(unix % period);
    }
    internal static bool ShouldWait(DateTimeOffset now, int period)
    {
        // The countdown rounds up; compare the exact interval to the same slot boundary.
        long unix = now.ToUnixTimeSeconds();
        var boundary = DateTimeOffset.FromUnixTimeSeconds(unix + Remaining(unix, period));
        return boundary - now < TimeSpan.FromSeconds(5);
    }
    internal static long Now
    {
        get {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }
    }
    internal static string Code(PwDatabase db, PwEntry e)
    {
        long sampled;
        return Code(db, e, out sampled);
    }
    internal static string Code(PwDatabase db, PwEntry e, out long sampled)
    {
        sampled = 0;
        if (!Belongs(db, e) || !Supported(e))
            return "";
        int period = Period(e);
        try
        {
            // Fixed placeholder, no active SPR, field expansion, external handlers or HOTP increment.
            for (int attempt = 0; attempt < 2; attempt++)
            {
                long before = Now;
                string code = SprEngine.Compile("{TIMEOTP}", new SprContext(e, db, SprCompileFlags.OtpNonActive));
                sampled = Now;
                if (before / period != sampled / period)
                    continue;
                if (code.Length.ToString(CultureInfo.InvariantCulture) == Read(e, "Length", "6") &&
                    code.All(c => c >= '0' && c <= '9'))
                    return code;
                break;
            }
        }
        catch (Exception)
        {
        }
        return "";
    }
    internal static string Format(string code)
    {
        return String.IsNullOrEmpty(code) ? "" : code.Insert(code.Length / 2, " ");
    }
    internal static string Label(PwEntry e, string field, string fallback)
    {
        if (e.Strings.GetSafe(field).IsProtected)
            return fallback;
        var label = new string(e.Strings.ReadSafe(field)
                                   .Where(c => !Char.IsControl(c) && !Char.IsSurrogate(c) &&
                                                   Char.GetUnicodeCategory(c) != UnicodeCategory.Format &&
                                                   !Char.IsSeparator(c) ||
                                               c == ' ')
                                   .Take(90)
                                   .ToArray())
                        .Replace(':', '-')
                        .Trim();
        return String.IsNullOrEmpty(label) || label.Contains("{") || label.Contains("}") ? fallback : label;
    }
    internal static bool RevealAllowed
    {
        get {
            return AppPolicy.Current.UnhidePasswords && AppPolicy.Current.Export;
        }
    }
    // Only called by a single-entry, explicit reveal. Never place the seed/URI on the clipboard.
    internal static Bitmap Qr(PwDatabase db, PwEntry e)
    {
        Refusal.Require(RevealAllowed && Belongs(db, e) && Supported(e),
                        I18n.T("Kein unterstütztes TOTP oder Anzeige gesperrt.",
                               "No supported TOTP configuration, or display is blocked."));
        string issuer = Uri.EscapeDataString(Label(e, PwDefs.TitleField, "KeePass"));
        string login = Uri.EscapeDataString(Label(e, PwDefs.UserNameField, "Konto"));
        string key = Decoder.SetupKey(Legacy.Value(e.Strings.GetSafe(Key), 416)).ReadString().TrimEnd('=');
        string alg = Read(e, "Algorithm", "HMAC-SHA-1").Substring(5).Replace("-", "");
        string uri = "otpauth://totp/" + issuer + ":" + login + "?secret=" + key + "&issuer=" + issuer +
                     "&algorithm=" + alg + "&digits=" + Read(e, "Length", "6") + "&period=" + Read(e, "Period", "30");
        return new ZXing
            .BarcodeWriter { Format = ZXing.BarcodeFormat.QR_CODE,
                             Options = new ZXing.Common.EncodingOptions { Width = 408, Height = 408, Margin = 4 } }
            .Write(uri);
    }
}
}