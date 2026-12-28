// SPDX-License-Identifier: GPL-3.0-or-later
// Only run this clipboard exercise from the disposable Xvfb integration runner.
using System;
using System.Linq;
using System.Windows.Forms;
using System.IO;
using KeePassLib;
using KeePassLib.Keys;
using KeePassLib.Security;
using KeePassLib.Serialization;
using KeePass.UI;
using KeePass.Plugins;
using OtpBridge;
partial class Tests
{
    static void SmartTests()
    {
        if (Path.DirectorySeparatorChar != '/' || Environment.GetEnvironmentVariable("OTP_TEST_XVFB") != "yes")
            throw new Exception("Requires disposable Xvfb");
        using (var mw = new KeePass.Forms.MainForm()) using (var pane = new Form())
        {
            var db = mw.ActiveDatabase;
            var key = new CompositeKey();
            key.AddUserKey(new KcpPassword("test-only"));
            db.New(IOConnectionInfo.FromPath(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".kdbx")), key);
            var e = ExampleEntry(db, Decoder.Parse(Fixture.Example()).Accounts.First());
            e.Strings.Set("TimeOtp-Length", new ProtectedString(false, "7"));
            e.Strings.Set("TimeOtp-Period", new ProtectedString(false, "5"));
            var fake = new DummyHost { Window = mw, Db = db };
            fake.Settings.SetBool("OtpBridge.SmartCopy", true);
            var plugin = new OtpBridgeExt();
            Check(plugin.Initialize((IPluginHost)fake.GetTransparentProxy()), "Smart Copy host");
            var list = (ListView)mw.Controls.Find("m_lvEntries", true).Single();
            pane.Controls.Add(list);
            list.Columns.Clear();
            list.Columns.Add("Title", 160);
            list.Dock = DockStyle.Fill;
            var row = list.Items.Add("Synthetic");
            row.Tag = new PwListItem(e);
            pane.Show();
            row.Selected = true;
            list.Focus();
            Application.DoEvents();
            try
            {
                using (var menu = plugin.GetMenuItem(PluginMenuType.Entry))
                {
                    foreach (string test in new[] { "cancel", "deactivate", "settings", "selection", "entry", "key",
                                                    "database", "policy", "viewer", "rollover", "lock" })
                    {
                        row.Selected = true;
                        fake.Db = db;
                        fake.Settings.SetBool("OtpBridge.SmartCopy", true);
                        e.Strings.Set("TimeOtp-Length", new ProtectedString(false, "7"));
                        Clipboard.SetText("untouched");
                        while (Live.Remaining(Live.Now, 5) < 2 || Live.Remaining(Live.Now, 5) == 5)
                        {
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(20);
                        }
                        long start = Live.Now / 5;
                        bool seen = false;
                        using (var probe = new Timer { Interval = 80 })
                        {
                            probe.Tick += delegate
                            {
                                var w = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Name == "smartCopy");
                                if (w == null)
                                {
                                    var viewer = Application.OpenForms.OfType<Display>().FirstOrDefault();
                                    if (viewer != null && test == "viewer")
                                        Find<Button>(viewer, "copy").PerformClick();
                                    return;
                                }
                                probe.Stop();
                                seen = w.Visible && w.Modal && Clipboard.GetText() == "untouched" &&
                                       Find<Label>(w, "countdown").Text.Any(Char.IsDigit);
                                switch (test)
                                {
                                case "viewer":
                                case "cancel":
                                    Find<Button>(w, "cancel").PerformClick();
                                    break;
                                case "deactivate":
                                    typeof(Form)
                                        .GetMethod("OnDeactivate", System.Reflection.BindingFlags.Instance |
                                                                       System.Reflection.BindingFlags.NonPublic)
                                        .Invoke(w, new object[] { EventArgs.Empty });
                                    break;
                                case "settings":
                                    fake.Settings.SetBool("OtpBridge.SmartCopy", false);
                                    break;
                                case "selection":
                                    row.Selected = false;
                                    break;
                                case "entry":
                                    e.Strings.Set("TimeOtp-Length", new ProtectedString(false, "8"));
                                    break;
                                case "key":
                                    e.Strings.Set(
                                        "TimeOtp-Secret-Base32",
                                        new ProtectedString(true, e.Strings.ReadSafe("TimeOtp-Secret-Base32")));
                                    break;
                                case "policy":
                                    KeePass.App.AppPolicy.Current.CopyToClipboard = false;
                                    break;
                                case "database":
                                    fake.Db = new PwDatabase();
                                    break;
                                case "lock":
                                    db.Close();
                                    break;
                                }
                            };
                            probe.Start();
                            bool allowed = KeePass.App.AppPolicy.Current.CopyToClipboard;
                            try
                            {
                                menu.DropDownItems[test == "viewer" ? "showCode" : "copyCode"].PerformClick();
                            }
                            finally
                            {
                                KeePass.App.AppPolicy.Current.CopyToClipboard = allowed;
                            }
                        }
                        Check(seen, "visible Smart Copy countdown before clipboard: " + test);
                        if (test == "rollover")
                        {
                            string text = Clipboard.GetText();
                            Check(Live.Now / 5 == start + 1 && text.Length == 7 && text == Live.Code(db, e),
                                  "Smart Copy waits for fresh native digits");
                        }
                        else
                            Check(Clipboard.GetText() == "untouched", "Smart Copy cancelled: " + test);
                    }
                }
            }
            finally
            {
                Clipboard.Clear();
                plugin.Terminate();
                if (db.IsOpen)
                    db.Close();
            }
        }
    }
}
