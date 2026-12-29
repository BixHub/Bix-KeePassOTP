// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using KeePass.UI;
using KeePass.App;
using KeePassLib;
namespace OtpBridge
{
internal sealed class Display : Form, IGwmWindow
{
    readonly PwDatabase db;
    readonly PwEntry target;
    readonly Func<bool> valid, unchanged;
    readonly bool setup;
    readonly int seconds;
    readonly Timer timer = new Timer { Interval = 200 };
    readonly Stopwatch clock = new Stopwatch();
    readonly PictureBox image =
        new PictureBox { Name = "qr", SizeMode = PictureBoxSizeMode.Zoom, Visible = false, BackColor = Color.White };
    readonly Label caption = TextLine("caption");
    readonly Label title = TextLine("account"), digits = TextLine("digits"), note = TextLine("note"),
                   status = TextLine("status");
    readonly Button reveal =
        new Button { Name = "reveal", Text = I18n.T("Einrichtungs-QR anzeigen", "Show setup QR code") };
    readonly Button copy = new Button { Name = "copy", Text = I18n.T("Code kopieren", "Copy code") };
    readonly ProgressBar life = new ProgressBar { Name = "life", Minimum = 0 };
    internal static readonly Color Ink = Color.FromArgb(24, 43, 61), Teal = Color.FromArgb(0, 102, 100);
    internal bool CloseOnCopy { get; set; }
    public bool CanCloseWithoutDataLoss
    {
        get {
            return true;
        }
    }
    static Label TextLine(string name)
    {
        return new Label { Name = name, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter,
                           UseMnemonic = false };
    }
    void Place(Control c, int x, int y, int w, int h)
    {
        c.SetBounds(x, y, w, h);
        Controls.Add(c);
    }
    internal Display(PwDatabase db, PwEntry entry, bool setup, Func<bool> valid, Action onCopy, int seconds)
    {
        this.db = db;
        target = entry;
        unchanged = Live.Unchanged(entry);
        this.setup = setup;
        this.valid = valid;
        this.seconds = seconds;
        Text = setup ? I18n.T(Ui.ProductName + "  /  Zweites Gerät", Ui.ProductName + "  /  Second device")
                     : I18n.T(Ui.ProductName + "  /  Aktueller Code", Ui.ProductName + "  /  Current code");
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MinimizeBox = MaximizeBox = false;
        AutoScroll = true;
        Font = new Font("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Color.White;
        ClientSize = new Size(508, setup ? 596 : 292);
        caption.ForeColor = Teal;
        caption.Text = setup ? I18n.T("ZWEITES GERÄT", "SECOND DEVICE") : I18n.T("EINMALCODE", "ONE-TIME CODE");
        caption.Font = new Font(Font.FontFamily, 9, FontStyle.Bold);
        Place(caption, 24, 12, 460, 24);
        title.Text = Live.Label(entry, "Title", "KeePass") + "   ·   " +
                     Live.Label(entry, "UserName", I18n.T("Konto", "Account"));
        title.Font = new Font(Font.FontFamily, 13, FontStyle.Bold);
        Place(title, 20, 36, 468, 36);
        int bottom = setup ? 536 : 232;
        Place(status, 12, bottom - 45, 484, 34);
        status.ForeColor = Teal;
        Place(digits, 10, 72, 488, 90);
        digits.Font = new Font(Font.FontFamily, 39, FontStyle.Bold);
        digits.ForeColor = Teal;
        Place(life, 56, 166, 396, 7);
        life.Visible = digits.Visible = !setup;
        life.Maximum = Live.Period(entry);
        life.ForeColor = Teal;
        Place(image, 50, 82, 408, 408);
        Place(note, 24, 126, 460, 190);
        note.Visible = setup;
        note.Text = I18n.T("Der QR-Code enthält den dauerhaften Schlüssel.\r\nNur mit deinem eigenen Gerät " +
                           "scannen.\r\n\r\nBeide Apps erzeugen danach dieselben Codes.\r\nDer Anbieter registriert " +
                           "kein separates Gerät.\r\n\r\nBildschirmfreigabe vorher beenden.",
                           "This QR code contains the permanent secret key.\r\nScan it only with your own " +
                           "device.\r\n\r\nBoth apps will generate the same codes.\r\nThe service will not register " +
                           "a separate device.\r\n\r\nStop sharing your screen first.");
        Place(reveal, 98, 338, 312, 48);
        reveal.Visible = setup;
        Place(copy, 222, bottom, 262, 40);
        copy.Visible = !setup;
        copy.Enabled = AppPolicy.Current.CopyToClipboard;
        foreach (var button in new[] { reveal, copy })
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.BackColor = Teal;
            button.ForeColor = Color.White;
            button.Font = new Font(Font, FontStyle.Bold);
        }
        var close = new Button { Text = I18n.T("Schließen", "Close"), Name = "closeView",
                                 DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat };
        close.FlatAppearance.BorderColor = Color.FromArgb(190, 205, 209);
        Place(close, 24, bottom, 150, 40);
        CancelButton = close;
        ActiveControl = close;
        close.Click += delegate
        {
            Close();
        };
        copy.Click += delegate
        {
            if (setup || !Safe() || !AppPolicy.Current.CopyToClipboard || clock.Elapsed.TotalSeconds >= seconds)
                return;
            onCopy();
            if (CloseOnCopy)
                Close();
        };
        reveal.Click += delegate
        {
            Reveal();
        };
        Shown += delegate
        {
            clock.Start();
            timer.Start();
            Pulse();
        };
        timer.Tick += delegate
        {
            Pulse();
        };
        Deactivate += delegate
        {
            if (Visible && !Disposing && !IsDisposed)
                Close();
        };
        FormClosing += delegate
        {
            ClearView();
        };
    }
    bool Safe()
    {
        return valid() && unchanged() && Live.Belongs(db, target) && Live.Supported(target) &&
               AppPolicy.Current.UnhidePasswords && (!setup || Live.RevealAllowed);
    }
    void Reveal()
    {
        if (!setup || !Safe() || image.Image != null || clock.Elapsed.TotalSeconds >= seconds)
        {
            Close();
            return;
        }
        try
        {
            image.Image = Live.Qr(db, target);
            note.Visible = reveal.Visible = false;
            note.Text =
                I18n.T("Google Authenticator:  +  →  QR-Code scannen", "Google Authenticator:  +  →  Scan a QR code");
            caption.Visible = false;
            title.Top = caption.Top;
            note.Top = title.Bottom;
            note.Height = image.Top - title.Bottom;
            note.BackColor = Color.White;
            note.ForeColor = Teal;
            note.Visible = image.Visible = true;
            clock.Restart();
            Pulse();
        }
        catch (Exception)
        {
            ClearView();
            Close();
            MessageBox.Show(I18n.T("Einrichtungs-QR nicht verfügbar. TOTP-Einstellungen prüfen.",
                                   "Setup QR code unavailable. Check your TOTP settings."),
                            Ui.ProductName);
        }
    }
    internal void Pulse()
    {
        if (IsDisposed || !Visible)
            return;
        int rest = seconds - (int)clock.Elapsed.TotalSeconds;
        if (rest <= 0 || !Safe())
        {
            Close();
            return;
        }
        if (setup)
            status.Text =
                (image.Image == null ? I18n.T("Noch kein QR sichtbar.   ", "QR code not yet visible.   ")
                                     : I18n.T("Nur scannen, nicht speichern.   ", "Scan only. Do not save.   ")) +
                I18n.T("Schließt in ", "Closes in ") + rest + " s";
        else
        {
            long t;
            var code = Live.Code(db, target, out t);
            if (code.Length == 0)
            {
                Close();
                return;
            }
            int left = Live.Remaining(t, life.Maximum);
            digits.Text = Live.Format(code);
            life.Value = left;
            digits.ForeColor = left <= 5 ? Color.Firebrick : Teal;
            status.Text = I18n.T("Neuer Code in ", "New code in ") + left +
                          I18n.T(" s     ·     Schließt in ", " s     ·     Closes in ") + rest + " s";
        }
    }
    void ClearView()
    {
        timer.Stop();
        var old = image.Image;
        image.Image = null;
        if (old != null)
            old.Dispose();
        digits.Text = "";
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            ClearView();
            timer.Dispose();
        }
        base.Dispose(disposing);
    }
}
}