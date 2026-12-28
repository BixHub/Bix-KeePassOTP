// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Text;
using OtpBridge;

partial class Tests
{
    static Page ReadBackup(string json)
    {
        return BackupImport.Parse(Encoding.UTF8.GetBytes(json.Replace('\'', '"')));
    }

    static void BackupTests()
    {
        const string entry = @"{'name':'alice','issuer':'B\u00fcro','type':'totp','info':{
            'secret':'JBSWY3DPEHPK3PXP','algo':'SHA256','period':45,'digits':7},
            'groups':[],'note':'not imported','icon':null,'favorite':false}";
        const string aegis = @"{'version':1,'header':{'slots':null,'params':null},'db':{
            'version':3,'groups':[],'icons_optimized':true,'entries':[" +
                             entry + "]}}";
        Page page = ReadBackup(aegis);
        var a = page.Accounts[0];
        Check(page.Version == 4 && page.Total == 1 && page.Index == 0 && page.Accounts.Count == 1 &&
                  a.Name == "alice" && a.Issuer == "Büro" && a.Length == 7 && a.Period == 45 &&
                  a.Algorithm == "HMAC-SHA-256" && a.Key.IsProtected && a.Key.ReadString() == "JBSWY3DPEHPK3PXP",
              "Aegis plaintext TOTP to single preview page");

        const string service = @"{'name':'Example','secret':'jbswy3dpehpk3pxp','updatedAt':1700000000000,
            'otp':{'account':'bob','issuer':'Example','tokenType':'TOTP','counter':0,'algorithm':'SHA512',
            'period':60,'digits':8,'link':'ignored'},'icon':{'label':{'text':'EX','backgroundColor':'Pink'}}}";
        const string twofas = @"{'services':[" + service + @"],'schemaVersion':4,'groups':[],
            'servicesEncrypted':null,'reference':null}";
        var b = ReadBackup(twofas).Accounts[0];
        Check(b.Issuer == "Example" && b.Name == "bob" && b.Period == 60 && b.Length == 8 &&
                  b.Algorithm == "HMAC-SHA-512" && b.Key.IsProtected && b.Key.ReadString() == a.Key.ReadString(),
              "2FAS v4 TOTP settings and lowercase key");
        var defaults = ReadBackup(twofas.Replace("'algorithm':'SHA512'", "'algorithm':null")
                                      .Replace("'period':60,'digits':8,", "")
                                      .Replace("'account':'bob'", "'label':'user'"));
        var c = defaults.Accounts[0];
        Check(c.Algorithm == "HMAC-SHA-1" && c.Period == 30 && c.Length == 6 && c.Name == "user",
              "2FAS nullable settings and label fallback");

        Check(ReadBackup(aegis.Replace(entry, entry + "," + entry.Replace("alice", "eve"))).Accounts[1].Name == "eve",
              "backup account order preserved");
        Reject(() => BackupImport.Parse(null), "missing backup");
        Reject(() => BackupImport.Parse(new byte[BackupImport.MaxBytes + 1]), "backup byte limit");
        byte[] broken = Encoding.UTF8.GetBytes(aegis.Replace('\'', '"'));
        broken[aegis.IndexOf("alice", StringComparison.Ordinal)] = 0xff;
        Reject(() => BackupImport.Parse(broken), "backup invalid UTF-8");
        string huge = new string('A', 262145);
        string many = String.Join(",", System.Linq.Enumerable.Repeat(entry, 257));
        Check(ReadBackup(aegis.Replace(entry, String.Join(",", System.Linq.Enumerable.Repeat(entry, 256))))
                      .Accounts.Count == 256,
              "backup account limit inclusive");
        Check(ReadBackup(aegis.Replace("not imported", new string('A', 32768))).Accounts.Count == 1,
              "bounded metadata larger than one reader chunk");
        string[] invalid = { "",
                             "[]",
                             "{}",
                             "null",
                             aegis + "{}",
                             aegis + ",",
                             aegis + " trailing",
                             aegis.Replace("'version':1", "'version':01"),
                             aegis.Replace("'version':3", "'version':4"),
                             aegis.Replace("'slots':null", "'slots':[]"),
                             aegis.Replace("'params':null", "'params':{}"),
                             "{'version':1,'header':{'slots':null,'params':null},'db':'ciphertext'}",
                             aegis.Replace(entry, ""),
                             aegis.Replace(entry, many),
                             aegis.Replace("not imported", huge),
                             aegis.Replace("alice", new string('a', 201)),
                             aegis.Replace("alice", "{PASSWORD}"),
                             aegis.Replace("alice", "a\nb"),
                             aegis.Replace("alice", @"a\u202Eb"),
                             aegis.Replace("alice", @"a\uD800"),
                             aegis.Replace("alice", @"a\xb"),
                             aegis.Replace("'note':'not imported'", "'note':[[[[[[[[[]]]]]]]]]"),
                             aegis.Replace("'digits':7", "'digits':'7'"),
                             aegis.Replace("'digits':7", "'digits':7,"),
                             aegis.Replace("'digits':7", "'digits':7,'digits':8"),
                             aegis.Replace("'digits':7", "'digits':5"),
                             aegis.Replace("'period':45", "'period':4"),
                             aegis.Replace("'period':45", "'period':301"),
                             aegis.Replace("JBSWY3DPEHPK3PXP", "bad"),
                             aegis.Replace("SHA256", "MD5"),
                             aegis.Replace(entry, entry + "," + entry.Replace("totp", "hotp")),
                             aegis.Replace("'version':1", "'__type':'ignored','version':1"),
                             aegis.Replace("'version':1", "'schemaVersion':4,'services':[], 'version':1"),
                             twofas.Replace("'schemaVersion':4", "'schemaVersion':5"),
                             twofas.Replace("'counter':0", "'counter':1"),
                             twofas.Replace("'servicesEncrypted':null", "'servicesEncrypted':'encrypted'"),
                             twofas.Replace("'reference':null", "'reference':'encrypted'"),
                             twofas.Replace("'tokenType':'TOTP',", ""),
                             twofas.Replace(service, service + "," + service.Replace("TOTP", "STEAM")),
                             twofas.Replace("'algorithm':'SHA512'", "'algorithm':true"),
                             twofas.Replace("bob", ""),
                             twofas.Replace("'link':'ignored'", "'link':{}"),
                             aegis.Replace("'icon':null", "'icon':[]") };
        for (int i = 0; i < invalid.Length; ++i)
        {
            try
            {
                ReadBackup(invalid[i]);
            }
            catch (Refusal ex)
            {
                if (ex.InnerException == null && !ex.Message.Contains("JBSWY") && !ex.Message.Contains("alice"))
                    continue;
            }
            throw new Exception("Expected sanitized backup refusal #" + i);
        }
        Check(true, "malformed, encrypted, mixed, unsupported and ambiguous backups refused without details");
    }
}
