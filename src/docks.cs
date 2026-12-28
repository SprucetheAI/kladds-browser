// Another program's window as a tab: it stays its own window and we only borrow it.
// Owner and follow, not SetParent (measured, Windows 11 26300):
//  - our side killed: a window under SetParent is destroyed with us and its program loses it; an owned one stays, with no owner.
//  - an owner joins the input queues of both programs, so one that hangs would hang us. AttachThreadInput(theirs, ours, false) parts them again and the owner stays.
//  - an owned window is always above ours without any z-order work of our own, and has no taskbar button. The price: whenever ours is raised, so at every click,
//    Windows asks each owned window and waits for the answer. So a program that stops answering is let go at once (0.1 ms) and taken back when it answers: Check.
// Hiding is minimising, not SW_HIDE: just as fast, the program stops drawing, and after a crash the window is still in Alt+Tab.
// What it looked like before is in docks.json before the first change, so a crash is undone by the next start or by a second process (Heal).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

static class DockApi
{
    [StructLayout(LayoutKind.Sequential)] public struct Box { public int L, T, R, B; public Box(Rectangle r) { L = r.Left; T = r.Top; R = r.Right; B = r.Bottom; } public Rectangle Rect { get { return Rectangle.FromLTRB(L, T, R, B); } } }
    [StructLayout(LayoutKind.Sequential)] public struct Placement { public int Size, Flags, Show; public Point Min, Max; public Box Normal; }
    [StructLayout(LayoutKind.Sequential)] public struct MinMax { public Point Reserved, MaxSize, MaxPos, Min, MaxTrack; }
    [StructLayout(LayoutKind.Sequential)] public struct Gui { public int Size, Flags; public IntPtr Active, Focus, Capture, Menu, Moving, Caret; public Box At; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct Proc { public int Size, Usage, Id; public IntPtr Heap; public int Module, Threads, Parent, Base, Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe; }
    public delegate void Heard(IntPtr hook, uint what, IntPtr h, int obj, int child, uint thread, uint time);
    public delegate bool Each(IntPtr h, IntPtr p);
    [DllImport("user32")] public static extern bool EnumWindows(Each f, IntPtr p);
    [DllImport("user32")] public static extern bool EnumChildWindows(IntPtr h, Each f, IntPtr p);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] public static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out Box r);
    [DllImport("user32")] public static extern bool GetClientRect(IntPtr h, out Box r);
    [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, int what);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h); // cursor-ok: product code, gives our own window the focus back when the borrowed one that had it is hidden; never in a trial
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] public static extern IntPtr GetWindowLongPtrW(IntPtr h, int i);
    [DllImport("user32")] public static extern IntPtr SetWindowLongPtrW(IntPtr h, int i, IntPtr v);
    [DllImport("user32")] public static extern IntPtr GetClassLongPtrW(IntPtr h, int i);
    [DllImport("user32")] public static extern bool GetWindowPlacement(IntPtr h, ref Placement p);
    [DllImport("user32")] public static extern bool SetWindowPlacement(IntPtr h, ref Placement p);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32")] public static extern bool ShowWindowAsync(IntPtr h, int how);
    [DllImport("user32")] public static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("user32")] public static extern bool GetGUIThreadInfo(uint thread, ref Gui g);
    [DllImport("user32")] public static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32", EntryPoint = "SendMessageTimeoutW")] public static extern IntPtr AskMinMax(IntPtr h, uint m, IntPtr w, ref MinMax l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, Heard f, uint pid, uint thread, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32")] public static extern int GetDpiForWindow(IntPtr h);
    [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr h, int how);
    [DllImport("user32")] public static extern uint MsgWaitForMultipleObjects(uint n, IntPtr handles, bool all, uint ms, uint mask);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(IntPtr m, int kind, out int x, out int y);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int what, out int v, int size);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int v, int size);
    [DllImport("kernel32")] public static extern IntPtr OpenProcess(int rights, bool inherit, uint pid);
    [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32")] public static extern bool GetProcessTimes(IntPtr p, out long born, out long died, out long kernel, out long user);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(IntPtr p, int flags, StringBuilder s, ref int n);
    [DllImport("kernel32")] public static extern IntPtr CreateToolhelp32Snapshot(int flags, int pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool Process32FirstW(IntPtr s, ref Proc p);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool Process32NextW(IntPtr s, ref Proc p);
    [DllImport("advapi32")] public static extern bool OpenProcessToken(IntPtr p, int rights, out IntPtr token);
    [DllImport("advapi32")] public static extern bool GetTokenInformation(IntPtr t, int kind, IntPtr at, int n, out int need);
    [DllImport("advapi32")] public static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
    [DllImport("advapi32")] public static extern IntPtr GetSidSubAuthority(IntPtr sid, int i);
    [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface ITaskbar { void Init(); void Add(IntPtr h); void Remove(IntPtr h); }
    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] public class Taskbar { }
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface IActivate { [PreserveSig] int Start([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string args, int options, out uint pid); }
    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] public class Activate { }

    public const int Style = -16, More = -20, Owner = -8;
    public const long Caption = 0xC00000, Frame = 0x40000, Tool = 0x80, AppWindow = 0x40000, NoActivate = 0x08000000, Topmost = 8, Edges = 0x20201, State = 0x39000000; // State: visible, minimised, maximised, disabled
    public static long Long(IntPtr h, int i) { return GetWindowLongPtrW(h, i).ToInt64(); }
    public static string Title(IntPtr h) { var s = new StringBuilder(512); GetWindowTextW(h, s, 512); return s.ToString(); }
    public static string Class(IntPtr h) { var s = new StringBuilder(260); GetClassNameW(h, s, 260); return s.ToString(); }
    public static uint Pid(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return p; }
    public static Rectangle Rect(IntPtr h) { Box b; GetWindowRect(h, out b); return b.Rect; }
    public static Placement Where(IntPtr h) { var p = new Placement(); p.Size = Marshal.SizeOf(p); GetWindowPlacement(h, ref p); return p; }
    public static bool Answers(IntPtr h, uint ms) { IntPtr z; return SendMessageTimeoutW(h, 0, IntPtr.Zero, IntPtr.Zero, 2, ms, out z) != IntPtr.Zero; }
    static T With<T>(uint pid, Func<IntPtr, T> f, T none) { var p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return none; try { return f(p); } finally { CloseHandle(p); } }
    // a process id is used again after a while; with the moment it began it is unique. As text: too long for a JSON number
    public static string Born(uint pid) { return With(pid, delegate(IntPtr p) { long a, b, c, d; return GetProcessTimes(p, out a, out b, out c, out d) && b == 0 ? a.ToString() : ""; }, ""); } // empty once it has ended, even while somebody still holds on to it
    public static string File(uint pid) { return With(pid, delegate(IntPtr p) { int n = 1024; var s = new StringBuilder(n); return QueryFullProcessImageNameW(p, 0, s, ref n) ? s.ToString() : ""; }, ""); }
    // how much Windows trusts a program: 0x2000 normal, 0x3000 administrator. Windows refuses to let us touch a window above our own level
    public static int Level(uint pid)
    {
        return With(pid, delegate(IntPtr p)
        {
            IntPtr t; if (!OpenProcessToken(p, 8, out t)) return int.MaxValue; IntPtr m = Marshal.AllocHGlobal(256);
            try { int n; if (!GetTokenInformation(t, 25, m, 256, out n)) return int.MaxValue; var sid = Marshal.ReadIntPtr(m); return Marshal.ReadInt32(GetSidSubAuthority(sid, Marshal.ReadByte(GetSidSubAuthorityCount(sid)) - 1)); }
            finally { Marshal.FreeHGlobal(m); CloseHandle(t); }
        }, int.MaxValue);
    }
    static readonly int mine = Level((uint)Process.GetCurrentProcess().Id);
    public static bool Above(uint pid) { return Level(pid) > mine; }
    public static void Button(IntPtr h, bool on) { try { var t = (ITaskbar)new Taskbar(); t.Init(); if (on) t.Add(h); else t.Remove(h); } catch (Exception x) { Base.Log("taskbar " + x.GetType().Name); } } // no taskbar running
}

// one borrowed window. Every member is for the thread that called Attach, which must have a message loop
sealed class Dock
{
    public readonly IntPtr Handle; public readonly uint Pid; public readonly string Program;
    public string Title { get; private set; }
    public bool Shown { get; private set; }
    public Size Min { get; private set; }                 // the smallest the program accepts, in screen pixels
    public Rectangle At { get; private set; }             // where it is: larger than asked for if the program insists
    public bool Fits { get { return At.Width <= asked.Width && At.Height <= asked.Height; } }
    public event Action Gone;                             // it closed its window, went to the tray or ended. Nothing is left to release
    public event Action<string> Changed;                  // "title" or "size"
    internal readonly Dictionary<string, object> Before;
    readonly IntPtr host; readonly uint thread; readonly DockApi.Heard heard; readonly List<IntPtr> hooks = new List<IntPtr>();
    readonly Timer settle = new Timer { Interval = 120 }; Size asked; Point off; bool due, over, loose; int tries;

    internal Dock(IntPtr h, IntPtr host, string program, Dictionary<string, object> before, Size min)
    {
        uint pid; thread = DockApi.GetWindowThreadProcessId(h, out pid); Handle = h; Pid = pid; Program = program; this.host = host; Before = before; Min = min; Title = DockApi.Title(h); Shown = true; At = DockApi.Rect(h); asked = At.Size;
        heard = Hear; settle.Tick += delegate { settle.Stop(); Keep(); };
        foreach (var w in new uint[] { 0x8001, 0x8003, 0x800B, 0x800C, 0x000B }) hooks.Add(DockApi.SetWinEventHook(w, w, IntPtr.Zero, heard, pid, thread, 0)); // destroyed, hidden, moved, renamed, person let go
    }

    // screen pixels. Cheap enough for every mouse move: nothing is sent if nothing changed, and we never wait for the other program
    public void Place(Rectangle r)
    {
        if (over) return; asked = r.Size; r.Width = Math.Max(r.Width, Min.Width); r.Height = Math.Max(r.Height, Min.Height);
        var o = DockApi.Rect(host); off = new Point(r.X - o.X, r.Y - o.Y); if (r == At) return;
        bool size = r.Size != At.Size; At = r; tries = 0; if (Shown && !due) Move(size);
    }
    void Move(bool size) { DockApi.SetWindowPos(Handle, IntPtr.Zero, At.X, At.Y, At.Width, At.Height, 0x4214u | (size ? 0u : 1u)); } // async, no z-order, not activated
    // our window moved, or came back from the taskbar
    internal void Follow() { if (over || DockApi.IsIconic(host)) return; var o = DockApi.Rect(host); var a = asked; Place(new Rectangle(o.X + off.X, o.Y + off.Y, At.Width, At.Height)); asked = a; if (due) Up(); }

    public void Show() { if (over || Shown) return; Shown = true; Up(); }
    void Up()
    {
        due = DockApi.IsIconic(host); if (due) return; // it would stand alone on the screen: Follow does it when our window is back
        var p = DockApi.Where(Handle); var s = Screen.FromRectangle(At); var r = At; r.Offset(s.Bounds.X - s.WorkingArea.X, s.Bounds.Y - s.WorkingArea.Y); // placements count from the free part of the monitor
        var front = DockApi.GetForegroundWindow(); bool back = !loose && front != host && DockApi.GetWindow(front, 4) != host && DockApi.Answers(Handle, 20); var above = Docks.Above(Handle, host);
        p.Flags = back ? 0 : 4; p.Show = 4; p.Normal = new DockApi.Box(r); DockApi.SetWindowPlacement(Handle, ref p); Move(true);
        if (back && above != IntPtr.Zero) DockApi.SetWindowPos(host, above, 0, 0, 0, 0, 0x13); // Windows raises both of them; if the person is in another program, both go back under it
    }
    // from any thread. Lets a program go that does not answer, takes it back when it does
    internal void Check(uint ms)
    {
        bool ok = DockApi.Answers(Handle, ms); lock (hooks) { if (over || ok != loose) return; if (ok) Docks.Own(Handle, host); else DockApi.SetWindowLongPtrW(Handle, DockApi.Owner, IntPtr.Zero); loose = !ok; }
        if (ok && Shown) Docks.Stack(Handle, host);
    }
    public void Hide()
    {
        if (over || !Shown) return; Shown = due = false; settle.Stop(); bool had = DockApi.GetForegroundWindow() == Handle; DockApi.ShowWindowAsync(Handle, 7);
        if (had && !Base.Trial) DockApi.SetForegroundWindow(host); // or the keys would go to a minimised window
    }
    // back to exactly what it was. False: the program does not answer; it is put back as soon as it does, or by Heal
    public bool Release() { if (over) return true; End(); return Docks.Back(Before, false); }

    void End() { lock (hooks) over = true; settle.Dispose(); foreach (var k in hooks) DockApi.UnhookWinEvent(k); lock (Docks.Open) Docks.Open.Remove(this); }
    void Hear(IntPtr hook, uint what, IntPtr h, int obj, int child, uint t, uint time)
    {
        if (over || h != Handle || obj != 0 || child != 0) return;
        try
        {
            if (what == 0x800C) { string s = DockApi.Title(h); if (s != Title) { Title = s; if (Changed != null) Changed("title"); } }
            else if (what == 0x8001 || what == 0x8003)
            {
                bool there = what == 0x8003 && DockApi.IsWindow(h); if (there && (DockApi.IsWindowVisible(h) || DockApi.IsIconic(host))) return; // Windows hides it together with our window
                End(); Docks.Back(Before, there); if (Gone != null) Gone();
            }
            else { if (what == 0x000B) tries = 0; settle.Stop(); settle.Start(); }
        }
        catch (Exception x) { Base.Log("dock " + x); }
    }
    // the program moved, minimised or maximised itself, or the person dragged it by its own title bar: once it is quiet it goes back to its place
    void Keep()
    {
        if (over || !Shown || due || DockApi.IsIconic(host)) return;
        var g = new DockApi.Gui(); g.Size = Marshal.SizeOf(g); if (DockApi.GetGUIThreadInfo(thread, ref g) && (g.Flags & 2) != 0) return; // still in the hand; 0x000B comes when it is let go
        if (!DockApi.Answers(Handle, 20)) { settle.Start(); return; } // busy: what we see now is not yet its answer
        bool odd = DockApi.IsIconic(Handle) || DockApi.IsZoomed(Handle); var r = DockApi.Rect(Handle); if (!odd && r == At) return;
        if (!odd && r.Location == At.Location && tries > 0) { Min = new Size(r.Width > At.Width ? r.Width : Min.Width, r.Height > At.Height ? r.Height : Min.Height); At = r; if (Changed != null) Changed("size"); return; } // asked twice: this is what it accepts
        if (tries++ > 4) return; // it insists; the next Place tries again
        if (odd) DockApi.ShowWindowAsync(Handle, 4); Move(true); settle.Start();
    }
}

static class Docks
{
    public static IntPtr Host = IntPtr.Zero; // our main window, for Call
    internal static readonly List<Dock> Open = new List<Dock>();
    static readonly object gate = new object();
    static readonly System.Threading.Timer watch = new System.Threading.Timer(delegate { var l = Now(); foreach (var d in l) d.Check(400); if (l.Length > 0) watch.Change(1000, -1); }); // only runs while something is docked
    internal static Dock[] Now() { lock (Open) return Open.ToArray(); }
    internal static void Own(IntPtr h, IntPtr ours) { uint z; DockApi.SetWindowLongPtrW(h, DockApi.Owner, ours); DockApi.AttachThreadInput(DockApi.GetWindowThreadProcessId(h, out z), DockApi.GetWindowThreadProcessId(ours, out z), false); }
    // just above our window, not above everything: what lies over the browser stays over it
    internal static void Stack(IntPtr h, IntPtr ours) { DockApi.SetWindowPos(h, Above(h, ours), 0, 0, 0, 0, 0x4213); }
    internal static IntPtr Above(IntPtr h, IntPtr ours) { var a = ours; do a = DockApi.GetWindow(a, 3); while (a != IntPtr.Zero && (a == h || !DockApi.IsWindowVisible(a) || DockApi.GetWindow(a, 4) == ours)); return On(a) && !On(ours) ? IntPtr.Zero : a; } // the first visible stranger. Not one that is always on top: that would rub off
    static bool On(IntPtr h) { return (DockApi.Long(h, DockApi.More) & DockApi.Topmost) != 0; }
    static string Note { get { return Path.Combine(Base.Data, "docks.json"); } }
    // held for a moment by another program is not the same as empty: an empty answer would lose the notes of the others
    static List<object> Read() { for (int i = 0; ; i++) { var o = Base.Load(Note); if (o != null || i == 10 || !File.Exists(Note)) return Base.List(o, "docks").ToList(); System.Threading.Thread.Sleep(20); } }
    static void Write(List<object> l) { Base.Save(Note, Base.Json(Base.Map("docks", l))); }
    static void Forget(object e) { lock (gate) { var l = Read(); if (l.RemoveAll(o => Base.Str(o, "h") == Base.Str(e, "h") && Base.Str(o, "born") == Base.Str(e, "born")) > 0) Write(l); } }

    // {windows:[{title,program,path,pid,handle,icon,docked}], left:[{program,why}]}
    public static Dictionary<string, object> List()
    {
        var on = new List<object>(); var left = new List<object>(); var icons = new Dictionary<string, string>();
        DockApi.EnumWindows(delegate(IntPtr h, IntPtr z)
        {
            if (!Fit(h)) return true; uint pid = Inner(h); string path = DockApi.File(pid), name = Name(path);
            if (DockApi.Above(DockApi.Pid(h))) { if (!left.Any(l => Base.Str(l, "program") == name)) left.Add(Base.Map("program", name, "why", "runs as administrator, and Windows lets only other administrator programs move it")); return true; }
            string icon; string key = path + DockApi.GetClassLongPtrW(h, -14); if (!icons.TryGetValue(key, out icon)) icons[key] = icon = Icon(h, path);
            on.Add(Base.Map("title", DockApi.Title(h), "program", name, "path", path, "pid", (long)pid, "handle", h.ToInt64(), "icon", icon, "docked", Open.Any(d => d.Handle == h))); return true;
        }, IntPtr.Zero);
        return Base.Map("windows", on, "left", left);
    }
    static readonly string[] shell = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow" };
    static bool Fit(IntPtr h)
    {
        if (!DockApi.IsWindowVisible(h) || DockApi.Title(h).Length == 0 || DockApi.Pid(h) == (uint)Process.GetCurrentProcess().Id) return false;
        long more = DockApi.Long(h, DockApi.More); bool app = (more & DockApi.AppWindow) != 0, docked = Open.Any(d => d.Handle == h);
        if (!docked && ((more & DockApi.Tool) != 0 || !app && ((more & DockApi.NoActivate) != 0 || DockApi.GetWindow(h, 4) != IntPtr.Zero))) return false;
        int cloaked; if (DockApi.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false;
        string c = DockApi.Class(h); if (shell.Contains(c) || c.StartsWith("KladdsOS", StringComparison.OrdinalIgnoreCase)) return false;
        if (Path.GetFileNameWithoutExtension(DockApi.File(DockApi.Pid(h))).Equals("KladdsOS", StringComparison.OrdinalIgnoreCase)) return false;
        var r = DockApi.Rect(h); return DockApi.IsIconic(h) || r.Width > 60 && r.Height > 40;
    }
    // a Store app's window belongs to a Windows helper; the app itself owns a window inside it
    static uint Inner(IntPtr h) { uint pid = DockApi.Pid(h), found = pid; if (DockApi.Class(h) == "ApplicationFrameWindow") DockApi.EnumChildWindows(h, delegate(IntPtr c, IntPtr z) { uint p = DockApi.Pid(c); if (p != pid) found = p; return p == pid; }, IntPtr.Zero); return found; }
    static string Name(string path) { try { string s = FileVersionInfo.GetVersionInfo(path).FileDescription; if (!string.IsNullOrWhiteSpace(s)) return s.Trim(); } catch { } return path.Length > 0 ? Path.GetFileNameWithoutExtension(path) : "A program"; }
    static string Icon(IntPtr h, string path)
    {
        IntPtr i = IntPtr.Zero; foreach (int size in new[] { 1, 2 }) if (i == IntPtr.Zero) DockApi.SendMessageTimeoutW(h, 0x7F, new IntPtr(size), IntPtr.Zero, 2, 60, out i); // never waits for one that hangs
        if (i == IntPtr.Zero) i = DockApi.GetClassLongPtrW(h, -14);
        try { using (var c = i == IntPtr.Zero ? System.Drawing.Icon.ExtractAssociatedIcon(path) : System.Drawing.Icon.FromHandle(i)) using (var b = c.ToBitmap()) using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); return "data:image/png;base64," + Convert.ToBase64String(m.ToArray()); } }
        catch { return ""; }
    }

    public static Dock Attach(IntPtr h, IntPtr ourWindow)
    {
        var had = Open.FirstOrDefault(d => d.Handle == h); if (had != null) return had; if (!DockApi.IsWindow(h)) throw new Exception("That window is closed.");
        uint pid = DockApi.Pid(h), me = (uint)Process.GetCurrentProcess().Id; if (pid == me) throw new Exception("This is our own window."); string name = Name(DockApi.File(Inner(h)));
        if (DockApi.Above(pid)) throw new Exception(name + " runs as administrator, so Windows does not let the browser move it."); if (!DockApi.Answers(h, 300)) throw new Exception(name + " is not answering. Try again when it does.");
        var p = DockApi.Where(h); long style = DockApi.Long(h, DockApi.Style), more = DockApi.Long(h, DockApi.More); var r = DockApi.Rect(h);
        var e = Base.Map("h", h.ToInt64(), "pid", (long)pid, "born", DockApi.Born(pid), "class", DockApi.Class(h), "style", style, "more", more, "owner", DockApi.Long(h, DockApi.Owner), "topmost", (more & DockApi.Topmost) != 0, "monitor", Screen.FromRectangle(r).DeviceName,
            "show", p.Show, "flags", p.Flags, "normal", Four(p.Normal.Rect), "rect", Four(r), "host", (long)me, "hostBorn", DockApi.Born(me));
        var min = Smallest(h); lock (gate) { var l = Read(); l.Add(e); Write(l); } // first the note, then the change
        var t = Task.Run(delegate
        {
            int on = 1; DockApi.DwmSetWindowAttribute(h, 3, ref on, 4); // no flying to and from the taskbar when a tab changes
            if (DockApi.IsIconic(h) || DockApi.IsZoomed(h)) DockApi.ShowWindow(h, 4);
            DockApi.SetWindowLongPtrW(h, DockApi.Style, new IntPtr(DockApi.Long(h, DockApi.Style) & ~(DockApi.Caption | DockApi.Frame)));
            DockApi.SetWindowLongPtrW(h, DockApi.More, new IntPtr(DockApi.Long(h, DockApi.More) & ~(DockApi.AppWindow | DockApi.Edges)));
            Own(h, ourWindow);
            if ((more & DockApi.Topmost) != 0) DockApi.SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x13);
            Stack(h, ourWindow); DockApi.SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x237); // the frame is worked out anew
        });
        if (!t.Wait(2000)) { t.ContinueWith(delegate { if (Put(e, false)) Forget(e); }); throw new Exception(name + " is not answering. Try again when it does."); }
        DockApi.Button(h, false); var d2 = new Dock(h, ourWindow, name, e, min); lock (Open) Open.Add(d2); watch.Change(1000, -1); return d2;
    }
    static object[] Four(Rectangle r) { return new object[] { r.X, r.Y, r.Width, r.Height }; }
    static Rectangle Four(object e, string k) { var v = Base.List(e, k).Select(Convert.ToInt32).ToArray(); return new Rectangle(v[0], v[1], v[2], v[3]); }
    // the program is asked while it still has its frame; the frame is taken off the answer
    static Size Smallest(IntPtr h)
    {
        var m = new DockApi.MinMax(); IntPtr z; if (DockApi.AskMinMax(h, 0x24, IntPtr.Zero, ref m, 2, 200, out z) == IntPtr.Zero) return Size.Empty;
        DockApi.Box c; DockApi.GetClientRect(h, out c); var r = DockApi.Rect(h); bool icon = DockApi.IsIconic(h); int fx = icon ? 0 : r.Width - c.R, fy = icon ? 0 : r.Height - c.B, x, y; double k = 1;
        if (DockApi.GetDpiForMonitor(DockApi.MonitorFromWindow(h, 2), 0, out x, out y) == 0) k = x / (double)Math.Max(1, DockApi.GetDpiForWindow(h)); // a program that knows no scaling answers in its own small pixels
        return new Size(Math.Max(0, (int)Math.Ceiling(m.Min.X * k) - fx), Math.Max(0, (int)Math.Ceiling(m.Min.Y * k) - fy));
    }

    // puts one window back; the note is torn up only after that. Waits two seconds at most, and not at all for a program that does not answer
    internal static bool Back(object e, bool hidden)
    {
        var t = Task.Run(delegate { bool ok = Put(e, hidden); if (ok) Forget(e); return ok; });
        var h = new IntPtr((long)Base.Num(e, "h")); bool done = t.Wait(DockApi.IsWindow(h) && !DockApi.Answers(h, 50) ? 0 : 2000) && t.Result;
        if (done && DockApi.IsWindow(h) && Base.Num(e, "owner") == 0 && ((long)Base.Num(e, "more") & DockApi.Tool) == 0) DockApi.Button(h, true); return done;
    }
    static bool Same(object e) { var h = new IntPtr((long)Base.Num(e, "h")); uint pid = DockApi.Pid(h); return DockApi.IsWindow(h) && pid == (uint)Base.Num(e, "pid") && DockApi.Born(pid) == Base.Str(e, "born") && DockApi.Class(h) == Base.Str(e, "class"); }
    // true: it is as it was, or it no longer exists. hidden: the program put it in the tray itself, so it stays there
    static bool Put(object e, bool hidden)
    {
        try
        {
            if (!Same(e)) return true; var h = new IntPtr((long)Base.Num(e, "h")); var owner = new IntPtr((long)Base.Num(e, "owner")); long style = (long)Base.Num(e, "style"); int off = 0, show = (int)Base.Num(e, "show");
            DockApi.SetWindowLongPtrW(h, DockApi.Owner, DockApi.IsWindow(owner) ? owner : IntPtr.Zero);
            DockApi.SetWindowLongPtrW(h, DockApi.Style, new IntPtr(style & ~DockApi.State | DockApi.Long(h, DockApi.Style) & DockApi.State));
            DockApi.SetWindowLongPtrW(h, DockApi.More, new IntPtr((long)Base.Num(e, "more")));
            var p = DockApi.Where(h); p.Flags = (int)Base.Num(e, "flags") & 2; p.Normal = new DockApi.Box(Four(e, "normal")); p.Show = hidden ? 0 : show == 2 ? 7 : show == 3 ? 3 : 4; DockApi.SetWindowPlacement(h, ref p); // 7 and 4 do not take the focus; Windows has no such maximise
            DockApi.SetWindowPos(h, new IntPtr(Base.Yes(e, "topmost") ? -1 : -2), 0, 0, 0, 0, 0x33); var r = Four(e, "rect");
            if (show != 2 && show != 3)
            {
                if (!Screen.AllScreens.Any(s => s.Bounds.IntersectsWith(r))) { var w = Screen.FromRectangle(r).WorkingArea; r.Location = new Point(w.X + 40, w.Y + 40); } // its monitor is gone
                for (int i = 0; i < 3 && (i == 0 || DockApi.Rect(h) != r); i++) DockApi.SetWindowPos(h, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x14); // again if it answers a monitor with other scaling by resizing itself
            }
            DockApi.DwmSetWindowAttribute(h, 3, ref off, 4); return true;
        }
        catch (Exception x) { Base.Log("dock back " + x); return false; }
    }

    // every message number of our main window goes through here, before the window handles it itself
    public static void Message(int m) { if (Open.Count == 0) return; if (m == 0x21) foreach (var d in Now()) d.Check(30); else if (m == 3 || m == 5) Follow(); } // a click is coming; moved; sized or back from the taskbar
    public static void Follow() { foreach (var d in Now()) d.Follow(); }
    // before our window closes
    public static void Close() { foreach (var d in Now()) d.Release(); }
    // at start, or from a second process after a crash: whatever a dead browser left borrowed is put back. Says how many
    public static int Heal()
    {
        int n = 0; List<object> l; lock (gate) l = Read();
        foreach (var e in l) { if (DockApi.Born((uint)Base.Num(e, "host")) == Base.Str(e, "hostBorn")) continue; bool there = Same(e); if (Back(e, false) && there) n++; } // a browser that still runs keeps its docks
        return n;
    }

    // starts a program (a file, a shortcut, or shell:AppsFolder\name) and gives its main window
    public static Task<IntPtr> Launch(string what, int timeout)
    {
        var done = new TaskCompletionSource<IntPtr>(); var t = new System.Threading.Thread(delegate() { try { done.SetResult(Start(what, timeout)); } catch (Exception x) { done.SetException(x); } }) { IsBackground = true }; t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); return done.Task;
    }
    static IntPtr Start(string what, int timeout)
    {
        const string apps = @"shell:AppsFolder\"; bool app = what.StartsWith(apps, StringComparison.OrdinalIgnoreCase); string file = app ? "" : what; long from = DateTime.UtcNow.ToFileTimeUtc(); var fresh = new HashSet<IntPtr>(); var tree = new HashSet<uint>();
        DockApi.Heard f = delegate(IntPtr k, uint w, IntPtr h, int obj, int child, uint th, uint tm) { if (obj == 0 && child == 0) fresh.Add(h); };
        var hook = DockApi.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, f, 0, 0, 2); // every window that appears from now on
        try
        {
            uint pid = 0;
            if (app) { int hr = ((DockApi.IActivate)new DockApi.Activate()).Start(what.Substring(apps.Length), null, 0, out pid); if (hr < 0) { pid = 0; Process.Start(new ProcessStartInfo("explorer.exe", what) { UseShellExecute = true }); } } // a desktop program in the apps folder has no such activation
            else try { using (var p = Process.Start(new ProcessStartInfo(what) { UseShellExecute = true, WorkingDirectory = File.Exists(what) ? Path.GetDirectoryName(Path.GetFullPath(what)) : "" })) if (p != null) pid = (uint)p.Id; } catch (Win32Exception) { throw new Exception("Windows could not start " + Path.GetFileNameWithoutExtension(what) + "."); }
            if (pid != 0) tree.Add(pid); var clock = Stopwatch.StartNew(); IntPtr best = IntPtr.Zero; long since = 0;
            Func<IntPtr, bool> ours = h => { uint q = Inner(h); return tree.Contains(q) || tree.Contains(DockApi.Pid(h)) || file.Length > 0 && DockApi.File(q).Equals(file, StringComparison.OrdinalIgnoreCase) || pid == 0 && string.CompareOrdinal(DockApi.Born(q).PadLeft(20), from.ToString().PadLeft(20)) >= 0; };
            while (clock.ElapsedMilliseconds < timeout)
            {
                DockApi.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, 100, 0x4FF); Application.DoEvents(); Grow(tree);
                var now = fresh.Where(h => Fit(h) && ours(h)).OrderByDescending(h => (DockApi.Long(h, DockApi.Style) & DockApi.Frame) != 0).ThenByDescending(h => { var r = DockApi.Rect(h); return (long)r.Width * r.Height; }).FirstOrDefault();
                if (now == IntPtr.Zero && clock.ElapsedMilliseconds > 3000) DockApi.EnumWindows(delegate(IntPtr h, IntPtr z) { if (Fit(h) && ours(h)) now = h; return now == IntPtr.Zero; }, IntPtr.Zero); // it was running already and only came forward
                if (now != best) { best = now; since = clock.ElapsedMilliseconds; }
                bool sizable = best != IntPtr.Zero && (DockApi.Long(best, DockApi.Style) & DockApi.Frame) != 0; if (best != IntPtr.Zero && clock.ElapsedMilliseconds - since > (sizable ? 300 : 2000)) return best; // a start picture has no frame and goes away again
            }
            throw new Exception(Path.GetFileNameWithoutExtension(what) + " did not open a window in " + timeout / 1000 + " seconds.");
        }
        finally { DockApi.UnhookWinEvent(hook); GC.KeepAlive(f); }
    }
    // adds the children of the processes in the set; a starter that has already ended still counts as their parent
    static void Grow(HashSet<uint> tree)
    {
        var s = DockApi.CreateToolhelp32Snapshot(2, 0); var p = new DockApi.Proc(); p.Size = Marshal.SizeOf(p); var all = new List<DockApi.Proc>();
        for (bool ok = DockApi.Process32FirstW(s, ref p); ok; ok = DockApi.Process32NextW(s, ref p)) all.Add(p); DockApi.CloseHandle(s);
        int n; do { n = tree.Count; foreach (var q in all) if (tree.Contains((uint)q.Parent)) tree.Add((uint)q.Id); } while (tree.Count > n);
    }

    static Dictionary<string, object> Say(Dock d) { return Base.Map("handle", d.Handle.ToInt64(), "title", d.Title, "program", d.Program, "shown", d.Shown, "fits", d.Fits, "min", new object[] { d.Min.Width, d.Min.Height }, "at", Four(d.At)); }
    // launch gives a Task<object>: the shell waits for it
    public static object Call(string what, object d)
    {
        if (what == "list") return List(); if (what == "heal") return Heal();
        if (what == "launch") { int ms = (int)Base.Num(d, "timeout"); return Launch(Base.Str(d, "path"), ms > 0 ? ms : 20000).ContinueWith(t => { if (t.IsFaulted) throw t.Exception.InnerException; return (object)Base.Map("handle", t.Result.ToInt64()); }); }
        var h = new IntPtr((long)Base.Num(d, "handle")); if (what == "attach") return Say(Attach(h, Host));
        var k = Open.FirstOrDefault(o => o.Handle == h); if (k == null) throw new Exception("That window is not in the browser any more.");
        if (what == "place") k.Place(new Rectangle((int)Base.Num(d, "x"), (int)Base.Num(d, "y"), (int)Base.Num(d, "w"), (int)Base.Num(d, "h")));
        else if (what == "show") k.Show(); else if (what == "hide") k.Hide(); else if (what == "release") return k.Release(); else throw new Exception("Unknown: " + what);
        return Say(k);
    }
}
