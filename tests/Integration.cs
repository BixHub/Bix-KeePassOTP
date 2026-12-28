// Test-only, private Xvfb display. Never run on a personal desktop.
using System;
using System.Linq;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using KeePassLib;
using KeePassLib.Security;
using KeePassLib.Keys;
using KeePassLib.Serialization;
using KeePass.App.Configuration;
using KeePass.UI;
using KeePass.Plugins;
using OtpBridge;
using System.IO;
partial class Tests {
    static void Snap(Form w,string name){w.Location=new Point(280,144);w.Refresh();using(var b=new Bitmap(w.ClientSize.Width,w.ClientSize.Height)) using(var g=Graphics.FromImage(b)) {
        g.CopyFromScreen(w.PointToScreen(Point.Empty),Point.Empty,w.ClientSize);b.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);
    }}
    static void Pump(int n){var sw=System.Diagnostics.Stopwatch.StartNew();while(sw.ElapsedMilliseconds<n){Application.DoEvents();System.Threading.Thread.Sleep(15);}}
    [STAThread] static void Integration(){
        if(Path.DirectorySeparatorChar!='/' || Environment.GetEnvironmentVariable("OTP_TEST_XVFB")!="yes")throw new Exception("Requires disposable Xvfb");
        SmartTests();
        using(var mw=new KeePass.Forms.MainForm()) {mw.StartPosition=FormStartPosition.Manual;mw.Bounds=new Rectangle(200,100,840,690);var db=mw.ActiveDatabase;var key=new CompositeKey();key.AddUserKey(new KcpPassword("test-only"));
        var file=Path.Combine(Path.GetTempPath(),"fake-"+Guid.NewGuid().ToString("N")+".kdbx");db.New(IOConnectionInfo.FromPath(file),key);
        var accounts=Decoder.Parse(Fixture.Example()).Accounts;
        var entry=ExampleEntry(db,accounts[0]);var e8=ExampleEntry(db,accounts[1]);db.Save(null);
        using(var pane=new Form{Text="Test",ClientSize=new Size(650,194),Font=new Font("DejaVu Sans",10)}) {
            var dummy=new DummyHost{Window=mw,Db=db};var h=(IPluginHost)dummy.GetTransparentProxy();
            var plugin=new OtpBridgeExt();Check(plugin.Initialize(h),"plugin initialized");
            var col=dummy.Pool.Single();KeePass.Program.ColumnProviderPool.Add(col);
            var list=(ListView)mw.Controls.Find("m_lvEntries",true).Single();pane.Controls.Add(list);list.Dock=DockStyle.Fill;list.View=View.Details;list.HeaderStyle=ColumnHeaderStyle.Nonclickable;
            list.Columns.Clear();var layout=KeePass.Program.Config.MainWindow.EntryListColumns; layout.Clear();
            foreach(var c in new[]{new AceColumn(AceColumnType.Title,"",false,130),new AceColumn(AceColumnType.UserName,"",false,275),new AceColumn(AceColumnType.PluginExt,"2FA",false,210)}) {layout.Add(c);list.Columns.Add(c.GetDisplayName(),c.Width);}
            foreach(var e in new[]{entry,e8}) {var r=list.Items.Add(e.Strings.ReadSafe("Title"));r.Tag=new PwListItem(e);r.SubItems.Add(e.Strings.ReadSafe("UserName"));r.SubItems.Add(col.GetCellData("2FA",e));}
            pane.Show();list.Items[0].Selected=true;list.Items[1].Focused=true;list.Focus();Pump(600);
            Console.WriteLine("Selected: {0}/{1}/{2} (list: {3}, db: {4}, visible: {5})",list.SelectedItems.Count,mw.GetSelectedEntriesCount(),mw.GetSelectedEntry(true)==entry,list.Items.Count,mw.ActiveDatabase.IsOpen,list.Visible);
            Check(mw.GetSelectedEntriesCount()==1 && mw.GetSelectedEntry(true)==entry,"real KeePass selection identity");
            Check(list.Items[0].SubItems[2].Text.EndsWith(" s"),"real KeePass list refreshed by plugin timer");
            Snap(pane,"column");
            {long epoch=Live.Now/30;var sw=System.Diagnostics.Stopwatch.StartNew();
            while(Live.Now/30==epoch && sw.Elapsed.TotalSeconds<32)Pump(100);
            Pump(650);Check(Live.Now/30!=epoch && list.Items[0].SubItems[2].Text.StartsWith(Live.Format(Live.Code(db,entry))),"native timer passed actual 30-second rollover");}
            var click=typeof(KeePass.Forms.MainForm).GetMethod("PerformDefaultAction",BindingFlags.Instance|BindingFlags.NonPublic);
            Clipboard.Clear();list.Items[0].SubItems[2].Text="stale";
            string before=Live.Code(db,entry);click.Invoke(mw,new object[]{list,EventArgs.Empty,entry,2});Pump(100);
            string got=Clipboard.GetText();Console.WriteLine("Selected {0} same {1}; expected length {2}, got length {3}; contains {4}, policy {5}, provider {6}",mw.GetSelectedEntriesCount(),mw.GetSelectedEntry(true)==entry,before.Length,got.Length,Clipboard.ContainsText(),KeePass.App.AppPolicy.Current.CopyToClipboard,KeePass.Program.ColumnProviderPool.SupportsCellAction("2FA"));Check(got.Length==6 && (before==got || got==Live.Code(db,entry)),"KeePass default double-click handler copies only fresh digits to Xvfb clipboard");Clipboard.Clear();
            using(var menu=plugin.GetMenuItem(PluginMenuType.Entry)) {
                menu.DropDownItems["maskCodes"].PerformClick();Pump(200);
                Check(!list.Items[0].SubItems[2].Text.Any(Char.IsDigit),"masked native cell");
                menu.DropDownItems["copyCode"].PerformClick();Pump(100);Check(Clipboard.GetText().Length==6,"masked context command copies digits");Clipboard.Clear();
                menu.DropDownItems["maskCodes"].PerformClick();Pump(100);
                using(var tick=new Timer {Interval=430}) {
                    int n=0;
                    tick.Tick+=delegate {var view=Application.OpenForms.OfType<Display>().FirstOrDefault();if(view==null){if(++n>6)throw new Exception("no dialog");return;}
                        if(n==0){Snap(view,"consent");Find<Button>(view,"reveal").PerformClick();n++;}
                        else {Check(Find<PictureBox>(view,"qr").Image!=null,"single-setup menu reaches QR view");tick.Stop();view.Close();}};
                    tick.Start();menu.DropDownItems["showSetup"].PerformClick();Check(n==1 && !Clipboard.ContainsText(),"QR gated and clipboard unchanged");
                }
                using(var tick=new Timer{Interval=560}) {
                    bool shown=false;
                    tick.Tick+=delegate{var view=Application.OpenForms.OfType<Display>().FirstOrDefault();if(view==null)return;shown=true;Snap(view,"code");tick.Stop();view.Close();};
                    tick.Start();menu.DropDownItems["showCode"].PerformClick();Check(shown,"show code dialog opened from context menu");
                }
                Check(!Clipboard.ContainsText(),"display did not write clipboard");
                list.MultiSelect=true;list.Items[1].Selected=true;Pump(80);
                menu.DropDownItems["copyCode"].PerformClick();Check(mw.GetSelectedEntriesCount()==2 && !Clipboard.ContainsText(),"multiple selected entries refuse copy");
            }
            KeePass.Program.ColumnProviderPool.Remove(col);plugin.Terminate();pane.Close();
        }
        db.Close(); File.Delete(file);}
    }
}
class Go { [STAThread] static void Main(){try{typeof(Tests).GetMethod("Integration",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);}catch(Exception e){Console.WriteLine(e.GetBaseException());Environment.Exit(1);}}}
