using System;
using System.Collections.Generic;
using System.Threading;

// Superficie a 32 bit premoltiplicata, condivisa con GDI.
sealed unsafe class Dib : IDisposable {
    public readonly int W, H; public readonly uint* P; public readonly IntPtr Dc; IntPtr bmp, old;
    public int T, B, L, R; // ritaglio: righe per tutto, colonne solo per il testo
    public int X0, X1; // striscia di colonne da ridisegnare, vale per tutto
    public Dib(int w, int h) {
        W = Math.Max(1, w); H = Math.Max(1, h); B = H; R = X1 = W;
        var b = new BMI { sz = 40, w = W, h = -H, planes = 1, bpp = 32 };
        IntPtr bits; Dc = N.CreateCompatibleDC(IntPtr.Zero); bmp = N.CreateDIBSection(Dc, ref b, 0, out bits, IntPtr.Zero, 0);
        if (bmp == IntPtr.Zero) { N.DeleteDC(Dc); throw new OutOfMemoryException("superficie " + W + "x" + H); }
        old = N.SelectObject(Dc, bmp); P = (uint*)bits;
    }
    public void Clear() { N.GdiFlush(); if (X0 == 0 && X1 == W) N.Zero(P, (IntPtr)((long)W * H * 4)); else for (int y = 0; y < H; y++) N.Zero(P + y * W + X0, (IntPtr)((X1 - X0) * 4L)); }
    public void Dispose() { if (bmp == IntPtr.Zero) return; N.SelectObject(Dc, old); N.DeleteObject(bmp); N.DeleteDC(Dc); bmp = IntPtr.Zero; }
}

struct Tint {
    public int R, G, B, A, Sat, Edge, Sheen; public bool Dark;
    // Il velo si rinforza da solo quando lo sfondo e' chiaro (tema scuro) o scuro (tema chiaro), cosi' il testo resta leggibile.
    public static Tint Make(bool dark, float luma, double weight) {
        double k = dark ? luma : 1 - luma;
        double a = (dark ? 0.20 + 0.42 * k : 0.30 + 0.40 * k) * weight;
        return dark ? new Tint { R = 20, G = 22, B = 28, A = (int)(Math.Min(0.86, a) * 256), Sat = 350, Edge = 256, Sheen = 14, Dark = true }
                    : new Tint { R = 250, G = 251, B = 255, A = (int)(Math.Min(0.86, a) * 256), Sat = 330, Edge = 300, Sheen = 22, Dark = false };
    }
}

// Angolo del vetro: per ogni pixel dice dove "guarda" (rifrazione), quanto e' coperto e quanta luce prende il bordo.
sealed class Shape {
    public int C, Reach; public short[] Dx, Dy; public byte[] A, E1, E2; // Reach: fin dove "guarda" di lato, in pixel
    static readonly Dictionary<long, Shape> cache = new Dictionary<long, Shape>();
    public static Shape Get(double r, double bevel, double depth, double rim, int maxC) {
        long key = ((long)(r * 4) << 40) ^ ((long)(bevel * 4) << 26) ^ ((long)(depth * 4) << 12) ^ maxC;
        Shape s; if (cache.TryGetValue(key, out s)) return s;
        if (cache.Count > 24) cache.Clear();
        s = new Shape(); int c = s.C = Math.Max(2, Math.Min((int)Math.Ceiling(Math.Max(r, bevel)) + 1, maxC));
        s.Dx = new short[c * c]; s.Dy = new short[c * c]; s.A = new byte[c * c]; s.E1 = new byte[c * c]; s.E2 = new byte[c * c];
        for (int y = 0; y < c; y++) for (int x = 0; x < c; x++) {
            double fx = x + .5, fy = y + .5, d, nx, ny;
            if (fx < r && fy < r) { double ax = fx - r, ay = fy - r, len = Math.Sqrt(ax * ax + ay * ay); d = r - len; nx = len > 1e-6 ? ax / len : 0; ny = len > 1e-6 ? ay / len : 0; }
            else if (fx < fy) { d = fx; nx = -1; ny = 0; } else { d = fy; nx = 0; ny = -1; }
            int i = y * c + x; s.A[i] = (byte)(Math.Max(0, Math.Min(1, d + .5)) * 255);
            double t = Math.Max(0.004, Math.Min(1, d / bevel)), k = 0;
            if (t < 1) { // legge di Snell su un bordo convesso, indice del vetro 1,5
                double u = 1 - t, q = Math.Max(1e-6, 1 - u * u * u * u);
                double hgt = Math.Pow(q, .25), slope = depth / bevel * u * u * u * Math.Pow(q, -.75);
                double th = Math.Atan(slope), tt = Math.Asin(Math.Sin(th) / 1.5);
                k = Math.Tan(th - tt) * depth * (hgt + .35);
            }
            s.Reach = Math.Max(s.Reach, (int)Math.Abs(nx * k * 1.07) + 4); s.Dx[i] = (short)Math.Round(-nx * k * 128); s.Dy[i] = (short)Math.Round(-ny * k * 128);
            double e = Math.Max(0, Math.Min(1, 1 - (d - .3) / rim)), v1 = Math.Abs(nx * .5 + ny * .866), v2 = Math.Abs(-nx * .5 + ny * .866), g = (1 - t) * (1 - t);
            s.E1[i] = (byte)(Math.Min(1, e * (.14 + .56 * v1 * v1) + .10 * g * v1) * 255);
            s.E2[i] = (byte)(Math.Min(1, e * (.14 + .40 * v2 * v2) + .07 * g * v2) * 255);
        }
        return cache[key] = s;
    }
}

