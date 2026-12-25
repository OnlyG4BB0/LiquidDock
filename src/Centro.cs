using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Devices.Radios;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

sealed class Note { public uint Id; public string App, Aumid, Title, Body, When, Key; public int Out; }

// Centro notifiche e controlli. Vive in un processo a parte che si chiude da solo, cosi' non occupa RAM quando non serve.
sealed partial class Centro : Flyout {
    volatile List<Note> notes; volatile string song, artist; volatile bool playing, hasMedia, denied; volatile int wifi = -1, blue = -1; float bright = -1; bool dark = AppDark(); int hot = -1, drag = -1; double scroll, target, listTop, contentH; volatile bool leaving; readonly List<RectHit> hits = new List<RectHit>();
    struct RectHit { public double X, Y, W, H; public int Id; public Action Do; }
    readonly AutoResetEvent work = new AutoResetEvent(false); readonly Queue<Action> jobs = new Queue<Action>();

    public Centro() { Text.Max = 2000; Make("LiquidDockCentro", true); }
    public void OpenAt(int right, int bottom, string first = "", int from = 0) {
        page = start = first; if (first == "batteria") mode = Energy.Get();
        Status.Poll(); bright = Status.GetBright(); int w = App.Dip(380), h = Math.Min(App.Dip(720), bottom - App.Screen.t - App.Dip(16)); if (!App.Offscreen) { var t = new Thread(Worker) { IsBackground = true }; t.Start(); } Open(right - w / 2, bottom, w, h, App.Dip(32), App.Dip(App.Offscreen ? 700 : 400)); PivX = from > 0 ? Math.Max(Pad, Math.Min(W - Pad, from - X)) : W - Pad - App.Dip(50); if (!App.Offscreen) N.SetTimer(Hwnd, (IntPtr)1, 1500, IntPtr.Zero);
    }
    // Prima di uscire si aspetta che le cancellazioni in corso siano finite.
    readonly ManualResetEvent idle = new ManualResetEvent(true);
    protected override void Closed() { idle.WaitOne(1500); N.PostQuitMessage(0); }

