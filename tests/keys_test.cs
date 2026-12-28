// The password part, attacked: wrong hosts, a changed file, a swapped key, hostile CSV, the RFC's own code vectors, uneven dice.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

static class KeysTest
{
    static int n, bad, asked;
    static void Is(bool good, string what) { n++; if (!good) { bad++; Console.WriteLine("wrong: " + what); } }
    static void Same(object got, object want, string what) { Is(Equals(Convert.ToString(got), Convert.ToString(want)), what + ": got " + got + ", want " + want); }
    static object Go(string what, params object[] kv) { return Base.Parse(Base.Json(Keys.Call(what, Base.Map(kv)))); }
    static string Fails(string what, params object[] kv) { try { Go(what, kv); return null; } catch (Exception x) { return x.Message; } }
    static string Add(string url, string user, string pass) { return Base.Str(Go("save", "url", url, "user", user, "pass", pass), "id"); }
    static string[] For(string url) { return Base.List(Go("for", "url", url), "items").Select(x => Base.Str(x, "user")).ToArray(); }
    static bool Gets(string saved, string page) { Clean(); Add(saved, "u", "p-secret-1"); try { return For(page).Length == 1; } catch (Exception x) { if (!x.Message.StartsWith("Passwords work only")) throw; return false; } }
    static string F { get { return Path.Combine(Base.Data, "keys.bin"); } }
    static void Clean() { if (Directory.Exists(Base.Data)) foreach (var f in Directory.GetFiles(Base.Data)) File.Delete(f); }

    static int Main()
    {
        if (!Base.Trial) { Console.WriteLine("only as a trial"); return 1; } // never the real passwords
        Console.OutputEncoding = new UTF8Encoding(false); Clean();
        Is((Fails("export") ?? "").Contains("Not confirmed"), "a trial without an answer is refused, and no window opens");
        Keys.Ask = delegate { asked++; return true; };
        Hosts(); Flow(); Files(); Lists(); Codes(); Dice(); Ask(); Script();
        int ready = Keys.Ready(); Is(ready >= 0 && ready <= 4, "Windows answers whether Hello is set up"); Console.WriteLine("Windows Hello availability here: " + ready);
        Clean(); Console.WriteLine(bad == 0 ? "ok " + n : bad + " of " + n + " wrong"); return bad == 0 ? 0 : 1;
    }

    static void Hosts()
    {
        foreach (var p in new[] { "https://bank.com/login?x=1", "https://bank.com:8443/", "https://login.bank.com/", "https://BANK.com/", "https://user:x@bank.com/" }) Is(Gets("https://bank.com/", p), "should get: " + p);
        foreach (var p in new[] { "http://bank.com/", "http://login.bank.com/", "https://bank.com.evil.net/", "https://bank-com.net/", "https://evilbank.com/", "https://bank.co/", "https://bank.com@evil.net/", "https://evil.net/https://bank.com/", "https://evil.net\\@bank.com/", "https://evil.net#bank.com", "https://b\u0430nk.com/", "https://xn--bnk-7cd.com/", "https://bank.com./", "https://com/" })
            Is(!Gets("https://bank.com/", p), "must not get: " + p);
        foreach (var p in new[] { "file:///C:/bank.com", "about:blank", "data:text/html,bank.com", "javascript:1", "", "ftp://bank.com/", "blob:https://bank.com/1" }) Is(Fails("for", "url", p) != null, "no password page: " + p);
        // strangers under one ending
        foreach (var e in new[] { "co.uk", "com.au", "github.io", "vercel.app", "pages.dev", "herokuapp.com", "web.app", "cloudfront.net", "azurewebsites.net", "blogspot.com", "co.nz", "com.br", "blogspot.co.uk", "s3.amazonaws.com" })
        { Is(!Gets("https://good." + e + "/", "https://evil." + e + "/"), "neighbour under " + e); Is(!Gets("https://good." + e + "/", "https://evil.good." + e + "/"), "below under " + e); Is(!Gets("https://" + e + "/", "https://evil." + e + "/"), "the ending itself " + e); Is(Gets("https://good." + e + "/", "https://good." + e + "/x"), "itself under " + e); }
        Is(Gets("http://old.com/", "http://old.com/a"), "http to http"); Is(Gets("http://old.com/", "https://old.com/a"), "http to https"); Is(!Gets("http://old.com/", "http://a.old.com/"), "http: exact host only");
        Is(Gets("http://localhost:3000/", "http://localhost:3000/x"), "localhost"); Is(!Gets("http://localhost:3000/", "http://localhost:4000/"), "localhost, other port"); Is(!Gets("http://127.0.0.1:80/", "http://127.0.0.1:81/"), "IP, other port"); Is(!Gets("http://10.0.0.1/", "http://9.0.0.1/"), "IPs share no site"); Is(!Gets("https://[::1]:1/", "https://[::1]:2/"), "IPv6, other port"); Is(!Gets("http://a.localhost/", "http://b.localhost/"), "names under localhost");
        Clean(); Add("https://b\u0430nk.com/", "u", "x-secret-1"); Is(Base.Str(Base.List(Go("list"), "items")[0], "host").StartsWith("xn--"), "a look-alike shows as xn--");
        Clean(); Add("https://www.shop.com/", "near", "p1-secret"); Add("https://login.shop.com/", "exact", "p2-secret"); Is(string.Join(",", For("https://login.shop.com/")) == "exact,near", "exact host first");
        Is(Base.Yes(Go("for", "url", "http://login.shop.com/"), "held"), "says why an http page gets nothing");
    }

