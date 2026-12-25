using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Traduttore: si scrive nella propria lingua, la traduzione compare mentre si scrive e con Invio finisce nell'app che si stava usando.
// Processo a parte: chiuso il riquadro non resta niente in memoria.
sealed class Translator : Flyout {
    struct Zone { public double X, Y, W, H; public int Id; public Action Do; }
    readonly List<Zone> hits = new List<Zone>(); int hot = -1, down = -1, page, pick; bool selecting, moving, on, blink = true; POINT grip; int gx, gy, clickAt, clicks, clickX, clickY;
    readonly Field f = new Field(); readonly Lines o = new Lines(); string text = "", done = ""; int same; double si, ti, so, to; char high; // si/ti, so/to: scorrimento di cio' che si scrive e della traduzione, ora e dove deve arrivare
    IntPtr app, prev, hook; string appName = "", note = "", sent = ""; N.WinEventProc evp; int ask, copied, floor; bool quit; // ask: 1 scrivi nell'app, 2 scrivi, invia e resta aperto
    const int WIDE = 620, ROWS = 6; static int LH { get { return App.Dip(25); } } static int FS { get { return App.Dip(17); } } int Side { get { return App.Dip(24); } } int TextW { get { return PW - 2 * Side; } } int OutW { get { return TextW - App.Dip(34); } }

    public Translator() { Doubles = true; From = .92; Make("LiquidDockTraduci", true); }
    int Rows { get { return Math.Max(1, Math.Min(ROWS, (H - 2 * Pad - App.Dip(149)) / (2 * LH))); } } int Cell { get { return Math.Min(RowH, (H - 2 * Pad - App.Dip(82)) / Lang.Rows(Cols)); } } // su schermi bassi meno righe, e piu' strette
    int InH { get { return Math.Max(1, Math.Min(Rows, f.L.Count)) * LH; } } int OutH { get { return Math.Max(1, Math.Min(Rows, o.Count)) * LH; } }
    int Top { get { return PY + App.Dip(64); } }
    static int Cols { get { return 4; } } static int RowH { get { return App.Dip(38); } }
    int Tall { get { return page != 0 ? App.Dip(82) + Lang.Rows(Cols) * Cell : App.Dip(64) + InH + App.Dip(29) + OutH + App.Dip(56); } }

    public void OpenAt(IntPtr front, int bottom) {
        if (!App.Offscreen) Aim(Writer.Good(front) ? front : N.GetForegroundWindow()); Put(bottom);
        if (App.Offscreen) return; evp = Front; hook = N.SetWinEventHook(3, 3, IntPtr.Zero, evp, 0, 0, 2); N.SetTimer(Hwnd, (IntPtr)1, 530, IntPtr.Zero); N.SetTimer(Hwnd, (IntPtr)4, 15, IntPtr.Zero); Motore.Start(Hwnd); Motore.Ask("", Lang.From, Lang.To);
    }
    void Put(int bottom) { // all'apertura, e di nuovo se cambiano risoluzione o scala
        var s = App.Screen; floor = bottom; int cx = (s.l + s.r) / 2; if (Config.At != 0) { cx = s.l + (Config.At >> 16); bottom = Math.Min(s.b - App.Dip(6), Math.Max(s.t + App.Dip(90) + Lang.Rows(Cols) * RowH, s.t + (Config.At & 0xFFFF))); } int most = App.Dip(64 + 29 + 56) + 2 * ROWS * LH; Pad = App.Dip(26); f.L.Set(f.S, FS, App.Dip(WIDE) - 2 * Side); o.Set(text, FS, App.Dip(WIDE) - 2 * Side - App.Dip(34)); int start = App.Dip(64 + 29 + 56) + 2 * LH;
        Open(cx, bottom, App.Dip(WIDE), Math.Max(most, App.Dip(82) + Lang.Rows(Cols) * RowH), App.Dip(30), start);
        if (Visible) Refit(Tall);
    }
    protected override void Closed() { quit = true; if (!Writer.Busy) N.PostQuitMessage(0); }
    void Alive() { if (!Writer.Good(app) && Writer.Good(prev)) { IntPtr p = prev; app = IntPtr.Zero; Aim(p); } } // la finestra di prima si e' chiusa (un avviso passato davanti un attimo): si torna a quella ancora prima
    void Say(string t, int ms) { note = t; N.SetTimer(Hwnd, (IntPtr)6, (uint)ms, IntPtr.Zero); Dirty = true; }
    void Written(int how) { // risposta dell'altro thread
        if (how == Writer.DONE) { if (quit) N.PostQuitMessage(0); return; } if (how == Writer.UNSENT) Say("Scritto in " + appName + ", ma non inviato: premi Invio l\u00ec", 6000); if (how == Writer.COPIED || how == Writer.NOTHING) { if (f.S.Length == 0 && sent.Length > 0) { f.Set(sent); Changed(); } if (quit || !Visible) { quit = false; Open(X + W / 2, Y + H - Pad, W - 2 * Pad, H - 2 * Pad - 0, Radius, Tall); } Say(how == Writer.COPIED ? "Non riesco a scrivere in " + appName + ": traduzione copiata, incollala con Ctrl+V" : "Un altro programma sta usando gli appunti: riprova tra un attimo", 6000); } App.Focus(Hwnd);
    }
    // Il testo parte quando la traduzione e' pronta e Invio e' stato rilasciato: se restasse premuto, la ripetizione del tasto arriverebbe nella chat.
    void Try() { if (ask != 0 && done == f.S && !Writer.Busy && N.GetAsyncKeyState(13) >= 0) Deliver(); else if (ask != 0) N.SetTimer(Hwnd, (IntPtr)7, 20, IntPtr.Zero); }

