using System;
using System.Collections.Generic;
using System.Threading;

// Molla smorzata. k = rigidezza, z = smorzamento (1 = arriva senza rimbalzare).
struct Spring {
    public double X, V, To;
    public bool Step(double dt, double k, double z, double eps = .001) {
        if (X == To && V == 0) return false; if (!App.Motion) { X = To; V = 0; return true; }
        int n = Math.Max(1, (int)Math.Ceiling(dt / .004)); double h = dt / n, c = 2 * z * Math.Sqrt(k); for (int i = 0; i < n; i++) { V += (k * (To - X) - c * V) * h; X += V * h; }
        if (Math.Abs(To - X) < eps && Math.Abs(V) < eps * 25) { X = To; V = 0; } return true;
    }
    public void Snap(double v) { X = To = v; V = 0; }
}

// Valori che scivolano verso un obiettivo dichiarato mentre si disegna (evidenziazioni, colori, posizioni).
sealed class Anims {
    sealed class A { public double X, To, R; } readonly Dictionary<int, A> d = new Dictionary<int, A>(); public bool Busy;
    public double Get(int key, double to, double rate = 16, double from = double.NaN) { A a; if (!d.TryGetValue(key, out a)) d[key] = a = new A { X = double.IsNaN(from) ? to : from }; a.To = to; a.R = rate; if (!App.Motion || App.Offscreen) a.X = to; if (a.X != to) Busy = true; return a.X; }
    public double Peek(int key) { A a; return d.TryGetValue(key, out a) ? a.X : 0; }
    public void Set(int key, double v) { A a; if (!d.TryGetValue(key, out a)) d[key] = a = new A(); a.X = a.To = v; }
    public bool Step(double dt) { Busy = false; foreach (var a in d.Values) { if (a.X == a.To) continue; a.X += (a.To - a.X) * (1 - Math.Exp(-a.R * dt)); if (Math.Abs(a.To - a.X) < .004) a.X = a.To; Busy = true; } if (!Busy && d.Count > 500) d.Clear(); return Busy; }
}

// Divide le righe di un disegno grande tra piu' core; quelli piccoli restano su uno solo.
static class Par {
    static readonly int T = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
    public static void Rows(int a, int b, long pixels, Action<int, int> f) {
        int n = pixels < 110000 ? 1 : T; if (n < 2 || b - a < n * 4) { if (b > a) f(a, b); return; }
        Exception err = null; using (var done = new CountdownEvent(n - 1)) {
            int len = (b - a + n - 1) / n; for (int i = 1; i < n; i++) { int s = Math.Min(b, a + i * len), e = Math.Min(b, s + len); ThreadPool.QueueUserWorkItem(o => { try { if (e > s) f(s, e); } catch (Exception x) { err = x; } finally { done.Signal(); } }); }
            try { f(a, a + len); } finally { done.Wait(); }
        }
        if (err != null) throw err;
    }
}

static unsafe class Fx {
    static uint Mul(uint c, uint a) { return ((c & 0xFF00FF) * a >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF00FF) * a & 0xFF00FF00); }
    // Ricopia un livello ingrandito o rimpicciolito: il punto (sx,sy) dell'originale finisce in (dx,dy). over = sopra a cio' che c'e' gia'.
    public static void Layer(Dib dst, Dib src, double z, double sx, double sy, double dx, double dy, double alpha, int top, int bottom, bool over) {
        if (z <= .01 || alpha <= 0) return; uint al = (uint)(Math.Min(1, alpha) * 256); int w = src.W, h = src.H; double inv = 1 / z;
        int y0 = Math.Max(Math.Max(0, top), (int)Math.Floor(dy - sy * z)), y1 = Math.Min(Math.Min(dst.H, bottom), (int)Math.Ceiling(dy + (h - sy) * z)), x0 = Math.Max(dst.L, (int)Math.Floor(dx - sx * z)), x1 = Math.Min(dst.R, (int)Math.Ceiling(dx + (w - sx) * z)); if (x1 <= x0 || y1 <= y0) return;
        Par.Rows(y0, y1, (long)(y1 - y0) * (x1 - x0), (a, b) => {
            int step = (int)(inv * 65536), mx = (w - 1) << 8, my = (h - 1) << 8;
            for (int y = a; y < b; y++) {
                int v = (int)((sy + (y + .5 - dy) * inv - .5) * 256); if (v < 0) v = 0; if (v > my) v = my; int yy = v >> 8; uint fy = (uint)(v & 255); uint* p = src.P + yy * w; uint* q = yy + 1 < h ? p + w : p; uint* o = dst.P + y * dst.W; long uu = (long)((sx + (x0 + .5 - dx) * inv - .5) * 65536);
                for (int x = x0; x < x1; x++, uu += step) {
                    int u = (int)(uu >> 8); if (u < 0) u = 0; if (u > mx) u = mx; int xx = u >> 8; int s = xx + 1 < w ? 1 : 0; uint c0 = p[xx], c1 = p[xx + s], c2 = q[xx], c3 = q[xx + s]; if ((c0 | c1 | c2 | c3) == 0) continue; uint c;
                    if (c0 == c1 && c0 == c2 && c0 == c3) c = c0; else { uint fx = (uint)(u & 255), w3 = fx * fy >> 8, w1 = fx - w3, w2 = fy - w3, w0 = 256 - fx - fy + w3; c = (((c0 & 0xFF00FF) * w0 + (c1 & 0xFF00FF) * w1 + (c2 & 0xFF00FF) * w2 + (c3 & 0xFF00FF) * w3) >> 8 & 0xFF00FF) | (((c0 >> 8 & 0xFF00FF) * w0 + (c1 >> 8 & 0xFF00FF) * w1 + (c2 >> 8 & 0xFF00FF) * w2 + (c3 >> 8 & 0xFF00FF) * w3) & 0xFF00FF00); }
                    if (al < 256) c = Mul(c, al); if (!over) { o[x] = c; continue; } uint ca = c >> 24; if (ca == 0) continue; o[x] = ca == 255 ? c : Mul(o[x], 256 - ca - (ca >> 7)) + c;
                }
            }
        });
    }
}
