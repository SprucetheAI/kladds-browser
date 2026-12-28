// Extensions: kept as folders in data/ext, loaded into every mode that wants them. The engine has no buttons for them, so the popups live in a window of ours.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

static class Extensions
{
    static readonly string root = Path.Combine(Base.Data, "ext"); static readonly Dictionary<string, Task> done = new Dictionary<string, Task>(); public static readonly Dictionary<string, object> Cards = new Dictionary<string, object>();
    static Dictionary<string, object> Mine { get { return Store.S("ext") as Dictionary<string, object> ?? new Dictionary<string, object>(); } }
    static IEnumerable<KeyValuePair<string, string>> Own() { if (KDown.Extension != null) yield return new KeyValuePair<string, string>("clean", KDown.Extension); string h = Path.Combine(Base.Here, "helper"); if (File.Exists(Path.Combine(h, "manifest.json"))) yield return new KeyValuePair<string, string>("helper", h); }
    public static string CleanId, HelperId;
    // once per profile and start: what should be there is there, what should not is gone
    // if the page that began it is closed half way the engine never answers: then the next page begins again, or the whole mode would stay dead
    public static async Task Into(CoreWebView2Profile p, bool secret) { Task t; string key = p.ProfileName + (secret ? "!" : ""); if (!done.TryGetValue(key, out t)) done[key] = t = Fill(p, secret); if (await Task.WhenAny(t, Task.Delay(6000)) == t) { await t; return; } Task now; if (done.TryGetValue(key, out now) && now == t) done.Remove(key); Base.Log("extensions late " + key); }
    static async Task Fill(CoreWebView2Profile p, bool secret)
    {
        IReadOnlyList<CoreWebView2BrowserExtension> there; try { there = await p.GetBrowserExtensionsAsync(); } catch (Exception x) { Base.Log("extensions " + x.Message); return; }
        foreach (var o in Own()) try { var e = await p.AddBrowserExtensionAsync(o.Value); if (o.Key == "clean") CleanId = e.Id; else HelperId = e.Id; } catch (Exception x) { Base.Log("own extension " + o.Key + " " + x.Message); }
        foreach (var x in Mine) { bool on = Base.Yes(x.Value, "on") && (!secret || Base.Yes(x.Value, "secret")) && In(x.Value, p.ProfileName); var e = there.FirstOrDefault(i => i.Id == x.Key); string path = Path.Combine(root, Base.Str(x.Value, "path") ?? ""); try { bool old = e != null && Base.Str(Base.Get(x.Value, "in"), p.ProfileName) != Base.Str(x.Value, "path"); if (on && (e == null || old) && Directory.Exists(path)) { await p.AddBrowserExtensionAsync(path); Placed(x.Key, p.ProfileName); } else if (e != null && !on) await e.RemoveAsync(); } catch (Exception q) { Base.Log("extension " + x.Key + " " + q.Message); } }
        foreach (var e in there.Where(i => !Mine.ContainsKey(i.Id) && i.Id != CleanId && i.Id != HelperId)) try { await e.RemoveAsync(); } catch { }
        var m = Store.Modes.FirstOrDefault(x => Engine.Profile(x.id) == p.ProfileName); if (m != null && !secret && m.route != "") await Route(p.ProfileName, m.route);
    }
    // which version each mode runs: the same extension added again from a new folder is an update to the engine, and keeps its data
    static void Placed(string id, string profile) { object o; if (!Mine.TryGetValue(id, out o)) return; var v = new Dictionary<string, object>((Dictionary<string, object>)o); var at = new Dictionary<string, object>(Base.Get(o, "in") as Dictionary<string, object> ?? new Dictionary<string, object>()); at[profile] = v["path"]; v["in"] = at; Put(id, v); }
    // once a day: newer versions from the store they came from. One that wants more than it had is switched off until he has seen what it wants
    static bool looking;
    public static async Task Fresh()
    {
        if (looking || Base.Trial || Mine.Count == 0 || Base.Now() - Store.N("extSeen") < 86400000) return; looking = true;
        try
        {
            Store.Set("extSeen", Base.Now()); var have = List().Select(x => Base.Parse(Base.Json(x))).ToArray(); var ask = Mine.Where(x => Base.Str(x.Value, "from") == "chrome" || Base.Str(x.Value, "from") == "edge").Select(x => (object)Base.Map("id", x.Key, "store", Base.Str(x.Value, "from"), "version", Base.Str(Base.Get(have.First(h => Base.Str(h, "id") == x.Key), "about"), "version"))).ToArray();
            var got = await Task.Run(() => Crx.Newer(ask)); bool any = false;
            foreach (var n in Base.List(got, "newer")) try
            {
                string id = Base.Str(n, "id"), store = Base.Str(n, "store"); var before = Wants(have.First(h => Base.Str(h, "id") == id)); var b = await Task.Run(() => Crx.Fetch(id, store)); if (!Mine.ContainsKey(id)) continue; bool was = Base.Yes(Mine[id], "on"); var now = Base.Parse(Base.Json(await Task.Run(() => Took(Crx.Unpack(b, id, root), store)))); any = true;
                if (was && Wants(now).Except(before).Any()) { await Change(id, "on", Base.Map("to", false)); Shell.Tell("say", new { text = Base.Str(Base.Get(now, "about"), "name") + " wants more than before, so it is off. See Extensions.", kind = "warn" }); }
            }
            catch (Exception x) { Base.Log("update " + Base.Str(n, "id") + " " + x.Message); }
            if (any) await Everywhere(); Tidy();
        }
        finally { looking = false; }
    }
    static string[] Wants(object x) { return Base.List(Base.Get(x, "about"), "permissions").Where(p => !Base.Yes(p, "later")).Select(p => Base.Str(p, "text")).ToArray(); }
    // versions no mode runs any more
    static void Tidy() { foreach (var x in Mine) { string now = Base.Str(x.Value, "path"), dir = Path.GetDirectoryName(Path.Combine(root, now)); if (dir == null || Path.GetFullPath(dir) == Path.GetFullPath(root) || !Path.GetFullPath(dir).StartsWith(root + "\\")) continue; var used = new HashSet<string>(((Base.Get(x.Value, "in") as Dictionary<string, object>) ?? new Dictionary<string, object>()).Values.Select(v => Path.GetFullPath(Path.Combine(root, Convert.ToString(v)))), StringComparer.OrdinalIgnoreCase); used.Add(Path.GetFullPath(Path.Combine(root, now))); foreach (var d in Directory.GetDirectories(dir)) if (!used.Contains(Path.GetFullPath(d))) try { Directory.Delete(d, true); } catch (Exception q) { Base.Log("tidy " + q.Message); } } }
    static bool In(object x, string profile) { var l = Base.List(x, "modes"); return l.Length == 0 || l.Any(m => Engine.Profile(Convert.ToString(m)) == profile); }
    static async Task Everywhere() { done.Clear(); foreach (var p in Engine.Pages.Values.Where(x => x.web != null).GroupBy(x => x.profile).Select(g => g.First()).ToArray()) await Into(p.web.Profile, p.secret); Shell.State(); }
    public static object[] List() { return Mine.Select(x => { object about; if (!Cards.TryGetValue(x.Key, out about)) try { Cards[x.Key] = about = Base.Parse(Base.Json(Crx.About(Path.Combine(root, Base.Str(x.Value, "path"))))); } catch (Exception q) { Base.Log("about " + q.Message); about = new Dictionary<string, object>(); } return (object)new { id = x.Key, on = Base.Yes(x.Value, "on"), pin = Base.Yes(x.Value, "pin"), modes = Base.List(x.Value, "modes"), secret = Base.Yes(x.Value, "secret"), about }; }).ToArray(); }
    static void Put(string id, Dictionary<string, object> v) { var m = new Dictionary<string, object>(Mine); if (v == null) m.Remove(id); else m[id] = v; Store.Set("ext", m); }
    // from a store page: fetched after his click, checked against the store's own signature, shown with what it may do, and only then switched on
    public static async Task<object> Get(string url) { string id = Crx.StoreId(url); if (id == null) throw new Exception("This is not an extension's page."); string store = new Uri(url).Host.Contains("microsoft") ? "edge" : "chrome"; var b = await Task.Run(() => Crx.Fetch(id, store)); return await Task.Run(() => Took(Crx.Unpack(b, id, root), store)); }
    static object Took(object got, string from) { var g = Base.Parse(Base.Json(got)); string id = Base.Str(g, "id"), path = Base.Str(g, "path"); if (path.StartsWith(root)) path = path.Substring(root.Length).TrimStart('\\'); object old; var v = Mine.TryGetValue(id, out old) ? new Dictionary<string, object>((Dictionary<string, object>)old) : Base.Map("on", false, "pin", true, "modes", new object[0]); v["path"] = path; v["from"] = from; Put(id, v); Cards.Remove(id); return List().First(x => Base.Str(Base.Parse(Base.Json(x)), "id") == id); }
    public static async Task<object> File_(string f) { return await Task.Run(() => { var b = File.ReadAllBytes(f); return Took(b.Length > 4 && b[0] == 'C' && b[1] == 'r' ? Crx.Unpack(b, null, root) : Crx.UnpackZip(b, root), "file"); }); }
    public static async Task Change(string id, string what, object d)
    {
        object o; if (!Mine.TryGetValue(id, out o)) throw new Exception("That extension is gone."); var v = new Dictionary<string, object>((Dictionary<string, object>)o);
        if (what == "drop") { Put(id, null); await Everywhere(); string at = Path.Combine(root, Base.Str(v, "path")); if (Path.GetFullPath(at).StartsWith(root + "\\")) try { Directory.Delete(at, true); } catch (Exception x) { Base.Log("drop " + x.Message); } return; }
        v[what] = what == "modes" ? (object)Base.List(d, "to") : Base.Yes(d, "to"); Put(id, v); await Everywhere();
    }

