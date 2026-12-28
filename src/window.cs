// The window: Windows' own live glass behind one shell page, the open tab in its own panel above it, and popovers in small windows of their own,
// because nothing a page draws can stand over another page. All shell pages share one process.
// cursor-ok: the browser gives the focus to its own popover or window after the person's click or key; never in a trial (every place checks Base.Trial).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

static class Native
{
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr w, int what, ref int v, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr w, int[] margins);
    [StructLayout(LayoutKind.Sequential)] public struct Blur { public int flags; public bool on; public IntPtr region; public bool max; }
    [DllImport("dwmapi.dll")] public static extern int DwmEnableBlurBehindWindow(IntPtr w, ref Blur b);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateRectRgn(int a, int b, int c, int d);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, int flags);
    [DllImport("user32.dll")] public static extern int GetDpiForWindow(IntPtr w);
    [DllImport("user32.dll")] public static extern int GetSystemMetricsForDpi(int what, int dpi);
    [DllImport("user32.dll")] public static extern short GetKeyState(int k);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr w);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr w, int i, int v);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr w, int i);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    public static void Front(IntPtr w) { if (!Base.Trial) SetForegroundWindow(w); }
}

static class Theme
{
    public static bool Dark { get { string t = Store.T("theme"); if (t == "dark") return true; if (t == "light") return false; try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return k == null || Convert.ToInt32(k.GetValue("AppsUseLightTheme", 0)) == 0; } catch { return true; } } }
    public static CoreWebView2PreferredColorScheme Scheme() { return Dark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light; }
    // the colour chosen for the whole family, if there is one
    public static string Shared() { try { string f = Path.Combine(Base.Family, "theme.json"); if (File.Exists(f)) { string a = Base.Str(Base.Parse(File.ReadAllText(f)), "accent"); if (a != null && System.Text.RegularExpressions.Regex.IsMatch(a, "^#[0-9a-fA-F]{6}$")) return a; } } catch { } return null; }
    static FileSystemWatcher watch;
    static void Told(string name) { if (name == "theme.json") Base.OnUi(Push); else if (name == "today.json") Base.OnUi(Family.Told); }
    public static void Start() { SystemEvents.UserPreferenceChanged += (a, e) => { if (e.Category == UserPreferenceCategory.General) Base.OnUi(Push); }; try { Directory.CreateDirectory(Base.Family); watch = new FileSystemWatcher(Base.Family, "*.json") { EnableRaisingEvents = true }; watch.Changed += (a, e) => Told(e.Name); watch.Created += (a, e) => Told(e.Name); watch.Renamed += (a, e) => Told(e.Name); } catch (Exception x) { Base.Log("watch " + x.Message); } }
    public static void Push() { if (Window.Main == null) return; Window.Main.Glass(); foreach (var p in Engine.Pages.Values) if (p.web != null) try { p.web.Profile.PreferredColorScheme = Scheme(); } catch { } Shell.Tell("theme", new { dark = Dark, shared = Shared() }); }
}

// a small see-through window that shows one shell page; it takes the focus only when asked to
sealed class Pop : Form
{
    public readonly string name; public CoreWebView2Controller c; public bool typing;
    public Pop(string n) { name = n; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Color.Black; Bounds = new Rectangle(-3000, -3000, 100, 100); AutoScaleMode = AutoScaleMode.None; }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x08000000; return p; } }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); var r = Native.CreateRectRgn(0, 0, -1, -1); var b = new Native.Blur { flags = 3, on = true, region = r }; Native.DwmEnableBlurBehindWindow(Handle, ref b); Native.DeleteObject(r); int v = 1; Native.DwmSetWindowAttribute(Handle, 33, ref v, 4); v = unchecked((int)0xFFFFFFFE); Native.DwmSetWindowAttribute(Handle, 34, ref v, 4); }
    protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Color.Black); }
    public void Take(bool on) { typing = on; if (Base.Trial) return; int s = Native.GetWindowLong(Handle, -20); Native.SetWindowLong(Handle, -20, on ? s & ~0x08000000 : s | 0x08000000); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (typing && Visible && name != "toast") Window.Main.Unpop(name, "left"); }
}