// Porzione di schermo dietro un pannello: catturata, dimezzata, sfocata.
sealed unsafe class Backdrop {
    public volatile bool Active; public bool Frozen; int lastGrab;
    // I pannelli grandi si aggiornano meno spesso: dietro a un vetro cosi' velato non si nota e costa molto meno.
    public bool Due { get { return rw * rh < 350000 || Environment.TickCount - lastGrab > 75; } }
    public int Age { get { return Environment.TickCount - lastGrab; } }
    public bool Big { get { return rw * rh >= 350000; } } public float Luma = .4f;
    public float Mean; public int Stamp, X, Y, W, H; public uint[] Front = new uint[1];
    public readonly object Lock = new object(); readonly object grab = new object();
    int rx, ry, rw, rh; uint[] back = new uint[1], tmp = new uint[1]; Dib cap; ulong hash; int blur = 2; bool force = true;
    public IntPtr Notify; public const int BLOCK = 16; bool[] moved = new bool[1]; bool shading; // moved: gruppi di colonne cambiate e non ancora ridisegnate
    // Consegna i gruppi cambiati (larghi 2 * BLOCK pixel dello schermo) e riparte da zero. Risponde quanti sono.
    public int Seen(ref bool[] to) { lock (Lock) { if (to == null || to.Length != moved.Length) to = new bool[moved.Length]; int n = 0; for (int i = 0; i < moved.Length; i++) { if (to[i] = moved[i]) n++; moved[i] = false; } return n; } }
    // Il velo segue la luce dello sfondo, ma non insegue le oscillazioni che non si vedono.
    bool Shade() { float df = Math.Abs(Mean - Luma); if (df < (shading ? .004f : .02f)) { shading = false; return false; } shading = true; Luma += (Mean - Luma) * .2f; Stamp++; return true; }

    // La richiesta ha un lucchetto suo: il thread dell'interfaccia non aspetta mai una cattura in corso.
    readonly object req = new object(); int nx, ny, nw, nh, nb = 2;
    public void Region(int x, int y, int w, int h, int blurPx) { lock (req) { nx = x; ny = y; nw = w; nh = h; nb = blurPx; } }
    void Take() { lock (req) { if (nx == rx && ny == ry && nw == rw && nh == rh && nb == blur) return; rx = nx; ry = ny; rw = nw; rh = nh; blur = nb; force = true; } }
    public void Free() { Active = false; lock (grab) { if (cap != null) cap.Dispose(); cap = null; back = tmp = new uint[1]; force = true; } lock (Lock) { Front = new uint[1]; W = H = 0; } }

