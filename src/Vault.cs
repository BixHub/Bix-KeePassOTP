// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using KeePassLib;
using KeePassLib.Security;
namespace OtpBridge
{
internal sealed class Choice
{
    internal readonly Account Account;
    internal readonly PwEntry Entry;
    internal readonly bool Create;
    internal readonly string Signature;
    internal readonly Legacy Migration;
    readonly ProtectedString[] originals;
    internal bool Unchanged()
    {
        return Migration.Fields.Select((k, i) => Object.ReferenceEquals(Entry.Strings.Get(k), originals[i]))
            .All(same => same);
    }
    internal Choice(Account a, PwEntry e, bool create, Legacy migration = null)
    {
        Migration = migration;
        if (migration != null)
            originals = migration.Fields.Select(k => e.Strings.Get(k)).ToArray();
        Account = a;
        Entry = e;
        Create = create;
        Signature = e == null ? null : Vault.Description(e);
    }
}
internal static class Vault
{
    internal static List<PwEntry> Entries(PwDatabase db)
    {
        var list = new List<PwEntry>();
        Collect(db, db.RootGroup, list);
        return list;
    }
    static void Collect(PwDatabase db, PwGroup g, List<PwEntry> list)
    {
        if (g == null || g.IsVirtual || g.Uuid.Equals(db.RecycleBinUuid) || g.Uuid.Equals(db.EntryTemplatesGroup))
            return;
        foreach (PwEntry e in g.Entries)
            list.Add(e);
        foreach (PwGroup sub in g.Groups)
            Collect(db, sub, list);
    }
    internal static bool HasOtp(PwEntry e)
    {
        return e.Strings.GetKeys().Any(IsOtpField) || HasSidecar(e);
    }
    internal static bool HasSidecar(PwEntry e)
    {
        foreach (var pair in e.CustomData)
        {
            if (pair.Key == "KeePassOTP.ShowInTray" &&
                (String.Equals(pair.Value, "true", StringComparison.OrdinalIgnoreCase) ||
                 String.Equals(pair.Value, "false", StringComparison.OrdinalIgnoreCase)))
                continue;
            if (IsOtpField(pair.Key))
                return true;
        }
        return false;
    }
    internal static bool IsOtpField(string key)
    {
        string k = Regex.Replace(key.ToLowerInvariant(), "[^a-z0-9]", "");
        return k.Contains("otp") || k.StartsWith("2fa", StringComparison.Ordinal) ||
               k.StartsWith("mfa", StringComparison.Ordinal) || k.Contains("authenticator") ||
               k.StartsWith("steam", StringComparison.Ordinal) || k == "entryuuid";
    }
    internal static string Host(PwEntry e)
    {
        Uri u;
        string url = e.Strings.ReadSafe(PwDefs.UrlField).Trim();
        if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http"))
            return u.Host.ToLowerInvariant();
        return "";
    }
    internal static string Description(PwEntry e)
    {
        return e.ParentGroup.GetFullPath(" / ", true) + "  ›  " + e.Strings.ReadSafe(PwDefs.TitleField) + "  ·  " +
               e.Strings.ReadSafe(PwDefs.UserNameField) + "  ·  " + Host(e) + "  #" +
               e.Uuid.ToHexString().Substring(0, 8);
    }
    internal static bool Service(Account a, PwEntry e)
    {
        string provider = a.Issuer.Trim().ToLowerInvariant();
        if (provider.Length < 2)
            return false;
        string title = e.Strings.ReadSafe(PwDefs.TitleField).Trim().ToLowerInvariant();
        string h = Host(e);
        return title == provider || h == provider || h == "www." + provider ||
               (h.Split('.').Length == 2 && h.Split('.')[0] == provider);
    }
    internal static bool User(Account a, PwEntry e)
    {
        return string.Equals(a.Name.Trim(), e.Strings.ReadSafe(PwDefs.UserNameField).Trim(),
                             StringComparison.OrdinalIgnoreCase);
    }
    internal static List<PwEntry> Matches(Account a, IEnumerable<PwEntry> entries)
    {
        return entries.Where(e => User(a, e) && Service(a, e)).Take(2).ToList();
    }
    internal static bool Allowed(string root, DriveType type, bool ready)
    {
        if (!ready)
            return false;
        if (String.IsNullOrEmpty(root) || root.Length != 3 || !Regex.IsMatch(root, @"^[A-Za-z]:\\$"))
            return false;
        return type == DriveType.Fixed || type == DriveType.Removable;
    }
    internal static string Ready(PwDatabase db, out bool removable)
    {
        removable = false;
        Refusal.Require(db != null && db.IsOpen && !db.Modified && db.HashOfFileOnDisk != null,
                        I18n.T("Bitte die geöffnete Datenbank zuerst in KeePass speichern.",
                               "Please save the open database in KeePass first."));
        string path = db.IOConnectionInfo.Path;
        Refusal.Require(!String.IsNullOrEmpty(path) && !path.StartsWith(@"\\") && !path.StartsWith("//") &&
                            Path.IsPathRooted(path) &&
                            String.Equals(Path.GetExtension(path), ".kdbx", StringComparison.OrdinalIgnoreCase),
                        I18n.T("Nur lokal gespeicherte KDBX-Dateien werden unterstützt.",
                               "Only locally mounted KDBX files are supported."));
        path = Path.GetFullPath(path);
        if (Path.DirectorySeparatorChar == '\\')
        {
            var drive = new DriveInfo(Path.GetPathRoot(path));
            var type = drive.DriveType;
            Refusal.Require(Allowed(drive.Name, type, drive.IsReady),
                            I18n.T("Bitte ein verfügbares Fest- oder Wechsellaufwerk verwenden.",
                                   "Use a ready fixed or removable drive."));
            removable = type == DriveType.Removable;
        }
        NoLinks(path);
        return path;
    }
    static void NoLinks(string path)
    {
        for (string s = path; s != null; s = Path.GetDirectoryName(s))
            Refusal.Require((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0,
                            I18n.T("Verknüpfungen und Cloud-Platzhalter sind nicht zugelassen.",
                                   "Links and cloud placeholders are not allowed."));
    }
    static string LocalBackups(string localAppData)
    {
        Refusal.Require(!String.IsNullOrEmpty(localAppData) && Path.IsPathRooted(localAppData) &&
                            !localAppData.StartsWith(@"\\") && !localAppData.StartsWith("//"),
                        I18n.T("Lokaler Sicherungsordner ist nicht verfügbar.", "Local backup folder is unavailable."));
        var dir = Path.GetFullPath(localAppData);
        if (Path.DirectorySeparatorChar == '\\')
            Refusal.Require(new DriveInfo(Path.GetPathRoot(dir)).DriveType == DriveType.Fixed,
                            I18n.T("Für Wechsellaufwerke muss die Sicherung auf einer lokalen Festplatte liegen.",
                                   "Removable drives require a backup folder on a local fixed drive."));
        NoLinks(dir);
        foreach (var part in new[] { "OtpBridge", "Backups" })
        {
            dir = Path.Combine(dir, part);
            Directory.CreateDirectory(dir);
            NoLinks(dir);
        }
        return dir;
    }
    static bool Same(FileStream file, byte[] expected)
    {
        file.Position = 0;
        using (var sha = SHA256.Create())
        {
            return sha.ComputeHash(file).SequenceEqual(expected);
        }
    }
    internal static string Snapshot(string path, FileStream input, byte[] expected, string localAppData, bool removable)
    {
        Refusal.Require(Same(input, expected),
                        I18n.T("Datei geändert. Bitte in KeePass neu abgleichen und erneut prüfen.",
                               "File changed. Synchronize in KeePass, then review again."));
        string name = Path.Combine(removable ? LocalBackups(localAppData) : Path.GetDirectoryName(path),
                                   (removable ? "Removable" : Path.GetFileNameWithoutExtension(path)) + ".vor-OTP-" +
                                       DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" +
                                       Guid.NewGuid().ToString("N").Substring(0, 8) + ".kdbx");
        using (var backup = new FileStream(name, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            input.Position = 0;
            input.CopyTo(backup);
            Refusal.Require(backup.Length == input.Length,
                            I18n.T("Sicherung unvollständig. Abbruch.", "Backup incomplete. Import cancelled."));
            backup.Flush(true);
            Refusal.Require(Same(backup, expected),
                            I18n.T("Sicherung stimmt nicht überein. Abbruch.", "Backup mismatch. Import cancelled."));
        }
        if (removable)
        {
            using (var verify = File.OpenRead(name))
                Refusal.Require(Same(verify, expected), I18n.T("Lokale Sicherung nicht lesbar oder verändert.",
                                                               "Local backup unreadable or changed."));
        }
        return name;
    }
    static PwEntry Prepare(Choice c)
    {
        var a = c.Account;
        PwEntry e = c.Create ? new PwEntry(true, true) : c.Entry.CloneDeep();
        if (c.Create)
        {
            e.Strings.Set(PwDefs.TitleField, new ProtectedString(false, a.Issuer == "" ? "TOTP" : a.Issuer));
            e.Strings.Set(PwDefs.UserNameField, new ProtectedString(true, a.Name));
        }
        else
        {
            e.CreateBackup(null);
            if (c.Migration != null)
                foreach (string field in c.Migration.Fields)
                    e.Strings.Remove(field);
        }
        e.Strings.Set("TimeOtp-Secret-Base32", a.Key);
        e.Strings.Set("TimeOtp-Length",
                      new ProtectedString(false, a.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        e.Strings.Set("TimeOtp-Period",
                      new ProtectedString(false, a.Period.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        e.Strings.Set("TimeOtp-Algorithm", new ProtectedString(false, a.Algorithm));
        e.LastModificationTime = DateTime.UtcNow;
        return e;
    }
    // Single UI thread, no event pump during preflight, backup and staging. No database save here.
    internal static string Apply(PwDatabase db, IList<Choice> choices, bool reviewedRemovable)
    {
        bool removable;
        var path = Ready(db, out removable);
        Refusal.Require(removable == reviewedRemovable, I18n.T("Laufwerkstyp geändert. Import neu starten.",
                                                               "Drive type changed. Restart the import."));
        var entries = new HashSet<PwEntry>(Entries(db));
        var targets = new HashSet<string>();
        var accounts = new HashSet<Account>();
        Refusal.Require(choices.Count > 0, I18n.T("Nichts ausgewählt.", "Nothing selected."));
        foreach (var c in choices)
        {
            Refusal.Require(accounts.Add(c.Account) && c.Create == (c.Entry == null),
                            I18n.T("Ungültige Auswahl.", "Invalid selection."));
            if (c.Create)
                continue;
            var e = c.Entry;
            Refusal.Require(entries.Contains(e) && (c.Migration != null || !HasOtp(e)) && c.Signature == Description(e),
                            I18n.T("Ziel geändert oder bereits mit OTP belegt. Keine Übernahme.",
                                   "Target changed or already has OTP. Nothing imported."));
            Refusal.Require(targets.Add(e.Uuid.ToHexString()),
                            I18n.T("Mehrere Konten haben dasselbe Ziel. Bitte korrigieren.",
                                   "Several accounts have the same target. Review the selection."));
        }
        new Inventory(entries).Validate(choices);
        var staged = choices.Select(Prepare).ToArray();
        var undo = new Stack<Action>();
        using (var hold = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            string backup =
                Snapshot(path, hold, db.HashOfFileOnDisk,
                         Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), removable);
            {
                bool currentRemovable;
                Refusal.Require(Ready(db, out currentRemovable) == path && currentRemovable == removable,
                                I18n.T("Laufwerk oder Datenbank geändert.", "Drive or database changed."));
                using (var again = File.OpenRead(path)) Refusal.Require(
                    Same(again, db.HashOfFileOnDisk),
                    I18n.T("Datei wurde verändert. Bitte erst synchronisieren.", "File changed. Synchronize first."));
            }
            try
            {
                for (int i = 0; i < choices.Count; i++)
                {
                    var e = choices[i].Entry;
                    var next = staged[i];
                    if (e == null)
                    {
                        undo.Push(() => db.RootGroup.Entries.Remove(next));
                        db.RootGroup.AddEntry(next, true);
                    }
                    else
                    {
                        var fields = e.Strings;
                        var history = e.History;
                        var time = e.LastModificationTime;
                        undo.Push(delegate {
                            e.Strings = fields;
                            e.History = history;
                            e.LastModificationTime = time;
                        });
                        e.Strings = next.Strings;
                        e.History = next.History;
                        e.LastModificationTime = next.LastModificationTime;
                    }
                }
                db.Modified = true;
                return backup;
            }
            catch
            {
                while (undo.Count > 0)
                    undo.Pop()();
                throw;
            }
        }
    }
}
}