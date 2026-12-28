// The passwords, kept only on this PC. Nothing here goes to a log, to an exception's text or into "list".
// Addresses given to "for", "fill", "save" and "seen" must be the ones the HOST read from the frame, never one a page sent.
//
// Which page may have which password:
//   1. the exact host first; then the same site (example.com and login.example.com), only on an https page;
//   2. where strangers share an ending (github.io, co.uk ...) and for IPs, localhost and names without a dot: the exact host only;
//   3. a password saved on https never goes to an http page; one saved on http may go to https;
//   4. ports count for IPs, localhost and names without a dot. Hosts are compared in their xn-- form, letter by letter.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

static class Keys
{
    const long Day = 86400000;
    static string F { get { return Path.Combine(Base.Data, "keys.bin"); } }
    static readonly object gate = new object(), asking = new object();
    static List<Dictionary<string, object>> items; static List<string> never; static bool askAlways; static byte[] box; static string stamp, note;

    // reveal, export, turning askAlways off, and fill while askAlways is on wait for the person: call them from a worker thread, never the window's own
    public static object Call(string what, object d)
    {
        string ok = null;
        if (what == "reveal" || what == "export") ok = Confirm();
        else if (what == "fill" || what == "settings") { bool ask; lock (gate) { Open(); ask = askAlways; } if (ask && (what == "fill" || Base.Get(d, "askAlways") is bool && !Base.Yes(d, "askAlways"))) ok = Confirm(); }
        else if (what == "make") return Make(d);
        else if (what == "lock") { lock (asking) since = null; return Base.Map("ok", true); }
        lock (gate)
        {
            if (what == "fresh") return StartOver();
            Open();
            switch (what)
            {
                case "list": return List(d);
                case "for": return For(Where(Base.Str(d, "url")));
                case "reveal": return Reveal(Find(d), ok);
                case "fill": return Fill(Find(d), Where(Base.Str(d, "url")));
                case "save": return Save(d);
                case "seen": return Seen(d);
                case "never": return Never(d);
                case "edit": return Edit(d);
                case "delete": Find(d)["gone"] = Base.Now(); Write(); return Base.Map("ok", true);
                case "undelete": Find(d).Remove("gone"); Write(); return Base.Map("ok", true);
                case "check": return Check();
                case "import": return Import(Base.Str(d, "text") ?? "");
                case "export": return Export(ok);
                case "settings":
                    if (Base.Get(d, "askAlways") is bool && Base.Yes(d, "askAlways") != askAlways) { askAlways = !askAlways; Write(); }
                    return Base.Map("askAlways", askAlways, "never", never.ToArray(), "count", items.Count(Live), "note", note);
            }
        }
        throw new Exception("The password part does not know that request.");
    }

    // ---- which page may have which password
    internal sealed class Place { public string Scheme, Host, Key, Site; }
    static readonly HashSet<string> Shared = new HashSet<string>((
        "github.io gitlab.io vercel.app now.sh netlify.app pages.dev workers.dev r2.dev herokuapp.com web.app firebaseapp.com appspot.com run.app cloudfront.net amazonaws.com awsapprunner.com elasticbeanstalk.com amplifyapp.com " +
        "azurewebsites.net azurestaticapps.net cloudapp.net cloudapp.azure.com windows.net blogspot.com fly.dev onrender.com railway.app deno.dev surge.sh glitch.me repl.co replit.app replit.dev lovable.app lovableproject.com supabase.co " +
        "ngrok.io ngrok.app ngrok-free.app trycloudflare.com ts.net loca.lt myshopify.com wordpress.com weebly.com wixsite.com webflow.io framer.app framer.website notion.site bubbleapps.io streamlit.app hf.space csb.app codesandbox.io stackblitz.io webcontainer.io gitpod.io github.dev githubpreview.dev " +
        "neocities.org duckdns.org dyndns.org ddns.net no-ip.org hopto.org synology.me myfritz.net translate.goog googleapis.com digitaloceanspaces.com ondigitalocean.app backblazeb2.com uk.com us.com eu.com de.com se.net co.com").Split(' '));
    // co.uk, com.au, ac.jp ...: the usual second words under a country, so an ending missing from the list above still counts as shared
    static readonly HashSet<string> Second = new HashSet<string>("co com net org edu gov gob gouv govt ac mil go ne or gen nom sch school ltd plc me nhs police id idv info biz web ind firm res nic asn blogspot k12 lg ad gr ed adv eng art tm pp".Split(' '));

