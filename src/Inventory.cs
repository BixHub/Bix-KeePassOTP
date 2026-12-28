// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using KeePassLib;
using KeePassLib.Security;
namespace OtpBridge
{
// Only canonical protected Base32 values are keys. Buckets are process-local, never persisted.
internal sealed class SeedComparer : IEqualityComparer<ProtectedString>
{
    internal static readonly SeedComparer Instance = new SeedComparer();
    public bool Equals(ProtectedString a, ProtectedString b)
    {
        return a.Equals(b, false);
    }
    public int GetHashCode(ProtectedString key)
    {
        var bytes = key.ReadUtf8();
        try
        {
            using (var hash = SHA256.Create())
            {
                var digest = hash.ComputeHash(bytes);
                try
                {
                    return BitConverter.ToInt32(digest, 0);
                }
                finally
                {
                    Array.Clear(digest, 0, digest.Length);
                }
            }
        }
        finally
        {
            Array.Clear(bytes, 0, bytes.Length);
        }
    }
}
internal sealed class Profile
{
    internal readonly PwEntry Entry;
    internal readonly Legacy Old;
    internal readonly Account Data;
    internal readonly bool Native;
    internal Profile(PwEntry entry)
    {
        Entry = entry;
        if (!Live.Has(entry))
        {
            Old = Legacy.Read(entry);
            Data = Old == null ? null : Old.Account;
            return;
        }
        var fields = entry.Strings;
        var key = fields.GetSafe("TimeOtp-Secret-Base32");
        if (key.Length > 416)
            return;
        try
        {
            var canonical = Decoder.SetupKey(Legacy.Value(key, 416));
            // Retain a recognized key for duplicate warnings even if settings are invalid.
            Native =
                Live.Supported(entry) && !Vault.HasSidecar(entry) &&
                !fields.GetKeys().Any(k => Vault.IsOtpField(k) && k != "TimeOtp-Secret-Base32" &&
                                           k != "TimeOtp-Length" && k != "TimeOtp-Period" && k != "TimeOtp-Algorithm");
            Data = new Account {
                Key = canonical,
                Issuer = fields.ReadSafe(PwDefs.TitleField),
                Name = fields.ReadSafe(PwDefs.UserNameField),
                Algorithm =
                    Native && fields.Exists("TimeOtp-Algorithm") ? fields.ReadSafe("TimeOtp-Algorithm") : "HMAC-SHA-1",
                Period =
                    Native && fields.Exists("TimeOtp-Period") ? Int32.Parse(fields.ReadSafe("TimeOtp-Period")) : 30,
                Length = Native && fields.Exists("TimeOtp-Length") ? Int32.Parse(fields.ReadSafe("TimeOtp-Length")) : 6
            };
        }
        catch (Refusal)
        {
        }
    }
    internal static bool Equivalent(Account a, Account b)
    {
        return a != null && b != null && a.Key.Equals(b.Key, false) && a.Period == b.Period && a.Length == b.Length &&
               a.Algorithm == b.Algorithm;
    }
}
internal sealed class Inventory
{
    internal readonly List<Profile> Profiles;
    readonly ILookup<ProtectedString, Profile> index;
    internal Inventory(IEnumerable<PwEntry> entries)
    {
        Profiles = entries.Where(Vault.HasOtp).Select(e => new Profile(e)).ToList();
        index = Profiles.Where(p => p.Data != null).ToLookup(p => p.Data.Key, SeedComparer.Instance);
    }
    internal IEnumerable<Profile> Find(Account a)
    {
        return index[a.Key];
    }
    internal void Validate(IList<Choice> choices)
    {
        var seen = new HashSet<ProtectedString>(SeedComparer.Instance);
        foreach (var choice in choices)
        {
            var a = choice.Account;
            Refusal.Require(
                a != null && a.Key != null && a.Key.IsProtected && a.Period >= 5 && a.Period <= 300 && a.Length >= 6 &&
                a.Length <= 8 &&
                (a.Algorithm == "HMAC-SHA-1" || a.Algorithm == "HMAC-SHA-256" || a.Algorithm == "HMAC-SHA-512") &&
                Decoder.SetupKey(Legacy.Value(a.Key, 416)).Equals(a.Key, false));
            Refusal.Require(seen.Add(a.Key) && !Find(a).Any(p => p.Entry != choice.Entry || choice.Migration == null),
                            I18n.T("Schlüssel bereits vorhanden oder doppelt ausgewählt.",
                                   "Key already present or selected twice."));
            if (choice.Migration == null)
                continue;
            var current = Find(a).SingleOrDefault(p => p.Entry == choice.Entry);
            Refusal.Require(
                !choice.Create && current != null && current.Old != null &&
                    current.Old.Format == choice.Migration.Format &&
                    current.Old.Fields.SequenceEqual(choice.Migration.Fields) && Profile.Equivalent(current.Data, a) &&
                    choice.Unchanged(),
                I18n.T("Quellfelder geändert. Bitte erneut prüfen.", "Source fields changed. Check again."));
        }
    }
}
}
