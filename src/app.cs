// Start and end: one browser per person, links from other programs, the AI's own entrance, and signing up with Windows as a browser.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

static class App
{
    static string Key { get { using (var h = SHA256.Create()) return "KladdsBrowser-" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(Base.Data.ToLowerInvariant()))).Replace("-", "").Substring(0, 16); } }
    [STAThread]
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (a, e) => Base.Log("end " + e.ExceptionObject);
        if (args.Contains("--mcp")) return Pilot.Mcp(); if (args.Contains("--heal")) return Docks.Heal() < 0 ? 1 : 0; if (args.Contains("--register")) { Register(true); return 0; } if (args.Contains("--unregister")) { Register(false); return 0; }
        bool first; bool alone = args.Contains("--ai-only"); var links = args.Where(a => !a.StartsWith("--")).Select(Address).Where(a => a != null).ToArray();
        using (var one = new Mutex(true, Key, out first))
        {
            for (int i = 0; !first && i < 40; i++) { if (alone || Send(links)) return 0; try { first = one.WaitOne(150); } catch (AbandonedMutexException) { first = true; } } if (!first) return 1;
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.ThreadException += (a, e) => Base.Log("window " + e.Exception); SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext()); Base.Ui = SynchronizationContext.Current;
            Store.Open(); Engine.Asker = q => Asks.Ask("ai", null, q); Pilot.Setting = k => Store.On(k == "local" ? "aiLocal" : k == "ai_pictures" ? "aiPictures" : k); Pilot.Made = w => Engine.Later(() => Extensions.Into(w.Profile, true)); Listen();
            if (alone) { if (!true.Equals(Pilot.Call("start", null))) return 2; var t = new System.Windows.Forms.Timer { Interval = 20000 }; t.Tick += (a, e) => { if (Window.Main != null) t.Stop(); else if (Pilot.Idle) Application.Exit(); }; t.Start(); Application.Run(); return 0; }
            Open(links); Application.Run(); return 0;
        }
    }
    // the AI works without a window; one comes only when it has a question for the person
    public static void Show() { Open(new string[0]); }
    static string[] waiting = new string[0];
    static void Open(string[] links)
    {
        Docks.Heal(); Known(); waiting = links; if (Store.T("start") == "home") Home(Store.Now); if (Base.Trial && Base.Data != Path.Combine(Base.Here, "data")) Keys.Ask = () => Environment.GetEnvironmentVariable("KLADDS_BROWSER_HELLO") == "yes"; var w = new Window(); Docks.Host = w.Handle; Keys.Owner = w.Handle; w.Show(); Theme.Start();
        Engine.Later(async () => { try { Crx.Engine = (await Engine.Env()).BrowserVersionString.Split(' ')[0]; await w.Fill(); Engine.Rest(); if (Store.On("ai")) Pilot.Call("start", null); foreach (var l in waiting) Engine.Add(l, Engine.Current, null, true, null); } catch (Exception x) { Base.Log("start " + x); MessageBox.Show("Kladds Browser could not start its engine (Microsoft Edge WebView2).\n\n" + x.Message, "Kladds Browser"); End(); } });
    }
    static void Home(Mode m) { if (m == null) return; var t = m.tabs.FirstOrDefault(x => x.url == Tab.Home); if (t == null) { t = new Tab(); t.Go(Tab.Home); m.tabs.Add(t); } m.active = t.id; m.split = null; }
    static string Address(string a) { Uri u; if (File.Exists(a)) return new Uri(Path.GetFullPath(a)).AbsoluteUri; return Uri.TryCreate(a, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https" || u.Scheme == "file") ? a : null; }
    static bool Send(string[] links) { try { using (var p = new NamedPipeClientStream(".", Key, PipeDirection.Out)) { p.Connect(400); var b = Encoding.UTF8.GetBytes(Base.Json(links)); p.Write(b, 0, b.Length); return true; } } catch (TimeoutException) { return false; } catch (IOException) { return false; } }
    // a second start hands over its links and ends; only this Windows user can knock here
    static void Listen()
    {
        var t = new Thread(() =>
        {
            var who = new PipeSecurity(); who.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            while (true) try { using (var p = new NamedPipeServerStream(Key, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, who)) { p.WaitForConnection(); string s; using (var r = new StreamReader(p, Encoding.UTF8)) s = r.ReadToEnd(); var l = (Base.Parse(s) as object[] ?? new object[0]).Select(Convert.ToString).Select(Address).Where(a => a != null).ToArray(); Base.OnUi(() => Come(l)); } } catch (Exception x) { Base.Log("door " + x.Message); Thread.Sleep(500); }
        }) { IsBackground = true, Name = "door" }; t.Start();
    }
    static void Come(string[] l) { var w = Window.Main; if (w == null) { Open(l); return; } if (w.web == null) { waiting = waiting.Concat(l).ToArray(); return; } foreach (var a in l) Engine.Add(a, Engine.Current, null, true, null); if (w.WindowState == FormWindowState.Minimized) w.WindowState = FormWindowState.Normal; Native.Front(w.Handle); if (l.Length == 0 && Engine.Current.tabs.Count == 0) Engine.Add(Tab.Home, Engine.Current, null, true, null); }
    public static void End() { Docks.Close(); try { Pilot.Call("stop", null); } catch { } foreach (var p in Engine.Pages.Values.ToArray()) p.End(); Extensions.HidePopup(); if (Window.Main != null && Window.Main.shell != null) try { Window.Main.shell.Close(); } catch { } Application.Exit(); }
    // the engine died as a whole: start again with the same tabs, but not in a circle
    static bool again; public static void Again() { if (again) return; again = true; Store.Touch(); Store.Flush(); string mark = Path.Combine(Base.Data, "again"); bool soon = File.Exists(mark) && (DateTime.Now - File.GetLastWriteTime(mark)).TotalSeconds < 60; File.WriteAllText(mark, ""); if (!soon) Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 2 127.0.0.1 >nul & start \"\" \"" + Base.Exe + "\"") { CreateNoWindow = true, UseShellExecute = false }); Process.GetCurrentProcess().Kill(); }

    // ---- Windows' list of browsers; the choice itself is made by the person in Windows' own settings ----
    const string Name = "Kladds Browser", Cls = "KladdsBrowserHTML";
    static void Register(bool on)
    {
        var u = Registry.CurrentUser; string start = @"Software\Clients\StartMenuInternet\" + Name;
        if (!on) { u.DeleteSubKeyTree(@"Software\Classes\" + Cls, false); u.DeleteSubKeyTree(start, false); using (var k = u.OpenSubKey(@"Software\RegisteredApplications", true)) if (k != null) k.DeleteValue(Name, false); return; }
        string run = "\"" + Base.Exe + "\""; Action<string, string, string> put = (k, n, v) => { using (var x = u.CreateSubKey(k)) x.SetValue(n, v); };
        put(@"Software\Classes\" + Cls, "", Name); put(@"Software\Classes\" + Cls + @"\DefaultIcon", "", Base.Exe + ",0"); put(@"Software\Classes\" + Cls + @"\shell\open\command", "", run + " \"%1\""); put(@"Software\Classes\" + Cls + @"\Application", "ApplicationName", Name);
        put(start, "", Name); put(start + @"\DefaultIcon", "", Base.Exe + ",0"); put(start + @"\shell\open\command", "", run); put(start + @"\Capabilities", "ApplicationName", Name); put(start + @"\Capabilities", "ApplicationDescription", "A light browser with modes for work, home and code."); put(start + @"\Capabilities\StartMenu", "StartMenuInternet", Name);
        foreach (var s in new[] { "http", "https" }) put(start + @"\Capabilities\URLAssociations", s, Cls); foreach (var s in new[] { ".htm", ".html", ".xhtml", ".svg", ".webp" }) put(start + @"\Capabilities\FileAssociations", s, Cls); put(@"Software\RegisteredApplications", Name, start + @"\Capabilities");
    }
    // the family finds each other in one folder: what this is, how to open it, and that an AI may knock with --mcp
    static void Known() { if (Base.Trial) return; try { Base.Save(Path.Combine(Base.Family, "browser.json"), Base.Json(new { id = "browser", name = Name, exe = Base.Exe, version = Base.Version, hue = "#dba6f7", opens = new[] { "http:", "https:" }, mcp = new[] { "--mcp" } })); } catch (Exception x) { Base.Log("family " + x.Message); } }
    public static object Default(bool ask)
    {
        string now = null; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice")) if (k != null) now = Convert.ToString(k.GetValue("ProgId"));
        if (ask && !Base.Trial) { Register(true); Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=" + Uri.EscapeDataString(Name)) { UseShellExecute = true }); } return new { on = now == Cls };
    }
}
