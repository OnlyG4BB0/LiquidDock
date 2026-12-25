using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

sealed class AppWin { public IntPtr H; public string Exe, Aumid; public RECT Rc; public bool Min; }

static class Shell {
    public static uint Me { get { return me; } } static readonly uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id; static Guid iidStore = new Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");
    static PKEY kTarget = new PKEY { id = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), pid = 2 }; // eseguibile a cui punta un'app dell'elenco
    static PKEY kAumid = new PKEY { id = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };

    public static bool Cloaked(IntPtr h) { int c; return N.DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0; }
    static bool IsApp(IntPtr h) {
        if (!N.IsWindowVisible(h) || N.GetWindowTextLengthW(h) == 0) return false; long ex = N.GetWindowLongPtr(h, -20).ToInt64(); bool force = (ex & 0x40000) != 0;
        if (!force && ((ex & 0x80) != 0 || (ex & 0x8000000) != 0 || N.GetWindow(h, 4) != IntPtr.Zero)) return false; if (Cloaked(h)) return false;
        uint pid; N.GetWindowThreadProcessId(h, out pid); if (pid == me) return false; string c = N.Cls(h); return c != "Progman" && c != "WorkerW" && c != "Shell_TrayWnd" && c != "Shell_SecondaryTrayWnd" && c != "Windows.UI.Core.CoreWindow";
    }
    public static List<AppWin> List(bool full = true) { // full = false: servono solo le posizioni
        var r = new List<AppWin>(); N.EnumProc cb = (h, l) => {
            try { if (IsApp(h)) { var w = new AppWin { H = h, Exe = full ? ExeOf(h) : "", Aumid = full ? AumidOf(h) : "", Min = N.IsIconic(h) }; if (N.DwmGetRect(h, 9, out w.Rc, 16) != 0) N.GetWindowRect(h, out w.Rc); r.Add(w); } } catch (Exception e) { Log.Write(e); }
            return true; };
        N.EnumWindows(cb, IntPtr.Zero); GC.KeepAlive(cb); return r;
    }
    // Programma aperto con un altro account (l'amministratore, su un PC dove chi lo usa non lo e'): Windows nega l'accesso, ma il percorso lo dice lo stesso.
    static readonly bool deny = Environment.GetEnvironmentVariable("LD_NEGATO") == "1"; // per le prove: come se fossero tutti cosi'
    static string Denied(uint pid) {
        IntPtr b = Marshal.AllocHGlobal(2048); try {
            var q = new PIDNAME { pid = (IntPtr)(int)pid, max = 2046, name = b }; if (N.NtQuerySystemInformation(88, ref q, Marshal.SizeOf(typeof(PIDNAME)), IntPtr.Zero) != 0 || q.len == 0) return ""; string s = Marshal.PtrToStringUni(b, q.len / 2);
            foreach (var d in Environment.GetLogicalDrives()) { var t = new StringBuilder(300); string c = d.Substring(0, 2); if (N.QueryDosDeviceW(c, t, 300) != 0 && s.StartsWith(t + "\\", StringComparison.OrdinalIgnoreCase)) return c + s.Substring(t.Length); } return "";
        } finally { Marshal.FreeHGlobal(b); }
    }
    public static string ExeOf(IntPtr h) { uint pid; N.GetWindowThreadProcessId(h, out pid); return ExeOfPid(pid); }
    public static string ExeOfPid(uint pid) { IntPtr p = deny ? IntPtr.Zero : N.OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return Denied(pid); try { var s = new StringBuilder(1024); int n = 1024; return N.QueryFullProcessImageNameW(p, 0, s, ref n) ? s.ToString() : ""; } finally { N.CloseHandle(p); } }
    static string Read(IPropertyStore s, PKEY k) { if (s == null) return ""; try { PROPVAR v; if (s.GetValue(ref k, out v) != 0) return ""; string t = v.vt == 31 && v.p != IntPtr.Zero ? Marshal.PtrToStringUni(v.p) : ""; N.PropVariantClear(ref v); return t; } finally { Marshal.ReleaseComObject(s); } }
    public static string TargetOf(string parse) { IPropertyStore s; return N.SHGetPropertyStoreFromParsingName(parse, IntPtr.Zero, 0, ref iidStore, out s) == 0 ? Read(s, kTarget) : ""; }
    public static string AumidOf(IntPtr h) { // le app dello Store con finestra classica hanno l'identita' sul processo, non sulla finestra
        IPropertyStore s; string a = N.SHGetPropertyStoreForWindow(h, ref iidStore, out s) == 0 ? Read(s, kAumid) : ""; if (a.Length > 0) return a;
        uint pid; N.GetWindowThreadProcessId(h, out pid); IntPtr p = N.OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return ""; try { var b = new StringBuilder(256); int n = 256; return N.GetApplicationUserModelId(p, ref n, b) == 0 ? b.ToString() : ""; } finally { N.CloseHandle(p); }
    }
    public static void Link(string lnk, out string exe, out string aumid) {
        exe = ""; aumid = ""; IPropertyStore s; if (N.SHGetPropertyStoreFromParsingName(lnk, IntPtr.Zero, 0, ref iidStore, out s) == 0) aumid = Read(s, kAumid);
        object o = new ShellLink(); try { if (((IPersistFile)o).Load(lnk, 0) == 0) { var b = new StringBuilder(1024); if (((IShellLinkW)o).GetPath(b, 1024, IntPtr.Zero, 0) == 0) exe = b.ToString(); } } finally { Marshal.ReleaseComObject(o); }
    }
    public static bool Fullscreen(IntPtr h) {
        if (h == IntPtr.Zero || h == N.GetShellWindow() || !N.IsWindowVisible(h)) return false; string c = N.Cls(h); if (c == "Progman" || c == "WorkerW" || c == "Windows.UI.Core.CoreWindow" || c == "XamlExplorerHostIslandWindow" || c == "MultitaskingViewFrame") return false; uint pid; N.GetWindowThreadProcessId(h, out pid); if (pid == me) return false;
        RECT r; if (!N.GetWindowRect(h, out r)) return false; var s = App.Screen; if (r.l > s.l || r.t > s.t || r.r < s.r || r.b < s.b) return false;
        long st = N.GetWindowLongPtr(h, -16).ToInt64(); return !((st & 0xC00000) == 0xC00000 && N.IsZoomed(h));
    }
    // Avvia tramite Explorer: niente componenti della shell caricati qui, e le app partono con i permessi normali dell'utente.
    public static void Run(string target) { Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + target.Replace("\"", "") + "\""); }
    // Come amministratore: se ne occupa un processo a parte, perche' la richiesta di Windows blocca chi la fa finche' non si risponde.
    public static void Admin(string target) { Self("--admin \"" + target.Replace("\"", "") + "\""); }
    // Possono partire come amministratore i programmi classici e le app dello Store fatte allo stesso modo (HostEnvironment 2), non quelle che girano isolate (1).
    static PKEY kHost = new PKEY { id = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 14 };
    static bool Runs(string f) { foreach (var x in new[] { ".exe", ".msc", ".bat", ".cmd" }) if (f.EndsWith(x, StringComparison.OrdinalIgnoreCase)) return true; return false; }
    public static bool CanAdmin(string parse) { string exe; return CanAdmin(parse, out exe); }
    public static bool CanAdmin(string parse, out string exe) {
        exe = parse; string id; if (parse.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase)) return false; // Esplora file resta comunque con i permessi normali
        if (!parse.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) { if (parse.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) Link(parse, out exe, out id); return Runs(exe); }
        exe = ""; IPropertyStore s; if (N.SHGetPropertyStoreFromParsingName(parse, IntPtr.Zero, 0, ref iidStore, out s) != 0) return false; PROPVAR v; bool host = s.GetValue(ref kHost, out v) == 0 && v.vt == 19 && (v.p.ToInt64() & 0xFFFFFFFF) == 2; exe = Read(s, kTarget); return exe.Length > 0 ? Runs(exe) && !exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase) : host;
    }
    public static bool Elevated(IntPtr h) { uint pid; N.GetWindowThreadProcessId(h, out pid); IntPtr p = N.OpenProcess(0x1000, false, pid), t; if (p == IntPtr.Zero) return true; int v = 0, r; bool ok = N.OpenProcessToken(p, 8, out t); if (ok) { N.GetTokenInformation(t, 20, out v, 4, out r); N.CloseHandle(t); } N.CloseHandle(p); return !ok || v != 0; }
    public static void Reveal(string exe) { Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,\"" + exe + "\""); }
    public static void Tool(string exe, string args) { Start(Path.Combine(Environment.SystemDirectory, exe), args); }
    public static bool Self(string args) { return Start(System.Reflection.Assembly.GetExecutingAssembly().Location, args); }
    static bool Start(string exe, string args) {
        N.AllowSetForegroundWindow(0xFFFFFFFF); var s = new STARTUP { cb = Marshal.SizeOf(typeof(STARTUP)) }; PROCINFO p; if (!N.CreateProcessW(exe, new StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ref s, out p)) { Log.Write("avvio non riuscito: " + exe + " " + args + " (" + Marshal.GetLastWin32Error() + ")"); return false; }
        N.CloseHandle(p.p); N.CloseHandle(p.t); return true;
    }
    public static string Describe(string exe) { if (exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase)) return "Esplora file"; try { var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe); if (!string.IsNullOrWhiteSpace(v.FileDescription)) return v.FileDescription.Trim(); } catch { } return Path.GetFileNameWithoutExtension(exe); }
    // Le finestre aperte come amministratore rifiutano ShowWindow: si usa il comando di sistema.
    public static void Activate(IntPtr h) { if (N.IsIconic(h) && !N.ShowWindowAsync(h, 9)) N.PostMessageW(h, 0x112, (IntPtr)0xF120, IntPtr.Zero); IntPtr p = N.GetLastActivePopup(h); App.Focus(p != IntPtr.Zero && N.IsWindowVisible(p) ? p : h); } // se c'e' una finestra di dialogo aperta va in primo piano quella
    public static void Minimize(IntPtr h) { if (!N.ShowWindowAsync(h, 6)) N.PostMessageW(h, 0x112, (IntPtr)0xF020, IntPtr.Zero); }
}

