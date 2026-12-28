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
    readonly List<FindingRow> findings = new List<FindingRow>();
    readonly Flow flow;
    readonly PwEntry preferred;
    readonly Label heading = L(""), intro = L(""), note = L("");
    readonly CheckBox different = new CheckBox { Name = "differences" };
    readonly Button snip = new Button(), manual = new Button(), file = new Button(), jump = new Button();
    readonly ComboBox scope = new ComboBox();
    readonly List<PwGroup> groups = new List<PwGroup>();
    internal PwEntry Destination { get; private set; }
    bool Report
    {
        get {
            return flow == Flow.Health || flow == Flow.Migrate;
        }
    }
    bool ReadOnly
    {
        get {
            return flow == Flow.Health || flow == Flow.Verify;
        }
    }
    bool Loaded
    {
        get {
            return Report || batch.Complete;
        }
    }
    bool Active()
    {
        return !IsDisposed && StillActive() && db.IsOpen && db.RootGroup == initialRoot;
    }
    Batch batch = new Batch();
    Camera camera;
    readonly Timer tick = new Timer { Interval = 500 };
    DateTime until, lastProcessed;
    int processed;
    bool possible;
    readonly CheckBox hd =
        new CheckBox { Text = "Full HD", Checked = true,
                       AccessibleDescription =
                           I18n.T("Beste verfügbare Auflösung bis 1080p, sonst bis 1280 Pixel Breite.",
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
            return findings.Count(r => r.Allowed && (r.Plan.Entry != null || r.Plan.Create));
        }
    }
    internal bool ReadyToCommit
    {
        get {
            return apply.Enabled;
        }
    }
    static readonly Color Ink = Ui.Ink, Teal = Ui.Teal;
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
    static void Btn(Button b, string text, bool solid)
    {
        Ui.Button(b, text, solid);
    }
    Button ActionButton(Button button, string name, string text, int x, int y, int width, int height, Action action,
                        bool solid = false)
    {
        Put(button, x, y, width, height, 0);
        button.Name = name;
        Btn(button, text, solid);
        button.Click += delegate
        {
            action();
        };
        return button;
    }
    static void Drop(ComboBox c)
    {
        c.DropDownStyle = ComboBoxStyle.DropDownList;
        c.IntegralHeight = false;
        c.DropDownHeight = 280;
    }
    internal Wizard(PwDatabase database, bool removable = false, Flow mode = Flow.Import, PwEntry target = null)
    {
        flow = mode;
        preferred = target;
        this.removable = removable;
        db = database;
        initialPath = db.IOConnectionInfo.Path;
        initialRoot = db.RootGroup;
        initialHash = db.HashOfFileOnDisk == null ? null : db.HashOfFileOnDisk.ToArray();
        StillActive = () => db.IsOpen;
        entries = Vault.Entries(db);
        Text = "KeePassOtpBridge   /   " + System.IO.Path.GetFileName(initialPath);
        SuspendLayout();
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
        MinimizeBox = false;
        Put(heading, 24, 12, 660, 40).Font = new Font(Font.FontFamily, 18, FontStyle.Bold);
        var brand = Put(L("KeePassOtpBridge"), 688, 14, 192, 34);
        brand.ForeColor = Teal;
        brand.TextAlign = ContentAlignment.MiddleRight;
        brand.Font = new Font(Font, FontStyle.Bold);
        Put(intro, 24, 53, 856, 34).ForeColor = Ui.Muted;
        Put(status, 24, 94, 856, 54).ForeColor = Teal;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.BackColor = Ui.Paper;
        status.UseMnemonic = false;
        status.Padding = new Padding(12, 0, 10, 0);
        SetupSources();
        SetupResults();
        SetupPicker();
        SetupReview();
        ActionButton(cancel, "discard", I18n.T("Schließen", "Close"), 24, 568, 112, 40, Close);
        CancelButton = cancel;
        ActionButton(reset, "reset", I18n.T("Neu starten", "Start over"), 148, 568, 110, 40, ClearPreview);
        Put(apply, 690, 568, 190, 40, 0);
        apply.Name = "review";
        apply.Click += Review;
        Put(count, 24, 524, 856, 30).Font = new Font(Font, FontStyle.Bold);
        Put(hint, 24, 482, 856, 40).ForeColor = Ui.Muted;
        ResumeLayout(false);
        if (Report)
            LoadReport();
        tick.Tick += Watch;
        Shown += delegate
        {
            tick.Start();
            SelectRow();
        };
        FormClosing += delegate
        {
            tick.Stop();
            Stop();
        };
        RefreshState();
    }
    internal void StartWith(string name)
    {
        if (Loaded || !Active())
            return;
        var button = new[] { snip, openImage, manual, start }.FirstOrDefault(b => b.Name == name);
        if (button != null)
            button.PerformClick();
    }
    void RefreshState()
    {
        if (pending != null || editing >= 0 || IsDisposed)
            return;
        bool list = Loaded;
        heading.Text = flow == Flow.Health    ? I18n.T("OTP-Bestand", "OTP inventory")
                       : flow == Flow.Migrate ? I18n.T("Altformate migrieren", "Migrate legacy fields")
                       : flow == Flow.Verify  ? I18n.T("Übernahme prüfen", "Verify migration")
                       : list                 ? I18n.T("Konten zuordnen", "Match accounts")
                                              : I18n.T("2FA einrichten", "Set up 2FA");
        intro.Text =
            flow == Flow.Health
                ? I18n.T("Nur lesend. Prüfung der lokalen OTP-Felder, nicht der Anmeldung beim Anbieter.",
                         "Read only. Checks local OTP fields, not sign-in at the provider.")
            : flow == Flow.Migrate
                ? I18n.T(
                      "Nur geprüfte Felder werden ersetzt. Passwörter und bestehende native OTPs bleiben unverändert.",
                      "Only reviewed fields change. Passwords and existing native OTPs stay untouched.")
            : flow == Flow.Verify
                ? I18n.T("Nur lesend. Nach Speichern und erneutem Öffnen die ursprüngliche Quelle einlesen.",
                         "Read only. Save, reopen and scan the original source again.")
                : I18n.T("Nur kopieren. Am Handy keine Konten entfernen. Vorhandene OTPs bleiben geschützt.",
                         "Copy only. Keep accounts on your phone. Existing OTPs remain protected.");
        foreach (var c in new Control[] { guide, devices, hd, start, manual, file, snip, openImage, note, cameraHint })
            c.Visible = !list;
        scope.Visible = scopeLabel.Visible = !list && !ReadOnly && preferred == null;
        scope.Enabled = camera == null && batch.Count == 0;
        start.Enabled = !list;
        openImage.Enabled = snip.Enabled = camera == null && !list;
        manual.Enabled = file.Enabled = openImage.Enabled && batch.Count == 0;
        reset.Visible = !Report && batch.Count > 0;
        reset.Enabled = camera == null;
        finder.Visible = searchLabel.Visible = list && ReadOnly;
        rows.Visible = detail.Visible = caption.Visible = list;
        different.Visible = list && flow != Flow.Migrate && findings.Any(r => r.Good);
        different.Enabled = true;
        caption.Text = String.Format(I18n.T("{0} von {1} Einträgen", "Showing {0} of {1} entries"), rows.Items.Count,
                                     findings.Count);
        var plan = Selection();
        apply.Visible = count.Visible = list && !ReadOnly;
        apply.Enabled = CanReview(plan);
        Btn(apply, I18n.T("Auswahl prüfen  (", "Review selection  (") + plan.Length + ")", apply.Enabled);
        count.Text =
            String.Format(I18n.T("{0} von {1} ausgewählt    ·    {2} ergänzen    ·    {3} neu",
                                 "{0} of {1} selected    ·    {2} updates    ·    {3} new"),
                          plan.Length, findings.Count, plan.Count(c => c.Entry != null), plan.Count(c => c.Create));
        if (flow == Flow.Migrate)
            count.Text = plan.Length + I18n.T(" zur Konvertierung ausgewählt", " selected for conversion");
        hint.ForeColor = Ui.Muted;
        hint.Text =
            ReadOnly ? I18n.T("Keine Änderungen. Der Abgleich ersetzt keinen Anmeldetest beim Anbieter.",
                              "No changes. Local checks do not replace a real sign-in test.")
            : !list  ? I18n.T("Offline   ·   Erst nach Auswahl und Bestätigung wird die Datenbank geändert.",
                              "Offline   ·   Changes require selection and confirmation.")
            : flow == Flow.Migrate
                ? I18n.T("Nur eindeutige Altformate sind auswählbar. Andere Clients können die alten Felder benötigen.",
                         "Only unambiguous legacy fields can be selected. Other clients may require the old fields.")
                : I18n.T("Passende Zeilen einzeln anhaken. Bestehende Schlüssel sind schreibgeschützt.",
                         "Check each desired row. Existing keys are read-only.");
        if (plan.Length > 0 && !apply.Enabled)
        {
            hint.ForeColor = Color.Maroon;
            hint.Text = plan.Any(c => !c.Create && c.Entry == null)
                            ? I18n.T("Für jede Auswahl ein Ziel wählen.", "Choose a target for each checked row.")
                            : I18n.T("Ziel oder Schlüssel mehrfach ausgewählt. Bitte korrigieren.",
                                     "Duplicate target or key. Review your selection.");
        }
        SelectRow();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            tick.Dispose();
            if (camera != null)
                Stop();
            pending = null;
            findings.Clear();
            editing = -1;
            matches.Items.Clear();
            folders.Nodes.Clear();
            catalog.Clear();
            if (rows.SmallImageList != null)
                rows.SmallImageList.Dispose();
            batch = new Batch();
        }
        base.Dispose(disposing);
    }
}
}