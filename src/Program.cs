using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("LiquidDock")]
[assembly: System.Reflection.AssemblyProduct("LiquidDock")]
[assembly: System.Reflection.AssemblyVersion("1.4.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.4.1.0")]

static class Program {
    public const string VERSION = "1.4.1";
    const string RUN = @"Software\Microsoft\Windows\CurrentVersion\Run", NAME = "LiquidDock"; static Dock dock;

    [STAThread] static int Main(string[] a) {
        N.SetProcessDpiAwarenessContext((IntPtr)(-4)); string c = a.Length > 0 ? a[0].ToLowerInvariant() : "";
        try {
            switch (c) {
                case "--installa": return Install();
                case "--disinstalla": return Uninstall();
                case "--ripristina": case "--esci": Stop(); Config.Load(); TrayHost.RestoreAll(); Clean(); return 0;
                case "--dock": return RunDock();
                case "--dopo": return After();
                case "--impostazioni": return RunSettings(a);
                case "--centro": return RunCentro(a);
                case "--launcher": return RunLauncher(a);
                case "--traduci": return RunTranslate(a);
                case "--icone": return Cache.Serve(a[1]);
                case "--admin": return RunAdmin(a[1]);
                case "--scrivania": return Desk.Serve(a.Length > 1 ? a[1] : "ricorda");
                case "--anteprima": App.Offscreen = true; return Preview(a);
                case "--prova": App.Test = true; return RunDock();
            }
            return Boot();
        } catch (Exception e) { Log.Write(e); if (c == "--installa" || c == "--disinstalla" || c == "--anteprima") Console.Error.WriteLine(e); return 1; }
    }

    public static string Me { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }
    static string Alive { get { return Path.Combine(Log.Dir, "attivo"); } }
    public static void Clean() { try { File.Delete(Alive); } catch { } }
    static bool Elevated() { IntPtr t; int v = 0, r; if (!N.OpenProcessToken(N.GetCurrentProcess(), 8, out t)) return false; N.GetTokenInformation(t, 18, out v, 4, out r); N.CloseHandle(t); return v == 2; }
    // Avvia il Dock sotto la guardia di un piccolo cmd.exe senza finestra: se il Dock viene terminato di forza, la barra di Windows ritorna da sola.
    static int Boot() {
        IntPtr d = N.FindWindowW("LiquidDock", null); if (d != IntPtr.Zero) { // gia' accesa: chi apre l'app vuole le impostazioni, quelle della copia in funzione
            string exe = Shell.ExeOf(d); if (File.Exists(exe) && !string.Equals(exe, Me, StringComparison.OrdinalIgnoreCase)) { Shell.Run(exe); return 0; } return RunSettings(new string[0]);
        }
        if (Elevated()) { Shell.Run(Me); return 0; } // da amministratore le app normali non potrebbero mandargli le icone
        string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe"); var s = new STARTUP { cb = System.Runtime.InteropServices.Marshal.SizeOf(typeof(STARTUP)) }; PROCINFO p;
        if (!N.CreateProcessW(cmd, new System.Text.StringBuilder("cmd.exe /d /s /c \"start \"\" /wait \"" + Me + "\" --dock & \"" + Me + "\" --dopo\""), IntPtr.Zero, IntPtr.Zero, false, 8, IntPtr.Zero, Log.Dir, ref s, out p)) return RunDock();
        N.CloseHandle(p.p); N.CloseHandle(p.t); return 0;
    }
    static int After() { Mutex m; if (Mutex.TryOpenExisting(@"Local\LiquidDock", out m)) { m.Dispose(); return 0; } // c'e' gia' un'altra barra: il segno e' il suo
        if (File.Exists(Alive) && N.FindWindowW("LiquidDock", null) == IntPtr.Zero) { Log.Write("chiusura forzata: ripristino la barra di Windows"); Config.Load(); TrayHost.RestoreAll(); Clean(); } return 0; }

