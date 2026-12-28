// The engine side: one WebView2 environment for everything, one Page per open tab or side tool, the three stages of rest, and what pages ask for.
//   live     on screen
//   quiet    hidden, told to use little memory
//   nap      suspended after a few minutes: no processor time, comes back as it was in about 40 ms
//   asleep   closed after a longer while, or when memory is short: takes nothing, loads again with its place on the page and its way back
// Never past "quiet": sound, a call, a running download, a page he marked "stay awake". Never "asleep": words typed in a form, a pinned tab.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed class Page
{
    public string id, mode, profile, state = "new"; public Tab tab; public bool side, dirty, loading, full, captured, secret; public int ctx; public double zoom = 1; public long shown = Base.Now(), hidden = Base.Now(); public string icon, status = ""; public int popups; public bool certBad;
    public Panel box; public CoreWebView2Controller c; public CoreWebView2 web; public List<string> allowed = new List<string>(); public Rectangle at; bool wantShown; public Task ready; public string error; long loop;

    public string Url { get { return web == null ? tab.url : web.Source; } }
    public bool Sound { get { try { return web != null && web.IsDocumentPlayingAudio; } catch { return false; } } }
    public bool Muted { get { try { return web != null && web.IsMuted; } catch { return false; } } }

    public static async Task<Page> Make(Tab t, string mode, string profile, bool secret, bool side, CoreWebView2NewWindowRequestedEventArgs asked)
    {
        var p = new Page { id = t.id, tab = t, mode = mode, profile = profile, secret = secret, side = side, box = new Panel { BackColor = Color.Black, Visible = false } };
        Engine.Pages[t.id] = p; Window.Main.Controls.Add(p.box); p.box.BringToFront(); Window.Main.Order(); p.ready = p.Start(asked); try { await p.ready; } catch (Exception x) { Base.Log("page " + x); p.loading = false; p.error = x.Message.Contains("route") ? "Route" : "Start"; Engine.Changed(p); } return p;
    }
    async Task Start(CoreWebView2NewWindowRequestedEventArgs asked)
    {
        var env = await Engine.Env(); var o = env.CreateCoreWebView2ControllerOptions(); o.ProfileName = profile; o.IsInPrivateModeEnabled = secret; c = await env.CreateCoreWebView2ControllerAsync(box.Handle, o); if (state == "gone") { c.Close(); return; } web = c.CoreWebView2; state = "live";
        c.Bounds = new Rectangle(Point.Empty, box.Size); c.IsVisible = wantShown; c.ShouldDetectMonitorScaleChanges = true; double z; var zooms = Store.S("zoom") as Dictionary<string, object>; if (zooms != null && (z = Base.Num(zooms, tab.host)) > 0) c.ZoomFactor = z;
        var s = web.Settings; s.IsStatusBarEnabled = false; s.AreDefaultScriptDialogsEnabled = true; s.IsPasswordAutosaveEnabled = false; s.IsGeneralAutofillEnabled = true; s.IsSwipeNavigationEnabled = true; s.IsReputationCheckingRequired = true;
        web.Profile.PreferredColorScheme = Theme.Scheme(); if (Directory.Exists(Store.T("downloads"))) web.Profile.DefaultDownloadFolderPath = Store.T("downloads");
        await Extensions.Into(web.Profile, secret); if (state == "gone") return;
        web.NavigationStarting += (a, e) => { loading = true; if (error != null) { error = null; Window.Main.Arrange(); } certBad = false; if (!e.IsRedirected) { ctx = 0; dirty = false; } string up = Engine.Upgrade(e.Uri); if (up != null && e.IsUserInitiated) { e.Cancel = true; web.Navigate(up); } Engine.Changed(this); };
        web.SourceChanged += (a, e) => { string u = web.Source; if (u == "about:blank" && tab.url != "about:blank") return; tab.Go(u); if (!secret && !side) Store.Visit(tab.url, web.DocumentTitle, typedNext); typedNext = false; allowed.RemoveAll(x => x != tab.host); Engine.Changed(this); Store.Touch(); };
        web.HistoryChanged += (a, e) => Engine.Changed(this);
        web.DocumentTitleChanged += (a, e) => { tab.title = web.DocumentTitle; if (!secret && !side) Store.Titled(tab.url, tab.title); Engine.Changed(this); };
        web.FaviconChanged += (a, e) => Engine.Later(TakeIcon);
        web.DOMContentLoaded += (a, e) => { Reveal(); Engine.Later(Agent); };
        web.ContentLoading += (a, e) => Reveal();
        web.NavigationCompleted += (a, e) => { loading = false; if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) error = e.WebErrorStatus.ToString(); if (Ill) Window.Main.Arrange(); Reveal(); Engine.Changed(this); if (ctx == 0) Engine.Later(Agent); };
        web.StatusBarTextChanged += (a, e) => { status = web.StatusBarText; if (Window.Main.Seen(this)) Shell.Tell("status", new { text = status }); };
        web.IsDocumentPlayingAudioChanged += (a, e) => Engine.Changed(this); web.IsMutedChanged += (a, e) => Engine.Changed(this);
        web.ContainsFullScreenElementChanged += (a, e) => { full = web.ContainsFullScreenElement; Window.Main.Full(this, full); };
        web.NewWindowRequested += (a, e) => Engine.NewWindow(this, e); web.WindowCloseRequested += (a, e) => Engine.Close(id, false);
        web.PermissionRequested += (a, e) => Asks.Permission(this, e); web.DownloadStarting += (a, e) => Downloads.Starting(this, e); web.ContextMenuRequested += (a, e) => Asks.Menu(this, e); web.NotificationReceived += (a, e) => Asks.Note(this, e);
        web.ScreenCaptureStarting += (a, e) => { captured = true; Engine.Changed(this); }; web.ServerCertificateErrorDetected += (a, e) => { certBad = true; };
        web.LaunchingExternalUriScheme += (a, e) => Asks.Scheme(this, e); web.BasicAuthenticationRequested += (a, e) => { }; web.ProcessFailed += (a, e) => { Base.Log("process " + e.ProcessFailedKind + " " + e.Reason); if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) { error = "Crashed"; Window.Main.Arrange(); Engine.Changed(this); } };
        c.AcceleratorKeyPressed += (a, e) => Keyboard.Pressed(this, e); c.GotFocus += (a, e) => { Window.Main.Pops("page"); if (!side) Engine.Focused(this); }; c.ZoomFactorChanged += (a, e) => { Engine.Zoomed(this, c.ZoomFactor); };
        if (asked != null) { asked.NewWindow = web; } else Open(tab.url);
        Engine.Changed(this);
    }
    bool typedNext; public void Typed() { typedNext = true; }
    public void Open(string url) { if (web == null) { tab.Go(url); return; } if (error == null && false) return; try { web.Navigate(url); } catch (Exception x) { Base.Log("open " + x.Message); error = "InvalidAddress"; Engine.Changed(this); } }
    void Reveal() { if (wantShown && !box.Visible) { box.Visible = true; } }
    async Task TakeIcon() { try { string host = Links.Host(web.Source); if (host == "" || string.IsNullOrEmpty(web.FaviconUri)) return; using (var s = await web.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png)) using (var m = new MemoryStream()) { if (s == null) return; await s.CopyToAsync(m); if (m.Length < 60 || Links.Host(web.Source) != host) return; string data = "data:image/png;base64," + Convert.ToBase64String(Small(m)); icon = data; if (!secret) Store.Icon(host, data); Shell.Tell("icon", new { host, data }); } } catch (Exception x) { Base.Log("icon " + x.GetType().Name); } }
    static byte[] Small(MemoryStream m) { m.Position = 0; using (var b = new Bitmap(m)) { if (b.Width <= 48) return m.ToArray(); using (var t = new Bitmap(b, new Size(48, 48))) using (var o = new MemoryStream()) { t.Save(o, System.Drawing.Imaging.ImageFormat.Png); return o.ToArray(); } } }

    // our script in its own world: the page cannot see it, and nothing is switched on that a page could notice
    public async Task<object> Cdp(string method, object args) { var w = web; if (w == null) throw new Exception("closed"); return Base.Parse(await w.CallDevToolsProtocolMethodAsync(method, Base.Json(args ?? new { }))); }
    async Task Agent()
    {
        if (web == null || !Links.HostOrLocal(web.Source)) return; long me = ++loop; bool lost = false;
        try
        {
            var tree = await Cdp("Page.getFrameTree", null); string frame = Base.Str(Base.Get(Base.Get(tree, "frameTree"), "frame"), "id"); var w = await Cdp("Page.createIsolatedWorld", new { frameId = frame, worldName = "kb" }); int mine = (int)Base.Num(w, "executionContextId"); if (me != loop) return; ctx = mine;
            await In(mine, Shell.Script("agent.js") + (Store.On("keys") && !secret ? "\n;" + Shell.Script("keys.js") : "")); if (tab.scroll > 0) { double y = tab.scroll; tab.scroll = 0; await In(mine, "kb.call('scroll'," + Base.Json(new { y }) + ")"); }
            while (me == loop && web != null) { var got = await In(mine, "kb.next()"); if (me != loop) return; foreach (var x in got as object[] ?? new object[0]) Engine.Heard(this, Base.Str(x, "n"), Base.Get(x, "d")); }
        }
        catch (Exception x) { if (me == loop) { ctx = 0; lost = x is ArgumentException; string m = x.Message ?? ""; if (!lost && !(x is COMException) && !m.Contains("context") && !m.Contains("closed") && !(x is InvalidOperationException) && !(x is ObjectDisposedException)) Base.Log("agent " + m); } }
        // the page was changing under us: without our script it would lose typed words and passwords, so try again
        if (lost) { await Task.Delay(400); if (me == loop && web != null) Engine.Later(Agent); }
    }
    // click: only for what he himself just started. Otherwise every page would count as clicked and could open windows and play sound
    async Task<object> In(int context, string js, bool click = false) { var r = await Cdp("Runtime.evaluate", new { expression = js, contextId = context, awaitPromise = true, returnByValue = true, userGesture = click }); var bad = Base.Get(r, "exceptionDetails"); if (bad != null) throw new Exception("script " + (Base.Str(Base.Get(bad, "exception"), "description") ?? Base.Str(bad, "text"))); return Base.Get(Base.Get(r, "result"), "value"); }
    public async Task<object> Tell(string name, object data) { if (ctx == 0) await Agent2(); if (ctx == 0) throw new Exception("This page cannot be reached."); return await In(ctx, "kb.call(" + Base.Json(name) + "," + Base.Json(data) + ")"); }
    public async Task<object> Run(string script) { if (ctx == 0) await Agent2(); if (ctx == 0) throw new Exception("This page cannot be reached."); return await In(ctx, script, true); }
    async Task Agent2() { Engine.Later(Agent); for (int i = 0; i < 20 && ctx == 0; i++) await Task.Delay(50); }

    // ---- rest ----
    public void Show(Rectangle r) { bool was = wantShown; wantShown = true; shown = Base.Now(); tab.at = shown; if (at != r || box.Bounds != r) { at = r; box.Bounds = r; if (c != null) c.Bounds = new Rectangle(Point.Empty, r.Size); } if (c != null) { if (!c.IsVisible) c.IsVisible = true; if (state != "live") { try { if (web.IsSuspended) web.Resume(); } catch { } web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; state = "live"; Engine.Changed(this); } if (!was && !box.Visible && !string.IsNullOrEmpty(web.Source) && web.Source != "about:blank") box.Visible = true; } }
    public void Hide() { if (!wantShown && !box.Visible) return; wantShown = false; hidden = Base.Now(); box.Visible = false; if (c != null) { c.IsVisible = false; if (!Busy()) { try { web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; } catch { } state = "quiet"; } } }
    // no connection, no such address, crashed: the shell says so in its own words. Warnings about certificates stay the engine's
    static readonly HashSet<string> plain = new HashSet<string> { "HostNameNotResolved", "ServerUnreachable", "Timeout", "ConnectionAborted", "ConnectionReset", "Disconnected", "CannotConnect", "Crashed", "Route", "Start", "InvalidAddress" };
    public bool Ill { get { return error != null && plain.Contains(error); } }
    public bool Up { get { return c != null && ready != null && ready.IsCompleted; } } // a page still starting is never put to sleep
    public bool Showing { get { return wantShown; } }
    public string Busy2() { if (Sound && !Muted) return "sound"; if (captured) return "a shared screen"; if (Downloads.From(id)) return "a download"; if (tab.keep) return "you asked for it"; if (loading) return "still loading"; return null; }
    public bool Busy() { return Busy2() != null; }
    public string Holds() { if (Busy()) return Busy2(); if (dirty && Store.On("keepForms")) return "words you typed"; if (tab.pin) return "pinned"; return null; }
    public async Task Nap() { if (c == null || wantShown || state == "nap" || Busy()) return; try { if (await web.TrySuspendAsync()) { state = "nap"; Engine.Changed(this); } } catch (Exception x) { Base.Log("nap " + x.Message); } }
    // ends the page but not the tab
    public async Task Sleep() { if (wantShown || state == "gone") return; try { if (web != null && ctx != 0 && state != "nap") tab.scroll = Base.Num(new Dictionary<string, object> { { "y", await In(ctx, "Math.round(scrollY)") } }, "y"); await Way(); } catch { } if (wantShown) return; End(); Engine.Changed((Page)null); }
    async Task Way() { var h = await Cdp("Page.getNavigationHistory", null); int n = (int)Base.Num(h, "currentIndex"); var l = Base.List(h, "entries").Take(n).Select(e => new[] { Base.Str(e, "url"), Base.Str(e, "title") }).Where(e => e[0] != "about:blank").ToList(); tab.back = tab.back.Concat(l).Reverse().Take(20).Reverse().ToList(); }
    public void End() { state = "gone"; loop++; Engine.Pages.Remove(id); var k = c; c = null; web = null; try { if (k != null) k.Close(); } catch { } try { Window.Main.Controls.Remove(box); box.Dispose(); } catch { } }
    public bool CanBack { get { return web != null && web.CanGoBack || tab.back.Count > 0; } }
    public void Back() { if (web != null && web.CanGoBack) web.GoBack(); else if (tab.back.Count > 0) { var b = tab.back[tab.back.Count - 1]; tab.back.RemoveAt(tab.back.Count - 1); if (Links.Ours(b[0])) { End(); tab.Go(b[0]); tab.title = ""; Window.Main.Arrange(); Engine.Changed(this); } else Open(b[0]); } }
}