    // ---- popup ----
    static Form box; static CoreWebView2Controller pc; static string shown;
    // many popups ask for "the tab in this window": in ours that would be the popup itself, so they are given the page he is looking at
    const string shim = @"(()=>{if(!/^chrome-extension:/.test(location.href)||!self.chrome||!chrome.tabs)return;const u=%U,q=chrome.tabs.query.bind(chrome.tabs);const pick=async f=>{const now=f&&(f.active||f.currentWindow||f.lastFocusedWindow);if(!now)return q(f||{});const all=await q({});const hit=all.filter(t=>t.url===u);const t=hit.sort((a,b)=>(b.lastAccessed||0)-(a.lastAccessed||0))[0]||all.find(t=>/^http/.test(t.url||''));return t?[{...t,active:true,highlighted:true}]:[]};chrome.tabs.query=(f,cb)=>{const r=pick(f);if(cb){r.then(cb);return}return r};const c=chrome.tabs.create.bind(chrome.tabs);window.close=()=>chrome.webview.postMessage({close:1})})()";
    public static async Task Popup(string id, object at) { HidePopup(); var p = Engine.Pages.Values.FirstOrDefault(x => x.id == (Window.Main.Focus2 ?? Engine.Current.active)); if (p == null || p.web == null) throw new Exception("Open a page first."); var x2 = List().Select(x => Base.Parse(Base.Json(x))).FirstOrDefault(x => Base.Str(x, "id") == id); string page = id == CleanId ? "popup.html" : Base.Str(Base.Get(x2, "about"), "popup"); if (page == null) { page = Base.Str(Base.Get(x2, "about"), "options"); if (page == null) throw new Exception("This extension works by itself and has no window."); Engine.Add("chrome-extension://" + id + "/" + page, Engine.Current, Engine.Current.active, true, null); return; } await Host(p, "chrome-extension://" + id + "/" + page.TrimStart('/'), at); shown = id; }
    static async Task Host(Page p, string url, object at)
    {
        box = new Pop("ext") { Owner = Window.Main, BackColor = Color.White }; var h = box.Handle; ((Pop)box).Take(true); var me = box; var env = await Engine.Env(); var o = env.CreateCoreWebView2ControllerOptions(); o.ProfileName = p.profile; o.IsInPrivateModeEnabled = p.secret; var c = await env.CreateCoreWebView2ControllerAsync(h, o); if (box != me) { c.Close(); return; } pc = c; var w = c.CoreWebView2; w.Settings.IsStatusBarEnabled = false; w.WebMessageReceived += (a, e) => { if (e.WebMessageAsJson.Contains("close")) Base.OnUi(HidePopup); };
        w.NewWindowRequested += (a, e) => { var d = e.GetDeferral(); e.Handled = true; Engine.Add(e.Uri, Engine.Current, Engine.Current.active, true, null); d.Complete(); HidePopup(); }; await w.AddScriptToExecuteOnDocumentCreatedAsync(shim.Replace("%U", Base.Json(p.Url)));
        double k = Window.Main.Zoom; var l = at as object[] ?? new object[] { 100, 80 }; var right = Window.Main.PointToScreen(new Point((int)(Convert.ToDouble(l[0]) * k), (int)(Convert.ToDouble(l[1]) * k) + Window.Main.under.Top)); Action<int, int> size = (cw, ch) => { cw = Math.Max(180, Math.Min(cw, 800)); ch = Math.Max(60, Math.Min(ch, 600)); int bw = (int)(cw * k), bh = (int)(ch * k); var s = Screen.FromPoint(right).WorkingArea; int x = Math.Max(s.Left + 4, Math.Min(right.X - bw, s.Right - bw - 4)); me.Bounds = new Rectangle(x, right.Y, bw, bh); c.Bounds = new Rectangle(0, 0, bw, bh); };
        size(360, 420); int r2 = 2; Native.DwmSetWindowAttribute(h, 33, ref r2, 4); w.Navigate(url); await Task.Delay(120); if (box != me) return; me.Show(); if (!Base.Trial) { Native.Front(h); c.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); }
        for (int i = 0, lw = 0, lh = 0; i < 40 && box == me; i++) { await Task.Delay(i < 10 ? 100 : 400); try { var g = (await w.ExecuteScriptAsync("(()=>{const b=document.body,d=document.documentElement;if(!b)return'0,0';const s=getComputedStyle(b);return Math.ceil(Math.max(b.getBoundingClientRect().width+parseFloat(s.marginLeft)+parseFloat(s.marginRight),parseFloat(s.minWidth)||0,b.scrollWidth>innerWidth?b.scrollWidth:0))+','+Math.ceil(Math.max(b.scrollHeight,b.getBoundingClientRect().height+parseFloat(s.marginTop)+parseFloat(s.marginBottom)))})()")).Trim('"').Split(','); int nw = int.Parse(g[0]), nh = int.Parse(g[1]); if (box == me && nw > 0 && nh > 0 && (nw != lw || nh != lh)) { lw = nw; lh = nh; size(nw, nh); } } catch { break; } }
    }
    public static void HidePopup() { var b = box; var c = pc; box = null; pc = null; shown = null; if (c != null) try { c.Close(); } catch { } if (b != null) try { b.Dispose(); } catch { } }
    public static string Shown { get { return shown; } }
    // the network route of a mode, set by our helper extension inside that mode's profile only. If it cannot be set, no page of the mode opens: nothing goes out the wrong way
    static readonly Dictionary<string, string> routes = new Dictionary<string, string>();
    public static async Task Route(string profile, string route)
    {
        string was; routes.TryGetValue(profile, out was); if ((was ?? "") == (route ?? "")) return; if (HelperId == null) throw new Exception("The route could not be set.");
        await Engine.Inside(profile, false, async w => { var t = new TaskCompletionSource<bool>(); w.NavigationCompleted += (a, e) => t.TrySetResult(e.IsSuccess); w.Navigate("chrome-extension://" + HelperId + "/page.html"); await Task.WhenAny(t.Task, Task.Delay(8000)); var r = Base.Parse(await w.CallDevToolsProtocolMethodAsync("Runtime.evaluate", Base.Json(new { expression = "setRoute(" + Base.Json(route ?? "") + ")", awaitPromise = true, returnByValue = true }))); if (Base.Str(Base.Get(r, "result"), "value") != "ok") throw new Exception("The route could not be set."); return 0; }); routes[profile] = route ?? "";
    }
}
