using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

sealed class Blue { public string Name, Addr = "", Glyph = "\uE702"; public bool On, Audio; }

// Pagine di dettaglio del centro: si aprono tenendo premuto o con doppio clic sulle icone.
sealed partial class Centro {
    public static readonly string[] Names = { "", "wifi", "blue", "audio", "batteria", "calendario" };
    volatile string page = "", sel, netBusy, netMsg, netFor, retry, blueBusy, blueMsg, blueFor; string start = "", pass = ""; bool eye; volatile List<Net> nets; volatile int netErr; volatile List<Blue> blues; volatile List<Speaker> speakers; volatile List<Voice> voices; int month, mode = -1, scans; double pageWant;
    Dib la, lb; int laGap, dir; bool trans; Spring tr;

    // --- Passaggio da una pagina all'altra ---------------------------------------------------
    public void Go(string p) {
        if (p == page) return; if (Cv != null && Visible && App.Motion && !App.Offscreen) { dir = p == "" ? -1 : 1; Need(ref la); Into(la); laGap = Gap; trans = true; tr = new Spring { To = 1 }; }
        page = p; scroll = target = 0; sel = netMsg = blueMsg = retry = null; pass = ""; eye = false; month = 0; pageWant = 0; hot = -1; Dirty = true; if (p == "batteria") mode = Energy.Get(); Job(Refresh);
    }
    void Need(ref Dib d) { if (d != null && d.W == W && d.H == H) return; if (d != null) d.Dispose(); d = null; d = new Dib(W, H); }
    void Into(Dib d) { var keep = Cv; d.Clear(); Cv = d; try { Body(); } finally { d.T = 0; d.B = d.H; Cv = keep; } N.GdiFlush(); }
    void Mix() {
        Need(ref lb); Into(lb); double p = tr.X, q = Math.Max(0, Math.Min(1, p)), cx = PX + PW / 2.0, cy = H / 2.0, d = dir * App.Dip(90); int t = PY + 2, b = PY + PH - 2; Cv.L = PX + 2; Cv.R = PX + PW - 2;
        Fx.Layer(Cv, la, 1, cx, cy, cx - d * q, cy + Gap - laGap, 1 - Math.Min(1, q * 2), t, b, true); Fx.Layer(Cv, lb, 1, cx, cy, cx + d * (1 - p), cy, Math.Min(1, q * 1.6), t, b, true); Cv.L = 0; Cv.R = Cv.W;
    }
    bool Slide(double dt) { if (!trans) return false; if (!tr.Step(dt, 280, .86)) { trans = false; if (la != null) la.Dispose(); if (lb != null) lb.Dispose(); la = lb = null; } Dirty = true; return true; }

