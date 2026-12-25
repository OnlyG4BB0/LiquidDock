using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Finestra delle impostazioni. Processo a parte come gli altri pannelli: occupa memoria solo mentre e' aperta.
// Le modifiche le salva la barra (un solo programma scrive il file); se la barra e' spenta le salva questa finestra.
sealed class Settings : Flyout {
    struct Zone { public double X, Y, W, H; public int Id; public Action Do; }
    readonly List<Zone> hits = new List<Zone>(); int hot = -1, down = -1, drag = -1; bool moving, on, auto, sure; int sureAt; POINT grip; int gx, gy; double scroll, target, top, contentH; string ram = ""; Img icon; uint pid;
    static readonly double[] sizes = { 34, 42, 50 }; const int HIGH = 808;
    protected override string Title { get { return "Impostazioni di LiquidDock"; } }
    public Settings() { AppWindow = true; From = .94; Make("LiquidDockImpostazioni", true); }

    public void OpenNow() {
        Read(); icon = Icons.OfExe(Program.Me, App.Dip(56)); var s = App.Screen; int w = App.Dip(500), floor = s.b - App.Dip(Config.Icon + 27) - App.Dip(26), h = Math.Min(App.Dip(HIGH), floor - s.t - App.Dip(8)); // non copre la barra, nemmeno con l'ombra
        Open((s.l + s.r) / 2, Math.Min((s.t + s.b) / 2 + h / 2 - App.Dip(24), floor), w, h, App.Dip(26)); PivX = W / 2.0; PivY = H / 2.0; if (!App.Offscreen) N.SetTimer(Hwnd, (IntPtr)1, 2000, IntPtr.Zero);
    }
    protected override void Closed() { N.PostQuitMessage(0); }
    static IntPtr Bar { get { return N.FindWindowW("LiquidDock", null); } }
    void Read() { Config.Load(); auto = Program.AutoStart; Alive(); }
    void Alive() { // la barra e' accesa? quanta RAM usa?
        IntPtr b = App.Offscreen ? IntPtr.Zero : Bar; on = App.Offscreen || b != IntPtr.Zero; string r = App.Offscreen ? "22" : ""; if (b != IntPtr.Zero) { N.GetWindowThreadProcessId(b, out pid); try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) r = Math.Round(p.PrivateMemorySize64 / 1048576.0).ToString(); } catch (ArgumentException) { on = false; } catch (InvalidOperationException) { on = false; } } if (r != ram) { ram = r; Dirty = true; }
    }
    void Send(int key, int value) {
        IntPtr b = Bar; Dirty = true; if (b != IntPtr.Zero) { N.PostMessageW(b, App.WM_CONFIG, (IntPtr)key, (IntPtr)value); return; }
        double i = Config.Icon, z = Config.Zoom; bool a = Config.Auto, w = Config.WinKey, c = Config.Capture, k = Config.Desk, t = Config.Translate; Config.Load(); Config.Icon = i; Config.Zoom = z; Config.Auto = a; Config.WinKey = w; Config.Capture = c; Config.Desk = k; Config.Translate = t; Config.Save(); if (!k) Desk.Forget(); // barra spenta: si rilegge il file e si cambia solo cio' che si vede qui
    }
    void Reflow() { // cambiata risoluzione o scala
        var s = App.Screen; int x = X + Pad, y = Y + Pad; Pad = Radius = App.Dip(26); icon = Icons.OfExe(Program.Me, App.Dip(56)); int w = Math.Min(App.Dip(500), s.r - s.l - App.Dip(16)), h = Math.Min(App.Dip(HIGH), s.b - s.t - App.Dip(90));
        x = Math.Max(s.l, Math.Min(s.r - w, x)); y = Math.Max(s.t, Math.Min(s.b - h, y)); Place(x - Pad, y - Pad, w + 2 * Pad, h + 2 * Pad); PivX = W / 2.0; PivY = H / 2.0; MoveTo(X, Y); Regrab();
    }

    // --- Elementi --------------------------------------------------------------------
    void Tx(string s, double px, int wt, double x, double cy, double a, int maxW = 0, uint? ink = null) { var g = Text.Get(s, Text.UI, App.Dip(px), wt, maxW); if (g != null) Draw.Text(Cv, g, (int)x, (int)Math.Round(cy - g.H / 2.0), ink ?? App.Ink, a); }
    void Mid(string s, string face, double px, int wt, double cx, double cy, double a, uint? ink = null) { var g = Text.Get(s, face, App.Dip(px), wt); if (g != null) Draw.Text(Cv, g, (int)Math.Round(cx - g.W / 2.0 + 1), (int)Math.Round(cy - g.H / 2.0), ink ?? App.Ink, a); }
    void Add(int id, double x, double y, double w, double h, Action a, bool fixedPos = false) { if (!fixedPos) { double t = Math.Max(y, top), b = Math.Min(y + h, PY + PH - App.Dip(10)); if (b <= t) return; y = t; h = b - t; } hits.Add(new Zone { Id = id, X = x, Y = y, W = w, H = h, Do = a }); }
    double Card(double x, double y, double w, double h) { Draw.Round(Cv, x, y, w, h, App.Dip(18), App.Ink, App.Dark ? .075 : .06); return y; }
    double Header(string s, double x, double y) { Tx(s, 12.5, 600, x + App.Dip(6), y + App.Dip(9), .68); return y + App.Dip(25); }
    void Line(double x, double y, double w) { Draw.Round(Cv, x + App.Dip(16), y, w - App.Dip(32), Math.Max(1, App.Dip(1)), 0, App.Ink, .10); }
    void Words(string t, string sub, double x, double y, double h, int maxW) { if (sub == null) Tx(t, 13.5, 600, x + App.Dip(16), y + h / 2, 1, maxW); else { Tx(t, 13.5, 600, x + App.Dip(16), y + h / 2 - App.Dip(9), 1, maxW); Tx(sub, 11.5, 400, x + App.Dip(16), y + h / 2 + App.Dip(9), .68, maxW); } }
    double Switch(int id, string t, string sub, double x, double y, double w, bool v, Action a) {
        double h = App.Dip(58), sw = App.Dip(46), sh = App.Dip(27), k = sh - App.Dip(5), sx = x + w - sw - App.Dip(16), cy = y + h / 2, p = An.Get(100 + id, v ? 1 : 0, 16); Words(t, sub, x, y, h, (int)(w - sw - App.Dip(46)));
        Draw.Round(Cv, sx, cy - sh / 2, sw, sh, sh / 2, App.Ink, .20 * (1 - p) + .04 * An.Get(200 + id, hot == id ? 1 : 0, 18)); if (p > .01) Draw.Round(Cv, sx, cy - sh / 2, sw, sh, sh / 2, 0x30D158, p); Draw.Round(Cv, sx + App.Dip(2.5) + p * (sw - k - App.Dip(5)), cy - k / 2, k, k, k / 2, 0xFFFFFF, 1); Add(id, x, y, w, h, a); return y + h;
    }
    double Button(int id, string t, double x, double y, double w, uint? fill, Action a) { double h = App.Dip(38), hv = An.Get(200 + id, hot == id ? 1 : 0, 18), pr = An.Get(300 + id, down == id ? 1 : 0, 26), s = App.Dip(2) * pr; Draw.Round(Cv, x + s, y + s, w - 2 * s, h - 2 * s, h / 2, fill ?? App.Ink, fill != null ? .88 + .12 * hv : .12 + .08 * hv); Mid(t, Text.UI, 13, 600, x + w / 2, y + h / 2, 1, fill != null ? 0xFFFFFF : (uint?)null); Add(id, x, y, w, h, a); return x + w + App.Dip(10); }

    protected override void Paint() {
        hits.Clear(); Panel(); double x = PX + App.Dip(20), w = PW - App.Dip(40); top = PY + App.Dip(52);
        // comandi della finestra, come sul Mac
        for (int i = 0; i < 2; i++) { double c = App.Dip(14), bx = PX + App.Dip(20) + i * App.Dip(23), by = PY + App.Dip(19); Draw.Round(Cv, bx, by, c, c, c / 2, i == 0 ? 0xFF5F57u : 0xFEBC2Eu, 1); double hv = An.Get(290 + i, hot == 1 || hot == 2 ? 1 : 0, 20); if (hv > .02) Mid(i == 0 ? "\uE8BB" : "\uE921", Text.ICON, 7.5, 600, bx + c / 2, by + c / 2, .75 * hv, 0x3A1500); if (i == 0) Add(1, bx - 5, by - 6, c + 10, c + 12, Close, true); else Add(2, bx - 5, by - 6, c + 10, c + 12, () => N.ShowWindowAsync(Hwnd, 6), true); }
        Mid("Impostazioni", Text.UI, 14, 600, PX + PW / 2.0, PY + App.Dip(26), .95);
        Cv.T = (int)top; Cv.B = Math.Min(Cv.H, PY + PH - App.Dip(10)); double y = top - scroll;

        double hh = App.Dip(84); Card(x, y, w, hh); if (icon != null) Draw.Image(Cv, icon, x + App.Dip(16), y + (hh - icon.S) / 2, icon.S, 1, 1); Tx("LiquidDock", 18, 600, x + App.Dip(88), y + hh / 2 - App.Dip(11), 1); Tx(on ? "Versione " + Program.VERSION + (ram.Length > 0 ? "  \u00b7  sta usando " + ram + " MB di RAM" : "") : "La barra \u00e8 spenta", 12, 400, x + App.Dip(88), y + hh / 2 + App.Dip(12), .72, (int)(w - App.Dip(100))); y += hh + App.Dip(16);

        y = Header("Aspetto", x, y); double r = App.Dip(58); Card(x, y, w, 2 * r); Words("Dimensione", null, x, y, r, App.Dip(140)); // tre misure con il cursore che scivola
        double gw = App.Dip(252), gh = App.Dip(36), gsx = x + w - gw - App.Dip(12), gsy = y + (r - gh) / 2; int sel = 0; for (int i = 0; i < 3; i++) if (Math.Abs(Config.Icon - sizes[i]) < Math.Abs(Config.Icon - sizes[sel])) sel = i; Draw.Round(Cv, gsx, gsy, gw, gh, gh / 2, App.Ink, .11); double cell = (gw - App.Dip(6)) / 3; Draw.Round(Cv, gsx + App.Dip(3) + An.Get(10, sel, 17) * cell, gsy + App.Dip(3), cell, gh - App.Dip(6), gh / 2, 0xFFFFFF, App.Dark ? .25 : .9);
        string[] nm = { "Piccola", "Media", "Grande" }; for (int i = 0; i < 3; i++) { int k = i; Mid(nm[i], Text.UI, 12.5, i == sel ? 600 : 400, gsx + App.Dip(3) + cell * (i + .5), gsy + gh / 2, i == sel ? 1 : .8); Add(10 + i, gsx + App.Dip(3) + cell * i, gsy, cell, gh, () => { Config.Icon = sizes[k]; Send(1, (int)(sizes[k] * 10)); }); }
        y += r; Line(x, y, w); Words("Ingrandimento icone", Config.Zoom > 1.01 ? "Al passaggio del mouse: " + Config.Zoom.ToString("0.0#") + " volte" : "Nessuno", x, y, r, App.Dip(210)); double tw = App.Dip(214), tx = x + w - tw - App.Dip(20), th = App.Dip(6), cy = y + r / 2, f = An.Get(20, (Config.Zoom - 1) / .8, drag == 20 ? 70 : 20), kn = App.Dip(20); Draw.Round(Cv, tx, cy - th / 2, tw, th, th / 2, App.Ink, .18); Draw.Round(Cv, tx, cy - th / 2, Math.Max(th, tw * f), th, th / 2, 0x0A84FF, 1); Draw.Round(Cv, tx + (tw - kn) * f - 1, cy - kn / 2, kn + 2, kn + 2, kn / 2 + 1, 0, .16); Draw.Round(Cv, tx + (tw - kn) * f, cy - kn / 2, kn, kn, kn / 2, 0xFFFFFF, 1); Add(20, tx - App.Dip(8), cy - App.Dip(17), tw + App.Dip(16), App.Dip(34), null); y += r + App.Dip(16);

        y = Header("Comportamento", x, y); Card(x, y, w, 6 * r); y = Switch(30, "Nascondi quando \u00e8 coperta", "La barra lascia spazio alle finestre e torna dal bordo in basso", x, y, w, Config.Auto, () => { Config.Auto = !Config.Auto; Send(3, Config.Auto ? 1 : 0); }); Line(x, y, w);
        y = Switch(31, "Tasto Windows", "Apre il pannello delle app al posto del menu Start", x, y, w, Config.WinKey, () => { Config.WinKey = !Config.WinKey; Send(4, Config.WinKey ? 1 : 0); }); Line(x, y, w);
        y = Switch(35, "Traduci mentre scrivi", "Windows+T: scrivi nella tua lingua, esce in un'altra", x, y, w, Config.Translate, () => { Config.Translate = !Config.Translate; Send(7, Config.Translate ? 1 : 0); }); Line(x, y, w);
        y = Switch(32, "Vetro in movimento", "Se lo spegni, la barra compare negli screenshot", x, y, w, Config.Capture, () => { Config.Capture = !Config.Capture; Send(5, Config.Capture ? 1 : 0); Live(Config.Capture); }); Line(x, y, w);
        y = Switch(34, "Ricorda le icone del desktop", "Se Windows le sposta al riavvio, le rimette al loro posto", x, y, w, Config.Desk, () => { Config.Desk = !Config.Desk; Send(6, Config.Desk ? 1 : 0); }); Line(x, y, w);
        y = Switch(33, "Avvia all'accensione", "Parte da sola quando accedi a Windows", x, y, w, auto, () => { Program.AutoStart = !auto; auto = Program.AutoStart; }) + App.Dip(16);

        double bw = (w - App.Dip(10)) / 2; if (on) { double nx = Button(40, "Riavvia la barra", x, y, bw, null, () => { Program.Restart(); Later(); }); Button(41, "Torna alla barra di Windows", nx, y, bw, null, () => { N.PostMessageW(Bar, App.WM_QUIT_APP, IntPtr.Zero, IntPtr.Zero); Later(); }); } else Button(42, "Accendi la barra", x, y, w, 0x0A84FF, () => { Shell.Self(""); Later(); });
        y += App.Dip(48); Button(43, sure ? "Clicca di nuovo per disinstallare" : "Disinstalla LiquidDock\u2026", x, y, w, sure ? 0xFF453Au : (uint?)null, () => { if (!sure) { sure = true; sureAt = Environment.TickCount; return; } if (Environment.TickCount - sureAt < 700) return; Shell.Self("--disinstalla"); Close(); }); y += App.Dip(48);
        contentH = y + scroll - top; Cv.T = 0; Cv.B = Cv.H; double view = PY + PH - App.Dip(10) - top, max = Math.Max(0, contentH - view); if (max > 1) { double bh = Math.Max(App.Dip(28), view * view / contentH); Draw.Round(Cv, PX + PW - App.Dip(11), top + (view - bh) * (scroll / max), App.Dip(4), bh, App.Dip(2), App.Ink, .28); }
    }
    void Later() { N.SetTimer(Hwnd, (IntPtr)2, 700, IntPtr.Zero); }
    double Max { get { return Math.Max(0, contentH - (PY + PH - App.Dip(10) - top)); } }
    public override bool Animate(double dt) { bool a = base.Animate(dt); if (Closing) return a; target = Math.Max(0, Math.Min(Max, target)); if (scroll != target) { scroll += (target - scroll) * (1 - Math.Exp(-16 * dt)); if (!App.Motion || Math.Abs(target - scroll) < .4) scroll = target; a = Dirty = true; } return a; }

    // --- Mouse e tastiera ---------------------------------------------------------------
    void Follow() { POINT p; N.GetCursorPos(out p); int nx = gx + p.x - grip.x, ny = Math.Max(App.Screen.t - Pad, gy + p.y - grip.y); if (nx != X || ny != Y) MoveTo(nx, ny); }
    int Hit(IntPtr l) { int x = N.Lo(l), y = N.Hi(l); for (int i = hits.Count - 1; i >= 0; i--) { var h = hits[i]; if (x >= h.X && x < h.X + h.W && y >= h.Y && y < h.Y + h.H) return i; } return -1; }
    void Slide(IntPtr l) { foreach (var h in hits) if (h.Id == 20) { double v = Math.Max(0, Math.Min(1, (N.Lo(l) - h.X - App.Dip(18)) / (h.W - App.Dip(36)))); Config.Zoom = 1 + Math.Round(v * 16) / 20; Dirty = true; return; } }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (Closing && m >= 0x100 && m <= 0x20E) return IntPtr.Zero;
        switch (m) {
            case 0x05: { bool min = (int)w == 1; Bd.Active = !min && Visible && !Bd.Frozen; if (!min) { Dirty = true; Capturer.Wake(); } } return IntPtr.Zero;
            case 0x06: { bool fg = N.Lo(w) != 0; if (!fg) sure = false; if (Visible && !Closing) { Bd.Active = fg && !Bd.Frozen && !N.IsIconic(Hwnd); if (fg) { Read(); Capturer.Wake(); } Dirty = true; } } break; // in secondo piano il vetro resta fermo: niente lavoro per una finestra che non si guarda
            case 0x113: if (w == (IntPtr)2) N.KillTimer(Hwnd, w); { bool was = on; Alive(); if (was != on) Dirty = true; } return IntPtr.Zero;
            case 0x7E: case 0x1A: case 0x2E0: { bool d = App.Dark; double k = App.Scale; RECT s = App.Screen, t; App.ReadSystem(); t = App.Screen; if (d != App.Dark || k != App.Scale) { Text.Reset(); Dirty = true; } if (Visible && (k != App.Scale || s.l != t.l || s.t != t.t || s.r != t.r || s.b != t.b)) Reflow(); } return IntPtr.Zero;
            case 0x2A3: if (!moving && drag < 0) { hot = down = -1; sure = false; Dirty = true; } return IntPtr.Zero;
            case 0x200:
                { var tk = new TRACK { cb = Marshal.SizeOf(typeof(TRACK)), flags = 2, h = Hwnd }; if (!App.Test) N.TrackMouseEvent(ref tk); }
                if (moving) { Follow(); return IntPtr.Zero; } if (drag >= 0) { Slide(l); return IntPtr.Zero; }
                { int i = Hit(l), id = i < 0 ? -1 : hits[i].Id; if (id != hot) { hot = id; if (id != 43 && sure) sure = false; Dirty = true; } } return IntPtr.Zero;
            case 0x201: { int i = Hit(l), x = N.Lo(l), y = N.Hi(l); down = i < 0 ? -1 : hits[i].Id; Dirty = true; if (down == 20) { drag = 20; N.SetCapture(Hwnd); Slide(l); } else if (down < 0 && x >= PX && x < PX + PW && y >= PY && y < top) { moving = true; N.GetCursorPos(out grip); gx = X; gy = Y; N.SetCapture(Hwnd); } } return IntPtr.Zero;
            case 0x202: { int d = down; down = -1; Dirty = true; if (moving) { Follow(); moving = false; N.ReleaseCapture(); Regrab(); return IntPtr.Zero; } if (drag >= 0) { drag = -1; N.ReleaseCapture(); Send(2, (int)Math.Round(Config.Zoom * 100)); return IntPtr.Zero; } int i = Hit(l); if (i >= 0 && hits[i].Id == d && hits[i].Do != null) hits[i].Do(); } return IntPtr.Zero;
            case 0x215: moving = false; if (drag >= 0) { drag = down = -1; Send(2, (int)Math.Round(Config.Zoom * 100)); } return IntPtr.Zero;
            case 0x20A: target -= N.Hi(w) / 120.0 * App.Dip(80); Dirty = true; return IntPtr.Zero;
            case 0x8016: foreach (var q in hits) if (q.Id == (int)w) return N.Pack((int)(q.X + q.W / 2), (int)(q.Y + q.H / 2)); return IntPtr.Zero; // diagnostica
        }
        return base.On(m, w, l);
    }
}
