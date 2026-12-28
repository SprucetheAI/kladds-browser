// Small things every part uses: where data lies, JSON, safe files, sealing for this Windows user, Windows' own SQLite.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

[assembly: AssemblyTitle("Kladds Browser")]
[assembly: AssemblyProduct("Kladds Browser")]
[assembly: AssemblyVersion(Base.Version + ".0.0")]
[assembly: AssemblyFileVersion(Base.Version + ".0.0")]

static class Base
{
    public const string Version = "0.1";
    public static readonly string Exe = Assembly.GetExecutingAssembly().Location, Here = Path.GetDirectoryName(Exe);
    // a trial never touches the real data, the registry or the family's files; its window cannot take the focus
    public static readonly bool Trial = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KLADDS_BROWSER_TRIAL"));
    public static readonly string Data = Trial ? Path.GetFullPath(Environment.GetEnvironmentVariable("KLADDS_BROWSER_TRIAL")) : Path.Combine(Here, "data");
    public static readonly string Family = Trial ? Path.Combine(Data, "family") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".kladds");
    static readonly object gate = new object();
    public static SynchronizationContext Ui = null;

    // never an address, a title or anything typed: only what went wrong
    public static void Log(string s) { try { lock (gate) { Directory.CreateDirectory(Data); string f = Path.Combine(Data, "log.txt"); if (File.Exists(f) && new FileInfo(f).Length > 1 << 20) { File.Delete(f + ".1"); File.Move(f, f + ".1"); } File.AppendAllText(f, DateTime.Now.ToString("s") + " " + s + "\r\n"); } } catch { } }
    public static void OnUi(Action a) { Ui.Post(delegate { try { a(); } catch (Exception x) { Log("ui " + x); } }, null); }

    static JavaScriptSerializer Js() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 }; }
    public static string Json(object o) { return Js().Serialize(o); }
    public static object Parse(string s) { return Js().DeserializeObject(s); }
    public static object Get(object d, string k) { var m = d as IDictionary<string, object>; object v; return m != null && m.TryGetValue(k, out v) ? v : null; }
    public static string Str(object d, string k) { object v = Get(d, k); return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture); }
    public static double Num(object d, string k) { object v = Get(d, k); if (v == null) return 0; try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return 0; } }
    public static bool Yes(object d, string k) { object v = Get(d, k); return v is bool && (bool)v; }
    public static object[] List(object d, string k) { var v = Get(d, k) as IEnumerable; return v == null || v is string ? new object[0] : v.Cast<object>().ToArray(); }
    public static Dictionary<string, object> Map(params object[] kv) { var m = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) m[(string)kv[i]] = kv[i + 1]; return m; }

    // written beside the old file and swapped in, so a power cut leaves the old one or the new one, never half
    public static void Save(string path, byte[] b)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)); string t = path + ".new";
        using (var f = new FileStream(t, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(b, 0, b.Length); f.Flush(true); }
        if (File.Exists(path)) File.Replace(t, path, path + ".bak", true); else File.Move(t, path);
    }
    public static void Save(string path, string s) { Save(path, new UTF8Encoding(false).GetBytes(s)); }
    // the file, or the copy kept beside it if the file cannot be read as JSON
    public static object Load(string path) { foreach (var p in new[] { path, path + ".bak" }) try { if (File.Exists(p)) return Parse(File.ReadAllText(p, Encoding.UTF8)); } catch (Exception x) { Log("load " + Path.GetFileName(p) + ": " + x.Message); } return null; }

    static readonly byte[] Salt = Encoding.ASCII.GetBytes("Kladds Browser v1");
    public static byte[] Seal(byte[] b) { return ProtectedData.Protect(b, Salt, DataProtectionScope.CurrentUser); }
    public static byte[] Unseal(byte[] b) { return ProtectedData.Unprotect(b, Salt, DataProtectionScope.CurrentUser); }

    public static byte[] Bytes(string name) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) { if (s == null) return null; var b = new byte[s.Length]; int n = 0; while (n < b.Length) { int g = s.Read(b, n, b.Length - n); if (g == 0) break; n += g; } return b; } }
    public static string Text(string name) { var b = Bytes(name); return b == null ? null : Encoding.UTF8.GetString(b).TrimStart('\uFEFF'); }
    public static string Id() { var b = new byte[6]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b); return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
    public static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }
}

