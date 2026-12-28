// Between the shell page and everything else: serves its files out of the program itself, tells it what changed, does what it asks for.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

static class Shell
{
    public const string Root = "https://kladds.browser/"; static bool ready; static readonly Dictionary<string, string> scripts = new Dictionary<string, string>();
    static readonly Dictionary<string, string> types = new Dictionary<string, string> { { ".html", "text/html; charset=utf-8" }, { ".css", "text/css; charset=utf-8" }, { ".js", "text/javascript; charset=utf-8" }, { ".svg", "image/svg+xml" }, { ".woff2", "font/woff2" }, { ".png", "image/png" } };
    const string Rules = "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nContent-Type: ";
    public static string Script(string name) { string s; if (!scripts.TryGetValue(name, out s)) scripts[name] = s = Base.Text(name) ?? ""; return s; }
    public static void Serve(CoreWebView2WebResourceRequestedEventArgs e)
    {
        var env = Engine.Env().Result; string u = e.Request.Uri, name = u.StartsWith(Root) ? u.Substring(Root.Length).Split('?', '#')[0] : null, type; byte[] b = null; if (name != null && types.TryGetValue(Path.GetExtension(name), out type)) { b = Base.Bytes(name); if (b != null) { e.Response = env.CreateWebResourceResponse(new MemoryStream(b), 200, "OK", Rules + type); return; } } e.Response = env.CreateWebResourceResponse(new MemoryStream(), 404, "Not here", Rules + "text/plain");
    }
    static void Post(object o) { var w = Window.Main == null ? null : Window.Main.web; if (w != null) try { w.PostWebMessageAsJson(Base.Json(o)); } catch (Exception x) { Base.Log("post " + x.GetType().Name); } }
    public static void Tell(string name, object d) { if (ready) Post(new { on = name, d }); }
    public static void State() { if (ready) Post(new { on = "state", d = Now() }); }
    public static void Said(Page from, string json) { var m = Base.Parse(json); object id = Base.Get(m, "id"); string what = Base.Str(m, "what"); object d = Base.Get(m, "d"); Engine.Later(async () => { object r; string bad = null; try { r = await Do(what, d); } catch (Exception x) { r = null; bad = x.Message; Base.Log("ask " + what + " " + x.GetType().Name); } if (id != null) Post(bad == null ? (object)new { re = id, ok = r } : new { re = id, error = bad }); }); }

    static object Card(Tab t, Mode m) { Page p; Engine.Pages.TryGetValue(t.id, out p); string docked = t.dock == null ? null : Docked.Name(t); return new { t.id, t.url, title = t.title == "" ? t.host : t.title, t.host, t.pin, t.keep, t.group, t.login, app = docked, on = t.dock != null ? Docked.Has(t.id) : p != null, state = p == null ? "asleep" : p.state, loading = p != null && p.loading, sound = p != null && p.Sound, muted = p != null && p.Muted, dirty = p != null && p.dirty, live = p != null && p.captured }; }
    static object About(string id) { var m = Engine.Current; var t = id == null ? null : m.Find(id); if (t == null) return null; Page p; Engine.Pages.TryGetValue(id, out p); return new { id, t.url, back = p != null ? p.CanBack : t.back.Count > 0, forward = p != null && p.web != null && p.web.CanGoForward, zoom = p == null ? 1 : p.zoom, mark = Store.MarkOf(t.url), error = p == null || !p.Ill ? null : p.error, popups = p == null ? 0 : p.popups, bad = p != null && p.certBad, holds = p == null ? null : p.Holds() }; }
    static object Now()
    {
        var m = Engine.Current; return new { mode = m.id, secret = m == Engine.Secret, modes = Store.Modes.Select(x => new { x.id, x.name, x.icon, x.hue, x.route, tabs = x.tabs.Count, later = x.later.Count, awake = x.tabs.Count(t => Engine.Pages.ContainsKey(t.id)) }), tabs = m.tabs.Select(t => Card(t, m)), m.active, m.split, focus = Window.Main.Focus2 ?? m.active, m.groups, page = About(m.active), other = About(m.split), later = m.later.Take(6).ToArray(), laterN = Store.Modes.Sum(x => x.later.Count), closed = Store.Closed.Count };
    }
    static Page P(object d) { Page p; string id = Base.Str(d, "id") ?? Window.Main.Focus2 ?? Engine.Current.active ?? ""; return Engine.Pages.TryGetValue(id, out p) && p.web != null ? p : null; }
    static Page Need(object d) { var p = P(d); if (p == null) throw new Exception("There is no page open here."); return p; }
    static Mode M(object d) { string id = Base.Str(d, "mode"); return id == null ? Engine.Current : id == "secret" ? Engine.Secret : Store.Modes.FirstOrDefault(m => m.id == id) ?? Engine.Current; }
    static Tab T(object d) { string id = Base.Str(d, "id"); var m = Engine.ModeOf(id ?? ""); if (m == null) throw new Exception("That tab is gone."); return m.Find(id); }
    static object Changed() { Store.Touch(); State(); return null; }