    // --- App a cui va il testo: l'ultima usata, anche se la si cambia mentre il riquadro e' aperto ---------------
    void Front(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint th, uint t) { if (obj == 0) Aim(N.GetForegroundWindow()); }
    void Aim(IntPtr h) {
        h = N.GetAncestor(h, 2); if (h == IntPtr.Zero || h == app || !Writer.Good(h)) return; if (Writer.Good(app)) prev = app; app = h; string exe = Shell.ExeOf(h), id = Shell.AumidOf(h); var v = id.Length > 0 ? Cache.Info(@"shell:AppsFolder\" + id) : null;
        appName = v != null && v[0].Length > 0 ? v[0] : exe.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) ? N.Title(h) : exe.Length > 0 ? Shell.Describe(exe) : N.Title(h); Dirty = true;
    }

    // --- Testo e traduzione ------------------------------------------------------------------------------------
    void Changed() {
        ask = 0; f.L.Set(f.S, FS, TextW); if (f.Cut) { f.Cut = false; Say("Testo troppo lungo: ho tenuto i primi " + Field.MAX + " caratteri", 5000); } blink = true; if (!App.Offscreen) N.SetTimer(Hwnd, (IntPtr)1, 530, IntPtr.Zero); int y = f.L.Row(f.C) * LH, v = InH; if (y < ti) ti = y; if (y + LH > ti + v) ti = y + LH - v; Dirty = true;
        if (f.S != done) { copied = 0; if (f.S.Trim().Length == 0) Show("", f.S); Motore.Ask(f.S, Lang.From, Lang.To); } Refit(Tall);
    }
    void Show(string t, string of) { // le parole gia' tradotte restano ferme, quelle nuove compaiono sfumando
        done = of; if (t != text) { int n = 0; while (n < t.Length && n < text.Length && t[n] == text[n]) n++; while (n > 0 && Lines.Glued(t, n)) n--; same = n; text = t; An.Set(6, .1); o.Set(t, FS, OutW); to = Math.Max(0, o.Count * LH - OutH); } Refit(Tall); Dirty = true;
    }
    void Swap() { var a = Lang.From; Lang.From = Lang.To; Lang.To = a; Lang.Save(); string t = text; bool ready = done == f.S && t.Length > 0; if (ready) { f.Set(t); text = ""; o.Set("", FS, OutW); } done = null; An.Set(30, 1); An.Get(30, 0, 9); Changed(); }
    void Choose(Lang l) { if (page == 1) { if (l == Lang.To) Lang.To = Lang.From; Lang.From = l; } else { if (l == Lang.From) Lang.From = Lang.To; Lang.To = l; } Lang.Save(); page = 0; done = null; Changed(); }
    void Page(int p) { page = page == p ? 0 : p; pick = Array.IndexOf(Lang.All, page == 1 ? Lang.From : Lang.To); hot = -1; An.Set(40, 0); Refit(Tall); Dirty = true; }
    // Cio' che si scrive tra Invio e la partenza del testo appartiene al messaggio dopo: si tiene da parte.
    readonly List<MSG> late = new List<MSG>(); void Late() { var q = late.ToArray(); late.Clear(); foreach (var m in q) On(m.m, m.w, m.l); }
    void Commit(int kind) { if (f.S.Trim().Length == 0 || Motore.Now.Kind != 0) return; ask = kind; Try(); Dirty = true; }
    void Copy(string t) { if (t.Length > 0 && Writer.Copy(Hwnd, t)) { copied = Environment.TickCount | 1; N.SetTimer(Hwnd, (IntPtr)5, 1300, IntPtr.Zero); Dirty = true; } }
    void Deliver() {
        int kind = ask; ask = 0; if (text.Length == 0) return; Alive(); sent = f.S; if (!Writer.Good(app)) { Copy(text); Late(); return; } if (Shell.Elevated(app) && !Shell.Elevated(Hwnd)) { Copy(text); Say(appName + " \u00e8 aperta come amministratore: traduzione copiata, incollala con Ctrl+V", 6000); Late(); return; } // a un'app aperta come amministratore Windows non lascia scrivere: si copia
        if (kind == 2) { IntPtr b = N.FindWindowW("LiquidDock", null); if (b != IntPtr.Zero) N.PostMessageW(b, App.WM_WINKEY, (IntPtr)12, IntPtr.Zero); } Writer.Send(Hwnd, app, text, kind == 2); if (kind == 2) { f.Set(""); Changed(); Late(); } else Close(); // 12: la barra tiene da parte i tasti finche' il riquadro non torna davanti
    }