    public bool Grab() {
        lock (grab) {
            Take(); if (rw < 2 || rh < 2) return false;
            lastGrab = Environment.TickCount; if (cap == null || cap.W != rw || cap.H != rh) { if (cap != null) cap.Dispose(); cap = null; cap = new Dib(rw, rh); force = true; }
            IntPtr scr = N.GetDC(IntPtr.Zero); bool ok = N.BitBlt(cap.Dc, 0, 0, rw, rh, scr, rx, ry, 0x00CC0020); N.GdiFlush(); N.ReleaseDC(IntPtr.Zero, scr);
            if (!ok) return false;
            return Process();
        }
    }
    public void Feed(uint[] img, int iw, int ih) { // solo per le anteprime
        lock (grab) { Take(); cap = new Dib(rw, rh); for (int y = 0; y < rh; y++) for (int x = 0; x < rw; x++) { int sx = rx + x, sy = ry + y; cap.P[y * rw + x] = sx >= 0 && sy >= 0 && sx < iw && sy < ih ? img[sy * iw + sx] : 0; } force = true; Process(); }
    }
    bool Process() {
        int n = rw * rh; ulong h = 1469598103934665603; uint* s = cap.P;
        for (int i = 0; i < n; i += 7) h = (h ^ (s[i] & 0xFFFFFF)) * 1099511628211;
        if (h == hash && !force) return Shade(); hash = h; bool all = force; force = false;
        int w = (rw + 1) / 2, hh = (rh + 1) / 2, m = w * hh;
        if (back.Length != m) back = new uint[m]; if (tmp.Length != m) tmp = new uint[m];
        long lum = 0;
        fixed (uint* o = back) for (int y = 0; y < hh; y++) {
            uint* a = s + (y * 2) * rw, b = s + Math.Min(rh - 1, y * 2 + 1) * rw; uint* d = o + y * w;
            for (int x = 0; x < w; x++) {
                int x0 = x * 2, x1 = Math.Min(rw - 1, x0 + 1); uint p = a[x0], q = a[x1], r = b[x0], t = b[x1];
                uint rb = ((p & 0xFF00FF) + (q & 0xFF00FF) + (r & 0xFF00FF) + (t & 0xFF00FF) + 0x20002) >> 2 & 0xFF00FF;
                uint g = ((p & 0xFF00) + (q & 0xFF00) + (r & 0xFF00) + (t & 0xFF00) + 0x200) >> 2 & 0xFF00;
                d[x] = rb | g; lum += (rb >> 16) * 54 + (g >> 8) * 183 + (rb & 255) * 19;
            }
        }
        if (blur > 0) fixed (uint* p = back, q = tmp) { for (int k = 0; k < 2; k++) { BoxH(p, q, w, hh, blur); BoxV(q, p, w, hh, blur); } }
        float mean = (float)(lum / (double)m / 65280.0);
        if (all || W != w || H != hh) { lock (Lock) { bool first = W == 0; Stamp++; var f = Front; Front = back; back = f; X = rx; Y = ry; W = w; H = hh; Mean = mean; Luma = first ? Mean : Luma * .8f + .2f * Mean; int g = (w + BLOCK - 1) / BLOCK; if (moved.Length != g) moved = new bool[g]; for (int i = 0; i < g; i++) moved[i] = true; } return true; }
        // Uno sfondo animato cambia di continuo ma spesso di un niente: si aggiornano solo le colonne dove la differenza si vede. Il resto si confronta sempre con cio' che e' disegnato, cosi' non resta indietro.
        Mean = mean; bool any = Shade();
        fixed (uint* p = back, q = Front) for (int x = 0; x < w; x += BLOCK) {
            int e = Math.Min(w, x + BLOCK); bool far = false; for (int y = 0; y < hh && !far; y++) { uint* a = p + y * w, b = q + y * w; for (int i = x; i < e; i++) if (Far(a[i], b[i])) { far = true; break; } } if (!far) continue;
            lock (Lock) { if (!any) Stamp++; any = true; moved[x / BLOCK] = true; for (int y = 0; y < hh; y++) for (int i = x; i < e; i++) q[y * w + i] = p[y * w + i]; }
        }
        return any;
    }
    static bool Far(uint a, uint b) { if (a == b) return false; int r = (int)(a >> 16 & 255) - (int)(b >> 16 & 255), g = (int)(a >> 8 & 255) - (int)(b >> 8 & 255), l = (int)(a & 255) - (int)(b & 255); return r > 2 || r < -2 || g > 2 || g < -2 || l > 2 || l < -2; }
    static void BoxH(uint* s, uint* d, int w, int h, int r) {
        uint n = (uint)(2 * r + 1), mul = 65536 / n;
        for (int y = 0; y < h; y++, s += w, d += w) {
            uint R = 0, G = 0, B = 0; for (int k = -r; k <= r; k++) { uint p = s[Math.Max(0, Math.Min(w - 1, k))]; R += p >> 16 & 255; G += p >> 8 & 255; B += p & 255; }
            for (int x = 0; x < w; x++) {
                d[x] = (R * mul >> 16) << 16 | (G * mul >> 16) << 8 | B * mul >> 16;
                uint a = s[Math.Min(w - 1, x + r + 1)], z = s[Math.Max(0, x - r)];
                R += (a >> 16 & 255) - (z >> 16 & 255); G += (a >> 8 & 255) - (z >> 8 & 255); B += (a & 255) - (z & 255);
            }
        }
    }
    static void BoxV(uint* s, uint* d, int w, int h, int r) {
        uint n = (uint)(2 * r + 1), mul = 65536 / n;
        for (int x = 0; x < w; x++) {
            uint R = 0, G = 0, B = 0; for (int k = -r; k <= r; k++) { uint p = s[Math.Max(0, Math.Min(h - 1, k)) * w + x]; R += p >> 16 & 255; G += p >> 8 & 255; B += p & 255; }
            for (int y = 0; y < h; y++) {
                d[y * w + x] = (R * mul >> 16) << 16 | (G * mul >> 16) << 8 | B * mul >> 16;
                uint a = s[Math.Min(h - 1, y + r + 1) * w + x], z = s[Math.Max(0, y - r) * w + x];
                R += (a >> 16 & 255) - (z >> 16 & 255); G += (a >> 8 & 255) - (z >> 8 & 255); B += (a & 255) - (z & 255);
            }
        }
    }
}

