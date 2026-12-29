using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

static class Log {
    static readonly object lk = new object();
    public static string Dir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
    public static void Write(object o) { try { lock (lk) { string f = Path.Combine(Dir, "liquiddock.log"); if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f); File.AppendAllText(f, DateTime.Now.ToString("s") + " " + o + Environment.NewLine); } } catch { } }
}

static class Config {
    public static double Icon = 34, Zoom = 1.4; public static bool Auto = true, Capture = true, WinKey = true, Desk = true, Translate = true; public static string From = "", To = ""; public static int At; public static readonly List<string> Pins = new List<string>(); public static int OldAutoHide = -1; public static bool Fresh;
    static string F { get { return Path.Combine(Log.Dir, "liquiddock.ini"); } }
    public static void Load() {
        Pins.Clear(); Fresh = !File.Exists(F); if (Fresh) return; var ci = System.Globalization.CultureInfo.InvariantCulture; double d;
        foreach (var l in File.ReadAllLines(F)) {
            int i = l.IndexOf('='); if (i < 1) continue; string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim();
            if (k == "icone" && double.TryParse(v, System.Globalization.NumberStyles.Any, ci, out d)) Icon = Math.Max(24, Math.Min(96, d));
            else if (k == "ingrandimento" && double.TryParse(v, System.Globalization.NumberStyles.Any, ci, out d)) Zoom = Math.Max(1, Math.Min(2.2, d));
            else if (k == "nascondi") Auto = v != "mai"; else if (k == "vetro_vivo") Capture = v != "0"; else if (k == "tasto_windows") WinKey = v != "0"; else if (k == "icone_desktop") Desk = v != "0"; else if (k == "traduttore") Translate = v != "0"; else if (k == "traduci_da") From = v; else if (k == "traduci_in") To = v; else if (k == "traduci_posto") int.TryParse(v, out At);
            else if (k == "autohide_originale") int.TryParse(v, out OldAutoHide); else if (k == "pin" && v.Length > 0) Pins.Add(v);
        }
    }
    public static void Save() {
        var ci = System.Globalization.CultureInfo.InvariantCulture; var o = new List<string> { "icone=" + Icon.ToString(ci), "ingrandimento=" + Zoom.ToString(ci), "nascondi=" + (Auto ? "auto" : "mai"), "vetro_vivo=" + (Capture ? 1 : 0), "tasto_windows=" + (WinKey ? 1 : 0), "icone_desktop=" + (Desk ? 1 : 0), "traduttore=" + (Translate ? 1 : 0), "traduci_da=" + From, "traduci_in=" + To, "traduci_posto=" + At, "autohide_originale=" + OldAutoHide };
        foreach (var p in Pins) o.Add("pin=" + p); try { string t = F + ".tmp"; File.WriteAllLines(t, o); if (File.Exists(F)) File.Replace(t, F, null); else File.Move(t, F); } catch (Exception e) { Log.Write(e); }
    }
    // Il file lo scrive solo la barra: gli altri processi le mandano la modifica. Con la barra spenta si rilegge il file e si cambia solo la propria voce.
    public static void Tell(int key, int value) { IntPtr b = N.FindWindowW("LiquidDock", null); if (b != IntPtr.Zero) { N.PostMessageW(b, App.WM_CONFIG, (IntPtr)key, (IntPtr)value); return; } string f = From, t = To; int at = At; Load(); From = f; To = t; At = at; Save(); }
}

