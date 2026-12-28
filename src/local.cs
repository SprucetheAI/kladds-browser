// Which web servers run on this PC right now: for the Develop mode. It asks Windows for the open ports and each of those once, with a short wait.
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

static class Local
{
    public static async Task<object[]> Look()
    {
        var ports = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(e => IPAddress.IsLoopback(e.Address) || e.Address.Equals(IPAddress.Any) || e.Address.Equals(IPAddress.IPv6Any)).Select(e => e.Port).Where(p => p >= 3000 && p < 10000).Distinct().OrderBy(p => p).Take(60).ToArray();
        ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 64); return (await Task.WhenAll(ports.Select(One))).Where(x => x != null).ToArray();
    }
    static async Task<object> One(int port)
    {
        try
        {
            var r = (HttpWebRequest)WebRequest.Create("http://localhost:" + port + "/"); r.Accept = "text/html"; r.UserAgent = "Kladds Browser"; r.Proxy = null; r.AllowAutoRedirect = true; r.KeepAlive = false; var got = r.GetResponseAsync(); if (await Task.WhenAny(got, Task.Delay(1200)) != got) { r.Abort(); var q = got.ContinueWith(t => { var x = t.Exception; }); return null; }
            using (var a = (HttpWebResponse)await got) { if (!(a.ContentType ?? "").StartsWith("text/html")) return null; using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) { var b = new char[16384]; int n = await s.ReadBlockAsync(b, 0, b.Length); var m = Regex.Match(new string(b, 0, n), @"<title[^>]*>([^<]{0,200})", RegexOptions.IgnoreCase); return new { port, url = "http://localhost:" + port + "/", title = m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : "" }; } }
        }
        catch (Exception) { return null; }
    }
}
