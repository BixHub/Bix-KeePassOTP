// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using KeePass.UI;
namespace OtpBridge
{
// Only the first second of the next slot is eligible. No background work survives the modal.
internal sealed class SmartCopy : Form, IGwmWindow
{
    readonly Timer timer = new Timer { Interval = 80 };
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Label countdown = new Label { Name = "countdown", TextAlign = ContentAlignment.MiddleCenter };
    readonly long boundary;
    readonly int delay;
    readonly Func<bool> valid;
    readonly Action<long> copy;
    long previous;
    bool closed;
    public bool CanCloseWithoutDataLoss
    {
        get {
            return true;
        }
    }
    internal SmartCopy(long now, int period, Func<bool> valid, Action<long> copy)
    {
        previous = now;
        delay = Live.Remaining(now, period);
        boundary = now + delay;
        this.valid = valid;
        this.copy = copy;
        Name = "smartCopy";
        Text = Ui.ProductName + "  /  Smart Copy";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MinimizeBox = MaximizeBox = false;
        Font = new Font("Segoe UI", 10);
        ForeColor = Display.Ink;
        BackColor = Color.White;
        ClientSize = new Size(400, 172);
        countdown.Font = new Font(Font.FontFamily, 15, FontStyle.Bold);
        countdown.ForeColor = Display.Teal;
        countdown.SetBounds(10, 12, 380, 48);
        Controls.Add(countdown);
        var note = new Label { TextAlign = ContentAlignment.MiddleCenter,
                               Text = I18n.T("Fensterwechsel bricht das Kopieren ab.",
                                             "Switching windows cancels the copy.") };
        note.SetBounds(10, 60, 380, 32);
        Controls.Add(note);
        var cancel = new Button { Name = "cancel", Text = I18n.T("Abbrechen", "Cancel"),
                                  DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat };
        cancel.SetBounds(116, 110, 168, 40);
        Controls.Add(cancel);
        CancelButton = cancel;
        ActiveControl = cancel;
        UpdateLabel(delay);
        Shown += delegate
        {
            timer.Start();
        };
        timer.Tick += delegate
        {
            Pulse();
        };
        Deactivate += delegate
        {
            if (!closed && Visible)
                Close();
        };
        FormClosing += delegate
        {
            closed = true;
            timer.Stop();
        };
    }
    void UpdateLabel(long left)
    {
        countdown.Text = I18n.T("Neuen Code kopieren in ", "Copying fresh code in ") + left + " s";
    }
    void Pulse()
    {
        try
        {
            long now = Live.Now;
            if (closed || !Visible || !ContainsFocus || !valid() || now < previous || now > boundary ||
                clock.Elapsed.TotalSeconds > delay + 1)
            {
                Close();
                return;
            }
            previous = now;
            if (now < boundary)
            {
                UpdateLabel(boundary - now);
                return;
            }
            timer.Stop();
            if (!closed && ContainsFocus && DialogResult == DialogResult.None)
                copy(boundary);
        }
        catch (Exception)
        { /* Fail closed without logging entry data. */
        }
        if (!closed)
            Close();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            closed = true;
            timer.Dispose();
        }
        base.Dispose(disposing);
    }
}
}
