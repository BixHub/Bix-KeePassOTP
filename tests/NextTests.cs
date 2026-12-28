// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using KeePassLib;
using KeePassLib.Keys;
using KeePassLib.Security;
using KeePassLib.Serialization;
using OtpBridge;
partial class Tests
{
    static void RepeatedKeyPicker(PwDatabase db)
    {
        using (var form = new Wizard(db))
        {
            form.Show();
            Application.DoEvents();
            form.Received(
                Decoder.Parse(Fixture.Page(0, 1, 7, Fixture.Item("First", "one"), Fixture.Item("Second", "two"))));
            Application.DoEvents();
            var table = Find<ListView>(form, "results");
            const string warning = "Schlüssel mehrfach in der Quelle";
            Press(form, "editTarget");
            Press(form, "newTarget");
            Check(table.Items[0].SubItems[1].Text == "Mehrfach" && table.Items[0].ToolTipText.Contains(warning),
                  "creating a target retains the repeated-key warning");
            table.Items[0].Checked = true;
            Application.DoEvents();
            Check(form.ReadyToCommit, "one explicitly selected copy is reviewable");
            Press(form, "editTarget");
            Find<ListView>(form, "matches").Items[0].Selected = true;
            Application.DoEvents();
            Press(form, "useTarget");
            Check(!table.Items[0].Checked && !form.ReadyToCommit && table.Items[0].SubItems[1].Text == "Mehrfach" &&
                      table.Items[0].ToolTipText.Contains(warning) &&
                      table.Items[0].ToolTipText.Contains("Benutzername weicht ab"),
                  "remapping clears consent and retains both duplicate and mismatch warnings");
            table.Items[1].Selected = true;
            Application.DoEvents();
            Press(form, "editTarget");
            Press(form, "newTarget");
            table.Items[0].Checked = table.Items[1].Checked = true;
            Application.DoEvents();
            Check(table.CheckedItems.Count == 2 && !form.ReadyToCommit,
                  "distinct targets cannot make a repeated key reviewable twice");
            table.Items[1].Checked = false;
            Application.DoEvents();
            Press(form, "review");
            var summary = Find<TextBox>(form, "summary").Text;
            Check(summary.Contains("First") && !summary.Contains("Second") && summary.Contains("Benutzername weicht ab"),
                  "review includes only the selected copy and its mismatch warning");
            Press(form, "discard");
        }
    }
    static void NextTests()
    {
        Check(System.Globalization.CultureInfo.CurrentUICulture.Name == "de-DE", "German UI for status checks");
        using (var tools = new OtpBridgeExt().GetMenuItem(KeePass.Plugins.PluginMenuType.Main))
            Check(new[] { "import", "health", "verify", "migrate", "settings" }.All(
                      id => tools.DropDownItems.ContainsKey(id)),
                  "single tools menu for import, verification, inventory and migration");
        var dir = Path.Combine(Path.GetTempPath(), "BridgeCompare-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var io = IOConnectionInfo.FromPath(Path.Combine(dir, "Example.kdbx"));
        var k = new CompositeKey();
        k.AddUserKey(new KcpPassword("Public fixture only"));
        var db = new PwDatabase();
        db.New(io, k);
        var data = Decoder.Parse(Fixture.Example()).Accounts;
        var a = data[0];
        var b = data[1];
        var item = new PwEntry(true, true);
        db.RootGroup.AddEntry(item, true);
        item.Strings.Set("Title", new ProtectedString(false, a.Issuer));
        item.Strings.Set("UserName", new ProtectedString(false, a.Name));
        db.Save(null);
        RepeatedKeyPicker(db);
        Vault.Apply(db, new[] { new Choice(a, item, false) }, false);
        db.Save(null);
        db.Close();
        db.Open(io, k, null);
        item = db.RootGroup.Entries.GetAt(0);
        Reject(() => Vault.Apply(db, new[] { new Choice(a, null, true) }, false),
               "reopen + rescan: same seed cannot be added twice");
        Reject(() => Vault.Apply(db,
                                 new[] { new Choice(b, null, true),
                                         new Choice(Decoder.Parse(Fixture.Example()).Accounts[1], null, true) },
                                 false),
               "same seed in one plan refused");
        Check(!db.Modified && Directory.GetFiles(dir).Length == 2, "duplicate plans refused before backup");
        using (var form = new Wizard(db))
        {
            form.Show();
            Application.DoEvents();
            form.Received(Decoder.Parse(Fixture.Example()));
            Application.DoEvents();
            var table = form.Controls.OfType<ListView>().Single();
            Check(table.Items[0].SubItems[1].Text == "Identisch", "second scan compares the saved native profile");
            table.Items[0].Checked = true;
            Application.DoEvents();
            Check(!form.ReadyToCommit && table.CheckedItems.Count == 0, "existing key is read-only");
            var only = Find<CheckBox>(form, "differences");
            only.Checked = true;
            Application.DoEvents();
            Check(table.Items.Count == 1 && table.Items[0].Text.Contains("Nord"),
                  "difference filter keeps matching row identity");
            table.Items[0].Selected = true;
            Application.DoEvents();
            Press(form, "editTarget");
            Press(form, "newTarget");
            table.Items[0].Checked = true;
            Application.DoEvents();
            Func<Button, System.Drawing.Rectangle> area = button => button.RectangleToScreen(button.ClientRectangle);
            var reviewArea = area(Find<Button>(form, "review"));
            var resetArea = area(Find<Button>(form, "reset"));
            Press(form, "review");
            var confirm = Find<Button>(form, "confirm");
            var back = Find<Button>(form, "back");
            Check(confirm.Visible && back.Visible && !reviewArea.IntersectsWith(area(confirm)) &&
                      !reviewArea.IntersectsWith(area(back)),
                  "double-clicking review cannot confirm or go back");
            Check(!resetArea.IntersectsWith(area(back)), "double-clicking back cannot reset the selection");
            var discard = area(Find<Button>(form, "discard"));
            Check(!area(confirm).IntersectsWith(area(back)) && !area(confirm).IntersectsWith(discard) &&
                      !area(back).IntersectsWith(discard),
                  "review actions do not overlap");
            Check(Find<TextBox>(form, "summary").Text.Contains("Nord") &&
                      !Find<TextBox>(form, "summary").Text.Contains("Atlas"),
                  "filtered plan contains the correct account only");
            Press(form, "discard");
        }
        using (var form = new Wizard(db, false, Flow.Health))
        {
            form.Show();
            Application.DoEvents();
            var table = Find<ListView>(form, "results");
            Check(!table.CheckBoxes && table.Items.Count == 1 && !form.ReadyToCommit, "health is read-only");
            var filter = Find<TextBox>(form, "finder");
            filter.Text = "Nonexistent";
            Application.DoEvents();
            Check(table.Items.Count == 0, "filter inventory");
            filter.Text = "Atlas";
            Application.DoEvents();
            Check(table.Items.Count == 1, "reset filtered inventory");
            Press(form, "jump");
            Check(form.Destination == item && !db.Modified, "jump to matching entry, no changes");
        }
        using (var form = new Wizard(db, false, Flow.Verify))
        {
            form.Show();
            Application.DoEvents();
            form.Received(Decoder.Parse(Fixture.Example()));
            Application.DoEvents();
            var table = Find<ListView>(form, "results");
            Check(!table.CheckBoxes && table.Items[0].SubItems[1].Text == "Identisch" && !form.ReadyToCommit &&
                      !db.Modified,
                  "verification after reopening never writes");
            form.Close();
        }
        var inv = new Inventory(Vault.Entries(db));
        var opaque = new PwEntry(true, true);
        opaque.CustomData.Set("KeePassOTP.EntryUUID", "synthetic");
        Check(Vault.HasOtp(opaque), "plugin-only OTP references block import even without a regular field");
        item.CustomData.Set("KeePassOTP.EntryUUID", "synthetic");
        Check(!new Profile(item).Native, "mixed native and custom-data profile not reported as verified");
        item.CustomData.Remove("KeePassOTP.EntryUUID");
        var changed = Decoder.Parse(Fixture.Example()).Accounts[0];
        changed.Period = 45;
        Check(FindingRow.Compare(inv, changed, Vault.Entries(db), null, true).State == Finding.Parameters,
              "same key with changed period is not identical");
        changed.Period = a.Period;
        changed.Name = "alias";
        Check(FindingRow.Compare(inv, changed, Vault.Entries(db), null, true).State == Finding.Elsewhere,
              "renamed login needs review");
        changed.Name = a.Name;
        changed.Key = b.Key;
        Check(FindingRow.Compare(inv, changed, Vault.Entries(db), null, false).State == Finding.Conflict,
              "different key at known target");
        var old = new PwEntry(true, true);
        db.RootGroup.AddEntry(old, true);
        old.Strings.Set("Title", new ProtectedString(false, "Example"));
        old.Strings.Set("UserName", new ProtectedString(false, "alice"));
        old.Strings.Set("Password", new ProtectedString(true, "fixture only"));
        old.Strings.Set("Notes", new ProtectedString(false, "leave alone"));
        const string uri =
            "otpauth://totp/Example:alice?secret=JBSWY3DPEHPK3PXP&issuer=Example&digits=7&period=45&algorithm=SHA256";
        old.Strings.Set("otp", new ProtectedString(true, uri));
        db.Save(null);
        var original = File.ReadAllBytes(io.Path);
        using (var form = new Wizard(db, false, Flow.Migrate))
        {
            form.Show();
            Application.DoEvents();
            var table = Find<ListView>(form, "results");
            Check(table.Items.Count == 1 && !form.ReadyToCommit && table.CheckedItems.Count == 0,
                  "only legacy rows offered, opt in");
            table.Items[0].Checked = true;
            Application.DoEvents();
            Press(form, "review");
            var text = Find<TextBox>(form, "summary").Text;
            Check(text.Contains("otp") && !text.Contains("JBSWY") && !text.Contains("fixture only"),
                  "legacy preview names fields not credentials");
            Press(form, "discard");
            Check(!db.Modified && old.History.UCount == 0 && Directory.GetFiles(dir).Length == 2,
                  "discard legacy plan without backup or mutation");
        }
        using (var form = new Wizard(db, false, Flow.Migrate))
        {
            form.Show();
            Application.DoEvents();
            Find<ListView>(form, "results").Items[0].Checked = true;
            Application.DoEvents();
            Press(form, "review");
            old.Strings.Set("otp", new ProtectedString(true, uri.Replace("45", "60")));
            Press(form, "confirm");
            Check(!form.Applied && !db.Modified && Directory.GetFiles(dir).Length == 2,
                  "changed legacy source blocks confirmation before backup");
            form.Close();
        }
        old.Strings.Set("otp", new ProtectedString(true, uri));
        using (var form = new Wizard(db, false, Flow.Migrate))
        {
            form.Show();
            Application.DoEvents();
            Find<ListView>(form, "results").Items[0].Checked = true;
            Application.DoEvents();
            Press(form, "review");
            Press(form, "confirm");
            Check(form.Applied && db.Modified && original.SequenceEqual(File.ReadAllBytes(form.BackupPath)) &&
                      original.SequenceEqual(File.ReadAllBytes(io.Path)),
                  "legacy conversion: encrypted backup and no autosave");
        }
        db.Save(null);
        db.Close();
        db.Open(io, k, null);
        old = db.RootGroup.Entries.GetAt(1);
        Check(!old.Strings.Exists("otp") && old.History.GetAt(0).Strings.ReadSafe("otp") == uri &&
                  old.Strings.ReadSafe("Password") == "fixture only" && old.Strings.ReadSafe("Notes") == "leave alone",
              "legacy conversion preserves history, password and unrelated fields");
        var profile = new Profile(old);
        Check(profile.Native && profile.Data.Period == 45 && profile.Data.Length == 7 &&
                  profile.Data.Algorithm == "HMAC-SHA-256" && Live.Code(db, old).Length == 7,
              "legacy configuration usable natively after reopening");
        var imported = ReadBackup(
            @"{'services':[{'name':'Example','secret':'JBSWY3DPEHPK3PXP','otp':{'account':'alice','issuer':'Example'," +
            @"'tokenType':'TOTP','algorithm':'SHA256','period':45,'digits':7}}],'schemaVersion':4}");
        using (var form = new Wizard(db, false, Flow.Verify))
        {
            form.Show();
            Application.DoEvents();
            form.Received(imported);
            Application.DoEvents();
            Check(Find<ListView>(form, "results").Items[0].SubItems[1].Text == "Identisch" && !db.Modified,
                  "2FAS verification matches legacy conversion without writing");
            form.Close();
        }
        using (var form = new Wizard(db, false, Flow.Verify))
        {
            form.Show();
            Application.DoEvents();
            form.Received(
                Decoder.Parse(Fixture.Page(0, 1, 7, Fixture.Item("Atlas", a.Name), Fixture.Item("Atlas", a.Name))));
            Application.DoEvents();
            Check(
                Find<ListView>(form, "results").Items.Cast<ListViewItem>().All(r => r.SubItems[1].Text == "Mehrfach") &&
                    form.PreviewCount == 2,
                "repeated source is not two independently verified accounts");
            form.Close();
        }
        db.Close();
        foreach (string f in Directory.GetFiles(dir))
            File.Delete(f);
        Directory.Delete(dir);
    }
}