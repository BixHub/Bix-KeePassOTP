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
    readonly PwDatabase db;
    readonly string initialPath;
    readonly bool removable;
    readonly byte[] initialHash;
    readonly PwGroup initialRoot;
    readonly Label count = L("");
    readonly Panel review = new Panel();
    readonly TextBox summary = new TextBox();
    readonly Button back = new Button(), confirm = new Button();
    Choice[] pending;
    internal string BackupPath { get; private set; }
    readonly List<PwEntry> entries;
    readonly List<Choice> picks = new List<Choice>();
    Batch batch = new Batch();
    Camera camera;
    readonly Timer tick = new Timer { Interval = 500 };
    DateTime until, lastProcessed;
    int processed;
    bool possible;
    readonly CheckBox hd = new CheckBox { Text = "Full HD", Checked = true, AccessibleDescription = I18n.T("Beste verfügbare Auflösung bis 1080p, sonst bis 1280 Pixel Breite.",
            "Best available resolution up to 1080p, otherwise up to 1280 pixels wide.") };
    readonly ComboBox devices = new ComboBox();
    readonly ListView rows = new ListView();
    readonly PictureBox guide = new PictureBox();
    readonly Button start = new Button(), apply = new Button(), cancel = new Button(), reset = new Button();
    readonly Label status = new Label(), detail = new Label(), hint = new Label();

    bool updating, listed;
    internal Func<bool> StillActive;
    internal bool Applied { get; private set; }
    public bool CanCloseWithoutDataLoss
    {
        get {
            return true;
        }
    }
    internal bool CameraRunning
    {
        get {
            return camera != null;
        }
    }
    internal int PreviewCount
    {
        get {
            return rows.Items.Count;
        }
    }
    internal int ProposedCount
    {
        get {
            return picks.Count(c => c.Entry != null || c.Create);
        }
    }
    internal bool ReadyToCommit
    {
        get {
            return apply.Enabled;
        }
    }
    static readonly Color Ink = Color.FromArgb(24, 43, 61), Teal = Color.FromArgb(0, 102, 100);
    static Label L(string s)
    {
        return new Label { Text = s, AutoEllipsis = true, UseMnemonic = false,
                           TextAlign = ContentAlignment.MiddleLeft };
    }
    T Put<T>(T c, int x, int y, int w, int h, AnchorStyles more = AnchorStyles.Right)
        where T : Control
    {
        c.Bounds = new Rectangle(x, y, w, h);
        c.Anchor = AnchorStyles.Top | AnchorStyles.Left | more;
        Controls.Add(c);
        return c;
    }
    void Btn(Button b, string text, bool solid)
    {
        b.Text = text;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = solid ? Teal : Color.Gainsboro;
        b.BackColor = solid ? Teal : Color.White;
        b.ForeColor = solid ? Color.White : Ink;
    }
    static void Drop(ComboBox c)
    {
        c.DropDownStyle = ComboBoxStyle.DropDownList;
        c.IntegralHeight = false;
        c.DropDownHeight = 280;
    }
    internal Wizard(PwDatabase database, bool removable = false)
    {
        this.removable = removable;
        db = database;
        initialPath = db.IOConnectionInfo.Path;
        initialRoot = db.RootGroup;
        initialHash = db.HashOfFileOnDisk == null ? null : db.HashOfFileOnDisk.ToArray();
        StillActive = () => db.IsOpen;
        entries = Vault.Entries(db);
        Text = "OTP Bridge 2.0   /   " + System.IO.Path.GetFileName(initialPath);
        AutoScroll = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Font = new Font("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Color.White;
        ClientSize = new Size(904, 632);
        AutoScrollMinSize = ClientSize;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        var heading = Put(L(I18n.T("OTP Bridge   /   Konten zuordnen", "OTP Bridge   /   Map accounts")), 24, 9, 856, 39);
        heading.Font = new Font(Font.FontFamily, 17, FontStyle.Bold);
        var warning = Put(L(I18n.T("  Nur kopieren: Am Handy niemals „Entfernen“ wählen. Vorhandene OTPs bleiben geschützt.",
                "  Copy only: Never select “Remove” on your phone. Existing OTPs stay protected.")),
                          24, 54, 856, 36);
        warning.BackColor = Color.FromArgb(255, 244, 218);
        warning.ForeColor = Color.FromArgb(103, 61, 8);
        Put(guide, 24, 106, 112, 84, 0);
        guide.SizeMode = PictureBoxSizeMode.Zoom;
        guide.BackColor = Ink;
        Drop(devices);
        Put(devices, 154, 108, 246, 30, 0);
        Put(hd, 409, 106, 105, 32, 0);
        devices.DisplayMember = "Name";
        devices.Items.Add(I18n.T("Kamera auswählen …", "Select a camera …"));
        devices.SelectedIndex = 0;
        Put(start, 514, 105, 173, 34, 0);
        Btn(start, I18n.T("Kameras suchen", "Find cameras"), true);
        start.Click += StartClick;
        Put(openImage,697,105,183,34,0);
        openImage.Name="openImage";
        Btn(openImage,I18n.T("Bild öffnen …", "Open image …"),false); openImage.Click+=PickPicture;
        Put(reset, 697, 151, 183, 34, 0);
        Btn(reset, I18n.T("Vorschau verwerfen", "Discard preview"), false);
        reset.Click += delegate
        {
            ClearPreview();
        };
        Put(status, 154, 142, 536, 49);
        status.UseMnemonic = false;
        status.ForeColor = Teal;
        status.Text = I18n.T("Kamera auswählen oder ein lokales QR-Bild öffnen (PNG, JPG).", "Select a camera or open a local QR image (PNG, JPG).");
        Put(caption, 24, 200, 856, 25).Font =
            new Font(Font, FontStyle.Bold);
        Put(rows, 24, 232, 856, 196);
        rows.CheckBoxes = true;
        rows.AccessibleName = I18n.T("Konten zur Übernahme anhaken", "Check the accounts to import");
        rows.ItemChecked += delegate { if (!updating) RefreshState(); };
        rows.View = View.Details;
        rows.ShowItemToolTips = true;
        rows.MultiSelect = false;
        rows.FullRowSelect = true;
        rows.HideSelection = false;
        rows.SmallImageList = new ImageList { ImageSize = new Size(1,30) };
        rows.GridLines = false;
        rows.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        rows.Columns.Add(I18n.T("Erkanntes Konto", "Detected account"), 255);
        rows.Columns.Add(I18n.T("Zuordnung", "Mapping"), 104);
        rows.Columns.Add(I18n.T("KeePass-Eintrag", "KeePass entry"), 146);
        rows.Columns.Add(I18n.T("Benutzername", "Username"), 170);
        rows.Columns.Add(I18n.T("Ordner", "Folder"), 113);
        rows.SelectedIndexChanged += delegate
        {
            if (!updating)
                SelectRow();
        };
        Put(detail, 24, 433, 657, 58);
        detail.BackColor = Color.FromArgb(238,247,247);
        detail.Padding = new Padding(10,0,6,0);
        Put(editTarget, 697, 439, 183, 43, 0);
        editTarget.Name = "editTarget";
        editTarget.Click += delegate { OpenPicker(); };
        rows.KeyDown += (sender,e) => { if(e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; OpenPicker(); } };
        SetupPicker();
        SelectRow();
        Put(hint, 24, 494, 856, 36);
        hint.UseMnemonic = false;
        Put(count, 24, 530, 856, 28);
        count.Font = new Font(Font, FontStyle.Bold);
        Put(cancel, 24, 568, 150, 39, 0);
        Btn(cancel, I18n.T("Abbrechen", "Cancel"), false);
        cancel.Name = "discard";
        cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
        CancelButton = cancel;
        Put(apply, 590, 568, 290, 39, 0);
        apply.Name = "review";
        apply.Click += Review;
        Put(review, 20, 98, 864, 463);
        review.Visible = false;
        review.BackColor = Color.White;
        var title = L(I18n.T("Letzte Prüfung   ·   Nur diese Zuordnungen werden übernommen", "Final review   ·   Only these mappings will be applied"));
        title.Bounds = new Rectangle(4, 1, 850, 34);
        title.Font = new Font(Font.FontFamily, 13, FontStyle.Bold);
        review.Controls.Add(title);
        summary.Name = "summary";
        summary.Multiline = summary.ReadOnly = true;
        summary.ShortcutsEnabled = false;
        summary.BackColor = Color.FromArgb(242, 248, 248);
        summary.ForeColor = Ink;
        summary.BorderStyle = BorderStyle.FixedSingle;
        summary.ScrollBars = ScrollBars.Vertical;
        summary.Bounds = new Rectangle(4, 43, 856, 352);
        review.Controls.Add(summary);
        var explain = L(removable
                        ? I18n.T(@"Verschlüsselte Sicherung bleibt auf diesem PC: %LOCALAPPDATA%\OtpBridge\Backups. Mit Strg+S speichern. Bei Cloud-Laufwerken vor und nach dem Import den Abgleich abwarten.",
                                 @"An encrypted backup stays on this PC: %LOCALAPPDATA%\OtpBridge\Backups. Save with Ctrl+S. For cloud storage, wait for sync before import and after saving.")
                        : I18n.T("Vor der Übernahme wird eine verschlüsselte Kopie im selben Ordner geprüft. ",
                                "Before import, an encrypted copy is verified in the same folder. ") +
                        I18n.T("Danach in KeePass mit Strg+S speichern. Nicht angehakte Konten bleiben unverändert.",
                                "Then press Ctrl+S in KeePass to save. Unchecked accounts stay unchanged."));
        explain.Bounds = new Rectangle(4, 397, 856, 62);
        review.Controls.Add(explain);
        Put(back, 670, 568, 210, 39, 0);
        back.Name = "back";
        Btn(back, I18n.T("Zurück zur Auswahl", "Back to selection"), false);
        back.Click += delegate { LeaveReview(); };
        Put(confirm, 250, 568, 330, 39, 0);
        confirm.Name = "confirm";
        confirm.Click += Commit;
        confirm.Visible = back.Visible = false;
        confirm.Enabled = false;
        tick.Tick += delegate
        {
            if (!StillActive())
            {
                Close();
                return;
            }
            if (camera == null) return;
            var now = DateTime.UtcNow;
            var silent = (now - (processed == 0 ? until.AddSeconds(-60) : lastProcessed)).TotalSeconds;
            if (silent >= 10)
            {
                Stop();
                status.Text = (processed == 0 ? I18n.T("Kein Kamerabild angekommen.", "No camera frames received.") :
                    I18n.T("Bildstrom unterbrochen.", "Camera feed interrupted.")) +
                    (hd.Checked ? I18n.T(" Kamera aus. Ohne Full HD neu starten.", " Camera off. Restart without Full HD.") :
                    I18n.T(" Kamera aus. Andere Kamera-Apps und Freigabe prüfen.", " Camera off. Check permissions and other camera apps."));
            }
            else if (now >= until)
            {
                Stop();
                status.Text = I18n.T("Kamera aus · " + processed + " Bilder geprüft, kein QR lesbar. Kleinere Exportgruppe versuchen.",
                    "Camera off · Frames checked: " + processed + ". No readable QR code. Try exporting fewer accounts.");
            }
            else if (silent >= 3)
                status.Text = processed == 0 ? I18n.T("Warte auf erstes Kamerabild …",
                        "Waiting for the first camera frame …") : I18n.T("Keine neuen Bilder · zuletzt Bild ",
                        "No new frames · Last frame: ") + processed;

        };
        Shown += delegate
        {
            tick.Start();
        };
        FormClosing += delegate
        {
            Stop();
            tick.Stop();
        };
        RefreshState();
    }
    void ClearPreview()
    {
        Stop();
        batch = new Batch();
        picks.Clear();
        rows.Items.Clear();
        SelectRow();
        status.Text = I18n.T("Kamera aus. Vorschau geleert, keine Einträge geändert.", "Camera off. Preview cleared. No entries changed.");
        RefreshState();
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
            if (IsDisposed || src != camera)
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
                    "Possible QR pattern, not yet readable.") : I18n.T("Noch kein QR erkannt.", "No QR code detected yet.");
            if ((until - lastProcessed).TotalSeconds < 48)
                note = possible ? I18n.T("QR nicht lesbar. Ggf. weniger Konten pro Export wählen.",
                        "Unreadable QR code. Try exporting fewer accounts.") : I18n.T("Kein QR erkannt. Kameraauswahl prüfen.",
                        "No QR code detected. Check the selected camera.");
            status.Text = String.Format(I18n.T("Bild {0} · {1} × {2} · {3} s\r\n{4}",
                    "Frame {0} · {1} × {2} · {3} s\r\n{4}"), processed, src.Width, src.Height,
                                Math.Max(0, (int)Math.Ceiling((until - lastProcessed).TotalSeconds)), note);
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
    internal void Received(Page page)
    {
        if (batch.Complete || editing >= 0 || pending != null || Applied) return;
        try
        {
            if (!batch.Add(page))
            {
                status.Text = I18n.T("Dieses Bild wurde schon gelesen. Bitte das nächste zeigen.", "This image has already been scanned. Show the next one.");
                return;
            }
            if (!batch.Complete)
            {
                status.Text = String.Format(I18n.T("{0} von {1} QR-Codes erfasst. Nächsten QR " +
                        "per Kamera oder Bilddatei einlesen.",
                        "Scanned {0} of {1} QR codes. Scan the next one using the camera or an image file."),
                        batch.Count, batch.Total);
                return;
            }
            var all = batch.All;
            updating = true;
            foreach (var a in all)
            {
                var suggest = Vault.Suggest(a, entries);
                picks.Add(new Choice(a, suggest, false));
                var l = new ListViewItem(new[] { a.Label, "", "", "", "" });
                rows.Items.Add(l);
                PaintChoice(picks.Count - 1, true);
            }
            updating = false;
            rows.Items[0].Selected = true;
            SelectRow();
            RefreshState();
            status.Text = (batch.Count == 1 ? I18n.T("QR-Code gelesen.", "QR code scanned.") : batch.Count + I18n.T(" QR-Codes gelesen.", " QR codes scanned.")) + " " +
                          (picks.Count == 1 ? I18n.T("Ein Konto", "One account") : picks.Count + I18n.T(" Konten", " accounts")) +
                          I18n.T(" erkannt. Noch nichts übernommen.", " detected. Nothing imported yet.");
        }
        catch (Refusal ex)
        {
            status.Text = ex.Message;
        }
    }
    int Row
    {
        get {
            return rows.SelectedIndices.Count == 1 ? rows.SelectedIndices[0] : -1;
        }
    }
    static string Clean(string text)
    {
        return new string((text ?? "").Select(ch => Char.IsControl(ch) ||
            Char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch).ToArray()).Trim();
    }
    static string Title(PwEntry e)
    {
        var name = Clean(e.Strings.ReadSafe(PwDefs.TitleField));
        return name.Length == 0 ? I18n.T("(Ohne Titel)", "(Untitled)") : name;
    }
    static string Login(PwEntry e) { return Clean(e.Strings.ReadSafe(PwDefs.UserNameField)); }
    static string Folder(PwEntry e)
    {
        var names=new List<string>();
        for (var g=e.ParentGroup; g!=null && g.ParentGroup!=null; g=g.ParentGroup) names.Add(Clean(g.Name));
        names.Reverse();
        return names.Count==0 ? I18n.T("Hauptordner", "Root folder") : String.Join(" › ",names);
    }
    static string TargetInfo(PwEntry e)
    {
        return Title(e) + "    ·    " + Login(e) + "\r\n" + Clean(e.ParentGroup.GetFullPath(" › ",true)) +
               (Vault.Host(e).Length == 0 ? "" : "    ·    " + Vault.Host(e));
    }
    void PaintChoice(int i, bool proposed)
    {
        var c = picks[i]; var e = c.Entry; var r = rows.Items[i];
        bool open = !c.Create && e == null;
        bool mismatch = e != null && !Vault.User(c.Account,e);
        r.UseItemStyleForSubItems = false;
        r.SubItems[1].Text = c.Create ? I18n.T("Neu", "New") : open ? I18n.T("Ziel wählen", "Set target") :
            mismatch ? I18n.T("Prüfen", "Check") : proposed ? I18n.T("Vorschlag", "Suggested") : I18n.T("Gewählt", "Selected");
        r.SubItems[1].ForeColor = open || mismatch ? Color.SaddleBrown : Teal;
        r.SubItems[1].BackColor = open || mismatch ? Color.FromArgb(255,241,213) : Color.FromArgb(213,245,236);
        r.SubItems[2].Text = c.Create ? I18n.T("Neuer Eintrag", "New entry") : open ? "—" : Title(e);
        r.SubItems[3].Text = c.Create ? c.Account.Name : open ? "" : Login(e);
        r.SubItems[4].Text = c.Create ? I18n.T("Hauptordner", "Root folder") : open ? "" : Folder(e);
        r.ToolTipText = c.Account.Label + (e == null ? "" : "\r\n" + TargetInfo(e));
    }
    void SelectRow()
    {
        int i=Row;
        detail.BackColor = Color.FromArgb(238,247,247);
        editTarget.Enabled = i >= 0 && pending == null;
        if(i<0) {
            detail.Text = batch.Complete ? I18n.T("Ein Konto markieren, um sein Ziel zu prüfen.",
                    "Select an account to check its target.") : I18n.T("Noch kein Konto eingelesen.", "No accounts scanned yet.");
            Btn(editTarget,I18n.T("Ziel suchen", "Find target"),false);
            return;
        }
        var c=picks[i];
        bool open=c.Entry == null && !c.Create;
        detail.Text=c.Entry!=null ? TargetInfo(c.Entry) : c.Account.Label + "\r\n" +
                    (open ? I18n.T("Kein eindeutiges Ziel. Bitte selbst auswählen.",
                            "No unique match. Choose a target manually.") : I18n.T("Neu im Hauptordner · ohne Passwort",
                            "New entry in root folder · no password"));
        if(c.Entry!=null && !Vault.User(c.Account,c.Entry)) {
            detail.BackColor = Color.FromArgb(255,241,213);
            detail.Text = I18n.T("Benutzername weicht ab:  ",
                    "Username mismatch:  ") + c.Account.Name + "  →  " + Login(c.Entry) + "\r\n" + Title(c.Entry) + "    ·    " + Folder(c.Entry);
        }
        Btn(editTarget,open ? I18n.T("Ziel suchen …", "Find target …") : I18n.T("Ziel ändern …", "Change target …"),open);
    }
    Choice[] Selection()
    {
        return picks.Where((c,i) => i < rows.Items.Count && rows.Items[i].Checked).ToArray();
    }
    bool CanReview(Choice[] plan)
    {
        return !Applied && batch.Complete && camera == null && plan.Length > 0 &&
               plan.All(c => c.Create || c.Entry != null) &&
               !plan.Where(c => c.Entry != null).GroupBy(c => c.Entry.Uuid.ToHexString()).Any(g => g.Count() > 1);
    }
    void LayoutItem(Control item, int x, int y, int width, int height)
    {
        // Use the DPI-scaled size of the fixed reset button; honor form scrolling.
        double sx = reset.Width/183.0, sy = reset.Height/34.0;
        var offset = AutoScrollPosition;
        item.SetBounds(offset.X+(int)Math.Round(x*sx), offset.Y+(int)Math.Round(y*sy),
                       (int)Math.Round(width*sx),(int)Math.Round(height*sy));
    }
    void RefreshState()
    {
        if (pending != null || editing >= 0) return;
        var plan = Selection();
        bool unresolved = plan.Any(c => !c.Create && c.Entry == null);
        start.Enabled = !batch.Complete;
        reset.Enabled = batch.Count > 0 && camera == null;
        openImage.Enabled = camera==null && !batch.Complete;
        openImage.Visible = !batch.Complete;
        foreach(var c in new Control[] {guide,devices,hd,start}) c.Visible = !batch.Complete;
        if (batch.Complete) {
            LayoutItem(status,24,98,660,38);
            LayoutItem(caption,24,141,650,40);
            LayoutItem(rows,24,192,856,232);
        } else {
            LayoutItem(status,154,142,536,49);
            LayoutItem(caption,24,200,856,25);
            LayoutItem(rows,24,232,856,196);
        }
        caption.Text = batch.Complete ? I18n.T("Erkannte Konten   /   ", "Detected accounts   /   ") + picks.Count + "     ·     " +
             picks.Count(c => c.Entry == null && !c.Create) + I18n.T(" ohne Ziel", " without a target") : I18n.T("Erkannte Konten", "Detected accounts");
        apply.Enabled = CanReview(plan);
        Btn(apply, I18n.T("Auswahl prüfen  (", "Review selection  (") + plan.Length + ")", apply.Enabled);
        start.BackColor = start.Enabled ? Teal : Color.White;
        start.ForeColor = start.Enabled ? Color.White : Ink;
        count.Text = String.Format(I18n.T("{0} von {1} ausgewählt    ·    {2} ergänzen    ·    {3} neu",
                "{0} of {1} selected    ·    {2} to update    ·    {3} new"), plan.Length,
                                    picks.Count, plan.Count(c => c.Entry != null), plan.Count(c => c.Create));
        hint.ForeColor = Ink;
        hint.Text = batch.Complete ? I18n.T("Passt der Vorschlag? Direkt anhaken. Ein anderes Ziel wählst du mit Enter oder per Schaltfläche.",
                "Check the box if the suggestion is right. To change the target, press Enter or use the button.")
                                    : I18n.T("Die Übernahme beginnt erst nach deiner Bestätigung.", "Import starts only after you confirm.");
        if (plan.Length > 0 && !apply.Enabled)
        {
            hint.ForeColor = Color.Maroon;
            hint.Text = unresolved ? I18n.T("Für jede angehakte Zeile ein Ziel wählen oder den Haken entfernen.",
                    "Choose a target for each checked row or uncheck it.")
                                   : I18n.T("Dasselbe Ziel ist mehrfach angehakt. Bitte die Zuordnung ändern.",
                                           "More than one checked row has the same target. Change the mapping.");
        }
    }
    void Review(object sender, EventArgs args)
    {
        var plan = Selection();
        if (editing >= 0 || pending != null || !CanReview(plan) || !StillActive()) return;
        pending = plan;
        var lines = new System.Text.StringBuilder();
        lines.AppendLine(I18n.T("Datenbank: ", "Database: ") + initialPath);
        if (removable)
            lines.AppendLine(I18n.T("Wechsellaufwerk: Bis zum Speichern verbunden lassen. Nicht parallel bearbeiten.",
                                    "Removable drive: Keep connected until saved. Do not edit in parallel."));
        lines.AppendFormat(I18n.T("{0} ergänzen   /   {1} neu   /   {2} ausgelassen",
                "{0} to update   /   {1} new   /   {2} skipped"), plan.Count(c => !c.Create),
                           plan.Count(c => c.Create), picks.Count - plan.Length).AppendLine();
        int index = 0;
        foreach (var c in plan)
        {
            lines.AppendLine().AppendFormat("{0}.  {1}", ++index, c.Account.Label).AppendLine();
            if (c.Create) lines.AppendLine(I18n.T("      Neu im Hauptordner, ohne Passwort", "      New entry in root folder, no password"));
            else {
                if (!Vault.User(c.Account,c.Entry)) lines.AppendLine(I18n.T("      Achtung: Benutzername weicht ab.", "      Warning: Username mismatch."));
                lines.AppendLine(I18n.T("      Eintrag:  ", "      Entry:   ") + Title(c.Entry));
                lines.AppendLine(I18n.T("      Konto:   ", "      Account: ") + Login(c.Entry));
                lines.AppendLine(I18n.T("      Ordner:  ", "      Folder:  ") + Folder(c.Entry));
                if (Vault.Host(c.Entry) != "") lines.AppendLine("      Domain:  " + Vault.Host(c.Entry));
            }
        }
        summary.Text = lines.ToString();
        summary.Select(0,0);
        summary.ScrollToCaret();
        foreach (var c in new Control[] { rows, editTarget, devices, hd, start, reset, apply }) c.Enabled = false;
        apply.Visible = false;
        review.BringToFront();
        review.Visible = back.Visible = confirm.Visible = true;
        Btn(confirm, I18n.T("Bestätigen · " + plan.Length + " übernehmen", "Confirm · Import " + plan.Length), true);
        confirm.Enabled = true;
        back.Focus();
    }
    void LeaveReview()
    {
        pending = null;
        summary.Clear();
        confirm.Enabled = false;
        review.Visible = confirm.Visible = back.Visible = false;
        apply.Visible = true;
        rows.Enabled = devices.Enabled = hd.Enabled = true;
        SelectRow();
        RefreshState();
        rows.Focus();
    }
    void Commit(object sender, EventArgs args)
    {
        if (!Visible || IsDisposed || Applied || !StillActive() || pending == null || !confirm.Enabled) return;
        confirm.Enabled = false;
        try
        {
            Refusal.Require(CanReview(pending) && pending.SequenceEqual(Selection()) &&
                            db.RootGroup == initialRoot && initialHash != null && db.HashOfFileOnDisk != null &&
                            initialHash.SequenceEqual(db.HashOfFileOnDisk) && initialPath == db.IOConnectionInfo.Path,
                            I18n.T("Auswahl oder Datenbank geändert. Bitte nochmals prüfen.", "The selection or database has changed. Review it again."));
            BackupPath = Vault.Apply(db, pending, removable);
        }
        catch (Refusal ex)
        {
            LeaveReview();
            status.Text = ex.Message;
            return;
        }
        catch (Exception)
        {
            LeaveReview();
            status.Text = I18n.T("Übernahme abgebrochen. Datei, Berechtigungen und freien Speicher prüfen.",
                    "Import canceled. Check the file, permissions and free space.");
            return;
        }
        Applied = true;
        DialogResult = DialogResult.OK;
        Close();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            tick.Dispose();
            if (camera != null)
                Stop();
            pending = null;
            picks.Clear();
            editing = -1;
            matches.Items.Clear();
            folders.Nodes.Clear();
            catalog.Clear();
            if (rows.SmallImageList != null) rows.SmallImageList.Dispose();
            batch = new Batch();
        }
        base.Dispose(disposing);
    }
}
}