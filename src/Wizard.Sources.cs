// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KeePassLib;
using KeePass.UI;
namespace OtpBridge
{
internal sealed partial class Wizard : Form, IGwmWindow
{
    void SetupSources()
    {
        ActionButton(snip, "snip", I18n.T("Bildschirmbereich …", "Screen region …"), 24, 172, 208, 54,
                     () => ReadInput(false), true);
        ActionButton(openImage, "openImage", I18n.T("QR-Bild öffnen …", "Open QR image …"), 240, 172, 208, 54,
                     () => PickPicture(null, EventArgs.Empty));
        ActionButton(manual, "manual", I18n.T("Manuell eingeben …", "Enter manually …"), 456, 172, 208, 54,
                     () => ReadInput(true));
        ActionButton(file, "backupFile", I18n.T("Aegis / 2FAS …", "Aegis / 2FAS …"), 672, 172, 208, 54, PickExport);
        Put(note, 24, 239, 856, 48).ForeColor = Ui.Muted;
        note.BackColor = Ui.Paper;
        note.TextAlign = ContentAlignment.MiddleCenter;
        note.Text =
            I18n.T("Lokales QR-Bild hier ablegen (PNG oder JPEG). Für mehrteilige Exporte alle Seiten einlesen.",
                   "Drop a local PNG or JPEG here. For multi-page exports, scan every page.");
        Put(guide, 24, 305, 144, 108, 0);
        guide.SizeMode = PictureBoxSizeMode.Zoom;
        guide.BackColor = Ink;
        guide.Paint += delegate(object sender, PaintEventArgs e)
        {
            if (guide.Image == null)
                TextRenderer.DrawText(
                    e.Graphics, camera == null ? I18n.T("Kamera aus", "Camera off") : I18n.T("Warte …", "Waiting …"),
                    Font, guide.ClientRectangle, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
        Drop(devices);
        Put(devices, 188, 306, 330, 32, 0);
        Put(hd, 530, 303, 116, 34, 0);
        devices.DisplayMember = "Name";
        devices.Items.Add(I18n.T("Kamera auswählen …", "Select camera …"));
        devices.SelectedIndex = 0;
        ActionButton(start, "camera", I18n.T("Kameras suchen", "Find cameras"), 652, 301, 228, 40,
                     () => StartClick(null, EventArgs.Empty));
        Put(cameraHint, 188, 349, 692, 63).ForeColor = Ui.Muted;
        cameraHint.Text =
            I18n.T("Die Kamera startet erst auf Klick. Nur eine verkleinerte Ausrichthilfe wird angezeigt. Keine " +
                   "Bilder werden gespeichert.",
                   "The camera starts only on request. Only a reduced framing guide is shown. No frames are saved.");
        Put(scopeLabel, 24, 432, 272, 32, 0);
        Drop(scope);
        Put(scope, 300, 434, 580, 30, 0);
        scopeLabel.Text = I18n.T("Vorschläge aus Ordner", "Suggest matches from");
        scope.Name = "scope";
        scope.AccessibleName = scopeLabel.Text;
        scope.Items.Add(I18n.T("Alle Ordner", "All folders"));
        groups.Add(null);
        var seen = new HashSet<PwGroup>();
        foreach (var entry in entries)
            for (var group = entry.ParentGroup; group != initialRoot && group != null; group = group.ParentGroup)
                if (seen.Add(group))
                {
                    groups.Add(group);
                    scope.Items.Add(Clean(group.GetFullPath(" › ", true)));
                }
        scope.SelectedIndex = 0;
        if (!Report)
        {
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e)
            {
                e.Effect = MayRead() && !reading && (e.AllowedEffect & DragDropEffects.Copy) != 0 &&
                                   Inputs.DroppedFile(e.Data) != null
                               ? DragDropEffects.Copy
                               : DragDropEffects.None;
            };
            DragDrop += delegate(object sender, DragEventArgs e)
            {
                if (!MayRead() || reading)
                    return;
                string path = Inputs.DroppedFile(e.Data);
                if (path != null)
                    ReadPicture(path);
            };
        }
        status.Text = preferred == null ? I18n.T("Quelle wählen   ·   QR-Code, Einrichtungsschlüssel oder Export",
                                                 "Choose a source   ·   QR code, setup key or export")
                                        : I18n.T("Einzelnes Ziel: ", "Single target: ") + TargetInfo(preferred);
    }
    readonly Label cameraHint = L(""), scopeLabel = L("");
    void Watch(object sender, EventArgs args)
    {
        if (!Active())
        {
            Close();
            return;
        }
        if (camera == null)
            return;
        var now = DateTime.UtcNow;
        var silent = (now - (processed == 0 ? until.AddSeconds(-60) : lastProcessed)).TotalSeconds;
        if (silent >= 10)
        {
            Stop();
            status.Text =
                (processed == 0 ? I18n.T("Kein Kamerabild angekommen.", "No camera frames received.")
                                : I18n.T("Bildstrom unterbrochen.", "Camera feed interrupted.")) +
                (hd.Checked ? I18n.T(" Kamera aus. Ohne Full HD neu starten.", " Camera off. Restart without Full HD.")
                            : I18n.T(" Kamera aus. Andere Kamera-Apps und Freigabe prüfen.",
                                     " Camera off. Check permissions and other camera apps."));
        }
        else if (now >= until)
        {
            Stop();
            status.Text = I18n.T(
                "Kamera aus · " + processed + " Bilder geprüft, kein QR lesbar. Kleinere Exportgruppe versuchen.",
                "Camera off · Frames checked: " + processed + ". No readable QR code. Try exporting fewer accounts.");
        }
        else if (silent >= 3)
            status.Text =
                processed == 0
                    ? I18n.T("Warte auf erstes Kamerabild …", "Waiting for the first camera frame …")
                    : I18n.T("Keine neuen Bilder · zuletzt Bild ", "No new frames · Last frame: ") + processed;
    }
    void ClearPreview()
    {
        if (Report || pending != null || editing >= 0 || reading)
            return;
        Stop();
        batch = new Batch();
        findings.Clear();
        different.Checked = false;
        finder.Clear();
        RenderRows();
        status.Text = I18n.T("Vorschau geleert. Keine Änderungen.", "Preview cleared. Nothing changed.");
    }
    void StartClick(object sender, EventArgs args)
    {
        if (camera != null)
        {
            Stop();
            status.Text = I18n.T("Kamera aus.", "Camera off.");
            return;
        }
        try
        {
            if (!listed)
            {
                devices.Items.Clear();
                foreach (var f in Camera.Available())
                    devices.Items.Add(f);
                listed = devices.Items.Count > 0;
                if (!listed)
                {
                    status.Text = I18n.T("Keine Kamera gefunden. Bitte anschließen und erneut suchen.",
                                         "No camera found. Connect a camera and search again.");
                    return;
                }
                devices.SelectedIndex = 0;
                start.Text = I18n.T("Kamera starten", "Start camera");
                status.Text =
                    I18n.T("Kamera auswählen und starten. Nach einem QR oder nach 60 Sekunden stoppt die Aufnahme.",
                           "Select and start a camera. Scanning stops after one QR code or 60 seconds.");
                return;
            }
            var fInfo = devices.SelectedItem as AForge.Video.DirectShow.FilterInfo;
            if (fInfo == null)
                return;
            var cam = new Camera();
            camera = cam;
            cam.Deliver = SendFrame;
            processed = 0;
            possible = false;
            hd.Enabled = false;
            until = DateTime.UtcNow.AddSeconds(60);
            devices.Enabled = false;
            start.Text = I18n.T("Stopp", "Stop");
            status.Text =
                I18n.T("Kamera startet · Warte auf erstes Bild …", "Starting camera · Waiting for the first frame …");
            RefreshState();
            cam.Start(fInfo.MonikerString, hd.Checked);
        }
        catch (Exception)
        {
            Stop();
            listed = false;
            start.Text = I18n.T("Kameras suchen", "Find cameras");
            status.Text = I18n.T("Kein Kamerazugriff. Bitte Windows-Freigabe oder Geräteauswahl prüfen.",
                                 "Cannot access the camera. Check Windows permissions or the selected device.");
        }
    }
    void SendFrame(Camera src, Bitmap image, Page page, string error)
    {
        BeginInvoke((Action)delegate {
            if (IsDisposed || src != camera || !Active())
            {
                if (image != null)
                    image.Dispose();
                return;
            }
            var old = guide.Image;
            guide.Image = image;
            if (old != null)
                old.Dispose();
            if (error != null)
            {
                Stop();
                status.Text = error;
                return;
            }
            if (page != null)
            {
                Stop();
                Received(page);
                return;
            }
            ++processed;
            lastProcessed = DateTime.UtcNow;
            possible |= src.Possible;
            string note = src.Possible ? I18n.T("Mögliches QR-Muster, noch nicht lesbar.",
                                                "Possible QR pattern, not yet readable.")
                                       : I18n.T("Noch kein QR erkannt.", "No QR code detected yet.");
            if ((until - lastProcessed).TotalSeconds < 48)
                note = possible ? I18n.T("QR nicht lesbar. Ggf. weniger Konten pro Export wählen.",
                                         "Unreadable QR code. Try exporting fewer accounts.")
                                : I18n.T("Kein QR erkannt. Kameraauswahl prüfen.",
                                         "No QR code detected. Check the selected camera.");
            else if (!String.IsNullOrEmpty(src.Advice))
                note = src.Advice;
            status.Text = String.Format(
                I18n.T("Bild {0} · {1} × {2} · {3} s\r\n{4}", "Frame {0} · {1} × {2} · {3} s\r\n{4}"), processed,
                src.Width, src.Height, Math.Max(0, (int)Math.Ceiling((until - lastProcessed).TotalSeconds)), note);
            src.Next();
        });
    }
    void Stop()
    {
        var c = camera;
        camera = null;
        if (c != null)
            c.Dispose();
        var old = guide.Image;
        guide.Image = null;
        if (old != null)
            old.Dispose();
        hd.Enabled = true;
        devices.Enabled = true;
        start.Text = listed ? I18n.T("Kamera starten", "Start camera") : I18n.T("Kameras suchen", "Find cameras");
        RefreshState();
    }
}
}