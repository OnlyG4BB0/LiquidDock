using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

// Memoria delle posizioni delle icone del desktop. Windows a volte le perde al riavvio o quando cambia lo schermo.
// Il lavoro lo fa un processo a parte (--scrivania) che si apre, controlla e si chiude: parlare con Explorer costa memoria che cosi' non resta nel Dock.
//   avvio    il Dock e' appena partito o Explorer si e' riavviato: se il desktop e' nuovo si rimettono le icone, altrimenti si fotografano
//   schermo  e' cambiata la risoluzione o sono cambiati i monitor: si rimettono le icone com'erano l'ultima volta su questi schermi
//   ricorda  le icone si sono mosse mentre il desktop era in funzione: le ha spostate la persona, si fotografano
static class Desk {
    public const string MX = @"Local\LiquidDockScrivania"; const int YOUNG = 300, SETTLE = 60; // secondi
    static readonly UTF8Encoding utf = new UTF8Encoding(false); static readonly CultureInfo ci = CultureInfo.InvariantCulture;
    static string F { get { return Path.Combine(Log.Dir, "desktop.txt"); } }
    sealed class Shot { public string Key; public readonly Dictionary<string, POINT> At = new Dictionary<string, POINT>(StringComparer.OrdinalIgnoreCase); }
    sealed class Ico { public string Name; public IntPtr Id; public POINT P; }
    static readonly List<Shot> shots = new List<Shot>(); static string owner = ""; // owner: l'Explorer che era in funzione all'ultima foto

