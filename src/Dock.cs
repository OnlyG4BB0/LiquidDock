using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

enum Kind { App, Launcher, Trash, Sep }
sealed class Item {
    public Kind K; public string Target = "", Exe = "", Aumid = "", Name = "", Pin; public Img Icon; public bool Asked, Alert; public readonly List<IntPtr> Wins = new List<IntPtr>();
    public double S = 1, X, W, BX, Jump = -1, JumpH = 1, Dot, Act, Seen; public bool Dying, Settle; public Badge Note; public Img Shown; public double NoteA, Bar, BarA; public Spring L = new Spring { To = 1 }, Off, Lift, Press; // comparsa, spostamento, sollevamento, pressione
    public double Life { get { return Math.Max(0, L.X); } set { L.X = value; } } public bool Running { get { return Wins.Count > 0; } }
}

sealed class Dock : GlassWindow {
    readonly List<Item> pins = new List<Item>(), run = new List<Item>(); List<Item> all = new List<Item>(); readonly Item launch = new Item { K = Kind.Launcher, Name = "App", Life = 1 }, trash = new Item { K = Kind.Trash, Name = "Cestino", Target = "cestino|0", Life = 1 }, sepRun = new Item { K = Kind.Sep }, sepTrash = new Item { K = Kind.Sep, Life = 1 }, sepStat = new Item { K = Kind.Sep, Life = 1 };
    public readonly TrayHost Tray = new TrayHost(); TrayFlyout flyTray; Band band; Menu menu; Osd osd; Sensor sensor; DeskWatch desk; uint confThread; IntPtr confWin; int confAt, lightAt; float light = -1; int spawned; bool panel, seen; string started = ""; readonly N.WinEventProc evp; readonly List<IntPtr> hooks = new List<IntPtr>(); uint shellMsg; IntPtr lastFg, lastApp, lastUser; int spoken;
    Spring hoverS, slideS = new Spring { X = 1, To = 1 }, statS; double labA, zoneA, zoneX, zoneW; Item label; double hover { get { return Math.Max(0, hoverS.X); } } double slide { get { return slideS.X; } }
    double mx = -1, pillL, pillW, itemsW, statW, icon, pad, gap, sepW, pillH, bottom, growth; int mouseX = -1, mouseY, hot = -1, hotStat = -1, down = -1, downStat = -1, downX, downY; bool inside, covered, full, reveal, dragging, quitting, appbar; string clock = "", date = ""; long trashN = -1;
    double[] sx = new double[6]; // inizio di: app in background, rete, volume, batteria, orologio, fine
    int statLast = -1, statAt, pageAsk, pageTry; double holdA;

    public Dock() { evp = OnEvent; Doubles = true; }
    public int BarHeight { get { return (int)(pillH + bottom); } }
    public void Setup() { Make("LiquidDock", false); menu = new Menu(); }
    public void PinApp(string id) { string t = @"shell:AppsFolder\" + id; if (pins.Exists(p => Eq(p.Aumid, id))) return; var i = Make(t); if (i == null) return; var r = run.Find(p => Eq(p.Aumid, id) || Eq(p.Exe, i.Exe) && !p.Aumid.Contains("_crx_")); Glide(() => { if (r != null) { run.Remove(r); i = r; i.Dying = false; i.L.To = 1; } i.Pin = t; pins.Add(i); SavePins(); }); }
    public bool Shown { get { return !full && (!covered || inside || reveal || panel || Flyout.Current != null || dragging); } }

    public void Start() {
        Make("LiquidDock", false); Metrics(); LoadPins(); flyTray = new TrayFlyout(Tray); menu = new Menu(); sensor = new Sensor(this); osd = new Osd { Set = (k, v) => { if (k == 0) { Status.SetVol((float)v); Dirty = true; } else Status.SetBright((float)v); } };
        shellMsg = N.RegisterWindowMessageW("SHELLHOOK"); N.RegisterShellHookWindow(Hwnd); N.WTSRegisterSessionNotification(Hwnd, 0); var gb = new Guid("8ffee2c6-2d01-46be-adb9-398addc5b4ff"); N.RegisterPowerSettingNotification(Hwnd, ref gb, 0);
        foreach (var r in new[] { new uint[] { 3, 3 }, new uint[] { 0xB, 0xB }, new uint[] { 0x16, 0x17 } }) hooks.Add(N.SetWinEventHook(r[0], r[1], IntPtr.Zero, evp, 0, 0, 2));
        Tray.Changed = () => { Rebuild(); flyTray.Refresh(); }; Tray.Repaint = () => { if (flyTray.Visible) flyTray.Dirty = true; }; if (!App.Test) { Tray.Start(); band = new Band { Changed = Notes }; band.Mine(Tray.Hwnd); Tray.HideTaskbar(); Adopt(); band.Adopt(Tray.Real); Tray.Announce(); }
        Status.Poll(); Clock(); Sync(); if (band != null) { uint again = N.RegisterWindowMessageW("TaskbarButtonCreated"); foreach (var i in all) foreach (var h in i.Wins) N.PostMessageW(h, again, IntPtr.Zero, IntPtr.Zero); } Show(); Cache.Ask(new List<string> { "TUTTE\t\t" + App.Dip(56) + "\t0\t" + (App.Dark ? 1 : 0) }); sensor.Fit(); N.SetTimer(Hwnd, (IntPtr)1, 2000, IntPtr.Zero); N.SetTimer(Hwnd, (IntPtr)4, 6000, IntPtr.Zero); N.SetTimer(Hwnd, (IntPtr)5, 400, IntPtr.Zero);
        desk = new DeskWatch(Hwnd); if (Config.Desk && !App.Test) desk.Start();
    }
    // Se la barra di Windows riservava spazio, lo si libera e lo si riserva per il Dock.
    void AutoHide() {
        if (Tray.Real == IntPtr.Zero) return; var d = new APPBAR { cb = Marshal.SizeOf(typeof(APPBAR)), h = Tray.Real }; int cur = (int)N.SHAppBarMessage(4, ref d);
        if (Config.OldAutoHide < 0) { Config.OldAutoHide = cur & 1; if (Config.Fresh) { Config.Auto = (cur & 1) != 0; Config.Fresh = false; } SavePins(); } if ((cur & 1) == 0) { d.l = (IntPtr)1; N.SHAppBarMessage(10, ref d); } Reserve(!Config.Auto);
    }
    IntPtr known, showHook; int ticks; RECT fr;
    void Adopt() { if (Tray.Real == IntPtr.Zero || Tray.Real == known) return; known = Tray.Real; appbar = false; AutoHide(); if (desk != null) desk.Ask("avvio", 3000); uint pid; N.GetWindowThreadProcessId(known, out pid); if (showHook != IntPtr.Zero) N.UnhookWinEvent(showHook); showHook = N.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, evp, pid, 0, 2); confThread = 0; } // barra di Windows nuova (Explorer riavviato): si registra tutto da capo
    // Riserva lo spazio in basso, cosi' le finestre ingrandite si fermano sopra la barra. Explorer accetta la richiesta solo se gli arriva
    // direttamente: per un attimo la nostra finestra "Shell_TrayWnd" passa dietro alla sua.
    void Reserve(bool on) {
        if (!on && !appbar) return; if (desk != null) desk.Ask("ricorda", 3000); // cambia lo spazio utile: Windows sposta un po' le icone del desktop
        var d = new APPBAR { cb = Marshal.SizeOf(typeof(APPBAR)), h = Hwnd, msg = App.WM_DATA }; if (Tray.Hwnd != IntPtr.Zero) N.SetWindowPos(Tray.Hwnd, (IntPtr)1, 0, 0, 0, 0, 0x13);
        try {
            if (!on) { N.SHAppBarMessage(1, ref d); appbar = false; return; } if (!appbar) N.SHAppBarMessage(0, ref d); appbar = true;
            double z = App.Dip(Config.Icon), q = Math.Max(.8, Math.Min(1.15, z / App.Scale / 44)); int tall = (int)(z + App.Dip(7 * q) + App.Dip(11 * q) + 2 * App.Dip(6)); // sempre la misura scelta, anche se la barra si e' ristretta per far stare tutto: lo spazio utile non deve cambiare da solo
            d.edge = 3; d.rc = App.Screen; d.rc.t = App.Screen.b - tall; N.SHAppBarMessage(2, ref d); d.rc.t = d.rc.b - tall; N.SHAppBarMessage(3, ref d);
        } finally { if (Tray.Hwnd != IntPtr.Zero && !quitting) { Tray.Front(); N.SetTimer(Hwnd, (IntPtr)8, 300, IntPtr.Zero); } } // Explorer in risposta rimostra la sua barra: la si rinasconde
    }
    public void Quit() {
        if (quitting) return; quitting = true; if (desk != null) desk.Stop(); foreach (var h in hooks) N.UnhookWinEvent(h); if (showHook != IntPtr.Zero) N.UnhookWinEvent(showHook); if (!App.Test) { try { Reserve(false); if (Tray.Hwnd != IntPtr.Zero) N.DestroyWindow(Tray.Hwnd); TrayHost.RestoreAll(); if (band != null) N.DestroyWindow(band.Hwnd); Program.Clean(); } catch (Exception e) { Log.Write(e); } } Hide(); N.PostQuitMessage(0);
    }