// Un solo thread guarda lo schermo. Rallenta quando dietro il vetro non si muove nulla e si ferma quando non c'e' vetro visibile.
static class Capturer {
    static readonly List<Backdrop> list = new List<Backdrop>(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static Thread th;
    public static volatile bool OnBattery;
    // Fotografare lo schermo puo' far saltare un fotogramma: durante le animazioni si aspetta (ma non oltre 1,2 secondi).
    static volatile int hold; public static void Hold(int ms) { int t = Environment.TickCount + ms; if (t - hold > 0) hold = t; }
    public static void Add(Backdrop b) { lock (list) list.Add(b); if (th == null) { th = new Thread(Loop, 128 * 1024) { IsBackground = true }; th.Start(); } wake.Set(); }
    public static void Remove(Backdrop b) { lock (list) list.Remove(b); }
    public static void Wake() { wake.Set(); }
    static void Loop() {
        int idle = 0, since = Environment.TickCount; var now = new List<Backdrop>();
        while (true) {
            now.Clear(); lock (list) foreach (var b in list) if (b.Active && !b.Frozen) now.Add(b);
            if (now.Count == 0) { idle = 0; wake.WaitOne(); since = Environment.TickCount; continue; }
            bool moved = false, held = hold - Environment.TickCount > 0; if (held && !now.Exists(b => b.Age > 1200)) { wake.WaitOne(30); continue; }
            foreach (var b in now) { try { if (b.Active && b.Due && (!held || b.Age > 1200) && b.Grab()) { moved = true; N.PostMessageW(b.Notify, App.WM_BACKDROP, IntPtr.Zero, IntPtr.Zero); } } catch (Exception e) { Log.Write(e); b.Active = false; } }
            idle = moved ? 0 : idle + 1; int t = Environment.TickCount; if (idle > 20) since = t;
            bool steady = OnBattery && t - since > 2500; // a batteria, dietro c'e' un movimento che non smette (di solito uno sfondo animato): si guarda meno spesso
            if (wake.WaitOne(idle > 400 ? 700 : idle > 40 ? (OnBattery ? 260 : 140) : steady ? 80 : OnBattery ? 34 : 16)) { idle = 0; since = Environment.TickCount; }
        }
    }
}

static unsafe class Draw {
    static uint Bil(uint* p, int w, int h, int u, int v) {
        if (u < 0) u = 0; if (v < 0) v = 0; int mx = (w - 1) << 8, my = (h - 1) << 8; if (u > mx) u = mx; if (v > my) v = my;
        int x = u >> 8, y = v >> 8; uint fx = (uint)(u & 255), fy = (uint)(v & 255); uint* a = p + y * w + x; uint* b = y + 1 < h ? a + w : a; int s = x + 1 < w ? 1 : 0;
        uint w3 = fx * fy >> 8, w1 = fx - w3, w2 = fy - w3, w0 = 256 - fx - fy + w3;
        return ((a[0] & 0xFF00FF) * w0 + (a[s] & 0xFF00FF) * w1 + (b[0] & 0xFF00FF) * w2 + (b[s] & 0xFF00FF) * w3) >> 8 & 0xFF00FF
             | ((a[0] & 0xFF00) * w0 + (a[s] & 0xFF00) * w1 + (b[0] & 0xFF00) * w2 + (b[s] & 0xFF00) * w3) >> 8 & 0xFF00;
    }

