using System;
using System.Runtime.InteropServices;

sealed class Img { public int S; public uint[] P; public int SmallS; public uint[] Small; }

// Icone delle app portate alla forma Apple: quadrato dai bordi continui, stessa dimensione per tutte.
static unsafe class Icons {
    static byte[] mask; static int maskS;
    static Guid iidItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    public static IShellItem Item(string parse) { IShellItem i; return N.SHCreateItemFromParsingName(parse, IntPtr.Zero, ref iidItem, out i) == 0 ? i : null; }
    public static string Name(IShellItem i, uint kind) { IntPtr p; if (i == null || i.GetDisplayName(kind, out p) != 0) return null; string s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); return s; }

    public static Img App(string parse, int size, int small, bool dark) { var i = Item(parse); if (i == null) return null; try { return App(i, size, small, dark); } finally { Marshal.ReleaseComObject(i); } }
    public static Img App(IShellItem item, int size, int small, bool dark) {
        var f = item as IShellItemImageFactory; if (f == null) return null; IntPtr bmp; int w, h;
        if (f.GetImage(new SIZE(size, size), 4 | 1, out bmp) != 0 || bmp == IntPtr.Zero) return null; // ICONONLY | BIGGERSIZEOK
        uint[] raw = Read(bmp, out w, out h); N.DeleteObject(bmp); if (raw == null) return null;
        if (size > 48 && Framed(raw, w, h) && f.GetImage(new SIZE(48, 48), 4, out bmp) == 0 && bmp != IntPtr.Zero) { int w2, h2; var small48 = Read(bmp, out w2, out h2); N.DeleteObject(bmp); if (small48 != null) { raw = small48; w = w2; h = h2; } }
        return Finish(Plate(raw, w, h, size, dark), size, small);
    }
    // Se l'app non ha un'icona grande, Windows ne mette una piccola dentro una cornice: in quel caso si usa quella piccola.
    static bool Framed(uint[] p, int w, int h) {
        int l = w, r = -1; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { uint k = p[y * w + x] >> 24; if (k == 0) continue; if (x < l) l = x; if (x > r) r = x; }
        if (r < l) return false; int m = h / 2; int gap = 0; for (int x = l + Math.Max(2, w / 24); x < w / 2; x++) { if (p[m * w + x] >> 24 < 8) gap++; else break; } int edge = 0; for (int x = l; x < l + Math.Max(2, w / 24) && x < w; x++) if (p[m * w + x] >> 24 > 8) edge++; return gap > w / 10 && edge > 0;
    }
    static Img Finish(uint[] p, int size, int small) { var m = new Img { S = size, P = p }; if (small > 0 && small < size) { m.SmallS = small; m.Small = Resample(p, size, size, 0, 0, size, size, small, small); } return m; }

    public static uint[] Read(IntPtr bmp, out int w, out int h) {
        BITMAP b; w = h = 0; if (N.GetObjectW(bmp, Marshal.SizeOf(typeof(BITMAP)), out b) == 0 || b.w <= 0 || b.h == 0) return null; w = b.w; h = Math.Abs(b.h);
        var bi = new BMI { sz = 40, w = w, h = -h, planes = 1, bpp = 32 }; var px = new uint[w * h]; IntPtr dc = N.CreateCompatibleDC(IntPtr.Zero);
        int ok = N.GetDIBits(dc, bmp, 0, (uint)h, px, ref bi, 0); N.DeleteDC(dc); if (ok == 0) return null;
        bool any = false, pre = true; for (int i = 0; i < px.Length; i++) { uint c = px[i], a = c >> 24; if (a != 0) any = true; if ((c >> 16 & 255) > a || (c >> 8 & 255) > a || (c & 255) > a) pre = false; }
        if (!any) for (int i = 0; i < px.Length; i++) px[i] |= 0xFF000000;
        else if (!pre) for (int i = 0; i < px.Length; i++) { uint c = px[i], a = c >> 24; px[i] = a << 24 | (c >> 16 & 255) * a / 255 << 16 | (c >> 8 & 255) * a / 255 << 8 | (c & 255) * a / 255; }
        return px;
    }

    public static uint[] Resample(uint[] s, int sw, int sh, double sx, double sy, double cw, double ch, int dw, int dh) { // media sull'area
        var d = new uint[dw * dh]; double kx = cw / dw, ky = ch / dh;
        for (int y = 0; y < dh; y++) for (int x = 0; x < dw; x++) {
            double y0 = sy + y * ky, y1 = y0 + ky, x0 = sx + x * kx, x1 = x0 + kx, A = 0, R = 0, G = 0, B = 0, T = 0;
            if (ky < 1) { double m = (y0 + y1) / 2; y0 = m - .5; y1 = m + .5; } if (kx < 1) { double m = (x0 + x1) / 2; x0 = m - .5; x1 = m + .5; }
            for (int j = (int)Math.Floor(y0); j < y1; j++) { double wy = Math.Min(y1, j + 1) - Math.Max(y0, j); int jj = Math.Max(0, Math.Min(sh - 1, j));
                for (int i = (int)Math.Floor(x0); i < x1; i++) { double k = wy * (Math.Min(x1, i + 1) - Math.Max(x0, i)); uint c = s[jj * sw + Math.Max(0, Math.Min(sw - 1, i))]; A += k * (c >> 24); R += k * (c >> 16 & 255); G += k * (c >> 8 & 255); B += k * (c & 255); T += k; } }
            d[y * dw + x] = (uint)(A / T + .5) << 24 | (uint)(R / T + .5) << 16 | (uint)(G / T + .5) << 8 | (uint)(B / T + .5);
        }
        return d;
    }

    static byte[] Mask(int S) { // superellisse, la forma delle icone Apple
        if (maskS == S) return mask; var m = new byte[S * S]; double c = S / 2.0;
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { int n = 0; for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) { double u = Math.Abs((x + (i + .5) / 4 - c) / c), v = Math.Abs((y + (j + .5) / 4 - c) / c); if (Math.Pow(u, 5) + Math.Pow(v, 5) <= 1) n++; } m[y * S + x] = (byte)(n * 255 / 16); }
        maskS = S; return mask = m;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
    static uint[] Plate(uint[] raw, int w, int h, int size, bool dark) {
        int l = w, t = h, r = -1, b = -1; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (raw[y * w + x] >> 24 > 24) { if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > b) b = y; }
        if (r < l) { l = t = 0; r = w - 1; b = h - 1; } int bw = r - l + 1, bh = b - t + 1; long solid = 0; for (int y = t; y <= b; y++) for (int x = l; x <= r; x++) if (raw[y * w + x] >> 24 > 200) solid++;
        bool full = solid >= .90 * bw * bh && Math.Abs(bw - bh) <= .08 * Math.Max(bw, bh);
        int P = (int)Math.Round(size * .88), off = (size - P) / 2; var o = new uint[size * size]; var m = Mask(P); uint[] art; int aw, ah;
        if (full) { double ins = bw * .015; art = Resample(raw, w, h, l + ins, t + ins, bw - 2 * ins, bh - 2 * ins, P, P); aw = ah = P; }
        else { double k = P * .74 / Math.Max(bw, bh); aw = Math.Max(1, (int)Math.Round(bw * k)); ah = Math.Max(1, (int)Math.Round(bh * k)); art = Resample(raw, w, h, l, t, bw, bh, aw, ah); }
        int ax = (P - aw) / 2, ay = (P - ah) / 2;
        for (int y = 0; y < P; y++) {
            double g = y / (double)(P - 1); int cr = dark ? (int)(74 - 34 * g) : (int)(255 - 20 * g), cg = dark ? (int)(76 - 34 * g) : (int)(255 - 18 * g), cb = dark ? (int)(84 - 36 * g) : (int)(255 - 13 * g);
            for (int x = 0; x < P; x++) {
                uint a = m[y * P + x]; if (a == 0) continue; uint c = (uint)(cr << 16 | cg << 8 | cb); int ix = x - ax, iy = y - ay;
                if (ix >= 0 && iy >= 0 && ix < aw && iy < ah) { uint s = art[iy * aw + ix], k = 255 - (s >> 24); c = Math.Min(255, (s >> 16 & 255) + (c >> 16 & 255) * k / 255) << 16 | Math.Min(255, (s >> 8 & 255) + (c >> 8 & 255) * k / 255) << 8 | Math.Min(255, (s & 255) + (c & 255) * k / 255); }
                int q = y > 1 ? m[(y - 2) * P + x] : 0, z = y < P - 2 ? m[(y + 2) * P + x] : 0; uint hi = (uint)((255 - q) * 60 / 255 + (255 - z) * 24 / 255); // filo di luce sul bordo
                uint R = (c >> 16 & 255), G = (c >> 8 & 255), B = c & 255; R += (255 - R) * hi / 255; G += (255 - G) * hi / 255; B += (255 - B) * hi / 255;
                o[(y + off) * size + x + off] = a << 24 | R * a / 255 << 16 | G * a / 255 << 8 | B * a / 255;
            }
        }
        return o;
    }

    // Icona del launcher: griglia di quadratini colorati, disegnata da codice.
    public static Img Launchpad(int size, int small, bool dark) {
        uint[] cols = { 0xFF5F57, 0xFFBD2E, 0x28C840, 0x0A84FF, 0xBF5AF2, 0xFF9F0A, 0x64D2FF, 0xFF375F, 0x30D158 };
        using (var d = new Dib(size, size)) {
            var blank = new uint[] { 0 }; var p = Plate(blank, 1, 1, size, dark); for (int i = 0; i < p.Length; i++) d.P[i] = p[i];
            double c = size * .165, gap = size * .055, s0 = (size - 3 * c - 2 * gap) / 2; for (int i = 0; i < 9; i++) Draw.Round(d, s0 + (i % 3) * (c + gap), s0 + (i / 3) * (c + gap), c, c, c * .3, cols[i], .96);
            for (int i = 0; i < p.Length; i++) p[i] = d.P[i]; return Finish(p, size, small);
        }
    }

    // --- Icone dell'area di notifica -------------------------------------------------------
    // Le app ne danno una piccola (spesso 16 pixel). Si legge com'e', senza ingrandirla.
    public static uint[] Small(IntPtr ico, out int S, out string module, out int id, out string name) {
        var i = new ICONINFOEX { cb = Marshal.SizeOf(typeof(ICONINFOEX)) }; S = 0; module = name = ""; id = 0; if (!N.GetIconInfoExW(ico, ref i)) return null; BITMAP b; bool ok = N.GetObjectW(i.color != IntPtr.Zero ? i.color : i.mask, Marshal.SizeOf(typeof(BITMAP)), out b) != 0; if (i.color != IntPtr.Zero) N.DeleteObject(i.color); if (i.mask != IntPtr.Zero) N.DeleteObject(i.mask);
        if (!ok || b.w <= 0 || b.w > 512) return null; S = b.w; module = i.module ?? ""; id = i.id; name = i.name ?? ""; return Pixels(ico, S);
    }
    static uint[] Pixels(IntPtr ico, int S) { // disegnata su nero e su bianco: dalla differenza si ricava la trasparenza
        using (var a = new Dib(S, S)) using (var b = new Dib(S, S)) {
            for (int i = 0; i < S * S; i++) { a.P[i] = 0; b.P[i] = 0xFFFFFF; } if (!N.DrawIconEx(a.Dc, 0, 0, ico, S, S, 0, IntPtr.Zero, 3)) return null; N.DrawIconEx(b.Dc, 0, 0, ico, S, S, 0, IntPtr.Zero, 3); N.GdiFlush();
            var p = new uint[S * S]; for (int i = 0; i < p.Length; i++) { uint k = a.P[i], w = b.P[i]; int al = 255 - Math.Max(0, (int)(w >> 8 & 255) - (int)(k >> 8 & 255)); uint A = (uint)al; p[i] = A << 24 | Math.Min(A, k >> 16 & 255) << 16 | Math.Min(A, k >> 8 & 255) << 8 | Math.Min(A, k & 255); } return p;
        }
    }
    static readonly System.Collections.Generic.Dictionary<ulong, Img> trays = new System.Collections.Generic.Dictionary<ulong, Img>(); static readonly System.Collections.Generic.Dictionary<string, int> tries = new System.Collections.Generic.Dictionary<string, int>();
    public static Img Tray(uint[] raw, int S, int want, string module, int id, string name, string exe) {
        ulong h = (ulong)(S * 1000 + want); foreach (uint c in raw) h = (h ^ c) * 1099511628211; Img m; if (trays.TryGetValue(h, out m)) return m; if (trays.Count > 40) trays.Clear();
        uint[] big = null; int B = 64, n; if (S < want * 1.3) {
            if (module.Length > 0) big = Same(raw, S, Load(module, id, name, B), B); // la stessa icona, presa dal file in una misura piu' grande
            string f = exe.ToLowerInvariant(); tries.TryGetValue(f, out n); if (big == null && exe.Length > 0 && n < 6) { tries[f] = n + 1; for (int g = 0; g < 10 && big == null; g++) { var t = Extract(exe, g, B); if (t == null) break; big = Same(raw, S, t, B); } } // chi cambia icona di continuo non fa rileggere il file ogni volta
        }
        if (big != null) m = new Img { S = want, P = Resample(big, B, B, 0, 0, B, B, want, want) };
        else if (S >= want) m = new Img { S = want, P = Resample(raw, S, S, 0, 0, S, S, want, want) };
        else { int t = Math.Min(want, (int)Math.Round(S * 1.6)); m = new Img { S = t, P = Smooth(raw, S, t) }; }
        string dbg = Environment.GetEnvironmentVariable("LD_ICONE"); if (!string.IsNullOrEmpty(dbg)) { Log.Write("[icona] " + trays.Count + ": da " + S + " a " + m.S + " px, " + (big != null ? "versione grande trovata" : S >= want ? "gia' grande" : "ricostruita")); Program.Save(m.P, m.S, m.S, System.IO.Path.Combine(dbg, "n" + trays.Count + ".png")); Program.Save(raw, S, S, System.IO.Path.Combine(dbg, "r" + trays.Count + ".png")); }
        return trays[h] = m;
    }
    public static Img OfExe(string exe, int size) { var p = Extract(exe, 0, 128); return p == null ? null : new Img { S = size, P = Resample(p, 128, 128, 0, 0, 128, 128, size, size) }; }
    static uint[] Load(string module, int id, string name, int B) {
        if (id > 0) return Extract(module, -id, B); if (name.Length == 0) return null; IntPtr lib = N.LoadLibraryExW(module, IntPtr.Zero, 0x22); if (lib == IntPtr.Zero) return null; try { IntPtr i = N.LoadImageW(lib, name, 1, B, B, 0); if (i == IntPtr.Zero) return null; var p = Pixels(i, B); N.DestroyIcon(i); return p; } finally { N.FreeLibrary(lib); }
    }
    static uint[] Extract(string file, int index, int B) { var i = new IntPtr[1]; var q = new uint[1]; uint n = N.PrivateExtractIconsW(file, index, B, B, i, q, 1, 0); if (n == 0 || n == 0xFFFFFFFF || i[0] == IntPtr.Zero) return null; var p = Pixels(i[0], B); N.DestroyIcon(i[0]); return p; }
    static uint[] Same(uint[] raw, int S, uint[] big, int B) { // l'immagine grande va bene solo se, rimpicciolita, e' quella che l'app sta mostrando
        if (big == null) return null; var d = Resample(big, B, B, 0, 0, B, B, S, S); double e = 0; for (int i = 0; i < raw.Length; i++) for (int k = 0; k < 32; k += 8) e += Math.Abs((int)(raw[i] >> k & 255) - (int)(d[i] >> k & 255)); return e / (raw.Length * 4.0) < 20 ? big : null;
    }
    public static Img Badge(uint[] raw, int S) { // numerino sull'icona: nitido sia a riposo sia con l'icona ingrandita
        int big = Math.Max(8, (int)Math.Round(global::App.Dip(Config.Icon * Math.Max(1.02, Config.Zoom)) * .46)), small = Math.Max(8, (int)Math.Round(global::App.Dip(Config.Icon) * .46)); var p = S >= big ? Resample(raw, S, S, 0, 0, S, S, big, big) : Smooth(raw, S, big); return new Img { S = big, P = p, SmallS = small, Small = Resample(p, big, big, 0, 0, big, big, small, small) };
    }
    static double Cub(double x) { x = Math.Abs(x); return x < 1 ? 1.5 * x * x * x - 2.5 * x * x + 1 : x < 2 ? -.5 * x * x * x + 2.5 * x * x - 4 * x + 2 : 0; }
    static uint[] Smooth(uint[] s, int S, int t) { // ingrandimento bicubico a 4 volte, contorni ripuliti, poi riduzione alla misura finale
        int G = t * 4; var tmp = new double[G * S * 4]; var big = new uint[G * G]; double k = S / (double)G;
        for (int y = 0; y < S; y++) for (int x = 0; x < G; x++) { double u = (x + .5) * k - .5; int f = (int)Math.Floor(u); for (int j = -1; j < 3; j++) { double w = Cub(u - f - j); int q = f + j; if (q < 0 || q >= S) continue; uint c = s[y * S + q]; for (int z = 0; z < 4; z++) tmp[(y * G + x) * 4 + z] += w * (c >> z * 8 & 255); } }
        var v = new double[4]; for (int y = 0; y < G; y++) { double u = (y + .5) * k - .5; int f = (int)Math.Floor(u); for (int x = 0; x < G; x++) {
            Array.Clear(v, 0, 4); for (int j = -1; j < 3; j++) { int q = f + j; if (q < 0 || q >= S) continue; double w = Cub(u - f - j); for (int z = 0; z < 4; z++) v[z] += w * tmp[(q * G + x) * 4 + z]; }
            double a = Math.Max(0, Math.Min(255, v[3])), n = Math.Max(0, Math.Min(255, (a - 127.5) * 1.7 + 137)); if (a < 2) n = 0; double r = a > .5 ? n / a : 0; uint o = (uint)n << 24; for (int z = 0; z < 3; z++) o |= (uint)Math.Max(0, Math.Min(n, v[z] * r)) << z * 8; big[y * G + x] = o; } }
        return Resample(big, G, G, 0, 0, G, G, t, t);
    }
}
