// What the browser remembers: settings, modes with their tabs, "Later", bookmarks (JSON files) and history with site icons (SQLite). Nothing leaves this PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

sealed class Tab
{
    public string id = Base.Id(), url, title = "", host = "", group, login; public bool pin, keep; public long at = Base.Now(), made = Base.Now(); public double scroll; public List<string[]> back = new List<string[]>(); public string dock;
    public Dictionary<string, object> Out() { var m = Base.Map("id", id, "url", url, "title", title, "at", at, "made", made); if (pin) m["pin"] = true; if (keep) m["keep"] = true; if (group != null) m["group"] = group; if (login != null) m["login"] = login; if (scroll > 0) m["scroll"] = scroll; if (back.Count > 0) m["back"] = back; if (dock != null) m["dock"] = dock; return m; }
    public static Tab In(object d) { var t = new Tab { id = Base.Str(d, "id") ?? Base.Id(), title = Base.Str(d, "title") ?? "", group = Base.Str(d, "group"), login = Base.Str(d, "login"), pin = Base.Yes(d, "pin"), keep = Base.Yes(d, "keep"), at = (long)Base.Num(d, "at"), made = (long)Base.Num(d, "made"), scroll = Base.Num(d, "scroll"), dock = Base.Str(d, "dock") }; t.Go(Base.Str(d, "url")); foreach (var b in Base.List(d, "back")) { var p = b as object[]; if (p != null && p.Length == 2) t.back.Add(new[] { Convert.ToString(p[0]), Convert.ToString(p[1]) }); } return t; }
    public void Go(string to) { url = string.IsNullOrEmpty(to) ? Home : to; host = Links.Host(url); }
    public const string Home = "kladds://home";
}

sealed class Mode
{
    public string id, name, icon, active, split; public int hue; public string route = ""; public List<Tab> tabs = new List<Tab>(); public List<Dictionary<string, object>> later = new List<Dictionary<string, object>>(), groups = new List<Dictionary<string, object>>();
    public Tab Find(string t) { return tabs.FirstOrDefault(x => x.id == t); }
    public Dictionary<string, object> Out() { return Base.Map("id", id, "name", name, "icon", icon, "hue", hue, "route", route, "active", active, "split", split, "tabs", tabs.Select(t => t.Out()).ToArray(), "later", later, "groups", groups); }
    public static Mode In(object d) { var m = new Mode { id = Base.Str(d, "id"), name = Base.Str(d, "name"), icon = Base.Str(d, "icon"), hue = (int)Base.Num(d, "hue"), route = Base.Str(d, "route") ?? "", active = Base.Str(d, "active"), split = Base.Str(d, "split") }; m.tabs.AddRange(Base.List(d, "tabs").Select(Tab.In)); m.later.AddRange(Base.List(d, "later").OfType<Dictionary<string, object>>()); m.groups.AddRange(Base.List(d, "groups").OfType<Dictionary<string, object>>()); return m; }
}

