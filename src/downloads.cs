// Downloads. Large ones go to KDownloader, which takes several connections at once and can go on after a break; small ones finish right here.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

static class Downloads
{
    sealed class One { public string id = Base.Id(), page, name, path, url, host, state = "going", why; public long at = Base.Now(), got, all, last, lastAt; public double speed; public CoreWebView2DownloadOperation op; }
    static readonly List<One> list = new List<One>(); static bool told; static readonly string[] risky = { ".exe", ".msi", ".bat", ".cmd", ".ps1", ".scr", ".vbs", ".js", ".jar", ".reg", ".lnk", ".hta", ".msix", ".appx" };
    public static bool From(string page) { return list.Any(d => d.page == page && d.state == "going"); }
    public static int Running() { return list.Count(d => d.state == "going"); }
    public static void Starting(Page p, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Handled = true; var op = e.DownloadOperation; string url = op.Uri; long all = (long)(op.TotalBytesToReceive ?? 0); string name = Path.GetFileName(e.ResultFilePath); bool web = url.StartsWith("http"); 
        if (web && all >= Store.N("fastFrom") * 1048576 && Store.On("fast") && !p.secret && KDown.Here) { var d = e.GetDeferral(); Engine.Later(async () => { try { if (await Hand(p, url, name)) { e.Cancel = true; Shell.Tell("fast", new { name }); return; } } catch (Exception x) { Base.Log("hand over " + x.Message); } finally { if (!e.Cancel) { Place(e, name); Keep(p, op, Path.GetFileName(e.ResultFilePath), e.ResultFilePath, all); } d.Complete(); } }); return; }
        Place(e, name); if (!Store.On("askWhere") || Base.Trial) { Keep(p, op, Path.GetFileName(e.ResultFilePath), e.ResultFilePath, all); return; }
        var hold = e.GetDeferral(); Engine.Later(() => { try { using (var o = new System.Windows.Forms.SaveFileDialog { FileName = Path.GetFileName(e.ResultFilePath), InitialDirectory = Path.GetDirectoryName(e.ResultFilePath), Filter = "All files|*.*" }) { if (o.ShowDialog(Window.Main) != System.Windows.Forms.DialogResult.OK) e.Cancel = true; else { e.ResultFilePath = o.FileName; Keep(p, op, Path.GetFileName(o.FileName), o.FileName, all); } } } finally { hold.Complete(); } return Task.FromResult(0); });
    }
    static void Place(CoreWebView2DownloadStartingEventArgs e, string name) { string dir = Store.T("downloads"); if (Directory.Exists(dir)) e.ResultFilePath = Free(Path.Combine(dir, name)); }
    static string Free(string f) { if (!File.Exists(f) && !File.Exists(f + ".crdownload")) return f; string d = Path.GetDirectoryName(f), n = Path.GetFileNameWithoutExtension(f), x = Path.GetExtension(f); for (int i = 1; ; i++) { string t = Path.Combine(d, n + " (" + i + ")" + x); if (!File.Exists(t)) return t; } }
    static void Keep(Page p, CoreWebView2DownloadOperation op, string name, string path, long all)
    {
        var o = new One { page = p.id, name = name, path = path, url = op.Uri, host = Links.Host(p.Url), op = op, all = all }; list.Insert(0, o); if (list.Count > 60) list.RemoveAll(x => x.state != "going" && list.IndexOf(x) > 40);
        op.BytesReceivedChanged += (a, x) => { long now = Base.Now(); o.got = (long)op.BytesReceived; if (now - o.lastAt > 700) { if (o.lastAt > 0) o.speed = (o.got - o.last) * 1000.0 / (now - o.lastAt); o.last = o.got; o.lastAt = now; } Soon(); };
        op.StateChanged += (a, x) => { o.got = (long)op.BytesReceived; if (op.State == CoreWebView2DownloadState.Completed) { o.state = "done"; o.path = op.ResultFilePath; o.name = Path.GetFileName(o.path); o.all = o.got; } else if (op.State == CoreWebView2DownloadState.Interrupted) { o.state = op.InterruptReason == CoreWebView2DownloadInterruptReason.UserCanceled ? "stopped" : op.InterruptReason == CoreWebView2DownloadInterruptReason.UserPaused ? "paused" : "failed"; o.why = Why(op.InterruptReason); } else o.state = "going"; Push(); }; Push(); Shell.Tell("downloading", new { name });
    }
    static string Why(CoreWebView2DownloadInterruptReason r) { string s = r.ToString(); return s.StartsWith("Network") ? "The connection broke" : s.StartsWith("Server") ? "The site did not deliver it" : s == "FileNoSpace" ? "The disk is full" : s == "FileAccessDenied" ? "Windows does not allow writing there" : s == "FileMalicious" || s == "FileBlockedByPolicy" || s == "FileSecurityCheckFailed" ? "Blocked as dangerous" : "It stopped"; }
    static void Soon() { if (told) return; told = true; Engine.Later(async () => { await Task.Delay(500); told = false; Push(); }); }
    static void Push() { Shell.Tell("downloads", Show()); }
    public static object Show() { return list.Take(40).Select(d => new { d.id, d.name, d.host, d.state, d.why, d.at, d.got, d.all, speed = (long)d.speed, there = d.state != "done" || File.Exists(d.path), risky = risky.Contains(Path.GetExtension(d.name).ToLowerInvariant()) }).ToArray(); }
    public static void Do(string id, string what)
    {
        if (what == "clear") { list.RemoveAll(x => x.state != "going" && x.state != "paused"); Push(); return; } var d = list.First(x => x.id == id);
        if (what == "pause") d.op.Pause(); else if (what == "go") d.op.Resume(); else if (what == "stop") d.op.Cancel(); else if (what == "again") Engine.Add(d.url, Engine.Current, null, true, null); else if (what == "drop") { list.Remove(d); Push(); }
        else if (!Base.Trial && File.Exists(d.path)) { if (what == "open") Process.Start(new ProcessStartInfo(d.path) { UseShellExecute = true }); else if (what == "show") Process.Start("explorer.exe", "/select,\"" + d.path + "\""); }
    }
    static async Task<bool> Hand(Page p, string url, string name) { var r = await KDown.Ask("add", new { url, name, page = p.Url, cookies = await Cookies(p, url), headers = new Dictionary<string, object> { { "User-Agent", p.web.Settings.UserAgent } } }); return Base.Yes(r, "ok"); }
    static async Task<object> Cookies(Page p, string url) { var l = await p.web.CookieManager.GetCookiesAsync(url); return l.Select(c => new { name = c.Name, value = c.Value, domain = c.Domain, path = c.Path, secure = c.IsSecure, httpOnly = c.IsHttpOnly, session = c.IsSession, hostOnly = !c.Domain.StartsWith(".") }).ToArray(); }
    public static async Task<object> Send(Page p, string url) { bool ok = await Hand(p, url, null); return new { ok }; }
}

