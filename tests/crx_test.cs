// Packages are built and signed here, with keys made here. Nothing is fetched.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

static class CrxTest
{
    static int ok; static string dir;
    static void Is(bool good, string what) { if (!good) throw new Exception("FAILED: " + what); ok++; }
    static void Eq(object a, object b, string what) { if (!Equals(a, b)) throw new Exception("FAILED: " + what + ": got <" + a + "> want <" + b + ">"); ok++; }
    static void No(string part, Action a, string what) { try { a(); } catch (Exception x) { if (!x.Message.Contains(part)) throw new Exception("FAILED: " + what + ": wrong message: " + x); ok++; return; } throw new Exception("FAILED: " + what + ": was let through"); }

    static byte[] Cat(params byte[][] p) { return p.SelectMany(x => x).ToArray(); }
    static byte[] Var(int n) { var b = new List<byte>(); while (n > 127) { b.Add((byte)(n & 127 | 128)); n >>= 7; } b.Add((byte)n); return b.ToArray(); }
    static byte[] F(int no, byte[] v) { return Cat(Var(no << 3 | 2), Var(v.Length), v); }
    static byte[] Der(byte kind, params byte[][] p) { var c = Cat(p); return Cat(new[] { kind }, c.Length < 128 ? new[] { (byte)c.Length } : new byte[] { 0x82, (byte)(c.Length >> 8), (byte)c.Length }, c); }
    static byte[] Num(byte[] v) { return Der(2, v[0] > 127 ? new byte[1] : new byte[0], v); }
    static byte[] Sha(byte[] b) { using (var h = SHA256.Create()) return h.ComputeHash(b); }
    static string Id(byte[] key) { return string.Concat(Sha(key).Take(16).Select(b => "" + (char)('a' + b / 16) + (char)('a' + b % 16))); }

