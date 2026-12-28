// Our own programs and other people's: Kladds and its family through the shared folder ~/.kladds, and other programs' windows as tabs (docks.cs does the work).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

static class Family
{
    // what Kladds for Windows writes down for the family: who, tasks, meetings, news. Read only; nothing here means nobody is signed in there
    public static object Today() { string f = Path.Combine(Base.Family, "today.json"); object d = File.Exists(f) ? Base.Load(f) : null; return new { app = File.Exists(Path.Combine(Base.Family, "kladds.json")), day = d }; }
    public static void Told() { Shell.Tell("today", Today()); }
    static readonly HashSet<string> kinds = new HashSet<string> { "task", "note", "done", "move" }; static int count;
    // a wish for Kladds: it lies in the outbox until Kladds is there and does it
    public static object Wish(object d) { string kind = Base.Str(d, "kind"); if (!kinds.Contains(kind)) throw new Exception("Kladds does not take that."); var o = new Dictionary<string, object>((Dictionary<string, object>)d); o["at"] = Base.Now(); Base.Save(Path.Combine(Base.Family, "outbox", Base.Now() + "-" + ++count + ".json"), Base.Json(o)); return new { ok = true, app = File.Exists(Path.Combine(Base.Family, "kladds.json")) }; }
}

// a tab whose content is another program's window
static class Docked
{
    static readonly Dictionary<string, Dock> on = new Dictionary<string, Dock>();
    public static bool Has(string tab) { return on.ContainsKey(tab); }
    public static Tab Add(IntPtr window, Mode m)
    {
        var d = Docks.Attach(window, Window.Main.Handle); var t = new Tab { dock = d.Program, title = d.Title }; t.url = "kladds://app"; t.host = ""; m.tabs.Add(t); Wire(t, d); Engine.Select(t.id); return t;
    }
    static void Wire(Tab t, Dock d) { on[t.id] = d; d.Gone += () => Base.OnUi(() => { if (!on.Remove(t.id)) return; Shell.Tell("say", new { text = Name(t) + " closed its window.", kind = "info" }); Engine.Close(t.id, false); }); d.Changed += what => Base.OnUi(() => { t.title = d.Title; Engine.Changed((Page)null); }); }
    public static string Name(Tab t) { return string.IsNullOrEmpty(t.dock) ? "The program" : Path.GetFileNameWithoutExtension(t.dock); }
    // after a restart the tab is still there; the program comes back into it on a click
    public static async Task Again(string id) { var m = Engine.ModeOf(id); var t = m == null ? null : m.Find(id); if (t == null || t.dock == null || on.ContainsKey(id)) return; var h = await Docks.Launch(t.dock, 20000); if (h == IntPtr.Zero) throw new Exception(Name(t) + " did not open a window."); if (m.Find(id) == null) return; Wire(t, Docks.Attach(h, Window.Main.Handle)); Window.Main.Arrange(); }
    public static void Let(Tab t) { Dock d; if (!on.TryGetValue(t.id, out d)) return; on.Remove(t.id); d.Release(); }
    public static void Arrange(Dictionary<string, Rectangle> show, Mode m) { foreach (var x in on.ToArray()) { Rectangle r; if (show.TryGetValue(x.Key, out r) && r.Width > 0 && Window.Main.WindowState != System.Windows.Forms.FormWindowState.Minimized) { x.Value.Place(Window.Main.RectangleToScreen(r)); x.Value.Show(); } else x.Value.Hide(); } }
    public static void Moved() { if (on.Count > 0) Window.Main.Arrange(); }
}