    static async Task<object> Do(string what, object d)
    {
        var w = Window.Main; string id = Base.Str(d, "id"), url = Base.Str(d, "url"), to = Base.Str(d, "to"); int dot = what.IndexOf('.');
        if (dot > 0) { string area = what.Substring(0, dot), rest = what.Substring(dot + 1); switch (area) { case "keys": return await Task.Run(() => Keys.Call(rest, d)); case "pilot": return Pilot.Call(rest, d); case "import": return await Task.Run(() => Import.Call(rest, d)); case "docks": return Docks.Call(rest, d); case "kdown": return await KDown.Ask(rest, d); case "set": Store.Set(rest, Base.Get(d, "to")); if (rest == "theme") Theme.Push(); if (rest == "ai" || rest == "aiLocal") Pilot.Call("start", null); return null; } }
        switch (what)
        {
            case "hello": ready = true; Engine.Later(async () => { await Task.Delay(900); Asks.Again(); }); w.ready = false; Engine.Enter(Engine.Current); return new { version = Base.Version, trial = Base.Trial, state = Now(), set = Store.All(), dark = Theme.Dark, shared = Theme.Shared(), marks = Store.Marks, ext = Extensions.List(), clean = Extensions.CleanId, kdown = KDown.Here, today = Family.Today(), downloads = Downloads.Show(), max = w.WindowState == FormWindowState.Maximized, front = w.Front, fresh = Store.Fresh };
            case "place": w.Place(d); return null;
            case "pop": return w.ShowPop(Base.Str(d, "name"), d);
            case "unpop": w.Unpop(Base.Str(d, "name"), "done"); return null;
            case "win": if (to == "min") w.WindowState = FormWindowState.Minimized; else if (to == "max") w.WindowState = w.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; else if (to == "full") w.WholeScreen(); else if (to == "close") { w.Shut = Base.Yes(d, "sure"); w.Close(); } return null;
            case "focus": w.FocusPage(); return null;
            case "answer": Asks.Answer(id, to); return null;
            case "noted": Asks.Noted(id, to); return null;
            case "icons": return Base.List(d, "hosts").Take(300).Select(h => new { host = h, data = Store.Icon(Convert.ToString(h)) }).Where(x => x.data != null).ToArray();
            // tabs
            case "new": return Engine.Add(url ?? Tab.Home, M(d), Base.Str(d, "after"), !Base.Yes(d, "quiet"), Base.Str(d, "login")).id;
            case "read": { string u = Links.Read(Base.Str(d, "text"), Store.T("search")); if (Base.Yes(d, "new")) return Engine.Add(u, Engine.Current, Engine.Current.active, true, null).id; Engine.Go(id ?? w.Focus2 ?? Engine.Current.active, u, true); return u; }
            case "select": Engine.Select(id); return null;
            case "close": Engine.Close(id, false); return null;
            case "closemany": foreach (var x in Base.List(d, "ids")) { var m = Engine.ModeOf(Convert.ToString(x)); if (m != null && !m.Find(Convert.ToString(x)).pin) Engine.Close(Convert.ToString(x), false); } return null;
            case "reopen": if (id != null) { int i = Store.Closed.FindIndex(c => Base.Str(Base.Get(c, "tab"), "id") == id); if (i > 0) { var c = Store.Closed[i]; Store.Closed.RemoveAt(i); Store.Closed.Insert(0, c); } } Engine.Reopen(); return null;
            case "closed": return Store.Closed.Take(25).Select(c => new { mode = Base.Str(c, "mode"), at = Base.Num(c, "at"), id = Base.Str(Base.Get(c, "tab"), "id"), title = Base.Str(Base.Get(c, "tab"), "title"), url = Base.Str(Base.Get(c, "tab"), "url") }).ToArray();
            case "tab": { var t = T(d); object v = Base.Get(d, "on"); bool on = v is bool && (bool)v; switch (to) { case "pin": t.pin = on; { var m = Engine.ModeOf(id); m.tabs.Remove(t); int n = m.tabs.Count(x => x.pin); m.tabs.Insert(n, t); } break; case "keep": t.keep = on; break; case "group": t.group = Base.Str(d, "group"); break; case "mute": { var p = Need(d); p.web.IsMuted = !p.web.IsMuted; } break; case "sleep": { var p = P(d); if (p != null && !p.Showing) await p.Sleep(); } break; } return Changed(); }
            case "move": { var t = T(d); var from = Engine.ModeOf(id); var m = M(d); int at = (int)Base.Num(d, "at"); if (from != m) { bool act = from.active == id || from.split == id; Page p; if (Engine.Pages.TryGetValue(id, out p)) { await p.Sleep(); if (Engine.Pages.ContainsKey(id)) p.End(); } from.tabs.Remove(t); if (from.split == id) from.split = null; if (from.active == id) { from.active = from.split; from.split = null; } t.group = null; if (Base.Get(d, "at") == null) at = m.tabs.Count; m.tabs.Insert(Math.Max(0, Math.Min(at, m.tabs.Count)), t); if (act && from == Engine.Current) Engine.Enter(from); return Changed(); } m.tabs.Remove(t); m.tabs.Insert(Math.Max(0, Math.Min(at, m.tabs.Count)), t); if (Base.Get(d, "group") != null) t.group = Base.Str(d, "group") == "" ? null : Base.Str(d, "group"); if (!t.pin && m.tabs.Skip(m.tabs.IndexOf(t) + 1).Any(x => x.pin)) t.pin = true; return Changed(); }
            case "login": { var t = T(d); Page p; string mode = Base.Str(d, "mode"); var m = Engine.ModeOf(id); t.login = mode == m.id ? null : mode; if (Engine.Pages.TryGetValue(id, out p)) p.End(); Engine.Wake(t, m); return Changed(); }
            case "split": { var m = Engine.Current; if (id == null && m.split == null) { var o = m.tabs.Where(x => x.id != m.active).OrderByDescending(x => x.at).FirstOrDefault(); id = o == null ? null : o.id; if (id == null) { var t = new Tab(); m.tabs.Add(t); id = t.id; } } if (id == null || id == m.split && Base.Get(d, "id") == null) { if (w.Focus2 == m.split) m.active = m.split; m.split = null; } else { if (id == m.active) { m.active = m.tabs.Where(x => x.id != id).OrderByDescending(x => x.at).Select(x => x.id).FirstOrDefault() ?? m.active; if (m.active == id) return null; } m.split = id; } w.Focus2 = m.split ?? m.active; Engine.Select(w.Focus2); return null; }
            case "later": Engine.ToLater(id ?? Engine.Current.active); return null;
            case "laterlist": return Store.Modes.Select(m => new { mode = m.id, items = m.later }).ToArray();
            case "lateropen": foreach (var m in Store.Modes) { var x = m.later.FirstOrDefault(l => Base.Str(l, "id") == id); if (x == null) continue; m.later.Remove(x); if (!Base.Yes(d, "drop")) Engine.Add(Base.Str(x, "url"), m, null, !Base.Yes(d, "quiet"), null); } return Changed();
            case "group": { var m = Engine.Current; if (id == null) { id = Base.Id(); m.groups.Add(Base.Map("id", id, "name", Base.Str(d, "name") ?? "", "hue", Base.Num(d, "hue"))); foreach (var x in Base.List(d, "ids")) { var t = m.Find(Convert.ToString(x)); if (t != null) t.group = id; } } else { var g = m.groups.FirstOrDefault(x => Base.Str(x, "id") == id); if (g == null) return null; if (Base.Yes(d, "drop")) { m.groups.Remove(g); foreach (var t in m.tabs.Where(t => t.group == id)) t.group = null; } else foreach (var k in new[] { "name", "hue", "shut" }) if (Base.Get(d, k) != null) g[k] = Base.Get(d, k); } Changed(); return id; }
            // modes
            case "mode": if (id == "secret") { if (Engine.Secret == null) Engine.Secret = new Mode { id = "secret", name = "Private", icon = "mask", hue = 300 }; Engine.Enter(Engine.Secret); } else Engine.Enter(Store.Modes.First(m => m.id == id)); return null;
            case "modeset": { var m = Store.Modes.FirstOrDefault(x => x.id == id); if (m == null) { m = new Mode { id = "m" + Base.Id(), name = "New", icon = "dot", hue = 210 }; Store.Modes.Add(m); } if (Base.Yes(d, "drop")) { if (Store.Modes.Count == 1) throw new Exception("One mode has to stay."); foreach (var t in m.tabs.ToArray()) { Page p; if (Engine.Pages.TryGetValue(t.id, out p)) p.End(); Docked.Let(t); } Store.Modes.Remove(m); if (Store.Now == m) Engine.Enter(Store.Modes[0]); return Changed(); } if (Base.Str(d, "name") != null) m.name = Base.Str(d, "name").Trim().Length == 0 ? m.name : Base.Str(d, "name").Trim(); if (Base.Str(d, "icon") != null) m.icon = Base.Str(d, "icon"); if (Base.Get(d, "hue") != null) m.hue = (int)Base.Num(d, "hue"); if (Base.Get(d, "route") != null) { string r = Base.Str(d, "route").Trim(); if (r != "" && !System.Text.RegularExpressions.Regex.IsMatch(r, @"^(https?|socks[45])://[A-Za-z0-9.\-\[\]:]+$")) throw new Exception("Write it like socks5://address:1080."); await Extensions.Route(Engine.Profile(m.id), r); m.route = r; } if (Base.Get(d, "at") != null) { Store.Modes.Remove(m); Store.Modes.Insert(Math.Max(0, Math.Min((int)Base.Num(d, "at"), Store.Modes.Count)), m); } Changed(); return m.id; }
            // the page
            case "back": { var p = P(d); if (p != null) p.Back(); else { var m = Engine.Current; var t = m.Find(id ?? w.Focus2 ?? m.active); if (t != null && t.back.Count > 0) { var b = t.back[t.back.Count - 1]; t.back.RemoveAt(t.back.Count - 1); t.Go(b[0]); Engine.Wake(t, m); w.Arrange(); State(); } } return null; }
            case "forward": { var p = P(d); if (p != null && p.web.CanGoForward) p.web.GoForward(); return null; }
            case "trail": { var p = P(d); var l = p == null ? new object[0] : Base.List(await p.Cdp("Page.getNavigationHistory", null), "entries"); return new { now = p == null ? 0 : Base.Num(await p.Cdp("Page.getNavigationHistory", null), "currentIndex"), list = l.Select(x => new { id = Base.Num(x, "id"), title = Base.Str(x, "title"), url = Base.Str(x, "url") }) }; }
            case "jump": await Need(d).Cdp("Page.navigateToHistoryEntry", new { entryId = (int)Base.Num(d, "entry") }); return null;
            case "reload": { var p = P(d); if (p == null) { var m = Engine.Current; var t = m.Find(w.Focus2 ?? m.active); if (t != null) Engine.Wake(t, m); return null; } p.error = null; if (Base.Yes(d, "hard")) await p.Cdp("Page.reload", new { ignoreCache = true }); else p.web.Reload(); return null; }
            case "stop": { var p = P(d); if (p != null) p.web.Stop(); return null; }
            case "plain": Engine.Plain.Add(Links.Host(url)); Engine.Go(Need(d).id, url, false); return null;
            case "zoom": { var p = Need(d); double z = Base.Num(d, "by") == 0 ? 1 : p.c.ZoomFactor * Base.Num(d, "by"); p.c.ZoomFactor = Math.Round(Math.Max(0.25, Math.Min(5, z)) * 20) / 20; Engine.Zoomed(p, p.c.ZoomFactor); return p.zoom; }
            case "find": return await Find(Need(d), d);
            case "print": Need(d).web.ShowPrintUI(CoreWebView2PrintDialogKind.Browser); return null;
            case "save": await Need(d).web.ShowSaveAsUIAsync(); return null;
            case "pdf": { var p = Need(d); string f = Path.Combine(Store.T("downloads"), Tidy(p.tab.title) + ".pdf"); bool ok = await p.web.PrintToPdfAsync(f); if (!ok) throw new Exception("The page could not be written."); return f; }
            case "shot": { var p = Need(d); bool all = Base.Yes(d, "all"); var o = Base.Map("format", "png", "captureBeyondViewport", all); if (all) { var z = Base.Get(await p.Cdp("Page.getLayoutMetrics", null), "cssContentSize"); o["clip"] = new { x = 0, y = 0, width = Base.Num(z, "width"), height = Math.Min(16000, Base.Num(z, "height")), scale = 1 }; } var b = Convert.FromBase64String(Base.Str(await p.Cdp("Page.captureScreenshot", o), "data")); string f = Path.Combine(Store.T("downloads"), Tidy(p.tab.title) + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".png"); File.WriteAllBytes(f, b); if (!Base.Trial) using (var m = new MemoryStream(b)) using (var g = System.Drawing.Image.FromStream(m)) Clipboard.SetImage(g); return Path.GetFileName(f); }
            case "dev": Need(d).web.OpenDevToolsWindow(); return null;
            case "tasks": Need(d).web.OpenTaskManagerWindow(); return null;
            case "tool": { var p = Need(d); if (to != null) await p.Run("self.kbMeasure||(" + Script("measure.js") + "\n,self.kbMeasure=1)"); return await p.Tell("tool", Base.Get(d, "jump") != null ? (object)new { jump = (int)Base.Num(d, "jump") } : new { name = to }); }
            case "words": { var p = Need(d); var x = await p.Tell("text", new { }); string t = p.tab.title + "\n" + p.Url + "\n\n" + (Base.Str(x, "picked") != "" ? Base.Str(x, "picked") : Base.Str(x, "text")); if (!Base.Trial) Clipboard.SetText(t); return new { words = t.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length }; }
            case "local": return await Local.Look();
            case "fill": { var p = Need(d); string at = p.Url; var k = Base.Str(d, "key") == null ? Base.Map("pass", Base.Str(d, "pass"), "fresh", true) : await Task.Run(() => Base.Parse(Base.Json(Keys.Call("fill", Base.Map("id", Base.Str(d, "key"), "url", at))))); if (p.Url != at) throw new Exception("The page changed."); return await p.Tell("fill", k); }
            case "peekable": return Links.Host(url) != "";
            case "allow": { var p = Need(d); p.allowed.Add(p.tab.host); p.popups = 0; if (url != null) Engine.Add(url, Engine.Current, p.id, true, p.tab.login); State(); return null; }
            case "permit": await Asks.SetPermission(Need(d), Base.Str(d, "kind"), to); return null;
            case "site": { var p = Need(d); var l = await p.web.CookieManager.GetCookiesAsync(p.Url); return new { cookies = l.Count, permissions = await Asks.Permissions(p), secure = p.Url.StartsWith("https"), bad = p.certBad, keys = p.secret ? 0 : Base.List(Base.Parse(Base.Json(Keys.Call("for", Base.Map("url", p.Url)))), "items").Length }; }
            case "cookies": { var p = Need(d); var l = await p.web.CookieManager.GetCookiesAsync(Base.Yes(d, "all") ? "" : p.Url); if (Base.Str(d, "drop") != null) { foreach (var c in l) if (c.Name == Base.Str(d, "drop") || Base.Str(d, "drop") == "*") p.web.CookieManager.DeleteCookie(c); return null; } return l.Select(c => new { name = c.Name, domain = c.Domain, until = c.IsSession ? null : (object)c.Expires.ToString("yyyy-MM-dd"), http = c.IsHttpOnly, size = c.Value.Length }).ToArray(); }
            case "forgetsite": { var p = Need(d); await p.Cdp("Storage.clearDataForOrigin", new { origin = new Uri(p.Url).GetLeftPart(UriPartial.Authority), storageTypes = "all" }); foreach (var c in await p.web.CookieManager.GetCookiesAsync(p.Url)) p.web.CookieManager.DeleteCookie(c); p.web.Reload(); return null; }
            // typing in the address field
            case "guess": return Guess(Base.Str(d, "q"));
            case "suggest": return Engine.Current == Engine.Secret || !Store.On("suggest") ? new string[0] : await Suggest(Base.Str(d, "q"));
            // bookmarks and history
            case "marks": return Store.Marks;
            case "mark": { string f = Base.Str(d, "in") ?? "bar", k = Store.MarkOf(url); if (k != null) return k; k = Store.Mark(url, Base.Str(d, "title") ?? url, f); Tell("marks", Store.Marks); State(); return k; }
            case "markset": { if (Base.Yes(d, "drop")) Store.Unmark(id); else if (Base.Get(d, "in") != null) { var x = (id == null ? Base.Map("title", Base.Str(d, "title") ?? "Folder", "items", new object[0]) : Store.Unmark(id)) as Dictionary<string, object>; if (x != null) Store.Put(x, Base.Str(d, "in"), Base.Get(d, "at") == null ? -1 : (int)Base.Num(d, "at")); } else { Store.Walk(x => { if (Base.Str(x, "id") == id) { var y = (Dictionary<string, object>)x; if (Base.Str(d, "title") != null) y["title"] = Base.Str(d, "title"); if (url != null) y["url"] = url; } return x; }); Store.SaveMarks(); } Tell("marks", Store.Marks); State(); return null; }
            case "history": return Store.History(Base.Str(d, "q"), (int)Base.Num(d, "from"), 80);
            case "forget": Store.Forget(url, (long)Base.Num(d, "since"), Base.Str(d, "host")); return null;
            case "clear": return await Clear(d);
            case "bring": return await Bring(d);
            // the rest
            case "downloads": Downloads.Do(id, to); return null;
            case "getdown": return await Downloads.Send(Need(d), url);
            case "ext": if (to == "list") return Extensions.List(); if (to == "get") return await Extensions.Get(url); if (to == "popup") { await Extensions.Popup(id, Base.Get(d, "at")); return null; } if (to == "file") { using (var o = new OpenFileDialog { Filter = "Extensions|*.crx;*.zip" }) return Base.Trial || o.ShowDialog(w) != DialogResult.OK ? null : await Extensions.File_(o.FileName); } await Extensions.Change(id, to, Base.Get(d, "on") == null ? d : Base.Map("to", Base.Get(d, "on"))); return Extensions.List();
            case "memory": return await Engine.Memory();
            case "sleepall": await Engine.SleepOthers(); return await Engine.Memory();
            case "side": { string key = "side-" + id; Page p; if (Base.Yes(d, "drop")) { if (Engine.Pages.TryGetValue(key, out p)) p.End(); return null; } if (!Engine.Pages.ContainsKey(key)) { var t = new Tab { id = key }; t.Go(url); await Page.Make(t, "side", Engine.Profile(Base.Str(d, "mode") ?? Store.T("kladdsMode")), false, true, null); } w.Arrange(); return key; }
            case "dock": { var t = Docked.Add(new IntPtr((long)Base.Num(d, "handle")), Engine.Current); return t.id; }
            case "dockagain": await Docked.Again(id); return null;
            case "docknew": { var h = await Docks.Launch(to, 25000); if (h == IntPtr.Zero) throw new Exception("It did not open a window."); return Docked.Add(h, Engine.Current).id; }
            case "today": return Family.Today();
            case "wish": return Family.Wish(d);
            case "kladds": Engine.Kladds(url); return null;
            case "copy": if (!Base.Trial) Clipboard.SetText(Base.Str(d, "text") ?? ""); return null;
            case "clean": return Links.Clean(url);
            case "folder": { using (var o = new FolderBrowserDialog { SelectedPath = Store.T("downloads") }) { if (Base.Trial || o.ShowDialog(w) != DialogResult.OK) return null; Store.Set("downloads", o.SelectedPath); foreach (var p in Engine.Pages.Values) if (p.web != null) p.web.Profile.DefaultDownloadFolderPath = o.SelectedPath; return o.SelectedPath; } }
            case "default": return App.Default(Base.Yes(d, "ask"));
        }
        throw new Exception("Unknown: " + what);
    }
    static string Tidy(string s) { s = new string((s ?? "").Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim(' ', '.'); return s == "" ? "Page" : s.Length > 80 ? s.Substring(0, 80).Trim() : s; }

    static async Task<object> Find(Page p, object d) { string q = Base.Str(d, "q"); var f = p.web.Find; if (string.IsNullOrEmpty(q)) { f.Stop(); return new { all = 0, at = 0 }; } string go = Base.Str(d, "to"); if (go == "next") f.FindNext(); else if (go == "back") f.FindPrevious(); else { var o = (await Engine.Env()).CreateFindOptions(); o.FindTerm = q; o.SuppressDefaultFindDialog = true; o.ShouldHighlightAllMatches = true; await f.StartAsync(o); } await Task.Delay(60); return new { all = f.MatchCount, at = f.ActiveMatchIndex + 1 }; }
    // open tabs of every mode first, then bookmarks, then where he has been
    static object Guess(string q)
    {
        var words = (q ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); Func<string, string, bool> fits = (t, u) => { string s = ((t ?? "") + " " + (u ?? "")).ToLowerInvariant(); return words.All(s.Contains); }; bool secret = Engine.Current == Engine.Secret; if (words.Length == 0) return new { tabs = new object[0], marks = new object[0], seen = secret ? new object[0] : Store.Guess("", 8) };
        return new { tabs = Store.Modes.SelectMany(m => m.tabs.Where(t => !Links.Ours(t.url) && t.id != Engine.Current.active && fits(t.title, t.url)).Select(t => new { t.id, t.title, t.url, t.host, mode = m.id })).Take(4), marks = Store.Flat().Where(b => fits(Base.Str(b, "title"), Base.Str(b, "url"))).Take(4), seen = Store.Guess(q, 8) };
    }
    static async Task<string[]> Suggest(string q) { if (string.IsNullOrWhiteSpace(q) || q.Length > 120 || q.Contains("://")) return new string[0]; return await Task.Run(() => { try { var r = (HttpWebRequest)WebRequest.Create("https://suggestqueries.google.com/complete/search?client=chrome&q=" + Uri.EscapeDataString(q)); r.Timeout = 1500; r.UserAgent = "Mozilla/5.0"; using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) { var l = Base.Parse(s.ReadToEnd()) as object[]; return ((object[])l[1]).Take(6).Select(Convert.ToString).ToArray(); } } catch (Exception) { return new string[0]; } }); }
    static async Task<object> Clear(object d)
    {
        var kinds = Base.List(d, "kinds").Select(Convert.ToString).ToArray(); long since = (long)Base.Num(d, "since"); if (kinds.Contains("history")) Store.Forget(null, since, null); CoreWebView2BrowsingDataKinds k = 0; if (kinds.Contains("cookies")) k |= CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.AllDomStorage; if (kinds.Contains("cache")) k |= CoreWebView2BrowsingDataKinds.DiskCache; if (kinds.Contains("history")) k |= CoreWebView2BrowsingDataKinds.BrowsingHistory | CoreWebView2BrowsingDataKinds.DownloadHistory; if (k == 0) return null; var from = since <= 0 ? new DateTime(2000, 1, 1) : new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(since).ToLocalTime();
        foreach (var m in Store.Modes.Where(m => Base.Str(d, "mode") == null || Base.Str(d, "mode") == m.id)) await Engine.Inside(Engine.Profile(m.id), false, async w => { await w.Profile.ClearBrowsingDataAsync(k, from, DateTime.Now.AddMinutes(1)); return 0; }); return null;
    }
    // from another browser on this PC, only what was ticked
    static async Task<object> Bring(object d)
    {
        string id = Base.Str(d, "id"), name = Base.Str(d, "name") ?? "Imported"; var m = M(d); int marks = 0, seen = 0, tabs = 0; string why = null;
        if (Base.Yes(d, "marks")) { var t = await Task.Run(() => Base.Parse(Base.Json(Import.Bookmarks(id)))); var bar = Base.List(t, "bar"); var other = Base.List(t, "other"); int before = Store.Flat().Length; bool first = Base.List(Store.Marks, "bar").Length == 0; if (first) foreach (var x in bar) Store.Put((Dictionary<string, object>)Ids(x), "bar", -1); else if (bar.Length > 0) Store.Put(Base.Map("title", name, "items", bar.Select(Ids).ToArray()), "bar", -1); if (other.Length > 0) Store.Put(Base.Map("title", name, "items", other.Select(Ids).ToArray()), "other", -1); marks = Store.Flat().Length - before; Tell("marks", Store.Marks); }
        if (Base.Yes(d, "history")) { var l = await Task.Run(() => Import.History(id, 90)); seen = Store.AddHistory(l.Select(x => (Dictionary<string, object>)Base.Parse(Base.Json(x)))); }
        if (Base.Yes(d, "tabs")) { var t0 = await Task.Run(() => Base.Parse(Base.Json(Import.Tabs(id)))); why = Base.Str(t0, "why"); var l = Base.List(t0, "tabs"); foreach (var x in l) { string u = Base.Str(x, "url"); if (Links.Host(u) == "" || m.tabs.Any(t => t.url == u) || m.later.Any(t => Base.Str(t, "url") == u)) continue; m.later.Add(Base.Map("id", Base.Id(), "url", u, "title", Base.Str(x, "title"), "at", Base.Now(), "group", null)); tabs++; } }
        Changed(); return new { marks, seen, tabs, why };
    }
    static object Ids(object x) { var m = new Dictionary<string, object>((Dictionary<string, object>)x); m["id"] = Base.Id(); if (m.ContainsKey("items")) m["items"] = Base.List(m, "items").Select(Ids).ToArray(); return m; }
}