    // --- Disegno ------------------------------------------------------------------------------------------------
    void Tx(string s, double px, int wt, double x, double cy, double a, int maxW = 0, uint? ink = null) { var g = Text.Get(s, Text.UI, App.Dip(px), wt, maxW); if (g != null) Draw.Text(Cv, g, (int)Math.Round(x), (int)Math.Round(cy - g.H / 2.0), ink ?? App.Ink, a); }
    void Mid(string s, string face, double px, int wt, double cx, double cy, double a, uint? ink = null) { var g = Text.Get(s, face, App.Dip(px), wt); if (g != null) Draw.Text(Cv, g, (int)Math.Round(cx - g.W / 2.0 + 1), (int)Math.Round(cy - g.H / 2.0), ink ?? App.Ink, a); }
    int Wide(string s, double px, int wt) { var g = Text.Get(s, Text.UI, App.Dip(px), wt); return g == null ? 0 : g.W; }
    void Add(int id, double x, double y, double w, double h, Action a) { hits.Add(new Zone { Id = id, X = x, Y = y, W = w, H = h, Do = a }); }
    double Hot(int id) { return An.Get(200 + id, hot == id ? 1 : 0, 18); }
    double Tongue(int id, Lang l, double x, double y, int p) { // nome della lingua, si clicca per cambiarla
        int h = App.Dip(34), w = Wide(l.Name, 14, 600) + App.Dip(46); Draw.Round(Cv, x, y, w, h, h / 2.0, page == p ? 0x0A84FF : App.Ink, page == p ? .9 : (App.Dark ? .13 : .09) + .07 * Hot(id)); uint? ink = page == p ? 0xFFFFFF : (uint?)null; Tx(l.Name, 14, 600, x + App.Dip(16), y + h / 2.0, 1, 0, ink); Mid("\uE70D", Text.ICON, 9, 400, x + w - App.Dip(18), y + h / 2.0 + 1, .75, ink); Add(id, x, y, w, h, () => Page(p)); return x + w;
    }
    void Icon(int id, string g, double px, double x, double y, double s, double a, Action act) { double h = Hot(id); if (h > .01) Draw.Round(Cv, x, y, s, s, s / 2, App.Ink, .14 * h); Mid(g, Text.ICON, px, 400, x + s / 2, y + s / 2, a); Add(id, x, y, s, s, act); }
    double Cap(string k, double x, double cy) { int w = Wide(k, 10.5, 600) + App.Dip(12), h = App.Dip(19); Draw.Round(Cv, x, cy - h / 2.0, w, h, App.Dip(6), App.Ink, .14); Mid(k, Text.UI, 10.5, 600, x + w / 2.0, cy, .9); return x + w + App.Dip(7); }