// Volume, rete e batteria per la zona di stato.
static class Status {
    public static float Vol = -1; public static bool Mute, Ac, HasBattery, Online, Wifi; public static int Battery; static IAudioEndpointVolume ep; static int age; static Guid none = Guid.Empty;
    static volatile bool netDirty = true;
    static Status() { System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (s, e) => netDirty = true; }
    static IAudioEndpointVolume Endpoint(bool fresh) {
        if (ep != null && !fresh) return ep; if (ep != null) { Marshal.ReleaseComObject(ep); ep = null; } IMMDevice d = null; object en = null;
        try { en = new MMDeviceEnumerator(); if (((IMMDeviceEnumerator)en).GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null) return null; var iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A"); object o; if (d.Activate(ref iid, 1, IntPtr.Zero, out o) == 0) { ep = (IAudioEndpointVolume)o; epAt = Environment.TickCount; } }
        catch (Exception e) { Log.Write(e); } finally { if (d != null) Marshal.ReleaseComObject(d); if (en != null) Marshal.ReleaseComObject(en); } return ep;
    }
    // I comandi agiscono sull'uscita di adesso: se si sono appena collegate le cuffie, quella tenuta da parte e' ancora la vecchia.
    static int epAt; static IAudioEndpointVolume Now() { return Endpoint((uint)(Environment.TickCount - epAt) > 1000); }
    public static void Renew() { age = 0; }
    public static bool Poll() {
        float v = -1; bool m = false; var e = Endpoint(age++ % 8 == 0); if (e != null && (e.GetScalar(out v) != 0 || e.GetMute(out m) != 0)) v = -1; POWER p; N.GetSystemPowerStatus(out p); bool bat = (p.flag & 128) == 0 && p.pct <= 100, ac = p.ac == 1;
        bool on = Online, wf = Wifi; if (netDirty || age % 64 == 1) { netDirty = false; Net(out on, out wf); }
        bool ch = Math.Abs(v - Vol) > .004 || m != Mute || bat != HasBattery || ac != Ac || p.pct != Battery || on != Online || wf != Wifi; Vol = v; Mute = m; HasBattery = bat; Ac = ac; Battery = p.pct; Online = on; Wifi = wf; Capturer.OnBattery = bat && !ac; return ch;
    }
    static void Net(out bool on, out bool wifi) {
        on = wifi = false; try { foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()) { if (n.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up || n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue; if (n.GetIPProperties().GatewayAddresses.Count == 0) continue; on = true; if (n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) wifi = true; } } catch (Exception e) { Log.Write(e); }
    }
    public static void SetVol(float v) { var e = Now(); if (e == null) return; v = Math.Max(0, Math.Min(1, v)); e.SetScalar(v, ref none); if (v > 0) e.SetMute(false, ref none); Vol = v; Mute = false; }
    // Rotella: si parte dal livello vero dell'uscita di adesso (le cuffie appena collegate ne hanno un altro) e, se e' muta, abbassare non la riaccende.
    public static void Turn(float d) { var e = Now(); float v; bool m; if (e == null || e.GetScalar(out v) != 0 || e.GetMute(out m) != 0) return; if (m && d < 0) { Vol = v; Mute = true; return; } SetVol((Math.Abs(v - Vol) < .01f ? Vol : v) + d); } // sotto l'1% e' solo un arrotondamento: si tiene il valore preciso, cosi' i piccoli scatti del touchpad si sommano
    public static void Nudge(float d) { var e = Now(); if (e == null) return; float v; if (e.GetScalar(out v) != 0) { e = Endpoint(true); if (e == null || e.GetScalar(out v) != 0) return; } bool m; e.GetMute(out m); v = Math.Max(0, Math.Min(1, (float)Math.Round(v * 50) / 50 + d)); e.SetScalar(v, ref none); if (d > 0 && m) { e.SetMute(false, ref none); m = false; } Vol = v; Mute = m; }
    static IntPtr lcd = (IntPtr)(-1);
    public static float GetBright() { if (lcd == (IntPtr)(-1)) lcd = N.CreateFileW(@"\\.\LCD", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (lcd == (IntPtr)(-1)) return -1; var o = new byte[3]; int n; if (!N.DeviceIoControl(lcd, 0x230498, null, 0, o, 3, out n, IntPtr.Zero) || n < 3) return -1; return (o[0] == 2 ? o[2] : o[1]) / 100f; }
    public static float SetBright(float v) { v = Math.Max(.02f, Math.Min(1, v)); byte p = (byte)Math.Round(v * 100); int n; if (lcd == (IntPtr)(-1)) GetBright(); if (lcd != (IntPtr)(-1)) N.DeviceIoControl(lcd, 0x23049C, new byte[] { 3, p, p }, 3, null, 0, out n, IntPtr.Zero); return v; }
    public static void ToggleMute() { var e = Now(); bool m; if (e == null || e.GetMute(out m) != 0) return; e.SetMute(!m, ref none); Mute = !m; }
}