static class Links
{
    public static string Host(string url) { Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) return ""; string h = u.Host.ToLowerInvariant(); return h.StartsWith("www.") ? h.Substring(4) : h; }
    // pages the shell draws itself: start, settings, bookmarks and so on. No engine page behind them, and no website can open one
    public static bool Ours(string url) { return url != null && url.StartsWith("kladds://"); }
    // pages our script goes into: the web and machines at home, never our own pages or the engine's
    public static bool HostOrLocal(string url) { return Host(url) != "" && !url.StartsWith(Shell.Root) || url != null && url.StartsWith("file:"); }
    // what was typed: an address or a search. "word.word" with a known shape counts as an address, everything else is searched
    public static string Read(string s, string search)
    {
        s = (s ?? "").Trim(); if (s == "") return Tab.Home; if (System.Text.RegularExpressions.Regex.IsMatch(s, "^kladds://(home|settings|bookmarks|history|passwords|extensions)(#[a-z]+)?$")) return s; Uri u;
        if (s.StartsWith("//")) s = "https:" + s;
        if (Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https" || u.Scheme == "file" || u.Scheme == "about" || u.Scheme == "view-source" || u.Scheme == "edge" && s.StartsWith("edge://") || u.Scheme == "chrome" && s.StartsWith("chrome://") || u.Scheme == "chrome-extension")) return s;
        bool space = s.Any(char.IsWhiteSpace); string head = s.Split('/', '?', '#')[0]; string name = head.Split(':')[0]; int port; bool ported = head.Contains(":") && int.TryParse(head.Substring(head.LastIndexOf(':') + 1), out port);
        System.Net.IPAddress ip; if (!space && name != "" && (name == "localhost" || name.EndsWith(".localhost") || System.Net.IPAddress.TryParse(name, out ip) && name.Count(c => c == '.') == 3)) return "http://" + s;
        if (!space && !s.Contains("@") && (ported || name.Contains(".") && !name.StartsWith(".") && !name.EndsWith(".") && name.Split('.').Last().Length >= 2 && name.Split('.').Last().All(char.IsLetter) && Uri.CheckHostName(name) == UriHostNameType.Dns)) return "https://" + s;
        return search.Replace("%s", Uri.EscapeDataString(s));
    }
    static readonly string[] junk = { "fbclid", "gclid", "dclid", "msclkid", "igshid", "igsh", "mc_eid", "mc_cid", "yclid", "_hsenc", "_hsmi", "vero_id", "wickedid", "ttclid", "twclid", "li_fat_id", "srsltid", "si" };
    // the same link without the parts that only follow people around ("si" only on YouTube and Spotify)
    public static string Clean(string url) { int q = url.IndexOf('?'); if (q < 0) return url; int h = url.IndexOf('#', q); string tail = h < 0 ? "" : url.Substring(h), body = h < 0 ? url.Substring(q + 1) : url.Substring(q + 1, h - q - 1), host = Host(url); var keep = body.Split('&').Where(p => { string k = p.Split('=')[0].ToLowerInvariant(); return !(k.StartsWith("utm_") || junk.Contains(k) && (k != "si" || host.EndsWith("youtube.com") || host == "youtu.be" || host.EndsWith("spotify.com"))); }).ToArray(); return url.Substring(0, q) + (keep.Length > 0 ? "?" + string.Join("&", keep) : "") + tail; }
}

static class Store
{
    static readonly string stateFile = Path.Combine(Base.Data, "state.json"), setFile = Path.Combine(Base.Data, "settings.json"), markFile = Path.Combine(Base.Data, "bookmarks.json");
    public static List<Mode> Modes = new List<Mode>(); public static Mode Now; public static Dictionary<string, object> Win = new Dictionary<string, object>(); public static readonly List<Dictionary<string, object>> Closed = new List<Dictionary<string, object>>();
    static Dictionary<string, object> set = new Dictionary<string, object>(); static Dictionary<string, object> marks; static Sql db; static bool dirty; static System.Windows.Forms.Timer timer;
    public static bool Fresh;

