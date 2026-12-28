// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using KeePassLib;
using KeePass.App;
using KeePass.Util;
using System.Windows.Forms;
using KeePass.Plugins;
using KeePass.UI;
[assembly:System.Reflection.AssemblyProduct("KeePass Plugin")]
[assembly:System.Reflection.AssemblyDescription("Offline TOTP migration, 2FA column and enrollment QR for KeePass 2")]
[assembly:System.Reflection.AssemblyCompany("OTP Bridge")]
namespace OtpBridge
{
public sealed class OtpBridgeExt : Plugin
{
    IPluginHost host;
    CodeColumn column;
    ListView list;
    Timer timer;
    const string MaskKey="OtpBridge.MaskCodes";
    bool masked,cleared;
    long last=-1;
    public override bool Initialize(IPluginHost h)
    {
        if(h==null || host!=null) return false;
        host=h;
        try {
            masked=h.CustomConfig.GetBool(MaskKey,false);
            column=new CodeColumn(Copy);
            h.ColumnProviderPool.Add(column);
            list=h.MainWindow.Controls.Find("m_lvEntries",true).OfType<ListView>().FirstOrDefault();
            timer=new Timer{Interval=200};timer.Tick+=Tick;timer.Start();
            return true;
        } catch(Exception) {Terminate();return false;}
    }
    void Tick(object sender,EventArgs args)
    {
        if(host==null || list==null || list.IsDisposed || !list.IsHandleCreated) return;
        long t=Live.Now;if(t==last)return;last=t;
        try {
            var layout=KeePass.Program.Config.MainWindow.EntryListColumns;
            var c=layout.FirstOrDefault(x=>x.Type==KeePass.App.Configuration.AceColumnType.PluginExt && x.CustomName=="2FA");
            if(c==null)return;
            bool hide=masked || c.HideWithAsterisks || !AppPolicy.Current.UnhidePasswords;
            if(hide && cleared)return;
            if(!hide && (!list.Visible || host.MainWindow.WindowState==FormWindowState.Minimized))return;
            CodeColumn.Refresh(list,layout,host.Database,hide);cleared=hide;
        } catch(Exception) { /* List is being recreated, retry next tick without logging data. */ }
    }
    public override void Terminate()
    {
        if(timer!=null){timer.Stop();timer.Tick-=Tick;timer.Dispose();timer=null;}
        if(host!=null && column!=null) {
            try{CodeColumn.Refresh(list,KeePass.Program.Config.MainWindow.EntryListColumns,null,true);}catch(Exception){}
            host.ColumnProviderPool.Remove(column);
        }
        column=null;list=null;host=null;
    }
    PwEntry Selected()
    {
        if(host==null || host.MainWindow.IsDisposed || host.MainWindow.GetSelectedEntriesCount()!=1) return null;
        var e=host.MainWindow.GetSelectedEntry(true);
        return Live.Belongs(host.Database,e) && Live.Supported(e)?e:null;
    }
    void Copy(PwEntry e)
    {
        if(e==null || e!=Selected() || !AppPolicy.Try(AppPolicyId.CopyToClipboard))return;
        try {
            var db=host.Database;
            long t=Live.Now;string code=Live.Code(db,e);
            if(t/30!=Live.Now/30) code=Live.Code(db,e);
            if(code.Length!=0 && e==Selected() && db==host.Database && ClipboardUtil.Copy(code,false,true,e,db,host.MainWindow.Handle)) {
                host.MainWindow.StartClipboardCountdown();return;
            }
        } catch(Exception) { }
        MessageBox.Show(host.MainWindow,I18n.T("Kein Code kopiert. Bitte TOTP und Zwischenablage prüfen.",
                "No code copied. Check TOTP and the clipboard."),"OTP Bridge");
    }
    void View(bool setup)
    {
        var e=Selected();if(e==null || !AppPolicy.Try(AppPolicyId.UnhidePasswords) || (setup && !AppPolicy.Try(AppPolicyId.Export)))return;
        var db=host.Database;var key=e.Strings.GetSafe("TimeOtp-Secret-Base32");
        using(var view=new Display(db,e,setup,()=>host!=null && db==host.Database && e==Selected() &&
              Object.ReferenceEquals(key,e.Strings.GetSafe("TimeOtp-Secret-Base32")),()=>Copy(e),setup?30:60)) {
            GlobalWindowManager.AddWindow(view,view);
            try {view.ShowDialog(host.MainWindow);}finally{GlobalWindowManager.RemoveWindow(view);}
        }
    }
    public override ToolStripMenuItem GetMenuItem(PluginMenuType t)
    {
        if(t==PluginMenuType.Main) return new ToolStripMenuItem(I18n.T("OTP Bridge – QR-Code importieren…", "OTP Bridge – Import QR code…"),null,Open);
        if(t!=PluginMenuType.Entry) return null;
        var menu=new ToolStripMenuItem("OTP Bridge");
        var copy=new ToolStripMenuItem(I18n.T("2FA-Code kopieren", "Copy 2FA code"),null,delegate{Copy(Selected());}){Name="copyCode"};
        var show=new ToolStripMenuItem(I18n.T("2FA-Code anzeigen…", "Show 2FA code…"),null,delegate{View(false);}){Name="showCode"};
        var setup=new ToolStripMenuItem(I18n.T("Einrichtungs-QR-Code anzeigen…", "Show setup QR code…"),null,delegate{View(true);}){Name="showSetup"};
        var import=new ToolStripMenuItem(I18n.T("QR-Code importieren…", "Import QR code…"),null,Open){Name="importQr"};
        var mask=new ToolStripMenuItem(I18n.T("Codes in der 2FA-Spalte verdecken", "Hide codes in the 2FA column")){Name="maskCodes",Checked=masked};
        mask.Click+=delegate {
            if(host==null)return;
            masked=!masked;mask.Checked=masked;host.CustomConfig.SetBool(MaskKey,masked);
            last=-1;cleared=false;Tick(null,EventArgs.Empty);
        };
        menu.DropDownItems.AddRange(new ToolStripItem[]{copy,show,setup,new ToolStripSeparator(),import,new ToolStripSeparator(),mask});
        menu.DropDownOpening+=delegate {
            bool available=Selected()!=null;
            copy.Enabled=available && AppPolicy.Current.CopyToClipboard;
            show.Enabled=available && AppPolicy.Current.UnhidePasswords;
            setup.Enabled=available && Live.RevealAllowed;
            import.Enabled=host!=null && host.Database!=null && host.Database.IsOpen;
            mask.Checked=masked;
        };
        return menu;
    }
    void Open(object sender, EventArgs args)
    {
        var db = host.Database;
        string backup = null;
        try
        {
            bool removable;
            Vault.Ready(db, out removable);
            using (var wizard = new Wizard(db, removable))
            {
                wizard.StillActive = () => host != null && host.Database == db && db.IsOpen;
                GlobalWindowManager.AddWindow(wizard, wizard);
                try
                {
                    wizard.ShowDialog(host.MainWindow);
                    if (wizard.Applied) backup = wizard.BackupPath;
                }
                finally
                {
                    GlobalWindowManager.RemoveWindow(wizard);
                }
            }
            if (backup != null)
            {
                host.MainWindow.UpdateUI(false, null, false, null, true, null, true);
                MessageBox.Show(host.MainWindow, I18n.T("Auswahl übernommen. Jetzt mit Strg+S speichern.\n",
                        "Selection applied. Press Ctrl+S to save now.\n") +
                    I18n.T("Am Handy alle Konten behalten.\n\nSicherung: ", "Keep all accounts on your phone.\n\nBackup: ") + backup, "OTP Bridge");
            }
        }
        catch (Refusal ex)
        {
            MessageBox.Show(host.MainWindow, ex.Message, "OTP Bridge");
        }
        catch (System.IO.IOException)
        {
            MessageBox.Show(host.MainWindow, I18n.T("Laufwerk nicht lesbar. Bitte Verbindung und Dateistatus prüfen.",
                    "Cannot read the drive. Check the connection and file status."), "OTP Bridge");
        }
        catch (Exception)
        {
            MessageBox.Show(
                host.MainWindow,
                I18n.T("Bitte Datenbankstatus und Plugin-Dateien prüfen. Keine automatische Speicherung.",
                        "Check the database status and plugin files. Changes are not saved automatically."),
                "OTP Bridge");
        }
    }
}
}