abstract class Win {
    [ThreadStatic] static Dictionary<IntPtr, Win> map; static readonly N.WndProc proc = Proc; [ThreadStatic] static Win creating; static readonly HashSet<string> classes = new HashSet<string>(); // ogni thread ha le sue finestre
    public IntPtr Hwnd; protected bool Doubles;
    protected void Create(string cls, uint ex, uint style, int x, int y, int w, int h, IntPtr parent = default(IntPtr)) {
        IntPtr inst = N.GetModuleHandleW(null); if (map == null) map = new Dictionary<IntPtr, Win>();
        lock (classes) if (classes.Add(cls)) { var c = new WNDCLASS { style = 8, proc = proc, name = cls, inst = inst, icon = N.LoadIconW(inst, (IntPtr)32512), cursor = N.LoadCursorW(IntPtr.Zero, (IntPtr)32512) }; if (N.RegisterClassW(ref c) == 0) throw new System.ComponentModel.Win32Exception(); }
        creating = this; Hwnd = N.CreateWindowExW(ex, cls, "", style, x, y, w, h, parent, IntPtr.Zero, inst, IntPtr.Zero); creating = null; if (Hwnd == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
    }
    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l) {
        Win t; if (!map.TryGetValue(h, out t)) { if (creating == null) return N.DefWindowProcW(h, m, w, l); t = creating; t.Hwnd = h; map[h] = t; }
        if (m == 0x203 && !t.Doubles) m = 0x201; // il secondo clic veloce e' un clic come gli altri, salvo dove il doppio clic ha un significato suo
        try { return t.On(m, w, l); } catch (Exception e) { Log.Write(e); return N.DefWindowProcW(h, m, w, l); } finally { if (m == 0x82) map.Remove(h); }
    }
    protected virtual IntPtr On(uint m, IntPtr w, IntPtr l) { return N.DefWindowProcW(Hwnd, m, w, l); }
}