    static int RunDock() {
        bool first; using (var mx = new Mutex(true, @"Local\LiquidDock", out first)) {
            if (!first) return 0;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Log.Write(e.ExceptionObject); };
            // All'accesso il programma puo' partire prima di Explorer: si aspetta la sua barra.
            for (int i = 0; i < 120 && N.FindWindowW("Shell_TrayWnd", null) == IntPtr.Zero; i++) Thread.Sleep(500);
            Config.Load(); App.ReadSystem(); dock = new Dock();
            if (!App.Test) File.WriteAllText(Alive, ""); try { dock.Start(); WinKey.On = Config.WinKey; WinKey.T = Config.Translate; if (!App.Test) WinKey.Start(dock.Hwnd); App.Loop(); }
            finally { WinKey.Stop(); dock.Quit(); GC.KeepAlive(mx); }
        }
        return 0;
    }
    // La richiesta di Windows compare di sicuro davanti se chi la fa ha la finestra in primo piano: questa, invisibile, serve a quello.
    sealed class Asker : Win { public Asker() { var s = App.Screen; Create("LiquidDockPermessi", 0x80000 | 0x8 | 0x80, 0x80000000, (s.l + s.r) / 2, (s.t + s.b) / 2, 1, 1); N.SetLayeredWindowAttributes(Hwnd, 0, 1, 2); N.SetPropW(Hwnd, App.CONSENT, (IntPtr)1); N.ShowWindow(Hwnd, 5); App.Focus(Hwnd); } }
    [MethodImpl(MethodImplOptions.NoInlining)] static int RunAdmin(string t) {
        App.ReadSystem(); IntPtr was = N.GetForegroundWindow(); var w = new Asker(); if (App.Test || Environment.GetEnvironmentVariable("LD_PROVA") == "1") Log.Write("[prova] richiesta per " + t + ", in primo piano " + (N.GetForegroundWindow() == w.Hwnd)); N.AllowSetForegroundWindow(0xFFFFFFFF);
        var e = new SHEXEC { cb = System.Runtime.InteropServices.Marshal.SizeOf(typeof(SHEXEC)), mask = 0x100, h = w.Hwnd, verb = "runas", file = t, show = 1, dir = t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(t) ? Path.GetDirectoryName(t) : null }; // 0x100: si aspetta che l'avvio sia finito prima di uscire
        if (N.ShellExecuteExW(ref e)) return 0; int c = System.Runtime.InteropServices.Marshal.GetLastWin32Error(); if (c != 1223) Log.Write("avvio come amministratore non riuscito: " + t + " (" + c + ")"); else if (N.IsWindow(was)) N.SetForegroundWindow(was); return 1; // 1223: ha risposto No, si torna dov'era
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static int RunCentro(string[] a) {
        Config.Load(); App.ReadSystem(); int r = App.Screen.r - App.Dip(16), b = App.Screen.b - App.Dip(90); if (a.Length > 2) { int.TryParse(a[1], out r); int.TryParse(a[2], out b); } string p = a.Length > 3 && Array.IndexOf(Centro.Names, a[3]) > 0 ? a[3] : ""; int from = 0; if (a.Length > 4) int.TryParse(a[4], out from); if (Array.IndexOf(a, "prova") >= 0) App.Test = true; new Centro().OpenAt(r, b, p, from); App.Loop(); return 0;
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static int RunTranslate(string[] a) {
        if (a.Length > 4 && a[1] == "prova-testo") { for (int i = 4; i < a.Length; i++) { var b = System.Text.Encoding.UTF8.GetBytes(Motore.Test(a[i], a[2], a[3]) + "\n"); using (var o = Console.OpenStandardOutput()) o.Write(b, 0, b.Length); } return 0; }
        if (Dock.Open("LiquidDockTraduci")) { App.Focus(N.FindWindowW("LiquidDockTraduci", null)); return 0; } if (Array.IndexOf(a, "prova") >= 0) App.Test = true; Config.Load(); App.ReadSystem(); Lang.Read(); long f = 0; if (a.Length > 1) long.TryParse(a[1], out f); new Translator().OpenAt((IntPtr)f, App.Screen.b - App.Dip(Config.Icon + 27) - App.Dip(10)); App.Loop(); return 0;
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static int RunSettings(string[] a) {
        IntPtr h = N.FindWindowW("LiquidDockImpostazioni", null); if (h != IntPtr.Zero && N.IsWindowVisible(h)) { Shell.Activate(h); return 0; } if (Array.IndexOf(a, "prova") >= 0) App.Test = true; App.ReadSystem(); Config.Load(); new Settings().OpenNow(); App.Loop(); return 0;
    }
    const string APPROVED = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; // qui Windows segna le app disattivate da Gestione attivita'
    static bool Blocked() { using (var k = Registry.CurrentUser.OpenSubKey(APPROVED)) { var b = k == null ? null : k.GetValue(NAME) as byte[]; return b != null && b.Length > 0 && (b[0] & 1) != 0; } }
    public static bool AutoStart {
        get { try { using (var k = Registry.CurrentUser.OpenSubKey(RUN)) return k != null && k.GetValue(NAME) != null && !Blocked(); } catch { return false; } }
        set { try { using (var k = Registry.CurrentUser.CreateSubKey(RUN)) if (value) k.SetValue(NAME, "\"" + Me + "\""); else k.DeleteValue(NAME, false); using (var k = Registry.CurrentUser.OpenSubKey(APPROVED, true)) if (k != null) k.DeleteValue(NAME, false); } catch (Exception e) { Log.Write(e); } }
    }
    // In primo piano: se si chiude la finestra mentre la barra si riavvia, il programma aspetta comunque di averla riaccesa.
    public static void Restart() { var t = new Thread(() => { try { Stop(); Shell.Self(""); } catch (Exception e) { Log.Write(e); } }); t.IsBackground = false; t.Start(); }
    // Chiude le altre finestre di questo programma (impostazioni, pannelli, servizio icone) prima di sostituirlo o toglierlo.
    static void Others(string exe) {
        foreach (var c in new[] { "LiquidDockImpostazioni", "LiquidDockLauncher", "LiquidDockCentro", "LiquidDockTraduci" }) { IntPtr h = N.FindWindowW(c, null); if (h != IntPtr.Zero) N.PostMessageW(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("LiquidDock")) using (p) try { if ((uint)p.Id != Shell.Me && string.Equals(Shell.ExeOfPid((uint)p.Id), exe, StringComparison.OrdinalIgnoreCase) && !p.WaitForExit(3000)) { p.Kill(); p.WaitForExit(2000); } } catch (Exception e) { Log.Write(e); }
    }
    static int RunLauncher(string[] a) { int b = App.Dip(90); Config.Load(); App.ReadSystem(); if (a.Length > 1) int.TryParse(a[1], out b); else b = App.Dip(90); if (Array.IndexOf(a, "prova") >= 0) App.Test = true; int cx = 0; if (a.Length > 2) int.TryParse(a[2], out cx); new Launcher().OpenAt(b, cx); App.Loop(); return 0; }
    static void Stop() {
        IntPtr h = N.FindWindowW("LiquidDock", null); if (h == IntPtr.Zero) return; uint pid; N.GetWindowThreadProcessId(h, out pid); N.PostMessageW(h, App.WM_QUIT_APP, IntPtr.Zero, IntPtr.Zero);
        try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) if (!p.WaitForExit(8000)) { p.Kill(); p.WaitForExit(3000); } } catch (ArgumentException) { } catch (InvalidOperationException) { } for (int i = 0; i < 30 && File.Exists(Alive); i++) Thread.Sleep(100); Thread.Sleep(200); // dopo una chiusura forzata si lascia finire la guardia
    }

    static string Home { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\LiquidDock"); } }
    static string Menu { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "LiquidDock.lnk"); } }
    static void Shortcut(string exe) { // per riaprirlo dal menu Start dopo essere tornati alla barra di Windows
        try { var t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t); var f = System.Reflection.BindingFlags.InvokeMethod; var p = System.Reflection.BindingFlags.SetProperty; object l = t.InvokeMember("CreateShortcut", f, null, sh, new object[] { Menu }); var lt = l.GetType(); lt.InvokeMember("TargetPath", p, null, l, new object[] { exe }); lt.InvokeMember("Description", p, null, l, new object[] { "Barra in vetro liquido" }); lt.InvokeMember("Save", f, null, l, null); } catch (Exception e) { Log.Write(e); }
    }
    static int Install() {
        if (Environment.OSVersion.Version.Build < 22000) { Console.Error.WriteLine("Serve Windows 11."); return 2; }
        Stop(); string me = System.Reflection.Assembly.GetExecutingAssembly().Location, to = Path.Combine(Home, "LiquidDock.exe"); Directory.CreateDirectory(Home);
        bool first = !File.Exists(to); Others(to); Listed(to);
        if (!string.Equals(me, to, StringComparison.OrdinalIgnoreCase)) {
            for (int i = 0; ; i++) try { File.Copy(me, to, true); break; } catch (IOException) { if (i == 20) { if (!first) Shell.Run(to); throw; } Thread.Sleep(250); } // file ancora in uso: si riprova; se non va, si riaccende la versione di prima
            if (File.Exists(me + ".config")) File.Copy(me + ".config", to + ".config", true);
        }
        if (first || AutoStart) using (var k = Registry.CurrentUser.CreateSubKey(RUN)) k.SetValue(NAME, "\"" + to + "\""); Shortcut(to); // un aggiornamento non riattiva l'avvio automatico a chi l'ha spento
        Shell.Run(to); Console.WriteLine("Installato in " + Home + ", parte da solo all'accesso."); return 0;
    }
    // Voce in Impostazioni di Windows > App installate, solo per questo utente.
    const string APPS = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LiquidDock";
    static void Listed(string exe) {
        try { using (var k = Registry.CurrentUser.CreateSubKey(APPS)) { string u = "\"" + exe + "\" --disinstalla"; k.SetValue("DisplayName", NAME); k.SetValue("DisplayVersion", VERSION); k.SetValue("DisplayIcon", exe); k.SetValue("Publisher", NAME); k.SetValue("InstallLocation", Home); k.SetValue("UninstallString", u); k.SetValue("QuietUninstallString", u); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", 5000); } } catch (Exception e) { Log.Write(e); }
    }
    static int Uninstall() {
        Stop(); Others(Path.Combine(Home, "LiquidDock.exe")); if (File.Exists(Path.Combine(Home, "liquiddock.ini"))) Log.Dir = Home; // lo stato originale della barra di Windows e' scritto nella copia installata
        Config.Load(); TrayHost.RestoreAll(); Clean(); AutoStart = false; try { File.Delete(Menu); } catch (Exception e) { Log.Write(e); } try { Registry.CurrentUser.DeleteSubKeyTree(APPS, false); } catch (Exception e) { Log.Write(e); }
        if (Directory.Exists(Home) && File.Exists(Path.Combine(Home, "LiquidDock.exe"))) { // la cartella si cancella da fuori, quando questo programma e' gia' uscito
            var s = new STARTUP { cb = System.Runtime.InteropServices.Marshal.SizeOf(typeof(STARTUP)) }; PROCINFO p; string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            if (N.CreateProcessW(cmd, new System.Text.StringBuilder("cmd.exe /d /s /c \"for /l %i in (1,1,15) do if exist \"" + Home + "\" (ping -n 3 127.0.0.1 >nul & reg query \"HKCU\\" + APPS + "\" >nul 2>nul || rmdir /s /q \"" + Home + "\")\""), IntPtr.Zero, IntPtr.Zero, false, 0x8000000, IntPtr.Zero, Environment.SystemDirectory, ref s, out p)) { N.CloseHandle(p.p); N.CloseHandle(p.t); }
        }
        return 0;
    }

    // Disegna tutto fuori schermo su uno sfondo inventato: serve a controllare l'aspetto senza toccare il desktop.
    [MethodImpl(MethodImplOptions.NoInlining)] static int Preview(string[] a) {
        string what = a[1], file = a[2]; int w = 1920, h = 1080; App.Scale = a.Length > 3 ? double.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture) : 1.25; if (a.Length > 5) { w = int.Parse(a[4]); h = int.Parse(a[5]); } bool light = Array.IndexOf(a, "chiaro") >= 0; Config.Load(); App.ReadSystem(); App.Dark = !light; App.Screen = new RECT { r = w, b = h };
        var bg = new uint[w * h]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { double u = x / (double)w, v = y / (double)h, s = Math.Sin(u * 9 + v * 5) * .5 + .5, q = Math.Sin(u * 4 - v * 11 + 1) * .5 + .5; int r = (int)(40 + 190 * s * (1 - v * .4)), g = (int)(60 + 130 * q), b = (int)(120 + 120 * (1 - s)); if (((x + y * 2) / 46) % 5 == 0) { r = Math.Min(255, r + 60); g = Math.Min(255, g + 60); b = Math.Min(255, b + 60); } bg[y * w + x] = 0xFF000000 | (uint)r << 16 | (uint)g << 8 | (uint)b; }
        var list = new List<GlassWindow>(); var d = new Dock(); d.Setup(); d.Demo(what == "dock" || what == "distintivi" ? 3 : -1); if (what == "distintivi") d.DemoNotes(); list.Add(d); if (what.StartsWith("launcher")) { App.Test = Array.IndexOf(a, "elenco") >= 0; var q = new Launcher(); q.Demo(d.BarHeight + App.Dip(12), what.Length > 9 ? what.Substring(9) : "cartelle"); list.Add(q); } if (what.StartsWith("centro")) { var c = new Centro(); c.Demo(); if (what.Length > 7) c.DemoPage(what.Substring(7)); c.OpenAt(d.X + d.W - App.Dip(130), h - d.BarHeight - App.Dip(12), what.Length > 7 ? what.Substring(7) : ""); list.Add(c); }
        if (what == "impostazioni") { var o = new Settings(); o.OpenNow(); list.Add(o); }
        if (what.StartsWith("traduci")) { Lang.Read(); var o = new Translator(); if (what == "traduci-arabo") Lang.To = Lang.Of("ar"); o.OpenAt(IntPtr.Zero, h - d.BarHeight - App.Dip(12)); if (what == "traduci-lingue") o.Demo("Ciao", "Hi", 2); else if (what == "traduci-vuoto") o.Demo("", "", 0); else if (what == "traduci-arabo") o.Demo("Ciao, come stai oggi?", "\u0645\u0631\u062d\u0628\u0627\u064b\u060c \u0643\u064a\u0641 \u062d\u0627\u0644\u0643 \u0627\u0644\u064a\u0648\u0645\u061f", 0); else o.Demo("Ho creato una barra per Windows in stile Apple, \u00e8 gratis e la trovi su GitHub. Fammi sapere cosa ne pensi! \U0001F60A", "I created an Apple-style bar for Windows, it's free and you can find it on GitHub. Let me know what you think! \U0001F60A", 0); list.Add(o); }
        if (what == "volume") { var o = new Osd(); o.Pop(0, .62, false, h - d.BarHeight - App.Dip(14)); list.Add(o); var o2 = new Osd(); o2.Pop(1, .35, false, h - d.BarHeight - App.Dip(74)); list.Add(o2); }
        if (what == "menu") { var m = new Menu(); m.OpenAt(w / 2, h - d.BarHeight - App.Dip(12), new List<Entry> { new Entry("Documento senza titolo", "\uE8A7", null), new Entry { Sep = true }, new Entry("Nuova finestra", "\uE8A7", null), new Entry("Rimuovi dal Dock", "\uE77A", null), new Entry("Chiudi", "\uE711", null) }, null); list.Add(m); }
        foreach (var g in list) { g.Bd.Feed(bg, w, h); g.Bd.Luma = g.Bd.Mean; g.Render(); if (g is Centro) { for (int z = 0; z < 90; z++) g.Animate(.016); g.Render(); } Blend(bg, w, h, g); } Png(bg, w, h, file); Console.WriteLine("ok " + d.W + "x" + d.H); return 0;
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public static unsafe void Save(uint[] p, int w, int h, string f) { fixed (uint* q = p) using (var b = new System.Drawing.Bitmap(w, h, w * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, (IntPtr)q)) b.Save(f, System.Drawing.Imaging.ImageFormat.Png); }
    public static unsafe void Dump(GlassWindow g) { g.Render(); var c = new uint[g.W * g.H]; for (int i = 0; i < c.Length; i++) c[i] = g.Cv.P[i]; Png(c, g.W, g.H, Path.Combine(Log.Dir, "dump_" + N.Cls(g.Hwnd) + ".png")); }
    static unsafe void Blend(uint[] bg, int w, int h, GlassWindow g) { for (int y = 0; y < g.H; y++) for (int x = 0; x < g.W; x++) { int X = g.X + x, Y = g.Y + y; if (X < 0 || Y < 0 || X >= w || Y >= h) continue; uint c = g.Cv.P[y * g.W + x], k = 255 - (c >> 24), o = bg[Y * w + X]; bg[Y * w + X] = 0xFF000000 | Math.Min(255, (c >> 16 & 255) + (o >> 16 & 255) * k / 255) << 16 | Math.Min(255, (c >> 8 & 255) + (o >> 8 & 255) * k / 255) << 8 | Math.Min(255, (c & 255) + (o & 255) * k / 255); } }
    [MethodImpl(MethodImplOptions.NoInlining)] static unsafe void Png(uint[] p, int w, int h, string f) { fixed (uint* q = p) using (var b = new System.Drawing.Bitmap(w, h, w * 4, System.Drawing.Imaging.PixelFormat.Format32bppRgb, (IntPtr)q)) b.Save(f, System.Drawing.Imaging.ImageFormat.Png); }
}