    static readonly Dictionary<string, Place> read = new Dictionary<string, Place>(); // every look goes through all saved addresses; pages visited are not remembered here
    internal static Place Where(string url) { Place p; lock (read) { if (url != null && read.TryGetValue(url, out p)) return p; p = TryWhere(url); if (p != null && url == p.Scheme + "://" + p.Key + "/") { if (read.Count > 20000) read.Clear(); read[url] = p; } } if (p == null) throw new Exception("Passwords work only on http and https pages."); return p; }
    internal static Place TryWhere(string url)
    {
        Uri u; string h; if (url == null || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out u) || u.Scheme != "https" && u.Scheme != "http") return null;
        bool ip = u.HostNameType == UriHostNameType.IPv4 || u.HostNameType == UriHostNameType.IPv6;
        try { h = (ip ? u.Host : u.IdnHost).ToLowerInvariant(); } catch { return null; }
        if (!ip && !Regex.IsMatch(h, @"\A[a-z0-9_-]+(\.[a-z0-9_-]+)*\z")) return null;
        var w = h.Split('.'); bool near = ip || w.Length == 1 || h.EndsWith(".localhost");
        var p = new Place { Scheme = u.Scheme, Host = h, Key = near && !u.IsDefaultPort ? h + ":" + u.Port : h };
        if (near || w[w.Length - 1].Length == 2 && Second.Contains(w[w.Length - 2])) return p;
        for (int i = 0; i < w.Length - 1; i++) if (Shared.Contains(string.Join(".", w.Skip(i)))) return p;
        p.Site = w[w.Length - 2] + "." + w[w.Length - 1]; return p;
    }
    // 2 the exact host, 1 the same site, 0 never
    static int Match(Dictionary<string, object> it, Place p)
    {
        var s = Where(S(it, "url")); if (s.Scheme == "https" && p.Scheme == "http") return 0;
        return s.Key == p.Key ? 2 : p.Scheme == "https" && s.Site != null && s.Site == p.Site ? 1 : 0;
    }

    static string S(object it, string k) { return Base.Str(it, k) ?? ""; }
    static bool Live(Dictionary<string, object> it) { return !it.ContainsKey("gone"); }
    static Dictionary<string, object> Find(object d) { string id = Base.Str(d, "id"); var it = items.FirstOrDefault(x => S(x, "id") == id); if (it == null) throw new Exception("That password is no longer here."); return it; }
    static bool SameUser(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    // the same host and user; one saved on http is taken over by https, never the other way round
    static Dictionary<string, object> Twin(Place p, string user)
    {
        var all = items.Where(x => Live(x) && SameUser(S(x, "user"), user) && Match(x, p) == 2).ToList();
        return all.FirstOrDefault(x => Where(S(x, "url")).Scheme == p.Scheme) ?? all.FirstOrDefault();
    }

    static object List(object d)
    {
        string q = S(d, "q").Trim(); bool gone = Base.Yes(d, "gone"); var many = Reused();
        var hit = items.Where(x => Live(x) != gone).Select(x => new { x, host = Where(S(x, "url")).Key }).Where(a => q == "" || new[] { a.host, S(a.x, "name"), S(a.x, "user") }.Any(t => t.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));
        return Base.Map("note", note, "items", hit.Select(a => (object)Base.Map("id", S(a.x, "id"), "url", S(a.x, "url"), "host", a.host, "name", Name(a.x, a.host), "user", S(a.x, "user"), "note", S(a.x, "note") != "", "code", S(a.x, "totp") != "",
            "used", (long)Base.Num(a.x, "used"), "changed", (long)Base.Num(a.x, "changed"), "gone", (long)Base.Num(a.x, "gone"), "weak", Weak(S(a.x, "pass"), S(a.x, "user")), "reused", many.Contains(S(a.x, "id")))).OrderBy(m => S(m, "name"), StringComparer.OrdinalIgnoreCase).ThenBy(m => S(m, "user"), StringComparer.OrdinalIgnoreCase).ToArray());
    }
    static string Name(object it, string host) { string n = S(it, "name"); return n == "" ? host : n; }

    static object For(Place p)
    {
        var hit = items.Where(Live).Select(x => new { x, m = Match(x, p) }).Where(a => a.m > 0).OrderByDescending(a => a.m).ThenByDescending(a => Base.Num(a.x, "used")).ThenByDescending(a => Base.Num(a.x, "changed"));
        // "held": there is one for this host, but this page is not encrypted
        bool held = p.Scheme == "http" && items.Any(x => Live(x) && S(x, "url").StartsWith("https:") && Where(S(x, "url")).Key == p.Key);
        return Base.Map("host", p.Key, "held", held, "items", hit.Select(a => (object)Base.Map("id", S(a.x, "id"), "host", Where(S(a.x, "url")).Key, "name", Name(a.x, Where(S(a.x, "url")).Key), "user", S(a.x, "user"), "code", S(a.x, "totp") != "", "exact", a.m == 2, "used", (long)Base.Num(a.x, "used"))).ToArray());
    }

    static object Reveal(Dictionary<string, object> it, string how)
    {
        int left; string code = Code(S(it, "totp"), Base.Now(), out left);
        return Base.Map("user", S(it, "user"), "pass", S(it, "pass"), "note", S(it, "note"), "code", code, "left", left, "old", Base.List(it, "old"), "gate", how);
    }

    static object Fill(Dictionary<string, object> it, Place p)
    {
        if (!Live(it) || Match(it, p) == 0) throw new Exception("That password belongs to another site, so it was not filled in.");
        int left; string code = Code(S(it, "totp"), Base.Now(), out left); it["used"] = Base.Now(); Write();
        return Base.Map("user", S(it, "user"), "pass", S(it, "pass"), "code", code);
    }

    static object Save(object d)
    {
        var p = Where(Base.Str(d, "url")); string user = S(d, "user"), id = Base.Str(d, "id"); if (S(d, "pass") == "") throw new Exception("There is no password to save.");
        var it = id == null ? Twin(p, user) : Find(d); if (id != null && (!Live(it) || Match(it, p) == 0)) throw new Exception("That password belongs to another site.");
        Otp(d); string say = Put(ref it, p, user, d, id != null); if (say != "same") Write(); return Base.Map("id", S(it, "id"), "say", say);
    }
    static string Put(ref Dictionary<string, object> it, Place p, string user, object d, bool keepPlace)
    {
        string say = "same", url = p.Scheme + "://" + p.Key + "/"; // only the host is kept, never the path
        if (it == null) { it = Base.Map("id", Base.Id(), "url", url, "user", user, "made", Base.Now(), "changed", Base.Now(), "used", 0L, "pass", S(d, "pass")); items.Add(it); say = "added"; }
        else { if (!keepPlace && S(it, "url") != url) { it["url"] = url; say = "updated"; } if (Turn(it, S(d, "pass"))) say = "updated"; }
        foreach (var k in new[] { "name", "note", "totp" }) { string v = Base.Str(d, k); if (!string.IsNullOrEmpty(v) && v != S(it, k) && !(k == "name" && v == Name(it, p.Key))) { it[k] = v; if (say == "same") say = "updated"; } }
        return say;
    }
    // a new password in, the last five kept
    static bool Turn(Dictionary<string, object> it, string pass)
    {
        if (pass == S(it, "pass")) return false;
        it["old"] = new object[] { Base.Map("pass", S(it, "pass"), "at", Base.Now()) }.Concat(Base.List(it, "old")).Take(5).ToArray(); it["pass"] = pass; it["changed"] = Base.Now(); return true;
    }

    static object Seen(object d)
    {
        var p = Where(Base.Str(d, "url")); string user = S(d, "user"), pass = S(d, "pass");
        if (never.Contains(p.Key)) return Base.Map("say", "never"); if (pass == "") return Base.Map("say", "same");
        var near = items.Where(x => Live(x) && Match(x, p) > 0).OrderByDescending(x => Match(x, p)).ToList();
        var mine = user == "" ? near : near.Where(x => SameUser(S(x, "user"), user)).ToList(); // a "change password" page often shows no name
        if (mine.Any(x => S(x, "pass") == pass)) return Base.Map("say", "same");
        if (mine.Count == 0 || user == "" && mine.Count > 1) return Base.Map("say", "new");
        return Base.Map("say", "changed", "id", S(mine[0], "id"), "user", S(mine[0], "user"), "host", Where(S(mine[0], "url")).Key);
    }

    static object Never(object d)
    {
        string h = S(d, "host"); var p = Where(h.Contains("://") ? h : "https://" + h); never.Remove(p.Key); if (!Base.Yes(d, "off")) never.Add(p.Key); Write(); return Base.Map("never", never.ToArray());
    }

    static object Edit(object d)
    {
        var it = Find(d); string url = Base.Str(d, "url"), user = Base.Str(d, "user") ?? S(it, "user"), pass = Base.Str(d, "pass");
        var p = Where(string.IsNullOrEmpty(url) ? S(it, "url") : url.Contains("://") ? url : "https://" + url); if (pass == "") throw new Exception("A password cannot be empty."); Otp(d);
        if (items.Any(x => x != it && Live(x) && SameUser(S(x, "user"), user) && Where(S(x, "url")).Key == p.Key && Where(S(x, "url")).Scheme == p.Scheme)) throw new Exception("There is already a password for that name on that site.");
        it["url"] = p.Scheme + "://" + p.Key + "/"; it["user"] = user; if (pass != null) Turn(it, pass);
        foreach (var k in new[] { "name", "note", "totp" }) if (Base.Str(d, k) != null) it[k] = S(d, k);
        Write(); return Base.Map("ok", true);
    }

    // ---- making and judging passwords
    static byte Dice() { var b = new byte[1]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b); return b[0]; }
    // 0 to n-1, each equally likely: bytes from the uneven end are thrown again
    internal static int Pick(int n) { int top = 256 - 256 % n, b; do b = Dice(); while (b >= top); return b % n; }
    static object Make(object d)
    {
        object w = Base.Get(d, "words"); var s = new StringBuilder(); double bits;
        if (w is bool ? (bool)w : Base.Num(d, "words") > 0)
        {   // made-up words of three syllables, 18.7 bits each: easy to say and type; the capital, digit and dash please the usual rules
            int n = Math.Min(10, Math.Max(3, w is bool ? 4 : (int)Base.Num(d, "words"))); bits = n * 3 * Math.Log(75, 2) + Math.Log(10, 2);
            for (int i = 0; i < n * 3; i++) { if (i > 0 && i % 3 == 0) s.Append('-'); s.Append("bdfghklmnprstvz"[Pick(15)]).Append("aeiou"[Pick(5)]); }
            s[0] = char.ToUpperInvariant(s[0]); s.Append(Pick(10)); return Base.Map("pass", s.ToString(), "bits", (int)bits);
        }
        int len = Base.Get(d, "length") == null ? 20 : Math.Min(128, Math.Max(8, (int)Base.Num(d, "length"))); bool sym = !(Base.Get(d, "symbols") is bool) || Base.Yes(d, "symbols");
        string all = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789" + (sym ? "!#$%&*+-=?@_" : ""); // no l, I, O, o, 0, 1: they look alike
        do { s.Clear(); for (int i = 0; i < len; i++) s.Append(all[Pick(all.Length)]); } // the whole word is thrown again if a kind is missing, so no place in it is special
        while (!s.ToString().Any(char.IsLower) || !s.ToString().Any(char.IsUpper) || !s.ToString().Any(char.IsDigit) || sym && s.ToString().All(char.IsLetterOrDigit));
        return Base.Map("pass", s.ToString(), "bits", (int)(len * Math.Log(all.Length, 2)));
    }

    // under about 50 bits, or one word with a few digits and signs behind it
    internal static bool Weak(string p, string user)
    {
        if (p.Length < 8 || Regex.IsMatch(p, @"\A[A-Za-z]?[a-z]{0,11}\d{0,8}[^A-Za-z0-9]{0,2}\z")) return true;
        string name = user.Split('@')[0]; if (name.Length > 3 && p.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        int pool = (p.Any(c => c >= 'a' && c <= 'z') ? 26 : 0) + (p.Any(c => c >= 'A' && c <= 'Z') ? 26 : 0) + (p.Any(char.IsDigit) ? 10 : 0) + (p.Any(c => !char.IsLetterOrDigit(c)) ? 20 : 0) + (p.Any(c => c > 127) ? 40 : 0);
        double n = 1; for (int i = 1; i < p.Length; i++) n += Math.Abs(p[i] - p[i - 1]) <= 1 ? 0.3 : 1; // aaaa and 1234 add little
        return n * Math.Log(Math.Max(2, pool), 2) < 50;
    }
    // the same password on another site or for another name
    static IEnumerable<IGrouping<string, Dictionary<string, object>>> Groups() { return items.Where(Live).GroupBy(x => S(x, "pass")).Where(g => g.Select(x => { var w = Where(S(x, "url")); return (w.Site ?? w.Key) + "\n" + S(x, "user").ToLowerInvariant(); }).Distinct().Count() > 1); }
    static HashSet<string> Reused() { return new HashSet<string>(Groups().SelectMany(g => g).Select(x => S(x, "id"))); }
    static object Check()
    {
        long now = Base.Now(); Func<IEnumerable<Dictionary<string, object>>, object> ids = g => g.Select(x => (object)S(x, "id")).ToArray();
        return Base.Map("count", items.Count(Live), "weak", ids(items.Where(x => Live(x) && Weak(S(x, "pass"), S(x, "user")))), "reused", Groups().Select(g => ids(g)).ToArray(), "old", ids(items.Where(x => Live(x) && now - Base.Num(x, "changed") > 365 * Day)));
    }

    // ---- codes that change every 30 seconds (RFC 6238)
    static void Otp(object d) { int left; string t = Base.Str(d, "totp"); if (!string.IsNullOrEmpty(t) && Code(t, 0, out left) == null) throw new Exception("That two-step code key cannot be read."); }
    // null if the key cannot be read; "left" is how many seconds the code still lives
    internal static string Code(string t, long ms, out int left)
    {
        left = 0; t = (t ?? "").Trim(); if (t == "") return null; string secret = t, alg = "SHA1"; int digits = 6, period = 30;
        if (t.StartsWith("otpauth:", StringComparison.OrdinalIgnoreCase))
        {
            if (!t.StartsWith("otpauth://totp/", StringComparison.OrdinalIgnoreCase)) return null;
            Func<string, string, string> q = (k, or) => { var m = Regex.Match(t, "[?&]" + k + "=([^&#]*)", RegexOptions.IgnoreCase); return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : or; };
            secret = q("secret", ""); alg = q("algorithm", alg).ToUpperInvariant().Replace("-", ""); if (!int.TryParse(q("digits", "6"), out digits) || !int.TryParse(q("period", "30"), out period)) return null;
        }
        if (digits < 6 || digits > 8 || period < 5 || period > 300) return null;
        var key = new List<byte>(); int buf = 0, n = 0;
        foreach (char c in Regex.Replace(secret, @"[\s-]", "").TrimEnd('=').ToUpperInvariant()) { int v = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c); if (v < 0) return null; buf = (buf << 5 | v) & 0xFFFF; n += 5; if (n >= 8) { n -= 8; key.Add((byte)(buf >> n)); } }
        if (key.Count == 0) return null; var k2 = key.ToArray();
        using (HMAC h = alg == "SHA1" ? new HMACSHA1(k2) : alg == "SHA256" ? new HMACSHA256(k2) : alg == "SHA512" ? (HMAC)new HMACSHA512(k2) : null)
        {
            Wipe(k2); if (h == null) return null; long at = ms / 1000; left = (int)(period - at % period);
            var c = BitConverter.GetBytes(at / period); Array.Reverse(c); var x = h.ComputeHash(c); int o = x[x.Length - 1] & 15; long v = (x[o] & 127) << 24 | x[o + 1] << 16 | x[o + 2] << 8 | x[o + 3];
            return (v % (long)Math.Pow(10, digits)).ToString().PadLeft(digits, '0');
        }
    }

    // ---- from and to other browsers
    static readonly string[][] Columns = {
        new[] { "url", "login_uri", "website", "web site", "uri", "login url", "web address" }, new[] { "username", "login_username", "user name", "login name", "user", "login", "email" }, new[] { "password", "login_password" },
        new[] { "name", "title", "item name" }, new[] { "note", "notes", "extra", "comments" }, new[] { "totp", "login_totp", "otpauth", "otp", "one-time password" } };
    static object Import(string text)
    {
        var rows = Csv(text.TrimStart('\uFEFF')); var head = rows.Count == 0 ? new List<string>() : rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int[] at = Columns.Select(names => names.Select(n => head.IndexOf(n)).Where(i => i >= 0).DefaultIfEmpty(-1).First()).ToArray();
        if (at[0] < 0 || at[2] < 0) throw new Exception("This does not look like a password file: its first line names no address or no password.");
        int added = 0, updated = 0, same = 0, skipped = 0, codes = 0;
        foreach (var r in rows.Skip(1))
        {
            Func<int, string> cell = i => at[i] >= 0 && at[i] < r.Count ? r[at[i]] : ""; if (r.All(c => c.Trim() == "")) continue;
            string url = Regex.Split(cell(0).Trim(), @"[,\r\n]+(?=https?://)")[0]; // Bitwarden puts several addresses in one field: the first counts
            var p = TryWhere(url == "" || url.Contains("://") ? url : "https://" + url); if (p == null || cell(2) == "" || p.Host == "sn") { skipped++; continue; } // LastPass marks notes with http://sn
            int left; string totp = cell(5).Trim(); if (totp != "" && Code(totp, 0, out left) == null) { totp = ""; codes++; }
            var it = Twin(p, cell(1)); string say = Put(ref it, p, cell(1), Base.Map("pass", cell(2), "name", cell(3), "note", cell(4), "totp", totp), false);
            if (say == "added") added++; else if (say == "updated") updated++; else same++;
        }
        if (added + updated > 0) Write(); return Base.Map("added", added, "updated", updated, "same", same, "skipped", skipped, "badCodes", codes);
    }
    internal static List<List<string>> Csv(string t)
    {
        var rows = new List<List<string>>(); var row = new List<string>(); var s = new StringBuilder(); bool inside = false;
        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (inside) { if (c != '"') s.Append(c); else if (i + 1 < t.Length && t[i + 1] == '"') { s.Append('"'); i++; } else inside = false; }
            else if (c == '"' && s.Length == 0) inside = true;
            else if (c == ',') { row.Add(s.ToString()); s.Clear(); }
            else if (c == '\n' || c == '\r') { if (c == '\r' && i + 1 < t.Length && t[i + 1] == '\n') i++; row.Add(s.ToString()); s.Clear(); rows.Add(row); row = new List<string>(); }
            else s.Append(c);
        }
        if (inside) throw new Exception("The password file ends in the middle of a line, so nothing was taken from it.");
        if (s.Length > 0 || row.Count > 0) { row.Add(s.ToString()); rows.Add(row); } return rows;
    }
    // every value exactly as it is, also one that starts with "=": a changed password would be a wrong one
    static object Export(string how)
    {
        Func<string, string> q = v => v.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 || v != v.Trim() ? "\"" + v.Replace("\"", "\"\"") + "\"" : v; var s = new StringBuilder("name,url,username,password,note\r\n"); var all = items.Where(Live).ToList();
        foreach (var x in all) s.Append(string.Join(",", new[] { Name(x, Where(S(x, "url")).Key), S(x, "url"), S(x, "user"), S(x, "pass"), S(x, "note") }.Select(q))).Append("\r\n");
        return Base.Map("text", s.ToString(), "count", all.Count, "codesLeftOut", all.Count(x => S(x, "totp") != ""), "gate", how); // Chrome's format has no place for codes
    }

    // ---- the file: version 1, length of the sealed key (2 bytes), sealed key, IV (16), AES-256-CBC, HMAC-SHA256 over all of it (32)
    static void Wipe(byte[] b) { if (b != null) Array.Clear(b, 0, b.Length); }
    static byte[] Derive(byte[] master, string use) { using (var h = new HMACSHA256(master)) return h.ComputeHash(Encoding.ASCII.GetBytes("Kladds keys v1 " + use)); }
    static bool Equal(byte[] a, byte[] b, int at) { int x = b.Length - at ^ a.Length; for (int i = 0; i < a.Length && at + i < b.Length; i++) x |= a[i] ^ b[at + i]; return x == 0; }
    static string Stamp() { var f = new FileInfo(F); return f.Exists ? f.LastWriteTimeUtc.Ticks + " " + f.Length : ""; }

    static void Open()
    {
        string now = Stamp(); if (items != null && stamp == now) return; items = null; bool main = now != "", spare = File.Exists(F + ".bak"); byte[] a = null, b = null;
        if (!main && !spare) { items = new List<Dictionary<string, object>>(); never = new List<string>(); askAlways = false; box = null; stamp = now; return; }
        try { if (main) a = File.ReadAllBytes(F); if (spare) b = File.ReadAllBytes(F + ".bak"); } catch (IOException) { throw new Exception("The password file is in use by another program. Try again in a moment."); }
        if (a == null || !Read(a))
        {   // the copy from just before the last change; the damaged file is put aside first, never written over
            if (b == null || !Read(b)) { items = null; Base.Log("keys: file damaged"); throw new Exception("The saved passwords cannot be read: the file is damaged or belongs to another Windows user. It was left as it is: " + F); }
            try { if (main) Aside(F, true); Base.Save(F, b); } catch { items = null; throw new Exception("The password file is damaged and could not be put aside. Nothing was changed."); }
            note = "The password file was damaged. The copy from before the last change is in use, and the damaged file is kept beside it."; Base.Log("keys: copy in use");
        }
        stamp = Stamp(); if (items.RemoveAll(x => !Live(x) && Base.Now() - Base.Num(x, "gone") > 30 * Day) > 0) Write();
    }
    static void Aside(string f, bool copy) { string to = Path.Combine(Base.Data, "keys.damaged-" + Base.Id() + ".bin"); if (copy) File.Copy(f, to); else File.Move(f, to); }
    // the only way on from a damaged file: it is put aside and a new one begins. A file that can be read is refused.
    static object StartOver()
    {
        bool fine = true; try { Open(); } catch { fine = false; } if (fine) throw new Exception("The passwords can be read, so there is no need to start over.");
        foreach (var f in new[] { F, F + ".bak" }) if (File.Exists(f)) Aside(f, false); items = null; note = null; Open(); return Base.Map("ok", true);
    }

    static bool Read(byte[] f)
    {
        byte[] master = null, ek = null, mk = null, plain = null;
        try
        {
            if (f.Length < 3 + 16 + 16 + 32 || f[0] != 1) return false; int n = f[1] << 8 | f[2], iv = 3 + n, end = f.Length - 32; if (iv + 32 > end) return false;
            var seal = new byte[n]; Buffer.BlockCopy(f, 3, seal, 0, n); master = Base.Unseal(seal); if (master.Length != 32) return false; ek = Derive(master, "content"); mk = Derive(master, "proof");
            using (var h = new HMACSHA256(mk)) if (!Equal(h.ComputeHash(f, 0, end), f, end)) return false;
            using (var aes = Aes.Create()) { var v = new byte[16]; Buffer.BlockCopy(f, iv, v, 0, 16); aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; using (var t = aes.CreateDecryptor(ek, v)) plain = t.TransformFinalBlock(f, iv + 16, end - iv - 16); }
            var d = Base.Parse(Encoding.UTF8.GetString(plain)); items = Base.List(d, "items").Select(x => (Dictionary<string, object>)x).ToList(); never = Base.List(d, "never").Select(x => (string)x).ToList(); askAlways = Base.Yes(d, "askAlways"); box = seal; return true;
        }
        catch (Exception x) { Base.Log("keys: " + x.GetType().Name); return false; }
        finally { Wipe(master); Wipe(ek); Wipe(mk); Wipe(plain); }
    }

    static void Write()
    {
        byte[] master = null, ek = null, mk = null, plain = null, iv = new byte[16];
        try
        {
            if (box == null) { master = new byte[32]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(master); box = Base.Seal(master); } else master = Base.Unseal(box);
            using (var g = RandomNumberGenerator.Create()) g.GetBytes(iv); ek = Derive(master, "content"); mk = Derive(master, "proof"); plain = Encoding.UTF8.GetBytes(Base.Json(Base.Map("items", items, "never", never, "askAlways", askAlways))); byte[] c;
            using (var aes = Aes.Create()) { aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; using (var t = aes.CreateEncryptor(ek, iv)) c = t.TransformFinalBlock(plain, 0, plain.Length); }
            var f = new byte[] { 1, (byte)(box.Length >> 8), (byte)box.Length }.Concat(box).Concat(iv).Concat(c).ToArray(); using (var h = new HMACSHA256(mk)) f = f.Concat(h.ComputeHash(f)).ToArray();
            Base.Save(F, f); stamp = Stamp();
        }
        catch (Exception x) { items = null; Base.Log("keys: write " + x.GetType().Name); throw new Exception("The passwords could not be saved. Nothing was changed."); } // the next call reads what is really on the disk
        finally { Wipe(master); Wipe(ek); Wipe(mk); Wipe(plain); }
    }

    // ---- is it really you? Windows Hello or the PIN, good for five minutes
    public static Func<bool> Ask; // tests and trials answer here
    public static IntPtr Owner = IntPtr.Zero; // the browser's window, so the question opens over it
    static System.Diagnostics.Stopwatch since; // not the clock: that can be turned back
    static string Confirm()
    {
        lock (asking)
        {
            if (since != null && since.Elapsed.TotalMinutes < 5) return "recent"; string how = "asked"; bool yes;
            if (Ask != null) yes = Ask(); else if (Base.Trial) yes = false; // a trial opens no window, and must not become a way around the question
            else try { int can = Hello("CheckAvailabilityAsync", "UserConsentVerifierAvailability", 10); if (can >= 1 && can <= 3) return "none"; yes = can == 0 && Hello("RequestVerificationAsync", "UserConsentVerificationResult", 180) == 0; } // 1 no reader, 2 nothing set up, 3 switched off by a rule
                catch (Exception x) { Base.Log("keys: hello " + x.GetType().Name); throw new Exception("Windows could not ask whether it is you, so nothing was shown."); }
            if (!yes) throw new Exception("Not confirmed, so nothing was shown."); since = System.Diagnostics.Stopwatch.StartNew(); return how;
        }
    }
    [ComImport, Guid("39E050C3-4E74-441A-8DC0-B81104DF949C"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    interface IVerifierInterop { [return: MarshalAs(UnmanagedType.IInspectable)] object RequestVerificationForWindowAsync(IntPtr window, [MarshalAs(UnmanagedType.HString)] string message, [In] ref Guid riid); }
    const string Ui = "Windows.Security.Credentials.UI.", End = ", Windows.Security.Credentials.UI, ContentType=WindowsRuntime";
    static int Hello(string call, string answer, int seconds)
    {
        Type v = Type.GetType(Ui + "UserConsentVerifier" + End, true), r = Type.GetType(Ui + answer + End, true); object op; const string say = "Kladds Browser is about to show your passwords.";
        if (call == "CheckAvailabilityAsync") op = v.GetMethod(call).Invoke(null, null);
        else if (Owner == IntPtr.Zero) op = v.GetMethod(call).Invoke(null, new object[] { say });
        else { var id = new Guid("fd596ffd-2318-558f-9dbe-d21df43764a5"); op = Interop(v).RequestVerificationForWindowAsync(Owner, say, ref id); } // IAsyncOperation<UserConsentVerificationResult>
        var ext = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089").GetType("System.WindowsRuntimeSystemExtensions", true);
        var task = (Task)ext.GetMethods().First(m => m.Name == "AsTask" && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1").MakeGenericMethod(r).Invoke(null, new[] { op });
        if (!task.Wait(seconds * 1000)) throw new TimeoutException(); return Convert.ToInt32(task.GetType().GetProperty("Result").GetValue(task, null));
    }
    static IVerifierInterop Interop(Type v) { return (IVerifierInterop)WindowsRuntimeMarshal.GetActivationFactory(v); }
    // for the test: Windows answers and the window form of the question exists, without asking anyone
    internal static int Ready() { if (Interop(Type.GetType(Ui + "UserConsentVerifier" + End, true)) == null) throw new Exception("no window form"); return Hello("CheckAvailabilityAsync", "UserConsentVerifierAvailability", 10); }
}