abstract class GlassWindow : Win {
    public int X, Y, W, H; public Dib Cv; public readonly Backdrop Bd = new Backdrop(); public bool Visible, Dirty, Moved; public double Fade = 1, Zoom = 1, PivX, PivY; protected bool Activates, AppWindow; // AppWindow: finestra normale, con la sua icona nella barra
    public readonly Anims An = new Anims(); Dib fx;
    protected void Make(string cls, bool activates) {
        Activates = activates; if (App.Offscreen) return;
        Create(cls, AppWindow ? 0xC0000u : 0x80000u | 0x8 | 0x80 | (activates ? 0u : 0x8000000u), AppWindow ? 0x800A0000u : 0x80000000u, 0, 0, 8, 8);
        if (Config.Capture && (!App.Test || Environment.GetEnvironmentVariable("LD_VIVO") == "1")) { if (!N.SetWindowDisplayAffinity(Hwnd, 0x11)) Bd.Frozen = true; } else Bd.Frozen = true;
        N.SetPropW(Hwnd, App.CONSENT, (IntPtr)1); Bd.Notify = Hwnd; Capturer.Add(Bd); App.All.Add(this);
    }
    public void Place(int x, int y, int w, int h) { X = x; Y = y; if (Cv == null || W != w || H != h) { if (Cv != null) Cv.Dispose(); Cv = null; Cv = new Dib(w, h); } W = w; H = h; Dirty = true; }
    public virtual void Show() {
        if (Visible) return; Visible = true; if (App.Offscreen) return; Bd.Grab(); Bd.Active = !Bd.Frozen; Capturer.Wake(); Dirty = false; Present();
        N.ShowWindow(Hwnd, Activates ? 5 : 4); N.SetWindowPos(Hwnd, AppWindow ? IntPtr.Zero : N.TOP, 0, 0, 0, 0, 0x13);
    }
    // Vetro che segue lo sfondo (e resta fuori dagli screenshot) oppure fermo.
    public void Live(bool on) { if (Hwnd == IntPtr.Zero || App.Test) return; bool ok = N.SetWindowDisplayAffinity(Hwnd, on ? 0x11u : 0u); Bd.Frozen = !(on && ok); Bd.Active = !Bd.Frozen && Visible; Capturer.Wake(); Dirty = true; }
    // Vetro fermo: nuova foto dello sfondo senza fotografare se stessi.
    public void Regrab() { if (!Bd.Frozen || !Visible || Hwnd == IntPtr.Zero || App.Offscreen || App.Test) return; N.SetWindowDisplayAffinity(Hwnd, 0x11); N.DwmFlush(); N.DwmFlush(); Bd.Grab(); N.SetWindowDisplayAffinity(Hwnd, 0); Dirty = true; }
    public virtual void Hide() { if (!Visible) return; Visible = false; Bd.Active = false; if (!App.Offscreen) N.ShowWindow(Hwnd, 0); }
    public virtual void Drop() { Bd.Free(); if (Cv != null) Cv.Dispose(); Cv = null; if (fx != null) fx.Dispose(); fx = null; W = H = 0; }
    protected abstract void Paint();
    public virtual bool Animate(double dt) { return false; } // true = si muove ancora; chi cambia il contenuto mette anche Dirty
    protected bool[] Groups; public void Render() { Bd.Seen(ref Groups); Cv.Clear(); Paint(); N.GdiFlush(); }
    public virtual bool Retouch() { return false; } // e' cambiato solo lo sfondo: chi sa ridisegnare soltanto la parte toccata lo fa e risponde true
    public void Present() { if (Cv == null) return; Render(); Push(); }
    // Manda sullo schermo cio' che e' gia' disegnato: durante aperture e chiusure cambiano solo scala e trasparenza, quindi costa pochissimo.
    public void Push() {
        if (Cv == null || AppWindow && N.IsIconic(Hwnd)) return; var src = Cv; if (Math.Abs(Zoom - 1) > .0012) { if (fx == null || fx.W != W || fx.H != H) { if (fx != null) fx.Dispose(); fx = null; fx = new Dib(W, H); } fx.Clear(); Fx.Layer(fx, Cv, Zoom, PivX, PivY, PivX, PivY, 1, 0, H, false); N.GdiFlush(); src = fx; }
        var p = new POINT(X, Y); var s = new SIZE(W, H); var z = new POINT(); var b = new BLEND { alpha = (byte)(255 * Math.Max(0, Math.Min(1, Fade))), fmt = 1 };
        IntPtr scr = N.GetDC(IntPtr.Zero); N.UpdateLayeredWindow(Hwnd, scr, ref p, ref s, src.Dc, ref z, 0, ref b, 2); N.ReleaseDC(IntPtr.Zero, scr);
    }
    protected unsafe void Push(int l, int r) { // solo le colonne da l a r
        var z = new POINT(); var s = new SIZE(W, H); var b = new BLEND { alpha = (byte)(255 * Math.Max(0, Math.Min(1, Fade))), fmt = 1 }; var d = new RECT { l = l, r = r, b = H };
        var u = new LAYERED { cb = sizeof(LAYERED), size = &s, src = Cv.Dc, from = &z, blend = &b, flags = 2, dirty = &d }; if (!N.UpdateLayeredWindowIndirect(Hwnd, ref u)) Push();
    }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) { if (App.Test && m == 0x8014 && Cv != null && Visible) { Program.Dump(this); return (IntPtr)1; } if (m == App.WM_BACKDROP) { Moved = true; return IntPtr.Zero; } return base.On(m, w, l); }
}