    public static void Glass(Dib cv, int px, int py, int w, int h, Shape s, Backdrop bd, int ox, int oy, Tint t, double opacity) {
        if (w < 4 || h < 4) return; int op = (int)(opacity * 256); if (op <= 0) return; int C = s.C;
        lock (bd.Lock) {
            bool has = bd.W > 1 && bd.Front.Length >= bd.W * bd.H; int bw = bd.W, bh = bd.H;
            var front = bd.Front; int x0 = Math.Max(0, cv.X0 - px), x1 = Math.Min(w, cv.X1 - px); if (x1 <= x0) return; Par.Rows(Math.Max(0, -py), Math.Min(h, cv.H - py), (long)(x1 - x0) * h, (ya, yb) => { fixed (uint* src = front) fixed (short* DX = s.Dx, DY = s.Dy) fixed (byte* AA = s.A, E1 = s.E1, E2 = s.E2) {
                for (int y = ya; y < yb; y++) {
                    int yy = h - 1 - y; bool fy = y > yy; int ty = Math.Min(fy ? yy : y, C - 1), row = ty * C; uint* d = cv.P + (py + y) * cv.W + px;
                    int sheen = t.Sheen * Math.Max(0, h - 2 * y) / h, bv = (oy + y - bd.Y) * 128 - 64;
                    for (int x = x0; x < x1; x++) {
                        int xx = w - 1 - x; bool fx = x > xx; int i = row + Math.Min(fx ? xx : x, C - 1); int a = AA[i]; if (a == 0) continue;
                        int dx = DX[i], dy = DY[i]; if (fx) dx = -dx; if (fy) dy = -dy; int r, g, b;
                        if (has) {
                            int u = (ox + x - bd.X) * 128 - 64; uint c = Bil(src, bw, bh, u + dx, bv + dy); g = (int)(c >> 8 & 255);
                            if (dx > 160 || dx < -160 || dy > 160 || dy < -160) { // lieve dispersione dei colori sul bordo
                                r = (int)(Bil(src, bw, bh, u + dx - (dx >> 4), bv + dy - (dy >> 4)) >> 16 & 255); b = (int)(Bil(src, bw, bh, u + dx + (dx >> 4), bv + dy + (dy >> 4)) & 255);
                            } else { r = (int)(c >> 16 & 255); b = (int)(c & 255); }
                            int l = (r * 54 + g * 183 + b * 19) >> 8; r = l + ((r - l) * t.Sat >> 8); g = l + ((g - l) * t.Sat >> 8); b = l + ((b - l) * t.Sat >> 8);
                            r += (t.R - r) * t.A >> 8; g += (t.G - g) * t.A >> 8; b += (t.B - b) * t.A >> 8;
                        } else { r = t.R; g = t.G; b = t.B; }
                        int e = ((fx == fy ? E1[i] : E2[i]) * t.Edge >> 8) + sheen; if (e > 255) e = 255;
                        r += (255 - r) * e >> 8; g += (255 - g) * e >> 8; b += (255 - b) * e >> 8;
                        if (r < 0) r = 0; else if (r > 255) r = 255; if (g < 0) g = 0; else if (g > 255) g = 255; if (b < 0) b = 0; else if (b > 255) b = 255;
                        Put(d + x, r, g, b, a * op >> 8);
                    }
                }
            } });
        }
    }
    static void Put(uint* d, int r, int g, int b, int a) {
        if (a >= 255) { *d = 0xFF000000 | (uint)r << 16 | (uint)g << 8 | (uint)b; return; }
        uint k = (uint)(256 - a - (a >> 7)), o = *d; uint ag = ((o >> 8) & 0xFF00FF) * k & 0xFF00FF00, rb = ((o & 0xFF00FF) * k >> 8) & 0xFF00FF;
        *d = (ag | rb) + ((uint)a << 24 | (uint)(r * a / 255) << 16 | (uint)(g * a / 255) << 8 | (uint)(b * a / 255));
    }

    // Ombra morbida sotto un pannello arrotondato.
    public static void Shadow(Dib cv, int px, int py, int w, int h, double r, int spread, int drop, double alpha) {
        var fall = new byte[spread * 4 + 1]; for (int i = 0; i < fall.Length; i++) { double q = 1 - i / (double)(fall.Length - 1); fall[i] = (byte)(255 * alpha * q * q * q); }
        int top = py + drop; r = Math.Min(r, Math.Min(w, h) / 2.0);
        for (int y = Math.Max(0, top - spread); y < Math.Min(cv.H, top + h + spread); y++) {
            double cy = y + .5 < top + r ? top + r - y - .5 : y + .5 > top + h - r ? y + .5 - (top + h - r) : 0; uint* d = cv.P + y * cv.W;
            for (int x = Math.Max(cv.X0, px - spread), xe = Math.Min(cv.X1, px + w + spread); x < xe; x++) {
                double cx = x + .5 < px + r ? px + r - x - .5 : x + .5 > px + w - r ? x + .5 - (px + w - r) : 0, ds;
                if (cx == 0) { ds = cy - r; if (cy == 0) { x = Math.Max(x, (int)(px + w - r) - 1); continue; } } else ds = cy == 0 ? cx - r : Math.Sqrt(cx * cx + cy * cy) - r;
                int k = ds <= 0 ? 0 : (int)(ds * 4), a = k < fall.Length ? fall[k] : 0;
                if (cx == 0) { int e = Math.Min(xe, (int)Math.Floor(px + w - r - .5) + 1); if (e > x) { if (a > 0) Fill(d + x, e - x, 0, 0, 0, a); x = e - 1; continue; } } // tratto dritto: tutto uguale
                if (a > 0) Put(d + x, 0, 0, 0, a);
            }
        }
    }