    // --- Dati (thread a parte) --------------------------------------------------------
    static R Wait<R>(IAsyncOperation<R> o) { var s = Stopwatch.StartNew(); while (o.Status == AsyncStatus.Started && s.ElapsedMilliseconds < 5000) Thread.Sleep(5); if (o.Status != AsyncStatus.Completed) throw new Exception("operazione non completata: " + o.Status); return o.GetResults(); }
    void Job(Action a) { lock (jobs) { jobs.Enqueue(a); idle.Reset(); } work.Set(); }
    void Worker() { if (page != "") { Safe(Radios); Refresh(); Tell(); } Safe(Notes); Safe(Radios); Safe(Media); Tell(); int n = 0; while (true) { work.WaitOne(2000); while (true) { Action a; lock (jobs) { if (jobs.Count == 0) { idle.Set(); break; } a = jobs.Dequeue(); } Safe(a); } Safe(Refresh); Tell(); Safe(Media); if (n++ % 2 == 0) Safe(Notes); Safe(Radios); Tell(); } }
    static void Safe(Action a) { try { a(); } catch (Exception e) { Log.Write("centro, " + a.Method.Name + ": " + e.Message.Trim()); } }
    void Tell() { N.PostMessageW(Hwnd, App.WM_DATA, IntPtr.Zero, IntPtr.Zero); }
    void Radios() { int w = -1, b = -1; foreach (var r in Wait(Radio.GetRadiosAsync())) { int s = r.State == RadioState.On ? 1 : 0; if (r.Kind == RadioKind.WiFi) w = Math.Max(w, s); else if (r.Kind == RadioKind.Bluetooth) b = Math.Max(b, s); } wifi = w; blue = b; }
    void SetRadio(RadioKind k, bool on) { if (Wait(Radio.RequestAccessAsync()) != RadioAccessStatus.Allowed) return; foreach (var r in Wait(Radio.GetRadiosAsync())) if (r.Kind == k) Wait(r.SetStateAsync(on ? RadioState.On : RadioState.Off)); }
    GlobalSystemMediaTransportControlsSessionManager mgr;
    void Media() { try { if (mgr == null) mgr = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); var s = mgr.GetCurrentSession(); if (s == null) { hasMedia = false; return; } var p = Wait(s.TryGetMediaPropertiesAsync()); song = p.Title; artist = p.Artist; playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; hasMedia = !string.IsNullOrEmpty(song); } catch (Exception) { hasMedia = false; mgr = null; } } // il lettore puo' chiudersi in qualunque momento
    void MediaDo(int k) { var s = mgr == null ? null : mgr.GetCurrentSession(); if (s == null) return; Wait(k == 0 ? s.TrySkipPreviousAsync() : k == 1 ? s.TryTogglePlayPauseAsync() : s.TrySkipNextAsync()); Thread.Sleep(250); }
    void Notes() {
        var l = UserNotificationListener.Current; if (l.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) { denied = true; notes = new List<Note>(); return; } denied = false; var r = new List<Note>(); var all = new HashSet<string>();
        foreach (var n in Wait(l.GetNotificationsAsync(NotificationKinds.Toast))) try { // una notifica puo' sparire mentre la si legge: si salta solo quella
            var x = new Note { Id = n.Id, App = "", Aumid = "", Title = "", Body = "", When = Ago(n.CreationTime), Key = KeyOf(n) }; all.Add(x.Key); if (Hidden.Contains(x.Key)) continue; try { x.App = n.AppInfo.DisplayInfo.DisplayName; x.Aumid = n.AppInfo.AppUserModelId; } catch { }
            try { var b = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric); if (b != null) { int k = 0; foreach (var t in b.GetTextElements()) { string s = (t.Text ?? "").Replace("\r", "").Trim(); if (s.Length == 0) continue; if (k++ == 0) x.Title = s; else x.Body += (x.Body.Length > 0 ? "\n" : "") + s; } } } catch { }
            if (App.Test && !x.Title.StartsWith("ld-prova")) continue; // le prove non toccano le notifiche vere
            if (x.Title.Length + x.Body.Length > 0) r.Add(x);
        } catch (Exception) { }
        if (Hidden.RemoveWhere(k => !all.Contains(k)) > 0) SaveHidden(); r.Reverse(); if (!leaving) notes = r;
    }
    static string Ago(DateTimeOffset t) { var d = DateTimeOffset.Now - t; return d.TotalMinutes < 1 ? "ora" : d.TotalHours < 1 ? (int)d.TotalMinutes + " min" : d.TotalHours < 24 && t.LocalDateTime.Date == DateTime.Today ? t.LocalDateTime.ToString("HH:mm") : t.LocalDateTime.ToString("d MMM"); }
    // Le notifiche tolte scivolano fuori di lato, poi quelle sotto salgono.
    static int Now { get { int t = Environment.TickCount; return t == 0 ? 1 : t; } }
    void Remove(uint id) { var l = notes; if (l != null) foreach (var n in l) if (n.Id == id && n.Out == 0) { n.Out = Now; leaving = true; } Job(() => Erase(new List<uint> { id })); Dirty = true; }
    // Si tolgono una per una: la funzione di Windows che le cancella tutte insieme fallisce e non ne toglie nessuna.
    static void Erase(List<uint> ids) {
        var l = UserNotificationListener.Current; bool fake = App.Test && Environment.GetEnvironmentVariable("LD_FALLISCE") == "1"; foreach (var id in ids) try { if (!fake) l.RemoveNotification(id); } catch (Exception e) { Log.Write("centro, notifica non tolta: " + e.Message.Trim()); }
        bool more = false; foreach (var n in Wait(l.GetNotificationsAsync(NotificationKinds.Toast))) if (ids.Contains(n.Id)) more |= Hidden.Add(KeyOf(n)); if (more) SaveHidden(); // quelle che Windows non toglie non si mostrano piu'
    }
    static string KeyOf(UserNotification n) { return n.Id + "@" + n.CreationTime.UtcTicks; }
    static HashSet<string> hidden; static string HiddenFile { get { return System.IO.Path.Combine(Log.Dir, "nascoste.txt"); } }
    static HashSet<string> Hidden { get { if (hidden == null) { hidden = new HashSet<string>(); try { if (System.IO.File.Exists(HiddenFile)) foreach (var k in System.IO.File.ReadAllLines(HiddenFile)) hidden.Add(k); } catch (Exception e) { Log.Write(e); } } return hidden; } }
    static void SaveHidden() { try { if (hidden.Count == 0) System.IO.File.Delete(HiddenFile); else System.IO.File.WriteAllLines(HiddenFile, hidden); } catch (Exception e) { Log.Write(e); } }
    void ClearAll() { int k = 0; var l = notes; var ids = new List<uint>(); if (l != null) foreach (var n in l) if (n.Out == 0) { ids.Add(n.Id); n.Out = Now + Math.Min(k++, 8) * 45; leaving = true; } Job(() => Erase(ids)); Dirty = true; }

    // --- Luminosita' e tema -------------------------------------------------------------
    void SetBright(float v) { bright = Status.SetBright(v); }
    const string KEY = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    static bool AppDark() { try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(KEY)) { object v = k == null ? null : k.GetValue("AppsUseLightTheme"); return v is int && (int)v == 0; } } catch { return true; } }
    void SetDark(bool d) { dark = d; try { using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(KEY)) { k.SetValue("AppsUseLightTheme", d ? 0 : 1, Microsoft.Win32.RegistryValueKind.DWord); k.SetValue("SystemUsesLightTheme", d ? 0 : 1, Microsoft.Win32.RegistryValueKind.DWord); } IntPtr s = Marshal.StringToHGlobalUni("ImmersiveColorSet"); IntPtr r; N.SendMessageTimeoutW((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, s, 2, 200, out r); Marshal.FreeHGlobal(s); } catch (Exception e) { Log.Write(e); } App.ReadSystem(); Dirty = true; }

    // --- Disegno --------------------------------------------------------------------
    void Zone(int id, double x, double y, double w, double h, Action a) { hits.Add(new RectHit { Id = id, X = x, Y = y, W = w, H = h, Do = a }); }
    void Tx(string s, double px, int wt, double x, double cy, double a, int maxW = 0, uint? ink = null, bool icon = false) { var g = Text.Get(s, icon ? Text.ICON : Text.UI, App.Dip(px), wt, maxW); if (g != null) Draw.Text(Cv, g, (int)x, (int)(cy - g.H / 2.0), ink ?? App.Ink, a); }
    void Mid(string s, double px, double cx, double cy, double a, uint? ink = null) { var g = Text.Get(s, Text.ICON, App.Dip(px), 400); if (g != null) Draw.Text(Cv, g, (int)(cx - g.W / 2.0), (int)(cy - g.H / 2.0), ink ?? App.Ink, a); }
    void Tile(int id, double x, double y, double w, double h, string g, string t, string sub, int on, Action a) {
        Draw.Round(Cv, x, y, w, h, h / 2, App.Ink, .11 + .07 * An.Get(300 + id, hot == id ? 1 : 0, 18) + .10 * An.Get(350 + id, downId == id ? 1 : 0, 9)); bool more = PageOf(id) != null; double c = h - App.Dip(16), v = An.Get(400 + id, on == 1 ? 1 : 0, 13), gw = c * (.55 + .45 * v); Draw.Round(Cv, x + App.Dip(8), y + App.Dip(8), c, c, c / 2, App.Ink, .16 * (1 - v)); if (v > .01) Draw.Round(Cv, x + App.Dip(8) + (c - gw) / 2, y + App.Dip(8) + (c - gw) / 2, gw, gw, gw / 2, 0x0A84FF, Math.Min(1, v * 1.4)); Mid(g, 16, x + App.Dip(8) + c / 2, y + h / 2, 1, v > .5 ? 0xFFFFFFu : App.Ink);
        double tx = x + c + App.Dip(17); int mw = (int)(w - c - App.Dip(more ? 46 : 26)); if (more) Mid("\uE76C", 11, x + w - App.Dip(20), y + h / 2, hot == 40 + id ? 1 : .55); if (sub == null) Tx(t, 13, 600, tx, y + h / 2, 1, mw); else { Tx(t, 13, 600, tx, y + h / 2 - App.Dip(8), 1, mw); Tx(sub, 11.5, 400, tx, y + h / 2 + App.Dip(9), .7, mw); } Zone(id, x, y, w, h, a); if (more) Zone(40 + id, x + w - App.Dip(38), y, App.Dip(38), h, () => Go(PageOf(id)));
    }
    void Slider(int id, double x, double y, double w, double h, string g, float v) { Draw.Round(Cv, x, y, w, h, h / 2, App.Ink, .13); double sv = An.Get(500 + id, Math.Max(0, Math.Min(1, v)), drag == id ? 60 : 22), f = Math.Max(h, w * sv); Draw.Round(Cv, x, y, f, h, h / 2, 0xFFFFFF, App.Dark ? .92 : 1); Mid(g, 15, x + h / 2, y + h / 2, .85, 0x3A3C42); Zone(id, x, y, w, h, null); }
    // Porta davanti l'app che ha mandato la notifica; se non ha una finestra la apre. Alcune (Sicurezza di Windows, AutoPlay) non sono app che si aprono.
    static bool Launch(string id, Action first) { if (string.IsNullOrEmpty(id)) return false; var w = Shell.List().Find(z => string.Equals(z.Aumid, id, StringComparison.OrdinalIgnoreCase)); if (w != null) { first(); Shell.Activate(w.H); return true; } string t = @"shell:AppsFolder\" + id; var it = Icons.Item(t); if (it == null) return false; Marshal.ReleaseComObject(it); first(); Shell.Run(t); return true; }
    static string OnOff(int v) { return v < 0 ? "Non disponibile" : v == 1 ? "Attivo" : "Spento"; }

    protected override void Paint() { hits.Clear(); Panel(); if (trans) Mix(); else Body(); }
    void MainPage() {
        int m = App.Dip(18); double x = PX + m, w = PW - 2 * m, y = PY + App.Dip(16), g = App.Dip(10), tw = (w - g) / 2, th = App.Dip(56);
        var now = DateTime.Now; string day = now.ToString("dddd d MMMM"); Tx(char.ToUpper(day[0]) + day.Substring(1), 17, 600, x + App.Dip(4), y + App.Dip(12), hot == 43 ? .8 : 1); Zone(43, x, y - App.Dip(6), w, App.Dip(34), () => Go("calendario")); y += App.Dip(36);
        int wf = wifi, bl = blue; Tile(1, x, y, tw, th, "\uE701", "Wi\u2011Fi", wf == 1 ? (Status.Wifi ? "Connesso" : "Non connesso") : OnOff(wf), wf, () => { if (wf < 0) return; wifi = 1 - wf; Job(() => SetRadio(RadioKind.WiFi, wf == 0)); }); Tile(2, x + tw + g, y, tw, th, "\uE702", "Bluetooth", OnOff(bl), bl, () => { if (bl < 0) return; blue = 1 - bl; Job(() => SetRadio(RadioKind.Bluetooth, bl == 0)); }); y += th + g;
        Tile(3, x, y, tw, th, "\uE793", "Aspetto", dark ? "Scuro" : "Chiaro", dark ? 1 : 0, () => SetDark(!dark)); Tile(4, x + tw + g, y, tw, th, "\uE713", "Impostazioni", null, 0, () => { Shell.Run("ms-settings:"); Close(); }); y += th + g + App.Dip(2); double sh = App.Dip(38);
        if (bright >= 0) { Slider(10, x, y, w, sh, "\uE706", bright); y += sh + g; } Slider(11, x, y, w - sh - g, sh, Status.Mute || Status.Vol <= 0 ? "\uE74F" : "\uE767", Status.Mute ? 0 : Status.Vol); Draw.Round(Cv, x + w - sh, y, sh, sh, sh / 2, App.Ink, .13 + .08 * An.Get(344, hot == 44 ? 1 : 0, 18)); Mid("\uE7F5", 15, x + w - sh / 2, y + sh / 2, 1); Zone(44, x + w - sh, y, sh, sh, () => Go("audio")); y += sh + g;
        if (hasMedia) {
            double mh = App.Dip(62); Draw.Round(Cv, x, y, w, mh, App.Dip(20), App.Ink, .11); Tx(song, 13, 600, x + App.Dip(16), y + mh / 2 - App.Dip(9), 1, (int)(w - App.Dip(150))); Tx(artist, 12, 400, x + App.Dip(16), y + mh / 2 + App.Dip(10), .7, (int)(w - App.Dip(150)));
            string[] gl = { "\uE892", playing ? "\uE769" : "\uE768", "\uE893" }; for (int i = 0; i < 3; i++) { int k = i; double cx = x + w - App.Dip(108) + i * App.Dip(40); double hm = An.Get(600 + i, hot == 20 + i ? 1 : 0, 18); if (hm > .01) Draw.Round(Cv, cx - App.Dip(17), y + mh / 2 - App.Dip(17), App.Dip(34), App.Dip(34), App.Dip(17), App.Ink, .14 * hm); Mid(gl[i], i == 1 ? 20 : 15, cx, y + mh / 2, 1); Zone(20 + i, cx - App.Dip(19), y, App.Dip(38), mh, () => Job(() => MediaDo(k))); } y += mh + g;
        }
        y += App.Dip(6); Tx("Notifiche", 15, 600, x + App.Dip(4), y + App.Dip(11), 1); var ns = notes; if (ns != null && ns.Count > 0) { var c = Text.Get("Cancella tutto", Text.UI, App.Dip(12), 400); double bw = c.W + App.Dip(20), bh = App.Dip(26); Draw.Round(Cv, x + w - bw, y - App.Dip(2), bw, bh, bh / 2, App.Ink, .11 + .09 * An.Get(630, hot == 30 ? 1 : 0, 18)); Draw.Text(Cv, c, (int)(x + w - bw + App.Dip(10)), (int)(y - App.Dip(2) + (bh - c.H) / 2), App.Ink, .95); Zone(30, x + w - bw, y, bw, bh, ClearAll); } y += App.Dip(32);
        listTop = y; listRel = y - PY; double lh = PY + PH - App.Dip(14) - y; if (lh < App.Dip(30)) return; if (ns == null || ns.Count == 0) { Tx(ns == null ? "Carico\u2026" : denied ? "Accesso alle notifiche non consentito. Clicca per aprire quelle di Windows." : "Nessuna notifica", 13, 400, x + App.Dip(4), y + App.Dip(12), .65, (int)w); if (denied) Zone(31, x, y, w, App.Dip(24), Native); contentH = 0; return; }
        Cv.T = (int)y; Cv.B = Math.Min(Cv.H, (int)(y + lh)); double cy = y - scroll; int id = 100, seq = 0, tick = Environment.TickCount; bool gone = false, moving = false;
        foreach (var n in ns) {
            var tt = Text.Get(n.Title, Text.UI, App.Dip(13), 600, (int)(w - App.Dip(28))); var tb = Text.Get(n.Body, Text.UI, App.Dip(12.5), 400, (int)(w - App.Dip(28)), 8); double h = App.Dip(34) + (tt == null ? 0 : tt.H) + (tb == null ? 0 : tb.H + App.Dip(1)) + App.Dip(8), o = n.Out == 0 ? 0 : App.Motion ? Math.Max(0, Math.Min(1, (tick - n.Out) / 330.0)) : 1; if (n.Out != 0) { if (o >= 1) { gone = true; id += 2; continue; } moving = true; }
            double sl = Math.Min(1, o / .6), inn = An.Get(1000000 + (int)n.Id, 1, 15.0 / (1 + .32 * Math.Min(seq++, 8)), App.Offscreen ? 1 : 0), al = (1 - sl * sl) * Math.Min(1, inn), full = h, co = o < .45 ? 0 : (o - .45) / .55; h = (h + App.Dip(8)) * (1 - co * co * (3 - 2 * co)) - App.Dip(8); double x0 = x, y0 = cy; x += sl * sl * w * .8; cy += (1 - inn) * App.Dip(16); if (co > 0) al = 0;
            if (cy + full > y && cy < y + lh && al > .01) { double keep = h; h = full; var note = n; bool over = hot == id || hot == id + 1; Draw.Round(Cv, x, cy, w, h, App.Dip(18), App.Ink, (.10 + .06 * An.Get(2000000 + (int)n.Id, over ? 1 : 0, 18)) * al); Tx(n.App, 11.5, 600, x + App.Dip(14), cy + App.Dip(17), .7 * al, (int)(w - App.Dip(100))); double top = Math.Max(cy, y), bot = Math.Min(cy + h, y + lh);
                if (over) Mid("\uE711", 11, x + w - App.Dip(18), cy + App.Dip(17), (hot == id + 1 ? 1 : .7) * al); else { var wg = Text.Get(n.When, Text.UI, App.Dip(11.5), 400); if (wg != null) Draw.Text(Cv, wg, (int)(x + w - App.Dip(14) - wg.W), (int)(cy + App.Dip(17) - wg.H / 2), App.Ink, .6 * al); }
                double ty = cy + App.Dip(29); if (tt != null) { Draw.Text(Cv, tt, (int)(x + App.Dip(14)), (int)ty, App.Ink, al); ty += tt.H + App.Dip(1); } if (tb != null) Draw.Text(Cv, tb, (int)(x + App.Dip(14)), (int)ty, App.Ink, .85 * al);
                if (n.Out == 0) Zone(id, x, top, w, bot - top, () => { uint gone1 = note.Id; if (Launch(note.Aumid, () => Job(() => Erase(new List<uint> { gone1 })))) Close(); else Native(); }); // prima si mette in coda la cancellazione: portare davanti l'app puo' chiudere subito il centro
                if (n.Out == 0 && cy + App.Dip(32) > y) Zone(id + 1, x + w - App.Dip(34), Math.Max(top, cy), App.Dip(34), App.Dip(32), () => Remove(note.Id)); h = keep; }
            x = x0; cy = y0 + h + App.Dip(8); id += 2;
        }
        if (gone) { var left = new List<Note>(ns); left.RemoveAll(n => n.Out != 0 && tick - n.Out >= (App.Motion ? 330 : 0)); notes = left; leaving = left.Exists(n => n.Out != 0); again = true; } if (moving) again = true;
        contentH = cy + scroll - y; Cv.T = 0; Cv.B = Cv.H;
    }
    void Native() { var i = new INPUT64[4]; i[0] = K(0x5B, 0); i[1] = K(0x4E, 0); i[2] = K(0x4E, 2); i[3] = K(0x5B, 2); Close(); N.SendInput(4, i, Marshal.SizeOf(typeof(INPUT64))); }
    static INPUT64 K(ushort v, uint f) { return new INPUT64 { type = 1, vk = v, flags = f }; }

    bool again; double listRel; void Fit() { if (page != "") { if (pageWant > 0) Refit((int)Math.Min(App.Dip(720), Math.Max(App.Dip(190), pageWant))); return; } if (notes == null || listRel <= 0) return; int want = (int)(listRel + Math.Max(App.Dip(34), contentH - App.Dip(8)) + App.Dip(16)); Refit(Math.Min(App.Dip(720), Math.Max(App.Dip(300), want))); }
    public override bool Animate(double dt) { bool a = base.Animate(dt); if (Closing) return a; a |= Slide(dt); Fit(); if (again) { again = false; a = Dirty = true; } double max = page != "" ? Math.Max(0, pageWant - Math.Min(App.Dip(720), H - 2 * Pad)) : Math.Max(0, contentH - (PY + PH - App.Dip(14) - listTop)); target = Math.Max(0, Math.Min(max, target)); if (scroll != target) { scroll += (target - scroll) * (1 - Math.Exp(-18 * dt)); if (!App.Motion || Math.Abs(target - scroll) < .4) scroll = target; a = Dirty = true; } return a; }
    int Hit(IntPtr l) { int x = N.Lo(l), y = N.Hi(l); for (int i = hits.Count - 1; i >= 0; i--) { var h = hits[i]; if (x >= h.X && x < h.X + h.W && y >= h.Y && y < h.Y + h.H) return i; } return -1; }
    void Drag(IntPtr l) { foreach (var h in hits) if (h.Id == drag) { float v = (float)Math.Max(0, Math.Min(1, (N.Lo(l) - h.X) / h.W)); if (drag == 10) SetBright(v); else if (drag == 11) Status.SetVol(v); else { int i = drag - 3500; var o = voices; if (o != null && i < o.Count) VoiceVol(o[i], v); } Dirty = true; return; } }

    // Clic, doppio clic e pressione lunga. Dove c'e' una pagina di dettaglio il clic singolo aspetta un attimo, per non spegnere il Wi-Fi a chi fa doppio clic.
    int wheel, downId = -1, downX, downY, lastId = -1, lastAt; bool held, icon; Action later;
    static int Twice { get { return (int)Math.Min(320, N.GetDoubleClickTime()); } }
    static string PageOf(int id) { return id == 1 ? "wifi" : id == 2 ? "blue" : null; }
    static bool Slides(int id) { return id == 10 || id == 11 || id >= 3500 && id < 3600; }
    string Deep { get { return PageOf(downId) ?? (icon && page == "" ? "audio" : null); } }
    void Press(IntPtr l) {
        int i = Hit(l); downId = i < 0 ? -1 : hits[i].Id; downX = N.Lo(l); downY = N.Hi(l); held = false; icon = downId == 11 && downX < hits[i].X + hits[i].H; Dirty = true;
        if (Slides(downId) && !icon) { drag = downId; N.SetCapture(Hwnd); Drag(l); } else if (Deep != null) N.SetTimer(Hwnd, (IntPtr)4, 420, IntPtr.Zero);
    }
    void Lift(IntPtr l) {
        N.KillTimer(Hwnd, (IntPtr)4); int d = downId; string deep = Deep; downId = -1; Dirty = true; if (drag >= 0) { drag = -1; N.ReleaseCapture(); return; } int i = Hit(l); if (held || i < 0 || hits[i].Id != d) return; Action a = icon ? () => Status.ToggleMute() : hits[i].Do;
        if (deep == null) { if (a != null) a(); return; } if (lastId == d && Environment.TickCount - lastAt < Twice) { lastId = -1; later = null; N.KillTimer(Hwnd, (IntPtr)5); Go(deep); return; } lastId = d; lastAt = Environment.TickCount; later = a; N.SetTimer(Hwnd, (IntPtr)5, (uint)Twice, IntPtr.Zero);
    }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        if (Closing && m >= 0x100 && m <= 0x20E) return IntPtr.Zero; if ((m == 0x100 || m == 0x102) && Keys(m, (int)w)) return IntPtr.Zero;
        switch (m) {
            case App.WM_DATA: Dirty = true; return IntPtr.Zero;
            case 0x8016: if (w == IntPtr.Zero) return (IntPtr)Array.IndexOf(Names, page); foreach (var q in hits) if (q.Id == (int)w) return N.Pack((int)(q.X + q.W * (q.Id < 3 ? .5 : .5)), (int)(q.Y + q.H / 2)); return IntPtr.Zero; // diagnostica
            case App.WM_PAGE: if ((int)w >= 0 && (int)w < Names.Length) Go(Names[(int)w]); return IntPtr.Zero;
            case 0x113:
                if (w == (IntPtr)4) { N.KillTimer(Hwnd, w); string p = Deep; if (downId >= 0 && p != null) { held = true; downId = -1; Go(p); } }
                else if (w == (IntPtr)5) { N.KillTimer(Hwnd, w); var a = later; later = null; if (a != null) { a(); Dirty = true; } } else if (drag < 0 && Status.Poll()) Dirty = true; return IntPtr.Zero;
            case 0x200: if (drag >= 0) { Drag(l); return IntPtr.Zero; } if (downId >= 0 && (Math.Abs(N.Lo(l) - downX) > App.Dip(7) || Math.Abs(N.Hi(l) - downY) > App.Dip(7))) { N.KillTimer(Hwnd, (IntPtr)4); if (icon) { drag = downId; N.SetCapture(Hwnd); Drag(l); return IntPtr.Zero; } } { int i = Hit(l), id = i < 0 ? -1 : hits[i].Id; if (id != hot) { hot = id; Dirty = true; } } return IntPtr.Zero;
            case 0x201: if (Outside(m, l)) break; Press(l); return IntPtr.Zero;
            case 0x202: Lift(l); return IntPtr.Zero;
            case 0x205: { int i = Hit(l); if (i >= 0 && page == "wifi" && hits[i].Id >= 1000 && hits[i].Id < 2000 && hits[i].Id % 10 == 0) { int k = (hits[i].Id - 1000) / 10; var n = nets; if (n != null && k < n.Count) Expand(n[k]); } else if (i >= 0 && PageOf(hits[i].Id) != null) Go(PageOf(hits[i].Id)); } return IntPtr.Zero;
            case 0x20A: if (page == "calendario") { wheel += N.Hi(w); int q = wheel / 120; wheel -= q * 120; if (q != 0) { month -= q; Dirty = true; } return IntPtr.Zero; } // il touchpad manda tanti piccoli scatti
                if (hot == 11 && Status.Vol >= 0) { Status.Turn(.04f * N.Hi(w) / 120f); Dirty = true; return IntPtr.Zero; } if (hot == 10 && bright >= 0) { SetBright(bright + .04f * N.Hi(w) / 120f); Dirty = true; return IntPtr.Zero; }
                target -= N.Hi(w) / 120.0 * App.Dip(80); Dirty = true; return IntPtr.Zero;
        }
        return base.On(m, w, l);
    }
    public void Demo() { wifi = 1; blue = 0; hasMedia = true; song = "Canzone di prova"; artist = "Artista"; playing = true; notes = new List<Note> { new Note { Id = 1, App = "Telegram", Title = "Mario", Body = "Ci vediamo alle otto davanti al cinema, porta anche gli altri se riesci.", When = "2 min", Aumid = "" }, new Note { Id = 2, App = "Calendario", Title = "Riunione", Body = "Oggi, 15:00", When = "11:20", Aumid = "" } }; }
}