    // --- Misure -----------------------------------------------------------------
    double k = 1; int U(double v) { return App.Dip(v * k); } // tutto cresce e cala insieme alle icone
    void Metrics() { icon = App.Dip(Config.Icon); Fit(); }
    void Fit() { k = Math.Max(.8, Math.Min(1.15, icon / App.Scale / 44)); pad = U(9); gap = U(3); sepW = U(12); bottom = App.Dip(6); pillH = icon + U(7) + U(11); }
    double StatusWidth() {
        double c = Tray.Count > 0 ? U(28) : 0, s = U(Status.HasBattery ? 90 : 56); var a = Text.Get(clock, Text.UI, U(15), 600); var b = Text.Get(date, Text.UI, U(11.5), 400); double t = Math.Max(a == null ? 0 : a.W, b == null ? 0 : b.W) + U(16);
        sx[0] = 0; sx[1] = c; sx[2] = c + U(30); sx[3] = c + U(55); sx[4] = c + s; if (!Status.HasBattery) sx[3] = sx[4]; sx[5] = c + s + t; return sx[5];
    }
    void Rebuild() {
        Item held = down >= 0 && down < all.Count ? all[down] : null; all = new List<Item>(); all.Add(launch); all.AddRange(pins); sepRun.L.To = run.Exists(i => !i.Dying) ? 1 : 0; all.Add(sepRun); all.AddRange(run); all.Add(sepTrash); all.Add(trash); all.Add(sepStat);
        down = held == null ? -1 : all.IndexOf(held); if (dragging && down < 0) { dragging = false; N.ReleaseCapture(); SavePins(); } statW = StatusWidth(); statS.To = statW; if (statS.X == 0) statS.Snap(statW); Metrics(); double sw = App.Screen.r - App.Screen.l;
        for (int k = 0; k < 12; k++) { itemsW = 0; foreach (var i in all) { i.BX = itemsW; itemsW += i.K == Kind.Sep ? sepW : icon + 2 * gap; } if (itemsW + statW + 2 * pad + App.Dip(52) + icon * (Config.Zoom - 1) * 2.7 <= sw || icon <= App.Dip(24)) break; icon *= .92; Fit(); } // schermi piccoli: icone piu' piccole
        growth = icon * (Config.Zoom - 1) * 2.4; int sh = App.Dip(26), w = (int)Math.Min(sw, itemsW + statW + 2 * pad + 2 * growth + 2 * sh), h = (int)(pillH + bottom + icon * (Config.Zoom - 1) + App.Dip(46));
        Place(App.Screen.l + (int)((sw - w) / 2), App.Screen.b - h, w, h); Bd.Region(X, App.Screen.b - (int)(pillH + bottom), W, (int)(pillH + bottom), Math.Max(1, App.Dip(2))); Icons_();
    }
    void Layout() {
        double now = 0; foreach (var i in all) { i.BX = now; now += (i.K == Kind.Sep ? sepW : icon + 2 * gap) * i.Life; }
        double L = (W - (now + statS.X + 2 * pad)) / 2 + pad, m = mx - L, R = (icon + 2 * gap) * 2.7, x = 0, at = m; bool found = false;
        foreach (var i in all) {
            double bw = (i.K == Kind.Sep ? sepW : icon + 2 * gap) * i.Life; i.S = 1; if (i.K != Kind.Sep && hover > 0) { double t = Math.Abs(m - (i.BX + bw / 2)) / R; if (t < 1) i.S = 1 + (Config.Zoom - 1) * hover * (Math.Cos(Math.PI * t) + 1) / 2; }
            i.W = (i.K == Kind.Sep ? sepW : icon * i.S + 2 * gap) * i.Life; i.X = x; if (!found && bw > 0 && m < i.BX + bw) { at = m < 0 ? m : x + (m - i.BX) / bw * i.W; found = true; } x += i.W;
        }
        if (!found) at = x + (m - now); double left = hover > 0 ? mx - at : L; left = Math.Max(App.Dip(26) + pad, Math.Min(W - App.Dip(26) - pad - statS.X - x, left)); foreach (var i in all) i.X += left; pillL = left - pad; pillW = x + statS.X + 2 * pad;
        if (dragging && down >= 0) { var d = all[down]; d.Off.X = mouseX - (d.X + d.W / 2); d.Off.V = 0; }
    }
    // Cambia l'ordine o il numero delle icone facendole scivolare dalla vecchia posizione alla nuova.
    void Glide(Action change) {
        Layout(); var old = new Dictionary<Item, double>(); foreach (var i in all) old[i] = X + i.X + i.W / 2 + i.Off.X; change(); Rebuild(); Layout();
        foreach (var i in all) { double o; if (old.TryGetValue(i, out o) && i.K != Kind.Sep) { i.Off.X = o - (X + i.X + i.W / 2); i.Off.To = 0; } } Dirty = true;
    }