    static void Flow()
    {
        Clean(); string a = Add("https://a.com/x/y?token=9", "Me@a.com", "first-secret"), u = "https://a.com/";
        Same(Base.Str(Base.List(Go("list"), "items")[0], "url"), u, "path and query are not kept");
        Same(Base.Str(Go("seen", "url", u, "user", "me@a.com", "pass", "first-secret"), "say"), "same", "seen same"); Same(Base.Str(Go("seen", "url", u, "user", "me@a.com", "pass", "zz"), "say"), "changed", "seen changed"); Same(Base.Str(Go("seen", "url", u, "user", "you", "pass", "zz"), "say"), "new", "seen new");
        Same(Base.Str(Go("seen", "url", u, "user", "", "pass", "zz"), "id"), a, "a change page without a name finds the only one"); Same(Base.Str(Go("seen", "url", "http://a.com/", "user", "me@a.com", "pass", "first-secret"), "say"), "new", "an http page learns nothing about https");
        for (int i = 0; i < 7; i++) Same(Add(u, "me@a.com", "secret-no-" + i), a, "same host and name is updated");
        var r = Go("reveal", "id", a); Same(Base.Str(r, "pass"), "secret-no-6", "newest"); var old = Base.List(r, "old").Select(x => Base.Str(x, "pass")).ToArray(); Is(string.Join(",", old) == "secret-no-5,secret-no-4,secret-no-3,secret-no-2,secret-no-1", "last five kept, newest first");
        string h = Add("http://a.com/", "me@a.com", "typed-on-http"); Is(h != a && Base.Str(Go("reveal", "id", a), "pass") == "secret-no-6", "an http page cannot change the https password");
        Same(Base.Str(Go("fill", "id", a, "url", "https://www.a.com/login"), "pass"), "secret-no-6", "fill");
        foreach (var e in new[] { "https://a.com.evil.net/", "http://a.com/", "https://evil.net/?https://a.com/" }) { string m = Fails("fill", "id", a, "url", e); Is(m != null && !m.Contains("secret"), "fill checks again: " + e); }
        Is(Fails("save", "id", a, "url", "https://evil.net/", "user", "x", "pass", "y") != null, "save by id checks the site");
        Go("never", "host", "a.com"); Same(Base.Str(Go("seen", "url", u, "user", "q", "pass", "q"), "say"), "never", "never"); Go("never", "host", "a.com", "off", true); Same(Base.Str(Go("seen", "url", u, "user", "q", "pass", "q"), "say"), "new", "never taken back");
        Go("delete", "id", a); Is(For(u).Length == 1 && Fails("fill", "id", a, "url", u) != null, "deleted is not offered or filled"); Same(Base.List(Go("list", "gone", true), "items").Length, 1, "deleted is listed apart"); Go("undelete", "id", a); Is(For(u).Contains("Me@a.com"), "undelete");
        string b = Add("https://b.com/", "x", "bbb-secret"); Is(Fails("edit", "id", b, "url", "a.com", "user", "me@a.com") != null, "edit makes no double"); Go("edit", "id", b, "name", "Bee", "user", "y", "note", "hidden words"); Is(Base.Json(Go("list", "q", "bee")).Contains("\"y\"") && Base.List(Go("list", "q", "hidden"), "items").Length == 0, "edit, and search does not look into notes");
        Is(Fails("reveal", "id", "nope") != null && Fails("save", "url", u, "user", "x", "pass", "") != null, "missing and empty");
    }

