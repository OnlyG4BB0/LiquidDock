using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

// Mette il testo tradotto nell'app che si stava usando: passa dagli appunti (Ctrl+V), poi rimette quello che c'era prima.
static class Writer {
    public static volatile bool Busy; static readonly string[] never = { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" }; // la traduzione non resta nella cronologia degli appunti ne' va nel cloud

    public const int COPIED = 0, DONE = 1, BACK = 2, NOTHING = 3, UNSENT = 4; // com'e' andata: solo negli appunti, scritto, spedito (il riquadro puo' tornare davanti), niente, scritto ma non spedito
    public static bool Good(IntPtr h) { // finestra in cui ha senso scrivere: non il desktop, non i pezzi di Windows, non i nostri riquadri
        if (h == IntPtr.Zero || !N.IsWindow(h) || !N.IsWindowVisible(h)) return false; string c = N.Cls(h); if (c.StartsWith("LiquidDock", StringComparison.Ordinal)) return false;
        return Array.IndexOf(new[] { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "ForegroundStaging", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "TopLevelWindowForOverflowXamlIsland", "tooltips_class32" }, c) < 0;
    }
    static IntPtr Put(uint f, byte[] b) { IntPtr h = N.GlobalAlloc(0x42, (IntPtr)Math.Max(1, b.Length)), p = N.GlobalLock(h); Marshal.Copy(b, 0, p, b.Length); N.GlobalUnlock(h); if (N.SetClipboardData(f, h) != IntPtr.Zero) return h; N.GlobalFree(h); return IntPtr.Zero; }
    static byte[] Bytes(string t) { return System.Text.Encoding.Unicode.GetBytes(t.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\0"); }
    static bool Open(IntPtr h) { for (int i = 0; i < 7; i++) { if (N.OpenClipboard(h)) return true; Thread.Sleep(8 << i); } return false; } // un altro programma puo' averli in mano per un attimo
    public static bool Copy(IntPtr h, string t) { if (!Open(h)) return false; try { return N.EmptyClipboard() && Put(13, Bytes(t)) != IntPtr.Zero; } finally { N.CloseClipboard(); } }

    // Va chiamato mentre il riquadro e' ancora davanti: solo cosi' Windows lascia passare il primo piano all'altra app.
    public static void Send(IntPtr panel, IntPtr app, string text, bool enter) {
        Busy = true; if (N.IsIconic(app)) N.ShowWindowAsync(app, 9); N.SetForegroundWindow(app);
        var t = new Thread(() => { int r = NOTHING; try { r = new Paster().Do(app, text, enter); } catch (Exception e) { Log.Write(e); } finally { Busy = false; N.PostMessageW(panel, App.WM_PAGE, (IntPtr)r, IntPtr.Zero); } }); t.SetApartmentState(ApartmentState.STA); t.IsBackground = false; t.Start();
    }
    static bool Up(int k) { return N.GetAsyncKeyState(k) >= 0; }
    static bool Free() { return Up(0x10) && Up(0x11) && Up(0x12) && Up(0x5B) && Up(0x5C) && Up(13); } // nessun tasto speciale tenuto premuto
    static void Keys(params uint[] k) { var i = new INPUT64[k.Length]; for (int n = 0; n < k.Length; n++) i[n] = WinKey.Key((ushort)(k[n] & 0xFFFF), k[n] >> 16); N.SendInput((uint)i.Length, i, Marshal.SizeOf(typeof(INPUT64))); }

    // Proprietario degli appunti per il tempo dell'operazione. Il testo lo consegna solo quando l'app lo chiede: cosi' si sa che ha incollato davvero.
    sealed class Paster : Win {
        byte[] data; int asked, sent; bool Taken { get { return asked != 0; } }
        public Paster() { Create("LiquidDockAppunti", 0, 0, 0, 0, 0, 0, (IntPtr)(-3)); }
        void Wait(int ms, Func<bool> done) { int t = Environment.TickCount; while (true) { MSG m; while (N.PeekMessageW(out m, IntPtr.Zero, 0, 0, 1)) N.DispatchMessageW(ref m); if (done != null && done() || Environment.TickCount - t >= ms) return; Thread.Sleep(5); } }
        protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
            // chi lo chiede prima di Ctrl+V non e' l'app (di solito un programma che sorveglia gli appunti): non gli si da' niente, e la richiesta vera arrivera' comunque
            if (m == 0x305 && (int)w == 13 && data != null) { if (sent == 0) return IntPtr.Zero; if (asked == 0) asked = Environment.TickCount | 1; Put(13, data); return IntPtr.Zero; }
            if (m == 0x306) { if (data != null && Writer.Open(Hwnd)) { if (N.GetClipboardOwner() == Hwnd) Put(13, data); N.CloseClipboard(); } return IntPtr.Zero; } return base.On(m, w, l);
        }
        public int Do(IntPtr app, string text, bool enter) {
            data = Bytes(text); string cls = N.Cls(app); bool term = cls == "CASCADIA_HOSTING_WINDOW_CLASS" || cls == "ConsoleWindowClass" || cls == "mintty"; List<KeyValuePair<uint, byte[]>> old = null; bool mine = false; uint seq = 0;
            if (Writer.Open(Hwnd)) { try { old = Keep(); N.EmptyClipboard(); foreach (var n in never) Put(N.RegisterClipboardFormatW(n), new byte[4]); N.SetClipboardData(13, IntPtr.Zero); mine = true; } finally { N.CloseClipboard(); } } if (!mine) { Log.Write("appunti occupati"); N.DestroyWindow(Hwnd); return NOTHING; } bool gone = false; seq = N.GetClipboardSequenceNumber();
            Wait(700, () => N.GetForegroundWindow() == app); Wait(45, null); Wait(1200, Free); bool there = N.GetForegroundWindow() == app && Free(); // il rilascio di Invio deve essere gia' passato, se no la chat spedirebbe il messaggio vuoto
            if (there) { sent = Environment.TickCount | 1; if (term) Keys(0x10, 0x2D | 1u << 16, 0x2D | 3u << 16, 0x10 | 2u << 16); else Keys(0x11, 0x56, 0x56 | 2u << 16, 0x11 | 2u << 16); Wait(1500, () => Taken); Wait(enter ? 120 : 60, null); if (enter && Taken) { Wait(1200, Free); if (Free() && N.GetForegroundWindow() == app) { Keys(0x0D, 0x0D | 2u << 16); gone = true; Wait(40, null); } } } // con Maiusc gia' premuto per il messaggio dopo, Invio andrebbe a capo invece di spedire
            if (!Taken) { int r = N.GetClipboardSequenceNumber() == seq && Copy(Hwnd, text) ? COPIED : NOTHING; Log.Write("testo non incollato in " + cls + (there ? "" : ", finestra non raggiunta")); data = null; N.DestroyWindow(Hwnd); return r; } // resta negli appunti: si incolla a mano
            if (enter) N.PostMessageW(N.FindWindowW("LiquidDockTraduci", null), App.WM_PAGE, (IntPtr)(gone ? BACK : UNSENT), IntPtr.Zero); Wait(320, null);
            if (N.GetClipboardSequenceNumber() == seq && Writer.Open(Hwnd)) try { data = null; N.EmptyClipboard(); if (old != null && old.Count > 0) { foreach (var f in old) Put(f.Key, f.Value); Put(N.RegisterClipboardFormatW(never[0]), new byte[4]); } } finally { N.CloseClipboard(); }
            N.DestroyWindow(Hwnd); return DONE;
        }
        // Copia di cio' che c'e' negli appunti. Alcuni tipi non si possono copiare o li ricrea Windows da solo; quelli oltre 256 MB si saltano.
        static List<KeyValuePair<uint, byte[]>> Keep() {
            var r = new List<KeyValuePair<uint, byte[]>>(); IntPtr own = N.GetClipboardOwner(); if (own != IntPtr.Zero && N.IsHungAppWindow(own)) return r; long sum = 0; int t = Environment.TickCount; uint f = 0; var all = new List<uint>(); while ((f = N.EnumClipboardFormats(f)) != 0) all.Add(f); bool dib = false; var order = new List<uint>(all); all.Sort((x, y) => (x == 13 || x == 15 ? 0 : 1) != (y == 13 || y == 15 ? 0 : 1) ? (x == 13 || x == 15 ? -1 : 1) : order.IndexOf(x) - order.IndexOf(y)); // prima testo e file, che non si possono ricreare
            foreach (uint k in all) {
                if (k == 2 || k == 3 || k == 9 || k == 14 || k >= 0x80 && k <= 0x8E || k >= 0x200 && k <= 0x3FF || (k == 1 || k == 7 || k == 16) && all.Contains(13)) continue; if (k == 8 || k == 17) { if (dib) continue; dib = true; }
                if (k >= 0xC000) { var n = new System.Text.StringBuilder(128); N.GetClipboardFormatNameW(k, n, 128); string s = n.ToString(); if (s.StartsWith("Link Source", StringComparison.OrdinalIgnoreCase) || s == "ObjectLink" || s == "OwnerLink" || s == "Native" || s == "Embed Source" || s == "DataObject" || s == "Ole Private Data") continue; }
                if (Environment.TickCount - t > 500) break; IntPtr h = N.GetClipboardData(k); if (h == IntPtr.Zero) continue; long size = (long)N.GlobalSize(h); if (size <= 0 || sum + size > 256L << 20) continue; sum += size; IntPtr p = N.GlobalLock(h); if (p == IntPtr.Zero) continue; var b = new byte[size]; Marshal.Copy(p, b, 0, b.Length); N.GlobalUnlock(h); r.Add(new KeyValuePair<uint, byte[]>(k, b));
            } r.Sort((x, y) => order.IndexOf(x.Key) - order.IndexOf(y.Key)); return r;
        }
    }
}
