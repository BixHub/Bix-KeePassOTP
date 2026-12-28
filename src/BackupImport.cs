// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace OtpBridge
{
internal static class BackupImport
{
    internal const int MaxBytes = 4 * 1024 * 1024;
    const int MaxItems = 256;

    // Caller owns and clears the file buffer. No deserializer, type resolution or I/O.
    internal static Page Parse(byte[] bytes)
    {
        try
        {
            Require(bytes != null && bytes.Length > 0 && bytes.Length <= MaxBytes);
            var quotas = new XmlDictionaryReaderQuotas { MaxDepth = 8, MaxArrayLength = MaxItems,
                                                         MaxStringContentLength = 262144, MaxBytesPerRead = 4096,
                                                         MaxNameTableCharCount = 4096 };
            var utf8 = new UTF8Encoding(false, true);
            utf8.GetCharCount(bytes);
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, 0, bytes.Length, utf8, quotas, null))
            {
                var root = new Json(bytes, reader).Read();
                var page = new Page { Version = 4, Total = 1, Index = 0 };
                if (root.ContainsKey("schemaVersion"))
                    TwoFas(root, page);
                else
                    Aegis(root, page);
                Require(page.Accounts.Count > 0);
                return page;
            }
        }
        catch (Exception)
        {
            // Parser exceptions may include file contents. Never attach them or return partial pages.
            throw new Refusal(
                I18n.T("Ungültige, verschlüsselte oder nicht unterstützte Sicherung. Nur unverschlüsselte Aegis- " +
                       "oder 2FAS-Dateien mit unterstützten TOTP-Konten sind zulässig.",
                       "Invalid, encrypted or unsupported backup. Use an unencrypted Aegis or 2FAS file containing " +
                       "only supported TOTP accounts."));
        }
    }

    static void Require(bool ok)
    {
        if (!ok)
            throw new FormatException();
    }

    // Aegis docs/vault.md: vault 1, content 3. Never interpret icons or notes.
    static void Aegis(Fields root, Page page)
    {
        root.Only("version header db");
        Require((long)root["version"] == 1);
        var header = ((Fields)root["header"]).Only("slots params");
        Require(header["slots"] == null && header["params"] == null);
        var db = ((Fields)root["db"]).Only("version entries groups", flags: "icons_optimized");
        Require((long)db["version"] == 3);
        foreach (Fields group in db.Groups())
            group.Only("", text: "uuid name");
        foreach (Fields entry in (List<object>)db["entries"])
        {
            entry.Only("type name issuer info groups", text: "uuid note icon icon_mime icon_hash", flags: "favorite");
            Require(entry.Groups().All(item => item is string));
            Require((string)entry["type"] == "totp");
            var info = ((Fields)entry["info"]).Only("secret algo digits period");
            page.Accounts.Add(Totp((string)entry["issuer"], (string)entry["name"], (string)info["secret"],
                                   (string)info["algo"], (long)info["digits"], (long)info["period"]));
        }
    }

    // 2fas-android: BackupContent / BackupService v4, Service defaults. The original
    // link is inert metadata; only the structured fields determine the current OTP.
    static void TwoFas(Fields root, Page page)
    {
        root.Only("schemaVersion services groups servicesEncrypted reference", text: "appVersionName appOrigin account",
                  numbers: "updatedAt appVersionCode");
        foreach (Fields group in root.Groups())
            group.Only("", text: "id name", numbers: "updatedAt", flags: "isExpanded");
        Require((long)root["schemaVersion"] == 4 && root.Get("servicesEncrypted") == null &&
                root.Get("reference") == null);
        foreach (Fields entry in (List<object>)root["services"])
        {
            entry.Only("name secret otp order badge icon", text: "type serviceTypeID groupId", numbers: "updatedAt");
            entry.Metadata("order").Only("", numbers: "position");
            entry.Metadata("badge").Only("", text: "color");
            var icon = entry.Metadata("icon").Only("brand label iconCollection", text: "selected");
            icon.Metadata("brand").Only("", text: "id");
            icon.Metadata("iconCollection").Only("", text: "id");
            icon.Metadata("label").Only("", text: "text backgroundColor");
            var otp =
                ((Fields)entry["otp"])
                    .Only("digits period algorithm counter tokenType", text: "link label account issuer source");
            Require((string)otp["tokenType"] == "TOTP" && (long)(otp.Get("counter") ?? 0L) == 0);
            string service = Label((string)entry["name"]);
            string issuer = Label((string)otp.Get("issuer") ?? "");
            string login = (string)(otp.Get("account") ?? otp.Get("label"));
            page.Accounts.Add(Totp(issuer.Length == 0 ? service : issuer, login, (string)entry["secret"],
                                   (string)otp.Get("algorithm") ?? "SHA1", (long)(otp.Get("digits") ?? 6L),
                                   (long)(otp.Get("period") ?? 30L)));
        }
    }

    static string Label(string text)
    {
        Require(text.Length <= 200 && !text.Any(c => Char.IsControl(c) || c == '{' || c == '}' || c == '\uFFFD' ||
                                                     Char.GetUnicodeCategory(c) == UnicodeCategory.Format ||
                                                     Char.IsSeparator(c) && c != ' '));
        return text.Trim();
    }

    static Account Totp(string issuer, string name, string key, string algorithm, long digits, long period)
    {
        Require(algorithm == "SHA1" || algorithm == "SHA256" || algorithm == "SHA512");
        Require(digits >= 6 && digits <= 8 && period >= 5 && period <= 300 && key.Length <= 416);
        issuer = Label(issuer);
        name = Label(name);
        Require(name.Length > 0);
        return new Account {
            Issuer = issuer,      Name = name,          Algorithm = "HMAC-SHA-" + algorithm.Substring(3),
            Length = (int)digits, Period = (int)period, Key = Decoder.SetupKey(key)
        };
    }

    sealed class Fields : Dictionary<string, object>
    {
        internal object Get(string key)
        {
            object value;
            return TryGetValue(key, out value) ? value : null;
        }

        internal IEnumerable<object> Groups()
        {
            if (!ContainsKey("groups"))
                return Enumerable.Empty<object>();
            return (List<object>)this["groups"];
        }

        internal Fields Metadata(string name)
        {
            return (Fields)Get(name) ?? new Fields();
        }

        // The caller handles the named fields; discarded metadata must also have the expected shape.
        internal Fields Only(string names, string text = "", string numbers = "", string flags = "")
        {
            var allowed = (names + " " + text + " " + numbers + " " + flags).Split(' ');
            Require(Keys.All(k => k.Length > 0 && allowed.Contains(k)));
            foreach (string k in text.Split(' '))
                Require(Get(k) == null || Get(k) is string);
            foreach (string k in numbers.Split(' '))
                Require(Get(k) == null || Get(k) is long);
            foreach (string k in flags.Split(' '))
                Require(Get(k) == null || Get(k) is bool);
            return this;
        }
    }

    // WCF decodes JSON strings and identifies types but accepts some non-JSON syntax.
    // Match punctuation and primitive tokens against the input too, including EOF.
    sealed class Json
    {
        readonly byte[] data;
        readonly XmlDictionaryReader reader;
        int pos, count;

        internal Json(byte[] bytes, XmlDictionaryReader r)
        {
            data = bytes;
            reader = r;
        }

        internal Fields Read()
        {
            Require(reader.Read());
            var root = (Fields)Value();
            Space();
            Require(reader.EOF && pos == data.Length && root != null);
            return root;
        }

        void Space()
        {
            while (pos < data.Length && " \r\n\t".IndexOf((char)data[pos]) >= 0)
                ++pos;
        }

        void Token(string expected)
        {
            Space();
            foreach (char c in expected)
                Require(pos < data.Length && data[pos++] == c);
        }

        object Value()
        {
            Require(++count <= 16384 && reader.IsStartElement() && reader.Depth < 8 && reader.AttributeCount == 1);
            string kind = reader.GetAttribute("type");
            if (kind == "object" || kind == "array")
            {
                bool array = kind == "array";
                Token(array ? "[" : "{");
                var fields = new Fields();
                var items = new List<object>();
                reader.ReadStartElement();
                while (reader.IsStartElement())
                {
                    if (fields.Count + items.Count > 0)
                        Token(",");
                    if (array)
                    {
                        Require(items.Count < MaxItems);
                        items.Add(Value());
                    }
                    else
                    {
                        string key = reader.LocalName;
                        Require(fields.Count < 32 && key.Length <= 48 && !fields.ContainsKey(key));
                        Token("\"" + key + "\"");
                        Token(":");
                        fields.Add(key, Value());
                    }
                }
                Token(array ? "]" : "}");
                reader.ReadEndElement();
                return array ? (object)items : fields;
            }
            string value = reader.ReadElementContentAsString();
            if (kind == "string")
            {
                Token("\"");
                while (data[pos] != '"')
                {
                    byte b = data[pos++];
                    Require(b >= 32);
                    if (b == '\\')
                        Require("\"\\/bfnrtu".IndexOf((char)data[pos++]) >= 0);
                }
                ++pos;
                new UTF8Encoding(false, true).GetByteCount(value);
                return value;
            }
            if (kind == "null")
            {
                Token("null");
                return null;
            }
            if (kind == "boolean")
            {
                Token(value == "true" ? "true" : "false");
                return value == "true";
            }
            long n;
            Require(kind == "number");
            Require(Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n));
            Token(n.ToString(CultureInfo.InvariantCulture));
            return n;
        }
    }
}
}