    public static void Forget() { try { File.Delete(F); } catch (Exception e) { Log.Write(e); } }
    public static int Serve(string mode) {
        using (new Timer(o => { Log.Write("icone del desktop: Explorer non risponde"); Environment.Exit(3); }, null, 150000, -1)) using (var mx = new Mutex(false, MX)) {
            try { if (!mx.WaitOne(100000)) return 0; } catch (AbandonedMutexException) { }
            try { return Work(mode); } finally { mx.ReleaseMutex(); }
        }
    }
    static int Work(string mode) {
        Config.Load(); if (!Config.Desk) return 0; Load();
        IFolderView2 v = null; IShellFolder f = null; List<Ico> now = null; string id = ""; DateTime born = DateTime.MinValue; int max = mode == "ricorda" ? 3 : 40; // all'accesso il desktop puo' non essere ancora pronto
        for (int i = 0; ; i++) { if (Explorer(out id, out born) && Open(out v, out f) && (now = Read(v, f)) != null && now.Count > 0) break; if (i == max) return 0; Thread.Sleep(1000); }
        uint fl; if (v.GetCurrentFolderFlags(out fl) != 0) return 0; string key = Stable(); bool fresh = id != owner && Age(born) < YOUNG;
        bool fix = (fl & 1) == 0 && shots.Count > 0 && (fresh || mode == "schermo" && (id == owner || shots[0].Key != key)); // con "Disponi icone automaticamente" le posizioni le decide Windows: si fotografano soltanto
        if (fix) { var old = Near(key, now); if (old != null && !Restore(v, f, old, (fl & 4) != 0, ref born)) return Monitors() != key && left-- > 0 ? Work(mode) : 1; } // non riuscito: la foto buona resta com'e'
        if (fix && Monitors() != key && left-- > 0) return Work(mode); // solo se si stava rimettendo a posto: con "ricorda" si fotograferebbe il disordine
        if ((now = Sure(v, f)) == null || now.Count == 0 || Monitors() != key) return 0; string again; if (!Explorer(out again, out born) || again != id) return 0; // nel frattempo e' cambiato qualcosa: ci pensera' il prossimo giro
        Config.Load(); if (Config.Desk) Save(key, id, now); return 0;
    }
    static int left = 3;
    // Il PC si sta spegnendo: ultima foto, al massimo due secondi. Senza, un'icona spostata un attimo prima tornerebbe indietro all'accesso dopo.
    public static void Last() {
        var t = new Thread(() => { try { using (var mx = new Mutex(false, MX)) {
            try { if (!mx.WaitOne(1000)) return; } catch (AbandonedMutexException) { }
            try {
                Load(); IFolderView2 v; IShellFolder f; string id, key = Monitors(); DateTime b; List<Ico> now; if (!Explorer(out id, out b) || id != owner || !Open(out v, out f)) return;
                if ((now = Read(v, f)) == null || now.Count == 0 || Monitors() != key) return; Save(key, id, now);
            } finally { mx.ReleaseMutex(); }
        } } catch (Exception e) { Log.Write(e); } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(2000);
    }
    static Shot Find(string key) { return shots.Find(s => s.Key == key); }
    // L'orologio puo' essere corretto dopo l'accesso: Explorer non puo' essere piu' vecchio dell'accensione del PC.
    static double Age(DateTime born) { double a = (DateTime.UtcNow - born).TotalSeconds; ulong t; if (a < 0) a = run.Elapsed.TotalSeconds; return QueryUnbiasedInterruptTime(out t) ? Math.Min(a, t / 1e7) : a; }
    static readonly System.Diagnostics.Stopwatch run = System.Diagnostics.Stopwatch.StartNew(); [DllImport("kernel32")] static extern bool QueryUnbiasedInterruptTime(out ulong t);
    // La foto piu' recente di questi schermi. Se allora lo spazio utile era diverso (un'altra barra, il Dock sempre visibile) si riporta in proporzione, come fa Explorer.
    static Shot Near(string key, List<Ico> now) {
        string z = Screens(key); Shot o = shots.Find(t => Screens(t.Key) == z), e = Find(key); if (key.Length == 0 || o == null || o == e) return e;
        string[] a = o.Key.Split(';'), b = key.Split(';'); int vx = N.GetSystemMetrics(76), vy = N.GetSystemMetrics(77); var r = new Shot { Key = key };
        foreach (var p in o.At) {
            POINT q = p.Value, w; int x = q.x + vx, y = q.y + vy;
            for (int i = 0; i < a.Length; i++) { int[] m = Nums(a[i]), n = Nums(b[i]); if (x < m[0] || x >= m[2] || y < m[1] || y >= m[3]) continue; q = new POINT(n[4] + (x - m[4]) * (n[6] - n[4]) / (m[6] - m[4]) - vx, n[5] + (y - m[5]) * (n[7] - n[5]) / (m[7] - m[5]) - vy); break; }
            if (e != null && e.At.TryGetValue(p.Key, out w) && Close(w, q)) q = w; r.At[p.Key] = q; // stessa posizione ma misurata, non calcolata
        }
        foreach (var i in now) { POINT q; if (r.At.TryGetValue(i.Name, out q) && Close(i.P, q)) r.At[i.Name] = i.P; } return r;
    }
    static int[] Nums(string m) { return Array.ConvertAll(m.Substring(m.IndexOf(':') + 1).Replace('/', ',').Split(','), q => int.Parse(q, ci)); }
    static bool Close(POINT a, POINT b) { return Math.Abs(a.x - b.x) < 24 && Math.Abs(a.y - b.y) < 24; }

    // Rimette a posto e resta a guardare finche' il desktop non si e' assestato: subito dopo l'accesso Explorer puo' riordinare ancora.
    static bool Restore(IFolderView2 v, IShellFolder f, Shot s, bool grid, ref DateTime born) {
        int calm = 0, moved = 0; bool ok = true, held = false; string key = s.Key; var times = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var seen = new List<string>();
        while (true) {
            var now = Sure(v, f); if (now == null) return false; POINT sp; if (v.GetSpacing(out sp) != 0 || sp.x < 8 || sp.y < 8) sp = new POINT(App.Dip(76), App.Dip(104));
            var go = new List<Ico>(); var to = new List<POINT>();
            POINT cell = grid ? sp : new POINT(10, 10); bool hand = moved > 0 || calm > 0 && now.TrueForAll(q => { POINT a; uint b; return !s.At.TryGetValue(q.Name, out a) || !Far(q.P, a, cell) || v.GetSelectionState(q.Id, out b) == 0 && (b & 1) != 0; }); // al giro prima era tutto a posto e ora sono altrove solo icone selezionate
            var off = now.FindAll(q => { POINT a; return s.At.TryGetValue(q.Name, out a) && Far(q.P, a, cell); }); bool few = moved == 0 && calm > 0 && now.Count > 4 && off.Count <= 2 && off.TrueForAll(q => seen.Contains(q.Name)); // oppure se ne sono mosse una o due che al giro prima c'erano: Windows ne sposta molte insieme
            foreach (var i in now) { POINT p; if (!s.At.TryGetValue(i.Name, out p) || !Far(i.P, p, cell)) continue; uint st; if (few || hand && v.GetSelectionState(i.Id, out st) == 0 && (st & 1) != 0) { s.At[i.Name] = i.P; continue; } go.Add(i); to.Add(p); } // gia' rimessa e ora selezionata altrove: l'ha spostata la persona
            Unstack(now, s, sp, go, to);
            for (int i = go.Count - 1; i >= 0; i--) { int n; times.TryGetValue(go[i].Name, out n); if (n < 4) { times[go[i].Name] = n + 1; continue; } held = true; s.At[go[i].Name] = go[i].P; go.RemoveAt(i); to.RemoveAt(i); } // Windows la tiene altrove: si accetta e si continua a guardare le altre
            if (go.Count == 0) { if (++calm >= 2 && Age(born) >= SETTLE) break; }
            else {
                calm = 0; var ids = new IntPtr[go.Count]; for (int i = 0; i < ids.Length; i++) ids[i] = go[i].Id;
                ok = v.SelectAndPositionItems((uint)ids.Length, ids, to.ToArray(), 0x80) == 0; if (ok) moved += ids.Length;
            }
            seen = now.ConvertAll(q => q.Name); Free(now); Thread.Sleep(1500); if (Monitors() != key || !File.Exists(F)) return false; // file cancellato: la funzione e' stata spenta
        }
        if (moved > 0) Log.Write("icone del desktop rimesse a posto: " + moved + (held ? " (Windows ne tiene alcune altrove)" : "")); return ok;
    }
    // Le icone nuove, senza una posizione ricordata, non devono finire sotto quelle che tornano al loro posto.
    static void Unstack(List<Ico> now, Shot s, POINT sp, List<Ico> go, List<POINT> to) {
        var busy = new List<POINT>(); foreach (var i in now) { POINT p; if (s.At.TryGetValue(i.Name, out p)) busy.Add(p); } var home = Primary();
        foreach (var i in now) {
            if (s.At.ContainsKey(i.Name)) continue; if (!busy.Exists(b => Over(b, i.P, sp))) { busy.Add(i.P); continue; } bool done = false;
            for (int x = home.l + Mod(i.P.x - home.l, sp.x); x + sp.x <= home.r && !done; x += sp.x) for (int y = home.t + Mod(i.P.y - home.t, sp.y); y + sp.y * 4 / 5 <= home.b; y += sp.y) { var p = new POINT(x, y); if (busy.Exists(b => Over(b, p, sp))) continue; go.Add(i); to.Add(p); busy.Add(p); done = true; break; }
        }
    }
    static int Mod(int a, int b) { return (a % b + b) % b; }
    static bool Over(POINT a, POINT b, POINT sp) { return Math.Abs(a.x - b.x) < sp.x * .7 && Math.Abs(a.y - b.y) < sp.y * .7; }
    static bool Far(POINT a, POINT b, POINT cell) { return Math.Abs(a.x - b.x) > cell.x * .6 || Math.Abs(a.y - b.y) > cell.y * .6; } // con "Allinea alla griglia" Windows le arrotonda alla casella piu' vicina

    // --- File: una foto per ogni combinazione di schermi, la piu' recente per prima ---------------
    static void Load() {
        shots.Clear(); owner = ""; if (!File.Exists(F)) return; Shot s = null;
        foreach (var l in File.ReadAllLines(F, utf)) {
            if (l.StartsWith("explorer=", StringComparison.Ordinal)) owner = l.Substring(9); else if (l.StartsWith("[", StringComparison.Ordinal) && l.EndsWith("]", StringComparison.Ordinal)) shots.Add(s = new Shot { Key = l.Substring(1, l.Length - 2) });
            else { var c = l.Split(new[] { '\t' }, 3); int x, y; if (s != null && c.Length == 3 && int.TryParse(c[0], NumberStyles.Integer, ci, out x) && int.TryParse(c[1], NumberStyles.Integer, ci, out y)) s.At[c[2]] = new POINT(x, y); }
        }
    }
    static void Save(string key, string id, List<Ico> now) {
        var s = new Shot { Key = key }; foreach (var i in now) s.At[i.Name] = i.P; var old = Near(key, now);
        if (old != null) foreach (var p in old.At) if (!s.At.ContainsKey(p.Key) && (p.Key.StartsWith("::", StringComparison.Ordinal) || !Gone(p.Key))) s.At[p.Key] = p.Value; // esiste ma adesso non si vede: si tiene il suo posto
        shots.RemoveAll(q => q.Key == key); shots.Insert(0, s); if (shots.Count > 8) shots.RemoveRange(8, shots.Count - 8);
        var o = new List<string> { "explorer=" + id }; foreach (var q in shots) { o.Add("[" + q.Key + "]"); foreach (var p in q.At) o.Add(p.Value.x.ToString(ci) + "\t" + p.Value.y.ToString(ci) + "\t" + p.Key); }
        if (File.Exists(F) && string.Join("\n", File.ReadAllLines(F, utf)) == string.Join("\n", o)) return;
        string t = F + ".tmp"; using (var w = new FileStream(t, FileMode.Create, FileAccess.Write)) { var b = utf.GetBytes(string.Join("\r\n", o) + "\r\n"); w.Write(b, 0, b.Length); w.Flush(true); } // sul disco davvero, prima dello scambio
        if (File.Exists(F)) File.Replace(t, F, null); else File.Move(t, F);
    }

    static bool Gone(string p) { try { return Directory.Exists(Path.GetDirectoryName(p)) && !File.Exists(p) && !Directory.Exists(p); } catch (Exception) { return true; } } // se manca tutta la cartella (rete assente) non e' stata cancellata

    // --- Schermi -----------------------------------------------------------------------
    static string Stable() { string a = Monitors(); while (true) { Thread.Sleep(700); string b = Monitors(); if (a == b) return a; a = b; } }
    static string Screens(string key) { var o = new StringBuilder(); foreach (var m in key.Split(';')) o.Append(m.Split('/')[0]).Append(';'); return o.ToString(); }
    static string Monitors() {
        var o = new List<string>(); MonProc cb = (IntPtr h, IntPtr d, ref RECT r, IntPtr l) => { var i = new MONITOR { cb = Marshal.SizeOf(typeof(MONITOR)) }; if (N.GetMonitorInfoW(h, ref i)) { uint x, y; if (GetDpiForMonitor(h, 0, out x, out y) != 0) x = 96; o.Add(x + ":" + T(i.mon) + "/" + T(i.work)); } return true; };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero); GC.KeepAlive(cb); o.Sort(StringComparer.Ordinal); return string.Join(";", o);
    }
    static string T(RECT r) { return string.Format(ci, "{0},{1},{2},{3}", r.l, r.t, r.r, r.b); }
    static RECT Primary() { var i = new MONITOR { cb = Marshal.SizeOf(typeof(MONITOR)) }; N.GetMonitorInfoW(N.MonitorFromWindow(IntPtr.Zero, 1), ref i); int x = N.GetSystemMetrics(76), y = N.GetSystemMetrics(77); return new RECT { l = i.work.l - x, t = i.work.t - y, r = i.work.r - x, b = i.work.b - y }; } // le icone si contano dall'angolo in alto a sinistra di tutti gli schermi insieme
    delegate bool MonProc(IntPtr h, IntPtr d, ref RECT r, IntPtr l);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr d, IntPtr r, MonProc p, IntPtr l);
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);

    // --- Explorer ----------------------------------------------------------------------
    static bool Explorer(out string id, out DateTime born) {
        id = ""; born = DateTime.MinValue; IntPtr h = N.GetShellWindow(); if (h == IntPtr.Zero) return false; uint pid; N.GetWindowThreadProcessId(h, out pid);
        try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) { born = p.StartTime.ToUniversalTime(); long t; if (long.TryParse(Environment.GetEnvironmentVariable("LD_NATO"), out t)) born = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t); id = pid + "-" + born.Ticks.ToString(ci); return true; } } catch (Exception) { return false; } // si sta chiudendo. LD_NATO serve solo alle prove: finge un Explorer appena nato
    }
    static bool Open(out IFolderView2 v, out IShellFolder f) {
        v = null; f = null; try {
            object loc = 0, root = null, b, w, s; int h; object d = ((IShellWindows)new ShellWindows()).FindWindowSW(ref loc, ref root, 8, out h, 1); if (d == null) return false; // 8 = il desktop
            Guid top = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), br = new Guid("000214E2-0000-0000-C000-000000000046"), sf = new Guid("000214E6-0000-0000-C000-000000000046");
            if (((IServiceProvider)d).QueryService(ref top, ref br, out b) != 0 || ((IShellBrowser)b).QueryActiveShellView(out w) != 0) return false; v = (IFolderView2)w; if (v.GetFolder(ref sf, out s) != 0) return false; f = (IShellFolder)s; return true;
        } catch (COMException) { return false; } catch (InvalidCastException) { return false; }
    }
    static List<Ico> Read(IFolderView2 v, IShellFolder f) { // null = Explorer non ha risposto a tutto
        var r = new List<Ico>(); int n; if (v.ItemCount(2, out n) != 0) return null;
        for (int i = 0; i < n; i++) { var c = new Ico(); STRRET s; var b = new StringBuilder(1024); if (v.Item(i, out c.Id) != 0) { Free(r); return null; } r.Add(c); if (f.GetDisplayNameOf(c.Id, 0x8000, out s) != 0 || StrRetToBufW(ref s, c.Id, b, 1024) != 0 || v.GetItemPosition(c.Id, out c.P) != 0) { Free(r); return null; } c.Name = b.ToString(); }
        return r;
    }
    static List<Ico> Sure(IFolderView2 v, IShellFolder f) { List<Ico> r = null; for (int n = 0; n < 5 && (r = Read(v, f)) == null; n++) Thread.Sleep(400); return r; } // una risposta mancata non basta per rinunciare
    static void Free(List<Ico> l) { foreach (var i in l) if (i.Id != IntPtr.Zero) { Marshal.FreeCoTaskMem(i.Id); i.Id = IntPtr.Zero; } }
    [DllImport("shlwapi", CharSet = CharSet.Unicode)] static extern int StrRetToBufW(ref STRRET s, IntPtr pidl, StringBuilder b, int n);
}