    static void Files()
    {
        Clean(); string a = Add("https://a.com/", "someuser", "Very-Secret-77"); byte[] one = File.ReadAllBytes(F); string raw = Encoding.UTF8.GetString(one) + Encoding.Unicode.GetString(one); Is(!raw.Contains("Very-Secret") && !raw.Contains("someuser") && !raw.Contains("a.com"), "nothing readable in the file");
        Go("fill", "id", a, "url", "https://a.com/"); byte[] two = File.ReadAllBytes(F); int len = two[1] << 8 | two[2]; Is(!one.Skip(3 + len).Take(16).SequenceEqual(two.Skip(3 + len).Take(16)), "fresh IV each time"); File.Delete(F + ".bak");
        // one flipped bit anywhere: version, key length, sealed key, IV, content, proof
        foreach (int at in new[] { 0, 1, 2, 3, 3 + len / 2, 3 + len, 3 + len + 15, 3 + len + 16, two.Length - 33, two.Length - 32, two.Length - 1 })
        {
            var x = (byte[])two.Clone(); x[at] ^= 1; File.WriteAllBytes(F, x); string m = Fails("list"); Is(m != null && m.Contains("cannot be read"), "flipped byte " + at + " is noticed");
            Is(Fails("save", "url", "https://b.com/", "user", "u", "pass", "p") != null && File.ReadAllBytes(F).SequenceEqual(x), "damaged file is not written over, byte " + at);
        }
        foreach (int cut in new[] { 0, 1, 40, two.Length - 16 }) { File.WriteAllBytes(F, two.Take(cut).ToArray()); Is(Fails("list") != null, "cut to " + cut); }
        // another key, sealed by the same Windows user, put in the place of the real one
        var other = Base.Seal(new byte[32]); File.WriteAllBytes(F, new byte[] { 1, (byte)(other.Length >> 8), (byte)other.Length }.Concat(other).Concat(two.Skip(3 + len)).ToArray()); Is(Fails("list") != null, "swapped master key");
        // with the copy beside it: goes on from there, and keeps the damaged one
        File.WriteAllBytes(F, two); Add("https://b.com/", "u", "p-secret"); var hurt = File.ReadAllBytes(F); hurt[hurt.Length - 40] ^= 4; File.WriteAllBytes(F, hurt);
        Is(Base.Str(Go("list"), "note") != null && For("https://a.com/").Length == 1, "goes on from the copy and says so"); Is(Directory.GetFiles(Base.Data, "keys.damaged-*").Any(f => File.ReadAllBytes(f).SequenceEqual(hurt)), "the damaged file is kept");
        Is(Fails("fresh") != null, "no starting over while the file is fine"); File.WriteAllBytes(F, hurt); File.WriteAllBytes(F + ".bak", hurt); Go("fresh"); Is(Base.List(Go("list"), "items").Length == 0 && Directory.GetFiles(Base.Data, "keys.damaged-*").Length == 3, "starting over keeps both");
        string log = File.ReadAllText(Path.Combine(Base.Data, "log.txt")); Is(!log.Contains("ecret") && !log.Contains("a.com"), "nothing secret in the log");
        Clean(); Add("https://a.com/", "u", "p-secret"); byte[] now = File.ReadAllBytes(F); File.SetLastWriteTimeUtc(F, DateTime.UtcNow.AddSeconds(5));
        using (File.Open(F, FileMode.Open, FileAccess.Read, FileShare.None)) Is((Fails("list") ?? "").Contains("in use"), "a file held by another program is not called damaged"); Is(For("https://a.com/").Length == 1 && File.ReadAllBytes(F).SequenceEqual(now), "and it is fine afterwards");
    }

