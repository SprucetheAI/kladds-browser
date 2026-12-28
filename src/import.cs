// Brings bookmarks, history and open tabs over from other browsers. It only ever reads, and databases only as a copy that is deleted again.
// Passwords are not read: those browsers lock them, and the vault takes the CSV file they export. Every message is written for the person.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

static class Import
{
    // a test points these at folders of its own
    public static string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Temp = Path.GetTempPath();
    const int Deep = 25, Most = 100000; // folders in folders (JSON here ends at 64 levels, a folder takes two), addresses in one history

    public static object Call(string what, object d)
    {
        if (what == "found") return Found();
        if (what == "bookmarks") return Bookmarks(Base.Str(d, "id"));
        if (what == "history") return History(Base.Str(d, "id"), (int)Base.Num(d, "days"));
        if (what == "tabs") return Tabs(Base.Str(d, "id"));
        if (what == "html") return Html(File.ReadAllText(Base.Str(d, "file"), Encoding.UTF8));
        if (what == "tohtml") return ToHtml(Base.Get(d, "tree"));
        throw new Exception("Import cannot do that.");
    }

    // ---- which browsers there are

    sealed class Place { public string id, browser, name, colour, folder; public bool fox; }

    static IEnumerable<string[]> Homes()
    {
        foreach (var x in new[] { "Chrome|Google/Chrome", "Brave|BraveSoftware/Brave-Browser", "Edge|Microsoft/Edge", "Vivaldi|Vivaldi", "Chromium|Chromium", "Helium|imput/Helium" }) { var p = x.Split('|'); yield return new[] { p[0], Path.Combine(Local, p[1].Replace('/', '\\'), "User Data") }; }
        yield return new[] { "Opera", Path.Combine(Roaming, @"Opera Software\Opera Stable") }; yield return new[] { "Opera GX", Path.Combine(Roaming, @"Opera Software\Opera GX Stable") };
        string store = Path.Combine(Local, "Packages"); if (Directory.Exists(store)) foreach (var a in Directory.GetDirectories(store, "TheBrowserCompany.Arc_*")) yield return new[] { "Arc", Path.Combine(a, @"LocalCache\Local\Arc\User Data") };
    }
    static List<Place> Places()
    {
        var all = new List<Place>(); foreach (var h in Homes()) try { Chromium(all, h[0], h[1]); } catch (Exception x) { Base.Log("import " + h[0] + ": " + x.GetType().Name); }
        foreach (var h in new[] { new[] { "Firefox", @"Mozilla\Firefox" }, new[] { "Zen", "zen" } }) try { Fox(all, h[0], Path.Combine(Roaming, h[1])); } catch (Exception x) { Base.Log("import " + h[0] + ": " + x.GetType().Name); }
        return all;
    }
    static void Chromium(List<Place> all, string browser, string home)
    {
        if (!Directory.Exists(home)) return; object cache = null; string state = Path.Combine(home, "Local State");
        try { if (File.Exists(state)) cache = Base.Get(Base.Get(Base.Parse(Read(state)), "profile"), "info_cache"); } catch { }
        var dirs = Directory.GetDirectories(home).Where(d => File.Exists(Path.Combine(d, "Preferences")) && !Regex.IsMatch(Path.GetFileName(d), @"\A(System|Guest) Profile\z")).ToList();
        if (dirs.Count == 0 && File.Exists(Path.Combine(home, "Preferences"))) dirs.Add(home); // an older Opera has one profile and keeps it right here
        foreach (var d in dirs.OrderBy(x => x.Length).ThenBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            string key = d == home ? "Default" : Path.GetFileName(d), name; object me = Base.Get(cache, key); double c = Base.Num(me, "profile_highlight_color"); if (c == 0) c = Base.Num(me, "default_avatar_fill_color");
            name = Base.Yes(me, "is_using_default_name") ? Base.Str(me, "gaia_given_name") : null; if (string.IsNullOrEmpty(name)) name = Base.Str(me, "name"); if (string.IsNullOrEmpty(name)) name = key;
            all.Add(new Place { id = browser + "/" + key, browser = browser, name = name, folder = d, colour = c == 0 ? null : "#" + ((long)c & 0xFFFFFF).ToString("x6") });
        }
    }
    static void Fox(List<Place> all, string browser, string home)
    {
        string ini = Path.Combine(home, "profiles.ini"); if (!File.Exists(ini)) return;
        foreach (var part in Regex.Split(Read(ini), @"^\[", RegexOptions.Multiline).Where(p => p.StartsWith("Profile", StringComparison.Ordinal)))
        {
            Func<string, string> of = k => { var m = Regex.Match(part, "^" + k + "=(.*?)\\r?$", RegexOptions.Multiline); return m.Success ? m.Groups[1].Value : null; };
            string path = of("Path"); if (string.IsNullOrEmpty(path)) continue; path = path.Replace('/', '\\'); string dir = of("IsRelative") == "0" ? path : Path.Combine(home, path);
            if (File.Exists(Path.Combine(dir, "places.sqlite"))) all.Add(new Place { id = browser + "/" + Path.GetFileName(dir), browser = browser, name = of("Name") ?? Path.GetFileName(dir), folder = dir, fox = true });
        }
    }
    // {id, browser, name, colour ("#rrggbb" or null), bookmarks, history}: the last two say whether there is a file to read; it is not opened
    public static List<object> Found()
    {
        return Places().Select(p => (object)Base.Map("id", p.id, "browser", p.browser, "name", p.name, "colour", p.colour, "bookmarks", p.fox || Marks(p).Any(), "history", p.fox || File.Exists(Path.Combine(p.folder, "History")))).ToList();
    }
    // an id is looked up, never made into a path
    static Place Get(string id) { var p = Places().FirstOrDefault(x => x.id == id); if (p == null) throw new Exception("That browser profile is not there any more."); return p; }