// Dentro il Dock: ascolta la chiave in cui Explorer scrive la disposizione (nessun controllo a tempo) e chiama il processo di servizio quando serve.
sealed class DeskWatch {
    const string K = @"Software\Microsoft\Windows\Shell\Bags\1\Desktop"; static readonly string[] rank = { "", "ricorda", "avvio", "schermo" };
    readonly IntPtr h; readonly AutoResetEvent ev = new AutoResetEvent(false); RegistryKey key; RegisteredWaitHandle reg; string ask = ""; byte[] last; bool again;
    public DeskWatch(IntPtr hwnd) { h = hwnd; }
    public void Start() { if (reg != null) return; Listen(); last = Now(); reg = ThreadPool.RegisterWaitForSingleObject(ev, (o, t) => N.PostMessageW(h, App.WM_DESK, IntPtr.Zero, IntPtr.Zero), null, -1, false); Ask("avvio", 1500); }
    public void Stop() { if (reg == null) return; reg.Unregister(null); reg = null; ask = ""; N.KillTimer(h, (IntPtr)9); if (key != null) key.Dispose(); key = null; }
    public void Check() { if (reg == null || key != null) return; Listen(); if (key != null) { last = Now(); Ask("ricorda", 3000); } } // la chiave nasce la prima volta che si sposta un'icona: quello spostamento va fotografato
    public void Last() { if (reg != null && ask != "schermo") Desk.Last(); } // schermo appena cambiato: le icone non sono ancora state rimesse
    void Listen() {
        try { if (key == null) key = Registry.CurrentUser.OpenSubKey(K); if (key != null && RegNotifyChangeKeyValue(key.Handle, false, 0x10000004, ev.SafeWaitHandle, true) != 0) { key.Dispose(); key = null; } } catch (Exception e) { Log.Write(e); key = null; }
    }
    byte[] Now() { try { return key == null ? null : key.GetValue("IconLayouts") as byte[]; } catch (Exception) { return null; } }
    public void Changed() { // Explorer ha scritto qualcosa: interessa solo se sono cambiate le posizioni
        if (reg == null) return; Listen(); var b = Now(); bool same = b != null && last != null && b.Length == last.Length; for (int i = 0; same && i < b.Length; i++) same = b[i] == last[i]; last = b; if (!same) Ask("ricorda", 3000);
    }
    public void Ask(string mode, uint ms) { if (reg == null) return; if (Array.IndexOf(rank, mode) > Array.IndexOf(rank, ask)) ask = mode; N.SetTimer(h, (IntPtr)9, ms, IntPtr.Zero); }
    public void Tick() {
        N.KillTimer(h, (IntPtr)9); if (reg == null || ask.Length == 0) return; Mutex m; if (Mutex.TryOpenExisting(Desk.MX, out m)) { m.Dispose(); N.SetTimer(h, (IntPtr)9, 2000, IntPtr.Zero); return; } // ne sta gia' lavorando uno
        string a = ask; ask = ""; Shell.Self("--scrivania " + a); if (a == "avvio" && !again) { again = true; Ask(a, 160000); } else again = false; // secondo controllo, nel caso il primo sia stato interrotto
    }
    [DllImport("advapi32")] static extern int RegNotifyChangeKeyValue(Microsoft.Win32.SafeHandles.SafeRegistryHandle k, bool sub, uint filter, Microsoft.Win32.SafeHandles.SafeWaitHandle e, bool async);
}

