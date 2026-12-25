using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

sealed class TrayItem { public IntPtr H; public uint Id, Msg, Ver, Pid; public Guid G; public string Tip = ""; public bool Hidden; public bool Ok { get { return !Hidden && Raw != null && Msg != 0; } }
    public uint[] Raw; public int Size, Res; public string Module = "", Name = ""; Img icon; uint[] made; // l'icona nitida si prepara solo quando si apre il pannello
    public Img Icon { get { if (Raw == null) return null; if (made != Raw) { made = Raw; try { icon = Icons.Tray(Raw, Size, App.Dip(24), Module, Res, Name, Shell.ExeOfPid(Pid)); } catch (Exception e) { Log.Write(e); icon = null; } } return icon; } }
}

// Riceve le icone delle app in background al posto della barra di Windows e gliele inoltra,
// cosi' se questo programma si chiude la barra originale e' gia' aggiornata.
sealed class TrayHost : Win {
    public readonly List<TrayItem> Items = new List<TrayItem>(); public Action Changed; public IntPtr Real; readonly uint created = N.RegisterWindowMessageW("TaskbarCreated"); int mine; bool hidden;
    public int Count { get { int n = 0; foreach (var i in Items) if (i.Ok) n++; return n; } }

    public void Start() {
        Real = FindReal(); RECT r = new RECT(); if (Real != IntPtr.Zero) N.GetWindowRect(Real, out r);
        Create("Shell_TrayWnd", 0x8 | 0x80 | 0x8000000, 0x84000000, r.l, r.t, r.r - r.l, r.b - r.t); Front();
    }
    public void Announce() { Front(); mine = Environment.TickCount; N.SendNotifyMessageW((IntPtr)0xFFFF, created, IntPtr.Zero, IntPtr.Zero); } // le app rimandano le loro icone
    // Un'app appena aperta puo' aver dato la sua icona alla barra vera, che in quel momento torna in cima per qualche centesimo: le si chiede di rimandarla.
    public void Again(uint pid) { foreach (var i in Items) if (i.Pid == pid) return; N.EnumProc cb = (h, l) => { uint p; N.GetWindowThreadProcessId(h, out p); if (p == pid) N.PostMessageW(h, created, IntPtr.Zero, IntPtr.Zero); return true; }; N.EnumWindows(cb, IntPtr.Zero); GC.KeepAlive(cb); }
    IntPtr FindReal() {
        IntPtr h = IntPtr.Zero;
        while ((h = N.FindWindowExW(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero)
            if (h != Hwnd && string.Equals(System.IO.Path.GetFileName(Shell.ExeOf(h)), "explorer.exe", StringComparison.OrdinalIgnoreCase)) return h;
        return IntPtr.Zero;
    }
    public void Front() { if (N.FindWindowW("Shell_TrayWnd", null) == Hwnd) return; if (Real != IntPtr.Zero) N.SetWindowPos(Real, (IntPtr)1, 0, 0, 0, 0, 0x4013); N.SetWindowPos(Hwnd, N.TOP, 0, 0, 0, 0, 0x13); }

    // Sempre in modo asincrono: se Explorer e' bloccato non deve bloccare anche il Dock.
    public void HideTaskbar() { hidden = true; if (Real == IntPtr.Zero || !N.IsWindow(Real)) Real = FindReal(); if (Real != IntPtr.Zero && N.IsWindowVisible(Real)) N.ShowWindowAsync(Real, 0); Secondary(0); }
    public static void Secondary(int cmd) { IntPtr h = IntPtr.Zero; while ((h = N.FindWindowExW(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) if (N.IsWindowVisible(h) == (cmd == 0)) N.ShowWindowAsync(h, cmd); }
    public static void RestoreAll() {
        IntPtr h = IntPtr.Zero; bool explorer = false;
        while ((h = N.FindWindowExW(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero) if (string.Equals(System.IO.Path.GetFileName(Shell.ExeOf(h)), "explorer.exe", StringComparison.OrdinalIgnoreCase)) { explorer = true; Band.Restore(h); N.ShowWindowAsync(h, 8); N.SetWindowPos(h, N.TOP, 0, 0, 0, 0, 0x4013); }
        Secondary(8); if (!explorer || Config.OldAutoHide < 0) return;
        // rimette l'impostazione "nascondi automaticamente" com'era e la dimentica solo quando Explorer conferma
        var d = new APPBAR { cb = Marshal.SizeOf(typeof(APPBAR)), l = (IntPtr)(Config.OldAutoHide & 1) }; N.SHAppBarMessage(10, ref d); if (((int)N.SHAppBarMessage(4, ref d) & 1) == (Config.OldAutoHide & 1)) { Config.OldAutoHide = -1; Config.Save(); }
    }

    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (m == 0x4A && l != IntPtr.Zero) {
            var c = (COPYDATA)Marshal.PtrToStructure(l, typeof(COPYDATA)); IntPtr r = IntPtr.Zero; bool ok = false;
            if (c.id == (IntPtr)1 && c.cb >= 8 + 24 && Marshal.ReadInt32(c.p) == 0x34753423) { try { ok = Notify(c.p, c.cb); } catch (Exception e) { Log.Write(e); } }
            if (Real != IntPtr.Zero) N.SendMessageTimeoutW(Real, m, w, l, 2, 1500, out r);
            return ok ? (IntPtr)1 : r;
        }
        if (m == created) { if (Environment.TickCount - mine > 3000) { Real = FindReal(); if (hidden) HideTaskbar(); Front(); } return IntPtr.Zero; }
        if ((m == 0x111 || (m >= 0x400 && m < 0x8000)) && Real != IntPtr.Zero) { N.PostMessageW(Real, m, w, l); return IntPtr.Zero; }
        if (m == 0x10) { if (Real != IntPtr.Zero) N.PostMessageW(Real, m, w, l); return IntPtr.Zero; }
        return base.On(m, w, l);
    }
    static uint U(IntPtr p, int o) { return (uint)Marshal.ReadInt32(p, 8 + o); }
    // Struttura NOTIFYICONDATA a 32 bit: 4 finestra, 8 id, 12 flag, 16 messaggio, 20 icona, 24 testo, 280 stato, 800 versione, 936 guid.
    bool Notify(IntPtr p, int total) {
        int op = Marshal.ReadInt32(p, 4); int max = Math.Min((int)U(p, 0), total - 8); if (max < 24) return false;
        uint id = U(p, 8), fl = U(p, 12); IntPtr h = (IntPtr)(int)U(p, 4); Guid g = Guid.Empty;
        if ((fl & 0x20) != 0 && max >= 952) {
            var b = new byte[16]; Marshal.Copy((IntPtr)(p.ToInt64() + 8 + 936), b, 0, 16); g = new Guid(b);
            string q = g.ToString().Substring(0, 8); if (q == "7820ae73" || q == "7820ae74" || q == "7820ae75" || q == "7820ae76") return false; // volume, rete, batteria e notifiche: li mostra gia' il Dock. Le altre, come la rimozione delle chiavette USB, servono
        }
        TrayItem it = null; foreach (var i in Items) if (g != Guid.Empty ? i.G == g : i.H == h && i.Id == id) { it = i; break; }
        if (op == 2) { if (it != null) { Items.Remove(it); Fire(); } return it != null; }
        if (op == 4) { if (it != null && max >= 804) it.Ver = U(p, 800); return it != null; }
        if (op != 0 && op != 1) return false;
        if (it == null) { if (op == 1 && (fl & 1) == 0) return false; it = new TrayItem { H = h, Id = id, G = g }; N.GetWindowThreadProcessId(h, out it.Pid); Items.Add(it); }
        // chi si identifica con un guid puo' aggiornarsi senza ripetere la finestra: si tiene quella nota
        bool was = it.Ok; if (h != IntPtr.Zero) { it.H = h; it.Id = id; N.GetWindowThreadProcessId(h, out it.Pid); } if ((fl & 1) != 0) it.Msg = U(p, 16);
        if ((fl & 2) != 0) { IntPtr ico = (IntPtr)(int)U(p, 20); it.Raw = ico == IntPtr.Zero ? null : Icons.Small(ico, out it.Size, out it.Module, out it.Res, out it.Name); }
        if ((fl & 4) != 0 && max > 26) { int n = Math.Min(128, (max - 24) / 2); string s = Marshal.PtrToStringUni((IntPtr)(p.ToInt64() + 8 + 24), n); int z = s.IndexOf('\0'); it.Tip = (z >= 0 ? s.Substring(0, z) : s).Trim(); }
        if ((fl & 8) != 0 && max >= 288 && (U(p, 284) & 1) != 0) it.Hidden = (U(p, 280) & 1) != 0;
        if (was != it.Ok) Fire(); else if (Repaint != null) Repaint();
        return true;
    }
    public Action Repaint;
    void Fire() { if (Changed != null) Changed(); }
    public void Prune() { if (Items.RemoveAll(i => !N.IsWindow(i.H)) > 0) Fire(); }

    static void Send(TrayItem i, uint msg) {
        POINT c; N.GetCursorPos(out c);
        if (i.Ver >= 4) N.SendNotifyMessageW(i.H, i.Msg, N.Pack(c.x, c.y), N.Pack((int)msg, (int)i.Id)); else N.SendNotifyMessageW(i.H, i.Msg, (IntPtr)(int)i.Id, (IntPtr)(int)msg);
    }
    public static void Click(TrayItem i, bool right) {
        if (!N.IsWindow(i.H)) return; N.AllowSetForegroundWindow(i.Pid);
        if (right) { Send(i, 0x204); Send(i, 0x205); if (i.Ver >= 3) Send(i, 0x7B); } else { Send(i, 0x201); Send(i, 0x202); if (i.Ver >= 3) Send(i, 0x400); }
    }
    public static void Double(TrayItem i) { if (N.IsWindow(i.H)) { N.AllowSetForegroundWindow(i.Pid); Send(i, 0x203); Send(i, 0x202); } }
}

// Pannello di vetro con le icone in background.
sealed class TrayFlyout : Flyout {
    readonly TrayHost tray; int cols = 1, cell = 1, hot = -1; List<TrayItem> show = new List<TrayItem>();
    public TrayFlyout(TrayHost t) { tray = t; Doubles = true; From = .84; Make("LiquidDockTray", true); }
    public void OpenAt(int cx, int bottom) {
        tray.Prune(); Fill(); if (show.Count == 0) return; cell = App.Dip(44); cols = Math.Min(5, Math.Max(3, show.Count)); int rows = (show.Count + cols - 1) / cols; hot = -1;
        Open(cx, bottom, cols * cell + App.Dip(20), rows * cell + App.Dip(44), App.Dip(24));
    }
    void Fill() { show = tray.Items.FindAll(i => i.Ok); }
    public void Refresh() { if (!Visible) return; int rows = (show.Count + cols - 1) / cols; Fill(); hot = -1; if (show.Count == 0 || (show.Count + cols - 1) / cols > rows) { Close(); return; } Dirty = true; }
    bool dbl; protected override void Closed() { dbl = false; N.KillTimer(Hwnd, (IntPtr)1); Drop(); }
    int Hit(IntPtr l) { int x = N.Lo(l) - PX - App.Dip(10), y = N.Hi(l) - PY - App.Dip(10); if (x < 0 || y < 0 || x >= cols * cell) return -1; int i = y / cell * cols + x / cell; return i < show.Count ? i : -1; }
    protected override void Paint() {
        Panel(); int o = App.Dip(10), s = App.Dip(24);
        for (int i = 0; i < show.Count; i++) {
            int x = PX + o + i % cols * cell, y = PY + o + i / cols * cell; double h = An.Get(100 + i, i == hot ? 1 : 0, 20), s2 = show[i].Icon == null ? s : show[i].Icon.S, q = s2 * (1 + .14 * h); if (h > .01) Draw.Round(Cv, x + 2, y + 2, cell - 4, cell - 4, App.Dip(12), App.Ink, .16 * h);
            Draw.Image(Cv, show[i].Icon, x + (cell - q) / 2, y + (cell - q) / 2, q, 1, 1);
        }
        string t = "App in background"; if (hot >= 0 && hot < show.Count) { t = show[hot].Tip.Split('\n')[0].Trim(); if (t == "") t = System.IO.Path.GetFileNameWithoutExtension(Shell.ExeOfPid(show[hot].Pid)); }
        var g = Text.Get(t, Text.UI, App.Dip(12), 400, PW - App.Dip(24)); if (g != null) Draw.Text(Cv, g, PX + (PW - g.W) / 2, PY + PH - App.Dip(11) - g.H, App.Ink, .8);
    }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (m == 0x200) { int h = Hit(l); if (h != hot) { hot = h; Dirty = true; } var t = new TRACK { cb = Marshal.SizeOf(typeof(TRACK)), flags = 2, h = Hwnd }; N.TrackMouseEvent(ref t); return IntPtr.Zero; }
        if (m == 0x2A3) { hot = -1; Dirty = true; return IntPtr.Zero; }
        if (m == 0x203) { int h = Hit(l); if (h >= 0) { dbl = true; TrayHost.Double(show[h]); } return IntPtr.Zero; }
        if (m == 0x202) { if (dbl) { Close(); return IntPtr.Zero; } int h = Hit(l); if (h >= 0) { TrayHost.Click(show[h], false); N.SetTimer(Hwnd, (IntPtr)1, N.GetDoubleClickTime(), IntPtr.Zero); } return IntPtr.Zero; } // resta aperto il tempo di un doppio clic
        if (m == 0x205) { int h = Hit(l); if (h >= 0) { var i = show[h]; Close(); TrayHost.Click(i, true); } return IntPtr.Zero; }
        if (m == 0x113) { Close(); return IntPtr.Zero; }
        return base.On(m, w, l);
    }
}

sealed class Entry { public string Text, Glyph; public Action Do; public bool Sep, On = true, Check; public Entry() { } public Entry(string t, string g, Action a) { Text = t; Glyph = g; Do = a; } }

// Menu contestuale di vetro.
sealed class Menu : Flyout {
    List<Entry> list = new List<Entry>(); int hot = -1, row, sep;
    public Menu() { From = .82; Make("LiquidDockMenu", true); }
    public void OpenAt(int cx, int bottom, List<Entry> e, object owner) {
        if (Visible) Close(); list = e; Owner = owner; hot = -1; row = App.Dip(32); sep = App.Dip(11); int w = App.Dip(180), h = App.Dip(12);
        foreach (var i in e) { if (i.Sep) { h += sep; continue; } h += row; var g = Text.Get(i.Text, Text.UI, App.Dip(13), 400, App.Dip(300)); if (g != null) w = Math.Max(w, g.W + App.Dip(64)); }
        Open(cx, bottom, w, h, App.Dip(18));
    }
    protected override void Closed() { Drop(); }
    int Hit(IntPtr l) { int x = N.Lo(l), y = N.Hi(l); if (x < PX || x >= PX + PW) return -1; int c = PY + App.Dip(6); for (int i = 0; i < list.Count; i++) { int h = list[i].Sep ? sep : row; if (y >= c && y < c + h) return list[i].Sep || !list[i].On ? -1 : i; c += h; } return -1; }
    void Pick(int i) { if (i < 0) return; var a = list[i].Do; Close(); if (a != null) a(); }
    protected override void Paint() {
        Panel(); int y = PY + App.Dip(6), x = PX + App.Dip(6), w = PW - App.Dip(12); double ha = An.Get(2, hot >= 0 ? 1 : 0, 22); // l'evidenziazione scivola da una voce all'altra
        if (hot >= 0) { int hy = y; for (int i = 0; i < hot; i++) hy += list[i].Sep ? sep : row; if (ha < .05) An.Set(1, hy); else An.Get(1, hy, 34); } if (ha > .01) Draw.Round(Cv, x, An.Peek(1), w, row, App.Dip(12), 0x0A84FF, .92 * ha);
        for (int i = 0; i < list.Count; i++) {
            var e = list[i]; if (e.Sep) { Draw.Round(Cv, x + App.Dip(10), y + sep / 2, w - App.Dip(20), Math.Max(1, App.Dip(1)), 0, App.Ink, .16); y += sep; continue; }
            uint ink = i == hot ? 0xFFFFFF : App.Ink; double a = e.On ? 1 : .4;
            var ic = Text.Get(e.Check ? "\uE73E" : e.Glyph, Text.ICON, App.Dip(14), 400); if (ic != null) Draw.Text(Cv, ic, x + App.Dip(20) - ic.W / 2, y + (row - ic.H) / 2, ink, a * .9);
            var g = Text.Get(e.Text, Text.UI, App.Dip(13), 400, w - App.Dip(52)); if (g != null) Draw.Text(Cv, g, x + App.Dip(38), y + (row - g.H) / 2, ink, a);
            y += row;
        }
    }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (m == 0x200) { int h = Hit(l); if (h != hot) { hot = h; Dirty = true; } return IntPtr.Zero; }
        if (m == 0x202 || m == 0x205) { Pick(Hit(l)); return IntPtr.Zero; }
        if (m == 0x100) {
            int k = (int)w, d = k == 40 ? 1 : k == 38 ? -1 : 0;
            if (d != 0 && list.Count > 0) { int n = hot < 0 && d < 0 ? 0 : hot; for (int i = 0; i < list.Count; i++) { n = (n + d + list.Count) % list.Count; if (!list[n].Sep && list[n].On) break; } hot = n; Dirty = true; return IntPtr.Zero; }
            if (k == 13) { Pick(hot); return IntPtr.Zero; }
        }
        return base.On(m, w, l);
    }
}
