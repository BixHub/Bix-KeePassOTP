// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KeePassLib;
using KeePass.UI;
namespace OtpBridge
{
internal sealed partial class Wizard : Form, IGwmWindow
{
    void SetupReview()
    {
        Put(review, 20, 90, 864, 471);
        review.Visible = false;
        review.BackColor = Color.White;
        var title = L(I18n.T("Letzte Prüfung   ·   Nur diese Zuordnungen werden übernommen",
                             "Final review   ·   Only these mappings will be applied"));
        title.Bounds = new Rectangle(4, 1, 850, 34);
        title.Font = new Font(Font.FontFamily, 13, FontStyle.Bold);
        review.Controls.Add(title);
        summary.Name = "summary";
        summary.Multiline = summary.ReadOnly = true;
        summary.ShortcutsEnabled = false;
        summary.BackColor = Color.FromArgb(242, 248, 248);
        summary.ForeColor = Ink;
        summary.BorderStyle = BorderStyle.None;
        summary.ScrollBars = ScrollBars.Vertical;
        summary.Bounds = new Rectangle(4, 43, 856, 352);
        review.Controls.Add(summary);
        var explain =
            L(removable
                  ? I18n.T(@"Verschlüsselte Sicherung bleibt auf diesem PC: %LOCALAPPDATA%\OtpBridge\Backups. Mit " +
                           @"Strg+S speichern. Bei Cloud-Laufwerken vor und nach dem Import den Abgleich abwarten.",
                           @"An encrypted backup stays on this PC: %LOCALAPPDATA%\OtpBridge\Backups. Save with " +
                           @"Ctrl+S. For cloud storage, wait for sync before import and after saving.")
                  : I18n.T("Vor der Übernahme wird eine verschlüsselte Kopie im selben Ordner geprüft. ",
                           "Before import, an encrypted copy is verified in the same folder. ") +
                        I18n.T("Danach in KeePass mit Strg+S speichern. Nicht angehakte Konten bleiben unverändert.",
                               "Then press Ctrl+S in KeePass to save. Unchecked accounts stay unchanged."));
        explain.Bounds = new Rectangle(4, 397, 856, 62);
        review.Controls.Add(explain);
        // Keep the review button's footprint empty so a second click cannot act on this step.
        Put(back, 270, 568, 160, 40, 0);
        back.Name = "back";
        Btn(back, I18n.T("Zurück zur Auswahl", "Back to selection"), false);
        back.Click += delegate
        {
            LeaveReview();
        };
        Put(confirm, 442, 568, 236, 40, 0);
        confirm.Name = "confirm";
        confirm.Click += Commit;
        confirm.Visible = back.Visible = false;
        confirm.Enabled = false;
    }
    void Review(object sender, EventArgs args)
    {
        var plan = Selection();
        if (editing >= 0 || pending != null || !CanReview(plan) || !Active())
            return;
        pending = plan;
        var lines = new System.Text.StringBuilder();
        lines.AppendLine(I18n.T("Datenbank: ", "Database: ") + System.IO.Path.GetFileName(initialPath));
        if (removable)
            lines.AppendLine(I18n.T("Wechsellaufwerk: Bis zum Speichern verbunden lassen. Nicht parallel bearbeiten.",
                                    "Removable drive: Keep connected until saved. Do not edit in parallel."));
        lines
            .AppendFormat(I18n.T("{0} ergänzen   /   {1} neu   /   {2} ausgelassen",
                                 "{0} to update   /   {1} new   /   {2} skipped"),
                          plan.Count(c => !c.Create), plan.Count(c => c.Create), findings.Count - plan.Length)
            .AppendLine();
        int index = 0;
        foreach (var c in plan)
        {
            lines.AppendLine()
                .AppendFormat("{0}.  {1}", ++index, Clean(c.Account.Label))
                .Append("      ·      ")
                .AppendLine(FindingRow.Parameters(c.Account));
            if (c.Migration != null)
                lines.AppendLine(I18n.T("      Ersetzt nach Sicherung: ", "      Replace after backup: ") +
                                 c.Migration.Format + "  (" + String.Join(", ", c.Migration.Fields) + ")");
            if (c.Create)
                lines.AppendLine(
                    I18n.T("      Neu im Hauptordner, ohne Passwort", "      New entry in root folder, no password"));
            else
            {
                if (c.Migration == null && !Vault.Service(c.Account, c.Entry))
                    lines.AppendLine(I18n.T("      Achtung: Dienst weicht ab.", "      Warning: Service mismatch."));
                if (c.Migration == null && !Vault.User(c.Account, c.Entry))
                    lines.AppendLine(
                        I18n.T("      Achtung: Benutzername weicht ab.", "      Warning: Username mismatch."));
                lines.AppendLine(I18n.T("      Eintrag:  ", "      Entry:   ") + Title(c.Entry) + "   ·   " +
                                 Login(c.Entry));
                lines.AppendLine(I18n.T("      Ordner:  ", "      Folder:  ") + Folder(c.Entry) +
                                 (Vault.Host(c.Entry) == "" ? "" : "   ·   " + Vault.Host(c.Entry)));
            }
        }
        var warning = plan.Any(c => c.Migration == null && !c.Create &&
                                    (!Vault.User(c.Account, c.Entry) || !Vault.Service(c.Account, c.Entry)));
        var headline = review.Controls.OfType<Label>().First();
        headline.BackColor = warning ? Ui.Sand : Color.White;
        headline.ForeColor = warning ? Color.SaddleBrown : Ink;
        headline.Text = warning ? I18n.T("Achtung: Dienst oder Benutzername weicht ab. Ziele prüfen.",
                                         "Warning: service or username mismatch. Check targets.")
                                : I18n.T("Letzte Prüfung   ·   Nur diese Zuordnungen werden übernommen",
                                         "Final review   ·   Only these mappings will be applied");
        summary.Text = lines.ToString();
        summary.Select(0, 0);
        summary.ScrollToCaret();
        foreach (var c in new Control[] { rows, editTarget, devices, hd, start, reset, apply, different, jump })
            c.Enabled = false;
        apply.Visible = reset.Visible = false;
        review.BringToFront();
        review.Visible = back.Visible = confirm.Visible = true;
        Btn(confirm, I18n.T("Bestätigen · " + plan.Length + " übernehmen", "Confirm · Import " + plan.Length), true);
        confirm.Enabled = true;
        back.Focus();
    }
    void LeaveReview()
    {
        pending = null;
        summary.Clear();
        confirm.Enabled = false;
        review.Visible = confirm.Visible = back.Visible = false;
        apply.Visible = true;
        rows.Enabled = devices.Enabled = hd.Enabled = true;
        SelectRow();
        RefreshState();
        rows.Focus();
    }
    void Commit(object sender, EventArgs args)
    {
        if (!Visible || IsDisposed || Applied || !Active() || pending == null || !confirm.Enabled)
            return;
        confirm.Enabled = false;
        try
        {
            Refusal.Require(CanReview(pending) && pending.SequenceEqual(Selection()) && db.RootGroup == initialRoot &&
                                initialHash != null && db.HashOfFileOnDisk != null &&
                                initialHash.SequenceEqual(db.HashOfFileOnDisk) &&
                                initialPath == db.IOConnectionInfo.Path,
                            I18n.T("Auswahl oder Datenbank geändert. Bitte nochmals prüfen.",
                                   "The selection or database has changed. Review it again."));
            BackupPath = Vault.Apply(db, pending, removable);
        }
        catch (Refusal ex)
        {
            LeaveReview();
            status.Text = ex.Message;
            return;
        }
        catch (Exception)
        {
            LeaveReview();
            status.Text = I18n.T("Übernahme abgebrochen. Datei, Berechtigungen und freien Speicher prüfen.",
                                 "Import canceled. Check the file, permissions and free space.");
            return;
        }
        Applied = true;
        DialogResult = DialogResult.OK;
        Close();
    }
}
}