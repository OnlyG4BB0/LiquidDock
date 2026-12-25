using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

sealed class AppEntry { public string Name, Id; public Img Icon; public bool Extra; public int Try; }

// Si apre con il tasto Windows: ricerca, cartelle, tutte le app, spegnimento. Processo a parte: alla chiusura libera tutta la sua memoria.
sealed class Launcher : Flyout {
    static readonly string[] noise = { "uninstall", "disinstalla", "website", "documentation", "release notes", "faq", "manuals", "module docs", "help", "readme", "install additional", "ocpubmgr" };
    static readonly string[] powG = { "\uE72E", "\uE708", "\uE777", "\uE7E8" }, powN = { "Blocca", "Sospendi", "Riavvia", "Spegni" };
    const string APPS = @"shell:AppsFolder\";
    List<AppEntry> apps = new List<AppEntry>(), view = new List<AppEntry>(), order = new List<AppEntry>(); List<Folder> folders = new List<Folder>(); Folder open1; volatile List<AppEntry> incoming;
    string query = "", edit; int cols, tcols, cellW, cellH, tileW, tileH, side, headH, footH, sel, hotPow = -1, armed = -1, hotSeg = -1, mx, my, downX, downY; double scroll, target, rootScroll; bool keyed, pending, pressed, hotBack, hotName;
    AppEntry hotApp, downApp, dragApp; Folder hotTile, downTile, dragPage; int leaveAt, tries; // trascinamento; tentativi di mettersi davanti: con il menu Start aperto Windows lo vieta, quindi prima lo si chiude
    // Passaggi tra pagine: si fotografano la vecchia e la nuova e si muovono le due immagini.
    Dib la, lb; bool fresh; int tk, dir; Spring tr; double rx, ry, rw; // 1 apre una cartella, 2 torna indietro, 3 cambia vista
    readonly Dictionary<object, double[]> pos = new Dictionary<object, double[]>(); double flow, fdt; Spring ghost, fly; AppEntry flyApp; double fx0, fy0, fs0, fx1, fy1, fs1, fa1;
    List<Entry> pop; int popX, popY, popW, popHot = -1; // menu del tasto destro

    public Launcher() { Make("LiquidDockLauncher", true); }
    bool Search { get { return query.Trim().Length > 0; } }
    bool Tiles { get { return !Search && !Folders.Flat && open1 == null; } } // siamo nella pagina delle cartelle
    int Count { get { return Tiles ? folders.Count : view.Count; } } int C { get { return Tiles ? tcols : cols; } } int CW { get { return Tiles ? tileW : cellW; } } int CH { get { return Tiles ? tileH : cellH; } }

    void Size() {
        cellW = App.Dip(112); cellH = App.Dip(106); side = App.Dip(24); headH = App.Dip(76); footH = App.Dip(58); int sw = App.Screen.r - App.Screen.l; cols = Math.Max(3, Math.Min(7, (sw - 2 * side - App.Dip(16)) / cellW));
        tcols = Math.Max(2, Math.Min(4, cols * cellW / App.Dip(180))); tileW = cols * cellW / tcols; tileH = App.Dip(206);
    }
    public void OpenAt(int bar, int from = 0) {
        Size(); Folders.Load(); apps = Cache.Apps(); Filter(); flow = 0; if (!App.Offscreen) First(); int bottom = App.Screen.b - bar; if (!App.Offscreen && Start_) WinKey.Esc(); Open((App.Screen.l + App.Screen.r) / 2, bottom, cols * cellW + 2 * side, Math.Min(App.Dip(636), bottom - App.Screen.t - App.Dip(16)), App.Dip(34)); if (from > 0) PivX = from - X; if (App.Offscreen) return; N.SetTimer(Hwnd, (IntPtr)4, 15, IntPtr.Zero); Load();
    }
    protected override void Closed() { N.PostQuitMessage(0); }
    static bool Start_ { get { return N.Cls(N.GetForegroundWindow()) == "Windows.UI.Core.CoreWindow"; } } // davanti c'e' il menu Start

