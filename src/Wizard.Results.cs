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
    readonly TextBox finder = new TextBox { Name = "finder" };
    readonly Label searchLabel = L(I18n.T("Suche", "Search"));
    void SetupResults()
    {
        Put(searchLabel, 252, 154, 80, 36, 0);
        Put(finder, 330, 160, 265, 30, 0);
        finder.AccessibleName = searchLabel.Text;
        finder.TextChanged += delegate
        {
            if (Loaded && ReadOnly)
                RenderRows();
        };
        Put(caption, 24, 154, 225, 36).Font = new Font(Font, FontStyle.Bold);
        Put(different, 625, 154, 255, 36, 0);
        different.Text = I18n.T("Nur Unterschiede", "Differences only");
        different.CheckedChanged += delegate
        {
            RenderRows();
        };
        Put(rows, 24, 196, 856, 200);
        rows.Name = "results";
        rows.CheckBoxes = !ReadOnly;
        rows.AccessibleName = I18n.T("Konten und Zuordnung", "Accounts and matching");
        rows.ItemCheck += delegate(object sender, ItemCheckEventArgs ev)
        {
            if (!updating && !((FindingRow)rows.Items[ev.Index].Tag).Allowed)
                ev.NewValue = CheckState.Unchecked;
        };
        rows.ItemChecked += delegate(object sender, ItemCheckedEventArgs ev)
        {
            if (updating || ev.Item.Tag == null)
                return;
            var row = (FindingRow)ev.Item.Tag;
            if (!row.Allowed && ev.Item.Checked)
            {
                // Some ListView implementations ignore a veto for programmatic checks.
                var item = ev.Item;
                BeginInvoke((Action)delegate {
                    if (!IsDisposed && item.ListView == rows && item.Checked)
                        item.Checked = false;
                });
            }
            row.Selected = row.Allowed && ev.Item.Checked;
            RefreshState();
        };
        rows.View = View.Details;
        rows.ShowItemToolTips = true;
        rows.MultiSelect = false;
        rows.FullRowSelect = true;
        rows.HideSelection = false;
        rows.SmallImageList = new ImageList { ImageSize = new Size(1, 30) };
        rows.GridLines = false;
        rows.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        rows.BorderStyle = BorderStyle.FixedSingle;
        rows.Columns.Add(Report ? I18n.T("Format", "Format") : I18n.T("Erkanntes Konto", "Source account"), 248);
        rows.Columns.Add(I18n.T("Status", "Status"), 116);
        rows.Columns.Add(I18n.T("KeePass-Eintrag", "KeePass entry"), 152);
        rows.Columns.Add(I18n.T("Benutzername", "Username"), 181);
        rows.Columns.Add(I18n.T("Ordner", "Folder"), 132);
        rows.SelectedIndexChanged += delegate
        {
            if (!updating)
                SelectRow();
        };
        Put(detail, 24, 406, 657, 72);
        detail.Padding = new Padding(10, 0, 6, 0);
        detail.UseMnemonic = false;
        ActionButton(editTarget, "editTarget", "", 695, 419, 185, 44, OpenPicker);
        ActionButton(jump, "jump", I18n.T("Zum Eintrag", "Go to entry"), 695, 419, 185, 44, Jump);
        rows.KeyDown += (sender, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (jump.Visible)
                    Jump();
                else
                    OpenPicker();
            }
        };
    }
    internal void Received(Page page)
    {
        if (Loaded || editing >= 0 || pending != null || Applied || !Active() || page == null)
            return;
        try
        {
            if (!batch.Add(page))
            {
                status.Text =
                    I18n.T("Seite bereits gelesen. Nächste Seite zeigen.", "Page already scanned. Show the next one.");
                return;
            }
            RefreshState();
            if (!batch.Complete)
            {
                status.Text = String.Format(I18n.T("{0} von {1} QR-Codes erfasst. Noch offen: {2}",
                                                   "Scanned {0} of {1} QR codes. Missing pages: {2}"),
                                            batch.Count, batch.Total, batch.Missing);
                return;
            }
            var inv = new Inventory(entries);
            var folder = scope.SelectedIndex < 0 ? null : groups[scope.SelectedIndex];
            var candidates = entries.Where(e => Inside(e.ParentGroup, folder)).ToList();
            var accounts = batch.All;
            var target = accounts.Count == 1 ? preferred : null;
            var sourceKeys = accounts.ToLookup(a => a.Key, SeedComparer.Instance);
            foreach (var a in accounts)
            {
                var match = FindingRow.Compare(inv, a, candidates, target, ReadOnly);
                if (sourceKeys[a.Key].Skip(1).Any())
                    match = match.MarkRepeated();
                findings.Add(match);
            }
            RenderRows();
            int good = findings.Count(r => r.Good);
            status.Text = String.Format(I18n.T("{0} Konten   ·   {1} identisch   ·   {2} zu prüfen",
                                               "Accounts: {0}   ·   {1} identical   ·   {2} to review"),
                                        findings.Count, good, findings.Count - good);
            if (preferred != null && accounts.Count > 1)
                status.Text +=
                    I18n.T("   ·   Sammelimport ohne festes Ziel", "   ·   Bulk import without preset target");
            if (inv.Profiles.Any(p => p.Data == null))
                status.Text +=
                    I18n.T("\r\nNicht alle OTP-Felder sind vergleichbar.", "\r\nSome OTP fields cannot be compared.");
        }
        catch (Refusal ex)
        {
            status.Text = ex.Message;
        }
    }
    void LoadReport()
    {
        var inv = new Inventory(entries);
        foreach (var p in inv.Profiles)
        {
            var result = FindingRow.Inspect(inv, p, db, flow == Flow.Migrate);
            if (flow != Flow.Migrate || !result.Good)
                findings.Add(result);
        }
        var native = findings.Count(r => r.Good);
        var old = findings.Count(r => r.State == Finding.Legacy);
        var duplicate = findings.Count(r => r.State == Finding.Duplicate);
        status.Text =
            flow == Flow.Health
                ? String.Format(I18n.T("{0} nativ   ·   {1} Altformat   ·   {2} mehrfach   ·   {3} ungeklärt",
                                       "{0} native   ·   {1} legacy   ·   {2} duplicates   ·   {3} unknown"),
                                native, old, duplicate, findings.Count - native - old - duplicate)
                : String.Format(
                      I18n.T("{0} konvertierbar   ·   {1} gesperrt   ·   Alte Felder bleiben in der Historie.",
                             "{0} convertible   ·   {1} blocked   ·   Old fields remain in history."),
                      old, findings.Count - old);
        RenderRows();
    }
    int Row
    {
        get {
            return rows.SelectedItems.Count == 1 ? findings.IndexOf((FindingRow)rows.SelectedItems[0].Tag) : -1;
        }
    }
    static string Clean(string text)
    {
        return new string((text ?? "")
                              .Select(ch => Char.IsControl(ch) || Char.GetUnicodeCategory(ch) ==
                                                                      System.Globalization.UnicodeCategory.Format
                                                ? ' '
                                                : ch)
                              .ToArray())
            .Trim();
    }
    static string Title(PwEntry e)
    {
        var name = Clean(e.Strings.ReadSafe(PwDefs.TitleField));
        return name.Length == 0 ? I18n.T("(Ohne Titel)", "(Untitled)") : name;
    }
    static string Login(PwEntry e)
    {
        return Clean(e.Strings.ReadSafe(PwDefs.UserNameField));
    }
    static string Folder(PwEntry e)
    {
        var names = new List<string>();
        for (var g = e.ParentGroup; g != null && g.ParentGroup != null; g = g.ParentGroup)
            names.Add(Clean(g.Name));
        names.Reverse();
        return names.Count == 0 ? I18n.T("Hauptordner", "Root folder") : String.Join(" › ", names);
    }
    static string TargetInfo(PwEntry e)
    {
        return Title(e) + "    ·    " + Login(e) + "\r\n" + Clean(e.ParentGroup.GetFullPath(" › ", true)) +
               (Vault.Host(e).Length == 0 ? "" : "    ·    " + Vault.Host(e));
    }
    void RenderRows(int focus = -1)
    {
        updating = true;
        rows.BeginUpdate();
        try
        {
            rows.Items.Clear();
            foreach (var row in findings)
            {
                if (different.Checked && row.Good)
                    continue;
                var c = row.Plan;
                var e = c.Entry;
                var label =
                    Report ? (c.Migration != null                                 ? c.Migration.Format
                              : row.State == Finding.Legacy                       ? row.Format
                              : c.Account == null || row.State == Finding.Invalid ? I18n.T("OTP-Felder", "OTP fields")
                                                                                  : FindingRow.Parameters(c.Account))
                           : c.Account.Label;
                if (ReadOnly && finder.Text.Trim().Length != 0 &&
                    (label + " " + row.Status + " " + (e == null ? "" : TargetInfo(e)))
                            .IndexOf(finder.Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                var item = new ListViewItem(new[] { Clean(label), row.Status,
                                                    c.Create    ? I18n.T("Neuer Eintrag", "New entry")
                                                    : e == null ? "—"
                                                                : Title(e),
                                                    c.Create    ? c.Account.Name
                                                    : e == null ? ""
                                                                : Login(e),
                                                    c.Create    ? I18n.T("Hauptordner", "Root folder")
                                                    : e == null ? ""
                                                                : Folder(e) });
                item.Tag = row;
                item.UseItemStyleForSubItems = false;
                item.ToolTipText = Clean(label) + "\r\n" + row.Reason + (e == null ? "" : "\r\n" + TargetInfo(e));
                bool warn =
                    !row.Good &&
                    (!row.Allowed || (e == null && !c.Create) ||
                     (row.Editable && e != null && (!Vault.User(c.Account, e) || !Vault.Service(c.Account, e))));
                item.SubItems[1].BackColor = warn ? Ui.Sand : Ui.Mint;
                item.SubItems[1].ForeColor = warn ? Color.SaddleBrown : Teal;
                rows.Items.Add(item);
                item.Checked = row.Selected;
                if (focus >= 0 && row == findings[focus])
                    item.Selected = item.Focused = true;
            }
            if (rows.Items.Count > 0 && rows.SelectedItems.Count == 0)
                rows.Items[0].Selected = true;
        }
        finally
        {
            rows.EndUpdate();
            updating = false;
        }
        if (rows.SelectedItems.Count > 0)
            rows.SelectedItems[0].EnsureVisible();
        RefreshState();
    }
    void Jump()
    {
        int i = Row;
        if (i < 0 || !Active() || editing >= 0 || pending != null || Selection().Length != 0)
            return;
        var entry = findings[i].Plan.Entry;
        if (!Live.Belongs(db, entry))
            return;
        Destination = entry;
        Close();
    }
    void SelectRow()
    {
        int i = Row;
        var r = i < 0 ? null : findings[i];
        editTarget.Visible = Loaded && !ReadOnly && r != null && r.Editable;
        editTarget.Enabled = editTarget.Visible && pending == null;
        jump.Visible = Loaded && r != null && !r.Editable && r.Plan.Entry != null;
        jump.Enabled = pending == null && !findings.Any(x => x.Selected);
        detail.BackColor = Ui.Paper;
        if (r == null)
        {
            detail.Text = rows.Items.Count > 0 ? I18n.T("Zeile für Details wählen.", "Select a row for details.")
                          : different.Checked
                              ? I18n.T("Keine Unterschiede in dieser Auswahl.", "No differences in this selection.")
                              : I18n.T("Keine passenden OTP-Einträge.", "No matching OTP entries.");
            return;
        }
        var c = r.Plan;
        var e = c.Entry;
        if (!r.Good &&
            (!r.Allowed || (e != null && r.Editable && (!Vault.User(c.Account, e) || !Vault.Service(c.Account, e)))))
            detail.BackColor = Ui.Sand;
        var name = e == null ? (c.Account == null ? "" : c.Account.Label)
                             : Title(e) + "  ·  " + Login(e) + "  ·  " + Folder(e);
        detail.Text = r.Reason + "\r\n" + Clean(name) +
                      (Report && r.State == Finding.Invalid ? "" : "\r\n" + FindingRow.Parameters(c.Account));
        Btn(editTarget,
            e == null && !c.Create ? I18n.T("Ziel suchen …", "Find target …")
                                   : I18n.T("Ziel ändern …", "Change target …"),
            false);
    }
    Choice[] Selection()
    {
        return findings.Where(r => r.Selected && r.Allowed).Select(r => r.Plan).ToArray();
    }
    bool CanReview(Choice[] plan)
    {
        return !ReadOnly && !Applied && Loaded && camera == null && plan.Length > 0 &&
               plan.All(c => c.Create || c.Entry != null) &&
               !plan.Where(c => c.Entry != null).GroupBy(c => c.Entry.Uuid.ToHexString()).Any(g => g.Count() > 1) &&
               !plan.GroupBy(c => c.Account.Key, SeedComparer.Instance).Any(g => g.Count() > 1);
    }
}
}