    static void Lists()
    {
        Clean(); string secret = "=cmd|' /C calc'!A0,\"x\"\r\nline2"; Go("save", "url", "https://a.com/", "user", "u,1", "pass", secret, "note", "NOTE-hush", "totp", "GEZDGNBVGY3TQOJQ"); Add("https://b.com/", "u", "Sommar2024!"); Add("https://c.com/", "u", "Sommar2024!");
        string l = Base.Json(Go("list")) + Base.Json(Go("for", "url", "https://a.com/")) + Base.Json(Go("check")) + Base.Json(Go("settings")); foreach (var s in new[] { "cmd|", "hush", "GEZD", "Sommar" }) Is(!l.Contains(s), "list, for, check and settings leak nothing: " + s);
        var c = Go("check"); Same(Base.List(c, "weak").Length, 2, "weak"); Same(((object[])Base.List(c, "reused")[0]).Length, 2, "reused"); Same(Base.Num(c, "count"), 3, "count"); Same(Base.List(c, "old").Length, 0, "old");
        foreach (var w in new[] { "password", "12345678901234", "aaaaaaaaaaaaaaaaaa", "Qwerty123!", "linus-Q7#x", "" }) Is(Keys.Weak(w, "linus@x.se"), "weak: " + w); foreach (var w in new[] { "vK9#mTq2xWpz", "correct horse battery staple", "Tz4kQm8vRw2p" }) Is(!Keys.Weak(w, "linus@x.se"), "not weak: " + w);
        var e = Go("export"); Clean(); var i = Go("import", "text", Base.Str(e, "text")); Same(Base.Num(i, "added"), 3, "own export comes back"); string id = Base.Str(Base.List(Go("list", "q", "a.com"), "items")[0], "id"); Same(Base.Str(Go("reveal", "id", id), "pass"), secret, "comma, quote, line break and formula come back exactly"); i = Go("import", "text", Base.Str(e, "text")); Is(Base.Num(i, "same") == 3 && Base.Num(i, "added") + Base.Num(i, "updated") == 0, "twice changes nothing");
        var forms = new Dictionary<string, string> {
            { "Chrome, Edge, Brave", "name,url,username,password,note\nS,https://s.com/login,u,\"p,\"\"1\"\"\nx\",n" }, { "Firefox", "\"url\",\"username\",\"password\",\"httpRealm\",\"formActionOrigin\",\"guid\",\"timeCreated\",\"timeLastUsed\",\"timePasswordChanged\"\r\n\"https://s.com\",\"u\",\"p,\"\"1\"\"\nx\",,\"https://s.com\",\"{1}\",\"1\",\"1\",\"1\"\r\n" },
            { "Bitwarden", "folder,favorite,type,name,notes,fields,reprompt,login_uri,login_username,login_password,login_totp\n,,login,S,,,0,\"https://s.com,https://t.com\",u,\"p,\"\"1\"\"\nx\",GEZDGNBVGY3TQOJQ" },
            { "1Password", "\uFEFFTitle,Url,Username,Password,OTPAuth,Favorite,Archived,Tags,Notes\nS,s.com,u,\"p,\"\"1\"\"\nx\",otpauth://totp/S?secret=GEZDGNBVGY3TQOJQ,false,false,," }, { "LastPass", "url,username,password,totp,extra,name,grouping,fav\nhttps://s.com,u,\"p,\"\"1\"\"\nx\",,,S,,0" } };
        foreach (var f in forms) { Clean(); Same(Base.Num(Go("import", "text", f.Value), "added"), 1, f.Key); Same(Base.Str(Go("fill", "id", Base.Str(Base.List(Go("list"), "items")[0], "id"), "url", "https://s.com/"), "pass"), "p,\"1\"\nx", f.Key + " password"); }
        Clean(); Add("https://s.com/", "u", "old-secret"); i = Go("import", "text", "url,username,password\nhttps://s.com,u,new-secret\nandroid://x@y/,u,p\nhttps://n.com,u,\nhttp://sn,,note\n\nhttps://k.com,u"); Is(Base.Num(i, "updated") == 1 && Base.Num(i, "skipped") == 4 && Base.Num(i, "added") == 0, "updated and skipped: " + Base.Json(i));
        Clean(); var big = new StringBuilder("url,username,password\n"); for (int k = 0; k < 3000; k++) big.Append("https://site" + k + ".com/login,me,pw-" + k + "\n"); var clock = Stopwatch.StartNew(); Go("import", "text", big.ToString()); long took = clock.ElapsedMilliseconds; clock.Restart(); Same(For("https://site2999.com/").Length, 1, "found among 3000"); long look = clock.ElapsedMilliseconds; clock.Restart(); Go("list"); Console.WriteLine("3000 passwords: import " + took + " ms, for " + look + " ms, list " + clock.ElapsedMilliseconds + " ms"); Is(took < 10000 && look < 500, "quick enough");
        Is(Fails("import", "text", "a,b,c\n1,2,3") != null && Fails("import", "text", "") != null && Fails("import", "text", "url,username,password\nhttps://z.com,u,\"cut") != null && For("https://z.com/").Length == 0, "a wrong or cut file takes in nothing");
    }

