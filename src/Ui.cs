// SPDX-License-Identifier: GPL-3.0-or-later
using System.Drawing;
using System.Windows.Forms;
namespace OtpBridge
{
internal static class Ui
{
    internal const string ProductName = "Bix KeePassOTP";
    internal static readonly Color Ink = Color.FromArgb(24, 43, 61), Teal = Color.FromArgb(0, 102, 100),
                                   Muted = Color.FromArgb(76, 98, 115), Paper = Color.FromArgb(242, 247, 249),
                                   Mint = Color.FromArgb(220, 245, 237), Sand = Color.FromArgb(255, 244, 221);
    internal static void Button(Button b, string text, bool solid)
    {
        b.Text = text;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = solid ? Teal : Color.FromArgb(201, 215, 221);
        b.BackColor = solid ? Teal : Color.White;
        b.ForeColor = solid ? Color.White : Ink;
        b.Cursor = Cursors.Hand;
    }
}
}
