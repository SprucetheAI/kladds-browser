// Extension packages: from a store's address to a checked folder the engine can load, and what an extension may do in plain words.
// Loading it into the engine is done elsewhere. Every message thrown here is written for the person. All of it blocks: call it off the UI thread.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

static class Crx
{
    public const int MaxPackage = 200 << 20, MaxFiles = 20000;
    public static long MaxUnpacked = 1L << 30; // a test makes it small
    public static string Engine = "140.0.0.0"; // the host puts the engine's real version here: the stores only offer what runs on it
    public static Action<string, long, long> OnProgress = delegate { }; // id, bytes so far, all bytes (0 = not told)
    public static string Root { get { return Path.Combine(Base.Data, "extensions"); } }

    public static object Call(string what, object d)
    {
        string store, id;
        if (what == "store") { id = StoreId(Base.Str(d, "url"), out store); return id == null ? null : Base.Map("id", id, "store", store); }
        if (what == "install") { id = Base.Str(d, "id"); return Whole(Unpack(Fetch(id, Base.Str(d, "store"), delegate(long n, long all) { OnProgress(id, n, all); }), id, Root)); }
        if (what == "zip") return Whole(UnpackZip(ReadFile(Base.Str(d, "file")), Root));
        if (what == "folder") return Whole(Folder(Base.Str(d, "folder")));
        if (what == "about") return About(Base.Str(d, "folder"));
        if (what == "newer") return Newer(Base.List(d, "list"));
        throw new Exception("Extensions cannot do that.");
    }
    static Dictionary<string, object> Whole(Dictionary<string, object> got) { got["about"] = About((string)got["path"]); return got; }
    static byte[] ReadFile(string f) { if (new FileInfo(f).Length > MaxPackage) throw new Exception("That file is over 200 MB, too large for an extension."); return File.ReadAllBytes(f); }

    // ---- the stores