[StructLayout(LayoutKind.Explicit, Size = 272)] struct STRRET { [FieldOffset(0)] public uint type; [FieldOffset(8)] public IntPtr p; }
[ComImport, Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")] class ShellWindows { }
[ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
interface IShellWindows { void Count(); void Item(); void NewEnum(); void Register(); void RegisterPending(); void Revoke(); void OnNavigate(); void OnActivated(); [return: MarshalAs(UnmanagedType.IDispatch)] object FindWindowSW([In] ref object loc, [In] ref object root, int cls, out int hwnd, int opt); }
[ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IServiceProvider { [PreserveSig] int QueryService(ref Guid s, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
[ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellBrowser { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); void k(); void l(); [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object v); }
[ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellFolder { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint kind, out STRRET s); }
[ComImport, Guid("1af3a467-214f-4298-908e-06b03e0b39f9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IFolderView2 {
    void a(); void b(); [PreserveSig] int GetFolder(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int Item(int i, out IntPtr pidl); [PreserveSig] int ItemCount(uint what, out int n); void c(); void d(); void e();
    [PreserveSig] int GetItemPosition(IntPtr pidl, out POINT p); [PreserveSig] int GetSpacing(out POINT p); void f(); void g(); void h();
    [PreserveSig] int SelectAndPositionItems(uint n, [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidl, [In, MarshalAs(UnmanagedType.LPArray)] POINT[] p, uint flags);
    void i(); void j(); void k(); void l(); void m(); void n(); void o(); void p(); [PreserveSig] int GetCurrentFolderFlags(out uint flags);
    void q(); void r(); void s(); void t(); void u(); void v(); void w(); [PreserveSig] int GetSelectionState(IntPtr pidl, out uint state);
}
