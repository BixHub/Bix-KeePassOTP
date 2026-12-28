// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KeePassLib;
namespace OtpBridge
{
internal sealed partial class Wizard
{
    readonly Label caption = L(I18n.T("Erkannte Konten", "Detected accounts")), source = L(""), info = L(""),
                   hits = L("");
    readonly Button editTarget = new Button(), choose = new Button(), cancelPicker = new Button();
    readonly Panel picker = new Panel();
    readonly TreeView folders = new TreeView();
    readonly TextBox query = new TextBox();
    readonly ListView matches = new ListView();
    int editing = -1;
    bool building;
    sealed class Document
    {
        internal PwEntry Entry;
        internal string Name, User, Path, Domain, Search;
        internal int Rank;
    }
    readonly List<Document> catalog = new List<Document>();
    T Add<T>(T c, string id, int x, int y, int w, int h)
        where T : Control
    {
        c.Name = id;
        c.Bounds = new Rectangle(x, y, w, h);
        picker.Controls.Add(c);
        return c;
    }
    void SetupPicker()
    {
        picker.BackColor = Color.White;
        picker.Visible = false;
        Put(picker, 20, 90, 864, 528);
        Add(source, "source", 4, 0, 856, 39).Font = new Font(Font.FontFamily, 12, FontStyle.Bold);
        source.ForeColor = Teal;
        Add(L(I18n.T("Ordner inkl. Unterordner", "Folder and subfolders")), "", 4, 44, 217, 27);
        Add(L(I18n.T("Suche in Titel, Benutzername, Domain und Ordner", "Search title, username, domain and folder")),
            "", 230, 44, 473, 27);
        Add(query, "query", 230, 75, 487, 32).AccessibleName = I18n.T("Einträge suchen", "Search entries");
        query.MaxLength = 160;
        query.ShortcutsEnabled = false;
        var clear = Add(new Button(), "clearSearch", 725, 72, 134, 32);
        Btn(clear, I18n.T("Zurücksetzen", "Reset"), false);
        clear.Click += delegate
        {
            query.Clear();
            folders.SelectedNode = folders.Nodes[0];
            query.Focus();
        };
        Add(folders, "folders", 4, 75, 213, 303).AccessibleName =
            I18n.T("Ordner und Unterordner", "Folders and subfolders");
        folders.HideSelection = false;
        folders.ShowLines = false;
        folders.ShowNodeToolTips = true;
        folders.ItemHeight = 26;
        folders.Indent = 14;
        folders.BorderStyle = BorderStyle.FixedSingle;
        Add(matches, "matches", 230, 113, 629, 265).AccessibleName = I18n.T("Passende Einträge", "Matching entries");
        matches.View = View.Details;
        matches.MultiSelect = false;
        matches.FullRowSelect = true;
        matches.HideSelection = false;
        matches.ShowItemToolTips = true;
        matches.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        matches.SmallImageList = rows.SmallImageList;
        matches.Columns.Add(I18n.T("Titel", "Title"), 126);
        matches.Columns.Add(I18n.T("Benutzername", "Username"), 167);
        matches.Columns.Add(I18n.T("Ordner", "Folder"), 159);
        matches.Columns.Add("Domain", 153);
        Add(hits, "hits", 4, 381, 855, 27).ForeColor = Teal;
        Add(info, "info", 4, 410, 855, 52);
        info.BackColor = Color.FromArgb(238, 247, 247);
        info.Padding = new Padding(8, 0, 4, 0);
        Add(cancelPicker, "cancelPicker", 4, 472, 123, 39);
        Btn(cancelPicker, I18n.T("Zurück", "Back"), false);
        var remove = Add(new Button(), "removeTarget", 141, 472, 155, 39);
        Btn(remove, I18n.T("Ziel lösen", "Clear target"), false);
        var create = Add(new Button(), "newTarget", 310, 472, 245, 39);
        Btn(create, I18n.T("Neu im Hauptordner", "New entry in root folder"), false);
        Add(choose, "useTarget", 597, 472, 262, 39);
        Btn(choose, I18n.T("Als Ziel verwenden", "Use as target"), true);
        folders.AfterSelect += delegate
        {
            Filter();
        };
        query.TextChanged += delegate
        {
            Filter();
        };
        query.KeyDown += (sender, e) =>
        {
            if (e.KeyCode == Keys.Down && matches.Items.Count > 0)
            {
                e.SuppressKeyPress = true;
                matches.Focus();
                matches.Items[0].Selected = matches.Items[0].Focused = true;
            }
        };
        matches.SelectedIndexChanged += delegate
        {
            ShowResult();
        };
        matches.KeyDown += (sender, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                UseResult();
            }
        };
        matches.DoubleClick += delegate
        {
            UseResult();
        };
        choose.Click += delegate
        {
            UseResult();
        };
        cancelPicker.Click += delegate
        {
            FinishPicker(null, false, false);
        };
        remove.Click += delegate
        {
            FinishPicker(null, false, true);
        };
        create.Click += delegate
        {
            FinishPicker(null, true, true);
        };
    }
    TreeNode GroupNode(PwGroup g, Dictionary<PwGroup, TreeNode> nodes)
    {
        TreeNode node;
        if (nodes.TryGetValue(g, out node))
            return node;
        var parent = GroupNode(g.ParentGroup, nodes);
        node = parent.Nodes.Add(Clean(g.Name));
        node.Tag = g;
        node.ToolTipText = Clean(g.GetFullPath(" / ", true));
        nodes[g] = node;
        return node;
    }
    void OpenPicker()
    {
        int i = Row;
        if (i < 0 || editing >= 0 || pending != null || Applied || !batch.Complete || !StillActive())
            return;
        if (!findings[i].Editable)
            return;
        var c = findings[i].Plan;
        editing = i;
        building = true;
        source.Text = I18n.T("Ziel für  ", "Target for  ") + c.Account.Label;
        query.Clear();
        catalog.Clear();
        folders.BeginUpdate();
        try
        {
            folders.Nodes.Clear();
            var all = folders.Nodes.Add(I18n.T("Alle Ordner", "All folders"));
            var nodes = new Dictionary<PwGroup, TreeNode>();
            nodes.Add(initialRoot, all);
            foreach (var e in entries)
            {
                if (Vault.HasOtp(e))
                    continue;
                GroupNode(e.ParentGroup, nodes);
                var d = new Document { Entry = e, Name = Title(e), User = Login(e), Path = Folder(e),
                                       Domain = Vault.Host(e) };
                d.Search = String.Join("\n", d.Name, d.User, d.Path, d.Domain);
                d.Rank =
                    (e == c.Entry ? 8 : 0) + (Vault.Service(c.Account, e) ? 4 : 0) + (Vault.User(c.Account, e) ? 2 : 0);
                catalog.Add(d);
            }
            catalog.Sort((x, y) =>
                         {
                             int rank = y.Rank.CompareTo(x.Rank);
                             return rank != 0 ? rank
                                              : StringComparer.CurrentCultureIgnoreCase.Compare(x.Search, y.Search);
                         });
            all.Expand();
            folders.SelectedNode = all;
        }
        finally
        {
            folders.EndUpdate();
            building = false;
        }
        foreach (Control el in new Control[] { rows, editTarget, reset, apply, cancel, different, jump })
            el.Enabled = false;
        picker.BringToFront();
        picker.Visible = true;
        CancelButton = cancelPicker;
        Filter();
        query.Focus();
    }
    static bool Inside(PwGroup g, PwGroup folder)
    {
        if (folder == null)
            return true;
        for (; g != null; g = g.ParentGroup)
            if (g == folder)
                return true;
        return false;
    }
    void Filter()
    {
        if (building || editing < 0)
            return;
        var words = query.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        var folder = folders.SelectedNode == null ? null : folders.SelectedNode.Tag as PwGroup;
        int n = 0;
        ListViewItem current = null;
        matches.BeginUpdate();
        try
        {
            matches.Items.Clear();
            foreach (var d in catalog)
            {
                if (!Inside(d.Entry.ParentGroup, folder) ||
                    !words.All(w => d.Search.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))
                    continue;
                if (++n > 300)
                    continue;
                var row = new ListViewItem(new[] { d.Name, d.User, d.Path, d.Domain });
                row.Tag = d.Entry;
                row.ToolTipText = TargetInfo(d.Entry);
                if (d.Entry == findings[editing].Plan.Entry)
                {
                    current = row;
                    row.BackColor = Color.FromArgb(213, 245, 236);
                }
                matches.Items.Add(row);
            }
            if (current != null && words.Length == 0 && folder == null)
                current.Selected = current.Focused = true;
        }
        finally
        {
            matches.EndUpdate();
        }
        hits.Text = (n == 0    ? I18n.T("Keine Treffer. Filter ändern oder zurücksetzen.",
                                        "No matches. Change or reset the filters.")
                     : n > 300 ? I18n.T("300 von " + n + " Treffern · Suche eingrenzen.",
                                        "300 of " + n + " matches · Narrow your search.")
                               : n + I18n.T(" Treffer", n == 1 ? " match" : " matches")) +
                    I18n.T("     ·     Einträge mit OTP sind ausgeblendet.", "     ·     Entries with OTP are hidden.");
        ShowResult();
    }
    PwEntry SelectedResult
    {
        get {
            return matches.SelectedItems.Count == 1 ? matches.SelectedItems[0].Tag as PwEntry : null;
        }
    }
    void ShowResult()
    {
        var e = SelectedResult;
        choose.Enabled = e != null;
        Btn(choose, I18n.T("Als Ziel verwenden", "Use as target"), e != null);
        bool mismatch = e != null && editing >= 0 && !Vault.User(findings[editing].Plan.Account, e);
        info.BackColor = mismatch ? Color.FromArgb(255, 241, 213) : Color.FromArgb(238, 247, 247);
        info.Text =
            e == null ? I18n.T("Treffer markieren oder doppelklicken. Die Suche selbst ändert keine Zuordnung.",
                               "Select or double-click a match. Searching alone does not change the mapping.")
                      : (mismatch ? I18n.T("Benutzername weicht ab:   ", "Username mismatch:   ") : "") + TargetInfo(e);
    }
    void UseResult()
    {
        var e = SelectedResult;
        if (e != null && !Vault.HasOtp(e))
            FinishPicker(e, false, true);
    }
    void FinishPicker(PwEntry entry, bool create, bool change)
    {
        int i = editing;
        if (i < 0 || pending != null || !StillActive())
            return;
        var c = findings[i].Plan;
        editing = -1;
        if (change && (entry != c.Entry || create != c.Create))
        {
            var updated = FindingRow.Manual(c.Account, entry, create);
            findings[i] = findings[i].State == Finding.Duplicate ? updated.MarkRepeated() : updated;
            RenderRows(i);
        }
        picker.Visible = false;
        matches.Items.Clear();
        folders.Nodes.Clear();
        query.Clear();
        catalog.Clear();
        info.Text = source.Text = "";
        CancelButton = cancel;
        rows.Enabled = cancel.Enabled = true;
        SelectRow();
        RefreshState();
        rows.Focus();
    }
}
}