    public static void Round(Dib cv, double px, double py, double w, double h, double r, uint rgb, double alpha) {
        if (alpha <= 0 || w <= 0 || h <= 0) return; r = Math.Min(r, Math.Min(w, h) / 2); int R = (int)(rgb >> 16 & 255), G = (int)(rgb >> 8 & 255), B = (int)(rgb & 255); int A = (int)(Math.Min(1, alpha) * 255);
        int y1 = Math.Min(cv.B, (int)Math.Ceiling(py + h)), x1 = Math.Min(cv.X1, (int)Math.Ceiling(px + w));
        for (int y = Math.Max(cv.T, (int)Math.Floor(py)); y < y1; y++) {
            double fy = y + .5 - py, cy = fy < r ? r - fy : fy > h - r ? fy - (h - r) : 0; uint* d = cv.P + y * cv.W;
            int xs = Math.Max(cv.X0, (int)Math.Floor(px)), a0 = x1, a1 = x1; // tratto pieno della riga
            if (fy >= .5 && h - fy >= .5) { double inset = cy == 0 ? .5 : r - .5 > cy ? r - Math.Sqrt((r - .5) * (r - .5) - cy * cy) : w; a0 = Math.Max(xs, Math.Min(x1, (int)Math.Ceiling(px + inset + .5))); a1 = Math.Max(a0, Math.Min(x1, (int)Math.Floor(px + w - inset - .5))); }
            for (int x = xs; x < x1; x++) {
                if (x == a0 && a1 > a0) { Fill(d + a0, a1 - a0, R, G, B, A); x = a1 - 1; continue; }
                double fx = x + .5 - px, cx = fx < r ? r - fx : fx > w - r ? fx - (w - r) : 0, c;
                if (cx == 0 || cy == 0) c = Math.Min(1, Math.Min(Math.Min(fx, w - fx), Math.Min(fy, h - fy)) + .5); else c = Math.Min(1, r - Math.Sqrt(cx * cx + cy * cy) + .5);
                if (c > 0) Put(d + x, R, G, B, (int)(A * c));
            }
        }
    }
    static void Fill(uint* d, int n, int r, int g, int b, int a) {
        uint src = (uint)a << 24 | (uint)(r * a / 255) << 16 | (uint)(g * a / 255) << 8 | (uint)(b * a / 255); if (a >= 255) { for (int i = 0; i < n; i++) d[i] = src; return; }
        uint k = (uint)(256 - a - (a >> 7)); for (int i = 0; i < n; i++) { uint o = d[i]; d[i] = ((((o >> 8) & 0xFF00FF) * k & 0xFF00FF00) | (((o & 0xFF00FF) * k >> 8) & 0xFF00FF)) + src; }
    }

    public static void Split(Dib cv, double px, double py, double w, double h, double r, double at, uint c1, double a1, uint c2, double a2) {
        r = Math.Min(r, h / 2); for (int y = Math.Max(cv.T, (int)Math.Floor(py)); y < Math.Min(cv.B, (int)Math.Ceiling(py + h)); y++) for (int x = Math.Max(cv.X0, (int)Math.Floor(px)); x < Math.Min(cv.X1, (int)Math.Ceiling(px + w)); x++) {
            int hit = 0, left = 0; for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) { double fx = x + (i + .5) / 4 - px, fy = y + (j + .5) / 4 - py; if (fx < 0 || fy < 0 || fx > w || fy > h) continue; double cx = Math.Max(r, Math.Min(w - r, fx)), cy = Math.Max(r, Math.Min(h - r, fy)), dx = fx - cx, dy = fy - cy; if (dx * dx + dy * dy > r * r) continue; hit++; if (fx < at) left++; }
            if (left > 0) Put(cv.P + y * cv.W + x, (int)(c1 >> 16 & 255), (int)(c1 >> 8 & 255), (int)(c1 & 255), (int)(255 * a1 * left / 16)); if (hit > left) Put(cv.P + y * cv.W + x, (int)(c2 >> 16 & 255), (int)(c2 >> 8 & 255), (int)(c2 & 255), (int)(255 * a2 * (hit - left) / 16));
        }
    }
    public static void Text(Dib cv, Glyph g, int px, int py, uint rgb, double alpha) {
        if (g == null || alpha <= 0) return; int R = (int)(rgb >> 16 & 255), G = (int)(rgb >> 8 & 255), B = (int)(rgb & 255), A = (int)(Math.Min(1, alpha) * 256);
        for (int y = Math.Max(0, cv.T - py); y < g.H && py + y < cv.B; y++) { uint* d = cv.P + (py + y) * cv.W; int o = y * g.W; for (int x = Math.Max(0, Math.Max(cv.L, cv.X0) - px), xe = Math.Min(g.W, Math.Min(cv.R, cv.X1) - px); x < xe; x++) { int a = g.A[o + x]; if (a != 0) Put(d + px + x, R, G, B, a * A >> 8); } }
    }