static class Engine
{
    public static readonly Dictionary<string, Page> Pages = new Dictionary<string, Page>(); static Task<CoreWebView2Environment> env; static Timer rest; public static Func<object, Task<string>> Asker;
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem m); [StructLayout(LayoutKind.Sequential)] struct Mem { public int len, load; public ulong total, free, a, b, c, d, e; }
    public static Task<CoreWebView2Environment> Env()
    {
        if (env != null) return env; var o = new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true, EnableTrackingPrevention = true, IsCustomCrashReportingEnabled = true, ScrollBarStyle = CoreWebView2ScrollbarStyle.FluentOverlay };
        string more = Base.Trial ? Environment.GetEnvironmentVariable("KLADDS_BROWSER_FLAGS") : null; if (!string.IsNullOrEmpty(more)) o.AdditionalBrowserArguments = more; CoreWebView2Environment.SetLoaderDllFolderPath(Base.Here);
        env = CoreWebView2Environment.CreateAsync(null, Path.Combine(Base.Data, "engine"), o); return env;
    }
    public static string Profile(string mode) { return "m-" + mode; }
    public static string[] Modes() { return Store.Modes.Select(m => m.id).ToArray(); }
    public static CoreWebView2CookieManager Jar(string mode) { var p = Pages.Values.FirstOrDefault(x => x.web != null && !x.secret && x.profile == Profile(mode)); return p == null ? null : p.web.CookieManager; }
    public static Task<string> Ask(object q) { return Asker == null ? Task.FromResult("gone") : Asker(q); }
    public static async void Later(Func<Task> f) { try { await Task.Yield(); await f(); } catch (Exception x) { Base.Log("later " + x.Message); } }
    // http turns into https where that is not a machine at home; the page error offers the way back
    public static readonly HashSet<string> Plain = new HashSet<string>();
    public static string Upgrade(string url) { Uri u; if (!Store.On("https") || !Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "http" || !u.IsDefaultPort || Plain.Contains(u.Host) || !u.Host.Contains(".") || u.HostNameType != UriHostNameType.Dns || u.Host.EndsWith(".local") || u.Host.EndsWith(".test") || u.Host.EndsWith(".localhost")) return null; return "https" + url.Substring(4); }

    static bool told; static readonly HashSet<string> which = new HashSet<string>();
    public static void Changed(Page p) { if (told) return; told = true; Base.OnUi(() => { told = false; Shell.State(); }); }
    public static void Changed(string what) { Shell.Tell("ai", new { what }); }
    public static void Focused(Page p) { var m = Store.Now; if (m.split != null && (p.id == m.split || p.id == m.active) && Window.Main.Focus2 != p.id) { Window.Main.Focus2 = p.id; Changed(p); } }

    // ---- tabs ----
    static bool privately; public static Mode Secret; // the private mode lives in memory only
    public static Mode ModeOf(string tab) { if (Secret != null && Secret.Find(tab) != null) return Secret; return Store.Modes.FirstOrDefault(m => m.Find(tab) != null); }
    public static Tab Add(string url, Mode m, string after, bool front, string login) { var t = new Tab { login = login }; t.Go(url); int i = after == null ? -1 : m.tabs.FindIndex(x => x.id == after); if (i < 0) m.tabs.Add(t); else { t.group = m.tabs[i].group; while (i + 1 < m.tabs.Count && m.tabs[i + 1].made > m.tabs[i].at && m.tabs[i + 1].group == t.group && i + 1 < m.tabs.Count - 1) i++; m.tabs.Insert(i + 1, t); } if (front) Select(t.id); else { Store.Touch(); Changed((Page)null); } return t; }
    // the start page is drawn by the shell: a new tab takes no process, no memory and no time
    public static void Go(string id, string url, bool typed) { var m = ModeOf(id); if (m == null) return; var t = m.Find(id); Page p; Pages.TryGetValue(id, out p); if (Links.Ours(url)) { if (p != null) { t.back.Add(new[] { t.url, t.title }); p.End(); } else if (t.url != url) t.back.Add(new[] { t.url, "" }); t.Go(url); t.title = ""; Window.Main.Arrange(); } else if (p != null) { if (typed) p.Typed(); p.Open(url); } else { if (Links.Ours(t.url)) t.back.Add(new[] { t.url, "" }); t.Go(url); t.title = t.host; Wake(t, m); } Store.Touch(); Changed((Page)null); }
    public static void Enter(Mode m) { SetMode(m); var t = m.Find(m.active ?? "") ?? m.tabs.OrderByDescending(x => x.at).FirstOrDefault(); if (t == null) Add(Tab.Home, m, null, true, null); else { m.active = m.active ?? t.id; Select(m.active); } }
    public static void Select(string id) { var m = ModeOf(id); if (m == null) return; if (m != Current) SetMode(m); if (m.split != null && id != m.split && id != m.active) { if (Window.Main.Focus2 == m.split) m.split = id; else m.active = id; } else if (m.split == null) m.active = id; Window.Main.Focus2 = id; var t = m.Find(id); t.at = Base.Now(); Wake(t, m); if (m.split != null && m.Find(m.split) != null) Wake(m.Find(m.split), m); if (m.active != null && m.Find(m.active) != null) Wake(m.Find(m.active), m); Window.Main.Arrange(); Store.Touch(); Changed((Page)null); }
    public static Mode Current { get { return privately && Secret != null ? Secret : Store.Now; } }
    public static void SetMode(Mode m) { privately = m == Secret && m != null; if (!privately) Store.Now = m; Window.Main.Focus2 = m.active; Theme.Push(); }
    static readonly HashSet<string> waking = new HashSet<string>(); // asked for, not begun yet: without this a tab was loaded twice
    public static void Wake(Tab t, Mode m) { if (t.dock != null || Links.Ours(t.url) || Pages.ContainsKey(t.id) || !waking.Add(t.id)) return; string login = t.login ?? m.id; Later(async () => { waking.Remove(t.id); if (Pages.ContainsKey(t.id) || ModeOf(t.id) == null) return; await Page.Make(t, m.id, m == Secret ? "secret" : Profile(login), m == Secret, false, null); Window.Main.Arrange(); }); }
    public static void Close(string id, bool keepInList)
    {
        var m = ModeOf(id); if (m == null) { Page s; if (Pages.TryGetValue(id, out s)) s.End(); return; } var t = m.Find(id); int i = m.tabs.IndexOf(t); Page p; if (t.dock != null) Docked.Let(t); if (Pages.TryGetValue(id, out p)) { if (p.web != null) { p.box.Visible = false; } p.End(); }
        m.tabs.Remove(t); if (m != Secret && !Links.Ours(t.url)) { Store.Closed.Insert(0, Base.Map("mode", m.id, "at", Base.Now(), "i", i, "tab", t.Out())); if (Store.Closed.Count > 50) Store.Closed.RemoveRange(50, Store.Closed.Count - 50); }
        if (m.split == id) { m.split = null; Window.Main.Focus2 = m.active; } if (m.active == id) { if (m.split != null) { m.active = m.split; m.split = null; } else m.active = null; }
        if (m == Secret && m.tabs.Count == 0) { Secret = null; privately = false; Enter(Store.Now); }
        else if (m.active == null && m == Current) { if (m.tabs.Count == 0) Add(Tab.Home, m, null, true, null); else { var next = m.tabs.Where(x => x.at > 0).OrderByDescending(x => x.at).First(); Select(next.id); } }
        else if (m.active == null && m.tabs.Count > 0) m.active = m.tabs[Math.Min(i, m.tabs.Count - 1)].id;
        Window.Main.Arrange(); Store.Touch(); Changed((Page)null);
    }
    public static void Reopen() { if (Store.Closed.Count == 0) return; var c = Store.Closed[0]; Store.Closed.RemoveAt(0); var m = Store.Modes.FirstOrDefault(x => x.id == Base.Str(c, "mode")) ?? Store.Now; var t = Tab.In(Base.Get(c, "tab")); t.dock = null; if (ModeOf(t.id) != null) t.id = Base.Id(); m.tabs.Insert(Math.Max(0, Math.Min((int)Base.Num(c, "i"), m.tabs.Count)), t); if (m != Current) SetMode(m); Select(t.id); }
    // Later: out of the way without being lost, and without costing anything
    public static void ToLater(string id) { var m = ModeOf(id); if (m == null || m == Secret) return; var t = m.Find(id); if (Links.Ours(t.url) || t.dock != null) { Close(id, false); return; } m.later.Insert(0, Base.Map("id", t.id, "url", t.url, "title", t.title, "at", Base.Now(), "group", t.group)); Close(id, false); Store.Closed.RemoveAll(c => Base.Str(Base.Get(c, "tab"), "id") == id); Store.Touch(); }

    public static void NewWindow(Page from, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (!e.IsUserInitiated && !from.allowed.Contains(from.tab.host) && !from.side) { e.Handled = true; from.popups++; Shell.Tell("popup", new { id = from.id, url = e.Uri, host = Links.Host(e.Uri) }); Changed(from); return; }
        var d = e.GetDeferral(); Later(async () => { try { var m = ModeOf(from.id) ?? Current; var t = new Tab { login = from.tab.login }; t.Go(e.Uri); int i = m.tabs.FindIndex(x => x.id == from.id); if (i >= 0) t.group = m.tabs[i].group; m.tabs.Insert(i < 0 ? m.tabs.Count : i + 1, t); bool front = !Keyboard.Ctrl; var p = await Page.Make(t, m.id, from.profile, from.secret, false, e); if (front) Select(t.id); else Changed(p); } finally { d.Complete(); } });
    }
    // works inside one profile without a page of it being open
    public static async Task<T> Inside<T>(string profile, bool secret, Func<CoreWebView2, Task<T>> f) { var env = await Env(); var o = env.CreateCoreWebView2ControllerOptions(); o.ProfileName = profile; o.IsInPrivateModeEnabled = secret; var c = await env.CreateCoreWebView2ControllerAsync(Window.Main.under.Handle, o); try { c.IsVisible = false; return await f(c.CoreWebView2); } finally { c.Close(); } }
    // links into Kladds and its family
    public static void Kladds(string url) { if (System.Text.RegularExpressions.Regex.IsMatch(url, @"^kladds://[a-z][a-z0-9/_-]{0,200}$") && !Base.Trial) try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { Shell.Tell("say", new { text = "Kladds for Windows is not installed.", kind = "warn" }); } }

    // ---- what the page script reports ----
    public static void Heard(Page p, string name, object d)
    {
        if (name == "form") p.dirty = Base.Yes(d, "on"); else if (name == "beside") { string u = Base.Str(d, "url"); if (u != null && Links.Host(u) != "" && !p.side) { var m = ModeOf(p.id); if (m == Current) { var t = Add(u, m, p.id, false, p.tab.login); if (m.split != null && m.split != p.id) m.split = null; if (m.split == p.id) m.active = t.id; else m.split = t.id; Select(t.id); } } }
        else if (name == "keys") Shell.Tell("keys", new { id = p.id, at = d, x = p.at.X / Window.Main.Zoom, y = (p.at.Y - Window.Main.under.Top) / Window.Main.Zoom, zoom = p.zoom, url = p.Url }); else if (name == "login") Asks.Login(p, d); else if (name == "tool") Shell.Tell("tool", d);
    }
    public static void Zoomed(Page p, double z) { p.zoom = z; if (p.secret || p.side) { Changed(p); return; } var m = new Dictionary<string, object>(Store.S("zoom") as Dictionary<string, object> ?? new Dictionary<string, object>()); if (Math.Abs(z - 1) < 0.01) m.Remove(p.tab.host); else if (p.tab.host != "") m[p.tab.host] = z; Store.Set("zoom", m); Changed(p); }

    // ---- rest ----
    public static double FreeShare() { var m = new Mem { len = 64 }; return GlobalMemoryStatusEx(ref m) && m.total > 0 ? (double)m.free / m.total : 1; }
    public static void Rest() { rest = new Timer { Interval = Base.Trial ? 1000 : 20000 }; rest.Tick += (a, e) => { Later(Round); Later(Extensions.Fresh); }; rest.Start(); }
    static bool going;
    static async Task Round()
    {
        if (going) return; going = true; try
        {
            var back = Pages.Values.Where(p => !p.Showing && p.Up).OrderBy(p => p.hidden).ToArray(); long now = Base.Now(); double nap = Store.N("nap") * 60000, sleep = Store.N("sleep") * 60000, free = FreeShare(); bool tight = free < 0.10;
            foreach (var p in back) { double idle = now - p.hidden; if (nap > 0 && p.state == "quiet" && (idle > nap || tight && idle > 20000)) await p.Nap(); if (p.Holds() == null && (sleep > 0 && idle > sleep || tight && idle > 60000)) { await p.Sleep(); if (tight) { tight = FreeShare() < 0.10; } } }
            double tidy = Store.N("tidy"); if (tidy > 0) foreach (var m in Store.Modes) foreach (var t in m.tabs.Where(t => !t.pin && !t.keep && t.dock == null && t.id != m.active && t.id != m.split && now - t.at > tidy * 86400000 && !Pages.ContainsKey(t.id)).ToArray()) ToLater(t.id);
        }
        finally { going = false; }
    }
    public static async Task SleepOthers() { foreach (var p in Pages.Values.Where(p => !p.Showing && p.Up && p.Holds() == null).ToArray()) await p.Sleep(); }

    // which process belongs to which tab, and what it costs in memory of its own
    public static async Task<object> Memory()
    {
        var e = await Env(); var list = await e.GetProcessExtendedInfosAsync(); var own = Mine(list.Select(i => i.ProcessInfo.ProcessId)); var rows = new List<object>(); long all = 0, engine = 0; var byPage = new Dictionary<string, long>(); var frames = Pages.Values.Where(p => p.web != null).ToDictionary(p => p.web.FrameId, p => p); long ext = 0;
        foreach (var i in list) { long b; own.TryGetValue(i.ProcessInfo.ProcessId, out b); all += b; if (i.ProcessInfo.Kind != CoreWebView2ProcessKind.Renderer) { engine += b; continue; } var who = new HashSet<string>(); bool shell = false; foreach (var f in i.AssociatedFrameInfos) { var top = f; while (top.ParentFrameInfo != null) top = top.ParentFrameInfo; Page p; if (frames.TryGetValue(top.FrameId, out p)) who.Add(p.id); else if ((f.Source ?? "").StartsWith(Shell.Root)) shell = true; } if (who.Count > 0) foreach (var w in who) { long x; byPage.TryGetValue(w, out x); byPage[w] = x + b / who.Count; } else if (shell) engine += b; else ext += b; }
        long host; using (var me = Process.GetCurrentProcess()) host = Mine(new[] { me.Id }).Values.FirstOrDefault(); all += host; engine += host;
        foreach (var p in byPage.OrderByDescending(x => x.Value)) { var pg = Pages[p.Key]; rows.Add(new { id = p.Key, title = pg.tab.title, host = pg.tab.host, mode = pg.mode, side = pg.side, state = pg.state, bytes = p.Value, holds = pg.Holds() }); }
        int asleep = Store.Modes.Sum(m => m.tabs.Count(t => !Pages.ContainsKey(t.id) && t.dock == null)); return new { all, engine, extensions = ext, rows, asleep, free = FreeShare() };
    }
    static Dictionary<int, long> Mine(IEnumerable<int> ids) { var r = new Dictionary<int, long>(); var l = ids.Distinct().ToArray(); if (l.Length == 0) return r; try { using (var s = new System.Management.ManagementObjectSearcher("select IDProcess,WorkingSetPrivate from Win32_PerfRawData_PerfProc_Process where " + string.Join(" or ", l.Select(i => "IDProcess=" + i)))) foreach (var o in s.Get()) r[Convert.ToInt32(o["IDProcess"])] = Convert.ToInt64(o["WorkingSetPrivate"]); } catch (Exception x) { Base.Log("memory " + x.Message); } return r; }
}
