// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using KeePass.UI;
using KeePass.App;
using KeePass.App.Configuration;
using KeePassLib;
namespace OtpBridge
{
internal sealed class CodeColumn : ColumnProvider
{
    const string Name = "2FA", Mask = "••• •••";
    readonly Action<PwEntry> copy;
    internal CodeColumn(Action<PwEntry> onCopy)
    {
        copy = onCopy;
    }
    public override string[] ColumnNames
    {
        get {
            return new[] { Name };
        }
    }
    public override bool SupportsCellAction(string column)
    {
        return column == Name;
    }
    public override void PerformCellAction(string column, PwEntry entry)
    {
        if (column == Name && Live.Has(entry))
            copy(entry);
    }
    // KeePass may query this outside its entry list. Only paint codes in visible rows.
    public override string GetCellData(string column, PwEntry entry)
    {
        return column == Name && Live.Has(entry) ? Mask : "";
    }
    internal static void Refresh(ListView list, List<AceColumn> layout, PwDatabase db, bool mask)
    {
        if (list == null || list.IsDisposed || !list.IsHandleCreated || layout.Count != list.Columns.Count ||
            list.Items.Count == 0)
            return;
        int index = layout.FindIndex(c => c.Type == AceColumnType.PluginExt && c.CustomName == Name);
        if (index < 0 || list.Columns[index].Text != layout[index].GetDisplayName())
            return;
        bool hide = mask || layout[index].HideWithAsterisks || !AppPolicy.Current.UnhidePasswords;
        if (!hide && (!list.Visible || list.Columns[index].Width == 0 || db == null || !db.IsOpen))
            return;
        var first = hide ? null : list.TopItem;
        int start = first == null ? 0 : first.Index;
        for (int i = start; i < list.Items.Count; i++)
        {
            var row = list.Items[i];
            if (!hide && row.Bounds.Top >= list.ClientSize.Height)
                break;
            if (!hide && row.Bounds.Bottom <= 0)
                continue;
            var tag = row.Tag as PwListItem;
            if (tag == null || row.SubItems.Count <= index)
                continue;
            var e = tag.Entry;
            string text = "";
            if (Live.Has(e))
            {
                text = Mask;
                if (!hide)
                {
                    long t;
                    string code = Live.Code(db, e, out t);
                    int left = code == "" ? 0 : Live.Remaining(t, Live.Period(e));
                    text = code == ""
                               ? "—"
                               : Live.Format(code) + "   " + (left <= 5 ? "! " : "") + left.ToString("00") + " s";
                }
            }
            if (row.SubItems[index].Text != text)
                row.SubItems[index].Text = text;
        }
    }
}
}