sealed class Window : Form
{
    public static Window Main; public CoreWebView2Controller shell; public CoreWebView2 web; public Panel under; public readonly Dictionary<string, Pop> pops = new Dictionary<string, Pop>();
    public string Focus2, sideId; public Rectangle pageAt, splitAt, sideAt, whole; bool fullPage; FormWindowState before; public bool ready, Shut;
    public Window()
    {
        Main = this; Text = "Kladds Browser"; BackColor = Color.Black; AutoScaleMode = AutoScaleMode.None; MinimumSize = new Size(560, 380); StartPosition = FormStartPosition.Manual; var ico = Base.Bytes("browser.ico"); if (ico != null) Icon = new Icon(new MemoryStream(ico));
        var w = Store.Win; var r = new Rectangle((int)Base.Num(w, "x"), (int)Base.Num(w, "y"), (int)Base.Num(w, "w"), (int)Base.Num(w, "h"));
        if (Base.Trial) { string size = Environment.GetEnvironmentVariable("KLADDS_BROWSER_SIZE") ?? "1920,-489,1080,1100"; var n = size.Split(',').Select(int.Parse).ToArray(); r = new Rectangle(n[0], n[1], n[2], n[3]); }
        else if (r.Width < 400 || !Screen.AllScreens.Any(s => { var o = Rectangle.Intersect(s.WorkingArea, r); return o.Width > 200 && o.Height > 100; })) { var a = Screen.PrimaryScreen.WorkingArea; r = new Rectangle(a.X + a.Width / 14, a.Y + a.Height / 18, a.Width * 6 / 7, a.Height * 8 / 9); }
        Bounds = r; if (Base.Yes(w, "max") && !Base.Trial) WindowState = FormWindowState.Maximized; under = new Panel { BackColor = Color.Black }; Controls.Add(under);
    }
    protected override bool ShowWithoutActivation { get { return Base.Trial; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.Style &= ~0x80000; if (Base.Trial) p.ExStyle |= 0x08000000; return p; } }
    public int Dpi { get { int d = Native.GetDpiForWindow(Handle); return d == 0 ? 96 : d; } }
    public double Zoom { get { return Dpi / 96.0; } }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Glass(); Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37); }
    public void Glass() { if (!IsHandleCreated) return; int v = Theme.Dark ? 1 : 0; Native.DwmSetWindowAttribute(Handle, 20, ref v, 4); Native.DwmExtendFrameIntoClientArea(Handle, new[] { -1, -1, -1, -1 }); v = 3; Native.DwmSetWindowAttribute(Handle, 38, ref v, 4); }
    protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Color.Black); }

    public async Task Fill()
    {
        var env = await Engine.Env(); var o = env.CreateCoreWebView2ControllerOptions(); o.ProfileName = "shell"; shell = await env.CreateCoreWebView2ControllerAsync(under.Handle, o); shell.DefaultBackgroundColor = Color.Transparent; web = shell.CoreWebView2; Setup(web); web.Settings.IsNonClientRegionSupportEnabled = true; Fit(); shell.AcceleratorKeyPressed += (a, e) => Keyboard.Pressed(null, e);
        web.NewWindowRequested += (a, e) => { var d = e.GetDeferral(); Engine.Later(async () => { try { string n = e.Name ?? ""; if (n != "menu" && n != "toast" && n != "tip") { e.Handled = true; return; } Pop old; if (pops.TryGetValue(n, out old)) old.Dispose(); var p = new Pop(n) { Owner = this }; var h = p.Handle; var po = env.CreateCoreWebView2ControllerOptions(); po.ProfileName = "shell"; p.c = await env.CreateCoreWebView2ControllerAsync(h, po); p.c.DefaultBackgroundColor = Color.Transparent; Setup(p.c.CoreWebView2); p.c.AcceleratorKeyPressed += (x, k) => Keyboard.Pressed(null, k); p.c.IsVisible = false; pops[n] = p; e.NewWindow = p.c.CoreWebView2; } finally { d.Complete(); } }); };
        web.Navigate(Shell.Root + "shell.html");
    }
    void Setup(CoreWebView2 w)
    {
        var s = w.Settings; s.AreDefaultContextMenusEnabled = false; s.IsStatusBarEnabled = false; s.IsZoomControlEnabled = false; s.AreBrowserAcceleratorKeysEnabled = false; s.IsGeneralAutofillEnabled = false; s.IsPinchZoomEnabled = false; s.IsSwipeNavigationEnabled = false;
        // the shell gets its own files and nothing else: it has no way to the network
        w.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All); w.WebResourceRequested += (a, e) => Shell.Serve(e); w.WebMessageReceived += (a, e) => { if (e.Source.StartsWith(Shell.Root)) Shell.Said(null, e.WebMessageAsJson); }; w.NavigationStarting += (a, e) => { if (!e.Uri.StartsWith(Shell.Root)) e.Cancel = true; };
        w.ProcessFailed += (a, e) => { Base.Log("shell process " + e.ProcessFailedKind + " " + e.Reason); if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited && w == web) { foreach (var p in pops.Values.ToArray()) p.Dispose(); pops.Clear(); web.Reload(); } else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) App.Again(); };
    }
    public void Order() { under.SendToBack(); }
    int Lip { get { return Native.IsZoomed(Handle) || fullPage ? 0 : (int)(5 * Zoom); } } // the strip at the top that resizes
    void Fit() { under.Bounds = new Rectangle(0, Lip, ClientSize.Width, Math.Max(0, ClientSize.Height - Lip)); if (shell != null) shell.Bounds = new Rectangle(Point.Empty, under.Size); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (under == null) return; Fit(); if (web == null) return; Pops("size"); Shell.Tell("win", new { max = WindowState == FormWindowState.Maximized, full = fullPage }); if (fullPage) Arrange(); }
    protected override void OnMove(EventArgs e) { base.OnMove(e); if (shell == null) return; shell.NotifyParentWindowPositionChanged(); foreach (var p in Engine.Pages.Values) if (p.c != null && p.Showing) p.c.NotifyParentWindowPositionChanged(); if (ready) { Pops("move"); Docked.Moved(); } }
    // window pixels from the shell's own measure
    Rectangle Px(object r) { double k = Zoom; var l = r as object[]; if (l == null || l.Length < 4) return Rectangle.Empty; Func<int, double> n = i => Convert.ToDouble(l[i]) * k; int x = (int)Math.Round(n(0)), y = (int)Math.Round(n(1)); return new Rectangle(x, y + under.Top, (int)Math.Round(n(0) + n(2)) - x, (int)Math.Round(n(1) + n(3)) - y); }
    public void Place(object d) { pageAt = Px(Base.Get(d, "page")); splitAt = Px(Base.Get(d, "split")); sideAt = Px(Base.Get(d, "side")); sideId = Base.Str(d, "sideId"); ready = true; Arrange(); }
    public bool Seen(Page p) { return p != null && p.Showing; }
    public void Arrange()
    {
        var m = Engine.Current; var show = new Dictionary<string, Rectangle>(); if (fullPage) { var f = Engine.Pages.Values.FirstOrDefault(p => p.full) ?? Engine.Pages.Values.FirstOrDefault(p => p.id == (Focus2 ?? m.active)); if (f != null) show[f.id] = ClientRectangle; }
        else { if (m.active != null) show[m.active] = pageAt; if (m.split != null) show[m.split] = splitAt; if (sideId != null && sideAt.Width > 0) show[sideId] = sideAt; }
        foreach (var s in show) { Page p; if (s.Value.Width > 0 && Engine.Pages.TryGetValue(s.Key, out p) && !p.Ill) p.Show(s.Value); } foreach (var p in Engine.Pages.Values.Where(p => !show.ContainsKey(p.id) || p.Ill).ToArray()) p.Hide(); Order(); Docked.Arrange(show, m);
    }
    public void Full(Page p, bool on)
    {
        if (on == fullPage) return; if (on) { before = WindowState; whole = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds; fullPage = true; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Normal; if (!Base.Trial) Bounds = Screen.FromHandle(Handle).Bounds; } else { fullPage = false; FormBorderStyle = FormBorderStyle.Sizable; Bounds = whole; WindowState = before; }
        Fit(); Arrange(); var f = Engine.Pages.Values.FirstOrDefault(x => x.full); if (!on && f != null && f.web != null) { f.full = false; Engine.Later(() => f.web.ExecuteScriptAsync("document.exitFullscreen()")); }
    }
    public void WholeScreen() { Full(null, !fullPage); }

    // ---- popovers ----
    // gives the picture of what lies underneath, blurred by its smallness, and how bright it is: the shell makes its glass from that
    public object ShowPop(string name, object d)
    {
        Pop p; if (!pops.TryGetValue(name, out p)) return null; var r = Px(Base.Get(d, "at")); if (r.Width < 1 || r.Height < 1) return null; r.Location = PointToScreen(r.Location); bool was = p.Visible; object glass = was ? null : Behind(r); p.Take(Base.Yes(d, "type")); p.Bounds = r; p.c.Bounds = new Rectangle(Point.Empty, r.Size); p.c.IsVisible = true; if (!was) { Native.SetWindowPos(p.Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x50); p.Visible = true; }
        if (p.typing && !Base.Trial) { Native.Front(p.Handle); p.c.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); } return glass;
    }
    public void Unpop(string name, string why) { Pop p; if (!pops.TryGetValue(name, out p) || !p.Visible) return; bool typed = p.typing; p.Take(false); p.Visible = false; p.c.IsVisible = false; if (typed && why == "done") { Native.Front(Handle); FocusPage(); } Shell.Tell("unpop", new { name, why }); }
    public void Pops(string why) { foreach (var p in pops.Values.Where(x => x.name != "toast").ToArray()) Unpop(p.name, why); Extensions.HidePopup(); }
    public void FocusPage() { Page p; var m = Engine.Current; if (!Base.Trial && Engine.Pages.TryGetValue(Focus2 ?? m.active ?? "", out p) && p.c != null && p.Showing) p.c.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); }
    static object Behind(Rectangle r)
    {
        try
        {
            int w = Math.Max(4, r.Width / 26), h = Math.Max(4, r.Height / 26); using (var a = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb)) using (var g = Graphics.FromImage(a)) using (var b = new Bitmap(w, h, PixelFormat.Format24bppRgb)) using (var s = Graphics.FromImage(b)) using (var o = new MemoryStream())
            {
                g.CopyFromScreen(r.Location, Point.Empty, r.Size); s.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; s.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; s.DrawImage(a, new Rectangle(0, 0, w, h)); double top = 0, low = 1;
                for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) { var c = b.GetPixel(x, y); double l = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255; top = Math.Max(top, l); low = Math.Min(low, l); } b.Save(o, ImageFormat.Png); return new { img = "data:image/png;base64," + Convert.ToBase64String(o.ToArray()), top, low };
            }
        }
        catch (Exception x) { Base.Log("glass " + x.Message); return null; }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x83 && m.WParam != IntPtr.Zero && FormBorderStyle == FormBorderStyle.Sizable) // no title bar: the shell starts at the top edge
        { int top = Marshal.ReadInt32(m.LParam, 4); base.WndProc(ref m); int d = Dpi; Marshal.WriteInt32(m.LParam, 4, top + (Native.IsZoomed(Handle) ? Native.GetSystemMetricsForDpi(33, d) + Native.GetSystemMetricsForDpi(92, d) : 0)); m.Result = IntPtr.Zero; return; }
        Docks.Message(m.Msg); if (m.Msg == 0x86) m.WParam = new IntPtr(1); // Windows makes glass flat in a window that is not in front: ours stays glass
        base.WndProc(ref m);
        if (m.Msg == 0x84 && (int)m.Result == 1) { long l = m.LParam.ToInt64(); var p = PointToClient(new Point((short)(l & 0xffff), (short)((l >> 16) & 0xffff))); if (p.Y < Lip) m.Result = new IntPtr(p.X < 12 ? 13 : p.X > ClientSize.Width - 12 ? 14 : 12); }
        if (m.Msg == 0x02E0 && web != null) Shell.Tell("scale", new { k = Zoom });
    }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (web != null) { Shell.Tell("front", new { on = true }); if (ready) FocusPage(); } }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (web == null) return; Shell.Tell("front", new { on = false }); foreach (var p in pops.Values.ToArray()) if (p.Visible && !p.typing && p.name != "toast") Unpop(p.name, "left"); }
    public bool Front { get { var f = Native.GetForegroundWindow(); return f == Handle || pops.Values.Any(p => p.Handle == f); } }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!Shut && e.CloseReason == CloseReason.UserClosing && Downloads.Running() > 0) { e.Cancel = true; Shell.Tell("closing", new { downloads = Downloads.Running() }); return; }
        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds; Store.Win = Base.Map("x", b.X, "y", b.Y, "w", b.Width, "h", b.Height, "max", WindowState == FormWindowState.Maximized); Store.Touch(); Store.Flush(); base.OnFormClosing(e); if (!e.Cancel) App.End();
    }
}

