// Made-up profiles in a folder of its own; no real browser is looked at.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

static class ImportTest
{
    static int ok; static string dir;
    static void Is(bool good, string what) { if (!good) throw new Exception("FAILED: " + what); ok++; }
    static void Eq(object a, object b, string what) { if (!Equals(a, b)) throw new Exception("FAILED: " + what + ": got <" + a + "> want <" + b + ">"); ok++; }
    static void No(string part, Action a, string what) { try { a(); } catch (Exception x) { if (!x.Message.Contains(part)) throw new Exception("FAILED: " + what + ": wrong message: " + x); ok++; return; } throw new Exception("FAILED: " + what + ": was let through"); }
    static string Put(string path, string text) { path = Path.Combine(dir, path); Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, text, new UTF8Encoding(false)); return path; }
    // a tree in one line: title=url, folder(…)
    static string Flat(IEnumerable<object> items) { return string.Join(",", items.Select(i => Base.Get(i, "items") == null ? Base.Str(i, "title") + "=" + Base.Str(i, "url") : Base.Str(i, "title") + "(" + Flat(Base.List(i, "items")) + ")")); }
    static string Flat(Dictionary<string, object> t) { return Flat(Base.List(t, "bar")) + " | " + Flat(Base.List(t, "other")); }

    static int Main()
    {
        dir = Path.Combine(Base.Data, "import" + Base.Id()); Import.Local = Path.Combine(dir, "L"); Import.Roaming = Path.Combine(dir, "R"); Import.Temp = Path.Combine(dir, "T"); Directory.CreateDirectory(Import.Temp);
        try { Eq(Import.Found().Count, 0, "an empty PC"); Chrome(); Fox(); Tabs(); File_(); Eq(Directory.GetFileSystemEntries(Import.Temp).Length, 0, "no copy is left behind"); Console.WriteLine("ok " + ok); return 0; }
        catch (Exception x) { Console.WriteLine(x); return 1; }
        finally { Directory.Delete(dir, true); }
    }

    const string Home = @"L\Google\Chrome\User Data\";
    static void Chrome()
    {
        Put(Home + "Local State", "{\"profile\":{\"info_cache\":{\"Default\":{\"name\":\"Work\",\"profile_highlight_color\":-14737376},\"Profile 2\":{\"name\":\"Person 2\",\"is_using_default_name\":true,\"gaia_given_name\":\"Ada\",\"user_name\":\"ada@x.test\"},\"Profile 9\":{\"name\":\"gone\"}}}}");
        foreach (var p in new[] { "Default", "Profile 2", "System Profile" }) Put(Home + p + "\\Preferences", "{}"); Put(@"R\Opera Software\Opera Stable\Preferences", "{}"); Put(@"L\Packages\TheBrowserCompany.Arc_x1\LocalCache\Local\Arc\User Data\Default\Preferences", "{}"); Put(@"L\BraveSoftware\Brave-Browser\User Data\Default\Preferences", "{}"); Put(@"L\BraveSoftware\Brave-Browser\User Data\Local State", "{broken");
        var f = Import.Found(); Eq(string.Join(" ", f.Select(x => Base.Str(x, "id") + ":" + Base.Str(x, "name") + Base.Str(x, "colour"))), "Chrome/Default:Work#1f2020 Chrome/Profile 2:Ada Brave/Default:Default Opera/Default:Default Arc/Default:Default", "who is there"); Is(!Base.Json(f).Contains("ada@"), "no mail address goes out"); Eq(Base.Yes(f[0], "history"), false, "nothing to read yet");

        Put(Home + "Default\\Bookmarks", "{\"roots\":{\"bookmark_bar\":{\"children\":[{\"type\":\"url\",\"name\":\"A \\u00e4\",\"url\":\"https://a.test/\"},{\"type\":\"folder\",\"name\":\"F\",\"children\":[{\"type\":\"url\",\"name\":\"\",\"url\":\"https://b.test/\"},{\"type\":\"folder\",\"name\":\"empty\",\"children\":[]}]}]},\"other\":{\"children\":[{\"type\":\"url\",\"name\":\"O\",\"url\":\"https://o.test/\"}]},\"synced\":{\"name\":\"Mobile bookmarks\",\"children\":[{\"type\":\"url\",\"name\":\"M\",\"url\":\"https://m.test/\"}]},\"trash\":{\"children\":[{\"type\":\"url\",\"name\":\"T\",\"url\":\"https://t.test/\"}]}}}");
        Put(Home + "Default\\AccountBookmarks", "{\"roots\":{\"bookmark_bar\":{\"children\":[{\"type\":\"url\",\"name\":\"Acc\",\"url\":\"https://acc.test/\"}]}}}");
        Eq(Flat(Import.Bookmarks("Chrome/Default")), "A ä=https://a.test/,F(https://b.test/=https://b.test/,empty()),Acc=https://acc.test/ | O=https://o.test/,Mobile bookmarks(M=https://m.test/)", "bookmarks, both files, no trash");
        Put(@"R\Opera Software\Opera Stable\Bookmarks", "{\"roots\":{\"bookmark_bar\":{\"children\":[]},\"custom_root\":{\"speedDial\":{\"name\":\"Speed Dial\",\"children\":[{\"name\":\"S\",\"url\":\"https://s.test/\"}]},\"trash\":{\"children\":[{\"name\":\"T\",\"url\":\"https://t.test/\"}]}}}}"); Eq(Flat(Import.Bookmarks("Opera/Default")), " | Speed Dial(S=https://s.test/)", "Opera's own corner");
        Put(@"L\BraveSoftware\Brave-Browser\User Data\Default\Bookmarks", "{no"); No("cannot be read", delegate { Import.Bookmarks("Brave/Default"); }, "broken bookmarks"); No("not there", delegate { Import.Bookmarks("Chrome/../../x"); }, "an id is no path"); No("nothing to bring", delegate { Import.History("Brave/Default", 0); }, "no history file");

        // the owner still has it open and the rows are only in the -wal file, as in a running browser
        string db = Path.Combine(dir, Home + "Default\\History"); long now = Base.Now(), base_ = 11644473600000; using (var q = new Sql(db, false))
        {
            q.Run("create table urls(id integer primary key,url text,title text,visit_count integer,typed_count integer,last_visit_time integer,hidden integer)"); q.Run("pragma wal_autocheckpoint=0");
            Action<string, string, int, long, int> add = (u, t, n, at, hid) => q.Run("insert into urls(url,title,visit_count,last_visit_time,hidden) values(?,?,?,?,?)", u, t, n, (at + base_) * 1000, hid);
            add("https://new.test/å", "New", 7, now - 1000, 0); add("https://old.test/", null, 1, now - 40L * 86400000, 0); add("https://hidden.test/", "H", 1, now, 1); add("chrome://settings/", "S", 1, now, 0); q.Run("insert into urls(url,title,visit_count,last_visit_time,hidden) values('https://never.test/','N',0,0,0)");
            var size = new FileInfo(db + "-wal").Length; Is(size > 0, "rows wait in the -wal file"); var h = Import.History("Chrome/Default", 30); Eq(h.Count, 1, "last 30 days"); Eq(Base.Str(h[0], "url") + Base.Str(h[0], "title") + Base.Str(h[0], "count"), "https://new.test/åNew7", "the row"); Eq(Base.Get(h[0], "last"), now - 1000, "its time in Unix ms");
            h = Import.History("Chrome/Default", 0); Eq(string.Join(" ", h.Select(x => Base.Str(x, "url"))), "https://new.test/å https://old.test/", "all, newest first"); Eq(Base.Str(h[1], "title"), "", "no title"); Eq(new FileInfo(db + "-wal").Length, size, "the original is untouched");
        }
        Put(Home + "Profile 2\\History", new string('x', 5000)); No("Close it", delegate { Import.History("Chrome/Profile 2", 0); }, "a file that is no database"); Eq(Base.Yes(Import.Found()[0], "history"), true, "now there is something to read");
        using (new FileStream(db, FileMode.Open, FileAccess.Read, FileShare.None)) No("Close it", delegate { Import.History("Chrome/Default", 0); }, "locked by its owner");
        string stale = Path.Combine(Import.Temp, "kladds-import-old"), young = Path.Combine(Import.Temp, "kladds-import-young"); Directory.CreateDirectory(stale); Directory.SetCreationTimeUtc(stale, DateTime.UtcNow.AddHours(-2)); Directory.CreateDirectory(young); Import.History("Chrome/Default", 0); Is(!Directory.Exists(stale), "a copy left by a power cut goes"); Is(Directory.Exists(young), "one in use stays"); Directory.Delete(young);
    }

    static void Fox()
    {
        Put(@"R\Mozilla\Firefox\profiles.ini", "[Install1]\r\nDefault=Profiles/a.default\r\n\r\n[Profile1]\r\nName=empty\r\nIsRelative=1\r\nPath=Profiles/none\r\n\r\n[Profile0]\r\nName=main\r\nIsRelative=1\r\nPath=Profiles/a.default\r\n\r\n[General]\r\nVersion=2\r\n"); Put(@"R\zen\profiles.ini", "[Profile0]\nName=z\nIsRelative=0\nPath=" + Path.Combine(dir, "elsewhere") + "\n"); Put(@"elsewhere\places.sqlite", "");
        long now = Base.Now(); using (var q = new Sql(Path.Combine(dir, @"R\Mozilla\Firefox\Profiles\a.default\places.sqlite"), false))
        {
            q.Run("create table moz_places(id integer primary key,url text,title text,visit_count integer,hidden integer,last_visit_date integer)"); q.Run("create table moz_bookmarks(id integer primary key,type integer,fk integer,parent integer,position integer,title text,guid text)");
            q.Run("insert into moz_places values(1,'https://one.test/','One',3,0,?),(2,'https://two.test/','Two',0,0,null),(3,'place:sort=8','Most',1,0,?),(4,'https://frame.test/','x',1,1,?)", now * 1000, now * 1000, now * 1000);
            q.Run("insert into moz_bookmarks values(1,2,null,0,0,'','root________'),(2,2,null,1,0,'menu','menu________'),(3,2,null,1,1,'toolbar','toolbar_____'),(4,2,null,1,2,'tags','tags________'),(5,2,null,1,3,'unfiled','unfiled_____'),(10,1,2,3,1,'second','g1'),(11,1,1,3,0,'first','g2'),(12,2,null,2,0,'Box','g3'),(13,1,1,12,0,null,'g4'),(14,3,null,2,1,null,'g5'),(15,1,3,3,2,'Most visited','g6'),(16,1,1,4,0,'tagged','g7'),(17,1,2,5,0,'loose','g8'),(18,2,null,12,1,'loop','g9'),(19,2,null,19,0,'self','g10')");
        }
        Eq(string.Join(" ", Import.Found().Where(x => Base.Str(x, "browser") == "Firefox" || Base.Str(x, "browser") == "Zen").Select(x => Base.Str(x, "id") + ":" + Base.Str(x, "name"))), "Firefox/a.default:main Zen/elsewhere:z", "Firefox and Zen");
        Eq(Flat(Import.Bookmarks("Firefox/a.default")), "first=https://one.test/,second=https://two.test/ | Box(https://one.test/=https://one.test/,loop()),loose=https://two.test/", "in order, without tags and queries");
        var h = Import.History("Firefox/a.default", 1); Eq(h.Count, 1, "visited ones only"); Eq(Base.Get(h[0], "last"), now, "time"); Is(Base.Str(Import.Tabs("Firefox/a.default"), "why").Contains("Firefox"), "tabs: says why not");
    }

    static byte[] I(params int[] v) { return v.SelectMany(BitConverter.GetBytes).ToArray(); }
    static byte[] S(string s, bool wide) { var b = (wide ? Encoding.Unicode : Encoding.UTF8).GetBytes(s); return I(wide ? s.Length : b.Length).Concat(b).Concat(new byte[(4 - b.Length % 4) % 4]).ToArray(); }
    static byte[] C(int kind, byte[] body) { return BitConverter.GetBytes((ushort)(body.Length + 1)).Concat(new[] { (byte)kind }).Concat(body).ToArray(); }
    static byte[] Nav(int tab, int at, string url, string title) { var b = I(tab, at).Concat(S(url, false)).Concat(S(title, true)).Concat(new byte[20]).ToArray(); return C(6, I(b.Length).Concat(b).ToArray()); }
    static void Tabs()
    {
        // the order and sizes are those of a file Chrome 159 wrote
        var log = new[] { C(9, I(1, 0)), C(12, I(10, 0)), C(2, I(10, 1)), C(0, I(1, 10)), C(7, I(10, 0)), Nav(10, 0, "https://a.test/1", ""), Nav(10, 0, "https://a.test/1", "Ä 1"), Nav(10, 1, "https://a.test/2", "two"), C(7, I(10, 1)),
            C(0, I(1, 11)), C(2, I(11, 0)), C(12, I(11, 1)), Nav(11, 0, "https://pin.test/", "P"), C(255, new byte[0]), C(0, I(1, 12)), Nav(12, 0, "https://closed.test/", "x"), C(16, I(12, 0, 0, 0)), C(0, I(2, 13)), Nav(13, 0, "https://window.test/", "x"), C(17, I(2, 0, 0, 0)),
            C(0, I(1, 14)), C(2, I(14, 5)), Nav(14, 0, "chrome://newtab/", "New"), C(0, I(3, 15)), Nav(15, 0, "https://p0.test/", ""), Nav(15, 1, "https://p1.test/", ""), Nav(15, 2, "https://p2.test/", ""), C(7, I(15, 2)), C(24, I(15, 0, 1)) }.SelectMany(x => x).ToArray();
        var file = Encoding.ASCII.GetBytes("SNSS").Concat(I(3)).Concat(log).ToArray(); Func<List<object>, string> flat = t => string.Join(" ", t.Select(x => Base.Str(x, "url") + "," + Base.Str(x, "title") + "," + Base.Yes(x, "pin") + "," + Base.Str(x, "window"))); const string want = "https://pin.test/,P,True,1 https://a.test/2,two,False,1 https://p2.test/,,False,3";
        Eq(flat(Import.Replay(file)), want, "played back"); Eq(flat(Import.Replay(file.Concat(new byte[] { 200, 0, 6, 1, 2 }).ToArray())), want, "a cut-off end is ignored"); for (int n = 0; n < file.Length; n++) Import.Replay(file.Take(n).ToArray()); ok++;
        var rnd = new Random(3); for (int n = 0; n < 3000; n++) { var c = (byte[])file.Clone(); c[8 + rnd.Next(c.Length - 8)] = (byte)rnd.Next(256); Import.Replay(c); } ok++; // damaged ones never throw
        string d = Path.Combine(dir, Home + "Default\\Sessions"); Eq(Base.Str(Import.Tabs("Chrome/Default"), "why"), "Chrome has no open tabs saved.", "none saved"); Directory.CreateDirectory(d); File.WriteAllBytes(d + "\\Session_100", Encoding.ASCII.GetBytes("SNSS").Concat(I(3)).ToArray()); File.WriteAllBytes(d + "\\Session_200", file); File.WriteAllBytes(d + "\\Tabs_300", new byte[9]);
        Eq(flat((List<object>)Import.Tabs("Chrome/Default")["tabs"]), want, "the newest file"); using (new FileStream(d + "\\Session_200", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { var t = Import.Tabs("Chrome/Default"); Eq(t["tabs"], null, "open: not an older list"); Is(Base.Str(t, "why").Contains("Close it"), "and says so"); }
        file[4] = 5; File.WriteAllBytes(d + "\\Session_201", file); var l = Import.Tabs("Chrome/Default"); Eq(l["tabs"], null, "encrypted"); Is(Base.Str(l, "why").Contains("locks"), "and says so");
    }

    static void File_()
    {
        string text = "<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<TITLE>Bookmarks</TITLE><H1>Bookmarks</H1>\n<DL><p>\n <DT><H3 ADD_DATE=\"1\" PERSONAL_TOOLBAR_FOLDER=\"true\">Bookmarks bar</H3>\n <DL><p>\n  <DT><A HREF=\"https://a.test/?x=1&amp;y=2\" ICON=\"data:image/png;base64,AA>A=\">A &lt;b&gt; &amp; &#39;c&#39;</A>\n  <DT><H3>In</H3>\n  <DL><p>\n   <DT><a href='https://b.test/'>B\n b</a>\n  </DL><p>\n </DL><p>\n <DT><H3>Out</H3>\n <DL><p>\n </DL><p>\n <DT><A HREF=\"place:x\">q</A><DT><A HREF=\"https://o.test/\"></A>\n <DT><H3 UNFILED_BOOKMARKS_FOLDER=\"true\">Other Bookmarks</H3><DL><p><DT><A HREF=\"https://u.test/\">U</A></DL><p></DL>";
        const string want = "A <b> & 'c'=https://a.test/?x=1&y=2,In(B b=https://b.test/) | Out(),https://o.test/=https://o.test/,U=https://u.test/"; var t = Import.Html(text); Eq(Flat(t), want, "read"); Eq(Flat(Import.Html(Import.ToHtml(t))), want, "written and read again"); Eq(Flat(Import.Html(Import.ToHtml(Base.Parse(Base.Json(t))))), want, "from JSON too");
        var bad = Base.Map("bar", new object[] { Base.Map("title", "</A><script>\"", "url", "https://x.test/\"><script>") }, "other", null); string html = Import.ToHtml(bad); Is(!html.Contains("<script>"), "nothing slips out of a title or address"); Eq(Flat(Import.Html(html)), "</A><script>\"=https://x.test/\"><script> | ", "and it comes back whole");
        No("not a bookmarks file", delegate { Import.Html("<html><p>hello</p></html>"); }, "another page"); Eq(Flat(Import.Html("<!DOCTYPE NETSCAPE-Bookmark-file-1>")), " | ", "an empty one");
        string deep = string.Concat(Enumerable.Range(0, 5000).Select(i => "<DT><H3>d</H3><DL><p>")) + "<DT><A HREF=\"https://deep.test/\">x</A>"; var d = Import.Html(deep); Is(Base.Json(d).Contains("deep.test"), "5000 folders deep: kept, and still goes out as JSON"); foreach (var odd in new[] { new string('<', 200000), string.Concat(Enumerable.Repeat("<a href=\"", 20000)) }) { var w = System.Diagnostics.Stopwatch.StartNew(); No("not a bookmarks file", delegate { Import.Html(odd); }, "nonsense"); Is(w.ElapsedMilliseconds < 5000, "and quickly"); }
        string f = Put("b.html", text); Eq(Flat((Dictionary<string, object>)Import.Call("html", Base.Map("file", f))), want, "Call");
    }
}