    // ---- files another program may have open

    static FileStream Open(string f) { return new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
    static string Read(string f) { using (var r = new StreamReader(Open(f), Encoding.UTF8)) return r.ReadToEnd(); }

    static T Copy<T>(Place p, string name, Func<Sql, T> read)
    {
        string db = Path.Combine(p.folder, name), at = Path.Combine(Temp, "kladds-import-" + Base.Id()); if (!File.Exists(db)) throw new Exception(p.browser + " has nothing to bring over here.");
        // what a power cut left of an earlier copy
        try { foreach (var d in Directory.GetDirectories(Temp, "kladds-import-*")) if (Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddHours(-1)) Directory.Delete(d, true); } catch { }
        try
        {
            for (int i = 0; ; i++) try // the other browser may write while it is copied: then the copy does not add up, and a new one is taken
            {
                if (Directory.Exists(at)) Directory.Delete(at, true); Directory.CreateDirectory(at); string to = Path.Combine(at, "db");
                foreach (var end in new[] { "", "-wal" }) if (File.Exists(db + end)) using (var a = Open(db + end)) using (var b = File.Create(to + end)) a.CopyTo(b);
                using (var q = new Sql(to, true)) return read(q);
            }
            catch (Exception x) { if (i == 2) { Base.Log("import " + p.browser + " " + name + ": " + x.GetType().Name); throw new Exception(p.browser + " is using this right now. Close it and try again."); } Thread.Sleep(300); }
        }
        finally { try { Directory.Delete(at, true); } catch { } }
    }

    // ---- bookmarks: {bar:[..], other:[..]}, each {title, url} or {title, items}

    static Dictionary<string, object> Link(string title, string url) { return Base.Map("title", string.IsNullOrWhiteSpace(title) ? url : title.Trim(), "url", url); }
    static Dictionary<string, object> Group(string title, List<object> items) { return Base.Map("title", (title ?? "").Trim(), "items", items); }

    // signed in without sync, Chrome keeps the account's bookmarks in a second file
    static IEnumerable<string> Marks(Place p) { return new[] { "Bookmarks", "AccountBookmarks" }.Select(f => Path.Combine(p.folder, f)).Where(File.Exists); }
    public static Dictionary<string, object> Bookmarks(string id)
    {
        var p = Get(id); List<object> bar = new List<object>(), other = new List<object>();
        if (p.fox) return Copy(p, "places.sqlite", FoxMarks);
        foreach (var f in Marks(p))
        {
            object roots; try { roots = Base.Get(Base.Parse(Read(f)), "roots"); } catch (Exception x) { Base.Log("import bookmarks: " + x.GetType().Name); throw new Exception("The bookmarks of " + p.browser + " cannot be read."); }
            bar.AddRange(Items(Base.Get(roots, "bookmark_bar"))); other.AddRange(Items(Base.Get(roots, "other")));
            var rest = (roots as Dictionary<string, object> ?? new Dictionary<string, object>()).Where(r => r.Key != "bookmark_bar" && r.Key != "other" && r.Key != "trash");
            // the phone's, and what Opera keeps one level further down (its own trash aside)
            foreach (var r in rest) foreach (var n in r.Key == "custom_root" && r.Value is Dictionary<string, object> ? ((Dictionary<string, object>)r.Value).Where(x => x.Key != "trash").Select(x => x.Value) : new[] { r.Value }) { var i = Items(n); if (i.Count > 0) other.Add(Group(Base.Str(n, "name"), i)); }
        }
        return Base.Map("bar", bar, "other", other);
    }
    static List<object> Items(object folder)
    {
        var to = new List<object>(); foreach (var n in Base.List(folder, "children")) { string url = Base.Str(n, "url"); if (Base.Get(n, "children") != null) to.Add(Group(Base.Str(n, "name"), Items(n))); else if (!string.IsNullOrEmpty(url)) to.Add(Link(Base.Str(n, "name"), url)); } return to;
    }
    static Dictionary<string, object> FoxMarks(Sql q)
    {
        var kids = q.Run("select b.parent,b.id,b.type,b.title,p.url,b.guid from moz_bookmarks b left join moz_places p on p.id=b.fk order by b.parent,b.position").ToLookup(r => Convert.ToInt64(r[0]));
        var roots = kids.SelectMany(k => k).Where(r => r[5] != null).GroupBy(r => (string)r[5]).ToDictionary(g => g.Key, g => Convert.ToInt64(g.First()[1])); Func<long, int, List<object>> walk = null;
        walk = delegate(long at, int depth)
        {
            var to = new List<object>(); foreach (var r in kids[at]) { string url = r[4] as string, title = r[3] as string; if (Convert.ToInt64(r[2]) == 2) { if (depth < Deep) to.Add(Group(title, walk(Convert.ToInt64(r[1]), depth + 1))); } else if (Convert.ToInt64(r[2]) == 1 && url != null && !url.StartsWith("place:", StringComparison.Ordinal)) to.Add(Link(title, url)); } return to;
        };
        Func<string, List<object>> root = g => roots.ContainsKey(g) ? walk(roots[g], 0) : new List<object>();
        return Base.Map("bar", root("toolbar_____"), "other", root("menu________").Concat(root("unfiled_____")).Concat(root("mobile______")).ToList());
    }

    // ---- history: {url, title, count, last (Unix ms)}, newest first; days 0 = all

    public static List<object> History(string id, int days)
    {
        var p = Get(id); long since = days > 0 ? Base.Now() - days * 86400000L : 0; const long From1601 = 11644473600000; // Chrome counts microseconds from 1601, Firefox from 1970
        return Copy(p, p.fox ? "places.sqlite" : "History", delegate(Sql q)
        {
            var rows = p.fox ? q.Run("select url,title,visit_count,last_visit_date/1000 from moz_places where hidden=0 and visit_count>0 and last_visit_date>=? and url like 'http%' order by last_visit_date desc limit ?", since * 1000, Most)
                : q.Run("select url,title,visit_count,last_visit_time/1000-? from urls where hidden=0 and last_visit_time>=? and last_visit_time>0 and url like 'http%' order by last_visit_time desc limit ?", From1601, (since + From1601) * 1000 * (days > 0 ? 1 : 0), Most);
            return rows.Select(r => (object)Base.Map("url", r[0], "title", r[1] ?? "", "count", r[2], "last", r[3])).ToList();
        });
    }

    // ---- open tabs: {tabs:[{url, title, pin, window}], why}; tabs is null when they cannot be had, and why says it

    sealed class Tab { public int window, index, now; public bool pin; public SortedDictionary<int, string[]> pages = new SortedDictionary<int, string[]>(); }

    static Dictionary<string, object> NoTabs(string why) { return Base.Map("tabs", null, "why", why); }
    public static Dictionary<string, object> Tabs(string id)
    {
        var p = Get(id); if (p.fox) return NoTabs(p.browser + " packs its open tabs in a way this browser does not read. Bookmark them there first: right-click a tab, select all, bookmark.");
        string dir = Path.Combine(p.folder, "Sessions"), locked = Path.Combine(p.folder, "Sessions_Encrypted"); Func<string, long> at = f => { long n; return long.TryParse(Path.GetFileName(f).Substring(8), out n) ? n : 0; };
        var newest = Directory.Exists(dir) ? Directory.GetFiles(dir, "Session_*").OrderByDescending(at).FirstOrDefault() : null; string sealed_ = p.browser + " locks its open tabs. Bookmark them there first: Ctrl+Shift+D.";
        if (newest == null) return NoTabs(Directory.Exists(locked) ? sealed_ : p.browser + " has no open tabs saved.");
        byte[] b; try { using (var s = Open(newest)) { var m = new MemoryStream(); s.CopyTo(m); b = m.ToArray(); } }
        catch (Exception x) { if (x is IOException || x is UnauthorizedAccessException) return NoTabs(p.browser + " is open and keeps its tabs to itself. Close it and try again."); throw; } // an older file would be readable, but show old tabs
        var tabs = Replay(b); return tabs == null ? NoTabs(sealed_) : Base.Map("tabs", tabs, "why", null);
    }
    // "SNSS", a version, then a log of what happened to each tab: 2 bytes length, 1 byte kind, the rest. Played back it gives what was open at the end
    public static List<object> Replay(byte[] b)
    {
        if (b.Length < 8 || Encoding.ASCII.GetString(b, 0, 4) != "SNSS") return null; int v = BitConverter.ToInt32(b, 4); if (v != 1 && v != 3) return null; // the others are encrypted
        var tabs = new Dictionary<int, Tab>(); Func<int, Tab> of = delegate(int id) { Tab t; if (!tabs.TryGetValue(id, out t)) tabs[id] = t = new Tab(); return t; };
        for (int i = 8, n; i + 2 < b.Length && (n = BitConverter.ToUInt16(b, i)) > 0 && i + 2 + n <= b.Length; i += 2 + n)
        {
            int kind = b[i + 2], s = i + 3, len = n - 1; if (len < 4) continue; int x = BitConverter.ToInt32(b, s), y = len < 8 ? 0 : BitConverter.ToInt32(b, s + 4), z = len < 12 ? 0 : BitConverter.ToInt32(b, s + 8);
            if (kind == 16) tabs.Remove(x); // tab closed
            else if (kind == 17) foreach (var k in tabs.Where(t => t.Value.window == x).Select(t => t.Key).ToArray()) tabs.Remove(k); // window closed
            else if (len < 8) continue;
            else if (kind == 0) of(y).window = x; else if (kind == 2) of(x).index = y; else if (kind == 7) of(x).now = y; else if (kind == 12) of(x).pin = b[s + 4] != 0;
            else if (kind == 11) Drop(of(x), 0, y); else if (kind == 24) Drop(of(x), y, z); // pages taken out of the way back
            else if (kind == 6 && len >= 16)
            {
                int at = s + 12, end = s + len; string url = Text(b, ref at, end, 1), title = url == null ? null : Text(b, ref at, end, 2); if (title != null) of(y).pages[z] = new[] { url, title };
            }
        }
        return tabs.Values.Where(t => t.pages.Count > 0).OrderBy(t => t.window).ThenBy(t => t.index).Select(t => new { t, page = t.pages.ContainsKey(t.now) ? t.pages[t.now] : t.pages.Last().Value }).Where(t => t.page[0].StartsWith("http", StringComparison.Ordinal))
            .Select(t => (object)Base.Map("url", t.page[0], "title", t.page[1], "pin", t.t.pin, "window", t.t.window)).ToList();
    }
    static void Drop(Tab t, int from, int count)
    {
        if (from < 0 || count <= 0) return; var left = t.pages.Where(p => p.Key < from || p.Key - from >= count).ToArray(); t.pages.Clear(); foreach (var p in left) t.pages[p.Key < from ? p.Key : p.Key - count] = p.Value;
        if (t.now >= from) t.now = t.now - from >= count ? t.now - count : Math.Max(from - 1, 0);
    }
    // a length, then the letters, filled up to four bytes
    static string Text(byte[] b, ref int at, int end, int wide)
    {
        if (at + 4 > end) return null; int n = BitConverter.ToInt32(b, at); at += 4; if (n < 0 || n > (end - at) / wide) return null;
        string s = (wide == 1 ? Encoding.UTF8 : Encoding.Unicode).GetString(b, at, n * wide); at += (n * wide + 3) / 4 * 4; return s;
    }

    // ---- the bookmarks file every browser can write and read

    static readonly Regex Marked = new Regex(@"<(h3|a)\b((?>""[^""]*""|'[^']*'|[^'"">])*)>([^<]*)|<(/?)dl\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(3)); // per mark: only nonsense takes longer
    static string Attr(string all, string name) { var m = Regex.Match(all, @"(?:^|\s)" + name + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>]+))", RegexOptions.IgnoreCase); return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value).Trim() : null; }
    public static Dictionary<string, object> Html(string text) { try { return ReadHtml(text ?? ""); } catch (RegexMatchTimeoutException) { throw new Exception("This is not a bookmarks file."); } }
    static Dictionary<string, object> ReadHtml(string text)
    {
        List<object> bar = new List<object>(), other = new List<object>(), next = null; var open = new Stack<List<object>>(); open.Push(other); bool any = false;
        foreach (Match m in Marked.Matches(text))
        {
            if (m.Groups[1].Length == 0) { if (m.Groups[4].Length == 0) open.Push(next ?? open.Peek()); else if (open.Count > 1) open.Pop(); next = null; continue; }
            string all = m.Groups[2].Value, title = Regex.Replace(WebUtility.HtmlDecode(m.Groups[3].Value), @"\s+", " ").Trim(); any = true;
            if (m.Groups[1].Length == 1) { string url = Attr(all, "href"); if (!string.IsNullOrEmpty(url) && !url.StartsWith("place:", StringComparison.OrdinalIgnoreCase)) open.Peek().Add(Link(title, url)); continue; }
            if (Attr(all, "personal_toolbar_folder") == "true") next = bar; else if (Attr(all, "unfiled_bookmarks_folder") == "true") next = other;
            else if (open.Count > Deep) next = open.Peek(); // too deep to keep: what is in it moves up
            else { next = new List<object>(); open.Peek().Add(Group(title, next)); }
        }
        if (!any && text.IndexOf("netscape-bookmark", StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("This is not a bookmarks file.");
        return Base.Map("bar", bar, "other", other);
    }
    public static string ToHtml(object tree)
    {
        var s = new StringBuilder("<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\n<TITLE>Bookmarks</TITLE>\n<H1>Bookmarks</H1>\n<DL><p>\n");
        s.Append("    <DT><H3 PERSONAL_TOOLBAR_FOLDER=\"true\">Bookmarks bar</H3>\n    <DL><p>\n"); Out(s, Base.List(tree, "bar"), 2); s.Append("    </DL><p>\n"); Out(s, Base.List(tree, "other"), 1); return s.Append("</DL><p>\n").ToString();
    }
    static void Out(StringBuilder s, object[] items, int depth)
    {
        string pad = new string(' ', depth * 4); foreach (var i in items)
        {
            string title = WebUtility.HtmlEncode(Base.Str(i, "title") ?? ""); if (Base.Get(i, "items") == null) { s.Append(pad).Append("<DT><A HREF=\"").Append(WebUtility.HtmlEncode(Base.Str(i, "url") ?? "")).Append("\">").Append(title).Append("</A>\n"); continue; }
            s.Append(pad).Append("<DT><H3>").Append(title).Append("</H3>\n").Append(pad).Append("<DL><p>\n"); Out(s, Base.List(i, "items"), depth + 1); s.Append(pad).Append("</DL><p>\n");
        }
    }
}