    // every setting and its value from the start
    public static readonly Dictionary<string, object> Defaults = Base.Map(
        "theme", "auto", "accent", "family", "tabs", "top", "bar", "auto", "search", "https://www.google.com/search?q=%s", "suggest", true, "start", "back",
        "nap", 3, "sleep", 45, "tidy", 0, "keepForms", true, "downloads", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), "askWhere", false, "fast", true, "fastFrom", 8,
        "keys", true, "keysAsk", true, "ai", false, "aiLocal", false, "aiPictures", false, "extSeen", 0, "notes", true, "https", true, "side", "today", "sideOpen", false, "sideWide", 392, "showKladds", true, "hideSites", new object[0], "note", "", "oneColour", false, "kladdsMode", "work", "welcomed", false, "tools", new object[] { "today", "ask", "later", "notes", "spotify", "discord" }, "own", new object[0], "history", 180, "zoom", new Dictionary<string, object>(), "quiet", true, "ext", new Dictionary<string, object>());

    public static object S(string k) { object v; return set.TryGetValue(k, out v) ? v : Defaults.TryGetValue(k, out v) ? v : null; }
    public static bool On(string k) { return S(k) is bool && (bool)S(k); }
    public static double N(string k) { return Base.Num(Base.Map("v", S(k)), "v"); }
    public static string T(string k) { return Convert.ToString(S(k)); }
    public static void Set(string k, object v) { if (!Defaults.ContainsKey(k)) throw new Exception("There is no setting called " + k + "."); set[k] = v; Base.Save(setFile, Base.Json(set)); }
    public static Dictionary<string, object> All() { var m = new Dictionary<string, object>(Defaults); foreach (var p in set) m[p.Key] = p.Value; return m; }

    public static void Open()
    {
        Directory.CreateDirectory(Base.Data); set = Base.Load(setFile) as Dictionary<string, object> ?? set; var s = Base.Load(stateFile); Fresh = s == null;
        foreach (var m in Base.List(s, "modes")) { var x = Mode.In(m); if (x.id != null && Modes.All(o => o.id != x.id)) Modes.Add(x); }
        if (Modes.Count == 0) { Modes.Add(new Mode { id = "work", name = "Work", icon = "brief", hue = 158 }); Modes.Add(new Mode { id = "personal", name = "Personal", icon = "home", hue = 50 }); Modes.Add(new Mode { id = "dev", name = "Develop", icon = "code", hue = 262 }); }
        Win = Base.Get(s, "win") as Dictionary<string, object> ?? Win; Closed.AddRange(Base.List(s, "closed").OfType<Dictionary<string, object>>().Take(50)); string now = Base.Str(s, "mode"); Now = Modes.FirstOrDefault(m => m.id == now) ?? Modes[0];
        marks = Base.Load(markFile) as Dictionary<string, object> ?? Base.Map("bar", new object[0], "other", new object[0]);
        db = new Sql(Path.Combine(Base.Data, "history.db"), false); db.Run("create table if not exists seen(url text primary key,title text,host text,n int,typed int,last int)"); db.Run("create index if not exists seen_last on seen(last)"); db.Run("create index if not exists seen_host on seen(host)"); db.Run("create table if not exists icon(host text primary key,data text,last int)");
        db.Run("delete from seen where last<?", Base.Now() - (long)N("history") * 86400000L);
        timer = new System.Windows.Forms.Timer { Interval = 1500 }; timer.Tick += delegate { if (dirty) Flush(); };
    }
    // told on every change, written at most every 1.5 seconds, and at the end; the timer only runs while there is something to write
    public static void Touch() { dirty = true; if (!timer.Enabled) timer.Start(); }
    public static void Flush() { timer.Stop(); if (!dirty) return; dirty = false; try { Base.Save(stateFile, Base.Json(Base.Map("mode", Now.id, "win", Win, "closed", Closed.Take(50).ToArray(), "modes", Modes.Select(m => m.Out()).ToArray()))); } catch (Exception x) { Base.Log("state " + x.Message); dirty = true; } }

    // history
    public static void Visit(string url, string title, bool typed) { if (Links.Host(url) == "" || url.Length > 4000) return; db.Run("insert into seen values(?,?,?,1,?,?) on conflict(url) do update set title=case when excluded.title<>'' then excluded.title else title end,n=n+1,typed=typed+excluded.typed,last=excluded.last", url, title ?? "", Links.Host(url), typed ? 1 : 0, Base.Now()); }
    public static void Titled(string url, string title) { if (!string.IsNullOrEmpty(title)) db.Run("update seen set title=? where url=?", title, url); }
    public static object[] History(string q, int from, int count) { string l = "%" + Like(q) + "%"; return db.Run("select url,title,n,last from seen where url like ? escape '\\' or title like ? escape '\\' order by last desc limit ? offset ?", l, l, count, from).Select(r => (object)Base.Map("url", r[0], "title", r[1], "n", r[2], "at", r[3])).ToArray(); }
    static string Like(string q) { return (q ?? "").Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_"); }
    public static void Forget(string url, long since, string host) { if (url != null) db.Run("delete from seen where url=?", url); else if (host != null) db.Run("delete from seen where host=?", host); else db.Run("delete from seen where last>=?", since); }
    public static int AddHistory(IEnumerable<Dictionary<string, object>> list) { int n = 0; db.Run("begin"); try { foreach (var h in list) { string u = Base.Str(h, "url"); if (Links.Host(u) == "") continue; db.Run("insert into seen values(?,?,?,?,0,?) on conflict(url) do update set n=max(n,excluded.n),last=max(last,excluded.last)", u, Base.Str(h, "title") ?? "", Links.Host(u), (long)Math.Max(1, Base.Num(h, "count")), (long)Base.Num(h, "last")); n++; } } finally { db.Run("commit"); } return n; }
    // what was meant: every word must be there; the start of the address counts most, then how often and how lately
    public static object[] Guess(string q, int count)
    {
        var words = (q ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(6).ToArray(); if (words.Length == 0) return db.Run("select host,max(title),sum(n),max(last) from seen where last>? group by host order by sum(n) desc limit ?", Base.Now() - 30L * 86400000, count).Select(r => (object)Base.Map("url", "https://" + r[0], "title", r[0], "n", r[2])).ToArray();
        var a = new List<object>(); foreach (var w in words) { string l = "%" + Like(w) + "%"; a.Add(l); a.Add(l); } a.Add(words[0].Length == 0 ? "" : Like(words[0]) + "%"); a.Add(Base.Now()); a.Add(count);
        return db.Run("select url,title,n,last from seen where " + string.Join(" and ", words.Select(w => "(url like ? escape '\\' or title like ? escape '\\')")) + " order by (case when host like ? escape '\\' then 40 else 0 end)+min(n,20)+typed*4-(?-last)/86400000.0-length(url)/40.0 desc limit ?", a.ToArray()).Select(r => (object)Base.Map("url", r[0], "title", r[1], "n", r[2], "at", r[3])).ToArray();
    }

    // site icons, by host
    public static string Icon(string host) { if (string.IsNullOrEmpty(host)) return null; var r = db.Run("select data from icon where host=?", host); return r.Count > 0 ? (string)r[0][0] : null; }
    public static void Icon(string host, string data) { if (!string.IsNullOrEmpty(host) && data.Length < 60000) db.Run("insert into icon values(?,?,?) on conflict(host) do update set data=excluded.data,last=excluded.last", host, data, Base.Now()); }

    // bookmarks: two trees of {id,title,url} and {id,title,items}
    public static Dictionary<string, object> Marks { get { return marks; } }
    public static void SaveMarks() { Base.Save(markFile, Base.Json(marks)); }
    static List<object> Items(object folder) { var m = folder as Dictionary<string, object>; var l = new List<object>(Base.List(m, "items")); return l; }
    public static object[] Flat() { var o = new List<object>(); Action<object[], string> walk = null; walk = (l, where) => { foreach (var x in l) if (Base.Get(x, "items") != null) walk(Base.List(x, "items"), Base.Str(x, "title")); else o.Add(Base.Map("id", Base.Str(x, "id"), "title", Base.Str(x, "title"), "url", Base.Str(x, "url"), "in", where)); }; walk(Base.List(marks, "bar"), "Bar"); walk(Base.List(marks, "other"), "Other"); return o.ToArray(); }
    public static string MarkOf(string url) { foreach (var m in Flat()) if (Base.Str(m, "url") == url) return Base.Str(m, "id"); return null; }
    // changes one place in the tree by rebuilding it: f gets the item and gives back what stands there, or null
    public static void Walk(Func<object, object> f) { Func<object[], object[]> go = null; go = l => l.Select(x => { var y = f(x); var m = y as Dictionary<string, object>; if (m != null && m.ContainsKey("items")) m["items"] = go(Base.List(m, "items")); return y; }).Where(x => x != null).ToArray(); foreach (var k in new[] { "bar", "other" }) marks[k] = go(Base.List(marks, k)); }
    public static string Mark(string url, string title, string folder) { string id = Base.Id(); var it = Base.Map("id", id, "title", title, "url", url); Put(it, folder, -1); return id; }
    public static void Put(Dictionary<string, object> it, string folder, int at) { if (!it.ContainsKey("id")) it["id"] = Base.Id(); if (folder == "bar" || folder == "other") { var l = Base.List(marks, folder).ToList(); l.Insert(at < 0 || at > l.Count ? l.Count : at, it); marks[folder] = l.ToArray(); } else { bool done = false; Walk(x => { if (Base.Str(x, "id") == folder && Base.Get(x, "items") != null) { var l = Items(x); l.Insert(at < 0 || at > l.Count ? l.Count : at, it); ((Dictionary<string, object>)x)["items"] = l.ToArray(); done = true; } return x; }); if (!done) { Put(it, "bar", at); return; } } SaveMarks(); }
    public static object Unmark(string id) { object gone = null; Walk(x => { if (Base.Str(x, "id") == id) { gone = x; return null; } return x; }); SaveMarks(); return gone; }
}