static class Keyboard
{
    static bool Down(int k) { return Native.GetKeyState(k) < 0; }
    public static bool Ctrl { get { return Down(0x11); } }
    // the shortcuts people already know from Chrome, plus ours; the shell does the work
    static readonly Dictionary<string, string> map = new Dictionary<string, string> {
        { "C+T", "new" }, { "C+N", "new" }, { "C+W", "close" }, { "C+F4", "close" }, { "CS+T", "reopen" }, { "CS+N", "secret" }, { "C+L", "address" }, { "A+D", "address" }, { "F6", "address" }, { "C+K", "address" }, { "C+R", "reload" }, { "F5", "reload" }, { "CS+R", "reloadall" }, { "C+F5", "reloadall" }, { "C+F", "find" }, { "F3", "findnext" }, { "C+G", "findnext" }, { "CS+G", "findback" },
        { "C+D", "star" }, { "C+H", "history" }, { "C+J", "downloads" }, { "CS+O", "bookmarks" }, { "CS+B", "bar" }, { "CS+A", "tabs" }, { "C+Tab", "next" }, { "CS+Tab", "prev" }, { "C+Next", "next" }, { "C+Prior", "prev" }, { "C+PageUp", "prev" }, { "A+Left", "back" }, { "A+Right", "forward" }, { "C+P", "print" }, { "C+S", "save" }, { "C+Oemcomma", "settings" },
        { "C+Oemplus", "zoomin" }, { "C+Add", "zoomin" }, { "C+OemMinus", "zoomout" }, { "C+Subtract", "zoomout" }, { "C+D0", "zoomreset" }, { "C+NumPad0", "zoomreset" }, { "F11", "full" }, { "F12", "dev" }, { "CS+I", "dev" }, { "CS+J", "dev" }, { "C+U", "source" }, { "CS+Delete", "clear" }, { "C+M", "mute" },
        { "C+E", "side" }, { "C+OemPeriod", "later" }, { "CS+M", "mode" }, { "CS+D1", "mode1" }, { "CS+D2", "mode2" }, { "CS+D3", "mode3" }, { "CS+D4", "mode4" }, { "CS+E", "split" }, { "CS+L", "keys" }, { "CS+C", "copylink" }, { "Escape", "stop" } };
    public static void Pressed(Page p, CoreWebView2AcceleratorKeyPressedEventArgs e)
    {
        if (e.KeyEventKind != CoreWebView2KeyEventKind.KeyDown && e.KeyEventKind != CoreWebView2KeyEventKind.SystemKeyDown) return; bool c = Ctrl, s = Down(0x10), a = Down(0x12); var k = (System.Windows.Forms.Keys)e.VirtualKey; string id = (c ? "C" : "") + (a ? "A" : "") + (s ? "S" : ""), name = (id == "" ? "" : id + "+") + k, what;
        if (id == "C" && k >= System.Windows.Forms.Keys.D1 && k <= System.Windows.Forms.Keys.D9) what = "tab" + (k - System.Windows.Forms.Keys.D0); else if (!map.TryGetValue(name, out what)) return; if (what == "stop" && (p == null || !p.loading && !Window.Main.pops.Values.Any(x => x.Visible))) return; if (what == "dev" && p == null) return;
        e.Handled = true; if (e.PhysicalKeyStatus.WasKeyDown != 0 && what != "next" && what != "prev" && !what.StartsWith("zoom")) return; Do(what, p);
    }
    public static void Do(string what, Page p) { Base.OnUi(() => { if ((what == "address" || what == "find") && !Base.Trial) Window.Main.shell.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); Shell.Tell("do", new { what, from = p == null ? null : p.id }); }); }
}