    protected override void Paint() {
        hits.Clear(); Panel(); double x = PX + App.Dip(16), y = PY + App.Dip(15); int s = App.Dip(34);
        x = Tongue(1, Lang.From, x, y, 1) + App.Dip(5); double turn = An.Get(30, 0, 9); Icon(3, "\uE8AB", 14, x, y, s, .85 * (1 - turn), Swap); x += s + App.Dip(5); Tongue(2, Lang.To, x, y, 2); Icon(4, "\uE711", 12, PX + PW - App.Dip(16) - s, y, s, .8, Close);
        if (page != 0) { Languages(); return; }
        int left = PX + Side, top = Top, ih = (int)Math.Round(An.Get(1, InH, 20)), oh = (int)Math.Round(An.Get(2, OutH, 20)), mid = top + ih + App.Dip(14); uint ink = App.Ink;
        // quello che si scrive
        Cv.T = Math.Max(0, top - App.Dip(2)); Cv.B = Math.Min(Cv.H, top + ih + App.Dip(3)); int first = Math.Max(0, (int)(si / LH)); if (f.S.Length == 0) Line("Scrivi in " + Lang.From.In + "\u2026", left, top, .45);
        for (int r = first; r < f.L.Count && r * LH - si < ih; r++) { var l = f.L.All[r]; int ly = (int)Math.Round(top + r * LH - si); if (f.Sel && f.To > l.At && f.From <= l.At + l.Len) { int a = Math.Max(f.From, l.At) - l.At, b = Math.Min(f.To, l.At + l.Len) - l.At, xa = a == 0 ? 0 : l.Dx[a - 1], xb = b == 0 ? 0 : l.Dx[b - 1]; if (f.To > l.At + l.Len && l.At + l.Len < f.S.Length && f.S[l.At + l.Len] == '\n') xb += App.Dip(5); xb = Math.Min(xb, TextW + App.Dip(5)); if (Lang.From.Rtl) { int q = TextW - xb; xb = TextW - xa; xa = q; } if (xb > xa) Draw.Round(Cv, left + xa, ly, xb - xa, LH, App.Dip(4), 0x0A84FF, on ? .42 : .22); } if (Lang.From.Rtl) Line(l.S, left + TextW - Seen(l), ly, 1, true); else Line(l.S, left, ly, 1); }
        if (on && blink || App.Offscreen) { double cx = Lang.From.Rtl ? left + TextW - f.L.X(f.C) : left + f.L.X(f.C), cy = top + f.L.Row(f.C) * LH - si; Draw.Round(Cv, Math.Round(cx) - (f.S.Length > 0 ? 0 : App.Dip(2)), cy + App.Dip(3), Math.Max(2, App.Dip(1.6)), LH - App.Dip(6), 1, 0x0A84FF, 1); }
        Cv.T = 0; Cv.B = Cv.H; Add(5, left - App.Dip(8), top - App.Dip(6), TextW + App.Dip(16), ih + App.Dip(12), null); Bar(si, f.L.Count * LH, ih, top); Draw.Round(Cv, left, mid, PW - 2 * Side, Math.Max(1, App.Dip(1)), 0, ink, .13);
        // la traduzione
        int ot = mid + App.Dip(15); Cv.T = Math.Max(0, ot - App.Dip(2)); Cv.B = Math.Min(Cv.H, ot + oh + App.Dip(3)); double fresh = An.Get(6, 1, 11), calm = An.Get(7, done == f.S ? 1 : .62, 10); if (text.Length == 0) Line(f.S.Trim().Length == 0 ? "La traduzione in " + Lang.To.In + " compare qui" : "\u2026", left, ot, .45);
        else for (int r = Math.Max(0, (int)(so / LH)); r < o.Count && r * LH - so < oh; r++) {
            var l = o.All[r]; int ly = (int)Math.Round(ot + r * LH - so); if (Lang.To.Rtl) { Line(l.S, left + OutW - Seen(l), ly, calm * (l.At + l.Len <= same ? 1 : fresh), true); continue; }
            if (l.At + l.Len <= same || fresh >= 1) Line(l.S, left, ly, calm); else if (l.At >= same) Line(l.S, left, ly, calm * fresh); else { int cut = left + l.Dx[same - l.At - 1]; Cv.R = cut; Line(l.S, left, ly, calm); Cv.R = Cv.W; Cv.L = cut; Line(l.S, left, ly, calm * fresh); Cv.L = 0; }
        }
        Cv.T = 0; Cv.B = Cv.H; Bar(so, o.Count * LH, oh, ot); if (text.Length > 0) { int c = App.Dip(30); Icon(6, copied != 0 ? "\uE73E" : "\uE8C8", 14, PX + PW - App.Dip(18) - c, ot + (LH - c) / 2.0, c, copied != 0 ? 1 : .8, () => Copy(text)); }
        Foot(PY + PH - App.Dip(24));
    }
    static int Seen(Lines.Line l) { return l.S.Length > 0 ? l.Dx[l.S.Length - 1] : 0; } // larghezza senza gli spazi a fine riga
    void Line(string s, int x, int y, double a, bool rtl = false) { var g = Text.Get(s, Text.UI, FS, 400, 0, 1, rtl); if (g != null) Draw.Text(Cv, g, x, y + (LH - g.H) / 2, App.Ink, a); }
    void Bar(double at, int all, int view, int top) { if (all <= view + 1) return; double h = Math.Max(App.Dip(16), (double)view * view / all); Draw.Round(Cv, PX + PW - App.Dip(11), top + (view - h) * Math.Min(1, at / (all - view)), App.Dip(4), h, App.Dip(2), App.Ink, .28); }
    void Foot(double cy) { // cosa succede con i tasti, oppure a che punto e' il lavoro
        double x = PX + Side; var n = Motore.Now; if (n.Kind == 1) { Tx(n.Words, 12, 400, x, cy, .8, PW - 2 * Side - App.Dip(150)); double bw = App.Dip(130), bh = App.Dip(5), bx = PX + PW - Side - bw, p = An.Get(8, n.Part, 8); Draw.Round(Cv, bx, cy - bh / 2, bw, bh, bh / 2, App.Ink, .18); if (p > .01) Draw.Round(Cv, bx, cy - bh / 2, Math.Max(bh, bw * p), bh, bh / 2, 0x0A84FF, 1); return; }
        if (n.Kind == 2) { Mid("\uE783", Text.ICON, 13, 400, x + App.Dip(7), cy, 1, 0xFF9F0A); Tx(n.Words, 12, 400, x + App.Dip(22), cy, .95, PW - 2 * Side - App.Dip(100)); int w = Wide("Riprova", 12, 600) + App.Dip(24), h = App.Dip(26); double bx = PX + PW - Side - w; Draw.Round(Cv, bx, cy - h / 2.0, w, h, h / 2.0, App.Ink, .13 + .08 * Hot(7)); Mid("Riprova", Text.UI, 12, 600, bx + w / 2.0, cy, 1); Add(7, bx, cy - h / 2.0, w, h, () => { Motore.Retry(); done = null; Changed(); }); return; }
        if (note.Length > 0 || copied != 0) { Tx(note.Length > 0 ? note : "Traduzione copiata: incollala con Ctrl+V", 12, 400, x, cy, .9, PW - 2 * Side); return; }
        if (ask != 0) { Tx("Aspetto la traduzione, poi " + (app != IntPtr.Zero ? "la scrivo in " + appName : "la copio") + "\u2026", 12, 400, x, cy, .85, PW - 2 * Side); return; } bool to = app != IntPtr.Zero; x = Cap("Invio", x, cy); string t = to ? "scrive in " + appName : "copia la traduzione"; int most = App.Dip(210); Tx(t, 12, 400, x, cy, .78, most); x += Math.Min(most, Wide(t, 12, 400)) + App.Dip(16); if (to) { x = Cap("Ctrl+Invio", x, cy); Tx("scrive, invia e continua", 12, 400, x, cy, .78); }
    }
    void Languages() {
        double w = (PW - App.Dip(32)) / (double)Cols, a = An.Get(40, 1, 14); int top = Top, h = Cell; var now = page == 1 ? Lang.From : Lang.To;
        for (int i = 0; i < Lang.All.Length; i++) { var l = Lang.All[i]; double x = PX + App.Dip(16) + i % Cols * w, y = top + i / Cols * h + (1 - a) * App.Dip(6); bool me = l == now; double hv = An.Get(400 + i, i == pick ? 1 : 0, 22); if (me || hv > .01) Draw.Round(Cv, x + 2, y + 2, w - 4, h - 4, App.Dip(12), me ? 0x0A84FF : App.Ink, (me ? .9 : .15 * hv) * a); Tx(l.Name, 13, me ? 600 : 400, x + App.Dip(14), y + h / 2.0, a, (int)w - App.Dip(20), me ? 0xFFFFFF : (uint?)null); var q = l; Add(100 + i, x, y, w, h, () => Choose(q)); }
    }
    public override bool Animate(double dt) {
        bool a = base.Animate(dt); if (Closing || Cv == null) return a; ti = Math.Max(0, Math.Min(f.L.Count * LH - InH, ti)); to = Math.Max(0, Math.Min(o.Count * LH - OutH, to)); double k = App.Motion ? 1 - Math.Exp(-22 * dt) : 1;
        if (si != ti) { si += (ti - si) * k; if (Math.Abs(ti - si) < .4) si = ti; a = Dirty = true; } if (so != to) { so += (to - so) * k; if (Math.Abs(to - so) < .4) so = to; a = Dirty = true; } return a;
    }