    static bool IsId(string s) { return s != null && Regex.IsMatch(s, @"\A[a-p]{32}\z"); }
    public static string StoreId(string url) { string store; return StoreId(url, out store); }
    public static string StoreId(string url, out string store)
    {
        store = null; Uri u; if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out u) || u.Scheme != "https" || !u.IsDefaultPort) return null;
        string from = u.Host == "chromewebstore.google.com" ? "/detail/" : u.Host == "chrome.google.com" ? "/webstore/detail/" : u.Host == "microsoftedge.microsoft.com" ? "/addons/detail/" : null;
        if (from == null || !u.AbsolutePath.StartsWith(from, StringComparison.Ordinal)) return null;
        // detail/<name>/<id> or detail/<id>; the name comes first and could itself look like an id
        var p = u.AbsolutePath.Substring(from.Length).Split('/'); string id = p.Length > 1 && IsId(p[1]) ? p[1] : IsId(p[0]) ? p[0] : null;
        if (id != null) store = from == "/addons/detail/" ? "edge" : "chrome"; return id;
    }

    static string Ask(string store, string kind)
    {
        string at = store == "chrome" ? "https://clients2.google.com/service/update2/crx" : store == "edge" ? "https://edge.microsoft.com/extensionwebstorebase/v1/crx" : null;
        if (at == null) throw new Exception("Extensions come from the Chrome store or the Edge store.");
        return at + "?response=" + kind + "&acceptformat=crx3&prodversion=" + Regex.Match(Engine, @"\A[\d.]+").Value;
    }
    public static string FetchUrl(string id, string store) { if (!IsId(id)) throw new Exception("That is not the id of an extension."); return Ask(store, "redirect") + "&x=id%3D" + id + "%26installsource%3Dondemand%26uc"; }

    // Edge's store points to its file host without TLS, and that name has no certificate; the same files lie behind a second name that has one
    public static Uri Secure(Uri u)
    {
        if (u.Scheme != "http" && u.Scheme != "https") throw new Exception("The store pointed to an address that is not safe.");
        string host = u.Host; if (host.EndsWith(".f.tlu.dl.delivery.mp.microsoft.com", StringComparison.Ordinal)) host = host.Replace(".f.tlu.", ".sf.tlu.");
        return new Uri("https://" + host + (u.Scheme == "https" && !u.IsDefaultPort ? ":" + u.Port : "") + u.PathAndQuery);
    }

    static byte[] Get(string url, long cap, Action<long, long> progress)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var u = new Uri(url);
        try
        {
            for (int hop = 0; hop < 6; hop++)
            {
                var q = (HttpWebRequest)WebRequest.Create(Secure(u)); q.AllowAutoRedirect = false; q.Timeout = 20000; q.ReadWriteTimeout = 30000; // no cookies, no sign-in
                using (var r = (HttpWebResponse)q.GetResponse())
                {
                    int c = (int)r.StatusCode; string to = r.Headers["Location"];
                    if (c >= 300 && c < 400 && to != null) { u = new Uri(q.RequestUri, to); continue; }
                    if (c != 200) throw new Exception("The store has no version of this extension for this browser.");
                    using (var s = r.GetResponseStream()) return Take(s, r.ContentLength, cap, progress);
                }
            }
        }
        catch (WebException x)
        {
            var r = x.Response as HttpWebResponse; if (r == null) throw new Exception("The store cannot be reached right now.");
            int c = (int)r.StatusCode; r.Close(); throw new Exception(c == 404 ? "The store does not have this extension." : "The store answered with error " + c + ".");
        }
        catch (IOException) { throw new Exception("The download broke off. Try again."); }
        throw new Exception("The store kept pointing somewhere else.");
    }
    // at most `cap` bytes, whatever the other side claims; a progress that throws stops it
    public static byte[] Take(Stream s, long all, long cap, Action<long, long> progress)
    {
        const string big = "This extension is larger than 200 MB, so it was not downloaded.";
        if (all > cap) throw new Exception(big); var m = new MemoryStream(all > 0 ? (int)all : 1 << 16); var b = new byte[1 << 16]; int n;
        while ((n = s.Read(b, 0, b.Length)) > 0) { if (m.Length + n > cap) throw new Exception(big); m.Write(b, 0, n); if (progress != null) progress(m.Length, Math.Max(all, 0)); }
        if (all > 0 && m.Length != all) throw new IOException("short"); return m.ToArray();
    }
    public static byte[] Fetch(string id, string store, Action<long, long> progress = null) { return Get(FetchUrl(id, store), MaxPackage, progress); }

    // ---- newer versions

    // as Chrome compares them: number by number, and 1.0 is the same as 1.0.0
    public static int Compare(string a, string b)
    {
        var x = Parts(a); var y = Parts(b);
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++) { long p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0; if (p != q) return p < q ? -1 : 1; } return 0;
    }
    static bool IsVersion(string s) { return s != null && Regex.IsMatch(s, @"\A[0-9]{1,10}(\.[0-9]{1,10}){0,3}\z"); }
    static long[] Parts(string s) { return IsVersion(s) ? s.Split('.').Select(long.Parse).ToArray() : new long[0]; }

    // one question per store, split only when the address would pass the 2000 letters Chrome keeps to
    public static List<string> AskUrls(string store, IEnumerable<object> list)
    {
        var urls = new List<string>(); string head = Ask(store, "updatecheck"), now = head;
        foreach (var e in list)
        {
            string id = Base.Str(e, "id"), v = Base.Str(e, "version"); if (!IsId(id) || !IsVersion(v)) continue;
            string x = "&x=id%3D" + id + "%26v%3D" + v + "%26uc"; if (now.Length + x.Length > 2000) { urls.Add(now); now = head; } now += x;
        }
        if (now != head) urls.Add(now); return urls;
    }
    // list: {id, version, store}. newer: {id, store, from, to}; gone: ids the store no longer has (often taken down, worth telling); failed: stores that did not answer
    public static Dictionary<string, object> Newer(IEnumerable<object> list)
    {
        var newer = new List<object>(); var gone = new List<string>(); var failed = new List<string>(); var all = list.ToArray();
        foreach (var store in new[] { "chrome", "edge" })
        {
            var mine = all.Where(e => Base.Str(e, "store") == store).ToArray();
            try { foreach (var url in AskUrls(store, mine)) ReadAnswer(Encoding.UTF8.GetString(Get(url, 4 << 20, null)), store, mine, newer, gone); }
            catch (Exception x) { Base.Log("updates " + store + ": " + x.GetType().Name); failed.Add(store); }
        }
        return Base.Map("newer", newer, "gone", gone, "failed", failed);
    }
    public static void ReadAnswer(string xml, string store, IEnumerable<object> mine, List<object> newer, List<string> gone)
    {
        var doc = new XmlDocument { XmlResolver = null }; using (var r = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) doc.Load(r);
        foreach (var app in doc.GetElementsByTagName("app").OfType<XmlElement>())
        {
            string id = app.GetAttribute("appid"); var have = mine.FirstOrDefault(e => Base.Str(e, "id") == id); if (have == null) continue;
            if (app.GetAttribute("status") == "error-unknownApplication") { gone.Add(id); continue; }
            var c = app.GetElementsByTagName("updatecheck").OfType<XmlElement>().FirstOrDefault(); string to = c == null || c.GetAttribute("status") != "ok" ? null : c.GetAttribute("version"), from = Base.Str(have, "version");
            if (IsVersion(to) && Compare(to, from) > 0) newer.Add(Base.Map("id", id, "store", store, "from", from, "to", to));
        }
    }

    // ---- the signed package (CRX3): "Cr24", 3, length, header with the proofs, zip

    static Exception Broken() { return new Exception("The package is damaged. Download it again."); }
    static string IdOf(byte[] hash) { return string.Concat(hash.Take(16).Select(b => "" + (char)('a' + (b >> 4)) + (char)('a' + (b & 15)))); }
    static byte[] Sha(byte[] b) { using (var h = SHA256.Create()) return h.ComputeHash(b); }
    static byte[] Cut(byte[] b, ref int i, long n) { if (n < 0 || n > b.Length - i) throw Broken(); var r = new byte[n]; Buffer.BlockCopy(b, i, r, 0, (int)n); i += (int)n; return r; }

    static ulong Var(byte[] b, ref int i) { ulong v = 0; for (int s = 0; s < 64; s += 7) { if (i >= b.Length) throw Broken(); byte c = b[i++]; v |= (ulong)(c & 127) << s; if (c < 128) return v; } throw Broken(); }
    // one level of a protobuf message: the byte fields by number, everything else stepped over
    static List<KeyValuePair<ulong, byte[]>> Fields(byte[] b)
    {
        var f = new List<KeyValuePair<ulong, byte[]>>(); int i = 0;
        while (i < b.Length)
        {
            ulong tag = Var(b, ref i); int kind = (int)(tag & 7);
            if (kind == 2) { ulong n = Var(b, ref i); if (n > int.MaxValue) throw Broken(); f.Add(new KeyValuePair<ulong, byte[]>(tag >> 3, Cut(b, ref i, (long)n))); }
            else if (kind == 0) Var(b, ref i); else if (kind == 1) Cut(b, ref i, 8); else if (kind == 5) Cut(b, ref i, 4); else throw Broken();
        }
        return f;
    }
    static byte[] Field(byte[] b, ulong n) { return Fields(b).Where(f => f.Key == n).Select(f => f.Value).LastOrDefault() ?? new byte[0]; }

    // the content of the DER part at i, which must be of this kind
    static byte[] Der(byte[] b, ref int i, byte kind)
    {
        if (b.Length - i < 2 || b[i++] != kind) throw Broken(); int n = b[i++];
        if (n > 127) { int k = n & 127; n = 0; if (k < 1 || k > 3 || k > b.Length - i) throw Broken(); while (k-- > 0) n = n << 8 | b[i++]; } return Cut(b, ref i, n);
    }
    static byte[] Int(byte[] b, ref int i, int size) { var v = Der(b, ref i, 2).SkipWhile(x => x == 0).ToArray(); if (size == 0) return v; if (v.Length > size) throw Broken(); return new byte[size - v.Length].Concat(v).ToArray(); }
    static readonly byte[] Rsa = { 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 1, 1, 1 }, Ec = { 0x2A, 0x86, 0x48, 0xCE, 0x3D, 2, 1 }, P256 = { 0x2A, 0x86, 0x48, 0xCE, 0x3D, 3, 1, 7 };

    // true or false, or null for a kind of key this cannot check
    static bool? Check(bool rsa, byte[] key, byte[] sig, byte[] hash)
    {
        try
        {
            int i = 0; var spki = Der(key, ref i, 0x30); i = 0; var alg = Der(spki, ref i, 0x30); var bits = Der(spki, ref i, 3); i = 0; var oid = Der(alg, ref i, 6);
            if (!oid.SequenceEqual(rsa ? Rsa : Ec) || bits.Length < 1 || bits[0] != 0) return null;
            if (rsa)
            {
                i = 1; var pair = Der(bits, ref i, 0x30); i = 0; var p = new RSAParameters { Modulus = Int(pair, ref i, 0), Exponent = Int(pair, ref i, 0) };
                using (var k = new RSACng()) { k.ImportParameters(p); return k.VerifyHash(hash, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); }
            }
            if (!Der(alg, ref i, 6).SequenceEqual(P256) || bits.Length != 66 || bits[1] != 4) return null;
            i = 0; var rs = Der(sig, ref i, 0x30); i = 0; var flat = Int(rs, ref i, 32).Concat(Int(rs, ref i, 32)).ToArray();
            using (var k = new ECDsaCng()) { k.ImportParameters(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = bits.Skip(2).Take(32).ToArray(), Y = bits.Skip(34).ToArray() } }); return k.VerifyHash(hash, flat); }
        }
        catch (CryptographicException) { return false; }
        catch (PlatformNotSupportedException) { return false; } // what .NET says to a point that is not on the curve
    }

    // {id, version, path, proofs:[{kind, id, ok}]}; ok is null when a proof is of a kind that cannot be checked here (never the one that makes the id)
    public static Dictionary<string, object> Unpack(byte[] b, string expectId, string root)
    {
        string magic = b == null || b.Length < 12 ? "" : Encoding.ASCII.GetString(b, 0, 4);
        if (magic.StartsWith("PK", StringComparison.Ordinal)) throw new Exception("This is a plain zip without a signature, not a package from a store.");
        if (magic != "Cr24") throw new Exception("This is not an extension package.");
        uint kind = BitConverter.ToUInt32(b, 4), size = BitConverter.ToUInt32(b, 8);
        if (kind == 2) throw new Exception("This package has the old signature (CRX2), which is no longer safe. Its maker has to publish it again.");
        if (kind != 3) throw new Exception("This package is of a kind this browser does not know."); if (size > b.Length - 12) throw Broken();
        int i = 12; var head = Fields(Cut(b, ref i, size)); var signed = head.Where(f => f.Key == 10000).Select(f => f.Value).LastOrDefault(); if (signed == null) throw Broken();
        var raw = Field(signed, 1); if (raw.Length != 16) throw Broken(); string id = IdOf(raw);
        if (expectId != null && id != expectId) throw new Exception("This package is for another extension than the one you asked for.");

        byte[] hash, mine = null; using (var h = new SHA256Cng())
        {
            var lead = Encoding.ASCII.GetBytes("CRX3 SignedData\0").Concat(BitConverter.GetBytes(signed.Length)).Concat(signed).ToArray();
            h.TransformBlock(lead, 0, lead.Length, null, 0); h.TransformFinalBlock(b, i, b.Length - i); hash = h.Hash;
        }
        var proofs = new List<object>();
        foreach (var f in head.Where(f => f.Key == 2 || f.Key == 3))
        {
            byte[] key = Field(f.Value, 1); string by = IdOf(Sha(key)); bool? ok = Check(f.Key == 2, key, Field(f.Value, 2), hash);
            if (ok == false) throw new Exception("The signature does not fit: this package was changed or damaged.");
            if (by == id && ok == true) mine = key; proofs.Add(Base.Map("kind", f.Key == 2 ? "RSA" : "ECDSA", "id", by, "ok", ok));
        }
        if (mine == null) throw new Exception("Nothing in this package proves that it is this extension.");
        var got = Place(b, i, root, id, mine); got["proofs"] = proofs; return got;
    }

    // a person's own zip: nothing is signed, so a key is made if it has none and its id stays the same from then on. One folder around it all is fine
    public static Dictionary<string, object> UnpackZip(byte[] b, string root)
    {
        if (b != null && b.Length > 3 && b[0] == 'C' && b[1] == 'r' && b[2] == '2' && b[3] == '4') throw new Exception("This is a store package, not a zip.");
        if (b == null || b.Length < 4 || b[0] != 'P' || b[1] != 'K') throw new Exception("This is not a zip file.");
        var got = Place(b, 0, root, null, null); got["proofs"] = new List<object>(); return got;
    }
    // an unpacked one stays where it is; without a key the engine makes its id from the folder's path
    public static Dictionary<string, object> Folder(string folder)
    {
        folder = Path.GetFullPath(folder).TrimEnd('\\'); var m = Manifest(folder); var key = Key(m); string path = char.ToUpperInvariant(folder[0]) + folder.Substring(1);
        return Base.Map("id", IdOf(Sha(key ?? Encoding.Unicode.GetBytes(path))), "version", Version(m), "path", folder, "proofs", new List<object>());
    }

    // ---- the zip part

    // the name with forward slashes, or a refusal: nothing may land outside the folder, in a hidden stream or on a device
    static string Safe(string name)
    {
        string n = name.Replace('\\', '/'); var parts = n.TrimEnd('/').Split('/');
        if (n.StartsWith("/", StringComparison.Ordinal) || n.IndexOfAny(":*?\"<>|".ToCharArray()) >= 0 || n.Any(c => c < 32) || parts.Any(p => p == "" || p.EndsWith(".", StringComparison.Ordinal) || p.EndsWith(" ", StringComparison.Ordinal) || Regex.IsMatch(p, @"\A(con|prn|aux|nul|com\d|lpt\d|conin\$|conout\$)\s*(\.|\z)", RegexOptions.IgnoreCase)))
            throw new Exception("This package was refused: it holds a file name that is not safe (" + new string(name.Take(60).Select(c => c < 32 ? '?' : c).ToArray()) + ").");
        return n;
    }

    static Dictionary<string, object> Place(byte[] b, int at, string root, string id, byte[] key)
    {
        try
        {
            using (var zip = new ZipArchive(new MemoryStream(b, at, b.Length - at, false), ZipArchiveMode.Read))
            {
                if (zip.Entries.Count > MaxFiles) throw new Exception("This package was refused: it holds more than 20,000 files.");
                var all = zip.Entries.Select(e => new { e, name = Safe(e.FullName) }).ToArray(); // every name is looked at before anything is written
                if (all.Any(x => ((uint)x.e.ExternalAttributes >> 28) == 10)) throw new Exception("This package was refused: it holds a link to another place."); // 10 = a symbolic link in Unix
                if (all.Sum(x => (decimal)x.e.Length) > MaxUnpacked) throw Large();
                var mf = all.FirstOrDefault(x => x.name == "manifest.json"); string wrap = "";
                if (mf == null && id == null) { var deep = all.Where(x => Regex.IsMatch(x.name, @"\A[^/]+/manifest\.json\z")).ToArray(); if (deep.Length == 1) { mf = deep[0]; wrap = mf.name.Substring(0, mf.name.Length - 13); } }
                if (mf == null) throw new Exception("This is not an extension: it has no manifest.json."); if (mf.e.Length > 4 << 20 || all.Count(x => x.name.Equals(mf.name, StringComparison.OrdinalIgnoreCase)) > 1) throw Broken(); // two manifests: which one was checked?
                Dictionary<string, object> m; using (var r = new StreamReader(mf.e.Open(), Encoding.UTF8)) m = Json(r.ReadToEnd()); string version = Version(m);

                var has = Key(m);
                if (id == null) { key = has ?? NewKey(); id = IdOf(Sha(key)); }
                bool write = has == null || IdOf(Sha(has)) != id; if (write) m["key"] = Convert.ToBase64String(key);

                string home = Path.Combine(Path.GetFullPath(root), id), to = Path.Combine(home, version), fresh = to + "_new", old = to + "_old";
                if (Directory.Exists(old)) { if (Directory.Exists(to)) Wipe(old); else Move(old, to); } Wipe(fresh); // what a power cut left
                try
                {
                    Directory.CreateDirectory(fresh); long sum = 0; var buf = new byte[1 << 16];
                    foreach (var x in all)
                    {
                        if (!x.name.StartsWith(wrap, StringComparison.Ordinal)) continue; string name = x.name.Substring(wrap.Length);
                        if (name == "" || name.EndsWith("/", StringComparison.Ordinal) || name.StartsWith("_metadata/", StringComparison.OrdinalIgnoreCase)) continue; // the engine refuses a folder with _metadata
                        string f = Path.GetFullPath(Path.Combine(fresh, name.Replace('/', '\\'))); if (!f.StartsWith(fresh + "\\", StringComparison.OrdinalIgnoreCase)) throw Broken();
                        Directory.CreateDirectory(Path.GetDirectoryName(f)); int n;
                        using (var s = x.e.Open()) using (var o = new FileStream(f, FileMode.Create, FileAccess.Write)) while ((n = s.Read(buf, 0, buf.Length)) > 0) { sum += n; if (sum > MaxUnpacked) throw Large(); o.Write(buf, 0, n); } // counted, not believed
                    }
                    if (write) File.WriteAllText(Path.Combine(fresh, "manifest.json"), Base.Json(m), new UTF8Encoding(false));
                    if (Directory.Exists(to)) Move(to, old);
                    try { Move(fresh, to); } catch { if (Directory.Exists(old)) Move(old, to); throw; }
                }
                catch { try { Wipe(fresh); } catch { } throw; }
                try { Wipe(old); } catch { } // still open somewhere: the next time takes it
                return Base.Map("id", id, "version", version, "path", to);
            }
        }
        catch (InvalidDataException) { throw Broken(); }
        catch (ArgumentException) { throw new Exception("This package was refused: it holds a file name that is not safe."); } // .NET's zip reader stumbles over such names itself
        catch (PathTooLongException) { throw new Exception("This package has file names too long for this folder."); }
        catch (IOException x) { Base.Log("extension " + x.GetType().Name + " " + x.HResult); throw new Exception("The extension could not be written to the disk. Is it full, or is the extension in use?"); }
        catch (UnauthorizedAccessException) { throw new Exception("Windows did not let the extension be written. It may be in use."); }
    }
    static Exception Large() { return new Exception("This package was refused: unpacked it is larger than 1 GB."); }
    static void Wipe(string d) { if (Directory.Exists(d)) Directory.Delete(d, true); }
    // a virus scanner often holds fresh files for a moment
    static void Move(string a, string b) { for (int i = 0; ; i++) try { Directory.Move(a, b); return; } catch (Exception x) { if (i == 9 || !(x is IOException || x is UnauthorizedAccessException)) throw; Thread.Sleep(100); } }

    static byte[] Wrap(byte kind, params byte[][] parts) { var c = parts.SelectMany(p => p).ToArray(); int n = c.Length; var len = n < 128 ? new[] { (byte)n } : n < 256 ? new byte[] { 0x81, (byte)n } : new byte[] { 0x82, (byte)(n >> 8), (byte)n }; return new[] { kind }.Concat(len).Concat(c).ToArray(); }
    public static byte[] KeyOf(RSAParameters p) { Func<byte[], byte[]> num = v => Wrap(2, v[0] > 127 ? new byte[1] : new byte[0], v); return Wrap(0x30, Wrap(0x30, Wrap(6, Rsa), new byte[] { 5, 0 }), Wrap(3, new byte[1], Wrap(0x30, num(p.Modulus), num(p.Exponent)))); }
    static byte[] NewKey() { using (var k = new RSACng(2048)) return KeyOf(k.ExportParameters(false)); } // the private half is thrown away

    // ---- the manifest

    static readonly Regex Notes = new Regex(@"(""(?:\\.|[^""\\])*"")|//[^\n]*|/\*.*?\*/", RegexOptions.Singleline);
    // Chrome allows notes in these files
    static Dictionary<string, object> Json(string s) { try { var m = Base.Parse(Notes.Replace(s.TrimStart('\uFEFF'), "$1")) as Dictionary<string, object>; if (m != null) return m; } catch (ArgumentException) { } catch (InvalidOperationException) { } throw new Exception("This extension's manifest.json cannot be read."); }
    static Dictionary<string, object> Manifest(string folder) { string f = Path.Combine(folder, "manifest.json"); if (!File.Exists(f)) throw new Exception("This is not an extension: the folder has no manifest.json."); return Json(File.ReadAllText(f, Encoding.UTF8)); }
    static string Version(object m) { string v = Base.Get(m, "version") as string; if (!IsVersion(v)) throw new Exception("This extension has no proper version number."); return v; }
    static byte[] Key(object m) { string k = Base.Get(m, "key") as string; if (string.IsNullOrEmpty(k)) return null; try { return Convert.FromBase64String(Regex.Replace(k, @"-----[^-]+-----|\s", "")); } catch (FormatException) { return null; } }

    // the languages to look in, in order: English, then the one the extension calls its own
    static List<Dictionary<string, object>> Words(string folder, object m)
    {
        var w = new List<Dictionary<string, object>>();
        foreach (var l in new[] { "en", "en_US", "en_GB", Base.Get(m, "default_locale") as string }) if (l != null && Regex.IsMatch(l, @"\A[A-Za-z0-9_]{2,12}\z"))
            { string f = Path.Combine(folder, "_locales", l, "messages.json"); try { if (File.Exists(f)) w.Add(new Dictionary<string, object>(Json(File.ReadAllText(f, Encoding.UTF8)), StringComparer.OrdinalIgnoreCase)); } catch { } }
        return w;
    }
    static string Say(string s, List<Dictionary<string, object>> words)
    {
        return Regex.Replace(s ?? "", @"__MSG_([A-Za-z0-9_@]+)__", delegate(Match k)
        {
            object e = null; foreach (var w in words) if (w.TryGetValue(k.Groups[1].Value, out e) && Base.Str(e, "message") != null) break; else e = null;
            if (e == null) return k.Groups[1].Value; var p = Base.Get(e, "placeholders") as Dictionary<string, object>;
            return Regex.Replace(Base.Str(e, "message"), @"\$([A-Za-z0-9_@]+)\$", h => p == null ? h.Value : p.Where(x => x.Key.Equals(h.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).Select(x => Base.Str(x.Value, "content")).FirstOrDefault() ?? h.Value);
        }).Trim();
    }

    // level, then the sentence; "" = nothing a person needs to weigh. Anything not listed is shown by its own name
    static readonly Dictionary<string, string> Rights = new Dictionary<string, string> {
        { "tabs", "careful:Can see the title and address of your open tabs" }, { "activeTab", "calm:Can read the page you are on when you press it" }, { "history", "strong:Can read and delete your history" }, { "bookmarks", "careful:Can read and change your bookmarks" },
        { "cookies", "strong:Can read your sign-ins on the sites it may open" }, { "webNavigation", "careful:Can see which pages you go to" }, { "webRequest", "careful:Can see what the pages it may open load" }, { "webRequestBlocking", "careful:Can stop or change what pages load" }, { "webRequestAuthProvider", "careful:Can answer when a site asks for a sign-in" },
        { "declarativeNetRequest", "calm:Can block what pages load, by fixed rules" }, { "declarativeNetRequestWithHostAccess", "calm:Can block what pages load, by fixed rules" }, { "declarativeNetRequestFeedback", "careful:Can see what its blocking rules stopped" },
        { "downloads", "careful:Can start and manage downloads" }, { "downloads.open", "careful:Can open downloaded files" }, { "management", "careful:Can see your other extensions and turn them off" }, { "nativeMessaging", "strong:Can talk to a program on this PC" }, { "debugger", "strong:Can take full control of any page" },
        { "proxy", "strong:Can send everything you load through another server" }, { "privacy", "careful:Can change your privacy settings" }, { "contentSettings", "careful:Can change what sites are allowed to do" }, { "browsingData", "careful:Can delete your browsing data" }, { "clipboardRead", "careful:Can read what you copied" }, { "clipboardWrite", "calm:Can put text into your clipboard" },
        { "geolocation", "careful:Can see where you are" }, { "notifications", "calm:Can show notifications" }, { "identity", "careful:Can ask you to sign in with an account" }, { "identity.email", "careful:Can see your email address" }, { "topSites", "careful:Can see the sites you visit most" }, { "sessions", "careful:Can see tabs you closed recently" },
        { "tabCapture", "strong:Can record the tab you are on" }, { "desktopCapture", "careful:Can ask to record your screen" }, { "pageCapture", "careful:Can save whole pages" }, { "userScripts", "strong:Can run scripts of its own on pages" }, { "tabGroups", "calm:Can see and change your tab groups" }, { "readingList", "calm:Can read and change your reading list" },
        { "power", "calm:Can keep this PC awake" }, { "system.cpu", "calm:Can see what kind of PC this is" }, { "system.memory", "calm:Can see what kind of PC this is" }, { "system.display", "calm:Can see what kind of PC this is" }, { "system.storage", "careful:Can see your drives" }, { "webAuthenticationProxy", "strong:Can answer for your passkeys" },
        { "storage", "" }, { "unlimitedStorage", "" }, { "alarms", "" }, { "offscreen", "" }, { "scripting", "" }, { "idle", "" }, { "contextMenus", "" }, { "menus", "" }, { "favicon", "" }, { "tts", "" }, { "background", "" }, { "sidePanel", "" }, { "search", "" }, { "declarativeContent", "" }, { "fontSettings", "" }, { "gcm", "" } };

    static readonly string[] Levels = { "calm", "careful", "strong" };
    static void Add(List<Dictionary<string, object>> to, string level, string text, bool later) { if (!to.Any(r => (string)r["text"] == text)) to.Add(Base.Map("text", text, "level", level, "later", later)); }
    static bool IsHost(string s) { return s == "<all_urls>" || s.Contains("://"); }
    // "" = every page, null = only files on this PC, which it cannot reach unless somebody allows it
    static string HostOf(string p)
    {
        if (p == "<all_urls>") return ""; var m = Regex.Match(p, @"\A(\*|https?|wss?|ftp)://([^/]*)"); if (!m.Success) return null;
        string h = Regex.Replace(m.Groups[2].Value, @":[\d*]+\z", ""); if (h == "*" || Regex.IsMatch(h, @"\A\*\.[^.]*\z")) return ""; return h.StartsWith("*.", StringComparison.Ordinal) ? h.Substring(2) : h; // *.com is as good as every page
    }
    static bool Hosts(List<Dictionary<string, object>> to, IEnumerable<string> patterns, bool later)
    {
        var h = patterns.Select(HostOf).Where(x => x != null).Distinct().ToArray(); if (h.Contains("")) { Add(to, "strong", "Can read and change every page you open", later); return true; }
        if (h.Length > 0) Add(to, "careful", "Can read and change pages on " + (h.Length == 1 ? h[0] : h.Length <= 3 ? string.Join(", ", h.Take(h.Length - 1)) + " and " + h.Last() : string.Join(", ", h.Take(3)) + " and " + (h.Length - 3) + " more"), later); return false;
    }

    static string Page(object s) { string p = s as string; return string.IsNullOrEmpty(p) || p.Contains(":") || p.Contains("..") || p.Contains("\\") ? null : p.TrimStart('/'); }
    static string Icon(string folder, object m, object button)
    {
        foreach (var set in new[] { Base.Get(m, "icons"), Base.Get(button, "default_icon") })
        {
            var map = set as Dictionary<string, object>; if (set is string) map = Base.Map("48", set); if (map == null) continue; int n;
            // shown at 32 to 48 px: 48 is best, then 32 to 47, then the next larger, then the largest there is
            foreach (var f in map.Where(x => int.TryParse(x.Key, out n)).Select(x => new { size = int.Parse(x.Key), page = Page(x.Value) }).Where(x => x.page != null).OrderBy(x => x.size == 48 ? 0 : x.size >= 32 && x.size < 48 ? 1 : x.size > 48 ? 2 : 3).ThenBy(x => x.size > 48 ? x.size : -x.size))
                try { string p = Path.GetFullPath(Path.Combine(folder, f.page.Replace('/', '\\'))); if (p.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase) && File.Exists(p)) return p; } catch (ArgumentException) { } catch (NotSupportedException) { }
        }
        return null;
    }

    // {id, name, description, version, manifest, folder, icon (a file), popup, options, panel (paths inside it), everyPage, level, permissions:[{text, level, later}], lacks:[{name, text, stops}]}
    public static Dictionary<string, object> About(string folder)
    {
        var f = Folder(folder); folder = (string)f["path"]; var m = Manifest(folder); var words = Words(folder, m); int mv = (int)Base.Num(m, "manifest_version");
        object button = Base.Get(m, "action") ?? Base.Get(m, "browser_action") ?? Base.Get(m, "page_action");
        var may = new List<Dictionary<string, object>>(); var now = Base.List(m, "permissions").OfType<string>().ToArray(); var later = Base.List(m, "optional_permissions").OfType<string>().ToArray();
        bool every = Hosts(may, now.Where(IsHost).Concat(Base.List(m, "host_permissions").OfType<string>()).Concat(Base.List(m, "content_scripts").SelectMany(c => Base.List(c, "matches").OfType<string>())), false);
        Action<string[], bool> rights = delegate(string[] list, bool l) { foreach (var p in list.Where(p => !IsHost(p))) { string t; if (!Rights.TryGetValue(p, out t)) t = "careful:Asks for \"" + p + "\""; if (t != "") Add(may, t.Substring(0, t.IndexOf(':')), t.Substring(t.IndexOf(':') + 1), l); } };
        rights(now, false);
        if (Base.Get(Base.Get(m, "chrome_url_overrides"), "newtab") != null) Add(may, "careful", "Wants to replace the new tab page", false);
        if (Base.Get(m, "chrome_settings_overrides") != null) Add(may, "strong", "Wants to change your search engine or start page", false);
        if (!every) Hosts(may, later.Where(IsHost).Concat(Base.List(m, "optional_host_permissions").OfType<string>()), true); rights(later, true);

        // what the engine does not have, as tried on version 159; stops = it will not run at all
        var lacks = new List<object>(); Action<bool, string, string, bool> miss = delegate(bool yes, string name, string text, bool stops) { if (yes) lacks.Add(Base.Map("name", name, "text", text, "stops", stops)); };
        miss(mv < 3, "manifest", "It is made for the old kind of extension (Manifest V2), which no longer runs", true);
        miss(now.Contains("debugger"), "debugger", "Taking control of pages does not work here", false);
        miss(now.Concat(later).Contains("userScripts"), "userScripts", "Running your own scripts through it does not work here", false);
        miss(Base.Get(m, "commands") != null, "commands", "Its keyboard shortcuts do not work here", false);
        miss(mv >= 3 && now.Contains("webRequestBlocking"), "webRequestBlocking", "It cannot stop or change what pages load this way", false);
        miss(Base.Get(m, "oauth2") != null, "oauth2", "Signing in with the browser's own Google account does not work here", false);
        return Base.Map("id", f["id"], "name", Say(Base.Str(m, "name"), words), "description", Say(Base.Str(m, "description"), words), "version", f["version"], "manifest", mv, "folder", folder, "icon", Icon(folder, m, button),
            "popup", Page(Base.Get(button, "default_popup")), "options", Page(Base.Get(Base.Get(m, "options_ui"), "page")) ?? Page(Base.Get(m, "options_page")), "panel", Page(Base.Get(Base.Get(m, "side_panel"), "default_path")),
            "everyPage", every, "level", may.Where(r => !(bool)r["later"]).Select(r => (string)r["level"]).OrderByDescending(l => Array.IndexOf(Levels, l)).FirstOrDefault() ?? "calm", "permissions", may.OrderBy(r => (bool)r["later"]).ThenByDescending(r => Array.IndexOf(Levels, (string)r["level"])).ToArray(), "lacks", lacks);
    }
}