    // Immagine quadrata premoltiplicata, con ridimensionamento e luminosita'.
    public static void Image(Dib cv, Img im, double px, double py, double size, double alpha, double dim) {
        if (im == null || size < 1 || alpha <= 0) return; uint[] src = im.P; int S = im.S;
        if (im.Small != null && Math.Abs(size - im.SmallS) < .6) { src = im.Small; S = im.SmallS; size = S; px = Math.Round(px); py = Math.Round(py); }
        if (Math.Abs(size - S) < .02) { Copy(cv, src, S, (int)Math.Round(px), (int)Math.Round(py), (uint)(Math.Min(1, alpha) * 256), (uint)(dim * 256)); return; }
        int A = (int)(Math.Min(1, alpha) * 256), D = (int)(dim * 256); double st = S / size; int step = (int)(st * 256);
        int y0 = (int)Math.Floor(py), x0 = (int)Math.Floor(px), n = (int)Math.Ceiling(size) + 1;
        fixed (uint* p = src) for (int y = Math.Max(cv.T, y0); y < Math.Min(cv.B, y0 + n); y++) {
            int v = (int)(((y + .5 - py) * st - .5) * 256); if (v < -200 || v > (S << 8) - 56) continue; uint* d = cv.P + y * cv.W;
            for (int x = Math.Max(cv.X0, x0); x < Math.Min(cv.X1, x0 + n); x++) {
                int u = (int)(((x + .5 - px) * st - .5) * 256); if (u < -200 || u > (S << 8) - 56) continue;
                uint c = Bil4(p, S, u, v); uint a = c >> 24; if (a == 0) continue;
                uint r = (c >> 16 & 255), g = (c >> 8 & 255), b = c & 255;
                if (D != 256) { r = (uint)(r * D >> 8); g = (uint)(g * D >> 8); b = (uint)(b * D >> 8); }
                if (A < 256) { a = (uint)(a * A >> 8); r = (uint)(r * A >> 8); g = (uint)(g * A >> 8); b = (uint)(b * A >> 8); }
                uint k = 256 - a - (a >> 7), o = d[x];
                d[x] = ((((o >> 8) & 0xFF00FF) * k & 0xFF00FF00) | (((o & 0xFF00FF) * k >> 8) & 0xFF00FF)) + (a << 24 | r << 16 | g << 8 | b);
            }
        }
    }
    static void Copy(Dib cv, uint[] src, int S, int px, int py, uint A, uint D) {
        fixed (uint* p = src) for (int y = Math.Max(0, cv.T - py); y < S && py + y < cv.B; y++) {
            uint* s = p + y * S; uint* d = cv.P + (py + y) * cv.W + px; int x1 = Math.Min(S, cv.X1 - px);
            for (int x = Math.Max(0, cv.X0 - px); x < x1; x++) {
                uint c = s[x], a = c >> 24; if (a == 0) continue; if (D != 256) c = c & 0xFF000000 | ((c & 0xFF00FF) * D >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF) * D >> 8) << 8; if (A < 256) { c = ((c & 0xFF00FF) * A >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF00FF) * A & 0xFF00FF00); a = c >> 24; }
                if (a == 255) { d[x] = c; continue; } uint k = 256 - a - (a >> 7), o = d[x]; d[x] = ((((o >> 8) & 0xFF00FF) * k & 0xFF00FF00) | (((o & 0xFF00FF) * k >> 8) & 0xFF00FF)) + c;
            }
        }
    }
    static uint Bil4(uint* p, int S, int u, int v) {
        int m = (S - 1) << 8; if (u < 0) u = 0; if (v < 0) v = 0; if (u > m) u = m; if (v > m) v = m;
        int x = u >> 8, y = v >> 8; uint fx = (uint)(u & 255), fy = (uint)(v & 255); uint* a = p + y * S + x; uint* b = y + 1 < S ? a + S : a; int s = x + 1 < S ? 1 : 0;
        uint w3 = fx * fy >> 8, w1 = fx - w3, w2 = fy - w3, w0 = 256 - fx - fy + w3;
        uint rb = ((a[0] & 0xFF00FF) * w0 + (a[s] & 0xFF00FF) * w1 + (b[0] & 0xFF00FF) * w2 + (b[s] & 0xFF00FF) * w3) >> 8 & 0xFF00FF;
        uint ag = ((a[0] >> 8 & 0xFF00FF) * w0 + (a[s] >> 8 & 0xFF00FF) * w1 + (b[0] >> 8 & 0xFF00FF) * w2 + (b[s] >> 8 & 0xFF00FF) * w3) & 0xFF00FF00;
        return rb | ag;
    }
}