// KDownloader beside us: its downloads, and the switches of the clean web (one set for every browser on this PC)
static class KDown
{
    static string Folder { get { string own = Path.Combine(Base.Here, "KDownloader"); if (File.Exists(Path.Combine(own, "KDownloader.exe"))) return own; if (Base.Trial) return Environment.GetEnvironmentVariable("KLADDS_BROWSER_KDOWN"); try { string e = Base.Str(Base.Parse(File.ReadAllText(Path.Combine(Base.Family, "kdownloader.json"))), "exe"); if (e != null && File.Exists(e)) return Path.GetDirectoryName(e); } catch { } return null; } }
    static string found; static bool looked; static string At { get { if (!looked) { looked = true; found = Folder; } return found; } }
    public static bool Here { get { return At != null; } } public static string Extension { get { string f = At == null ? null : Path.Combine(At, "extension"); return f != null && File.Exists(Path.Combine(f, "manifest.json")) ? f : null; } }
    static DateTime woke;
    public static Task<object> Ask(string path, object d) { if (At == null) throw new Exception("KDownloader is not here."); string body = Base.Json(d ?? new { }); return Task.Run<object>(() => { try { return Post(path, body); } catch (WebException) { if (Base.Trial || (DateTime.Now - woke).TotalSeconds < 30) throw; } catch (IOException) { if (Base.Trial) throw; } woke = DateTime.Now; Process.Start(Path.Combine(At, "KDownloader.exe"), "--resident").Dispose(); for (int i = 0; i < 20; i++) { System.Threading.Thread.Sleep(250); try { return Post(path, body); } catch (WebException) { } catch (IOException) { } } throw new Exception("KDownloader does not answer."); }); }
    static object Post(string path, string body) { var k = File.ReadAllText(Path.Combine(At, "data", "key.txt")).Split('|'); var q = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + k[1] + "/" + path); q.Method = "POST"; q.Proxy = null; q.Timeout = 8000; q.Headers["X-Takeover-Key"] = k[0]; var b = Encoding.UTF8.GetBytes(body); q.ContentLength = b.Length; using (var s = q.GetRequestStream()) s.Write(b, 0, b.Length); using (var r = q.GetResponse()) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) { var o = Base.Parse(s.ReadToEnd()); string bad = Base.Str(o, "error"); if (bad != null) throw new Exception(bad); return o; } }
}
