// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using System.Drawing;
using System.Globalization;
using KeePassLib;
using KeePass.Util.Spr;
using KeePass.App;
namespace OtpBridge
{
internal static class Live
{
    const string Key="TimeOtp-Secret-Base32";
    internal static bool Belongs(PwDatabase db,PwEntry e)
    {
        if(db==null || !db.IsOpen || e==null || e.ParentGroup==null || db.RootGroup==null) return false;
        var parent=e.ParentGroup;
        for(var g=parent;g!=null;g=g.ParentGroup) {
            if(g.IsVirtual || g.Uuid.Equals(db.RecycleBinUuid) || g.Uuid.Equals(db.EntryTemplatesGroup)) return false;
            if(g==db.RootGroup) return parent.FindEntry(e.Uuid,false)==e;
        }
        return false;
    }
    internal static bool Has(PwEntry e) {return e!=null && e.Strings.Exists(Key);}
    static string Read(PwEntry e,string field,string fallback)
    {
        string name="TimeOtp-"+field;
        return e.Strings.Exists(name)?e.Strings.ReadSafe(name):fallback;
    }
    internal static bool Supported(PwEntry e)
    {
        if(!Has(e) || e.Strings.Exists("TimeOtp-Secret") || e.Strings.Exists("TimeOtp-Secret-Hex") || e.Strings.Exists("TimeOtp-Secret-Base64")) return false;
        string len=Read(e,"Length","6"), alg=Read(e,"Algorithm","HMAC-SHA-1");
        int n=e.Strings.GetSafe(Key).Length;
        return n>=16 && n<=416 && (len=="6" || len=="8") && Read(e,"Period","30")=="30" &&
               (alg=="HMAC-SHA-1" || alg=="HMAC-SHA-256" || alg=="HMAC-SHA-512");
    }
    internal static int Remaining(long unix) { return 30-(int)(unix%30); }
    internal static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
    internal static string Code(PwDatabase db,PwEntry e)
    {
        if(!Supported(e) || !Belongs(db,e)) return "";
        try {
            // Fixed placeholder, no active SPR, field expansion, external handlers or HOTP increment.
            string code=SprEngine.Compile("{TIMEOTP}",new SprContext(e,db,SprCompileFlags.OtpNonActive));
            if(code.Length.ToString(CultureInfo.InvariantCulture)==Read(e,"Length","6") && code.All(c=>c>='0' && c<='9')) return code;
        } catch(Exception) { }
        return "";
    }
    internal static string Format(string code)
    {
        return String.IsNullOrEmpty(code)?"":code.Insert(code.Length/2," ");
    }
    internal static string Label(PwEntry e,string field,string fallback)
    {
        if(e.Strings.GetSafe(field).IsProtected) return fallback;
        var label=new string(e.Strings.ReadSafe(field).Where(c=>!Char.IsControl(c) && !Char.IsSurrogate(c) &&
          Char.GetUnicodeCategory(c)!=UnicodeCategory.Format && !Char.IsSeparator(c) || c==' ').Take(90).ToArray()).Replace(':','-').Trim();
        return String.IsNullOrEmpty(label) || label.Contains("{") || label.Contains("}") ? fallback:label;
    }
    internal static bool RevealAllowed {get{return AppPolicy.Current.UnhidePasswords && AppPolicy.Current.Export;}}
    // Only called by a single-entry, explicit reveal. Never place the seed/URI on the clipboard.
    internal static Bitmap Qr(PwDatabase db,PwEntry e)
    {
        Refusal.Require(RevealAllowed && Belongs(db,e) && Supported(e),I18n.T("Kein unterstütztes TOTP oder Anzeige gesperrt.",
                "No supported TOTP configuration, or display is blocked."));
        string issuer=Uri.EscapeDataString(Label(e,PwDefs.TitleField,"KeePass"));
        string login=Uri.EscapeDataString(Label(e,PwDefs.UserNameField,"Konto"));
        string key=Decoder.SetupKey(e.Strings.ReadSafe(Key)).ReadString().TrimEnd('=');
        string alg=Read(e,"Algorithm","HMAC-SHA-1").Substring(5).Replace("-","");
        string uri="otpauth://totp/"+issuer+":"+login+"?secret="+key+"&issuer="+issuer+"&algorithm="+alg+"&digits="+Read(e,"Length","6")+"&period=30";
        return new ZXing.BarcodeWriter {Format=ZXing.BarcodeFormat.QR_CODE,
            Options=new ZXing.Common.EncodingOptions {Width=408,Height=408,Margin=4}}.Write(uri);
    }
}
}
