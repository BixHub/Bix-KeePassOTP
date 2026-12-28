// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using KeePassLib;
using KeePassLib.Keys;
using KeePassLib.Security;
using KeePassLib.Serialization;
using KeePass.UI;
using KeePass.Plugins;
using KeePass.App.Configuration;
using OtpBridge;
partial class Tests
{
    static PwEntry ExampleEntry(PwDatabase db,Account a)
    {
        var e=new PwEntry(true,true); db.RootGroup.AddEntry(e,true);
        e.Strings.Set("Title",new ProtectedString(false,a.Issuer));
        e.Strings.Set("UserName",new ProtectedString(false,a.Name));
        e.Strings.Set("TimeOtp-Secret-Base32",a.Key);
        e.Strings.Set("TimeOtp-Length",new ProtectedString(false,a.Length.ToString()));
        e.Strings.Set("TimeOtp-Algorithm",new ProtectedString(false,a.Algorithm));
        e.Strings.Set("TimeOtp-Period",new ProtectedString(false,a.Period.ToString()));
        return e;
    }
    static void LiveTests()
    {
        var rollover=DateTimeOffset.FromUnixTimeSeconds(1500000000);
        var threshold=rollover.AddSeconds(-5);
        Check(!Live.ShouldWait(threshold.AddTicks(-1),30),"Smart Copy copies with just over five seconds left");
        Check(!Live.ShouldWait(threshold,30),"Smart Copy copies with exactly five seconds left");
        Check(Live.ShouldWait(threshold.AddTicks(1),30),"Smart Copy waits with just under five seconds left");
        var halfway=threshold.AddMilliseconds(500);
        Check(Live.Remaining(halfway.ToUnixTimeSeconds(),30)==5 && Live.ShouldWait(halfway,30),
            "Smart Copy waits with 4.5 seconds left while the countdown displays five");
        Check(Live.ShouldWait(rollover.AddTicks(-1),5) && !Live.ShouldWait(rollover,5) && Live.ShouldWait(rollover.AddTicks(1),5),
            "Smart Copy resets at the exact rollover of a five-second period");
        var plug=new OtpBridgeExt();
        using(var menu=plug.GetMenuItem(PluginMenuType.Entry)) {
            Check(menu!=null && new[]{"copyCode","showCode","showSetup","importQr","maskCodes"}.All(name=>menu.DropDownItems[name]!=null),"entry context menu with copy, show, setup, import, masking");
        }
        var db=new PwDatabase(); var key=new CompositeKey();key.AddUserKey(new KcpPassword("test-only"));
        var dir=Path.Combine(Path.GetTempPath(),"BridgeLive-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        var file=Path.Combine(dir,"Local.kdbx"); db.New(IOConnectionInfo.FromPath(file),key);
        var a=Decoder.Parse(Fixture.Example()).Accounts;
        var e=ExampleEntry(db,a[0]);var e8=ExampleEntry(db,a[1]);
        var blank=new PwEntry(true,true);db.RootGroup.AddEntry(blank,true);
        db.Save(null);var original=File.ReadAllBytes(file);
        Check(Live.Belongs(db,e) && !Live.Belongs(db,e.CloneDeep()) && !Live.Belongs(new PwDatabase(),e),"require current entry identity in unlocked database");
        Check(Live.Code(db,blank)=="" && Live.Code(db,null)=="","no OTP for non-TOTP or empty entry");
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();string code=Live.Code(db,e);
        Check(code==Expected(now,Fixture.Key,6)||code==Expected(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Fixture.Key,6),"native live code matches independent reference");
        Check(Live.Code(db,e8).Length==8 && Live.Remaining(29)==1 && Live.Remaining(30)==30,"8 digits, countdown rollover and no zero-second interval");
        foreach(var target in new[]{e,e8}) {
            using(var image=Live.Qr(db,target)) {
                var parsed=Decoder.Frame(image).Accounts.Single();
                Check(parsed.Name==target.Strings.ReadSafe("UserName") && parsed.Issuer==target.Strings.ReadSafe("Title") &&
                    parsed.Key.ReadString()==target.Strings.ReadSafe("TimeOtp-Secret-Base32") && parsed.Algorithm==target.Strings.ReadSafe("TimeOtp-Algorithm") && parsed.Length.ToString()==target.Strings.ReadSafe("TimeOtp-Length"),"setup QR scanned back with correct identity, seed and parameters");
            }
        }
        TestCells(db,e,blank); TestDisplay(db,e);
        Check(!db.Modified && e.History.UCount==0 && original.SequenceEqual(File.ReadAllBytes(file)) && Directory.GetFiles(dir).Length==1,"no vault changes, history, image files or backup on read-only actions");
        bool old=KeePass.App.AppPolicy.Current.Export;
        try {KeePass.App.AppPolicy.Current.Export=false;Reject(()=>Live.Qr(db,e),"blocked export policy suppresses setup QR");}
        finally {KeePass.App.AppPolicy.Current.Export=old;}
        e8.Strings.Set("Title",new ProtectedString(false,"Fähre & Co"));
        e8.Strings.Set("UserName",new ProtectedString(false,"team+otp@example.invalid"));
        e8.Strings.Set("TimeOtp-Algorithm",new ProtectedString(false,"HMAC-SHA-512"));
        using(var rendered=Live.Qr(db,e8)) {
            var parsed=Decoder.Frame(rendered).Accounts.Single();
            Check(parsed.Issuer=="Fähre & Co" && parsed.Name=="team+otp@example.invalid" && parsed.Algorithm=="HMAC-SHA-512" && parsed.Length==8,"UTF-8 labels and punctuation round trip with SHA512");
        }
        e8.Strings.Set("UserName",new ProtectedString(true,"sensitive"));
        using(var rendered=Live.Qr(db,e8))Check(Decoder.Frame(rendered).Accounts.Single().Name=="Konto","protected login not included as QR label");
        e.Strings.Set("TimeOtp-Period",new ProtectedString(false,"45"));
        e.Strings.Set("TimeOtp-Length",new ProtectedString(false,"7"));
        Check(Live.Supported(e) && Live.Code(db,e).Length==7,"native 7-digit code with 45-second period");
        using(var rendered=Live.Qr(db,e)) {
            var parsed=Decoder.Frame(rendered).Accounts.Single();
            Check(parsed.Period==45 && parsed.Length==7,"setup QR retains custom period and seven digits");
        }
        foreach(int period in new[]{5,45,300}) {
            e.Strings.Set("TimeOtp-Period",new ProtectedString(false,period.ToString()));
            Check(Live.Period(e)==period && Live.Remaining(period-1,period)==1 && Live.Remaining(period,period)==period &&
                Live.Code(db,e).Length==7,"period-specific countdown and native code: "+period);
        }
        using(var view=new Display(db,e,false,()=>true,()=>{},30)) {
            view.Show();Application.DoEvents();
            Check(Find<Label>(view,"digits").Text.Count(Char.IsDigit)==7 &&
                Find<ProgressBar>(view,"life").Maximum==300,"custom-period viewer uses seven digits and full countdown scale");
            e.Strings.Set("TimeOtp-Length",new ProtectedString(false,"6"));
            view.Pulse();Check(!view.Visible,"changing OTP parameters disarms viewer");
        }
        foreach(string value in new[]{"", "4", "301", "030", "30 ", "+30", "0", "-1", "30\0", "2147483648"}) {
            e.Strings.Set("TimeOtp-Period",new ProtectedString(false,value));
            Check(!Live.Supported(e) && Live.Code(db,e)=="","invalid period blocked");
        }
        Reject(()=>Live.Qr(db,e),"invalid period never silently converted for QR");
        e.Strings.Remove("TimeOtp-Period");
        Check(Live.Period(e)==30 && Live.Supported(e),"missing period defaults to 30");
        e.Strings.Set("TimeOtp-Length",new ProtectedString(false,"9"));
        Check(!Live.Supported(e),"unsupported digit length blocked");
        e.Strings.Remove("TimeOtp-Length");
        e.Strings.Set("TimeOtp-Secret",new ProtectedString(true,"unrelated"));
        Check(Live.Code(db,e)=="","ambiguous key fields fail closed");
        e.Strings.Remove("TimeOtp-Secret");e.Strings.Set("TimeOtp-Secret-Base32",new ProtectedString(true,"INVALID!INVALID!"));
        Check(!Live.Supported(e) && Live.Code(db,e)=="","invalid base32 rejected despite plausible length");
        Reject(()=>Live.Qr(db,e),"malformed secret not exported");
        db.Close(); Check(Live.Code(db,e8)=="","no code after lock");
        Reject(()=>Live.Qr(db,e8),"no setup after lock"); File.Delete(file);Directory.Delete(dir);
    }

    static void TestCells(PwDatabase db,PwEntry e,PwEntry blank)
    {
        int clicks=0;PwEntry clicked=null;
        var col=new CodeColumn(delegate(PwEntry target){ clicks++;clicked=target; });
        Check(col.GetCellData("2FA",blank)=="" && !col.SupportsCellAction("Title"),"no OTP data in other columns");
        using(var pane=new Form()) using(var list=new ListView()) {
            list.View=View.Details;list.Dock=DockStyle.Fill;list.Columns.Add("Titel",95);list.Columns.Add("2FA",175);
            var row=list.Items.Add("Atlas");row.Tag=new PwListItem(e);row.SubItems.Add("");
            var other=list.Items.Add("Leer");other.Tag=new PwListItem(blank);other.SubItems.Add("");
            pane.Controls.Add(list);pane.Show(); Application.DoEvents();
            var layout=new System.Collections.Generic.List<AceColumn>{new AceColumn(AceColumnType.Title),new AceColumn(AceColumnType.PluginExt,"2FA",false,175)};
            CodeColumn.Refresh(list,layout,db,false);Application.DoEvents();
            Check(row.SubItems[1].Text.Contains(" s") && row.SubItems[1].Text.Count(Char.IsDigit)>=7 && other.SubItems[1].Text=="" && row.Text=="Atlas","visible 2FA and countdown on correct list row");
            row.SubItems[1].Text="000 000   0 s";
            CodeColumn.Refresh(list,layout,db,false);
            Check(!row.SubItems[1].Text.EndsWith(" 0 s"),"stale visible text is refreshed");
            CodeColumn.Refresh(list,layout,db,true);
            Check(!row.SubItems[1].Text.Any(Char.IsDigit),"masked preference clears digits");
            col.PerformCellAction("Title",e);col.PerformCellAction("2FA",e);
            Check(clicks==1 && clicked==e,"cell action receives actual entry, never formatted text");
            layout[1].HideWithAsterisks=true; CodeColumn.Refresh(list,layout,db,false);
            Check(!row.SubItems[1].Text.Any(Char.IsDigit),"native column mask respected");
            layout[1].HideWithAsterisks=false;layout[1].Type=AceColumnType.CustomString;row.SubItems[1].Text="untouched";
            CodeColumn.Refresh(list,layout,db,false);Check(row.SubItems[1].Text=="untouched","same-name custom field untouched");
            pane.Close();
        }
        using(var mw=new KeePass.Forms.MainForm()) {
            var fake=new DummyHost{Window=mw,Db=db}; var host=(IPluginHost)fake.GetTransparentProxy();
            var plugin=new OtpBridgeExt();Check(plugin.Initialize(host) && mw.Controls.Find("m_lvEntries",true).Single() is ListView,"KeePass 2.61 actual entries list resolved");
            Check(!plugin.smartCopy,"Smart Copy is opt-in by default");
            using(var menu=plugin.GetMenuItem(PluginMenuType.Entry)) {
                var mask=(ToolStripMenuItem)menu.DropDownItems["maskCodes"];mask.PerformClick();
                Check(fake.Settings.GetBool("OtpBridge.MaskCodes",false),"mask toggle persists only preference");
                mask.PerformClick();
            }
            plugin.Terminate();
        }
    }
    static void TestDisplay(PwDatabase db,PwEntry e)
    {
        bool valid=true;string copied=null;
        using(var w=new Display(db,e,true,()=>valid,()=>{copied="unwanted";},30)) {
            w.Show();Application.DoEvents();var pic=Find<PictureBox>(w,"qr");
            Check(pic.Image==null && !Find<Button>(w,"copy").Visible,"no automatic QR or copy in setup preview");
            Press(w,"reveal");Check(pic.Image!=null && Decoder.Frame((Bitmap)pic.Image).Accounts.Count==1,"reveal generates one readable setup in memory");
            valid=false;w.Pulse();Application.DoEvents();Check(!w.Visible && pic.Image==null && copied==null,"locked or changed target clears image and closes");
        }
        valid=true;
        using(var w=new Display(db,e,false,()=>valid,()=>{copied=Live.Code(db,e);},30)) {
            w.Show();Application.DoEvents();Check(Find<Label>(w,"digits").Text.Count(Char.IsDigit)==6 && Find<PictureBox>(w,"qr").Image==null,"code viewer shows digits without enrollment QR");
            Press(w,"copy");Check(copied!=null && copied.Length==6 && copied.All(Char.IsDigit),"code-only copy handler");w.Close();
        }
        using(var w=new Display(db,e,true,()=>valid,()=>{},30)) {
            w.Show();Application.DoEvents();Press(w,"reveal");var pic=Find<PictureBox>(w,"qr");
            typeof(Form).GetMethod("OnDeactivate",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(w,new object[]{EventArgs.Empty});
            Check(!w.Visible && pic.Image==null,"QR removed on deactivation");
        }
        using(var w=new Display(db,e,true,()=>valid,()=>{},1)) {
            w.Show();Application.DoEvents();Press(w,"reveal");var pic=Find<PictureBox>(w,"qr");
            System.Threading.Thread.Sleep(1200);Application.DoEvents();w.Pulse();Application.DoEvents();
            Check(!w.Visible && pic.Image==null,"setup display expires and disposes bitmap");
        }
    }
}