sealed class Glyph { public int W, H; public byte[] A; }

static unsafe class Text {
    public const string UI = "Segoe UI Variable Text", ICON = "Segoe Fluent Icons";
    static readonly Dictionary<string, IntPtr> fonts = new Dictionary<string, IntPtr>(); static readonly Dictionary<string, Glyph> cache = new Dictionary<string, Glyph>();
    static Dib pad; public static int Max = 160;
    static readonly byte[] curve = Curve(); static byte[] Curve() { var c = new byte[256]; for (int i = 0; i < 256; i++) c[i] = (byte)Math.Round(255 * Math.Pow(i / 255.0, .86)); return c; } // i tratti sottili restano ben leggibili
    static IntPtr Font(string face, int px, int wt) { string k = face + px + "/" + wt; IntPtr f; if (!fonts.TryGetValue(k, out f)) fonts[k] = f = N.CreateFontW(-px, 0, 0, 0, wt, 0, 0, 0, 1, 0, 0, 4, 0, face); return f; }
    public static void Reset() { cache.Clear(); foreach (var f in fonts.Values) N.DeleteObject(f); fonts.Clear(); if (pad != null) pad.Dispose(); pad = null; }

    // Dove finisce ogni carattere, con la stessa precisione con cui poi viene disegnato.
    public static int[] Widths(string s, string face, int px, int wt) { int q = px > 30 ? 2 : 4, fit; if (pad == null) pad = new Dib(8, 8); IntPtr old = N.SelectObject(pad.Dc, Font(face, px * q, wt)); var d = new int[s.Length]; SIZE z; N.GetTextExtentExPointW(pad.Dc, s, s.Length, 0x7FFFFFF, out fit, d, out z); N.SelectObject(pad.Dc, old); for (int i = 0; i < d.Length; i++) d[i] = (d[i] + q / 2) / q; return d; }
    // maxW > 0 tronca con i puntini; lines > 1 va a capo.
    public static Glyph Get(string s, string face, int px, int wt, int maxW = 0, int lines = 1, bool rtl = false) {
        if (string.IsNullOrEmpty(s)) return null; string k = face + px + "/" + wt + "/" + maxW + "/" + lines + (rtl ? "r|" : "|") + s; Glyph g; if (cache.TryGetValue(k, out g)) return g;
        if (cache.Count > Max) cache.Clear();
        uint fmt = 0x800 | (lines > 1 ? 0x10u | 0x2000 : 0x20u) | (maxW > 0 ? 0x8000u : 0) | (rtl ? 0x20000u : 0); // NOPREFIX, WORDBREAK|EDITCONTROL o SINGLELINE, END_ELLIPSIS
        // GDI alle misure piccole lascia i bordi a scaletta: si disegna 4 volte piu' grande (3 per i testi lunghi) e si fa la media.
        int q = lines > 1 ? 3 : px > 30 ? 2 : 4; if (pad == null) pad = new Dib(8, 8); IntPtr f = Font(face, px * q, wt), old = N.SelectObject(pad.Dc, f);
        var r = new RECT { r = maxW > 0 ? maxW * q : 16000, b = 8000 }; N.DrawTextW(pad.Dc, s, s.Length, ref r, fmt | 0x400); N.SelectObject(pad.Dc, old);
        int tw = (r.r + q - 1) / q, th = (r.b + q - 1) / q, w = Math.Max(1, maxW > 0 ? Math.Min(maxW, tw) : tw) + 2, lh = (int)Math.Ceiling(px * 1.34), h = Math.Max(1, lines > 1 ? Math.Min(th, lh * lines + 1) : th), W = w * q, H = h * q;
        if (pad.W < W || pad.H < H) { int nw = Math.Max(pad.W, W), nh = Math.Max(pad.H, H); pad.Dispose(); pad = null; pad = new Dib(nw, nh); }
        N.GdiFlush(); N.Zero(pad.P, (IntPtr)((long)pad.W * H * 4)); old = N.SelectObject(pad.Dc, f); N.SetBkMode(pad.Dc, 1); N.SetTextColor(pad.Dc, 0xFFFFFF);
        r = new RECT { r = W, b = H }; N.DrawTextW(pad.Dc, s, s.Length, ref r, fmt); N.GdiFlush(); N.SelectObject(pad.Dc, old); g = new Glyph { W = w, H = h, A = new byte[w * h] }; int n = q * q;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int t = 0; for (int j = 0; j < q; j++) { uint* p = pad.P + (y * q + j) * pad.W + x * q; for (int i = 0; i < q; i++) t += (int)(p[i] >> 8 & 255); } g.A[y * w + x] = curve[t / n]; }
        if ((long)pad.W * pad.H > 600000) { pad.Dispose(); pad = null; }
        return cache[k] = g;
    }
}