    static void Codes()
    {
        int left; Func<string, string> b32 = s => { var o = new StringBuilder(); int buf = 0, k = 0; foreach (char c in s) { buf = (buf << 8 | c) & 0xFFFFF; k += 8; while (k >= 5) { k -= 5; o.Append("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"[buf >> k & 31]); } } if (k > 0) o.Append("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"[buf << 5 - k & 31]); return o.ToString(); };
        var t = new long[] { 59, 1111111109, 1111111111, 1234567890, 2000000000, 20000000000 }; string ten = "1234567890", many = string.Concat(Enumerable.Repeat(ten, 7));
        var want = new Dictionary<string, string[]> { { "SHA1", "94287082 07081804 14050471 89005924 69279037 65353130".Split(' ') }, { "SHA256", "46119246 68084774 67062674 91819424 90698825 77737706".Split(' ') }, { "SHA512", "90693936 25091201 99943326 93441116 38618901 47863826".Split(' ') } };
        foreach (var w in want) for (int i = 0; i < t.Length; i++) Same(Keys.Code("otpauth://totp/X:me?secret=" + b32(many.Substring(0, w.Key == "SHA1" ? 20 : w.Key == "SHA256" ? 32 : 64)) + "&algorithm=" + w.Key + "&digits=8", t[i] * 1000, out left), w.Value[i], "RFC 6238 " + w.Key + " at " + t[i]);
        Same(Keys.Code("gezd gnbv gy3t qojq gezd gnbv gy3t qojq", 59000, out left), "287082", "bare key, small letters and spaces"); Same(left, 1, "seconds left");
        foreach (var x in new[] { "", "not base32!", "otpauth://hotp/X?secret=GEZDGNBV", "otpauth://totp/X", "otpauth://totp/X?secret=GEZDGNBV&digits=9", "otpauth://totp/X?secret=GEZDGNBV&algorithm=MD5", "otpauth://totp/X?secret=GEZDGNBV&period=0" }) Is(Keys.Code(x, 0, out left) == null, "no code from: " + x);
        Clean(); Is(Fails("save", "url", "https://a.com/", "user", "u", "pass", "p", "totp", "!!") != null && For("https://a.com/").Length == 0, "a bad code key saves nothing");
    }

    static void Dice()
    {
        // 256 % 69 = 49: a plain remainder would give the first 49 a third more, which this sum shows at once
        foreach (int k in new[] { 5, 15, 57, 69 }) { var c = new int[k]; int N = 2000 * k; for (int i = 0; i < N; i++) c[Keys.Pick(k)]++; double x = c.Sum(v => (v - 2000.0) * (v - 2000.0) / 2000); Is(x < k - 1 + 6 * Math.Sqrt(2 * (k - 1)), "even dice for " + k + ": " + x); }
        for (int i = 0; i < 50; i++) { string p = Base.Str(Go("make", "length", 8), "pass"); Is(p.Length == 8 && p.Any(char.IsLower) && p.Any(char.IsUpper) && p.Any(char.IsDigit) && !p.All(char.IsLetterOrDigit), "every kind in it"); }
        Is(Base.Str(Go("make", "symbols", false, "length", 32), "pass").All(char.IsLetterOrDigit), "without signs"); Same(Base.Str(Go("make", "length", 9999), "pass").Length, 128, "longest"); var w = Go("make", "words", 4); Is(Base.Str(w, "pass").Split('-').Length == 4 && Base.Num(w, "bits") > 70, "words"); Same(Base.Str(Go("make", "words", true), "pass").Split('-').Length, 4, "words as yes"); Is(!Keys.Weak(Base.Str(w, "pass"), ""), "own words are not weak");
    }