    // --- Mouse e tastiera -----------------------------------------------------------------------------------------
    int Hit(IntPtr l) { int x = N.Lo(l), y = N.Hi(l); for (int i = hits.Count - 1; i >= 0; i--) { var h = hits[i]; if (x >= h.X && x < h.X + h.W && y >= h.Y && y < h.Y + h.H) return i; } return -1; }
    void Caret(IntPtr l, bool shift) { int x = N.Lo(l) - PX - Side; f.Click((int)Math.Floor((N.Hi(l) - Top + si) / LH), Lang.From.Rtl ? TextW - x : x, shift); Changed(); }
    static bool Held(int k) { return N.GetKeyState(k) < 0; }
    void Down(IntPtr l) {
        int i = Hit(l), x = N.Lo(l), y = N.Hi(l); clicks = Environment.TickCount - clickAt < N.GetDoubleClickTime() && Math.Abs(x - clickX) < 5 && Math.Abs(y - clickY) < 5 ? clicks + 1 : 1; clickAt = Environment.TickCount; clickX = x; clickY = y; down = i < 0 ? -1 : hits[i].Id; Dirty = true;
        if (down == 5) { Caret(l, Held(16)); if (clicks == 2) f.WordAt(f.C); else if (clicks > 2) f.All(); else { selecting = true; N.SetCapture(Hwnd); } } else if (down < 0) { moving = true; N.GetCursorPos(out grip); gx = X; gy = Y; N.SetCapture(Hwnd); }
    }
    bool Press(int k) {
        bool ctrl = Held(17) && !Held(18), shift = Held(16);
        if (page != 0) { int n = Lang.All.Length, d = k == 39 ? 1 : k == 37 ? -1 : k == 40 ? Cols : k == 38 ? -Cols : 0; if (d != 0) { if (pick + d >= 0 && pick + d < n) pick += d; Dirty = true; } else if (k == 13) Choose(Lang.All[pick]); else if (k == 27) Page(page); return true; }
        switch (k) {
            case 27: late.Clear(); if (f.S.Length > 0) { ask = 0; f.Set(""); Changed(); } else Close(); return true; // il primo Esc svuota, il secondo chiude
            case 13: if (shift && !ctrl) { f.Insert("\n"); Changed(); } else Commit(ctrl ? 2 : 1); return true;
            case 9: Page(2); return true;
            case 8: f.Delete(true, ctrl); Changed(); return true;
            case 46: if (shift && f.Sel) { Copy(f.Selected); copied = 0; } f.Delete(false, ctrl); Changed(); return true;
            case 45: if (shift) { f.Insert(App.Clip(Hwnd, true)); Changed(); } else if (ctrl) Copy(f.Sel ? f.Selected : text); return true;
        }
        if (ctrl) switch (k) {
            case 'A': f.All(); Changed(); return true;
            case 'C': if (f.Sel) { Copy(f.Selected); copied = 0; } else Copy(text); return true; // senza niente di selezionato copia la traduzione
            case 'X': if (f.Sel) { Copy(f.Selected); copied = 0; f.Delete(true, false); Changed(); } return true;
            case 'V': f.Insert(App.Clip(Hwnd, true)); Changed(); return true;
            case 'Z': if (shift) f.Redo(); else f.Undo(); Changed(); return true;
            case 'Y': f.Redo(); Changed(); return true;
        }
        if (Lang.From.Rtl && (k == 37 || k == 39)) k = 76 - k; if (f.Key(k, shift, ctrl)) { Changed(); return true; } return false;
    }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (Closing && (m == 0x06 || m >= 0x100 && m <= 0x20E)) return IntPtr.Zero;
        if (m == 0x100 && ((int)w == 13 || (int)w == 27) && (l.ToInt64() >> 30 & 1) != 0) return IntPtr.Zero; // tenuto premuto: vale una volta sola
        if (ask != 0 && (m == 0x102 || m == 0x100 && (int)w != 27)) { late.Add(new MSG { m = m, w = w, l = l }); return IntPtr.Zero; }
        switch (m) {
            case 0x06: on = N.Lo(w) != 0; blink = true; if (!on) { if (ask != 0) { ask = 0; Late(); } selecting = moving = false; } else Alive(); Bd.Active = on && !Bd.Frozen; Capturer.Wake(); Dirty = true; return IntPtr.Zero; // cliccando altrove resta aperto: si puo' rileggere la chat o cambiare app
            case App.WM_DATA: { var r = Motore.Take(); if (r != null && r.From == Lang.From && r.To == Lang.To) { if (r.Of == f.S) { Show(r.Text, r.Of); if (ask != 0) Try(); } else if (done != f.S && f.S.Trim().Length > 0 && r.Text.Length > 0) Show(r.Text, r.Of); } if (ask != 0 && Motore.Now.Kind != 0) { ask = 0; Late(); } Dirty = true; } return IntPtr.Zero;
            case App.WM_PAGE: Written((int)w); return IntPtr.Zero;
            case 0x101: if ((int)w == 13 && ask != 0) Try(); break;
            case 0x113:
                if (w == (IntPtr)1) { blink = !blink; Dirty = true; } else if (w == (IntPtr)4) { N.KillTimer(Hwnd, w); if (N.GetForegroundWindow() != Hwnd && tries++ < 40) { App.Focus(Hwnd); N.SetTimer(Hwnd, w, 15, IntPtr.Zero); } } else if (w == (IntPtr)5) { N.KillTimer(Hwnd, w); copied = 0; Dirty = true; } else if (w == (IntPtr)6) { N.KillTimer(Hwnd, w); note = ""; Dirty = true; } else if (w == (IntPtr)7) { N.KillTimer(Hwnd, w); Try(); } return IntPtr.Zero;
            case 0x7E: case 0x1A: case 0x2E0: { bool d = App.Dark; double k = App.Scale; RECT s = App.Screen, t; App.ReadSystem(); t = App.Screen; if (d != App.Dark) Dirty = true; if (Visible && (k != App.Scale || s.l != t.l || s.t != t.t || s.r != t.r || s.b != t.b)) { Text.Reset(); Put(t.b - App.Dip(Config.Icon + 27) - App.Dip(10)); Changed(); Regrab(); } } return IntPtr.Zero;
            case 0x20: { POINT p; N.GetCursorPos(out p); int i = N.Lo(l) == 1 ? Hit(N.Pack(p.x - X, p.y - Y)) : -1; N.SetCursor(N.LoadCursorW(IntPtr.Zero, (IntPtr)(i >= 0 && hits[i].Id == 5 ? 32513 : 32512))); } return (IntPtr)1;
            case 0x102: {
                char c = (char)(int)w; if (page != 0) { for (int k = 1; k <= Lang.All.Length; k++) { int i = (pick + k) % Lang.All.Length; if (Lang.All[i].Name.StartsWith(c.ToString(), StringComparison.CurrentCultureIgnoreCase)) { pick = i; Dirty = true; break; } } return IntPtr.Zero; }
                if (c < 32 || c == 127) return IntPtr.Zero; if (char.IsHighSurrogate(c)) { high = c; return IntPtr.Zero; } if (char.IsLowSurrogate(c)) { if (high != 0) { f.Insert(high.ToString() + c, true); Changed(); } high = '\0'; return IntPtr.Zero; } f.Insert(c.ToString(), true); Changed(); return IntPtr.Zero; }
            case 0x100: if (Press((int)w)) return IntPtr.Zero; break;
            case 0x20A: { int y = N.Hi(l) - Y, d = (int)(-N.Hi(w) / 120.0 * LH * 2); if (y > Top + InH + App.Dip(14)) to += d; else ti += d; Dirty = true; } return IntPtr.Zero;
            case 0x2A3: if (hot >= 0) { hot = -1; Dirty = true; } return IntPtr.Zero;
            case 0x200: {
                var tk = new TRACK { cb = Marshal.SizeOf(typeof(TRACK)), flags = 2, h = Hwnd }; N.TrackMouseEvent(ref tk); if (moving) { POINT p; N.GetCursorPos(out p); MoveTo(gx + p.x - grip.x, gy + p.y - grip.y); return IntPtr.Zero; } if (selecting) { Caret(l, true); return IntPtr.Zero; }
                int i = Hit(l), id = i < 0 ? -1 : hits[i].Id; if (id != hot) { hot = id; if (id >= 100) pick = id - 100; Dirty = true; } } return IntPtr.Zero;
            case 0x201: case 0x203: if (!Outside(0x201, l)) Down(l); return IntPtr.Zero;
            case 0x204: case 0x205: return IntPtr.Zero;
            case 0x202: { int d = down; down = -1; Dirty = true; if (moving || selecting) { bool mv = moving; moving = selecting = false; N.ReleaseCapture(); if (mv) { Regrab(); Remember(); } return IntPtr.Zero; } int i = Hit(l); if (i >= 0 && hits[i].Id == d && hits[i].Do != null) hits[i].Do(); } return IntPtr.Zero;
            case 0x215: moving = selecting = false; return IntPtr.Zero;
            case 0x8016: foreach (var q in hits) if (q.Id == (int)w) return N.Pack((int)(q.X + q.W / 2), (int)(q.Y + q.H / 2)); return IntPtr.Zero; // diagnostica
        }
        return base.On(m, w, l);
    }
    int tries; // dove lo si lascia si riapre, sullo schermo principale; riportato vicino al suo posto, torna a stare sopra la barra
    void Remember() { var s = App.Screen; if (Y + Pad < s.t + App.Dip(8)) MoveTo(X, s.t + App.Dip(8) - Pad); int cx = X + W / 2, b = Y + H - Pad; if (Math.Abs(cx - (s.l + s.r) / 2) < App.Dip(28) && Math.Abs(b - floor) < App.Dip(28)) { MoveTo((s.l + s.r) / 2 - W / 2, floor - H + Pad); Config.At = 0; } else Config.At = Math.Max(1, Math.Min(32000, cx - s.l)) << 16 | Math.Max(1, Math.Min(65000, b - s.t)); Config.Tell(9, Config.At); }
    public void Demo(string a, string b, int p) { f.Set(a); f.L.Set(a, FS, TextW); on = true; appName = "WhatsApp"; app = (IntPtr)1; done = a; Show(b, a); page = p; pick = Array.IndexOf(Lang.All, Lang.To); An.Set(6, 1); Refit(Tall); for (int i = 0; i < 90; i++) Animate(.016); si = ti; so = to; }
}
