// Borrows windows of a small dummy program that this test makes itself. All of them on the vertical monitor, none of them ever takes the focus.
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class DocksTest
{
    [DllImport("dwmapi")] static extern int DwmFlush();
    const string Dummy = @"
using System;using System.Diagnostics;using System.Drawing;using System.Threading;using System.Windows.Forms;
class D:Form{protected override bool ShowWithoutActivation{get{return true;}}protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ExStyle|=0x08040000;return c;}}
[STAThread]static void Main(string[] a){if(Application.ExecutablePath.EndsWith(""starter.exe"")){Process.Start(new ProcessStartInfo(Application.StartupPath+""\\dummy.exe""){UseShellExecute=false});return;}
var f=new D{Text=""Kladds dummy"",StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(2000,-380,420,310)};if(a.Length>1)f.MinimumSize=new Size(int.Parse(a[0]),int.Parse(a[1]));f.Show();
new Thread(delegate(){string l;while((l=Console.ReadLine())!=null){var w=l.Split(' ');f.BeginInvoke((Action)delegate{if(w[0]==""title"")f.Text=w[1];if(w[0]==""move"")f.Location=new Point(int.Parse(w[1]),int.Parse(w[2]));if(w[0]==""hang"")Thread.Sleep(int.Parse(w[1]));if(w[0]==""close"")f.Close();if(w[0]==""tray"")f.Hide();});}}){IsBackground=true}.Start();
new System.Threading.Timer(delegate{Environment.Exit(0);},null,90000,-1);Application.Run(f);}}";
    sealed class Ours : Form { protected override bool ShowWithoutActivation { get { return true; } } protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000080; return c; } } public Ours() { Text = "Kladds ours"; StartPosition = FormStartPosition.Manual; FormBorderStyle = FormBorderStyle.None; Bounds = new Rectangle(1960, -420, 700, 520); BackColor = Color.FromArgb(26, 25, 23); } }

    static int count; static readonly List<Process> running = new List<Process>(); static string dummy;
    static void Ok(bool good, string what) { if (!good) throw new Exception("not true: " + what); count++; }
    static bool Till(Func<bool> f, int ms) { var w = Stopwatch.StartNew(); while (!f()) { if (w.ElapsedMilliseconds > ms) return false; Application.DoEvents(); Thread.Sleep(2); } return true; }
    static void Rest(int ms) { Till(() => false, ms); }
    static Process Run(string exe, string args) { var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true }); running.Add(p); return p; }
    static IntPtr Window(Process p) { IntPtr got = IntPtr.Zero; Ok(Till(delegate { DockApi.EnumWindows(delegate(IntPtr h, IntPtr z) { if (DockApi.Pid(h) == p.Id && DockApi.IsWindowVisible(h) && DockApi.Title(h) == "Kladds dummy") got = h; return true; }, IntPtr.Zero); return got != IntPtr.Zero; }, 8000), "dummy opened"); Rest(150); return got; }
    static string Look(IntPtr h) { var p = DockApi.Where(h); return string.Join(" ", (DockApi.Long(h, -16) & 0xFFFFFFFF).ToString("x"), (DockApi.Long(h, -20) & 0xFFFFFFFF).ToString("x"), DockApi.Long(h, -8), DockApi.Rect(h), p.Show, p.Normal.Rect); }
    static bool Over(IntPtr top, IntPtr low) { for (var h = DockApi.GetWindow(top, 2); h != IntPtr.Zero; h = DockApi.GetWindow(h, 2)) if (h == low) return true; return false; }
    static int Notes() { return Base.List(Base.Load(Path.Combine(Base.Data, "docks.json")), "docks").Length; }

    [STAThread]
    static int Main(string[] a)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException); SynchronizationContext.SetSynchronizationContext(Base.Ui = new WindowsFormsSynchronizationContext());
        if (a.Length > 0 && a[0] == "--heal") { Console.WriteLine(Docks.Heal()); return 0; }
        if (a.Length > 1 && a[0] == "ours") // the side that gets killed
        {
            var f = new Ours(); f.Show(); var d = Docks.Attach(new IntPtr(long.Parse(a[1])), f.Handle); d.Place(new Rectangle(1980, -400, 500, 300)); Rest(200); if (a[2] == "hidden") d.Hide(); if (a[2] == "minimised") DockApi.ShowWindow(f.Handle, 7);
            Rest(300); Console.WriteLine("ready"); Console.Out.Flush(); Rest(30000); return 0;
        }
        try { All(); Console.WriteLine("ok " + count); return 0; }
        catch (Exception x) { Console.WriteLine(x); return 1; }
        finally { try { Docks.Close(); } catch { } foreach (var p in running) try { if (!p.HasExited) p.Kill(); } catch { } }
    }

    static void All()
    {
        foreach (var n in new[] { "dummy.exe", "starter.exe" })
        {
            dummy = Path.Combine(Base.Here, n); using (var c = new Microsoft.CSharp.CSharpCodeProvider()) { var r = c.CompileAssemblyFromSource(new CompilerParameters(new[] { "System.dll", "System.Drawing.dll", "System.Windows.Forms.dll" }, dummy) { GenerateExecutable = true, CompilerOptions = "/target:winexe" }, Dummy); if (r.Errors.HasErrors) throw new Exception(r.Errors[0].ToString()); }
        }
        dummy = Path.Combine(Base.Here, "dummy.exe"); try { File.Delete(Path.Combine(Base.Data, "docks.json")); File.Delete(Path.Combine(Base.Data, "docks.json.bak")); } catch { }
        var ours = new Ours(); ours.Show(); Round(ours); Smaller(ours); Leaves(ours); Hangs(ours); Calls(ours); Killed(); Starts(); Lag(ours);
        uint front = DockApi.Pid(DockApi.GetForegroundWindow()); Ok(front != Process.GetCurrentProcess().Id && running.All(p => p.Id != front), "the focus was never taken");
    }

    static void Round(Ours ours)
    {
        var p = Run(dummy, ""); var h = Window(p); string before = Look(h);
        var list = Docks.List(); var row = Base.List(list, "windows").FirstOrDefault(w => (long)Base.Num(w, "handle") == h.ToInt64());
        Ok(row != null && Base.Str(row, "title") == "Kladds dummy" && Base.Num(row, "pid") == p.Id && Base.Str(row, "path").EndsWith("dummy.exe") && Base.Str(row, "icon").StartsWith("data:image/png;base64,iVBOR"), "the list shows it");
        Ok(Base.List(list, "windows").All(w => Base.Num(w, "handle") != ours.Handle.ToInt64()), "the list leaves our own window out");
        Console.WriteLine("list: " + Base.List(list, "windows").Length + " windows, left out as administrator: " + Base.List(list, "left").Length);
        var d = Docks.Attach(h, ours.Handle); long style = DockApi.Long(h, -16);
        Ok((style & (DockApi.Caption | DockApi.Frame)) == 0 && DockApi.GetWindow(h, 4) == ours.Handle && (DockApi.Long(h, -20) & DockApi.AppWindow) == 0, "no frame, ours is the owner"); Ok(Notes() == 1, "noted"); Ok(Over(h, ours.Handle), "above ours");
        Ok(Docks.Attach(h, ours.Handle) == d && Base.List(Docks.List(), "windows").Any(w => Base.Yes(w, "docked")), "twice is the same dock");
        var at = new Rectangle(1990, -350, 640, 430); d.Place(at); Ok(Till(() => DockApi.Rect(h) == at, 1000) && d.Fits, "placed");
        d.Hide(); Ok(Till(() => DockApi.IsIconic(h), 1000), "hidden"); Ok(DockApi.IsWindowVisible(h), "still a window Windows shows in Alt+Tab"); var other = new Rectangle(2000, -340, 600, 400); d.Place(other); Rest(150); Ok(DockApi.IsIconic(h), "placing does not show it");
        d.Show(); Ok(Till(() => !DockApi.IsIconic(h) && DockApi.Rect(h) == other, 1000), "shown at its new place"); Ok(Over(h, ours.Handle), "above ours again");
        var cover = new Ours { Bounds = new Rectangle(2100, -300, 200, 200) }; cover.Show(); DockApi.SetWindowPos(ours.Handle, cover.Handle, 0, 0, 0, 0, 0x13); Rest(50); Ok(Over(cover.Handle, h) && Over(h, ours.Handle), "a cover lies over both"); d.Hide(); Rest(100); d.Show(); Ok(Till(() => DockApi.Rect(h) == other, 1000), "shown under a cover"); Rest(50); Ok(Over(cover.Handle, h) && Over(h, ours.Handle), "what lay over ours still does"); Ok(((DockApi.Long(h, -20) | DockApi.Long(ours.Handle, -20)) & DockApi.Topmost) == 0, "neither is always on top"); cover.Close();
        p.StandardInput.WriteLine("move 2300 -100"); Ok(Till(() => DockApi.Rect(h).X == 2300, 1000) && Till(() => DockApi.Rect(h) == other, 1500), "a window that walks off comes back");
        ours.Location = new Point(1980, -440); Docks.Follow(); Ok(Till(() => DockApi.Rect(h) == new Rectangle(2020, -360, 600, 400), 1000), "follows");
        DockApi.ShowWindow(ours.Handle, 7); Rest(300); Ok(!DockApi.IsWindowVisible(h) && d.Shown, "goes down with ours"); DockApi.ShowWindow(ours.Handle, 4); Docks.Follow(); Ok(Till(() => DockApi.IsWindowVisible(h) && DockApi.Rect(h) == new Rectangle(2020, -360, 600, 400), 1000), "and comes back with it");
        d.Hide(); Rest(100); DockApi.ShowWindow(ours.Handle, 7); d.Show(); Rest(200); Ok(DockApi.IsIconic(h), "not shown alone while ours is down"); DockApi.ShowWindow(ours.Handle, 4); Docks.Follow(); Ok(Till(() => !DockApi.IsIconic(h), 1000), "shown when ours is back");
        string said = null; d.Changed += w => said = w; p.StandardInput.WriteLine("title Other"); Ok(Till(() => said == "title", 1000) && d.Title == "Other", "new title");
        Ok(d.Release(), "released"); Ok(Look(h) == before, "as before\n" + before + "\n" + Look(h)); Ok(Notes() == 0, "note gone"); DockApi.SetWindowPos(ours.Handle, IntPtr.Zero, 1960, -420, 0, 0, 0x15);
        // down in the taskbar when it is borrowed: goes back down
        DockApi.ShowWindow(h, 7); Rest(200); before = Look(h); d = Docks.Attach(h, ours.Handle); d.Place(other); Ok(Till(() => DockApi.Rect(h) == other, 1000), "a minimised one is brought up"); d.Release(); Rest(100); Ok(Look(h) == before, "and put down again\n" + before + "\n" + Look(h));
        p.Kill();
    }

    static void Smaller(Ours ours)
    {
        var p = Run(dummy, "500 360"); var h = Window(p); string before = Look(h); var d = Docks.Attach(h, ours.Handle); Console.WriteLine("asked for its minimum it says " + d.Min + " without the frame");
        d.Place(new Rectangle(1980, -400, 300, 200)); Rest(700); var r = DockApi.Rect(h); Ok(r == d.At && r.Width >= 484 && r.Height >= 320 && !d.Fits, "its minimum is respected " + r + d.At); var was = r;
        d.Place(new Rectangle(1990, -390, 300, 200)); Rest(400); Ok(DockApi.Rect(h).Size == was.Size && DockApi.Rect(h).X == 1990, "and remembered"); d.Place(new Rectangle(1990, -390, 600, 420)); Ok(Till(() => DockApi.Rect(h).Width == 600, 500) && d.Fits, "larger is fine");
        d.Release(); Ok(Look(h) == before, "minimum window as before\n" + before + "\n" + Look(h)); p.Kill();
    }

    static void Leaves(Ours ours)
    {
        foreach (var how in new[] { "close", "kill", "tray" })
        {
            var p = Run(dummy, ""); var h = Window(p); string before = Look(h); var d = Docks.Attach(h, ours.Handle); bool gone = false; d.Gone += () => gone = true; Rest(150); Ok(!gone, "still there");
            var w = Stopwatch.StartNew(); if (how == "kill") p.Kill(); else p.StandardInput.WriteLine(how); Ok(Till(() => gone, 3000), "Gone after " + how); Console.WriteLine("Gone after " + how + ": " + w.ElapsedMilliseconds + " ms"); Ok(Notes() == 0 && Docks.Open.Count == 0, "nothing left of it");
            if (how == "tray") { Ok(!DockApi.IsWindowVisible(h), "stays in the tray"); DockApi.ShowWindow(h, 8); Rest(50); Ok(Look(h) == before, "and opens as before\n" + before + "\n" + Look(h)); p.Kill(); }
        }
    }

    // a program that hangs must not hang us
    static void Hangs(Ours ours)
    {
        var p = Run(dummy, ""); var h = Window(p); string before = Look(h); var d = Docks.Attach(h, ours.Handle); d.Place(new Rectangle(1980, -400, 500, 300)); Rest(100); double worst = 0;
        Action<string, Action> step = delegate(string n, Action f) { var o = Stopwatch.StartNew(); f(); worst = Math.Max(worst, o.Elapsed.TotalMilliseconds); Console.WriteLine("while it hangs, " + n + ": " + o.Elapsed.TotalMilliseconds.ToString("0.0") + " ms"); };
        Action raise = delegate { DockApi.SetWindowPos(ours.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13); };
        foreach (var way in new[] { "a click", "the watch" })
        {
            worst = 0; p.StandardInput.WriteLine("hang 3000"); Rest(100); if (way == "a click") step("the look before a click", delegate { Docks.Message(0x21); }); else Rest(1600);
            step("raising ours after " + way, raise); step("placing", delegate { d.Place(new Rectangle(1981, -401, 500, 300)); }); step("hiding", d.Hide); step("showing", d.Show); Ok(worst < 60, "we go on while it hangs"); Ok(DockApi.GetWindow(h, 4) == IntPtr.Zero, "let go");
            Ok(Till(() => DockApi.GetWindow(h, 4) == ours.Handle, 5000), "taken back"); Rest(150); raise(); Ok(Over(h, ours.Handle) && DockApi.Rect(h) == new Rectangle(1981, -401, 500, 300), "in its place above ours"); d.Place(new Rectangle(1980, -400, 500, 300)); Rest(150);
        }
        p.StandardInput.WriteLine("hang 1500"); Rest(100); var w = Stopwatch.StartNew(); bool put = d.Release(); Ok(!put && w.ElapsedMilliseconds < 200, "release does not wait for it"); Ok(Notes() == 1, "the note stays"); Ok(Till(() => Notes() == 0, 6000), "put back once it answers"); Rest(100); Ok(Look(h) == before, "after hanging as before\n" + before + "\n" + Look(h)); p.Kill();
    }

    // the way the shell uses it
    static void Calls(Ours ours)
    {
        var p = Run(dummy, ""); var h = Window(p); string before = Look(h); Docks.Host = ours.Handle; var w = Stopwatch.StartNew(); Docks.Call("list", null); double list = w.Elapsed.TotalMilliseconds;
        var d = Base.Parse("{\"handle\":" + h + ",\"x\":1980,\"y\":-390,\"w\":500,\"h\":400}"); w.Restart(); var r = Docks.Call("attach", d); Console.WriteLine("list " + list.ToString("0") + " ms, attach " + w.Elapsed.TotalMilliseconds.ToString("0") + " ms"); Ok(Base.Yes(r, "shown") && Base.Str(r, "title") == "Kladds dummy", "attach says what it has");
        r = Docks.Call("place", d); Ok(Base.Yes(r, "fits") && Till(() => DockApi.Rect(h) == new Rectangle(1980, -390, 500, 400), 1000), "place"); Ok(!Base.Yes(Docks.Call("hide", d), "shown") && Base.Yes(Docks.Call("show", d), "shown"), "hide and show"); Ok((bool)Docks.Call("release", d) && Look(h) == before, "release");
        string said = ""; try { Docks.Call("show", d); } catch (Exception x) { said = x.Message; } Ok(said == "That window is not in the browser any more.", "says when it is gone"); try { Docks.Call("attach", Base.Map("handle", ours.Handle.ToInt64())); } catch (Exception x) { said = x.Message; } Ok(said == "This is our own window.", "never docks itself"); p.Kill();
    }

    static void Killed()
    {
        foreach (var how in new[] { "shown", "hidden", "minimised" })
        {
            var p = Run(dummy, ""); var h = Window(p); string before = Look(h); var o = Run(Base.Exe, "ours " + h + " " + how); Ok(o.StandardOutput.ReadLine() == "ready", "the other side borrowed it");
            Ok(Docks.Heal() == 0 && Look(h) != before, "a living browser keeps its docks"); o.Kill(); o.WaitForExit(); Rest(300); Ok(DockApi.IsWindow(h) && !p.HasExited, "it outlives us"); Console.WriteLine("killed while " + how + ": visible " + DockApi.IsWindowVisible(h) + ", minimised " + DockApi.IsIconic(h));
            var w = Stopwatch.StartNew(); if (how == "hidden") { var x = Run(Base.Exe, "--heal"); Ok(x.StandardOutput.ReadToEnd().Trim() == "1", "a second process heals"); } else Ok(Docks.Heal() == 1, "healed"); Console.WriteLine("healed in " + w.ElapsedMilliseconds + " ms");
            Ok(DockApi.IsWindowVisible(h) && Look(h) == before, "healed as before\n" + before + "\n" + Look(h)); Ok(Notes() == 0 && Docks.Heal() == 0, "nothing left to heal"); p.Kill();
        }
    }

    static void Starts()
    {
        foreach (var n in new[] { "dummy.exe", "starter.exe" })
        {
            var w = Stopwatch.StartNew(); var t = Docks.Launch(Path.Combine(Base.Here, n), 15000); Ok(Till(() => t.IsCompleted, 16000), "start ended"); var h = t.Result; var p = Process.GetProcessById((int)DockApi.Pid(h)); running.Add(p); Ok(DockApi.Title(h) == "Kladds dummy", "found the window of " + n); Console.WriteLine(n + " started and found in " + w.ElapsedMilliseconds + " ms"); p.Kill(); p.WaitForExit();
        }
        var bad = Docks.Launch(Path.Combine(Base.Here, "nothing.exe"), 2000); Ok(Till(() => bad.IsCompleted, 3000) && bad.IsFaulted && bad.Exception.InnerException.Message == "Windows could not start nothing.", "says so if it cannot start");
    }

    // our window is moved like a hand does it; another thread looks at every frame of the screen where the docked one is
    static void Lag(Ours ours)
    {
        var p = Run(dummy, ""); var h = Window(p); var d = Docks.Attach(h, ours.Handle); d.Place(new Rectangle(ours.Left + 20, ours.Top + 40, 600, 400)); Rest(300); ours.LocationChanged += delegate { Docks.Message(3); };
        var ms = new List<double>(); bool run = true; int frames = 0, behind = 0, far = 0; var our = ours.Handle; // the form may only be asked on its own thread
        var eye = new Thread(delegate() { while (run) { DwmFlush(); var a = DockApi.Rect(our); var b = DockApi.Rect(h); frames++; int off = Math.Abs(b.X - a.X - 20) + Math.Abs(b.Y - a.Y - 40); if (off > 0) behind++; far = Math.Max(far, off); } }); eye.Start();
        for (int i = 0; i < 240; i++) { ours.Location = new Point(1960 + (int)(150 + 150 * Math.Sin(i / 12.0)), -420 + i); var w = Stopwatch.StartNew(); var want = new Point(ours.Left + 20, ours.Top + 40); while (DockApi.Rect(h).Location != want && w.ElapsedMilliseconds < 200) { } ms.Add(w.Elapsed.TotalMilliseconds); Application.DoEvents(); Thread.Sleep(7); }
        run = false; eye.Join(); ms.Sort(); Console.WriteLine("lag: median " + ms[120].ToString("0.00") + " ms, 95 of 100 under " + ms[228].ToString("0.00") + " ms, worst " + ms[239].ToString("0.00") + " ms; behind in " + behind + " of " + frames + " frames, at most " + far + " px"); Ok(ms[120] < 16, "less than a frame"); d.Release(); p.Kill();
    }
}