    // --- Elenco e icone ----------------------------------------------------------
    void Load() { // prima le icone gia' pronte, poi si ricontrolla l'elenco delle app e si completa cio' che manca
        IntPtr h = Hwnd; bool dark = App.Dark; int s = App.Dip(56);
        App.Sta(() => { foreach (var m in new[] { "Mix", "Into", "DropIt", "AppMenu", "Pop" }) { var q = typeof(Launcher).GetMethod(m, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); if (q != null) System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(q.MethodHandle); } // pronti prima che servano, cosi' la prima animazione non scatta
            Thread.Sleep(550); Fill(h, s, dark, false); Thread.Sleep(250); Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; var fresh = Enumerate(); Cache.SaveApps(fresh); incoming = fresh; N.PostMessageW(h, App.WM_DATA, IntPtr.Zero, IntPtr.Zero); while (incoming != null) Thread.Sleep(5); Fill(h, s, dark, true); });
    }
    static Img Mini(Img m) { if (m != null && m.Small == null) { int k = App.Dip(23); m.Small = Icons.Resample(m.P, m.S, m.S, 0, 0, m.S, m.S, k, k); m.SmallS = k; } return m; } // versione piccola nitida per le anteprime nelle cartelle
    void First() { // le icone della prima pagina si caricano prima di aprire, divise tra i core: cosi' l'apertura non deve ridisegnare
        var need = new List<AppEntry>(); int rows = Tiles ? 3 : 6; if (Tiles) { for (int i = 0; i < folders.Count && i < tcols * rows; i++) for (int j = 0; j < folders[i].Apps.Count && j < 7; j++) need.Add(folders[i].Apps[j]); } else for (int i = 0; i < view.Count && i < cols * rows; i++) need.Add(view[i]);
        bool dark = App.Dark; int s = App.Dip(56); Par.Rows(0, need.Count, 1000000, (a, b) => { for (int i = a; i < b; i++) { var n = need[i]; n.Icon = Mini(Cache.Load(APPS + n.Id, s, 0, dark)); n.Try = 1; } }); foreach (var n in need) if (n.Icon != null) An.Set(n.GetHashCode() ^ 0x71374491, 1);
    }
    void Fill(IntPtr h, int s, bool dark, bool make) {
        int last = Environment.TickCount; while (true) {
            AppEntry n = null; lock (this) { foreach (var a in order) if (a.Icon == null && a.Try < (make ? 2 : 1)) { n = a; break; } if (n != null) n.Try = make ? 2 : 1; } if (n == null) break;
            string t = APPS + n.Id; var m = Cache.Load(t, s, 0, dark); if (m == null && make && (m = Icons.App(t, s, 0, dark)) != null) Cache.Save(t, 0, dark, m); n.Icon = Mini(m); if (m != null && Environment.TickCount - last > 60) { last = Environment.TickCount; N.PostMessageW(h, App.WM_ICONS, IntPtr.Zero, IntPtr.Zero); }
        }
        N.PostMessageW(h, App.WM_ICONS, IntPtr.Zero, IntPtr.Zero);
    }
    public static List<AppEntry> Enumerate() {
        var r = new List<AppEntry>(); var f = Icons.Item("shell:AppsFolder"); if (f == null) return r; var bh = new Guid("94f60519-2850-4924-aa5a-d15e84868039"); var ie = new Guid("70629033-e363-4a28-a567-0db78006e6d7"); object o;
        try { if (f.BindToHandler(IntPtr.Zero, ref bh, ref ie, out o) != 0) return r; var e = (IEnumShellItems)o; IShellItem i; uint n; while (e.Next(1, out i, out n) == 0 && n == 1) { string name = Icons.Name(i, 0), id = Icons.Name(i, 0x80018001); Marshal.ReleaseComObject(i); if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(id)) continue; string low = name.ToLowerInvariant(); bool x = id.StartsWith("http", StringComparison.OrdinalIgnoreCase); foreach (var w in noise) if (low.Contains(w)) x = true; r.Add(new AppEntry { Name = name, Id = id, Extra = x }); } Marshal.ReleaseComObject(e); }
        finally { Marshal.ReleaseComObject(f); }
        r.Sort((a, b) => string.Compare(a.Name, b.Name, CultureInfo.CurrentCulture, CompareOptions.IgnoreCase)); return r;
    }
    void Merge() {
        List<AppEntry> n; lock (this) { n = incoming; if (n == null) return; var old = new Dictionary<string, AppEntry>(); foreach (var a in apps) old[a.Id] = a; for (int i = 0; i < n.Count; i++) { AppEntry o; if (old.TryGetValue(n[i].Id, out o)) { o.Name = n[i].Name; o.Extra = n[i].Extra; n[i] = o; } } apps = n; Filter(true); incoming = null; } if (pending) { pending = false; if (Visible) Launch(view.Count > 0 ? view[0] : null); }
    }
    void Filter(bool keep = false) { // keep: stessi contenuti aggiornati, non si perde la posizione
        string q = query.Trim(); var r = new List<AppEntry>(); var c = CultureInfo.CurrentCulture.CompareInfo; const CompareOptions op = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace; folders = Folders.Build(apps);
        if (open1 != null) open1 = folders.Find(f => f.Id == open1.Id);
        if (q.Length > 0) { // prima chi comincia cosi', poi chi ha una parola che comincia cosi'; a parita' le app piu' usate. Vale anche il nome del programma: cmd, regedit, notepad
            var tail = new List<AppEntry>(); var top = new List<AppEntry>(); var last = new List<AppEntry>(); foreach (var a in apps) {
                int p = c.IndexOf(a.Name, q, op); string id = Short(a.Id); if (!a.Extra && string.Equals(id, q, StringComparison.OrdinalIgnoreCase)) { top.Add(a); continue; }
                if (p < 0) { if (q.Length >= 3 && !a.Extra && id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) last.Add(a); continue; } if (a.Extra || p > 0 && a.Name[p - 1] != ' ') { tail.Add(a); continue; }
                int lead = Lead(r, q, c, op), lo = p == 0 ? 0 : lead, hi = p == 0 ? lead : r.Count, u = Folders.Uses(a); while (lo < hi && Folders.Uses(r[lo]) >= u) lo++; r.Insert(lo, a);
            } r.AddRange(tail); r.InsertRange(0, top); if (r.Count == 0) r = last; }
        else if (open1 != null) r.AddRange(open1.Apps); else if (Folders.Flat) foreach (var a in apps) if (!a.Extra) r.Add(a);
        lock (this) { view = r; var o = new List<AppEntry>(r); if (r.Count == 0) foreach (var f in folders) for (int i = 0; i < f.Apps.Count && i < 7; i++) o.Add(f.Apps[i]); o.AddRange(apps); order = o; }
        hotApp = null; hotTile = null; if (!keep) { sel = 0; target = scroll = 0; keyed = false; } flow = App.Motion && !App.Offscreen ? .45 : 0; fresh = true; Dirty = true;
    }
    static string Short(string id) { int o = id.IndexOf(".exe.", StringComparison.OrdinalIgnoreCase); if (o > 0) id = id.Substring(0, o); int i = id.LastIndexOf('\\'); // Office: Microsoft.Office.WINWORD.EXE.15
        if (i >= 0) { id = id.Substring(i + 1); int d = id.LastIndexOf('.'); return d > 0 ? id.Substring(0, d) : id; } i = id.IndexOf('_'); if (i > 0) id = id.Substring(0, i); i = id.LastIndexOf('.'); return i >= 0 ? id.Substring(i + 1) : id; }
    static int Lead(List<AppEntry> r, string q, CompareInfo c, CompareOptions op) { int i = 0; while (i < r.Count && c.IsPrefix(r[i].Name, q, op)) i++; return i; }
    void Go(Folder f) {
        string back = null; if (f != null && Tiles) { rootScroll = scroll; Begin(1); Rect(folders.IndexOf(f)); } else if (f == null && open1 != null && !Search) { back = open1.Id; Begin(2); }
        open1 = f; edit = null; pos.Clear(); Filter(); flow = 0; if (back != null && Tiles) { scroll = target = Math.Max(0, Math.Min(Max, rootScroll)); Rect(folders.FindIndex(q => q.Id == back)); }
    }
    void View(bool flat) { if (Folders.Flat != flat && open1 == null && !Search) { dir = flat ? 1 : -1; Begin(3); } query = ""; bool same = Folders.Flat == flat; Folders.Flat = flat; if (!same) Folders.Save(); if (same) { Go(null); return; } open1 = null; edit = null; pos.Clear(); Filter(); flow = 0; }
    static void Need(ref Dib d, int w, int h) { if (d == null || d.W != w || d.H != h) { if (d != null) d.Dispose(); d = null; d = new Dib(w, h); } }
    void Begin(int kind) { if (App.Offscreen || !App.Motion || Cv == null) return; Need(ref la, W, H); Into(la); tk = kind; tr = new Spring { To = 1 }; fresh = true; }
    void Rect(int i) { if (i < 0) { rx = PX + PW / 2; ry = VT + VH / 2; } else { double x, y; Cell(i, out x, out y); rx = x + tileW / 2.0; ry = y + App.Dip(4) + Slot + App.Dip(8); } rw = 2 * Slot + App.Dip(16); }
    void Into(Dib d) { var keep = Cv; d.Clear(); Cv = d; try { Content(); } finally { d.T = 0; d.B = d.H; Cv = keep; } N.GdiFlush(); }
    void Mix() {
        double p = tr.X, q = Math.Max(0, Math.Min(1, p)), cx = PX + PW / 2.0, cy = PY + headH + (PH - headH - footH) / 2.0, z0 = rw / (cols * cellW); int t = PY + headH, b = PY + PH - footH; Cv.L = PX + 2; Cv.R = PX + PW - 2;
        if (tk == 1) { Fx.Layer(Cv, la, 1 + .14 * q, rx, ry, rx, ry, 1 - Math.Min(1, q * 2), t, b, true); Fx.Layer(Cv, lb, z0 + (1 - z0) * p, cx, cy, rx + (cx - rx) * p, ry + (cy - ry) * p, Math.Min(1, q * 1.9), t, b, true); }
        else if (tk == 2) { Fx.Layer(Cv, lb, 1.14 - .14 * p, rx, ry, rx, ry, Math.Min(1, q * 1.6), t, b, true); Fx.Layer(Cv, la, 1 + (z0 - 1) * p, cx, cy, cx + (rx - cx) * p, cy + (ry - cy) * p, 1 - Math.Min(1, q * 1.45), t, b, true); }
        else { double d = dir * App.Dip(84); Fx.Layer(Cv, la, 1, cx, cy, cx - d * q, cy, 1 - Math.Min(1, q * 1.9), t, b, true); Fx.Layer(Cv, lb, 1, cx, cy, cx + d * (1 - p), cy, Math.Min(1, q * 1.5), t, b, true); }
        Cv.L = 0; Cv.R = Cv.W;
    }
    void Flow(object key, ref double x, ref double y) { // le icone scivolano dal posto vecchio a quello nuovo
        double ty = y + scroll; double[] o; if (!pos.TryGetValue(key, out o)) { pos[key] = new[] { x, ty }; return; } if (flow > 0) { double k = 1 - Math.Exp(-15 * fdt); o[0] += (x - o[0]) * k; o[1] += (ty - o[1]) * k; x = o[0]; y = o[1] - scroll; } else { o[0] = x; o[1] = ty; }
    }

    // --- Misure ----------------------------------------------------------------
    int Bar { get { return !Search && open1 != null ? App.Dip(46) : 0; } } // riga con il nome della cartella aperta
    int VT { get { return PY + headH + Bar; } } int VH { get { return PH - headH - footH - Bar; } } int SegW { get { return App.Dip(176); } } int SegX { get { return PX + PW - side - SegW; } }
    double Max { get { return Math.Max(0, (Count + C - 1) / C * CH - VH + App.Dip(8)); } }
    public override bool Animate(double dt) {
        bool a = base.Animate(dt); target = Math.Max(0, Math.Min(Max, target)); if (scroll != target) { scroll += (target - scroll) * (1 - Math.Exp(-15 * dt)); if (!App.Motion || Math.Abs(target - scroll) < .4) scroll = target; a = Dirty = true; }
        fdt = dt; if (flow > 0) { flow = Math.Max(0, flow - dt); a = Dirty = true; } if (tk != 0) { if (!tr.Step(dt, 270, .84)) { tk = 0; if (la != null) la.Dispose(); if (lb != null) lb.Dispose(); la = lb = null; } a = Dirty = true; }
        if (ghost.Step(dt, 420, .6)) a = Dirty = true; if (flyApp != null) { if (!fly.Step(dt, 330, .95)) flyApp = null; a = Dirty = true; }
        if (dragApp != null) { if (my < VT + App.Dip(26) && target > 0) { target -= dt * 700; a = Dirty = true; } else if (my > VT + VH - App.Dip(26) && target < Max) { target += dt * 700; a = Dirty = true; } } return a;
    }
    void Cell(int i, out double x, out double y) { x = PX + side + i % C * CW; y = VT + i / C * CH - scroll; }
    int Slot { get { return App.Dip(72); } } double PanelX(double x) { return x + (tileW - 2 * Slot - App.Dip(16)) / 2.0 + App.Dip(8); }
    AppEntry AppAt(int x, int y, out Folder tile) { // app sotto il mouse; dentro una cartella chiusa valgono le prime tre icone (o quattro se sono esattamente quattro)
        tile = null; if (y < VT || y >= VT + VH || x < PX + side || x >= PX + side + C * CW) return null; int i = (int)((y - VT + scroll) / CH) * C + (x - PX - side) / CW; if (i < 0 || i >= Count) return null; if (!Tiles) return view[i];
        tile = folders[i]; double cx, cy; Cell(i, out cx, out cy); int gx = (int)Math.Floor((x - PanelX(cx)) / Slot), gy = (int)Math.Floor((y - cy - App.Dip(12)) / Slot); if (gx < 0 || gx > 1 || gy < 0 || gy > 1) return null; int k = gy * 2 + gx; return k < tile.Apps.Count && (k < 3 || tile.Apps.Count == 4) ? tile.Apps[k] : null;
    }
    int PowX(int i) { return PX + PW - side - (4 - i) * App.Dip(42) + App.Dip(6); }
    int HitPow(int x, int y) { int fy = PY + PH - footH; if (y < fy || y > PY + PH) return -1; for (int i = 0; i < 4; i++) if (x >= PowX(i) && x < PowX(i) + App.Dip(38)) return i; return -1; }
    int HitSeg(int x, int y) { int sy = PY + App.Dip(20); return x < SegX || x >= SegX + SegW || y < sy || y >= sy + App.Dip(42) ? -1 : (x - SegX) / (SegW / 2 + 1); }

    // --- Disegno ----------------------------------------------------------------
    void Tx(string s, double px, int wt, double x, double cy, double a, int maxW = 0, uint? ink = null) { var g = Text.Get(s, Text.UI, App.Dip(px), wt, maxW); if (g != null) Draw.Text(Cv, g, (int)x, (int)(cy - g.H / 2.0), ink ?? App.Ink, a); }
    void Mid(string s, string face, double px, int wt, double cx, double cy, double a, int maxW = 0, uint? ink = null) { var g = Text.Get(s, face, App.Dip(px), wt, maxW); if (g != null) Draw.Text(Cv, g, (int)(cx - g.W / 2.0), (int)(cy - g.H / 2.0), ink ?? App.Ink, a); }
    void Icon(AppEntry a, double x, double y, double s, double al) { if (a == dragApp || a == flyApp && fa1 > .5) al *= .3; if (a.Icon != null) Draw.Image(Cv, a.Icon, x, y, s, al * An.Get(a.GetHashCode() ^ 0x71374491, 1, 14, 0), 1); else Draw.Round(Cv, x + s * .07, y + s * .07, s * .86, s * .86, s * .25, App.Ink, .08 * al); }
    protected override void Paint() {
        Panel(); uint ink = App.Ink; int sx = PX + side, sh = App.Dip(42), sy = PY + App.Dip(20), sw = SegX - App.Dip(12) - sx;
        Draw.Round(Cv, sx, sy, sw, sh, sh / 2.0, ink, App.Dark ? .13 : .09); Mid("\uE721", Text.ICON, 16, 400, sx + App.Dip(24), sy + sh / 2.0, .7);
        var t = Text.Get(query.Length > 0 ? query : "Cerca un'app", Text.UI, App.Dip(16), 400, sw - App.Dip(66)); int tx = sx + App.Dip(44); if (t != null) Draw.Text(Cv, t, tx, sy + (sh - t.H) / 2, ink, query.Length > 0 ? 1 : .55); if (edit == null) Draw.Round(Cv, tx + (query.Length > 0 && t != null ? t.W : -3), sy + App.Dip(12), Math.Max(1, App.Dip(1.5)), sh - App.Dip(24), 0, 0x0A84FF, 1);
        Draw.Round(Cv, SegX, sy, SegW, sh, sh / 2.0, ink, App.Dark ? .13 : .09); int on = Search ? -1 : Folders.Flat ? 1 : 0; double sp = An.Get(7, Folders.Flat ? 1 : 0, 17), sa = An.Get(8, on < 0 ? 0 : 1, 18); Draw.Round(Cv, SegX + App.Dip(4) + sp * (SegW - App.Dip(8)) / 2.0, sy + App.Dip(4), (SegW - App.Dip(8)) / 2.0, sh - App.Dip(8), sh / 2.0, 0xFFFFFF, (App.Dark ? .24 : .85) * sa); for (int i = 0; i < 2; i++) { double bx = SegX + App.Dip(4) + i * (SegW - App.Dip(8)) / 2.0, bw = (SegW - App.Dip(8)) / 2.0; if (i != on && i == hotSeg) Draw.Round(Cv, bx, sy + App.Dip(4), bw, sh - App.Dip(8), sh / 2.0, ink, .08); Mid(i == 0 ? "Cartelle" : "Tutte", Text.UI, 13, i == on ? 600 : 400, bx + bw / 2, sy + sh / 2.0, i == on ? 1 : .8); }
        if (tk != 0) { if (lb == null || fresh) { Need(ref lb, W, H); Into(lb); fresh = false; } Mix(); } else Content();
        int fy = PY + PH - footH; Draw.Round(Cv, PX + side, fy, PW - 2 * side, Math.Max(1, App.Dip(1)), 0, ink, .12); string foot = dragApp == null ? Environment.UserName : Tiles ? "Lascia l'app sulla cartella in cui metterla" : open1 != null ? "Portala in alto per uscire dalla cartella" : "Lasciala su un'altra app per creare una cartella"; Tx(foot, dragApp == null ? 14 : 13, dragApp == null ? 600 : 400, PX + side + App.Dip(6), fy + footH / 2.0, .92);
        if (dragApp == null) { for (int i = 0; i < 4; i++) { int x = PowX(i), b = App.Dip(36), y = fy + (footH - b) / 2; double hp = An.Get(20 + i, i == hotPow || i == armed ? 1 : 0, 18); if (hp > .01) Draw.Round(Cv, x, y, b, b, b / 2.0, i == armed ? 0xFF453A : ink, (i == armed ? .9 : .16) * hp); Mid(powG[i], Text.ICON, 16, 400, x + b / 2.0, y + b / 2.0, .92, 0, i == armed ? 0xFFFFFF : ink); }
            if (hotPow >= 0 || armed >= 0) { int k = armed >= 0 ? armed : hotPow; var g = Text.Get(armed >= 0 ? "Clicca di nuovo: " + powN[k].ToLower() : powN[k], Text.UI, App.Dip(12), 400); if (g != null) Draw.Text(Cv, g, PowX(0) - g.W - App.Dip(12), fy + (footH - g.H) / 2, ink, .85); } }
        else { double s = App.Dip(52) + App.Dip(13) * ghost.X; if (dragApp.Icon != null) Draw.Image(Cv, dragApp.Icon, mx - s / 2, my - s / 2, s, .96, 1); }
        if (flyApp != null && flyApp.Icon != null) { double p = fly.X, s = fs0 + (fs1 - fs0) * p; Draw.Image(Cv, flyApp.Icon, fx0 + (fx1 - fx0) * p - s / 2, fy0 + (fy1 - fy0) * p - s / 2, s, 1 + (fa1 - 1) * Math.Min(1, p), 1); }
        if (pop != null) Pop();
    }
    // Quello che cambia da una pagina all'altra: nome della cartella, icone, barra di scorrimento.
    void Content() {
        uint ink = App.Ink; int sx = PX + side;
        if (Bar > 0) {
            double cy = PY + headH + Bar / 2.0 - App.Dip(5); if (hotBack) Draw.Round(Cv, sx, cy - App.Dip(16), App.Dip(32), App.Dip(32), App.Dip(16), ink, .16); Mid("\uE72B", Text.ICON, 14, 400, sx + App.Dip(16), cy, .95); string nm = edit ?? open1.Name; var g = Text.Get(nm.Length > 0 ? nm : " ", Text.UI, App.Dip(19), 600, PW / 2); int nx = sx + App.Dip(42);
            if (edit != null || hotName) Draw.Round(Cv, nx - App.Dip(8), cy - App.Dip(17), g.W + App.Dip(edit != null ? 22 : 44), App.Dip(34), App.Dip(11), ink, edit != null ? .16 : .10); Draw.Text(Cv, g, nx, (int)(cy - g.H / 2.0), ink, 1); if (edit != null) Draw.Round(Cv, nx + (nm.Length > 0 ? g.W : 0), cy - App.Dip(11), Math.Max(1, App.Dip(1.5)), App.Dip(22), 0, 0x0A84FF, 1); else if (hotName) Mid("\uE70F", Text.ICON, 13, 400, nx + g.W + App.Dip(18), cy, .8);
            Tx(open1.Apps.Count == 1 ? "1 app" : open1.Apps.Count + " app", 13, 400, sx + cols * cellW - App.Dip(64), cy, .65);
        }
        Cv.T = Math.Max(0, VT); Cv.B = Math.Min(Cv.H, VT + VH); int n = Count;
        for (int i = 0; i < n; i++) { double x, y; Cell(i, out x, out y); if (y + CH < VT || y > VT + VH) continue; Flow(Tiles ? (object)folders[i].Id : view[i], ref x, ref y); if (Tiles) Tile(folders[i], x, y, 1, keyed && i == sel); else One(view[i], x, y, 1, i); }
        Cv.T = 0; Cv.B = Cv.H;
        if (n == 0) Mid(apps.Count > 0 ? "Nessuna app. Premi Invio per cercare tra i file." : "Carico le app\u2026", Text.UI, 14, 400, PX + PW / 2, VT + VH / 2, .7);
        if (Max > 0) { double th = Math.Max(App.Dip(28), VH * VH / (VH + Max)), ty = VT + (VH - th) * (scroll / Max); Draw.Round(Cv, PX + PW - App.Dip(12), ty, App.Dip(4), th, App.Dip(2), ink, .28); }
    }
    void One(AppEntry a, double x, double y, double al, int i) {
        int hk = a.GetHashCode(); bool over = a == hotApp && pop == null, s = i == sel && (keyed || Search); double hv = An.Get(hk, over ? 1 : 0, 18), pr = An.Get(hk ^ 0x5bd1e995, over && pressed && dragApp == null ? 1 : 0, 30), ic = App.Dip(56) * (1 + .07 * hv) * (1 - .09 * pr), c0 = App.Dip(56); if (hv > .01 || s) Draw.Round(Cv, x + App.Dip(5), y + App.Dip(2), cellW - App.Dip(10), cellH - App.Dip(4), App.Dip(18), dragApp != null && over && a != dragApp ? 0x0A84FF : App.Ink, (dragApp != null && over && a != dragApp ? .45 : s && keyed ? .20 : s ? .13 : .13 * hv) * al);
        Icon(a, x + (cellW - ic) / 2, y + App.Dip(12) + (c0 - ic) / 2, ic, al); var g = Text.Get(a.Name, Text.UI, App.Dip(12), 400, cellW - App.Dip(18)); if (g != null) Draw.Text(Cv, g, (int)(x + (cellW - g.W) / 2), (int)y + App.Dip(75), App.Ink, .95 * al);
    }
    void Tile(Folder f, double x, double y, double al, bool s) {
        double w = 2 * Slot + App.Dip(16), px = PanelX(x) - App.Dip(8), py = y + App.Dip(4), h = w, ic = App.Dip(56); bool over = f == hotTile && pop == null, drop = over && dragApp != null; double r = App.Dip(28), hv = An.Get(f.Id.GetHashCode() ^ 0x2545f491, over ? 1 : 0, 16), gr = An.Get(f.Id.GetHashCode() ^ 0x1b873593, drop ? 1 : 0, 20) * App.Dip(5); px -= gr; py -= gr; w += 2 * gr; h += 2 * gr;
        Draw.Round(Cv, px, py, w, h, r, 0xFFFFFF, (App.Dark ? .16 : .55) * al); Draw.Round(Cv, px + 1, py + 1, w - 2, h - 2, r - 1, drop ? 0x0A84FF : App.Dark ? 0x2A2D36u : 0xEEF1F8u, (drop ? .75 : s ? .10 : .42 - .20 * hv) * al); px += gr; py += gr; h -= 2 * gr; // bordo chiaro e fondo leggero, come vetro piu' spesso
        for (int k = 0; k < f.Apps.Count && k < 4; k++) {
            double cx = px + App.Dip(8) + k % 2 * Slot, cy = py + App.Dip(8) + k / 2 * Slot;
            if (k < 3 || f.Apps.Count == 4) { var a = f.Apps[k]; bool big = a == hotApp && dragApp == null && pop == null; int hk = a.GetHashCode() ^ 0x3c6ef372; double q = ic * (1 + .09 * An.Get(hk, big ? 1 : 0, 20)) * (1 - .10 * An.Get(hk ^ 0x5bd1e995, big && pressed ? 1 : 0, 30)); Icon(a, cx + (Slot - q) / 2, cy + (Slot - q) / 2, q, al); }
            else { int m = App.Dip(23); double g = App.Dip(4), x0 = cx + (Slot - 2 * m - g) / 2; double y0 = cy + (Slot - 2 * m - g) / 2; for (int j = 0; j < 4 && 3 + j < f.Apps.Count; j++) { var a = f.Apps[3 + j]; double ax = x0 + j % 2 * (m + g), ay = y0 + j / 2 * (m + g); if (a.Icon != null) Draw.Image(Cv, a.Icon, ax, ay, m, (a == dragApp ? .3 : 1) * al, 1); else Draw.Round(Cv, ax, ay, m, m, m * .25, App.Ink, .08 * al); } }
        }
        string name = f.Name; if (hotApp != null && over && dragApp == null && f.Apps.Contains(hotApp)) name = hotApp.Name; var t = Text.Get(name, Text.UI, App.Dip(13), 600, tileW - App.Dip(16)); if (t != null) Draw.Text(Cv, t, (int)(x + (tileW - t.W) / 2), (int)(py + h + App.Dip(6)), App.Ink, .96 * al);
    }

    // --- Menu del tasto destro ------------------------------------------------------
    int PopRow { get { return App.Dip(31); } } int PopH() { int h = App.Dip(12); foreach (var e in pop) h += e.Sep ? App.Dip(9) : PopRow; return h; }
    void Menu(List<Entry> l) { pop = l; popHot = -1; popW = App.Dip(170); foreach (var e in l) { var g = e.Sep ? null : Text.Get(e.Text, Text.UI, App.Dip(13), 400, App.Dip(260)); if (g != null) popW = Math.Max(popW, g.W + App.Dip(60)); } An.Set(9, 0); An.Get(9, 1, 20); popX = Math.Max(PX + App.Dip(8), Math.Min(PX + PW - popW - App.Dip(8), mx)); popY = Math.Max(PY + App.Dip(8), Math.Min(PY + PH - PopH() - App.Dip(8), my)); Dirty = true; }
    void Pop() {
        int h = PopH(), popY = this.popY + (int)((1 - An.Get(9, 1, 20)) * App.Dip(9)); double pa = An.Get(9, 1, 20); Draw.Shadow(Cv, popX, popY, popW, h, App.Dip(16), App.Dip(18), App.Dip(4), .4 * pa); Draw.Round(Cv, popX - 1, popY - 1, popW + 2, h + 2, App.Dip(16) + 1, 0xFFFFFF, .22 * pa); Draw.Round(Cv, popX, popY, popW, h, App.Dip(16), App.Dark ? 0x24262Cu : 0xF6F7FAu, .97 * pa); int y = popY + App.Dip(6);
        double ha = An.Get(11, popHot >= 0 ? 1 : 0, 24); if (popHot >= 0) { int hy = App.Dip(6); for (int i = 0; i < popHot; i++) hy += pop[i].Sep ? App.Dip(9) : PopRow; if (ha < .05) An.Set(10, hy); else An.Get(10, hy, 34); } if (ha > .01) Draw.Round(Cv, popX + App.Dip(5), popY + An.Peek(10), popW - App.Dip(10), PopRow, App.Dip(11), 0x0A84FF, .95 * ha * pa);
        for (int i = 0; i < pop.Count; i++) { var e = pop[i]; if (e.Sep) { Draw.Round(Cv, popX + App.Dip(12), y + App.Dip(4), popW - App.Dip(24), Math.Max(1, App.Dip(1)), 0, App.Ink, .14); y += App.Dip(9); continue; } uint c = i == popHot ? 0xFFFFFF : App.Ink; if (!string.IsNullOrEmpty(e.Glyph)) Mid(e.Glyph, Text.ICON, 14, 400, popX + App.Dip(23), y + PopRow / 2.0, .9 * pa, 0, c); Tx(e.Text, 13, 400, popX + App.Dip(41), y + PopRow / 2.0, pa, popW - App.Dip(50), c); y += PopRow; }
    }
    int PopHit(int x, int yy) { if (x < popX || x >= popX + popW) return -1; int y = popY + App.Dip(6); for (int i = 0; i < pop.Count; i++) { int h = pop[i].Sep ? App.Dip(9) : PopRow; if (yy >= y && yy < y + h) return pop[i].Sep ? -1 : i; y += h; } return -1; }
    void AppMenu(AppEntry a) {
        var here = folders.Find(f => f.Apps.Contains(a)); var l = new List<Entry> { new Entry("Apri", "\uE8A7", () => Launch(a)) }; string exe; if (Shell.CanAdmin(APPS + a.Id, out exe)) l.Add(new Entry("Esegui come amministratore", "\uE7EF", () => Launch(a, true)));
        if (exe.Length > 3 && exe[1] == ':') l.Add(new Entry("Apri percorso file", "\uE838", () => { Close(); Shell.Reveal(exe); })); l.Add(new Entry("Mantieni nel Dock", "\uE718", () => { Pin(a.Id); Close(); })); l.Add(new Entry { Sep = true });
        l.Add(new Entry("Sposta in una cartella\u2026", "\uE8DE", () => { var m = new List<Entry> { new Entry("Nuova cartella", "\uE8F4", () => Create(a)), new Entry { Sep = true } }; foreach (var f in folders) if (f != here) { var to = f; m.Add(new Entry(f.Name, "\uE8B7", () => { Folders.Move(a, to.Id); Filter(true); })); } Menu(m); }));
        if (here != null && open1 == null) l.Add(new Entry("Mostra in \u201c" + here.Name + "\u201d", "\uE838", () => { query = ""; Go(here); })); Menu(l);
    }
    void TileMenu(Folder f) { var l = new List<Entry> { new Entry("Apri", "\uE838", () => Go(f)), new Entry("Rinomina", "\uE8AC", () => { Go(f); edit = f.Name; }) }; if (f.Mine) l.Add(new Entry("Sciogli la cartella", "\uE8F6", () => { Folders.Dissolve(f); open1 = null; Filter(); })); Menu(l); }
    void Create(params AppEntry[] a) { string id = Folders.New(a); Folders.Flat = false; query = ""; Filter(true); Go(folders.Find(f => f.Id == id)); edit = ""; Dirty = true; }
    public override void Close() { if (edit != null && open1 != null && Visible && !Closing) { Folders.Rename(open1.Id, edit); edit = null; } base.Close(); } // il nome scritto non va perso se si clicca fuori
    void Commit() { if (edit == null) return; if (open1 != null) Folders.Rename(open1.Id, edit); edit = null; Filter(true); }

    // --- Azioni ------------------------------------------------------------------
    void Launch(AppEntry a, bool admin = false) { if (a == null) { string q = query.Trim(); if (q.Length == 0) return; Close(); Shell.Run("search-ms:query=" + Uri.EscapeDataString(q)); return; } Folders.Used(a); admin = admin && Shell.CanAdmin(APPS + a.Id); Close(); if (admin) Shell.Admin(APPS + a.Id); else Shell.Run(APPS + a.Id); }
    static bool AsAdmin { get { return N.GetKeyState(16) < 0 && N.GetKeyState(17) < 0; } } // Ctrl+Maiusc con Invio o clic, come nel menu Start
    void Enter() { if (Tiles) { if (keyed && sel < folders.Count) Go(folders[sel]); return; } if (keyed || Search) Launch(sel < view.Count ? view[sel] : null, AsAdmin); }
    void Power(int i) {
        if (i >= 2 && armed != i) { armed = i; Dirty = true; return; } armed = -1; Close();
        if (i == 0) N.LockWorkStation(); else if (i == 1) N.SetSuspendState(false, false, false); else Shell.Tool("shutdown.exe", i == 2 ? "/r /t 0" : "/s /hybrid /t 0");
    }
    void See() { double y = sel / C * CH; if (y < target) target = y; else if (y + CH > target + VH) target = y + CH - VH; Dirty = true; }
    void Track(int x, int y) {
        mx = x; my = y; if (pop != null) { int h = PopHit(x, y); if (h != popHot) { popHot = h; Dirty = true; } return; }
        if (pressed && dragApp == null && downApp != null && !Search && (Math.Abs(x - downX) > App.Dip(9) || Math.Abs(y - downY) > App.Dip(9))) { dragApp = downApp; ghost = new Spring { To = 1 }; flyApp = null; dragPage = open1; N.SetCapture(Hwnd); }
        Folder tl; var a = AppAt(x, y, out tl); int p = HitPow(x, y), s = HitSeg(x, y); double cy = PY + headH + App.Dip(18); bool row = Bar > 0 && y > cy - App.Dip(18) && y < cy + App.Dip(18), bk = row && x >= PX + side && x < PX + side + App.Dip(34), nm = row && !bk && x < PX + side + PW / 2 && edit == null;
        if (a != hotApp || tl != hotTile || p != hotPow || s != hotSeg || bk != hotBack || nm != hotName || dragApp != null) { hotApp = a; hotTile = tl; hotPow = p; hotSeg = s; hotBack = bk; hotName = nm; if (p != armed) armed = -1; keyed = false; Dirty = true; }
        if (dragApp != null && open1 != null) { if (y < VT) { if (leaveAt == 0) { leaveAt = 1; N.SetTimer(Hwnd, (IntPtr)2, 380, IntPtr.Zero); } } else if (leaveAt != 0) { leaveAt = 0; N.KillTimer(Hwnd, (IntPtr)2); } }
    }
    void DropIt() {
        var a = dragApp; dragApp = null; N.ReleaseCapture(); leaveAt = 0; N.KillTimer(Hwnd, (IntPtr)2); fx0 = mx; fy0 = my; fs0 = App.Dip(65); fly = new Spring { To = 1 }; flyApp = App.Motion ? a : null; Dirty = true;
        if (Tiles && hotTile != null && !hotTile.Apps.Contains(a)) { Rect(folders.IndexOf(hotTile)); fx1 = rx + Slot / 2.0; fy1 = ry + Slot / 2.0; fs1 = App.Dip(23); fa1 = .1; Folders.Move(a, hotTile.Id); Filter(true); } // entra nella cartella rimpicciolendosi
        else if (!Tiles && open1 == null && hotApp != null && hotApp != a) { flyApp = null; Create(hotApp, a); }
        else if (dragPage == open1) { fx1 = downX; fy1 = downY; fs1 = App.Dip(54); fa1 = 1; } else { fx1 = mx; fy1 = my; fs1 = App.Dip(30); fa1 = 0; } // torna al suo posto
    }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        int x = N.Lo(l), y = N.Hi(l); if (Closing && m >= 0x100 && m <= 0x20E) return IntPtr.Zero;
        switch (m) {
            case App.WM_DATA: if (dragApp != null || pop != null || edit != null) { N.SetTimer(Hwnd, (IntPtr)3, 300, IntPtr.Zero); return IntPtr.Zero; } Merge(); return IntPtr.Zero;
            case App.WM_ICONS: Dirty = fresh = true; return IntPtr.Zero;
            case 0x8016: return w == IntPtr.Zero ? (IntPtr)query.Length : (IntPtr)view.Count; // diagnostica
            case 0x113: N.KillTimer(Hwnd, w); if (w == (IntPtr)4) { if (N.GetForegroundWindow() != Hwnd && !Closing && tries++ < 45) { if (!Start_) App.Focus(Hwnd); else if (tries % 6 == 0) WinKey.Esc(); N.SetTimer(Hwnd, w, 15, IntPtr.Zero); } return IntPtr.Zero; } if (w == (IntPtr)2 && dragApp != null && open1 != null) { leaveAt = 0; Folders.Flat = false; Go(null); } else if (w == (IntPtr)3) N.PostMessageW(Hwnd, App.WM_DATA, IntPtr.Zero, IntPtr.Zero); return IntPtr.Zero;
            case 0x102: {
                char c = (char)(int)w; if (pop != null) { pop = null; Dirty = true; } if (edit != null) { if (c == 8) { if (edit.Length > 0) edit = edit.Substring(0, edit.Length - 1); } else if (c == 22) edit = Paste(edit, 40); else if (c == 127) edit = Cut(edit); else if (c >= 32 && c != 127 && edit.Length < 40) edit += c; Dirty = true; return IntPtr.Zero; }
                if (c == 8) { if (query.Length > 0) { query = query.Substring(0, query.Length - 1); Filter(); } } else if (c == 22) { query = Paste(query, 80); pending = false; Filter(); } else if (c == 127) { query = Cut(query); Filter(); } else if (c >= 32 && c != 127 && query.Length < 80) { query += c; pending = false; Filter(); } return IntPtr.Zero; }
            case 0x100: {
                int k = (int)w, d = k == 39 ? 1 : k == 37 ? -1 : k == 40 ? C : k == 38 ? -C : 0; if (pop != null && k == 27) { pop = null; Dirty = true; return IntPtr.Zero; } if (edit != null) { if (k == 13) Commit(); else if (k == 27) { edit = null; Dirty = true; } return IntPtr.Zero; }
                if (d != 0) { if (Count > 0) { sel = keyed || Search ? Math.Max(0, Math.Min(Count - 1, sel + d)) : 0; keyed = true; See(); } return IntPtr.Zero; }
                if (k == 13) { if (apps.Count == 0) { pending = Search; return IntPtr.Zero; } Enter(); return IntPtr.Zero; } if (k == 27 && query.Length > 0) { query = ""; Filter(); return IntPtr.Zero; } if (k == 27 && open1 != null) { Go(null); return IntPtr.Zero; } } break;
            case 0x20A: if (pop != null) pop = null; target -= N.Hi(w) / 120.0 * App.Dip(106); armed = -1; Dirty = true; return IntPtr.Zero;
            case 0x200: Track(x, y); return IntPtr.Zero;
            case 0x201: if (pop != null) { int h = PopHit(x, y); if (h < 0) { pop = null; Dirty = true; } return IntPtr.Zero; } if (Outside(m, l)) break; Track(x, y); if (edit != null && !hotName) Commit(); pressed = true; downApp = hotApp; downTile = hotTile; downX = x; downY = y; Dirty = true; return IntPtr.Zero;
            case 0x202: {
                if (pop != null) { int h = PopHit(x, y); if (h >= 0) { var act = pop[h].Do; pop = null; Dirty = true; if (act != null) act(); } return IntPtr.Zero; } if (!pressed) return IntPtr.Zero; Track(x, y); pressed = false; Dirty = true; if (dragApp != null) { DropIt(); return IntPtr.Zero; }
                if (hotPow >= 0) Power(hotPow); else if (hotSeg >= 0) View(hotSeg == 1); else if (hotBack) Go(null); else if (hotName && open1 != null) { edit = open1.Name; } else if (hotApp != null && hotApp == downApp) Launch(hotApp, AsAdmin); else if (hotTile != null && downTile != null && hotTile.Id == downTile.Id && hotApp == null && downApp == null) Go(hotTile); return IntPtr.Zero; }
            case 0x204: return IntPtr.Zero;
            case 0x205: if (dragApp != null) return IntPtr.Zero; pop = null; Track(x, y); if (hotApp != null) AppMenu(hotApp); else if (hotTile != null) TileMenu(hotTile); Dirty = true; return IntPtr.Zero;
        }
        return base.On(m, w, l);
    }
    string Paste(string s, int max) { foreach (char z in App.Clip(Hwnd)) if (z >= 32 && z != 127 && s.Length < max) s += z; return s; } static string Cut(string s) { return s.Substring(0, s.TrimEnd().LastIndexOf(' ') + 1); } // Ctrl+V e Ctrl+Backspace
    static void Pin(string id) { IntPtr d = N.FindWindowW("LiquidDock", null), r, p = Marshal.StringToHGlobalUni(id), c = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(COPYDATA))); Marshal.StructureToPtr(new COPYDATA { id = (IntPtr)0x4C44, cb = id.Length * 2, p = p }, c, false); N.SendMessageTimeoutW(d, 0x4A, IntPtr.Zero, c, 2, 1000, out r); Marshal.FreeHGlobal(c); Marshal.FreeHGlobal(p); }
    // Anteprima fuori schermo: pagina = cartelle, aperta, tutte, menu
    public void Demo(int bar, string page) {
        OpenAt(bar); if (apps.Count == 0) apps = Enumerate(); Folders.Flat = page == "tutte"; Filter(); if (page == "aperta" || page == "menu") Go(folders.Count > 1 ? folders[page == "menu" ? 0 : 6 % folders.Count] : null); int n = 0; foreach (var a in order) { if (n++ > (page == "cartelle" ? 90 : 45)) break; if (a.Icon == null) a.Icon = Mini(Icons.App(APPS + a.Id, App.Dip(56), 0, App.Dark)); }
        if (page == "cartelle") hotTile = folders[1]; if (page == "menu" && view.Count > 2) { mx = PX + side + App.Dip(170); my = VT + App.Dip(60); AppMenu(view[1]); popHot = 1; } if (App.Test) foreach (var f in folders) { Console.WriteLine("[" + f.Name + "] " + f.Apps.Count + ": " + string.Join(", ", f.Apps.ConvertAll(z => z.Name).ToArray())); }
    }
}