// Pannello che si apre sopra il Dock e si chiude cliccando altrove o con Esc.
abstract class Flyout : GlassWindow {
    public static Flyout Current; public object Owner; protected int Pad, Radius, Gap; protected double From = .9; Spring op, gap; bool closing; int restY;
    protected int PX { get { return Pad; } } protected int PY { get { return Pad + Gap; } } protected int PW { get { return W - 2 * Pad; } } protected int PH { get { return H - 2 * Pad - Gap; } }
    protected bool Closing { get { return closing; } } protected virtual string Title { get { return ""; } }
    protected void MoveTo(int x, int y) { if (Bd.Frozen) lock (Bd.Lock) { Bd.X += x - X; Bd.Y += y - Y; } X = x; Y = y; Bd.Region(X + Pad, Y + Pad, W - 2 * Pad, H - 2 * Pad, App.Dip(3)); Capturer.Wake(); Dirty = true; }
    // start > 0: altezza iniziale piu' bassa di quella massima h, poi cresce con Refit.
    protected void Open(int cx, int bottom, int w, int h, int radius, int start = 0) {
        if (closing) Finish(); if (Current != null && Current != this) Current.Close(); Pad = App.Dip(26); Radius = radius; var s = App.Screen; int m = App.Dip(8);
        w = Math.Min(w, s.r - s.l - 2 * m); h = Math.Min(h, bottom - s.t - m); int x = Math.Max(s.l + m, Math.Min(s.r - m - w, cx - w / 2)); restY = bottom - h; Gap = start > 0 ? Math.Max(0, h - start) : 0; gap.Snap(Gap);
        Place(x - Pad, restY - Pad, w + 2 * Pad, h + 2 * Pad); Bd.Region(x, restY, w, h, App.Dip(3)); PivX = Math.Max(Pad, Math.Min(W - Pad, cx - X)); PivY = H - Pad + App.Dip(12); op = new Spring { To = 1 }; if (App.Offscreen || !App.Motion) op.X = 1; Pose(); closing = false; Current = this; if (!App.Offscreen) N.SetWindowTextW(Hwnd, Title); App.Quiet(400); Show();
        if (!App.Offscreen) App.Focus(Hwnd);
    }
    void Pose() { Zoom = From + (1 - From) * op.X; Fade = closing ? op.X : Math.Min(1, op.X * 1.7); }
    protected void Refit(int h) { gap.To = Math.Max(0, H - 2 * Pad - h); } // cambia altezza tenendo fermo il bordo in basso
    public virtual void Close() { if (!Visible || closing) return; closing = true; Bd.Active = false; if (Current == this) Current = null; if (App.Offscreen || !App.Motion) { Finish(); return; } op.To = 0; op.V = Math.Min(op.V, 0); N.SetWindowTextW(Hwnd, "chiusura"); }
    void Finish() { closing = false; Hide(); Closed(); }
    protected virtual void Closed() { }
    public override bool Animate(double dt) {
        bool a = closing ? op.Step(dt, 900, 1) : op.Step(dt, 380, .80); if (closing && op.X < .03) { Finish(); return false; }
        if (a) Pose();
        if (gap.Step(dt, 340, .86, .3)) { Gap = (int)Math.Round(Math.Max(0, gap.X)); a = Dirty = true; } if (An.Step(dt)) a = Dirty = true; return a;
    }
    protected bool Outside(uint m, IntPtr l) { if (m != 0x201 && m != 0x204) return false; int x = N.Lo(l), y = N.Hi(l); return x < PX || x >= PX + PW || y < PY || y >= PY + PH; } // clic sull'ombra = clic fuori
    // Il vetro si ricalcola solo se dietro e' cambiato qualcosa; altrimenti si ricopia.
    Dib glass; int gStamp = -1, gX, gY, gGap; float gLuma; bool gDark;
    public override void Drop() { base.Drop(); if (glass != null) glass.Dispose(); glass = null; }
    protected void Panel() {
        if (glass != null && glass.W == Cv.W && glass.H == Cv.H && gStamp == Bd.Stamp && gX == X && gY == Y && gGap == Gap && gLuma == Bd.Luma && gDark == App.Dark) { N.BitBlt(Cv.Dc, 0, 0, Cv.W, Cv.H, glass.Dc, 0, 0, 0x00CC0020); N.GdiFlush(); return; }
        gStamp = Bd.Stamp; gX = X; gY = Y; gGap = Gap; gLuma = Bd.Luma; gDark = App.Dark;
        Draw.Shadow(Cv, PX, PY, PW, PH, Radius, Pad - 1, App.Dip(5), .34); double r = Math.Min(Radius, Math.Min(PW, PH) / 2.0);
        var s = Shape.Get(r, App.Dip(16), App.Dip(20), Math.Max(1.1, App.Scale), (Math.Min(PW, PH) + 1) / 2); Draw.Glass(Cv, PX, PY, PW, PH, s, Bd, X + PX, Y + PY, Tint.Make(App.Dark, Bd.Luma, 1.45), 1);
        if (glass != null && (glass.W != Cv.W || glass.H != Cv.H)) { glass.Dispose(); glass = null; } if (glass == null) glass = new Dib(Cv.W, Cv.H); N.BitBlt(glass.Dc, 0, 0, Cv.W, Cv.H, Cv.Dc, 0, 0, 0x00CC0020); N.GdiFlush();
    }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (closing && (m == 0x06 || m >= 0x100 && m <= 0x20E)) return IntPtr.Zero;
        if (m == 0x06 && N.Lo(w) == 0 && Visible && !AppWindow) { Close(); return IntPtr.Zero; }
        if (m == 0x100 && w.ToInt64() == 27) { Close(); return IntPtr.Zero; }
        if (m == 0x10) { Close(); return IntPtr.Zero; }
        if (!AppWindow && Outside(m, l)) { Close(); return IntPtr.Zero; }
        return base.On(m, w, l);
    }
}

