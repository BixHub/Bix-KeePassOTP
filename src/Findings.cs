// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using KeePassLib;
namespace OtpBridge
{
internal enum Flow
{
    Import,
    Verify,
    Health,
    Migrate
}
internal enum Finding
{
    Open,
    Suggested,
    Manual,
    Same,
    Elsewhere,
    Parameters,
    Conflict,
    Duplicate,
    Invalid,
    Native,
    Legacy
}

// A finding belongs to its source row, never to a filtered UI index.
internal sealed class FindingRow
{
    internal readonly Finding State;
    internal readonly Choice Plan;
    internal readonly string Reason;
    internal readonly string Format;
    internal readonly bool Editable;
    internal bool Selected;
    internal bool Good
    {
        get {
            return State == Finding.Same || State == Finding.Native;
        }
    }
    internal bool Allowed
    {
        get {
            return Editable || Plan.Migration != null;
        }
    }
    FindingRow(Finding state, Choice plan, string why, bool editable = false, string format = null)
    {
        State = state;
        Plan = plan;
        Reason = why;
        Format = format;
        Editable = editable;
    }
    internal string Status
    {
        get {
            switch (State)
            {
            case Finding.Same:
                return I18n.T("Identisch", "Identical");
            case Finding.Native:
                return I18n.T("Nativ", "Native");
            case Finding.Legacy:
                return I18n.T("Altformat", "Legacy");
            case Finding.Elsewhere:
                return I18n.T("Anderes Ziel", "Other entry");
            case Finding.Duplicate:
                return I18n.T("Mehrfach", "Duplicate");
            case Finding.Conflict:
                return I18n.T("Konflikt", "Conflict");
            case Finding.Invalid:
                return I18n.T("Ungeklärt", "Unknown");
            case Finding.Parameters:
                return I18n.T("Parameter", "Settings");
            case Finding.Suggested:
                return I18n.T("Vorschlag", "Suggested");
            case Finding.Manual:
                return Plan.Create                            ? I18n.T("Neu", "New")
                       : Vault.User(Plan.Account, Plan.Entry) ? I18n.T("Gewählt", "Selected")
                                                              : I18n.T("Prüfen", "Check");
            default:
                return I18n.T("Ohne Ziel", "Unmapped");
            }
        }
    }
    internal FindingRow MarkRepeated()
    {
        return new FindingRow(Finding.Duplicate, Plan,
                              I18n.T("Schlüssel mehrfach in der Quelle. ", "Repeated key in source. ") + Reason,
                              Editable, Format);
    }
    internal static string Parameters(Account a)
    {
        return a == null ? ""
                         : a.Algorithm.Replace("HMAC-", "") + "   ·   " + a.Length +
                               I18n.T(" Stellen   ·   ", " digits   ·   ") + a.Period + " s";
    }
    internal static FindingRow Manual(Account a, PwEntry e, bool create)
    {
        var reason = create              ? I18n.T("Neu im Hauptordner · ohne Passwort", "New in root · no password")
                     : e == null         ? I18n.T("Eintrag auswählen oder neu anlegen.", "Choose or create an entry.")
                     : !Vault.User(a, e) ? I18n.T("Benutzername weicht ab.", "Username mismatch.")
                     : !Vault.Service(a, e)
                         ? I18n.T("Dienst oder Domain weicht ab.", "Service or domain mismatch.")
                         : I18n.T("Dienst und Benutzername stimmen überein.", "Service and username match.");
        return new FindingRow(e == null && !create ? Finding.Open : Finding.Manual, new Choice(a, e, create), reason,
                              true);
    }
    internal static FindingRow Compare(Inventory inv, Account a, List<PwEntry> candidates, PwEntry preferred,
                                       bool verify)
    {
        var matches = inv.Find(a).ToList();
        if (matches.Count > 1)
            return new FindingRow(Finding.Duplicate, new Choice(a, null, false),
                                  I18n.T("Mehrere Einträge mit diesem Schlüssel. Bestand prüfen.",
                                         "Multiple entries use this key. Check inventory."));
        if (matches.Count == 1)
        {
            var p = matches[0];
            var existing = new Choice(a, p.Entry, false);
            if (!p.Native && p.Old == null)
                return new FindingRow(
                    Finding.Invalid, existing,
                    I18n.T("Schlüssel gefunden, Einstellungen unklar.", "Key found, settings unclear."));
            if (!Profile.Equivalent(a, p.Data))
                return new FindingRow(Finding.Parameters, existing,
                                      I18n.T("Gleicher Schlüssel. Gespeichert: ", "Same key. Stored: ") +
                                          Parameters(p.Data));
            if (p.Old != null)
                return new FindingRow(
                    Finding.Legacy, existing,
                    I18n.T("Identische Konfiguration im Altformat: ", "Identical configuration in legacy format: ") +
                        p.Old.Format);
            if (!Vault.User(a, p.Entry) || !Vault.Service(a, p.Entry) || (preferred != null && preferred != p.Entry))
                return new FindingRow(Finding.Elsewhere, existing,
                                      I18n.T("Schlüssel und Parameter stimmen. Zuordnung prüfen.",
                                             "Key and settings match. Check assignment."));
            return new FindingRow(Finding.Same, existing,
                                  I18n.T("Dienst, Login, Schlüssel und Einstellungen stimmen.",
                                         "Service, login, key and settings match."));
        }
        var hits = Vault.Matches(a, candidates);
        var target = preferred ?? (hits.Count == 1 ? hits[0] : null);
        if (target != null && Vault.HasOtp(target))
        {
            var p = inv.Profiles.FirstOrDefault(x => x.Entry == target);
            if (p != null && p.Data != null)
                return new FindingRow(Finding.Conflict, new Choice(a, target, false),
                                      I18n.T("Anderer Schlüssel im Ziel. Kein Überschreiben.",
                                             "Different key at target. Cannot overwrite."));
            return new FindingRow(Finding.Invalid, new Choice(a, null, false),
                                  I18n.T("Ziel mit unklaren OTP-Feldern geschützt. Anderes Ziel wählen.",
                                         "Unrecognized OTP fields protected. Choose another target."),
                                  !verify);
        }
        if (target != null && !verify)
        {
            if (preferred != null)
                return Manual(a, target, false);
            return new FindingRow(
                Finding.Suggested, new Choice(a, target, false),
                I18n.T("Dienst und Login stimmen. Kein OTP hinterlegt.", "Service and login match. No OTP stored."),
                true);
        }
        return new FindingRow(
            Finding.Open, new Choice(a, target, false),
            verify ? I18n.T("Keine passende Konfiguration gefunden.", "No matching configuration found.")
            : hits.Count > 1
                ? I18n.T("Mehrere passende Logins. Ziel manuell wählen.", "Multiple matches. Choose a target.")
                : I18n.T("Kein eindeutiges Ziel. Eintrag wählen oder neu anlegen.",
                         "No unique target. Choose or create an entry."),
            !verify);
    }
    internal static FindingRow Inspect(Inventory inv, Profile p, PwDatabase db, bool migrate)
    {
        var c = new Choice(p.Data, p.Entry, false);
        if (p.Data != null && inv.Find(p.Data).Skip(1).Any())
            return new FindingRow(
                Finding.Duplicate, c,
                I18n.T("Mehrere Einträge verwenden diesen Schlüssel.", "More than one entry uses this key."));
        if (p.Old != null)
            return new FindingRow(
                Finding.Legacy, migrate ? new Choice(p.Data, p.Entry, false, p.Old) : c,
                p.Old.Format + I18n.T(" · Konvertierung mit Sicherung möglich.", " · Can convert with a backup."),
                false, p.Old.Format);
        if (p.Native && Live.Code(db, p.Entry).Length == p.Data.Length)
            return new FindingRow(Finding.Native, c,
                                  I18n.T("KeePass erzeugt den Code nativ. Mobil nicht geprüft.",
                                         "KeePass generates the code natively. Mobile not tested."));
        return new FindingRow(
            Finding.Invalid, new Choice(null, p.Entry, false),
            I18n.T("Unvollständig, uneindeutig oder nicht unterstützt.", "Incomplete, ambiguous or unsupported."));
    }
}
}