    static void Ask()
    {
        Clean(); string a = Add("https://a.com/", "u", "p-secret"); Go("lock"); asked = 0; Go("fill", "id", a, "url", "https://a.com/"); Same(asked, 0, "fill does not ask"); Go("reveal", "id", a); Same(Base.Str(Go("export"), "gate"), "recent", "good for five minutes"); Same(asked, 1, "asked once");
        Go("lock"); Keys.Ask = delegate { asked++; return false; }; foreach (var w in new[] { "reveal", "export" }) { string m = Fails(w, "id", a); Is(m != null && !m.Contains("secret"), w + " refused"); }
        Go("settings", "askAlways", true); Is(Fails("fill", "id", a, "url", "https://a.com/") != null, "askAlways: fill asks"); Is(Fails("settings", "askAlways", false) != null && Base.Yes(Go("settings"), "askAlways"), "turning it off asks too"); Keys.Ask = delegate { asked++; return true; }; Go("settings", "askAlways", false); Is(!Base.Yes(Go("settings"), "askAlways"), "off after a yes");
    }

    // the thinking part of ui/keys.js, in node if this PC has it
    static void Script()
    {
        string js = Base.Text("keys.js"); Is(js != null, "keys.js is there"); if (js == null) return;
        string f = Path.Combine(Base.Data, "keys-check.js"); File.WriteAllText(f, js + "\n;(" + Checks + ")(module.exports);\n", new UTF8Encoding(false));
        try { using (var p = Process.Start(new ProcessStartInfo("node", "\"" + f + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })) { string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd(); p.WaitForExit(); Is(p.ExitCode == 0 && o.Trim() == "fine", "keys.js: " + o.Trim()); } }
        catch (System.ComponentModel.Win32Exception) { Console.WriteLine("node is not here: keys.js was not checked"); }
    }
    const string Checks = @"function (k) {
  const F = o => Object.assign({ type: 'text', auto: '', words: '', max: -1 }, o), wrong = [];
  const is = (got, want, what) => { if (JSON.stringify(got) !== JSON.stringify(want)) wrong.push(what + ': ' + JSON.stringify(got)); };
  const kinds = [
    [F({ type: 'password', words: 'password' }), 'pass'], [F({ type: 'password', auto: 'new-password' }), 'new'], [F({ type: 'password', auto: 'section-a current-password', words: 'new' }), 'pass'],
    [F({ type: 'password', words: 'confirm password' }), 'new'], [F({ type: 'password', words: 'cvv' }), ''], [F({ type: 'password', auto: 'cc-csc' }), ''], [F({ type: 'password', words: 'otp code', max: 6 }), 'code'],
    [F({ auto: 'username' }), 'user'], [F({ type: 'email', words: 'email' }), 'maybe'], [F({ words: 'user_name' }), 'maybe'], [F({ words: 'search username', type: 'search' }), ''], [F({ words: 'q search' }), ''],
    [F({ auto: 'one-time-code' }), 'code'], [F({ type: 'tel', words: 'verification code', max: 6 }), 'code'], [F({ words: 'promo code' }), ''], [F({ words: 'zip code', max: 5 }), ''], [F({ type: 'checkbox', words: 'login' }), ''], [F({ words: 'personnummer login' }), 'maybe']];
  for (const [f, want] of kinds) is(k.kind(f), want, 'kind of ' + JSON.stringify(f));
  is(k.form(['user', 'pass'], ''), 'in', 'sign in'); is(k.form(['user', 'new', 'new'], ''), 'up', 'sign up'); is(k.form(['user', 'pass'], 'Create account'), 'up', 'sign up by its words'); is(k.form(['pass', 'new', 'new'], ''), 'change', 'change'); is(k.form(['pass', 'pass', 'pass'], ''), 'change', 'three without names'); is(k.form(['pass', 'pass'], ''), 'up', 'two without names'); is(k.form(['user', 'pass'], 'Log in or sign up'), 'in', 'both words');
  const P = (kind, value) => ({ kind, value });
  is(k.typed([P('pass', 'a')], 'in'), 'a', 'typed in'); is(k.typed([P('pass', 'a'), P('new', 'b'), P('new', 'b')], 'change'), 'b', 'typed change'); is(k.typed([P('new', 'b'), P('new', 'c')], 'up'), '', 'two that differ'); is(k.typed([P('pass', 'a'), P('pass', 'b'), P('pass', 'b')], 'change'), 'b', 'three without names');
  is([k.signIn('Log in'), k.signIn('Logga in'), k.signIn('Subscribe to news'), k.signIn('Sign up')], [true, true, false, false], 'sign-in words');
  console.log(wrong.length ? wrong.join('; ') : 'fine');
}";
}