    sealed class Maker
    {
        public RSACng rsa = new RSACng(2048); public ECDsaCng ec; public byte[] key;
        public Maker(bool useEc) { if (useEc) { ec = new ECDsaCng(256); var q = ec.ExportParameters(false).Q; key = Der(0x30, Der(0x30, Der(6, new byte[] { 0x2A, 0x86, 0x48, 0xCE, 0x3D, 2, 1 }), Der(6, new byte[] { 0x2A, 0x86, 0x48, 0xCE, 0x3D, 3, 1, 7 })), Der(3, new byte[] { 0, 4 }, q.X, q.Y)); } else key = Crx.KeyOf(rsa.ExportParameters(false)); }
        public byte[] Sign(byte[] all) { if (ec == null) return rsa.SignData(all, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); var s = ec.SignHash(Sha(all)); return Der(0x30, Num(s.Take(32).SkipWhile(x => x == 0).ToArray()), Num(s.Skip(32).SkipWhile(x => x == 0).ToArray())); }
    }
    static byte[] Pack(byte[] zip, byte[] rawId, params Maker[] by)
    {
        var signed = F(1, rawId); var all = Cat(Encoding.ASCII.GetBytes("CRX3 SignedData\0"), BitConverter.GetBytes(signed.Length), signed, zip);
        var head = Cat(by.Select(m => F(m.ec == null ? 2 : 3, Cat(F(1, m.key), F(2, m.Sign(all))))).Concat(new[] { F(4, new byte[300]), F(10000, signed) }).ToArray());
        return Cat(Encoding.ASCII.GetBytes("Cr24"), BitConverter.GetBytes(3), BitConverter.GetBytes(head.Length), head, zip);
    }
    static byte[] Pack(byte[] zip, params Maker[] by) { return Pack(zip, Sha(by[0].key).Take(16).ToArray(), by); }
    static byte[] Zip(params string[] nameAndText)
    {
        var m = new MemoryStream(); using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) for (int i = 0; i < nameAndText.Length; i += 2) { var e = z.CreateEntry(nameAndText[i]); if (nameAndText[i + 1] == "LINK") e.ExternalAttributes = unchecked((int)0xA1FF0000); using (var s = e.Open()) { var b = Encoding.UTF8.GetBytes(nameAndText[i + 1]); s.Write(b, 0, b.Length); } }
        return m.ToArray();
    }
    const string Man = "{\"manifest_version\":3,\"name\":\"T\",\"version\":\"1.2\"}";
    static string[] Files(string d) { return Directory.Exists(d) ? Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(f => f.Substring(d.Length + 1)).OrderBy(x => x, StringComparer.Ordinal).ToArray() : new string[0]; }
    static string Make(string name, params string[] files) { string d = Path.Combine(dir, name); for (int i = 0; i < files.Length; i += 2) { string f = Path.Combine(d, files[i]); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, files[i + 1], new UTF8Encoding(false)); } return d; }

    static int Main()
    {
        dir = Path.Combine(Base.Data, "crx" + Base.Id()); Directory.CreateDirectory(dir);
        try { Addresses(); Packages(); Zips(); Words(); Updates(); Console.WriteLine("ok " + ok); return 0; }
        catch (Exception x) { Console.WriteLine(x); return 1; }
        finally { Directory.Delete(dir, true); }
    }

    static void Addresses()
    {
        const string id = "ddkjiahejlhfcafbddmgiahcphecmpfh"; string store;
        Eq(Crx.StoreId("https://chromewebstore.google.com/detail/ublock-origin-lite/" + id + "?hl=en", out store), id, "new store"); Eq(store, "chrome", "store");
        Eq(Crx.StoreId("https://chromewebstore.google.com/detail/" + id), id, "without a name"); Eq(Crx.StoreId("https://chromewebstore.google.com/detail/x/" + id + "/reviews"), id, "reviews");
        Eq(Crx.StoreId("https://chrome.google.com/webstore/detail/x/" + id), id, "old store"); Eq(Crx.StoreId("https://microsoftedge.microsoft.com/addons/detail/x/" + id, out store), id, "edge"); Eq(store, "edge", "store edge");
        foreach (var bad in new[] { null, "", "x", "http://chromewebstore.google.com/detail/x/" + id, "https://chromewebstore.google.com.evil.com/detail/x/" + id, "https://evil.com/detail/x/" + id, "https://chromewebstore.google.com@evil.com/detail/x/" + id, "https://xchromewebstore.google.com/detail/x/" + id, "https://chromewebstore.google.com/detail/x/" + id + "a", "https://chromewebstore.google.com/category/x/" + id, "https://chromewebstore.google.com:444/detail/x/" + id, "https://chromewebstore.google.com/detail/x/" + id.Replace('d', 'z') })
            Eq(Crx.StoreId(bad), null, "not a store address: " + bad);
        Is(Crx.FetchUrl(id, "chrome").StartsWith("https://clients2.google.com/service/update2/crx?response=redirect&"), "chrome address"); Is(Crx.FetchUrl(id, "edge").StartsWith("https://edge.microsoft.com/extensionwebstorebase/v1/crx?"), "edge address");
        No("not the id", delegate { Crx.FetchUrl("abc&x=1", "chrome"); }, "a made-up id"); No("Chrome store", delegate { Crx.FetchUrl(id, "other"); }, "another store");
        Eq(Crx.Secure(new Uri("http://msedgeextensions.f.tlu.dl.delivery.mp.microsoft.com/a/b?P1=1&P4=a%2bb%3d")).AbsoluteUri, "https://msedgeextensions.sf.tlu.dl.delivery.mp.microsoft.com/a/b?P1=1&P4=a%2bb%3d", "always TLS"); No("not safe", delegate { Crx.Secure(new Uri("file:///c:/x")); }, "a file as the package");
        long seen = 0; Eq(Crx.Take(new MemoryStream(new byte[200000]), -1, 200000, (n, all) => seen = n).Length, 200000, "exactly the limit"); Eq(seen, 200000L, "progress");
        No("200 MB", delegate { Crx.Take(new MemoryStream(new byte[200001]), -1, 200000, null); }, "over the limit, length not told"); No("200 MB", delegate { Crx.Take(new MemoryStream(), 200001, 200000, null); }, "over the limit, length told"); No("short", delegate { Crx.Take(new MemoryStream(new byte[5]), 9, 200000, null); }, "cut off");
    }

    static void Packages()
    {
        string root = Path.Combine(dir, "p"); var a = new Maker(false); var other = new Maker(false); var ec = new Maker(true); string id = Id(a.key);
        var zip = Zip("manifest.json", Man, "js/a.js", "1", "_metadata/verified_contents.json", "x", "_locales/en/messages.json", "{}", "empty/", ""); var crx = Pack(zip, a, other, ec);
        var got = Crx.Unpack(crx, id, root); string to = Path.Combine(root, id, "1.2");
        Eq(got["id"], id, "id"); Eq(got["version"], "1.2", "version"); Eq(got["path"], to, "folder"); Eq(string.Join("|", Files(root)), string.Join("|", new[] { "_locales\\en\\messages.json", "js\\a.js", "manifest.json" }.Select(f => id + "\\1.2\\" + f)), "files, without _metadata");
        var proofs = (List<object>)got["proofs"]; Eq(string.Join(" ", proofs.Select(p => Base.Str(p, "kind") + Base.Yes(p, "ok"))), "RSATrue RSATrue ECDSATrue", "all proofs checked");
        Eq(Base.Str(Base.Load(Path.Combine(to, "manifest.json")), "key"), Convert.ToBase64String(a.key), "key written"); Eq(Crx.Folder(to)["id"], id, "the engine's id is the store's");
        Eq(Crx.Unpack(Pack(zip, ec), Id(ec.key), root)["id"], Id(ec.key), "an id from an elliptic key");
        File.WriteAllText(Path.Combine(to, "left.txt"), "x"); Crx.Unpack(crx, null, root); Is(!File.Exists(Path.Combine(to, "left.txt")), "swapped in whole, not mixed"); Eq(Directory.GetDirectories(Path.Combine(root, id)).Length, 1, "no _new or _old left");

        // every single part: a changed byte in the zip, in the signature, in the signed id
        foreach (int back in new[] { 1, zip.Length / 2, zip.Length }) { var c = (byte[])crx.Clone(); c[c.Length - back] ^= 1; No("does not fit", delegate { Crx.Unpack(c, id, root); }, "changed byte " + back); }
        var ecBad = Pack(zip, a, ec); int sig = ecBad.Length - zip.Length - 10 - 300 - 40; ecBad[sig] ^= 1; No("", delegate { Crx.Unpack(ecBad, id, root); }, "changed second proof");
        No("another extension", delegate { Crx.Unpack(crx, Id(other.key), root); }, "wrong id asked"); No("proves", delegate { Crx.Unpack(Pack(zip, Sha(a.key).Take(16).ToArray(), other), id, root); }, "somebody else signed for this id"); No("proves", delegate { Crx.Unpack(Pack(zip, Sha(a.key).Take(16).ToArray()), id, root); }, "no proof at all");
        No("plain zip", delegate { Crx.Unpack(zip, id, root); }, "plain zip"); No("not an extension package", delegate { Crx.Unpack(new byte[50], id, root); }, "nonsense"); No("not an extension package", delegate { Crx.Unpack(new byte[3], id, root); }, "too short");
        var old = (byte[])crx.Clone(); old[4] = 2; No("CRX2", delegate { Crx.Unpack(old, id, root); }, "CRX2"); foreach (int n in new[] { 13, 200, 700 }) No("damaged", delegate { Crx.Unpack(crx.Take(n).ToArray(), id, root); }, "cut at " + n);
        No("damaged", delegate { Crx.Unpack(Pack(new byte[100], a), id, root); }, "signed nonsense instead of a zip");
        var rnd = new Random(7); for (int i = 0; i < 300; i++) { var c = (byte[])crx.Clone(); c[4 + rnd.Next(crx.Length - zip.Length - 4)] ^= (byte)(1 << rnd.Next(8)); try { Crx.Unpack(c, id, Path.Combine(dir, "fuzz")); } catch (Exception x) { Is(x.GetType() == typeof(Exception), "a changed header gives a clean message, not " + x); } }

        // names that would leave the folder, all properly signed
        string safe = Path.Combine(dir, "s"); foreach (var n in new[] { "../a.js", "..\\..\\a.js", "js/../../a.js", "/a.js", "\\a.js", "C:/a.js", "C:a.js", "a.js:hidden", "a/.. /b", "a./b", "con", "js/NUL.txt", "a//b", "com1.js" }) No("not safe", delegate { Crx.Unpack(Pack(Zip("manifest.json", Man, n, "x"), a), id, safe); }, "name " + n);
        foreach (byte ch in new byte[] { 10, (byte)'|', 0 }) { var z = Zip("manifest.json", Man, "aQQQb", "x"); for (int k = 0; k + 3 < z.Length; k++) if (z[k] == 'Q' && z[k + 1] == 'Q' && z[k + 2] == 'Q') z[k + 1] = ch; No("not safe", delegate { Crx.Unpack(Pack(z, a), id, safe); }, "letter " + ch + " in a name"); }
        No("a link", delegate { Crx.Unpack(Pack(Zip("manifest.json", Man, "l", "LINK"), a), id, safe); }, "symbolic link"); No("damaged", delegate { Crx.Unpack(Pack(Zip("manifest.json", Man, "Manifest.json", Man), a), id, safe); }, "two manifests");
        No("20,000", delegate { Crx.Unpack(Pack(Zip(new[] { "manifest.json", Man }.Concat(Enumerable.Range(0, 20000).SelectMany(i => new[] { "f" + i, "" })).ToArray()), a), id, safe); }, "too many files");
        Crx.MaxUnpacked = 100000; var big = Zip("manifest.json", Man, "big", new string('x', 100001)); No("1 GB", delegate { Crx.Unpack(Pack(big, a), id, safe); }, "too large");
        // the same, with a list that claims one byte: what counts is what comes out
        int at = Last(big, new byte[] { 0x50, 0x4B, 1, 2 }); Array.Copy(BitConverter.GetBytes(1), 0, big, at + 24, 4); No("", delegate { Crx.Unpack(Pack(big, a), id, safe); }, "too large and lying"); Crx.MaxUnpacked = 1L << 30;
        No("manifest.json", delegate { Crx.Unpack(Pack(Zip("x/manifest.json", Man), a), id, safe); }, "no manifest at the top"); No("version", delegate { Crx.Unpack(Pack(Zip("manifest.json", "{\"version\":\"../1\"}"), a), id, safe); }, "a version that is a path"); No("cannot be read", delegate { Crx.Unpack(Pack(Zip("manifest.json", "{no"), a), id, safe); }, "manifest is no JSON");
        Eq(Files(safe).Length, 0, "a refused package leaves nothing"); Is(!File.Exists(Path.Combine(dir, "a.js")), "nothing outside");

        var wrong = Zip("manifest.json", Man.Replace("{", "{\"key\":\"" + Convert.ToBase64String(other.key) + "\",")); Eq(Crx.Folder((string)Crx.Unpack(Pack(wrong, a), id, root)["path"])["id"], id, "a key of another extension is replaced");
    }
    static int Last(byte[] b, byte[] w) { for (int i = b.Length - w.Length; i >= 0; i--) if (b.Skip(i).Take(w.Length).SequenceEqual(w)) return i; return -1; }

    static void Zips()
    {
        string root = Path.Combine(dir, "z"); var got = Crx.UnpackZip(Zip("my-ext-main/manifest.json", "\uFEFF// mine\n" + Man.Replace("T", "a // b"), "my-ext-main/a.js", "1", "readme.txt", "x"), root);
        string to = (string)got["path"]; Eq(string.Join("|", Files(to)), "a.js|manifest.json", "the folder around it is taken off"); Eq(Crx.Folder(to)["id"], got["id"], "made key gives a fixed id"); Eq(Crx.About(to)["name"], "a // b", "notes go, texts stay");
        No("store package", delegate { Crx.UnpackZip(Pack(Zip("manifest.json", Man), new Maker(false)), root); }, "a package as zip"); No("not a zip", delegate { Crx.UnpackZip(new byte[9], root); }, "nonsense as zip"); No("not safe", delegate { Crx.UnpackZip(Zip("manifest.json", Man, "../x", "1"), root); }, "own zip, bad name"); No("no manifest", delegate { Crx.UnpackZip(Zip("a", "1"), root); }, "zip without a manifest"); No("no manifest", delegate { Crx.Folder(dir); }, "folder without a manifest");
        // the engine gave this id to a keyless folder at this path (measured with WebView2 159)
        Is(IdRule("F:\\Claude\\kladds-browser-work\\spike\\ext") == "npgmfohjmmfkendimoiobigpaigophhj", "id from a path");
        string plain = Make("plain", "manifest.json", Man); Eq(Crx.Folder(plain + "\\")["id"], IdRule(char.ToUpperInvariant(plain[0]) + plain.Substring(1)), "keyless folder");
        Eq(Base.Str(Crx.Call("folder", Base.Map("folder", plain)), "version"), "1.2", "Call"); No("cannot do that", delegate { Crx.Call("x", null); }, "unknown call");
    }
    static string IdRule(string path) { return Id(Encoding.Unicode.GetBytes(path)); }

    static void Words()
    {
        string d = Make("about", "manifest.json", @"{ ""manifest_version"":3, ""version"":""2.0.1"", ""name"":""__MSG_Name__"", ""description"":""__MSG_desc__ __MSG_onlysv__"", ""default_locale"":""sv"", ""icons"":{""16"":""i/16.png"",""32"":""i/32.png"",""48"":""i/gone.png"",""128"":""/i/128.png""},
            ""action"":{""default_popup"":""pop.html""}, ""options_ui"":{""page"":""opt.html""}, ""side_panel"":{""default_path"":""side.html""}, ""permissions"":[""storage"",""cookies"",""tabs"",""debugger"",""newThing"",""webRequestBlocking""], ""optional_permissions"":[""history""], ""host_permissions"":[""https://*.a.com/*"",""https://b.com/*"",""*://c.com:80/*"",""https://d.com/*"",""file:///*""], ""commands"":{} }",
            "_locales/en/messages.json", @"{""name"":{""message"":""Hello $WHO$ $5"",""placeholders"":{""who"":{""content"":""World""}}},""desc"":{""message"":""English""}}", "_locales/sv/messages.json", @"{""name"":{""message"":""Hej""},""onlysv"":{""message"":""Svenska""}}", "i/16.png", "", "i/32.png", "", "i/128.png", "");
        var a = Crx.About(d); Eq(a["name"], "Hello World $5", "name in English, with its placeholder"); Eq(a["description"], "English Svenska", "its own language where English is missing"); Eq(a["icon"], Path.Combine(d, "i\\32.png"), "icon: 48 is missing, so 32");
        Eq(a["popup"] + "|" + a["options"] + "|" + a["panel"] + "|" + a["version"] + "|" + a["manifest"], "pop.html|opt.html|side.html|2.0.1|3", "pages"); Eq(a["everyPage"], false, "not every page"); Eq(a["level"], "strong", "level");
        var p = Base.List(a, "permissions"); Func<string, string> of = t => p.Where(x => Base.Str(x, "text").Contains(t)).Select(x => Base.Str(x, "level") + Base.Yes(x, "later")).FirstOrDefault();
        Eq(of("a.com, b.com, c.com and 1 more"), "carefulFalse", "named sites"); Eq(of("sign-ins"), "strongFalse", "cookies"); Eq(of("newThing"), "carefulFalse", "an unknown right is named"); Eq(of("history"), "strongTrue", "asked later"); Eq(of("storage"), null, "harmless ones are left out"); Eq(Base.Str(p[0], "level"), "strong", "worst first"); Eq(Base.Str(p.Last(), "later"), "True", "later ones last");
        Eq(string.Join(" ", Base.List(a, "lacks").Select(x => Base.Str(x, "name") + Base.Yes(x, "stops"))), "debuggerFalse commandsFalse webRequestBlockingFalse", "what is missing"); Is(Base.Json(a).Length > 100, "goes out as JSON");
        foreach (var all in new[] { "\"host_permissions\":[\"<all_urls>\"]", "\"host_permissions\":[\"https://*/*\"]", "\"content_scripts\":[{\"matches\":[\"*://*/*\"]}]", "\"host_permissions\":[\"*://*.com/*\"]" }) { var e = Crx.About(Make("every", "manifest.json", Man.Replace("{", "{" + all + ","))); Eq(e["everyPage"], true, "every page: " + all); Eq(e["level"], "strong", "level: " + all); }
        var o = Crx.About(Make("old", "manifest.json", "{\"manifest_version\":2,\"name\":\"O\",\"version\":\"1\",\"permissions\":[\"http://*/*\"],\"browser_action\":{\"default_popup\":\"p.html\",\"default_icon\":\"../../x.png\"},\"options_page\":\"o.html\"}")); Eq(o["everyPage"], true, "old kind, every page"); Is(Base.Yes(Base.List(o, "lacks")[0], "stops"), "old kind will not run"); Eq(o["popup"] + "|" + o["options"] + "|" + o["icon"], "p.html|o.html|", "old kind, pages; an icon outside is ignored");
        Eq(Crx.About(Make("calm", "manifest.json", Man))["level"], "calm", "asks for nothing");
    }

    static void Updates()
    {
        foreach (var t in new[] { "1.0 1.0.0 0", "1.2 1.10 -1", "2 1.9.9.9 1", "2026.1223.54 2026.1220.78.0 1", "1.0.0.1 1 1", "3000000000 1 1" }) { var p = t.Split(' '); Eq(Crx.Compare(p[0], p[1]), int.Parse(p[2]), t); Eq(Crx.Compare(p[1], p[0]), -int.Parse(p[2]), t + " turned"); }
        string a = new string('a', 32), b = new string('b', 32), c = new string('c', 32), z = new string('d', 32); var list = new object[] { Base.Map("id", a, "version", "1.0", "store", "chrome"), Base.Map("id", b, "version", "2.0", "store", "chrome"), Base.Map("id", c, "version", "1", "store", "chrome"), Base.Map("id", z, "version", "1", "store", "chrome"), Base.Map("id", "x&y", "version", "1") };
        var one = Crx.AskUrls("chrome", list); Eq(one.Count, 1, "one question"); Is(one[0].Contains("response=updatecheck") && one[0].Contains("&x=id%3D" + a + "%26v%3D1.0%26uc&x=id%3D" + b), "both ids in it"); Is(!one[0].Contains("x&y"), "a made-up id is left out"); Eq(Crx.AskUrls("edge", new object[0]).Count, 0, "nothing to ask");
        var many = Crx.AskUrls("edge", Enumerable.Range(0, 100).Select(i => (object)Base.Map("id", a, "version", "1." + i))); Is(many.Count > 1 && many.All(u => u.Length <= 2000), "long ones are split"); Eq(many.Sum(u => u.Split(new[] { "&x=" }, StringSplitOptions.None).Length - 1), 100, "none is lost");
        // the shape both stores answered with on 2026-12-28
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><gupdate xmlns=\"http://www.google.com/update2/response\" protocol=\"2.0\" server=\"prod\"><daystart elapsed_days=\"7301\"/><app appid=\"" + a + "\" status=\"ok\"><updatecheck codebase=\"https://x/y.crx\" size=\"9\" status=\"ok\" version=\"1.0.1\"/></app><app appid=\"" + b + "\" status=\"ok\"><updatecheck status=\"ok\" version=\"2.0.0\"/></app><app appid=\"" + c + "\" status=\"error-unknownApplication\"/><app appid=\"" + z + "\" status=\"ok\"><updatecheck status=\"noupdate\"/></app></gupdate>";
        var newer = new List<object>(); var gone = new List<string>(); Crx.ReadAnswer(xml, "chrome", list, newer, gone); Eq(newer.Count, 1, "one is newer"); Eq(Base.Str(newer[0], "id") + Base.Str(newer[0], "from") + Base.Str(newer[0], "to"), a + "1.01.0.1", "which"); Eq(string.Join(",", gone), c, "gone from the store");
        No("", delegate { Crx.ReadAnswer("<!DOCTYPE x [<!ENTITY e \"1\">]><x>&e;</x>", "chrome", list, newer, gone); }, "no document types");
    }
}
