// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
namespace OtpBridge
{
internal sealed partial class Wizard
{
    readonly Button openImage = new Button();
    bool reading;
    bool MayRead()
    {
        return !IsDisposed && Visible && camera == null && pending == null && editing < 0 && !Loaded && !Applied &&
               Active() && (ReadOnly || !db.Modified);
    }
    void ReadInput(bool byHand)
    {
        if (reading || !MayRead() || (byHand && batch.Count > 0))
            return;
        reading = true;
        try
        {
            var page = byHand ? Inputs.Manual(this, MayRead, preferred == null ? "" : Title(preferred),
                                              preferred == null ? "" : Login(preferred))
                              : Inputs.Snip(this, MayRead);
            if (MayRead() && page != null)
                Received(page);
        }
        catch (Refusal ex)
        {
            if (!IsDisposed)
                status.Text = ex.Message;
        }
        catch (Exception)
        {
            if (!IsDisposed)
                status.Text = I18n.T("Eingabe nicht lesbar. Bitte erneut versuchen.", "Cannot read input. Try again.");
        }
        finally
        {
            reading = false;
        }
    }
    void PickExport()
    {
        if (reading || !MayRead() || batch.Count > 0)
            return;
        using (var dialog = new OpenFileDialog { Filter = "Aegis / 2FAS|*.json;*.2fas", CheckFileExists = true,
                                                 RestoreDirectory = true, DereferenceLinks = false, Multiselect = false,
                                                 ValidateNames = true })
        {
            if (MessageBox.Show(this,
                                I18n.T("Nur vorhandene unverschlüsselte Exporte öffnen. Diese enthalten geheime " +
                                       "Schlüssel. Nicht in synchronisierten Ordnern ablegen. Fortfahren?",
                                       "Open existing unencrypted exports only. They contain secret keys. Keep them " +
                                       "out of synced folders. Continue?"),
                                "KeePassOtpBridge", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                                MessageBoxDefaultButton.Button2) != DialogResult.OK ||
                !MayRead())
                return;
            if (dialog.ShowDialog(this) != DialogResult.OK || !MayRead())
                return;
            reading = true;
            try
            {
                var page = Picture.LoadExport(dialog.FileName);
                if (MayRead())
                    Received(page);
            }
            catch (Refusal ex)
            {
                if (!IsDisposed)
                    status.Text = ex.Message;
            }
            catch (Exception)
            {
                if (!IsDisposed)
                    status.Text = I18n.T("Export nicht lesbar.", "Cannot read export.");
            }
            finally
            {
                reading = false;
            }
        }
    }
    void PickPicture(object sender, EventArgs args)
    {
        if (reading || !MayRead())
            return;
        using (var file = new OpenFileDialog { Title = I18n.T("Ein QR-Code pro Bild · nur lokale Dateien",
                                                              "One QR code per image · local files only"),
                                               Filter = I18n.T("QR-Bild (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",
                                                               "QR image (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"),
                                               CheckFileExists = true, RestoreDirectory = true,
                                               DereferenceLinks = false, Multiselect = false, ValidateNames = true })
        {
            if (file.ShowDialog(this) == DialogResult.OK && MayRead())
                ReadPicture(file.FileName);
        }
    }
    void ReadPicture(string path)
    {
        if (reading || !MayRead())
            return;
        reading = true;
        try
        {
            var page = Picture.Load(path);
            if (!MayRead())
                return;
            if (page == null)
                status.Text = I18n.T("Kein QR lesbar. Bitte ein scharfes Bild mit einem vollständigen Code wählen.",
                                     "No readable QR code. Choose a clear image showing one complete code.");
            else
                Received(page);
        }
        catch (Refusal ex)
        {
            if (!IsDisposed)
                status.Text = ex.Message;
        }
        catch (Exception)
        {
            if (!IsDisposed)
                status.Text = I18n.T("Bild nicht lesbar. Bitte eine lokale PNG- oder JPEG-Datei wählen.",
                                     "Could not read the image. Choose a local PNG or JPEG file.");
        }
        finally
        {
            reading = false;
        }
    }
}
internal static class Picture
{
    static void Valid(bool ok)
    {
        Refusal.Require(
            ok, I18n.T("Nur lokale PNG/JPEG bis 12 MB und 16 Megapixel, längste Kante 6144 px.",
                       "Local PNG/JPEG files only: up to 12 MB and 16 megapixels, longest side up to 6144 px."));
    }
    static int Big(byte[] b, int at)
    {
        return b[at] * 256 + b[at + 1];
    }
    static Size Bounds(byte[] b, bool png)
    {
        Valid(b.Length >= 32);
        if (png)
        {
            Valid(Big(b, 0) == 0x8950 && Big(b, 2) == 0x4e47 && Big(b, 4) == 0x0d0a && Big(b, 6) == 0x1a0a &&
                  Big(b, 8) == 0 && Big(b, 10) == 13 && Big(b, 12) == 0x4948 && Big(b, 14) == 0x4452 &&
                  Big(b, 16) == 0 && Big(b, 20) == 0);
            return new Size(Big(b, 18), Big(b, 22));
        }
        Valid(Big(b, 0) == 0xffd8);
        for (int p = 2; p + 9 < b.Length;)
        {
            Valid(b[p++] == 255);
            while (p < b.Length && b[p] == 255)
                p++;
            Valid(p + 8 < b.Length);
            int marker = b[p++], len = Big(b, p);
            Valid(len >= 2 && p + len <= b.Length && marker != 0xda && marker != 0xd9);
            if (marker == 192 || marker == 193 || marker == 194)
            {
                Valid(len >= 8);
                return new Size(Big(b, p + 5), Big(b, p + 3));
            }
            p += len;
        }
        throw new Refusal(I18n.T("JPEG nicht unterstützt.", "Unsupported JPEG."));
    }
    static string LocalFile(string path)
    {
        Valid(!String.IsNullOrEmpty(path) && Path.IsPathRooted(path) && !path.StartsWith(@"\\") &&
              !path.StartsWith("//"));
        path = Path.GetFullPath(path);
        if (Path.DirectorySeparatorChar == '\\')
        {
            Valid(path.Length > 3 && path[1] == ':' && path[2] == '\\' && path.IndexOf(':', 2) < 0);
            Valid(new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Fixed);
        }
        for (string s = path; s != null; s = Path.GetDirectoryName(s))
            Valid((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0);
        return path;
    }
    internal static Page LoadExport(string path)
    {
        path = LocalFile(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        Refusal.Require(ext == ".2fas" || ext == ".json");
        return ReadFile(path, 4 * 1024 * 1024, BackupImport.Parse);
    }
    internal static Page Load(string path)
    {
        path = LocalFile(path);
        string ext = Path.GetExtension(path).ToLowerInvariant();
        bool png = ext == ".png";
        Valid(png || ext == ".jpg" || ext == ".jpeg");
        return ReadFile(path, 12 * 1024 * 1024, bytes => DecodeImage(bytes, png));
    }
    static Page ReadFile(string path, int limit, Func<byte[], Page> decode)
    {
        byte[] bytes = null;
        try
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Refusal.Require(f.Length >= 32 && f.Length <= limit,
                                I18n.T("Unzulässige Dateigröße.", "Invalid file size."));
                bytes = new byte[(int)f.Length];
                for (int at = 0; at < bytes.Length;)
                {
                    int n = f.Read(bytes, at, bytes.Length - at);
                    Valid(n > 0);
                    at += n;
                }
            }
            return decode(bytes);
        }
        finally
        {
            if (bytes != null)
                Array.Clear(bytes, 0, bytes.Length);
        }
    }
    static Page DecodeImage(byte[] bytes, bool png)
    {
        var size = Bounds(bytes, png);
        Valid(size.Width >= 32 && size.Height >= 32 && size.Width <= 6144 && size.Height <= 6144 &&
              (long)size.Width * size.Height <= 16000000);
        using (var ms = new MemoryStream(bytes, false)) using (var src = Image.FromStream(ms, false, true))
        {
            Valid(src.Size == size);
            using (var bmp = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.DrawImage(src, new Rectangle(Point.Empty, size));
                }
                return Decoder.Frame(bmp);
            }
        }
    }
}
}