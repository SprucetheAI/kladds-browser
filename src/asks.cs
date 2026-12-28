// What pages ask for, answered in our own look: permissions, the right-click menu, notifications, links to other programs, passwords to keep.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

static class Asks
{
    // one question each, waiting for the shell's answer
    static readonly Dictionary<string, TaskCompletionSource<string>> open = new Dictionary<string, TaskCompletionSource<string>>(); static readonly Dictionary<string, object> text = new Dictionary<string, object>();
    public static void Again() { foreach (var o in text.Values.ToArray()) Shell.Tell("ask", o); } // a shell that has just come up hears what is still open
    public static async Task<string> Ask(string kind, string page, object more) { string id = Base.Id(); var t = new TaskCompletionSource<string>(); open[id] = t; Shell.Tell("ask", text[id] = new { id, kind, page, more }); if (Window.Main == null) App.Show(); var done = await Task.WhenAny(t.Task, Task.Delay(180000)); open.Remove(id); text.Remove(id); if (done != t.Task) { Shell.Tell("unask", new { id }); return "gone"; } return t.Task.Result; }
    public static void Answer(string id, string what) { TaskCompletionSource<string> t; if (id != null && open.TryGetValue(id, out t)) t.TrySetResult(what); }

    static readonly Dictionary<CoreWebView2PermissionKind, string> kinds = new Dictionary<CoreWebView2PermissionKind, string> { { CoreWebView2PermissionKind.Microphone, "microphone" }, { CoreWebView2PermissionKind.Camera, "camera" }, { CoreWebView2PermissionKind.Geolocation, "location" }, { CoreWebView2PermissionKind.Notifications, "notifications" }, { CoreWebView2PermissionKind.ClipboardRead, "clipboard" }, { CoreWebView2PermissionKind.MultipleAutomaticDownloads, "downloads" }, { CoreWebView2PermissionKind.FileReadWrite, "files" }, { CoreWebView2PermissionKind.Autoplay, "autoplay" }, { CoreWebView2PermissionKind.LocalFonts, "fonts" }, { CoreWebView2PermissionKind.MidiSystemExclusiveMessages, "midi" }, { CoreWebView2PermissionKind.WindowManagement, "screens" }, { CoreWebView2PermissionKind.OtherSensors, "sensors" } };
    public static void Permission(Page p, CoreWebView2PermissionRequestedEventArgs e)
    {
        string what; if (!kinds.TryGetValue(e.PermissionKind, out what)) what = "something else"; if (what == "autoplay") { e.State = CoreWebView2PermissionState.Allow; return; }
        // the most disliked question of the web is not asked: a small bell in the address field waits for him instead
        if (what == "notifications" && Store.On("quiet") && !e.IsUserInitiated) { e.Handled = true; e.SavesInProfile = false; e.State = CoreWebView2PermissionState.Deny; Shell.Tell("bell", new { id = p.id, host = Links.Host(e.Uri), url = e.Uri }); return; }
        e.Handled = true; var d = e.GetDeferral(); Engine.Later(async () => { try { string a = await Ask("permission", p.id, new { what, host = Links.Host(e.Uri), secure = e.Uri.StartsWith("https") }); e.SavesInProfile = a == "yes" || a == "never"; e.State = a == "yes" || a == "once" ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny; } finally { d.Complete(); } });
    }
    public static async Task<object> Permissions(Page p) { var l = await p.web.Profile.GetNonDefaultPermissionSettingsAsync(); string host = p.tab.host; return l.Where(s => Links.Host(s.PermissionOrigin) == host).Select(s => { string k; kinds.TryGetValue(s.PermissionKind, out k); return new { what = k ?? s.PermissionKind.ToString(), on = s.PermissionState == CoreWebView2PermissionState.Allow }; }).ToArray(); }
    public static async Task SetPermission(Page p, string what, string state) { var k = kinds.First(x => x.Value == what).Key; var u = new Uri(p.Url); await p.web.Profile.SetPermissionStateAsync(k, u.GetLeftPart(UriPartial.Authority), state == "yes" ? CoreWebView2PermissionState.Allow : state == "no" ? CoreWebView2PermissionState.Deny : CoreWebView2PermissionState.Default); }