    // --- Dati (thread a parte) ---------------------------------------------------------
    void Refresh() {
        switch (page) {
            case "wifi": if (scans++ % 4 == 0) Safe(Wlan.Scan); Safe(Nets); break; case "blue": Safe(Blues); break;
            case "audio": if (drag < 0) { Safe(() => speakers = Sound.Speakers()); Safe(() => { var v = Sound.Voices(); if (drag < 0) voices = v; }); } break;
        }
    }
    void Nets() { var l = new List<Net>(); int e = Wlan.List(l); netErr = e; if (e == 0) nets = l; }
    void Join(Net n, string key) {
        if (netBusy != null) return; netBusy = n.Ssid; netMsg = null; pass = ""; Job(() => {
            bool made, ok = false; int e = Wlan.Connect(n, key, out made); if (e == 0) for (int i = 0; i < 35 && !ok; i++) { Thread.Sleep(400); Nets(); Tell(); var l = nets; ok = l != null && l.Exists(z => z.Ssid == n.Ssid && z.On); }
            if (ok) sel = retry = null; else { if (made) Wlan.Forget(n.Ssid); netFor = n.Ssid; netMsg = n.NeedsKey ? "Non riuscita: controlla la password" : "Connessione non riuscita"; if (n.NeedsKey) { retry = n.Ssid; sel = n.Ssid; } } // una rete nuova con password sbagliata non resta salvata
            netBusy = null; Nets(); });
    }
    void Blues() {
        var r = new List<Blue>(); string[] props = { "System.Devices.Aep.IsConnected", "System.Devices.Aep.DeviceAddress", "System.Devices.Aep.Category" };
        foreach (var q in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(true), BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) }) foreach (var d in Wait(DeviceInformation.FindAllAsync(q, props))) {
            object v; var b = new Blue { Name = d.Name }; if (d.Properties.TryGetValue(props[0], out v) && v is bool) b.On = (bool)v; if (d.Properties.TryGetValue(props[1], out v) && v is string) b.Addr = (string)v; string c = ""; if (d.Properties.TryGetValue(props[2], out v) && v is string[]) c = string.Join(" ", (string[])v);
            b.Audio = c.Contains("Audio") || c.Contains("Headset") || c.Contains("Headphone") || c.Contains("Speaker"); b.Glyph = c.Contains("Speaker") ? "\uE7F5" : b.Audio ? "\uE7F6" : c.Contains("Phone") ? "\uE8EA" : c.Contains("Mouse") ? "\uE962" : c.Contains("Keyboard") ? "\uE765" : c.Contains("Computer") ? "\uE7F8" : c.Contains("Game") ? "\uE7FC" : "\uE702"; if (b.Name.Length > 0 && !r.Exists(z => z.Addr == b.Addr && b.Addr != "")) r.Add(b);
        }
        r.Sort((a, b) => a.On != b.On ? (a.On ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase)); blues = r;
    }
    void Link(Blue b) {
        if (blueBusy != null) return; blueFor = b.Addr; if (!b.Audio) { blueMsg = b.On ? "Per scollegarlo spegni il dispositivo" : "Si collega da solo quando lo accendi"; Dirty = true; return; }
        blueBusy = b.Addr; blueMsg = null; bool want = !b.On; Job(() => { bool ok = Sound.Bluetooth(b.Addr, want); if (ok) { ok = false; for (int i = 0; i < 20 && !ok; i++) { Thread.Sleep(500); Blues(); Tell(); var l = blues; ok = l.Exists(z => z.Addr == b.Addr && z.On == want); } } if (!ok) blueMsg = want ? "Non risponde: \u00e8 acceso e vicino?" : "Non si \u00e8 scollegato"; blueBusy = null; });
    }
    readonly object volLock = new object(); Voice volOf; float volTo; bool volBusy;
    void VoiceVol(Voice v, float x) { v.Vol = x; v.Mute = false; lock (volLock) { volOf = v; volTo = x; if (volBusy) return; volBusy = true; } Job(() => { while (true) { Voice o; float t; lock (volLock) { if (volOf == null) { volBusy = false; return; } o = volOf; t = volTo; volOf = null; } Sound.Volume(o, t); } }); }

    // --- Elementi comuni --------------------------------------------------------------------
    void Clip(int id, double x, double y, double w, double h, Action a) { double t = Math.Max(y, listTop), b = Math.Min(y + h, PY + PH - App.Dip(12)); if (b > t) Zone(id, x, t, w, b - t, a); }
    double Head(string title, double x, double w, int on, Action flip) {
        double cy = PY + App.Dip(34), r = App.Dip(32), h = An.Get(700, hot == 700 ? 1 : 0, 18); Draw.Round(Cv, x - App.Dip(4), cy - r / 2, r, r, r / 2, App.Ink, .10 + .10 * h); Mid("\uE72B", 13, x - App.Dip(4) + r / 2, cy, .95); Zone(700, x - App.Dip(6), cy - r / 2, r + 4, r, () => Go("")); Tx(title, 17, 600, x + App.Dip(38), cy, 1, (int)(w - App.Dip(110)));
        if (on >= 0) { double v = An.Get(701, on, 15), sw = App.Dip(46), sh = App.Dip(27), k = sh - App.Dip(5), sx = x + w - sw; Draw.Round(Cv, sx, cy - sh / 2, sw, sh, sh / 2, App.Ink, .20 * (1 - v)); if (v > .01) Draw.Round(Cv, sx, cy - sh / 2, sw, sh, sh / 2, 0x30D158, v); Draw.Round(Cv, sx + App.Dip(2.5) + v * (sw - k - App.Dip(5)), cy - k / 2, k, k, k / 2, 0xFFFFFF, 1); Zone(702, sx - 4, cy - sh / 2 - 4, sw + 8, sh + 8, flip); }
        listTop = PY + App.Dip(62); Cv.T = (int)listTop; Cv.B = Math.Min(Cv.H, PY + PH - App.Dip(12)); return listTop - scroll;
    }
    void End(double y) { contentH = y + scroll - listTop; pageWant = listTop - PY + contentH + App.Dip(18); Cv.T = 0; Cv.B = Cv.H; }
    void Back(int id, double x, double y, double w, double h) { Draw.Round(Cv, x, y, w, h, Math.Min(h / 2, App.Dip(17)), App.Ink, .07 + .07 * An.Get(5000 + id, hot == id ? 1 : 0, 18) + .08 * An.Get(9000 + id, downId == id ? 1 : 0, 14)); }
    void Badge(double x, double cy, string glyph, Img im, bool on, int key) {
        double c = App.Dip(32), v = An.Get(key, on ? 1 : 0, 14); if (im != null) { Draw.Image(Cv, im, Math.Round(x + (c - im.S) / 2), Math.Round(cy - im.S / 2.0), im.S, 1, 1); return; } Draw.Round(Cv, x, cy - c / 2, c, c, c / 2, App.Ink, .14 * (1 - v)); if (v > .01) Draw.Round(Cv, x, cy - c / 2, c, c, c / 2, 0x0A84FF, v); Mid(glyph, 15, x + c / 2, cy, 1, v > .5 ? 0xFFFFFFu : App.Ink);
    }
    double Line(int id, double x, double y, double w, string glyph, Img im, string title, string sub, bool on, string right, Action a, uint? subInk = null) {
        double h = App.Dip(50); Back(id, x, y, w, h); double cy = y + h / 2, tx = x + App.Dip(52); Badge(x + App.Dip(10), cy, glyph, im, on, 20000 + id); int mw = (int)(w - App.Dip(right == null ? 66 : 94)); if (string.IsNullOrEmpty(sub)) Tx(title, 13, 600, tx, cy, 1, mw); else { Tx(title, 13, 600, tx, cy - App.Dip(8), 1, mw); Tx(sub, 11.5, 400, tx, cy + App.Dip(9), subInk == null ? .7 : 1, mw, subInk); }
        if (right != null) Mid(right, 13, x + w - App.Dip(22), cy, .75); Clip(id, x, y, w, h, a); return y + h + App.Dip(6);
    }
    double Button(int id, string t, double x, double y, uint? fill, bool on, Action a) { var g = Text.Get(t, Text.UI, App.Dip(12.5), 600); double w = g.W + App.Dip(26), h = App.Dip(32), hv = An.Get(5000 + id, hot == id && on ? 1 : 0, 18); Draw.Round(Cv, x, y, w, h, h / 2, fill ?? App.Ink, fill != null ? (on ? .88 + .12 * hv : .30) : .13 + .08 * hv); Draw.Text(Cv, g, (int)(x + (w - g.W) / 2), (int)(y + (h - g.H) / 2), fill != null ? 0xFFFFFF : App.Ink, on ? 1 : .6); if (on) Clip(id, x, y, w, h, a); return x + w + App.Dip(8); }
    double Note_(string s, double x, double y, double w) { var g = Text.Get(s, Text.UI, App.Dip(13), 400, (int)w, 4); if (g != null) Draw.Text(Cv, g, (int)x, (int)y, App.Ink, .75); return y + (g == null ? 0 : g.H) + App.Dip(10); }
    double Foot(string t, string uri, double x, double y) { Button(790, t, x, y + App.Dip(4), null, true, () => { Shell.Run(uri); Close(); }); return y + App.Dip(40); }

    // --- Pagine -------------------------------------------------------------------------
    void Body() { double x = PX + App.Dip(18), w = PW - 2 * App.Dip(18); switch (page) { case "wifi": Wifi(x, w); break; case "blue": Bluetooth(x, w); break; case "audio": AudioPage(x, w); break; case "batteria": Battery(x, w); break; case "calendario": Calendar(x, w); break; default: MainPage(); break; } }

    static string Bars(int q) { return q >= 75 ? "\uE701" : q >= 50 ? "\uE874" : q >= 25 ? "\uE873" : "\uE872"; }
    void Expand(Net n) { bool o = sel == n.Ssid; sel = o ? null : n.Ssid; pass = ""; eye = false; netMsg = null; Dirty = true; }
    void Tap(Net n) { if (netBusy != null) return; if (n.On) Expand(n); else if (!n.Known && !n.Simple) { Shell.Run("ms-settings:network-wifi"); Close(); } else if ((n.Known && retry != n.Ssid) || !n.NeedsKey) Join(n, null); else Expand(n); }
    void Wifi(double x, double w) {
        int wf = wifi; double y = Head("Wi\u2011Fi", x, w, wf < 0 ? -1 : wf, () => { wifi = 1 - wf; nets = null; Job(() => { SetRadio(RadioKind.WiFi, wf == 0); if (wf == 0) { Thread.Sleep(1500); Wlan.Scan(); } }); }); var l = nets;
        if (wf == 0) { End(Foot("Impostazioni di rete", "ms-settings:network-wifi", x, Note_("Il Wi\u2011Fi \u00e8 spento.", x + App.Dip(4), y, w))); return; }
        if (netErr == 5) { y = Note_("Per mostrare le reti vicine Windows chiede che la posizione sia attiva.", x + App.Dip(4), y, w - App.Dip(8)); double bx = Button(780, "Attiva la posizione", x, y, 0x0A84FF, true, () => { Shell.Run("ms-settings:privacy-location"); Close(); }); Button(781, "Reti di Windows", bx, y, null, true, () => { Shell.Run("ms-availablenetworks:"); Close(); }); End(y + App.Dip(40)); return; }
        if (l == null || l.Count == 0) { End(Foot("Impostazioni di rete", "ms-settings:network-wifi", x, Note_(netErr == -1 ? "Nessuna scheda Wi\u2011Fi trovata." : l == null ? "Cerco le reti\u2026" : "Nessuna rete nelle vicinanze.", x + App.Dip(4), y, w))); return; }
        int id = 1000; string b = netBusy; foreach (var n in l) {
            var net = n; bool open = sel == n.Ssid, key = !n.On && n.NeedsKey && (!n.Known || retry == n.Ssid); int hk = 40000000 + (n.Ssid.GetHashCode() & 0xFFFFFF); double o = An.Get(hk, open ? 1 : 0, 17), extra = App.Dip(key ? 92 : 44) * o, h = App.Dip(50) + extra, cy = y + App.Dip(25), tx = x + App.Dip(52); string msg = netFor == n.Ssid ? netMsg : null;
            string sub = b == n.Ssid ? "Connessione in corso\u2026" : msg ?? (n.On ? "Connessa" : n.Known ? "Salvata" : !n.Simple ? "Aziendale: si apre nelle impostazioni" : n.Secure ? "Protetta" : "Aperta, senza password"); Back(id, x, y, w, h); Badge(x + App.Dip(10), cy, Bars(n.Quality), null, n.On || b == n.Ssid, 20000 + (hk & 0xFFFFFF)); int mw = (int)(w - App.Dip(94)); Tx(n.Ssid, 13, 600, tx, cy - App.Dip(8), 1, mw); Tx(sub, 11.5, 400, tx, cy + App.Dip(9), msg != null && b == null ? 1 : .7, mw, msg != null && b == null ? 0xFF6961 : (uint?)null); if (n.Secure) Mid("\uE72E", 12, x + w - App.Dip(22), cy, .6);
            Clip(id, x, y, w, App.Dip(50), () => Tap(net)); if (o > .35) {
                double ey = y + App.Dip(50), bx = tx; if (n.On || !key) { if (n.On) bx = Button(id + 1, "Disconnetti", bx, ey, null, true, () => { sel = null; Job(() => { Wlan.Disconnect(); Thread.Sleep(600); Nets(); }); }); else bx = Button(id + 1, "Connetti", bx, ey, 0x0A84FF, true, () => Join(net, null)); Button(id + 2, "Dimentica", bx, ey, null, true, () => { sel = null; Job(() => { Wlan.Forget(net.Profile); Thread.Sleep(500); Nets(); }); }); }
                else { double fw = w - App.Dip(66), fh = App.Dip(36); Draw.Round(Cv, tx, ey, fw, fh, App.Dip(12), App.Ink, .13); string shown = pass.Length == 0 ? "Password" : eye ? pass : new string('\u2022', pass.Length); var g = Text.Get(shown, Text.UI, App.Dip(14), 400, (int)(fw - App.Dip(52))); if (g != null) Draw.Text(Cv, g, (int)(tx + App.Dip(12)), (int)(ey + (fh - g.H) / 2), App.Ink, pass.Length == 0 ? .5 : 1); Draw.Round(Cv, tx + App.Dip(12) + (pass.Length == 0 || g == null ? -2 : g.W), ey + App.Dip(9), Math.Max(1, App.Dip(1.5)), fh - App.Dip(18), 0, 0x0A84FF, 1); Mid(eye ? "\uED1A" : "\uE7B3", 14, tx + fw - App.Dip(20), ey + fh / 2, hot == id + 3 ? 1 : .7); Clip(id + 3, tx + fw - App.Dip(38), ey, App.Dip(38), fh, () => eye = !eye);
                    bx = Button(id + 1, "Connetti", tx, ey + App.Dip(46), 0x0A84FF, Wlan.KeyOk(pass) && b == null, () => Join(net, pass)); Button(id + 2, "Annulla", bx, ey + App.Dip(46), null, true, () => Expand(net)); }
            }
            y += h + App.Dip(6); id += 10;
        }
        End(Foot("Impostazioni di rete", "ms-settings:network-wifi", x, y));
    }
    void Bluetooth(double x, double w) {
        int bl = blue; double y = Head("Bluetooth", x, w, bl < 0 ? -1 : bl, () => { blue = 1 - bl; Job(() => { SetRadio(RadioKind.Bluetooth, bl == 0); }); }); var l = blues; if (bl == 0) { End(Foot("Impostazioni Bluetooth", "ms-settings:bluetooth", x, Note_("Il Bluetooth \u00e8 spento.", x + App.Dip(4), y, w))); return; }
        if (l == null || l.Count == 0) y = Note_(l == null ? "Cerco i dispositivi\u2026" : "Nessun dispositivo abbinato.", x + App.Dip(4), y, w); else { int id = 2000; foreach (var d in l) { var dev = d; string msg = blueFor == d.Addr ? blueMsg : null; y = Line(id++, x, y, w, d.Glyph, null, d.Name, blueBusy == d.Addr ? (d.On ? "Scollego\u2026" : "Collego\u2026") : msg ?? (d.On ? "Collegato" : "Non collegato"), d.On, null, () => Link(dev)); } }
        End(Foot("Aggiungi un dispositivo", "ms-settings:bluetooth", x, y));
    }
    void AudioPage(double x, double w) {
        double y = Head("Audio", x, w, -1, null), sh = App.Dip(38); Slider(11, x, y, w, sh, Status.Mute || Status.Vol <= 0 ? "\uE74F" : "\uE767", Status.Mute ? 0 : Status.Vol); y += sh + App.Dip(16); Tx("Uscita", 12, 600, x + App.Dip(4), y, .7); y += App.Dip(14); int id = 3000; var sp = speakers;
        if (sp != null) foreach (var s in sp) { var one = s; y = Line(id++, x, y, w, s.Form == 3 || s.Form == 5 ? "\uE7F6" : s.Form == 9 ? "\uE7F4" : "\uE7F5", null, s.Name, s.Detail, s.On, s.On ? "\uE73E" : null, () => { foreach (var z in speakers) z.On = z == one; Job(() => { Sound.Use(one.Id); Thread.Sleep(250); Status.Poll(); }); }); } else y = Note_("Cerco le uscite\u2026", x + App.Dip(4), y, w);
        var v = voices; if (v != null && v.Count > 0) { y += App.Dip(10); Tx("App che usano l'audio", 12, 600, x + App.Dip(4), y, .7); y += App.Dip(14); id = 3500; foreach (var a in v) { double h = App.Dip(50); Badge(x + App.Dip(6), y + h / 2, "\uE767", a.Icon, false, 20000 + id); Tx(a.Name, 12, 600, x + App.Dip(50), y + App.Dip(12), .9, (int)(w - App.Dip(60))); double tw = w - App.Dip(54), th = App.Dip(18), vv = An.Get(500 + id, a.Mute ? 0 : a.Vol, drag == id ? 60 : 22); Draw.Round(Cv, x + App.Dip(50), y + App.Dip(24), tw, th, th / 2, App.Ink, .13); Draw.Round(Cv, x + App.Dip(50), y + App.Dip(24), Math.Max(th, tw * vv), th, th / 2, 0xFFFFFF, App.Dark ? .9 : 1); Clip(id++, x + App.Dip(50), y + App.Dip(20), tw, App.Dip(26), null); y += h + App.Dip(4); } }
        End(Foot("Impostazioni audio", "ms-settings:sound", x, y));
    }
    void Battery(double x, double w) {
        double y = Head("Batteria", x, w, -1, null); POWER p; N.GetSystemPowerStatus(out p); if (!Status.HasBattery) { End(Note_("Questo PC non ha una batteria.", x + App.Dip(4), y, w)); return; }
        Tx(p.pct + "%", 38, 600, x + App.Dip(4), y + App.Dip(24), 1); string s = p.ac == 1 ? (p.pct >= 100 ? "Carica" : (p.flag & 8) != 0 ? "In carica" : "Collegata alla corrente") : p.life > 0 ? "Circa " + (p.life >= 3600 ? p.life / 3600 + " h " : "") + p.life % 3600 / 60 + " min rimanenti" : "A batteria"; var g = Text.Get(s, Text.UI, App.Dip(13), 400); Draw.Text(Cv, g, (int)(x + w - g.W - App.Dip(4)), (int)(y + App.Dip(28) - g.H / 2), App.Ink, .75); y += App.Dip(56);
        double bh = App.Dip(12), v = An.Get(760, p.pct / 100.0, 8, 0); Draw.Round(Cv, x, y, w, bh, bh / 2, App.Ink, .14); Draw.Round(Cv, x, y, Math.Max(bh, w * v), bh, bh / 2, p.ac == 1 ? 0x30D158u : p.pct <= 15 ? 0xFF453Au : p.saver == 1 ? 0xFFD60Au : App.Dark ? 0xFFFFFFu : 0x15171Cu, .95); y += App.Dip(34);
        if (mode >= 0) { Tx("Modalit\u00e0 energetica", 12, 600, x + App.Dip(4), y, .7); y += App.Dip(14); string[] n = { "Efficienza", "Equilibrata", "Prestazioni" }, d = { "La batteria dura di pi\u00f9", "Consigliata", "Pi\u00f9 veloce, consuma di pi\u00f9" }, gl = { "\uEC0A", "\uE945", "\uEC4A" }; for (int i = 0; i < 3; i++) { int k = i; y = Line(4000 + i, x, y, w, gl[i], null, n[i], d[i], mode == i, mode == i ? "\uE73E" : null, () => { if (Energy.Set(k)) mode = k; }); } }
        End(Foot("Impostazioni batteria", "ms-settings:powersleep", x, y));
    }
    void Calendar(double x, double w) {
        var today = DateTime.Today; var first = new DateTime(today.Year, today.Month, 1).AddMonths(month); var ci = CultureInfo.CurrentCulture; string t = first.ToString("MMMM yyyy", ci); double y = Head(char.ToUpper(t[0]) + t.Substring(1), x, w, -1, null), cy0 = PY + App.Dip(34), r = App.Dip(32); Cv.T = 0;
        for (int i = 0; i < 2; i++) { int k = i * 2 - 1; double bx = x + w - r - (1 - i) * App.Dip(40); Draw.Round(Cv, bx, cy0 - r / 2, r, r, r / 2, App.Ink, .10 + .10 * An.Get(770 + i, hot == 770 + i ? 1 : 0, 18)); Mid(i == 0 ? "\uE76B" : "\uE76C", 12, bx + r / 2, cy0, .95); Zone(770 + i, bx, cy0 - r / 2, r, r, () => { month += k; }); }
        int fd = (int)ci.DateTimeFormat.FirstDayOfWeek; double cw = w / 7, ch = App.Dip(42); for (int i = 0; i < 7; i++) { string dn = ci.DateTimeFormat.AbbreviatedDayNames[(fd + i) % 7]; var g = Text.Get(dn, Text.UI, App.Dip(11.5), 600, (int)cw); if (g != null) Draw.Text(Cv, g, (int)(x + cw * i + (cw - g.W) / 2), (int)(y + App.Dip(4)), App.Ink, .6); } y += App.Dip(28);
        var day = first.AddDays(-(((int)first.DayOfWeek - fd + 7) % 7)); for (int i = 0; i < 42; i++, day = day.AddDays(1)) { double cx = x + cw * (i % 7) + cw / 2, cy = y + i / 7 * ch + ch / 2, c = App.Dip(34); bool now = day == today, mine = day.Month == first.Month; if (now) Draw.Round(Cv, cx - c / 2, cy - c / 2, c, c, c / 2, 0x0A84FF, 1); var g = Text.Get(day.Day.ToString(), Text.UI, App.Dip(14), now ? 600 : 400); Draw.Text(Cv, g, (int)(cx - g.W / 2.0), (int)(cy - g.H / 2.0), now ? 0xFFFFFF : App.Ink, mine ? 1 : .35); } End(y + 6 * ch);
    }

    // --- Tastiera ------------------------------------------------------------------------
    bool Typing { get { if (page != "wifi" || sel == null || netBusy != null || nets == null) return false; var n = nets.Find(z => z.Ssid == sel); return n != null && !n.On && n.NeedsKey && (!n.Known || retry == n.Ssid); } }
    bool Keys(uint m, int k) { // true = tasto usato
        if (m == 0x100 && k == 27 && page != "") { if (sel != null) { sel = null; pass = ""; Dirty = true; return true; } if (page != start) { Go(""); return true; } return false; }
        if (m != 0x102 || !Typing) return false; Dirty = true; if (k == 13) { if (Wlan.KeyOk(pass)) Join(nets.Find(z => z.Ssid == sel), pass); } else if (k == 8) { if (pass.Length > 0) pass = pass.Substring(0, pass.Length - 1); } else if (k == 22) { string s = Clip_(); foreach (char c in s) if (c >= 32 && pass.Length < 64) pass += c; } else if (k >= 32 && k != 127 && pass.Length < 64) pass += (char)k; return true;
    }
    string Clip_() { if (!N.OpenClipboard(Hwnd)) return ""; try { IntPtr h = N.GetClipboardData(13); if (h == IntPtr.Zero) return ""; IntPtr p = N.GlobalLock(h); try { string s = Marshal.PtrToStringUni(p) ?? ""; int n = s.IndexOfAny(new[] { '\r', '\n' }); return n >= 0 ? s.Substring(0, n) : s; } finally { N.GlobalUnlock(h); } } finally { N.CloseClipboard(); } }

    public void DemoPage(string p) {
        page = p; Status.HasBattery = true; mode = 1; nets = new List<Net> { new Net { Ssid = "Casa", Quality = 90, On = true, Known = true, Secure = true, Auth = 7 }, new Net { Ssid = "Casa-5G", Quality = 80, Secure = true, Auth = 9 }, new Net { Ssid = "Vicino di sopra", Quality = 55, Secure = true, Auth = 7 }, new Net { Ssid = "Bar Centrale Ospiti", Quality = 40 }, new Net { Ssid = "Ufficio", Quality = 20, Secure = true, Auth = 6 } }; sel = "Casa-5G"; pass = "prova1234";
        blues = new List<Blue> { new Blue { Name = "Cuffie", Addr = "1", On = true, Audio = true, Glyph = "\uE7F6" }, new Blue { Name = "Mouse", Addr = "2", Glyph = "\uE962" }, new Blue { Name = "Telefono", Addr = "3", Glyph = "\uE8EA" } }; blue = 1; speakers = new List<Speaker> { new Speaker { Name = "Altoparlanti", Detail = "Realtek Audio", On = true, Form = 1 }, new Speaker { Name = "Cuffie", Detail = "Bluetooth", Form = 3 } }; voices = new List<Voice> { new Voice { Name = "Google Chrome", Vol = .8f }, new Voice { Name = "Telegram", Vol = .4f } };
    }
}
