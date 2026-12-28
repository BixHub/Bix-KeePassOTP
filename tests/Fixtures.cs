// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;
using System.Drawing;
using ZXing;
// Synthetic data only. No inputs from files, arguments or real accounts.
internal static class Fixture
{
    internal static byte[] Key = Encoding.ASCII.GetBytes("12345678901234567890");
    static byte[] Var(ulong n)
    {
        var b = new List<byte>();
        while (n > 127)
        {
            b.Add((byte)(128 | (n & 127)));
            n >>= 7;
        }
        b.Add((byte)n);
        return b.ToArray();
    }
    static byte[] Join(params byte[][] data)
    {
        var all = new List<byte>();
        foreach (var d in data)
            all.AddRange(d);
        return all.ToArray();
    }
    static byte[] Bytes(int n, byte[] b)
    {
        return Join(new byte[] { (byte)(8 * n + 2) }, Var((ulong)b.Length), b);
    }
    static byte[] Text(int n, string s)
    {
        return Bytes(n, Encoding.UTF8.GetBytes(s));
    }
    static byte[] Num(int n, ulong i)
    {
        return Join(new byte[] { (byte)(8 * n) }, Var(i));
    }
    internal static byte[] Item(string issuer, string account, int mode = 2, int alg = 1, int digits = 1,
                                byte[] key = null)
    {
        return Bytes(1, Join(Bytes(1, key ?? Key), Text(2, account), Text(3, issuer), Num(4, (ulong)alg),
                             Num(5, (ulong)digits), Num(6, (ulong)mode)));
    }
    internal static string Page(int index, int total, ulong id, params byte[][] items)
    {
        return Url(Join(Join(items), Num(2, 1), Num(3, (ulong)total), Num(4, (ulong)index), Num(5, id)));
    }
    internal static string Url(byte[] data)
    {
        return "otpauth-migration://offline?data=" + Uri.EscapeDataString(Convert.ToBase64String(data));
    }
    internal static string Extended(ulong version, int index, int total, params byte[] extra)
    {
        var item = Bytes(1, Join(Bytes(1, Key), Text(2, "demo@example.invalid"), Text(3, "Atlas"),
                                 Num(4, 1), Num(5, 1), Num(6, 2), extra));
        return Url(Join(item, Num(2, version), Num(3, (ulong)total), Num(4, (ulong)index), Num(5, 123)));
    }
    internal static byte[] UniqueId() { return Text(8, "demo-only-reference"); }
    internal static string DemoPage(int i)
    {
        var item = Bytes(1, Join(Bytes(1, i == 0 ? Key : Encoding.ASCII.GetBytes("Another demo key 123")),
                                 Text(2, i == 0 ? "demo@example.invalid" : "Nord:test"),
                                 Text(3, i == 0 ? "Atlas" : "Nord"), Num(4, 1), Num(5, 1), Num(6, 2),
                                 Text(8, "demo-only-reference-" + i)));
        return Url(Join(item, Num(2, 2), Num(3, 2), Num(4, (ulong)i), Num(5, 4567123)));
    }
    internal static string Example()
    {
        return Page(0, 1, 42, Item("Atlas", "demo@example.invalid"),
                    Item("Nord", "Nord:test", 2, 2, 2, Encoding.ASCII.GetBytes("Another demo key 123")));
    }
    internal static Bitmap Image(string sample = null)
    {
        var w = new BarcodeWriter { Format = BarcodeFormat.QR_CODE,
                                    Options = new ZXing.Common.EncodingOptions { Width = 800, Height = 800,
                                                                                 Margin = 4 } };
        return w.Write(sample ?? Example());
    }
}