static class App {
    public const uint WM_BACKDROP = 0x8001, WM_WINKEY = 0x8002, WM_ICONS = 0x8003, WM_QUIT_APP = 0x8004, WM_DATA = 0x8005, WM_VOLKEY = 0x8007, WM_QUIET = 0x8008, WM_PAGE = 0x8009, WM_CONFIG = 0x800A, WM_DESK = 0x800B;
    public const string CONSENT = "AllowConsentToStealFocus"; // lo stesso segno della barra di Windows: la richiesta di amministratore che parte da qui compare subito, non in secondo piano
    public static readonly List<GlassWindow> All = new List<GlassWindow>(); public static bool Dark = true, Test, Offscreen, Motion = true; public static double Scale = 1; public static RECT Screen;
    public static uint Ink { get { return Dark ? 0xFFFFFFu : 0x101216u; } }
    public static int Dip(double v) { return (int)Math.Round(v * Scale); }

    public static void ReadSystem() {
        try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) { object v = k == null ? null : k.GetValue("SystemUsesLightTheme"); Dark = !(v is int) || (int)v == 0; } } catch { }
        int mo; if (N.SystemParametersInfoW(0x1042, 0, out mo, 0)) Motion = mo != 0; // "Effetti di animazione" nelle Impostazioni di Windows
        if (Offscreen) return; Screen = new RECT { r = N.GetSystemMetrics(0), b = N.GetSystemMetrics(1) };
        var mi = new MONITOR { cb = Marshal.SizeOf(typeof(MONITOR)) }; uint dx, dy; IntPtr mon = N.MonitorFromWindow(IntPtr.Zero, 1); if (N.GetMonitorInfoW(mon, ref mi)) Screen = mi.mon;
        if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0) Scale = dx / 96.0;
        POWER p; if (N.GetSystemPowerStatus(out p)) Capturer.OnBattery = p.ac == 0;
    }
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);

    // Mai agganciarsi alla coda di un'altra app: se quella e' bloccata si blocca anche il Dock. Un input nullo basta per avere il primo piano.
    public static void Focus(IntPtr h) {
        if (N.SetForegroundWindow(h) && N.GetForegroundWindow() == h) return; Nudge(); N.SetForegroundWindow(h);
    }
    public static void Nudge() { N.SendInput(1, new INPUT64[1], Marshal.SizeOf(typeof(INPUT64))); }
    static readonly Dictionary<string, int> cnt = new Dictionary<string, int>(); static int cntT = Environment.TickCount;
    public static void Count(string k) { int v; cnt.TryGetValue(k, out v); cnt[k] = v + 1; if (Environment.TickCount - cntT > 2000) { cntT = Environment.TickCount; var b = new System.Text.StringBuilder("[prova] "); foreach (var p in cnt) b.Append(p.Key + "=" + p.Value + "  "); Log.Write(b); cnt.Clear(); } }
    public static string Clip(IntPtr h, bool whole = false) { // prima riga del testo copiato, o tutto
        if (!N.OpenClipboard(h)) return ""; try { IntPtr c = N.GetClipboardData(13); if (c == IntPtr.Zero) return ""; IntPtr p = N.GlobalLock(c); try { string s = Marshal.PtrToStringUni(p) ?? ""; if (whole) return s; int n = s.IndexOfAny(new[] { '\r', '\n' }); return n >= 0 ? s.Substring(0, n) : s; } finally { N.GlobalUnlock(c); } } finally { N.CloseClipboard(); }
    }
    public static void Trim() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); N.SetProcessWorkingSetSize(N.GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1)); }
    public static void Sta(ThreadStart f) { var t = new Thread(() => { try { f(); } catch (Exception e) { Log.Write(e); } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); }

    // Misura della fluidita' (solo nelle prove): intervallo tra un fotogramma e l'altro durante ogni animazione.
    static readonly List<double> gaps = new List<double>(), work = new List<double>(); static long meterT; public static string Mark = "";
    static double Avg(List<double> l) { double t = 0; foreach (var x in l) t += x; return l.Count == 0 ? 0 : t / l.Count; } static double Top(List<double> l) { double t = 0; foreach (var x in l) t = Math.Max(t, x); return t; }
    static void Meter(bool on, long now) {
        if (on) { if (meterT != 0) gaps.Add((now - meterT) * 1000.0 / Stopwatch.Frequency); meterT = now; return; } meterT = 0; if (gaps.Count < 4) { gaps.Clear(); work.Clear(); return; }
        double sum = 0, max = 0; int late = 0; string at = ""; for (int i = 0; i < gaps.Count; i++) { double g = gaps[i]; sum += g; max = Math.Max(max, g); if (g > 25) { late++; at += " " + i + ":" + (int)g; } } Log.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[fluidita'] {0}: {1} fotogrammi in {2:0} ms, {3:0} al secondo, peggiore {4:0} ms, in ritardo {5} ({6}) | calcolo medio {7:0.0} ms, max {8:0} ms", Mark, gaps.Count, sum, 1000 * gaps.Count / sum, max, late, at.Trim(), Avg(work), Top(work))); gaps.Clear(); work.Clear();
    }
    static int told; static IntPtr dock;
    public static void Quiet(int ms) { // ferma le catture, anche quelle del Dock se questo e' un altro processo
        Capturer.Hold(ms); if (Offscreen || Environment.TickCount - told < 250) return; told = Environment.TickCount; if (dock == IntPtr.Zero || !N.IsWindow(dock)) dock = N.FindWindowW("LiquidDock", null); if (dock != IntPtr.Zero) { uint pid; N.GetWindowThreadProcessId(dock, out pid); if (pid != Shell.Me) N.PostMessageW(dock, WM_QUIET, (IntPtr)(ms + 260), IntPtr.Zero); }
    }
    public static void Loop() {
        MSG m; long last = Stopwatch.GetTimestamp(); bool anim = false;
        while (true) {
            while (N.PeekMessageW(out m, IntPtr.Zero, 0, 0, 1)) { if (m.m == 0x12) return; N.TranslateMessage(ref m); N.DispatchMessageW(ref m); }
            long now = Stopwatch.GetTimestamp(); double dt = anim ? Math.Min(.05, (now - last) / (double)Stopwatch.Frequency) : .008; last = now; if (Test) Meter(anim, now); anim = false;
            for (int i = 0; i < All.Count; i++) {
                var w = All[i]; if (!w.Visible) continue;
                try { bool mv = w.Animate(dt); if (mv) { anim = true; if (Test) Mark = w.GetType().Name; } if (!w.Visible) continue; if (w.Dirty || w.Moved) { bool only = !w.Dirty && !mv; w.Dirty = w.Moved = false; if (!only || !w.Retouch()) w.Present(); if (w.An.Busy) anim = true; } else if (mv) w.Push(); } catch (Exception e) { Log.Write(e); w.Dirty = false; }
            }
            if (anim) { Quiet(70); if (Test) work.Add((Stopwatch.GetTimestamp() - now) * 1000.0 / Stopwatch.Frequency); N.DwmFlush(); } else N.WaitMessage();
        }
    }
}