    // ---- right click: the engine's own entries, tidied, and ours for what lies under the pointer ----
    static readonly HashSet<string> drop = new HashSet<string> { "other", "back", "forward", "reload", "webCapture", "share", "moreTools", "createQrCode", "openLinkInNewWindow", "print", "saveAs", "emoji", "readAloud" };
    public static void Menu(Page p, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        var items = new List<object>(); Action<IList<CoreWebView2ContextMenuItem>, List<object>> read = null; read = (l, to) => { foreach (var i in l) { if (i.Kind == CoreWebView2ContextMenuItemKind.Separator) { to.Add(new { line = true }); continue; } if (drop.Contains(i.Name) && i.Name != "extension") continue; var sub = new List<object>(); if (i.Kind == CoreWebView2ContextMenuItemKind.Submenu) read(i.Children, sub); string icon = null; try { if (i.Icon != null) using (var m = new MemoryStream()) { i.Icon.CopyTo(m); if (m.Length < 20000) icon = "data:image/png;base64," + Convert.ToBase64String(m.ToArray()); } } catch { } to.Add(new { id = i.CommandId, name = i.Name, label = i.Label.Replace("&", ""), key = i.ShortcutKeyDescription, on = i.IsEnabled, check = i.IsChecked, icon, items = sub }); } };
        read(e.MenuItems, items); var t = e.ContextMenuTarget; e.Handled = true; var d = e.GetDeferral(); var at = e.Location; double k = Window.Main.Zoom;
        Engine.Later(async () => { try { string a = await Ask("menu", p.id, new { x = (p.at.X + at.X) / k, y = (p.at.Y - Window.Main.under.Top + at.Y) / k, items, link = t.HasLinkUri ? t.LinkUri : null, linkText = t.HasLinkText ? t.LinkText : null, src = t.HasSourceUri ? t.SourceUri : null, kind = t.Kind.ToString().ToLowerInvariant(), text = t.HasSelection ? t.SelectionText : null, edit = t.IsEditable, back = p.CanBack, forward = p.web.CanGoForward }); int n; if (int.TryParse(a, out n) && n >= 0) e.SelectedCommandId = n; } finally { d.Complete(); } });
    }

    // while the browser is in front a message shows inside it; otherwise Windows shows it
    static readonly Dictionary<string, CoreWebView2Notification> notes = new Dictionary<string, CoreWebView2Notification>();
    public static void Note(Page p, CoreWebView2NotificationReceivedEventArgs e) { if (!Store.On("notes") || !(Window.Main.Front || Base.Trial)) return; e.Handled = true; var n = e.Notification; string id = Base.Id(); notes[id] = n; n.CloseRequested += (a, x) => { notes.Remove(id); Shell.Tell("untoast", new { id }); }; n.ReportShown(); Shell.Tell("toast", new { id, page = p.id, title = n.Title, text = n.Body, host = Links.Host(e.SenderOrigin), silent = n.IsSilent }); }
    public static void Noted(string id, string what) { CoreWebView2Notification n; if (id == null || !notes.TryGetValue(id, out n)) return; notes.Remove(id); try { if (what == "click") n.ReportClicked(); else n.ReportClosed(); } catch { } }

    // a page wants to start another program
    static readonly HashSet<string> known = new HashSet<string> { "mailto", "tel", "spotify", "discord", "zoommtg", "msteams", "slack", "kdownloader", "magnet", "kladds", "vscode", "figma", "steam", "obsidian", "notion" };
    public static void Scheme(Page p, CoreWebView2LaunchingExternalUriSchemeEventArgs e) { string s = e.Uri.Split(':')[0].ToLowerInvariant(); e.Cancel = true; if (Base.Trial) { Shell.Tell("scheme", new { id = p.id, scheme = s }); return; } var d = e.GetDeferral(); Engine.Later(async () => { try { string a = await Ask("program", p.id, new { scheme = s, known = known.Contains(s), host = p.tab.host }); e.Cancel = a != "yes" && a != "once"; } finally { d.Complete(); } }); }

    // typed and sent: offer to keep it, once the page has moved on. The password stays on this side; the shell only learns the name
    public static void Login(Page p, object d) { if (p.secret || !Store.On("keysAsk")) return; string url = p.Url, user = Base.Str(d, "user"), pass = Base.Str(d, "pass"); if (string.IsNullOrEmpty(pass)) return; string say = Base.Str(Base.Parse(Base.Json(Keys.Call("seen", Base.Map("url", url, "user", user, "pass", pass)))), "say"); if (say != "new" && say != "changed") return; Engine.Later(async () => { await Task.Delay(900); string a = await Ask("password", p.id, new { host = Links.Host(url), user, changed = say == "changed" }); if (a == "yes") Keys.Call("save", Base.Map("url", url, "user", user, "pass", pass)); else if (a == "never") Keys.Call("never", Base.Map("host", Links.Host(url))); }); }
}
