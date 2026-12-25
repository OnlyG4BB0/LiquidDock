using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

sealed class Badge { public Img Icon; public int State; public double Part; } // stato: 0 niente, 1 durata sconosciuta, 2 normale, 4 errore, 8 in pausa

// Numeri dei messaggi e avanzamenti dei download. Le app li mandano alla finestra scritta nella proprieta' "TaskbandHWND" della barra
// di Windows: qui ci si mette questa, che li legge e li passa all'originale, cosi' chiudendo il programma la barra di Windows e' aggiornata.
sealed class Band : Win {
    const string PROP = "TaskbandHWND", CLS = "MSTaskSwWClass"; readonly Dictionary<IntPtr, Badge> all = new Dictionary<IntPtr, Badge>(); IntPtr real; public Action Changed;
    public Band() { Create("LiquidDockFascia", 0x80 | 0x8000000, 0x80000000, 0, 0, 0, 0); }
    static IntPtr Original() { IntPtr h = N.GetTaskmanWindow(); return h != IntPtr.Zero && N.IsWindow(h) && N.Cls(h) == CLS ? h : IntPtr.Zero; }
    public void Mine(IntPtr tray) { N.SetPropW(tray, PROP, Hwnd); }
    // Anche la barra vera indica questa finestra: quando si apre un'app torna in cima per un attimo ed e' lei che l'app trova.
    public void Adopt(IntPtr tray) { if (tray == IntPtr.Zero) return; IntPtr h = N.GetPropW(tray, PROP); if (h == Hwnd || h == IntPtr.Zero) return; IntPtr o = Original(); if (o == IntPtr.Zero) return; real = o; N.SetPropW(tray, PROP, Hwnd); }
    public static void Restore(IntPtr tray) { IntPtr o = Original(), h = N.GetPropW(tray, PROP); if (o != IntPtr.Zero && h != IntPtr.Zero && h != o) N.SetPropW(tray, PROP, o); }

    public Badge Of(List<IntPtr> wins) { // piu' finestre: il primo numero e l'avanzamento piu' avanti
        Badge r = null; foreach (var h in wins) { Badge b; if (!all.TryGetValue(h, out b)) continue; if (r == null) r = new Badge(); if (r.Icon == null) r.Icon = b.Icon; if (b.State != 0 && (r.State == 0 || b.Part > r.Part)) { r.State = b.State; r.Part = b.Part; } } return r;
    }
    public void Prune() { List<IntPtr> dead = null; foreach (var h in all.Keys) if (!N.IsWindow(h)) (dead ?? (dead = new List<IntPtr>())).Add(h); if (dead != null) foreach (var h in dead) all.Remove(h); }
    Badge Get(IntPtr h) { Badge b; if (!all.TryGetValue(h, out b)) all[h] = b = new Badge(); return b; }

    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (m < 0x400 || m >= 0x8000) return base.On(m, w, l); IntPtr r = IntPtr.Zero;
        switch (m - 0x400) {
            case 64: if (N.IsWindow(w)) { var b = Get(w); b.Part = Math.Max(0, Math.Min(1, (l.ToInt64() & 0xFFFFFFFF) / 65535.0)); if (b.State < 2) b.State = 2; Fire(); } break;
            case 65: if (N.IsWindow(w)) { var b = Get(w); b.State = (int)l & 15; if (b.State == 0) b.Part = 0; Fire(); } break;
            case 79: if (N.IsWindow(w)) { int s = 0, id; string a, c; var raw = l == IntPtr.Zero ? null : Icons.Small(l, out s, out a, out id, out c); Get(w).Icon = raw == null ? null : Icons.Badge(raw, s); Fire(); } break;
            case 76: case 77: case 78: case 80: case 81: case 85: return IntPtr.Zero; // pulsanti e descrizioni: usano memoria condivisa solo con questo processo, Explorer non potrebbe leggerla
        }
        if (real == IntPtr.Zero || !N.IsWindow(real)) return IntPtr.Zero; if (N.InSendMessage()) N.SendMessageTimeoutW(real, m, w, l, 2, 500, out r); else N.PostMessageW(real, m, w, l); return r;
    }
    void Fire() { if (Changed != null) Changed(); }
}
