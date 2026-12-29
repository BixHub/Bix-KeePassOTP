// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Drawing;
using System.Windows.Forms;
using KeePass.UI;
namespace OtpBridge
{
internal static class Inputs
{
    internal static string DroppedFile(IDataObject data)
    {
        try
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop, false))
                return null;
            var paths = data.GetData(DataFormats.FileDrop, false) as string[];
            return paths != null && paths.Length == 1 && !String.IsNullOrWhiteSpace(paths[0]) ? paths[0] : null;
        }
        catch (Exception)
        {
            return null;
        } // A foreign OLE provider can fail during the drag.
    }

    sealed class Dialog : Form, IGwmWindow
    {
        public bool CanCloseWithoutDataLoss
        {
            get {
                return true;
            }
        }
        internal Dialog()
        {
            ShowInTaskbar = MinimizeBox = MaximizeBox = false;
            ForeColor = Ui.Ink;
            BackColor = Color.White;
        }
        internal bool Run(Form owner, Func<bool> active)
        {
            if (!active())
                return false;
            using (var watch = new Timer { Interval = 150 })
            {
                watch.Tick += delegate
                {
                    if (!active())
                        DialogResult = DialogResult.Cancel;
                };
                GlobalWindowManager.AddWindow(this, this);
                try
                {
                    watch.Start();
                    return ShowDialog(owner) == DialogResult.OK && active();
                }
                finally
                {
                    GlobalWindowManager.RemoveWindow(this);
                }
            }
        }
        internal void Place(Control control, int x, int y, int width, int height)
        {
            control.SetBounds(x, y, width, height);
            Controls.Add(control);
        }
        internal void Field(Control control, string label, int x, int y, int width)
        {
            Place(new Label { Text = label, ForeColor = Ui.Muted }, x, y, width, 24);
            Place(control, x, y + 25, width, 30);
        }
    }

    sealed class TypedField : TextBox
    {
        internal TypedField(string name, string value)
        {
            Name = name;
            Text = value ?? "";
            ShortcutsEnabled = false;
            AllowDrop = false;
        }
        protected override void WndProc(ref Message m)
        {
            // Block WM_CONTEXTMENU and WM_CUT / WM_COPY / WM_PASTE, including Shift+Insert.
            if (m.Msg == 0x7B || (m.Msg >= 0x300 && m.Msg <= 0x302))
                return;
            base.WndProc(ref m);
        }
    }
    static ComboBox Options(string name, params string[] choices)
    {
        var box = new ComboBox { Name = name, DropDownStyle = ComboBoxStyle.DropDownList };
        box.Items.AddRange(choices);
        box.SelectedIndex = 0;
        return box;
    }
    static Page ParseFields(string issuer, string login, string key, string algorithm, string digits, string period)
    {
        int seconds = 0;
        Refusal.Require(issuer.Length <= 200 && login.Length <= 200 && login.Length > 0 && !login.Contains(":") &&
                        key.Length <= 512 && (algorithm == "SHA1" || algorithm == "SHA256" || algorithm == "SHA512") &&
                        (digits == "6" || digits == "7" || digits == "8") &&
                        Int32.TryParse(period, System.Globalization.NumberStyles.None,
                                       System.Globalization.CultureInfo.InvariantCulture, out seconds) &&
                        seconds >= 5 && seconds <= 300);
        return Decoder.Parse("otpauth://totp/" + Uri.EscapeDataString(login) + "?secret=" + Uri.EscapeDataString(key) +
                             (issuer.Length == 0 ? "" : "&issuer=" + Uri.EscapeDataString(issuer)) +
                             "&algorithm=" + algorithm + "&digits=" + digits +
                             "&period=" + seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
    internal static Page Manual(Form owner, Func<bool> active, string issuer, string login)
    {
        if (!active())
            return null;
        using (var font = new Font("Segoe UI", 10)) using (
            var form = new Dialog { Text = I18n.T(Ui.ProductName + "  /  Schlüssel eingeben", Ui.ProductName + "  /  Enter key"),
                                    FormBorderStyle = FormBorderStyle.FixedDialog,
                                    StartPosition = FormStartPosition.CenterParent, Font = font,
                                    AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
                                    AutoScroll = true, ClientSize = new Size(520, 378) })
        {
            var service = new TypedField("issuer", issuer);
            var user = new TypedField("login", login);
            var secret = new TypedField("secret", "") { UseSystemPasswordChar = true, ImeMode = ImeMode.Disable };
            var algorithm = Options("algorithm", "SHA1", "SHA256", "SHA512");
            var digits = Options("digits", "6", "7", "8");
            var period = new TypedField("period", "30");
            form.Field(service, I18n.T("Dienst (optional)", "Service (optional)"), 22, 18, 210);
            form.Field(user, I18n.T("Konto", "Account"), 246, 18, 252);
            form.Field(secret,
                       I18n.T("TOTP-Schlüssel (Base32)  ·  nicht der aktuelle Code",
                              "TOTP key (Base32)  ·  not the current code"),
                       22, 89, 476);
            form.Field(algorithm, I18n.T("Algorithmus", "Algorithm"), 22, 160, 155);
            form.Field(digits, I18n.T("Stellen", "Digits"), 191, 160, 106);
            form.Field(period, I18n.T("Intervall (5–300 s)", "Period (5–300 s)"), 311, 160, 187);
            var warning = new Label { Name = "warning", ForeColor = Ui.Muted,
                                      Text = I18n.T("Schlüssel von Hand eingeben. Leerzeichen sind erlaubt.",
                                                    "Type the key by hand. Spaces are allowed.") };
            form.Place(warning, 22, 235, 476, 62);
            var cancel = new Button { DialogResult = DialogResult.Cancel };
            var submit = new Button();
            Ui.Button(cancel, I18n.T("Abbrechen", "Cancel"), false);
            Ui.Button(submit, I18n.T("Zur Vorschau", "Preview"), true);
            form.Place(cancel, 22, 315, 145, 42);
            form.Place(submit, 318, 315, 180, 42);
            form.CancelButton = cancel;
            form.AcceptButton = submit;
            form.ActiveControl = user.TextLength == 0 ? user : secret;
            Page result = null;
            submit.Click += delegate
            {
                if (!active())
                {
                    form.DialogResult = DialogResult.Cancel;
                    return;
                }
                try
                {
                    result = ParseFields(service.Text.Trim(), user.Text.Trim(), secret.Text.Replace(" ", ""),
                                         algorithm.Text, digits.Text, period.Text);
                    form.DialogResult = DialogResult.OK;
                }
                catch (Exception)
                {
                    warning.ForeColor = Color.Firebrick;
                    warning.Text = I18n.T("Konto ohne Doppelpunkt, Base32-Schlüssel und Intervall (5–300 s) prüfen.",
                                          "Check the account (no colon), Base32 key and period (5–300 s).");
                }
            };
            try
            {
                return form.Run(owner, active) ? result : null;
            }
            finally
            {
                if (!secret.IsDisposed)
                {
                    secret.Clear();
                    if (secret.IsHandleCreated)
                        secret.ClearUndo();
                }
            }
        }
    }

    internal static Page Snip(Form owner, Func<bool> active)
    {
        if (!active())
            return null;
        // Keep the modal owner alive and its lock checks active while uncovering the QR.
        double original = owner.Opacity;
        try
        {
            owner.Opacity = 0;
            return SelectRegion(owner, active,
                                (graphics, area) => graphics.CopyFromScreen(area.Location, Point.Empty, area.Size,
                                                                            CopyPixelOperation.SourceCopy));
        }
        finally
        {
            if (!owner.IsDisposed)
                owner.Opacity = original;
        }
    }
    static Rectangle Between(Point a, Point b)
    {
        return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    }
    internal static bool Fits(Rectangle area, Rectangle monitor)
    {
        return area.Width >= 32 && area.Height >= 32 && area.Width <= 4096 && area.Height <= 4096 &&
               (long)area.Width * area.Height <= 8000000 && monitor.Contains(area) && area != monitor;
    }
    // The overlay paints only the selection. No screen pixels are read until it is gone.
    internal static Page SelectRegion(Form owner, Func<bool> active, Action<Graphics, Rectangle> copy)
    {
        if (!active())
            return null;
        var desktop = SystemInformation.VirtualScreen;
        Rectangle area = Rectangle.Empty;
        using (var font = new Font("Segoe UI", 10, FontStyle.Bold)) using (
            var overlay = new Dialog { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                                       AutoScaleMode = AutoScaleMode.None, TopMost = true, BackColor = Ui.Ink,
                                       Font = font, Opacity = 0.35, Cursor = Cursors.Cross, Bounds = desktop })
        {
            Point start = Point.Empty;
            bool dragging = false;
            overlay.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                    overlay.DialogResult = DialogResult.Cancel;
            };
            overlay.Deactivate += delegate
            {
                if (overlay.Visible && overlay.DialogResult == DialogResult.None)
                    overlay.DialogResult = DialogResult.Cancel;
            };
            overlay.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left)
                {
                    overlay.DialogResult = DialogResult.Cancel;
                    return;
                }
                start = e.Location;
                dragging = true;
                overlay.Capture = true;
                overlay.Invalidate();
            };
            overlay.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (!dragging)
                    return;
                area = Between(start, e.Location);
                overlay.Invalidate();
            };
            overlay.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (!dragging || e.Button != MouseButtons.Left)
                    return;
                dragging = false;
                overlay.Capture = false;
                area = overlay.RectangleToScreen(Between(start, e.Location));
                overlay.DialogResult = DialogResult.OK;
            };
            overlay.Paint += delegate(object sender, PaintEventArgs e)
            {
                if (dragging)
                {
                    using (var pen = new Pen(Color.White, 4)) e.Graphics.DrawRectangle(pen, area);
                    return;
                }
                foreach (var screen in Screen.AllScreens)
                {
                    var at = overlay.PointToClient(screen.Bounds.Location);
                    e.Graphics.DrawString(I18n.T("Rahmen um einen QR-Code ziehen   ·   Esc zum Abbrechen",
                                                 "Drag around one QR code   ·   Esc to cancel"),
                                          font, Brushes.White, at.X + 24, at.Y + 24);
                }
            };
            if (!overlay.Run(owner, active))
                return null;
        }
        Refusal.Require(SystemInformation.VirtualScreen == desktop && Fits(area, Screen.FromRectangle(area).Bounds),
                        I18n.T("Nur den QR-Bereich auf einem Bildschirm auswählen.",
                               "Select just the QR area on a single monitor."));
        if (!active())
            return null;
        try
        {
            using (var bitmap = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    if (!active())
                        return null;
                    copy(graphics, area);
                }
                if (!active())
                    return null;
                var result = Decoder.Frame(bitmap);
                Refusal.Require(result != null, I18n.T("Kein QR lesbar. Den ganzen Code mit Rand auswählen.",
                                                       "No readable QR. Select the entire code with a margin."));
                return active() ? result : null;
            }
        }
        catch (Refusal)
        {
            throw;
        }
        catch (Exception)
        {
            throw new Refusal(I18n.T("Bereich nicht lesbar.", "Unable to read the selected area."));
        }
    }
}
}