// winsqlite3 is part of Windows 10 and 11. One connection, one lock.
sealed class Sql : IDisposable
{
    const string D = "winsqlite3.dll"; const CallingConvention C = CallingConvention.StdCall;
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr st, IntPtr tail);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_step(IntPtr st);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_finalize(IntPtr st);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_bind_text(IntPtr st, int i, byte[] s, int n, IntPtr free);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_bind_int64(IntPtr st, int i, long v);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_bind_null(IntPtr st, int i);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_column_count(IntPtr st);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_column_type(IntPtr st, int i);
    [DllImport(D, CallingConvention = C)] static extern long sqlite3_column_int64(IntPtr st, int i);
    [DllImport(D, CallingConvention = C)] static extern double sqlite3_column_double(IntPtr st, int i);
    [DllImport(D, CallingConvention = C)] static extern IntPtr sqlite3_column_text(IntPtr st, int i);
    [DllImport(D, CallingConvention = C)] static extern int sqlite3_column_bytes(IntPtr st, int i);
    [DllImport(D, CallingConvention = C)] static extern IntPtr sqlite3_errmsg(IntPtr db);
    IntPtr db; readonly object gate = new object();
    static byte[] Z(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
    public Sql(string file, bool readOnly) { if (!readOnly) Directory.CreateDirectory(Path.GetDirectoryName(file)); int r = sqlite3_open_v2(Z(file), out db, readOnly ? 1 : 6, IntPtr.Zero); if (r != 0) { Dispose(); throw new Exception("database " + r); } sqlite3_busy_timeout(db, 3000); if (!readOnly) { Run("pragma journal_mode=wal"); Run("pragma synchronous=normal"); } }
    // values are always bound, never pasted into the text; blobs come back as text
    public List<object[]> Run(string sql, params object[] args)
    {
        lock (gate)
        {
            IntPtr st; if (db == IntPtr.Zero) throw new Exception("database closed"); if (sqlite3_prepare_v2(db, Z(sql), -1, out st, IntPtr.Zero) != 0) throw new Exception("database: " + Marshal.PtrToStringAnsi(sqlite3_errmsg(db)));
            try
            {
                for (int i = 0; i < args.Length; i++) { object a = args[i]; if (a == null) sqlite3_bind_null(st, i + 1); else if (a is long || a is int || a is bool) sqlite3_bind_int64(st, i + 1, Convert.ToInt64(a)); else { var b = Encoding.UTF8.GetBytes(Convert.ToString(a, CultureInfo.InvariantCulture)); sqlite3_bind_text(st, i + 1, b.Length == 0 ? new byte[1] : b, b.Length, new IntPtr(-1)); } }
                var rows = new List<object[]>(); int r;
                while ((r = sqlite3_step(st)) == 100) { var row = new object[sqlite3_column_count(st)]; for (int i = 0; i < row.Length; i++) { int t = sqlite3_column_type(st, i); if (t == 1) row[i] = sqlite3_column_int64(st, i); else if (t == 2) row[i] = sqlite3_column_double(st, i); else if (t != 5) { var p = sqlite3_column_text(st, i); var b = new byte[sqlite3_column_bytes(st, i)]; if (b.Length > 0) Marshal.Copy(p, b, 0, b.Length); row[i] = Encoding.UTF8.GetString(b); } } rows.Add(row); }
                if (r != 101) throw new Exception("database: " + Marshal.PtrToStringAnsi(sqlite3_errmsg(db))); return rows;
            }
            finally { sqlite3_finalize(st); }
        }
    }
    public void Dispose() { lock (gate) if (db != IntPtr.Zero) { sqlite3_close_v2(db); db = IntPtr.Zero; } }
}