    // --- Disegno -----------------------------------------------------------------
    // Dietro il vetro si muove qualcosa ma la barra e' ferma: si ridisegna solo la striscia toccata, non tutta la barra decine di volte al secondo.
    Tint tint; int reach; bool strip;
    public override bool Retouch() {
        if (Cv == null || slide > 0 || Math.Abs(Zoom - 1) > .0012) return false; int n = Bd.Seen(ref Groups); if (Tint.Make(App.Dark, Bd.Luma, .92).A != tint.A) return false; if (n == 0) return true;
        int g = Backdrop.BLOCK * 2, o = Bd.X - X, l, r, first = W, last = 0, sum = 0; for (int i = 0; Next(ref i, g, o, out l, out r); ) sum += r - l; if (sum > W * 3 / 4) return false;
        try { strip = true; for (int i = 0; Next(ref i, g, o, out l, out r); ) { Cv.X0 = l; Cv.X1 = r; Cv.Clear(); Paint(); first = Math.Min(first, l); last = Math.Max(last, r); } N.GdiFlush(); } finally { strip = false; Cv.X0 = 0; Cv.X1 = Cv.W; }
        if (last > first && !App.Offscreen) Push(first, last); return true;
    }
    // La prossima striscia: gruppi vicini si uniscono, perche' il bordo del vetro guarda anche un po' di lato.
    bool Next(ref int i, int g, int o, out int l, out int r) {
        l = r = 0; while (i < Groups.Length) { if (!Groups[i]) { i++; continue; } l = Math.Max(0, i * g + o - reach); int e = ++i; for (; i < Groups.Length && (i - e) * g <= 2 * reach; i++) if (Groups[i]) e = i + 1; i = e; r = Math.Min(W, e * g + o + reach); if (r > l) return true; }
        return false;
    }
    protected override void Paint() {
        Layout(); double off = slide * (pillH + bottom + App.Dip(10)); int py = (int)Math.Round(H - bottom - pillH + off), pl = (int)Math.Round(pillL), pw = (int)Math.Round(pillW), ph = (int)pillH; if (py >= H) return; uint ink = App.Ink; if (!strip) tint = Tint.Make(App.Dark, Bd.Luma, .92);
        Draw.Shadow(Cv, pl, py, pw, ph, ph / 2.0, App.Dip(24), App.Dip(4), .36);
        var shape = Shape.Get(ph / 2.0, Math.Min(ph * .30, App.Dip(19)), Math.Min(ph * .40, App.Dip(26)), Math.Max(1.1, App.Scale), (ph + 1) / 2); Draw.Glass(Cv, pl, py, pw, ph, shape, Bd, X + pl, Y + py, tint, 1); reach = shape.Reach;
        double floor = py + pillH - U(11);
        foreach (var i in all) if (i.K == Kind.Sep) Draw.Round(Cv, Math.Round(i.X + i.W / 2), py + pillH * .24, Math.Max(1, App.Dip(1)), pillH * .52, 0, ink, .22 * Math.Min(1, i.Life)); else if (i.Lift.X <= .01) One(i, py, floor, ink);
        foreach (var i in all) if (i.K != Kind.Sep && i.Lift.X > .01) One(i, py, floor, ink); // quella che si sta trascinando sta sopra le altre
        Stat(py, ink); if (label != null && labA > .01) Label(label, floor);
    }
    void One(Item i, int py, double floor, uint ink) {
        double life = Math.Min(1.08, i.Life), s = icon * i.S * (.3 + .7 * life) * (1 - .11 * i.Press.X) * (1 + .13 * i.Lift.X), f = i.Jump < 0 ? 0 : i.Jump - Math.Floor(i.Jump), jump = 4 * f * (1 - f) * icon * .52 * i.JumpH, cx = i.X + i.W / 2 + i.Off.X, foot = icon * i.S * .055 * i.Press.X;
        if (i.Icon != null) Draw.Image(Cv, i.Icon, cx - s / 2, floor - s - jump - foot - App.Dip(9) * i.Lift.X, s, Math.Min(1, life) * i.Seen, 1 - .22 * Math.Max(0, i.Press.X));
        if (i.Dot > .01) { double d = Math.Max(3, U(4)), w = d + U(8) * i.Act; Draw.Round(Cv, cx - w / 2, py + pillH - U(7.5), w, d, d / 2, i.Alert ? 0xFF9F0A : ink, i.Dot * (i.Alert ? 1 : .55 + .42 * i.Act)); } // il puntino si allunga sull'app in primo piano
        if (i.Note == null || i.Icon == null) return; double top = floor - s - jump - foot - App.Dip(9) * i.Lift.X, al = Math.Min(1, life) * i.Seen;
        if (i.BarA > .01) { double bw = s * .66, bh = Math.Max(3, s * .085), bx = cx - bw / 2, by = top + s * .80; Draw.Round(Cv, bx - 1, by - 1, bw + 2, bh + 2, bh / 2 + 1, 0, .50 * i.BarA * al); Draw.Round(Cv, bx, by, bw, bh, bh / 2, 0xFFFFFF, .28 * i.BarA * al); int st = i.Note.State; if (st != 1) Draw.Round(Cv, bx, by, Math.Max(bh, bw * i.Bar), bh, bh / 2, st == 4 ? 0xFF453Au : st == 8 ? 0xFFD60Au : 0x30D158u, i.BarA * al); else Draw.Round(Cv, bx, by, bw, bh, bh / 2, 0x30D158, .55 * i.BarA * al); }
        if (i.NoteA > .01 && i.Shown != null) { double z = s * .46 * (.6 + .4 * i.NoteA); Draw.Image(Cv, i.Shown, cx + s * .47 - z * .74, top + s * .03 - z * .22, z, i.NoteA * al, 1); }
    }
    void Label(Item i, double floor) {
        var g = Text.Get(i.Name, Text.UI, App.Dip(13), 500, App.Dip(240)); if (g == null) return; int w = g.W + App.Dip(22), h = App.Dip(28); double a = Math.Min(1, labA), x = Math.Max(2, Math.Min(W - w - 2, i.X + i.Off.X + (i.W - w) / 2)), y = floor - icon * i.S - h - App.Dip(6) + (1 - a) * App.Dip(7);
        Draw.Round(Cv, x - 1, y - 1, w + 2, h + 2, h / 2.0 + 1, 0xFFFFFF, .22 * a); Draw.Round(Cv, x, y, w, h, h / 2.0, App.Dark ? 0x24262Cu : 0xF4F5F8u, .93 * a); Draw.Text(Cv, g, (int)(x + (w - g.W) / 2), (int)(y + (h - g.H) / 2), App.Ink, a);
    }
    void Stat(int py, uint ink) {
        double o = pillL + pillW - pad - statW; int cy = py + (int)(pillH / 2);
        if (zoneA > .01) Draw.Round(Cv, o + zoneX + 1, py + U(8), zoneW - 2, pillH - U(16), U(15), ink, (.15 + .20 * holdA) * zoneA);
        if (sx[1] > 0) Mid("\uE70E", 12, o + sx[1] / 2, cy, ink);
        double c = o + sx[1] + U(18); Mid(!Status.Online ? "\uF384" : Status.Wifi ? "\uE701" : "\uE839", 15, c, cy, ink); c += U(24); float v = Status.Vol; Mid(v < 0 || Status.Mute || v < .005 ? "\uE74F" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995", 15, c, cy, ink);
        if (Status.HasBattery) {
            double z = k * App.Scale, bw = 26 * z, bh = 13.4 * z, bx = c + 15 * z, by = cy - bh / 2, part = bw * Math.Max(.09, Status.Battery / 100.0); uint col = Status.Ac ? 0x30D158u : Status.Battery <= 15 ? 0xFF453Au : ink;
            Draw.Split(Cv, bx, by, bw, bh, 4.3 * z, part, col, .97, ink, .30); Draw.Split(Cv, bx + bw + 1.1 * z, cy - 2.3 * z, 1.9 * z, 4.6 * z, .95 * z, 0, ink, 0, ink, .55); // corpo e polo
            var t = Text.Get(Status.Battery.ToString(), Text.UI, (int)Math.Round(10.2 * z), 700); if (t != null) { int split = (int)Math.Round(bx + part), tx = (int)Math.Round(bx + (bw - t.W + 2) / 2), ty = (int)Math.Round(cy - t.H / 2.0); Cv.R = split; Draw.Text(Cv, t, tx, ty, col == ink && !App.Dark || col == 0xFF453A ? 0xFFFFFFu : 0x101216u, 1); Cv.R = Cv.W; Cv.L = split; Draw.Text(Cv, t, tx, ty, ink, 1); Cv.L = 0; }
        }
        double q = o + (sx[4] + sx[5]) / 2; var a = Text.Get(clock, Text.UI, U(15), 600); var b = Text.Get(date, Text.UI, U(11.5), 400); if (a == null || b == null) return; int th = a.H + b.H - U(2); Draw.Text(Cv, a, (int)(q - a.W / 2.0), cy - th / 2, ink, 1); Draw.Text(Cv, b, (int)(q - b.W / 2.0), cy - th / 2 + a.H - U(2), ink, .78);
    }
    void Mid(string g, double px, double cx, int cy, uint ink) { var t = Text.Get(g, Text.ICON, U(px), 400); if (t != null) Draw.Text(Cv, t, (int)(cx - t.W / 2.0), cy - t.H / 2, ink, .95); }

    static bool Ease(ref double v, double to, double rate, double dt) { if (v == to) return false; v += (to - v) * (1 - Math.Exp(-rate * dt)); if (Math.Abs(v - to) < .003) v = to; return true; }
    static bool EaseP(ref double v, double to, double rate, double dt) { if (v == to) return false; v += (to - v) * (1 - Math.Exp(-rate * dt)); if (Math.Abs(v - to) < .3) v = to; return true; }
    public override bool Animate(double dt) {
        if (Bd.Frozen && !App.Offscreen && Shown && slideS.To == 1 && slideS.X > .99) Bd.Grab(); // vetro fermo: si fotografa lo sfondo un attimo prima di comparire
        if (!App.Motion) dt = 1; bool a; slideS.To = Shown ? 0 : 1; a = slideS.Step(dt, Shown ? 330 : 260, Shown ? .80 : 1); hoverS.To = inside && Shown ? 1 : 0; a |= hoverS.Step(dt, 340, hoverS.To > 0 ? .82 : 1); a |= statS.Step(dt, 300, .9, .2); if (inside && mouseX >= 0) { double d = mouseX - mx; if (Math.Abs(d) > .3) { mx += d * (1 - Math.Exp(-38 * dt)); a = true; } else mx = mouseX; }
        bool gone = false; for (int n = 0; n < all.Count; n++) {
            var i = all[n]; i.Press.To = n == down && !dragging ? 1 : 0; i.Lift.To = n == down && dragging ? 1 : 0; a |= i.Press.Step(dt, 900, .55, .003); a |= i.Lift.Step(dt, 420, .62, .003); if (i.Lift.To == 0) a |= i.Off.Step(dt, 300, .78, .2); a |= i.L.Step(dt, i.L.To > 0 ? 260 : 320, i.L.To > 0 ? .72 : 1, .003); if (i.Dying && i.Life < .02) gone = true; if (i.K == Kind.Sep) continue;
            a |= Ease(ref i.Dot, i.Running ? 1 : 0, 12, dt); a |= Ease(ref i.Act, i.Running && i.Wins.Contains(lastFg) ? 1 : 0, 14, dt); a |= Ease(ref i.Seen, i.Icon != null ? 1 : 0, 14, dt); if (i.Note != null) { bool nt = i.Note.Icon != null, br = i.Note.State != 0; if (nt) i.Shown = i.Note.Icon; a |= Ease(ref i.NoteA, nt ? 1 : 0, 16, dt); a |= Ease(ref i.BarA, br ? 1 : 0, 10, dt); if (br) a |= Ease(ref i.Bar, i.Note.Part, 9, dt); else if (i.BarA == 0) i.Bar = 0; }
            if (i.Jump >= 0) { double was = i.Jump; i.Jump += dt * (i.Settle ? 2.7 : 1.62); if (Math.Floor(i.Jump) > Math.Floor(was)) { if (i.Settle) { i.Jump = -1; i.Settle = false; i.JumpH = 1; } else if (i.Jump >= 7 || i.Running && !i.Alert || i.Alert && i.Jump >= 3) { i.Settle = true; i.JumpH = .22; } } a = true; } // salta finche' l'app non si apre, poi un ultimo rimbalzo piccolo
        }
        if (gone) { run.RemoveAll(i => i.Dying && i.Life < .02); Rebuild(); a = true; }
        if (hover > 0) Hot(); bool lab = hot >= 0 && hot < all.Count && hover > .35 && inside && !dragging && Flyout.Current == null; if (lab) label = all[hot]; a |= Ease(ref labA, lab ? 1 : 0, lab ? 16 : 22, dt);
        bool z = hotStat >= 0 && inside; if (z) { double x0 = sx[hotStat], w0 = sx[hotStat + 1] - x0; if (zoneA < .05) { zoneX = x0; zoneW = w0; } else { a |= EaseP(ref zoneX, x0, 24, dt); a |= EaseP(ref zoneW, w0, 24, dt); } } a |= Ease(ref zoneA, z ? 1 : 0, 18, dt); a |= Ease(ref holdA, downStat >= 1 && downStat == hotStat ? 1 : 0, downStat >= 1 ? 5 : 16, dt); // si illumina mentre lo tieni premuto
        bool live = slide < 1 && !Bd.Frozen && !locked; if (Bd.Active != live) { Bd.Active = live; if (live) Capturer.Wake(); } if (a) Dirty = true; return a;
    }

    // --- Mouse -----------------------------------------------------------------
    void Hot() {
        int h = -1, s = -1; if (inside) { for (int i = 0; i < all.Count; i++) if (all[i].K != Kind.Sep && !all[i].Dying && mouseX >= all[i].X && mouseX < all[i].X + all[i].W) h = i; double o = pillL + pillW - pad - statW; for (int i = 0; i < 5; i++) if (mouseX >= o + sx[i] && mouseX < o + sx[i + 1]) s = i; }
        if (h != hot || s != hotStat) { hot = h; hotStat = s; Dirty = true; }
    }
    public void Mouse(int x, int y) {
        mouseX = x; mouseY = y; if (!inside) { inside = true; if (hover < .06) mx = x; } if (down >= 0 && !dragging && all[down].Pin != null && Math.Abs(x - downX) > App.Dip(10)) { N.KillTimer(Hwnd, (IntPtr)6); dragging = true; N.SetCapture(Hwnd); }
        if (dragging) { var it = all[down]; int from = pins.IndexOf(it); for (int k = 0; k < pins.Count; k++) if (k != from && x > pins[k].X && x < pins[k].X + pins[k].W && (k > from ? x > pins[k].X + pins[k].W * .5 : x < pins[k].X + pins[k].W * .5)) { int to = k; Glide(() => { pins.RemoveAt(from); pins.Insert(to, it); }); down = all.IndexOf(it); break; } }
        Hot(); Dirty = true;
    }
    public void Press(int x, int y) { Mouse(x, y); down = hot; downStat = hotStat; downX = x; downY = y; if (Flyout.Current != null) { bool same = down >= 0 && Flyout.Current.Owner == (object)all[down] || downStat == 0 && Flyout.Current == flyTray; Flyout.Current.Close(); if (same) down = downStat = -1; } if (downStat >= 1 || down >= 0 && all[down].K != Kind.Launcher) N.SetTimer(Hwnd, (IntPtr)6, downStat >= 1 ? 420u : 560u, IntPtr.Zero); }
    public void Release(int x, int y) {
        N.KillTimer(Hwnd, (IntPtr)6); int d = down, s = downStat; down = downStat = -1; if (dragging) { dragging = false; N.ReleaseCapture(); SavePins(); Dirty = true; Leave(); return; } Mouse(x, y); if (d >= 0 && d == hot) { bool sh = N.GetAsyncKeyState(16) < 0; Click(all[d], sh, sh && N.GetAsyncKeyState(17) < 0); } else if (s >= 0 && s == hotStat) ClickStat(s); Dirty = true;
    }
    public void Leave() {
        if (dragging) return; POINT p; N.GetCursorPos(out p); if (Flyout.Current == null && Near(p)) { N.SetTimer(Hwnd, (IntPtr)3, 120, IntPtr.Zero); return; } // ancora sulla pillola: si ricontrolla tra poco
        inside = false; hot = hotStat = down = -1; Dirty = true; Cover();
    }
    bool Near(POINT p) { return p.x >= X + pillL && p.x <= X + pillL + pillW && p.y >= App.Screen.b - (int)(pillH + bottom) && p.y < App.Screen.b + 2; }
    public void Reveal() { if (full) return; reveal = true; N.SetTimer(Hwnd, (IntPtr)3, 120, IntPtr.Zero); Dirty = true; Trash(4000); }
    int Top { get { return App.Screen.b - (int)(pillH + bottom) - App.Dip(10); } }
    int CenterOf(Item i) { return X + (int)(i.X + i.W / 2); }

    void Click(Item i, bool fresh, bool admin = false) {
        i.Alert = false; if (i.K == Kind.Launcher) { Panel("LiquidDockLauncher", "--launcher " + (App.Screen.b - Top) + " " + CenterOf(launch)); return; } if (i.K == Kind.Trash) { Shell.Run("shell:RecycleBinFolder"); return; }
        if (i.Wins.Count == 0 || fresh) { Start(i, admin); return; } if (i.Wins.Count == 1) { var h = i.Wins[0]; if (h == N.GetAncestor(N.GetForegroundWindow(), 3) && !N.IsIconic(h)) Shell.Minimize(h); else Shell.Activate(h); return; } menu.OpenAt(CenterOf(i), Top, WindowsOf(i), i);
    }
    void Start(Item i, bool admin = false) { i.Jump = 0; i.JumpH = 1; i.Settle = false; if (admin && Cache.Admin(i.Target)) Shell.Admin(i.Target); else Shell.Run(i.Target); Dirty = true; } // Ctrl+Maiusc+clic: come amministratore, come nella barra di Windows
    void Nth(int n, bool fresh, bool admin) { // Windows+1...9, 0: le app nell'ordine di questa barra
        var l = all.FindAll(q => q.K == Kind.App && !q.Dying); if (n > l.Count) return; var i = l[n - 1]; App.Nudge(); if (fresh || i.Wins.Count < 2) { Click(i, fresh, admin); return; }
        int at = i.Wins.IndexOf(N.GetAncestor(N.GetForegroundWindow(), 3)); Shell.Activate(i.Wins[at < 0 ? i.Wins.Count - 1 : (at + 1) % i.Wins.Count]); // piu' finestre: l'ultima usata, poi una dopo l'altra
    }
    List<Entry> WindowsOf(Item i) { var l = new List<Entry>(); foreach (var h in i.Wins) { var w = h; string t = N.Title(w); l.Add(new Entry(t.Length > 0 ? t : i.Name, N.IsIconic(w) ? "\uE921" : "\uE8A7", () => Shell.Activate(w))); } return l; }
    void ClickStat(int s) {
        double o = pillL + pillW - pad - statW; int cx = X + (int)(o + (sx[s] + sx[s + 1]) / 2); if (s == 0) { flyTray.OpenAt(cx, Top); return; }
        if (statLast == s && Environment.TickCount - statAt < N.GetDoubleClickTime()) { statLast = -1; Page(s); return; } statLast = s; statAt = Environment.TickCount;
        Panel("LiquidDockCentro", "--centro " + (X + (int)(pillL + pillW)) + " " + Top);
    }
    // Pagina di dettaglio del centro: 1 reti, 2 audio, 3 batteria, 4 calendario.
    void Page(int s) {
        int p = s == 1 ? 1 : s == 2 ? 3 : s == 3 ? 4 : 5; if (Open("LiquidDockCentro")) { N.PostMessageW(N.FindWindowW("LiquidDockCentro", null), App.WM_PAGE, (IntPtr)p, IntPtr.Zero); return; } double o = pillL + pillW - pad - statW;
        if (spawned != 0 && started == "LiquidDockCentro" && Environment.TickCount - spawned < 900) { pageAsk = p; pageTry = 0; N.SetTimer(Hwnd, (IntPtr)7, 30, IntPtr.Zero); return; } // si sta gia' aprendo: appena c'e' gli si dice dove andare
        spawned = 0; Panel("LiquidDockCentro", "--centro " + (X + (int)(pillL + pillW)) + " " + Top + " " + Centro.Names[p] + " " + (X + (int)(o + (sx[s] + sx[s + 1]) / 2)));
    }
    public static bool Open(string cls) { IntPtr h = N.FindWindowW(cls, null); return h != IntPtr.Zero && N.IsWindowVisible(h) && N.GetWindowTextLengthW(h) == 0; } // con un titolo = si sta gia' chiudendo
    // Launcher e centro notifiche sono processi a parte: un secondo clic li chiude.
    void Panel(string cls, string args) {
        if (Open(cls)) { started = ""; WinKey.Cancel(); N.PostMessageW(N.FindWindowW(cls, null), 0x10, IntPtr.Zero, IntPtr.Zero); return; } if (spawned != 0 && Environment.TickCount - spawned < 600 && started == cls) return; started = cls; // si sta gia' aprendo
       
        spawned = Environment.TickCount | 1; Capturer.Hold(900); if (!Shell.Self(args)) WinKey.Cancel(); else { panel = true; seen = false; N.SetTimer(Hwnd, (IntPtr)3, 120, IntPtr.Zero); Reveal(); } // il timer 3 si accorge quando il pannello si chiude, anche se davanti c'e' un video a schermo intero
    }
    // Traduttore: un secondo Windows+T lo chiude, o lo riporta davanti se si era cliccato altrove.
    void Translate() {
        const string C = "LiquidDockTraduci"; if (Open(C)) { IntPtr h = N.FindWindowW(C, null); WinKey.Cancel(); if (N.GetForegroundWindow() == h) N.PostMessageW(h, 0x100, (IntPtr)27, IntPtr.Zero); else App.Focus(h); return; } // come Esc: con del testo scritto prima svuota, e Ctrl+Z lo riporta
        if (spoken != 0 && Environment.TickCount - spoken < 700) return; spoken = Environment.TickCount | 1; IntPtr f = N.GetAncestor(N.GetForegroundWindow(), 2); if (!Writer.Good(f)) f = lastUser; Capturer.Hold(900); if (!Shell.Self("--traduci " + f.ToInt64())) WinKey.Cancel();
    }
    void Context() {
        var l = new List<Entry>(); object owner = this; int cx = X + mouseX;
        if (hot >= 0) {
            var i = all[hot]; owner = i; cx = CenterOf(i); if (i.K == Kind.Trash) { l.Add(new Entry("Apri", "\uE838", () => Shell.Run("shell:RecycleBinFolder"))); l.Add(new Entry("Svuota il Cestino\u2026", "\uE74D", () => App.Sta(() => { N.SHEmptyRecycleBinW(IntPtr.Zero, null, 0); trashAt = 0; })) { On = trashN > 0 }); }
            else if (i.K == Kind.App) {
                l.AddRange(WindowsOf(i)); if (l.Count > 0) l.Add(new Entry { Sep = true }); l.Add(new Entry(i.Running ? "Nuova finestra" : "Apri", "\uE8A7", () => Start(i))); if (Cache.Admin(i.Target)) l.Add(new Entry("Esegui come amministratore", "\uE7EF", () => Start(i, true)));
                if (i.Exe.Length > 3 && !i.Aumid.Contains("_crx_") && !i.Exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(i.Exe)) l.Add(new Entry("Apri percorso file", "\uE838", () => Shell.Reveal(i.Exe)));
                if (i.Pin != null) l.Add(new Entry("Rimuovi dal Dock", "\uE77A", () => Glide(() => { pins.Remove(i); i.Pin = null; if (!run.Contains(i)) run.Add(i); if (!i.Running) { i.Dying = true; i.L.To = 0; } SavePins(); }))); else l.Add(new Entry("Mantieni nel Dock", "\uE718", () => Glide(() => { run.Remove(i); i.Pin = i.Target; pins.Add(i); SavePins(); })));
                if (i.Running) l.Add(new Entry(i.Wins.Count > 1 ? "Chiudi tutte le finestre" : "Chiudi", "\uE711", () => { foreach (var h in i.Wins.ToArray()) N.PostMessageW(h, 0x112, (IntPtr)0xF060, IntPtr.Zero); }));
            }
        }
        if (l.Count == 0) {
            l.Add(new Entry(Config.Translate ? "Traduci mentre scrivi   Win+T" : "Traduci mentre scrivi", "\uE8C1", Translate)); l.Add(new Entry("Impostazioni della barra\u2026", "\uE713", () => Shell.Self("--impostazioni"))); l.Add(new Entry { Sep = true });
            l.Add(new Entry("Nascondi quando \u00e8 coperto", "", () => { Config.Auto = !Config.Auto; Config.Save(); if (!App.Test) Reserve(!Config.Auto); Cover(); }) { Check = Config.Auto });
            l.Add(new Entry("Ingrandisci le icone", "", () => { Config.Zoom = Config.Zoom > 1.01 ? 1 : 1.4; Config.Save(); Reload(); }) { Check = Config.Zoom > 1.01 });
            l.Add(new Entry { Sep = true }); double[] sz = { 34, 42, 50 }; string[] nm = { "Barra piccola", "Barra media", "Barra grande" }; for (int n = 0; n < 3; n++) { double v = sz[n]; l.Add(new Entry(nm[n], "", () => { Config.Icon = v; Config.Save(); Reload(); }) { Check = Math.Abs(Config.Icon - v) < 4 }); } l.Add(new Entry { Sep = true });
            l.Add(new Entry("Mostra desktop", "\uE75B", () => N.PostMessageW(Tray.Real, 0x111, (IntPtr)407, IntPtr.Zero))); l.Add(new Entry("Gestione attivit\u00e0", "\uE9D9", () => Shell.Tool("taskmgr.exe", ""))); l.Add(new Entry("Impostazioni di Windows", "\uE770", () => Shell.Run("ms-settings:"))); l.Add(new Entry { Sep = true }); l.Add(new Entry("Torna alla barra di Windows", "\uE7E8", Quit));
        }
        menu.OpenAt(cx, Top, l, owner);
    }

    // --- App e finestre -----------------------------------------------------------------
    void LoadPins() {
        if (Config.Fresh && Config.Pins.Count == 0) { string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"); Config.Pins.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")); if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d, "*.lnk")) if (Path.GetFileName(f) != "File Explorer.lnk") Config.Pins.Add(f); }
        foreach (var p in Config.Pins) { var i = Make(p); if (i != null) { i.Pin = p; i.Life = 1; pins.Add(i); } else lost.Add(p); }
    }
    readonly List<string> lost = new List<string>(); // programmi che ora non si trovano (disco staccato, aggiornamento in corso): non si mostrano ma non si dimenticano
    void SavePins() { Config.Pins.Clear(); foreach (var i in pins) Config.Pins.Add(i.Pin); Config.Pins.AddRange(lost); Config.Save(); }
    static Item Make(string t) {
        bool app = t.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase); if (!app && !File.Exists(t)) return null; var i = new Item { Target = t, Name = app ? t.Substring(17) : Path.GetFileNameWithoutExtension(t) }; if (app) i.Aumid = t.Substring(17); else if (!t.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) i.Exe = t; Known(i); return i;
    }
    static bool Known(Item i) { var v = Cache.Info(i.Target); if (v == null || v.Length < 3) return false; if (v[0].Length > 0) i.Name = v[0]; if (v[1].Length > 0) i.Exe = v[1]; if (v[2].Length > 0) i.Aumid = v[2]; return true; }
    static bool Eq(string a, string b) { return a.Length > 0 && string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    void Sync() {
        var wins = Shell.List(); wins.Reverse(); var olds = new List<Item>(pins); olds.AddRange(run); var had = new Dictionary<Item, int>(); foreach (var i in olds) { had[i] = i.Wins.Count; i.Wins.Clear(); }
        foreach (var w in wins) {
            if (string.IsNullOrEmpty(w.Exe) && w.Aumid.Length == 0 || w.Exe.EndsWith(@"\ShellHost.exe", StringComparison.OrdinalIgnoreCase)) continue; // ShellHost: riquadri di Windows, non un'app
            bool pwa = w.Aumid.Contains("_crx_"), uwp = w.Exe.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase); Item f = olds.Find(i => Eq(i.Aumid, w.Aumid)); if (f == null && !pwa && !uwp) f = olds.Find(i => Eq(i.Exe, w.Exe) && !i.Aumid.Contains("_crx_"));
            if (f == null) { string t = w.Aumid.Length > 0 ? @"shell:AppsFolder\" + w.Aumid : w.Exe; var v = Cache.Info(t); if (w.Aumid.Length > 0 && v != null && v[0].Length == 0 && !uwp && w.Exe.Length > 0) { t = w.Exe; v = Cache.Info(t); } // identificativo non registrato: si usa l'eseguibile
                f = new Item { Target = t, Exe = uwp ? "" : w.Exe, Aumid = w.Aumid, Name = v != null && v[0].Length > 0 && !(pwa && t == w.Exe) ? v[0] : pwa || uwp ? N.Title(w.H) : Path.GetFileNameWithoutExtension(w.Exe) }; run.Add(f); olds.Add(f); }
            f.Wins.Add(w.H);
        }
        foreach (var i in run) { i.Dying = i.Wins.Count == 0; i.L.To = i.Dying ? 0 : 1; } foreach (var i in olds) if (i.Wins.Count == 0) i.Alert = false; Rebuild(); Newcomers(wins); Cover(wins);
    }
    void Notes() { foreach (var i in all) if (i.K == Kind.App) i.Note = band.Of(i.Wins) ?? (i.Note == null ? null : new Badge()); Dirty = true; }
    readonly HashSet<uint> met = new HashSet<uint>(); readonly List<uint> recent = new List<uint>(); bool counted; // programmi gia' visti, e quelli appena aperti da ricontrollare
    void Newcomers(List<AppWin> wins) {
        if (band == null) return; foreach (var w in wins) { uint p; N.GetWindowThreadProcessId(w.H, out p); if (!met.Add(p) || !counted || w.Exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase)) continue; recent.Add(p); N.SetTimer(Hwnd, (IntPtr)11, 4000, IntPtr.Zero); } counted = true; band.Prune(); Notes();
    }
    void Guard() { if (band == null || quitting) return; Tray.Front(); guard = Environment.TickCount; N.SetTimer(Hwnd, (IntPtr)10, 10, IntPtr.Zero); } int guard;
    void Cover() { Cover(null); }
    void Cover(List<AppWin> wins) {
        IntPtr fg = N.GetForegroundWindow(); bool f = Shell.Fullscreen(fg), c = false; if (Config.Auto && !f) { if (wins == null) wins = Shell.List(false); double w = itemsW + statW + 2 * pad, l = App.Screen.l + (App.Screen.r - App.Screen.l - w) / 2, t = App.Screen.b - pillH - bottom; foreach (var i in wins) if (!i.Min && i.Rc.l < l + w - 3 && i.Rc.r > l + 3 && i.Rc.b > t + 3 && i.Rc.t < App.Screen.b) { c = true; break; } }
        if (f != full || c != covered) { full = f; covered = c; Dirty = true; } if (sensor != null) sensor.Enable(!full);
    }
    int IconS { get { return App.Dip(Config.Icon * Math.Max(1.02, Config.Zoom)); } }
    static string IconKey(Item i) { return i.K == Kind.Launcher ? "launcher" : i.Target; }
    void Icons_() {
        var ask = new List<string>(); int s = IconS, b = (int)Math.Round(icon); foreach (var i in all) { if (i.K == Kind.Sep || i.Asked) continue; i.Asked = true; string k = IconKey(i); var m = Cache.Load(k, s, b, App.Dark); if (m != null) i.Icon = m; if (m == null || Cache.Stale(k, s, b, App.Dark) || i.K == Kind.App && Cache.Partial(i.Target)) ask.Add(Cache.Line(k, i.Exe, s, b, App.Dark)); }
        if (App.Offscreen && ask.Count > 0) { string f = Path.GetTempFileName(); File.WriteAllLines(f, ask); Cache.Serve(f); Loaded(); } else Cache.Ask(ask);
    }
    void Loaded() { // il processo di servizio ha finito qualcosa
        int s = IconS, b = (int)Math.Round(icon); bool redo = false; foreach (var i in all) { if (i.K == Kind.Sep) continue; if (i.Icon == null || i.Icon.S != s || i.Icon.SmallS != b) { var m = Cache.Load(IconKey(i), s, b, App.Dark); if (m != null) i.Icon = m; } if (i.K == Kind.App) { string n = i.Name, x = i.Exe; Known(i); if (n != i.Name) Dirty = true; if (x != i.Exe) N.SetTimer(Hwnd, (IntPtr)2, 200, IntPtr.Zero); if (i.Pin == null && i.Exe.Length > 0 && i.Target != i.Exe) { var v = Cache.Info(i.Target); if (v != null && v[0].Length == 0) { i.Target = i.Exe; i.Asked = false; redo = true; } } } }
        if (redo) Icons_(); Dirty = true;
    }
    // Modifiche in arrivo dalla finestra delle impostazioni: applicate subito e salvate.
    void Change(int key, int v) {
        switch (key) {
            case 1: Config.Icon = Math.Max(24, Math.Min(96, v / 10.0)); Config.Save(); Reload(); break;
            case 2: Config.Zoom = Math.Max(1, Math.Min(2.2, v / 100.0)); Config.Save(); Reload(); break;
            case 3: Config.Auto = v != 0; Config.Save(); if (!App.Test) Reserve(!Config.Auto); Cover(); break;
            case 4: Config.WinKey = WinKey.On = v != 0; Config.Save(); break;
            case 5: Config.Capture = v != 0; Config.Save(); foreach (var g in App.All) g.Live(Config.Capture); break;
            case 6: Config.Desk = v != 0; Config.Save(); if (Config.Desk) desk.Start(); else { desk.Stop(); Desk.Forget(); } break;
            case 7: Config.Translate = WinKey.T = v != 0; Config.Save(); break;
            case 8: { int a = v / 100, b = v % 100; if (a >= 0 && a < Lang.All.Length && b < Lang.All.Length) { Config.From = Lang.All[a].Id; Config.To = Lang.All[b].Id; Config.Save(); } } break;
            case 9: Config.At = v; Config.Save(); break;
        }
    }
    public void Reload() { Text.Reset(); foreach (var i in all) { i.Asked = false; i.Icon = null; } App.ReadSystem(); Metrics(); Rebuild(); sensor.Fit(); if (!App.Test) Reserve(!Config.Auto); Dirty = true; if (Bd.Frozen && slideS.X < .5) Regrab(); }
    void Clock() { var n = DateTime.Now; string c = n.ToString("HH:mm"), d = n.ToString("ddd d MMM"); if (c != clock || d != date) { clock = c; date = d; if (all.Count > 0) Rebuild(); } }

    void OnEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint th, uint t) { if (obj != 0 || quitting) return; if (ev == 0x8002) { if (h == Tray.Real && !quitting) { Tray.HideTaskbar(); Tray.Front(); } else if (N.Cls(h) == "XamlExplorerHostIslandWindow") Native(h, th); return; } if (ev == 3) { Guard(); if (StartOver(h)) { WinKey.Keep(); Click(launch, false); } Fg(h); } N.SetTimer(Hwnd, (IntPtr)2, 140, IntPtr.Zero); }
    // Con davanti un'app aperta come amministratore Windows non fa vedere i tasti agli altri programmi e il tasto Windows apre il menu Start: al suo posto si apre il pannello.
    bool StartOver(IntPtr h) {
        if (!WinKey.On || App.Test || !N.IsWindow(lastApp) || N.Cls(h) != "Windows.UI.Core.CoreWindow" || !Shell.Elevated(lastApp) || Shell.Elevated(Hwnd)) return false; string e = Path.GetFileName(Shell.ExeOf(h));
        return (e.Equals("StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase) || e.Equals("SearchHost.exe", StringComparison.OrdinalIgnoreCase)) && !Open("LiquidDockLauncher");
    }
    // Riquadro di Windows (cuffie, luminosita'): si riconosce dal nome del suo thread e lo si sostituisce col nostro.
    void Native(IntPtr h, uint th) {
        if (th != confThread) { IntPtr t = N.OpenThread(0x800, false, th), s; if (t == IntPtr.Zero) return; string n = ""; if (N.GetThreadDescription(t, out s) >= 0 && s != IntPtr.Zero) { n = Marshal.PtrToStringUni(s); N.LocalFree(s); } N.CloseHandle(t); if (App.Test) Log.Write("[prova] finestra di Explorer: " + n); if (n.IndexOf("HardwareConfirmator", StringComparison.OrdinalIgnoreCase) < 0) return; confThread = th; }
        confWin = h; confAt = Environment.TickCount | 1; float v = Status.Vol; bool m = Status.Mute; Status.Poll(); if (Math.Abs(Status.Vol - v) > .004 || Status.Mute != m || v < 0) { Box(0); N.ShowWindowAsync(h, 0); confAt = 0; } else Light();
    }
    void Light() { if (confAt != 0 && lightAt != 0 && Math.Abs(confAt - lightAt) < 1500) { N.ShowWindowAsync(confWin, 0); Box(1); confAt = 0; } }
    void Box(int k) { osd.Pop(k, k == 0 ? Math.Max(0, Status.Vol) : light, k == 0 && (Status.Mute || Status.Vol < 0), App.Screen.b - BarHeight - App.Dip(14)); Dirty = true; }
    void Fg(IntPtr h) { h = N.GetAncestor(h, 3); lastFg = h; string c = N.Cls(h); if (c == "LiquidDockLauncher") { seen = true; started = ""; WinKey.Flush(); } else if (c == "LiquidDockTraduci") { spoken = 0; WinKey.Flush(); } if (Writer.Good(h)) lastUser = h; if (c != "Shell_TrayWnd" && c != "ForegroundStaging" && c != "Windows.UI.Core.CoreWindow") lastApp = h; // finestre di servizio di Windows che passano davanti per un attimo
        foreach (var i in all) if (i.Alert && i.Wins.Contains(h)) i.Alert = false; Dirty = true; }
    public void Edge(uint m, IntPtr w, int x, int y) { On(m, w, N.Pack(x, y)); } // dalla striscia sul bordo
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (quitting && (m == 0x113 || m == shellMsg)) return IntPtr.Zero; // la barra di Windows e' gia' tornata: non la si tocca piu'
        if (App.Test && m != 0x113) App.Count("msg " + m.ToString("x") + (m == shellMsg ? " shell " + w : ""));
        if (m == shellMsg && m != 0) { int c = (int)(w.ToInt64() & 0x7FFF); if (c == 1 || c == 4) Guard(); if (c == 1 || c == 2 || c == 13) N.SetTimer(Hwnd, (IntPtr)2, 140, IntPtr.Zero); else if (c == 6 && (w.ToInt64() & 0x8000) != 0) foreach (var i in all) if (i.Wins.Contains(l) && l != N.GetForegroundWindow()) { if (!i.Alert) { i.Jump = 0; i.JumpH = 1; i.Settle = false; } i.Alert = true; Dirty = true; } return IntPtr.Zero; }
        switch (m) {
            case 0x113:
                if (w == (IntPtr)9) { desk.Tick(); return IntPtr.Zero; }
                if (w == (IntPtr)10) { Tray.Front(); if (Environment.TickCount - guard > 150) N.KillTimer(Hwnd, w); return IntPtr.Zero; } // la barra vera si rialza quando si apre una finestra: la si tiene sotto
                if (w == (IntPtr)11) { N.KillTimer(Hwnd, w); foreach (var p in recent) Tray.Again(p); recent.Clear(); return IntPtr.Zero; }
                if (w == (IntPtr)8) { N.KillTimer(Hwnd, w); if (!App.Test) { Tray.HideTaskbar(); Tray.Front(); } return IntPtr.Zero; }
                if (w == (IntPtr)1) { Clock(); if (Status.Poll()) Rebuild(); if (!App.Test) { Tray.HideTaskbar(); Tray.Front(); Adopt(); band.Adopt(Tray.Real); if (++ticks % 30 == 0) { WinKey.Rearm(); desk.Check(); } } Cover(); Trash(); } else if (w == (IntPtr)2) { N.KillTimer(Hwnd, w); Sync(); }
                else if (w == (IntPtr)3) { if (panel) { if (Open("LiquidDockLauncher") || Open("LiquidDockCentro") || Environment.TickCount - spawned < 1500 && !seen) { seen |= Open("LiquidDockLauncher") || Open("LiquidDockCentro"); return IntPtr.Zero; } panel = seen = false; spawned = 0; } POINT p; N.GetCursorPos(out p); var z = App.Screen; bool here = p.x >= z.l && p.x < z.r && p.y >= z.t && p.y < z.b; if (here && (Near(p) || reveal && p.y >= z.b - 3)) return IntPtr.Zero; if (inside && !dragging) { if (!here || p.x < X || p.x > X + W || p.y < Y + H - pillH - bottom - icon) { inside = false; hot = hotStat = -1; } else return IntPtr.Zero; } reveal = false; N.KillTimer(Hwnd, w); Dirty = true; Cover(); }
                else if (w == (IntPtr)5) { RECT r; if (N.GetWindowRect(N.GetForegroundWindow(), out r) && (r.l != fr.l || r.t != fr.t || r.r != fr.r || r.b != fr.b)) { fr = r; Cover(); } } // finestra ingrandita o a schermo intero
                else if (w == (IntPtr)4) { N.KillTimer(Hwnd, w); App.Trim(); }
                else if (w == (IntPtr)6) { N.KillTimer(Hwnd, w); if (dragging) return IntPtr.Zero; if (downStat >= 1 && downStat == hotStat) { int s = downStat; downStat = -1; Page(s); } else if (down >= 0 && down == hot) { down = -1; Context(); } Dirty = true; } // pressione lunga
                else if (w == (IntPtr)7) { if (Open("LiquidDockCentro")) { N.KillTimer(Hwnd, w); N.PostMessageW(N.FindWindowW("LiquidDockCentro", null), App.WM_PAGE, (IntPtr)pageAsk, IntPtr.Zero); } else if (++pageTry > 60) N.KillTimer(Hwnd, w); }
                return IntPtr.Zero;
            case 0x200: Mouse(N.Lo(l), N.Hi(l)); { var t = new TRACK { cb = Marshal.SizeOf(typeof(TRACK)), flags = 2, h = Hwnd }; N.TrackMouseEvent(ref t); } return IntPtr.Zero;
            case 0x2A3: if (!App.Test || w == (IntPtr)1) Leave(); return IntPtr.Zero;
            case 0x203: Mouse(N.Lo(l), N.Hi(l)); if (hotStat < 1) return IntPtr.Zero; goto case 0x201; // doppio clic: conta solo sulle icone di stato, un'app non va aperta due volte
            case 0x201: Press(N.Lo(l), N.Hi(l)); return IntPtr.Zero;
            case 0x202: Release(N.Lo(l), N.Hi(l)); return IntPtr.Zero;
            case 0x205: Mouse(N.Lo(l), N.Hi(l)); Context(); return IntPtr.Zero;
            case 0x208: if (hot >= 0 && all[hot].K == Kind.App) Start(all[hot]); return IntPtr.Zero;
            case 0x20A: if (hotStat >= 1 && hotStat <= 3 && Status.Vol >= 0) { Status.Turn(.04f * N.Hi(w) / 120f); Box(0); } return IntPtr.Zero;
            case 0x21: return (IntPtr)3; // MA_NOACTIVATE
            case 0x2B1: { int c = (int)w; if (c == 7) locked = true; else if (c == 8) locked = false; Dirty = true; Bd.Active = false; } return IntPtr.Zero; // schermo bloccato: niente catture
            case WM_TRASH: TrashIs(w.ToInt64()); return IntPtr.Zero;
            case App.WM_QUIET: Capturer.Hold(Math.Min(2000, (int)w)); return IntPtr.Zero;
            case App.WM_CONFIG: Change((int)w, (int)l); return IntPtr.Zero;
            case App.WM_DESK: desk.Changed(); return IntPtr.Zero;
            case App.WM_VOLKEY: if (w == (IntPtr)0xAD) Status.ToggleMute(); else Status.Nudge(w == (IntPtr)0xAF ? .02f : -.02f); Box(0); return IntPtr.Zero;
            case App.WM_WINKEY: if (w == (IntPtr)11) { App.Nudge(); Translate(); return IntPtr.Zero; } if (w == (IntPtr)12) { WinKey.Keep(true); return IntPtr.Zero; } if (w != IntPtr.Zero) { Nth((int)w, ((int)l & 1) != 0, (int)l == 3); return IntPtr.Zero; } WinKey.Ack(); Click(launch, false); return IntPtr.Zero;
            case 0x4A: { var c = (COPYDATA)Marshal.PtrToStructure(l, typeof(COPYDATA)); if (c.id == (IntPtr)0x4C44 && c.cb > 2 && c.cb < 1024) PinApp(Marshal.PtrToStringUni(c.p, c.cb / 2)); } return (IntPtr)1;
            case App.WM_ICONS: Loaded(); return IntPtr.Zero;
            case 0x8015: return (IntPtr)(w == IntPtr.Zero ? Tray.Count : w == (IntPtr)1 ? (Shown ? 1 : 0) : w == (IntPtr)20 ? Tray.Items.FindAll(i => i.Ok && i.Icon != null).Count : w == (IntPtr)30 ? NoteOf(l) : w == (IntPtr)50 ? (int)Math.Round(Status.Vol * 100) : w == (IntPtr)99 ? pins.Count : (int)w >= 100 && (int)w < 100 + all.Count ? (int)(all[(int)w - 100].X + all[(int)w - 100].W / 2) : (int)w >= 10 && (int)w < 15 ? (int)(pillL + pillW - pad - statW + (sx[(int)w - 10] + sx[(int)w - 9]) / 2) : all.Count); // diagnostica
            case App.WM_QUIT_APP: case 0x10: Quit(); return IntPtr.Zero;
            case 0x11: if (desk != null) desk.Last(); return (IntPtr)1;
            case 0x16: if (w != IntPtr.Zero) Quit(); return IntPtr.Zero;
            case 0x7E: case 0x2E0: Reload(); if (desk != null) desk.Ask("schermo", 4000); return IntPtr.Zero;
            case 0x1A: { bool d = App.Dark; App.ReadSystem(); if (d != App.Dark) Reload(); } return IntPtr.Zero;
            case 0x218: if (w == (IntPtr)0x8013) { if (l != IntPtr.Zero && Marshal.ReadInt32(l, 16) >= 4) { float v = Marshal.ReadInt32(l, 20) / 100f; if (light >= 0 && v != light) lightAt = Environment.TickCount | 1; light = v; Light(); } return (IntPtr)1; } WinKey.Rearm(); Status.Poll(); Rebuild(); return (IntPtr)1;
        }
        return base.On(m, w, l);
    }
    const uint WM_TRASH = 0x8006; volatile int trashAt; volatile bool trashBusy; bool locked;
    void Trash(int every = 20000) { // contare il Cestino puo' essere lento: ogni 20 secondi, o appena la barra ricompare, e in un thread a parte
        if (!Shown || trashBusy || App.Offscreen || trashAt != 0 && Environment.TickCount - trashAt < every) return; trashAt = Environment.TickCount | 1; trashBusy = true; IntPtr h = Hwnd;
        ThreadPool.QueueUserWorkItem(o => { try { var r = new RECYCLE { cb = Marshal.SizeOf(typeof(RECYCLE)) }; if (N.SHQueryRecycleBinW(null, ref r) == 0) N.PostMessageW(h, WM_TRASH, (IntPtr)r.count, IntPtr.Zero); } finally { trashBusy = false; } });
    }
    void TrashIs(long n) { if ((n > 0) != (trashN > 0) || trashN < 0) { trash.Target = n > 0 ? "cestino|1" : "cestino|0"; trash.Asked = false; trash.Icon = null; trashN = n; Rebuild(); } trashN = n; }

    int NoteOf(IntPtr h) { foreach (var i in all) if (i.Wins.Contains(h)) return i.Note == null ? 1 : 2 + (i.Note.Icon != null ? 4 : 0) + i.Note.State * 16 + (int)Math.Round(i.Note.Part * 100) * 256; return 0; }
    public void DemoNotes() { // numeri e avanzamento finti, per l'anteprima
        int S = 20; for (int k = 0; k < pins.Count; k++) { var b = new Badge(); if (k == 6) using (var d = new Dib(S, S)) { Draw.Round(d, 0, 0, S, S, S / 2.0, 0xF23F43, 1); var t = Text.Get("3", Text.UI, 14, 700); Draw.Text(d, t, (int)Math.Round((S - t.W) / 2.0 + .4), (S - t.H) / 2, 0xFFFFFF, 1); N.GdiFlush(); var p = new uint[S * S]; for (int z = 0; z < p.Length; z++) p[z] = PixelOf(d, z); b.Icon = Icons.Badge(p, S); } else if (k == 5) { b.State = 2; b.Part = .62; } else continue; pins[k].Note = b; pins[k].Shown = b.Icon; pins[k].NoteA = b.Icon != null ? 1 : 0; pins[k].BarA = b.State != 0 ? 1 : 0; pins[k].Bar = b.Part; }
    }
    static unsafe uint PixelOf(Dib d, int i) { return d.P[i]; }
    public void Demo(int hotIndex) { Metrics(); LoadPins(); Status.Poll(); Clock(); for (int k = 0; k < pins.Count; k++) if (k % 2 == 0) pins[k].Wins.Add((IntPtr)1); Rebuild(); slideS.Snap(0); foreach (var i in all) { i.Seen = 1; i.L.Snap(i == sepRun && run.Count == 0 ? 0 : 1); i.Dot = i.Running ? 1 : 0; } if (pins.Count > 2) pins[2].Act = pins[2].Running ? 1 : 0; Visible = true; if (hotIndex >= 0) { hoverS.Snap(1); inside = true; label = all[hotIndex]; labA = 1; Layout(); mx = mouseX = (int)((W - (itemsW + statW + 2 * pad)) / 2 + pad + all[hotIndex].BX + icon / 2); hot = hotIndex; } }
}

// Striscia invisibile di 2 pixel sul bordo basso: fa ricomparire il Dock senza controllare di continuo il mouse.
sealed class Sensor : Win {
    readonly Dock dock; bool on; public Sensor(Dock d) { dock = d; Doubles = true; Create("LiquidDockBordo", 0x80000u | 0x8 | 0x80 | 0x8000000, 0x80000000u, 0, 0, 1, 1); N.SetLayeredWindowAttributes(Hwnd, 0, 1, 2); }
    public void Fit() { var s = App.Screen; N.SetWindowPos(Hwnd, N.TOP, s.l, s.b - 2, s.r - s.l, 2, 0x10); }
    public void Enable(bool v) { if (v == on) return; on = v; N.ShowWindow(Hwnd, v ? 4 : 0); }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (m == 0x21) return (IntPtr)3; if (m >= 0x200 && m <= 0x20A) { int x = N.Lo(l) + App.Screen.l - dock.X, y = dock.H - App.Dip(30); dock.Reveal(); if (m == 0x200) dock.Mouse(x, y); else dock.Edge(m, w, x, y); return IntPtr.Zero; } // tasto destro, centrale, rotella e doppio clic valgono anche sul bordo
        return base.On(m, w, l);
    }
}