// Il tasto Windows premuto da solo apre il launcher; le combinazioni (Win+E, Win+L...) restano di Windows.
static class WinKey {
    static readonly IntPtr mark = (IntPtr)0x4C444F43; static readonly N.HookProc proc = Hook; static IntPtr hook, target; static uint tid, asked, lastWin; static bool held, combo; static volatile bool waiting; public static volatile bool On = true, T = true; // spento: il tasto torna a Windows, il volume resta gestito qui
    public static void Ack() { waiting = false; }
    public static void Rearm() { if (tid != 0) N.PostThreadMessageW(tid, App.WM_WINKEY, IntPtr.Zero, IntPtr.Zero); } // Windows puo' togliere l'aggancio senza avvisare: si rinnova
    public static void Start(IntPtr notify) {
        target = notify; var t = new Thread(() => { tid = N.GetCurrentThreadId(); hook = N.SetWindowsHookExW(13, proc, N.GetModuleHandleW(null), 0); if (hook == IntPtr.Zero) { Log.Write("tasto Windows non intercettabile: " + Marshal.GetLastWin32Error()); return; } MSG m; while (N.GetMessageW(out m, IntPtr.Zero, 0, 0) > 0) if (m.m == 0x113) { N.KillTimer(IntPtr.Zero, m.w); Replay(); } else if (m.m == App.WM_WINKEY) { if (m.w == (IntPtr)2) { until = 0; kept.Clear(); continue; } if (m.w == (IntPtr)3 || m.w == (IntPtr)4) { goal = m.w == (IntPtr)4 ? "LiquidDockTraduci" : "LiquidDockLauncher"; if (until == 0) kept.Clear(); until = (uint)Environment.TickCount + 2500 | 1; continue; } if (m.w != IntPtr.Zero) { Replay(); continue; } IntPtr n = N.SetWindowsHookExW(13, proc, N.GetModuleHandleW(null), 0); if (n != IntPtr.Zero) { N.UnhookWindowsHookEx(hook); hook = n; } } N.UnhookWindowsHookEx(hook); }, 128 * 1024) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; t.Start();
    }
    public static void Stop() { if (tid != 0) N.PostThreadMessageW(tid, 0x12, IntPtr.Zero, IntPtr.Zero); }
    static IntPtr Hook(int c, IntPtr w, IntPtr l) {
        if (c >= 0) {
            var k = (KBHOOK)Marshal.PtrToStructure(l, typeof(KBHOOK)); bool up = (k.flags & 128) != 0;
            if (k.extra != mark) {
                if (up && eaten.Remove(k.vk)) return (IntPtr)1; if (!up && digit != 0 && digit == k.vk) return (IntPtr)1; if (until != 0) { if ((int)(k.time - until) > 0) { until = 0; kept.Clear(); } else if (!up && Plain(k.vk) && !Down((int)k.vk)) { if (kept.Count < 60) kept.Add(k.vk | (k.scan & 0xFFFF) << 8 | (k.flags & 1) << 24 | (Down(0x10) ? 1u << 25 : 0) | (Down(0x11) ? 1u << 26 : 0) | (Down(0x12) ? 1u << 27 : 0)); eaten.Add(k.vk); return (IntPtr)1; } } if (!up) eaten.Remove(k.vk); // il rilascio di un tasto tenuto da parte non deve arrivare a nessuno, quello degli altri si'
                if (On && (k.vk == 0x5B || k.vk == 0x5C)) {
                    if (!up) { if (!held || !Down((int)k.vk) || k.time - lastWin > 1200) { held = true; digit = 0; combo = Down(0x10) || Down(0x11) || Down(0x12); } lastWin = k.time; } // il rilascio puo' andare perso (blocco schermo, UAC)
                    else {
                        bool solo = held && !combo; held = false;
                        bool stuck = waiting && k.time - asked > 700 || !N.IsWindow(target) || N.IsHungAppWindow(target); // se il Dock non risponde, il tasto torna a Windows
                        if (stuck) { until = 0; kept.Clear(); }
                        if (solo && !stuck) { // un tasto "vuoto" prima del rilascio impedisce a Windows di aprire il suo menu Start
                            var i = new INPUT64[3]; i[0] = Key(0xE8, 0); i[1] = Key(0xE8, 2); i[2] = Key((ushort)k.vk, 3); if (N.SendInput(3, i, Marshal.SizeOf(typeof(INPUT64))) == 3) { if (!waiting) { waiting = true; asked = k.time; } if (until == 0 && !Dock.Open("LiquidDockLauncher")) { kept.Clear(); until = k.time + 2500 | 1; goal = "LiquidDockLauncher"; } N.PostMessageW(target, App.WM_WINKEY, IntPtr.Zero, IntPtr.Zero); return (IntPtr)1; }
                        }
                    }
                } else if (On && held && k.vk >= 0x30 && k.vk <= 0x39 && (Down(0x5B) || Down(0x5C)) && !Down(0x12) && N.IsWindow(target) && !N.IsHungAppWindow(target)) { // Windows+numero: vale l'ordine di questa barra
                    if (!up && digit != k.vk) { if (!combo) Mute(); combo = true; digit = k.vk; N.PostMessageW(target, App.WM_WINKEY, (IntPtr)(k.vk == 0x30 ? 10 : (int)k.vk - 0x30), (IntPtr)((Down(0x10) ? 1 : 0) | (Down(0x11) ? 2 : 0))); } else if (up && digit == k.vk) digit = 0; else if (up) return N.CallNextHookEx(hook, c, w, l); return (IntPtr)1;
                } else if (k.vk == 0x54 && (up ? digit == 0x54 : T && (Down(0x5B) || Down(0x5C)) && !Down(0x10) && !Down(0x11) && !Down(0x12)) && N.IsWindow(target) && !N.IsHungAppWindow(target)) { // Windows+T: il traduttore (la barra di Windows, che lo userebbe per se', e' nascosta)
                    if (up) digit = 0; else if (digit != 0x54) { Mute(); combo = true; digit = 0x54; if (until == 0 && !Dock.Open("LiquidDockTraduci")) { kept.Clear(); until = k.time + 2500 | 1; goal = "LiquidDockTraduci"; } N.PostMessageW(target, App.WM_WINKEY, (IntPtr)11, IntPtr.Zero); } return (IntPtr)1;
                } else if (k.vk >= 0xAD && k.vk <= 0xAF && N.IsWindow(target) && !N.IsHungAppWindow(target)) { if (!up) N.PostMessageW(target, App.WM_VOLKEY, (IntPtr)(int)k.vk, IntPtr.Zero); if (held) { if (!combo) Mute(); combo = true; } return (IntPtr)1; } // volume: lo gestisce il Dock e il riquadro di Windows non appare
                else if (!up && held) combo = true;
            }
        }
        return N.CallNextHookEx(hook, c, w, l);
    }
    // Il pannello ci mette qualche decimo ad aprirsi: i tasti premuti intanto si mettono da parte e glieli si rimanda appena e' davanti, altrimenti finirebbero nell'app di prima.
    static readonly List<uint> kept = new List<uint>(); static readonly HashSet<uint> eaten = new HashSet<uint>(); static uint until; static volatile string goal = "LiquidDockLauncher"; // il riquadro a cui sono destinati
    public static void Flush() { if (tid != 0) N.PostThreadMessageW(tid, App.WM_WINKEY, (IntPtr)1, IntPtr.Zero); }
    public static void Keep(bool translate = false) { if (tid != 0) N.PostThreadMessageW(tid, App.WM_WINKEY, (IntPtr)(translate ? 4 : 3), IntPtr.Zero); }
    public static void Cancel() { if (tid != 0) N.PostThreadMessageW(tid, App.WM_WINKEY, (IntPtr)2, IntPtr.Zero); } // il pannello non si apre: i tasti tornano a passare
    static bool Plain(uint v) { return !(v >= 0x10 && v <= 0x14 || v == 0x5B || v == 0x5C || v == 0x90 || v == 0x91 || v >= 0xA0 && v <= 0xB7) && !Down(0x5B) && !Down(0x5C) && (Down(0x11) ? v != 0x1B : !Down(0x12)); } // Alt+Tab, Alt+F4 e Ctrl+Esc restano di Windows
    static void Replay() {
        if (until == 0) return; if (N.Cls(N.GetForegroundWindow()) != goal) { if ((int)((uint)Environment.TickCount - until) < 0) N.SetTimer(IntPtr.Zero, IntPtr.Zero, 10, IntPtr.Zero); else { until = 0; kept.Clear(); } return; } // l'avviso arriva un attimo prima che il pannello sia davvero davanti
        until = 0; var l = new List<INPUT64>(); foreach (uint q in kept) { uint e = q >> 24 & 1; var d = Key((ushort)(q & 255), e); d.scan = (ushort)(q >> 8 & 0xFFFF); if (d.vk == 0xE7) { d.vk = 0; d.flags = e = 4; } var r = d; r.flags = e | 2; for (int i = 0; i < 3; i++) if ((q >> 25 + i & 1) != 0 && !Down(0x10 + i)) l.Add(Key((ushort)(0x10 + i), 0)); l.Add(d); l.Add(r); for (int i = 2; i >= 0; i--) if ((q >> 25 + i & 1) != 0 && !Down(0x10 + i)) l.Add(Key((ushort)(0x10 + i), 2)); } kept.Clear(); if (l.Count > 0) N.SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf(typeof(INPUT64)));
    }
    public static void Esc() { N.SendInput(2, new[] { Key(0x1B, 0), Key(0x1B, 2) }, Marshal.SizeOf(typeof(INPUT64))); }
    static uint digit; static void Mute() { N.SendInput(2, new[] { Key(0xE8, 0), Key(0xE8, 2) }, Marshal.SizeOf(typeof(INPUT64))); } // un tasto "vuoto": Windows vede una combinazione e al rilascio non apre Start
    static bool Down(int k) { return N.GetAsyncKeyState(k) < 0; }
    public static INPUT64 Key(ushort vk, uint f) { return new INPUT64 { type = 1, vk = vk, flags = f, extra = mark }; }
}
