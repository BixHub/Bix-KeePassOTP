// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using OtpBridge;
partial class Tests
{
    static string FrameAdvice(Color color)
    {
        using (var camera = new Camera()) using (var image = new Bitmap(320, 240))
        {
            using (var g = Graphics.FromImage(image)) g.Clear(color);
            typeof(Camera)
                .GetMethod("Frame", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(camera, new object[] { null, new AForge.Video.NewFrameEventArgs(image) });
            return camera.Advice;
        }
    }
    static void InputTests()
    {
        var left = new Rectangle(-1920, -100, 1920, 1080);
        Check(Inputs.Fits(new Rectangle(-600, -30, 500, 500), left) && !Inputs.Fits(left, left) &&
                  !Inputs.Fits(new Rectangle(-20, 0, 100, 100), left) &&
                  !Inputs.Fits(new Rectangle(-600, 0, 1, 200), left) &&
                  !Inputs.Fits(new Rectangle(0, 0, 4000, 3000), new Rectangle(0, 0, 5000, 5000)),
              "negative coordinates allowed, but not full monitor, out-of-bounds, tiny or oversized captures");
        string dark = FrameAdvice(Color.Black), light = FrameAdvice(Color.White), flat = FrameAdvice(Color.Gray);
        Check(!String.IsNullOrEmpty(dark) && !String.IsNullOrEmpty(light) && !String.IsNullOrEmpty(flat) &&
                  dark != light && light != flat && flat != dark,
              "camera distinguishes dark, bright and low contrast guides");
        using (var owner = new Form())
        {
            owner.Show();
            int copies = 0;
            Rectangle copied = Rectangle.Empty;
            Action<Graphics, Rectangle> synthetic = (g, area) =>
            {
                ++copies;
                copied = area;
                using (var qr = Fixture.Image()) g.DrawImage(qr, 0, 0, area.Width, area.Height);
            };
            owner.BeginInvoke((Action)delegate {
                var overlay = Application.OpenForms.Cast<Form>().Single(f => f.Modal);
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var origin = overlay.PointToClient(Screen.PrimaryScreen.Bounds.Location);
                typeof(Control)
                    .GetMethod("OnMouseDown", flags)
                    .Invoke(overlay, new object[] { new MouseEventArgs(MouseButtons.Left, 1, origin.X + 415,
                                                                       origin.Y + 420, 0) });
                typeof(Control)
                    .GetMethod("OnMouseUp", flags)
                    .Invoke(overlay,
                            new object[] { new MouseEventArgs(MouseButtons.Left, 1, origin.X + 15, origin.Y + 20, 0) });
                if (overlay.DialogResult == DialogResult.None)
                    overlay.Close();
            });
            var snip = Inputs.SelectRegion(owner, () => true, synthetic);
            var desktop = Screen.PrimaryScreen.Bounds;
            Check(copies == 1 && copied == new Rectangle(desktop.Left + 15, desktop.Top + 20, 400, 400) &&
                      snip != null && snip.Accounts.Count == 2,
                  "reverse drag reads one bounded synthetic region");
            owner.BeginInvoke((Action)delegate {
                var overlay = Application.OpenForms.Cast<Form>().Single(f => f.Modal);
                typeof(Control)
                    .GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(overlay, new object[] { new KeyEventArgs(Keys.Escape) });
                if (overlay.DialogResult == DialogResult.None)
                    overlay.Close();
            });
            Check(Inputs.SelectRegion(owner, () => true, synthetic) == null && copies == 1,
                  "cancel selection without reading pixels");
            bool unlocked = true;
            owner.BeginInvoke((Action)delegate { unlocked = false; });
            Check(Inputs.SelectRegion(owner, () => unlocked, synthetic) == null && copies == 1,
                  "lock cancels selection without reading pixels");
            Check(Inputs.Manual(owner, () => false, "", "") == null && Inputs.Snip(owner, () => false) == null,
                  "inactive owner never opens an input dialog");
            bool masked = false, retried = false;
            Form dialog = null;
            owner.BeginInvoke((Action)delegate {
                dialog = Application.OpenForms.Cast<Form>().Single(f => f.Modal);
                var secret = (TextBox)dialog.Controls["secret"];
                masked = secret.UseSystemPasswordChar && !secret.ShortcutsEnabled && !secret.AllowDrop;
                secret.Text = "bad&digits=6";
                ((Button)dialog.AcceptButton).PerformClick();
                retried = dialog.Visible && dialog.DialogResult == DialogResult.None &&
                          !dialog.Controls["warning"].Text.Contains(secret.Text);
                secret.Text = "JBSW Y3DP EHPK 3PXP";
                foreach (string invalid in new[] { "4", "301", "30&counter=0" })
                {
                    dialog.Controls["period"].Text = invalid;
                    ((Button)dialog.AcceptButton).PerformClick();
                    retried &= dialog.DialogResult == DialogResult.None;
                }
                dialog.Controls["period"].Text = "45";
                ((ComboBox)dialog.Controls["digits"]).SelectedItem = "8";
                ((ComboBox)dialog.Controls["algorithm"]).SelectedItem = "SHA256";
                ((Button)dialog.AcceptButton).PerformClick();
                if (dialog.Visible && dialog.DialogResult == DialogResult.None)
                    dialog.Close();
            });
            var page = Inputs.Manual(owner, () => true, "Store & Co", "a?b#c");
            Check(masked && retried && dialog.IsDisposed, "masked manual entry rejects bad key and disposes");
            var a = page.Accounts.Single();
            Check(a.Key.IsProtected && a.Key.ReadString() == "JBSWY3DPEHPK3PXP" && a.Issuer == "Store & Co" &&
                      a.Name == "a?b#c" && a.Length == 8 && a.Period == 45 && a.Algorithm == "HMAC-SHA-256",
                  "manual fields preserved and parsed as one protected TOTP account");
            bool active = true;
            owner.BeginInvoke((Action)delegate { active = false; });
            Check(Inputs.Manual(owner, () => active, "", "") == null, "invalidate while modal cancels manual entry");
        }
        var data = new DataObject();
        data.SetData(DataFormats.Text, "example.png");
        Check(Inputs.DroppedFile(null) == null && Inputs.DroppedFile(data) == null, "drop refuses non-files");
        using (var stream = new System.IO.MemoryStream())
        {
            data.SetData(DataFormats.FileDrop, false, stream);
            Check(Inputs.DroppedFile(data) == null, "drop refuses streams");
        }
        data.SetData(DataFormats.FileDrop, false, new[] { "one.png", "two.jpg" });
        Check(Inputs.DroppedFile(data) == null, "drop refuses multiple files");
        data.SetData(DataFormats.FileDrop, false, new[] { "one.png" });
        Check(Inputs.DroppedFile(data) == "one.png", "one file path forwarded for Picture.Load validation");
    }
}
