using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Numerics;
using System.Text;

// Divide il testo nei pezzi che la rete conosce (formato SentencePiece) e li rimette insieme.
sealed class Pieces {
    string[] piece; float[] score; byte[] type; readonly Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.Ordinal); readonly int[] bytes = new int[256]; public int Unk = 1; float min = 1e9f; int longest; uint[] trie; byte[] norm; bool raw;
    static ulong Num(byte[] b, ref int i) { ulong r = 0; int s = 0; while (true) { byte c = b[i++]; r |= (ulong)(c & 127) << s; s += 7; if (c < 128) return r; } }
    public Pieces(byte[] b) {
        int i = 0; var P = new List<string>(); var S = new List<float>(); var T = new List<byte>();
        while (i < b.Length) {
            int k = (int)Num(b, ref i), l = (int)Num(b, ref i), e = i + l;
            if (k == 10) { string p = ""; float sc = 0; byte t = 1; while (i < e) { int g = (int)Num(b, ref i); if (g == 10) { int n = (int)Num(b, ref i); p = Encoding.UTF8.GetString(b, i, n); i += n; } else if (g == 21) { sc = BitConverter.ToSingle(b, i); i += 4; } else t = (byte)Num(b, ref i); } P.Add(p); S.Add(sc); T.Add(t); }
            else if (k == 26) while (i < e) { int g = (int)Num(b, ref i); if ((g & 7) != 2) { Num(b, ref i); continue; } int n = (int)Num(b, ref i); if (g == 18 && n > 4) { int tn = BitConverter.ToInt32(b, i); trie = new uint[tn / 4]; Buffer.BlockCopy(b, i + 4, trie, 0, tn); norm = new byte[n - 4 - tn]; Buffer.BlockCopy(b, i + 4 + tn, norm, 0, norm.Length); } i += n; } // regole per uniformare i caratteri
            i = e;
        }
        piece = P.ToArray(); score = S.ToArray(); type = T.ToArray();
        for (int j = 0; j < piece.Length; j++) { if (type[j] == 1 || type[j] == 4) { map[piece[j]] = j; longest = Math.Max(longest, piece[j].Length); } if (type[j] == 1) min = Math.Min(min, score[j]); if (type[j] == 6) { bytes[Convert.ToInt32(piece[j].Substring(3, 2), 16)] = j; raw = true; } if (type[j] == 2) Unk = j; }
    }
    public int Count { get { return piece.Length; } }
    static uint Off(uint u) { return (u >> 10) << (int)((u & (1u << 9)) >> 6); }
    string Normal(string t) {
        var b = Encoding.UTF8.GetBytes(t); var o = new MemoryStream(); int i = 0;
        while (i < b.Length) {
            int len = 0; uint at = 0; if (trie != null) { uint node = Off(trie[0]); for (int j = i; j < b.Length; j++) { node ^= b[j]; if (node >= trie.Length) break; uint u = trie[node]; if ((u & 0x800000FFu) != b[j]) break; node ^= Off(u); if ((u >> 8 & 1) != 0) { len = j + 1 - i; at = trie[node] & 0x7FFFFFFF; } } }
            if (len > 0) { for (uint q = at; norm[q] != 0; q++) o.WriteByte(norm[q]); i += len; } else { int l = b[i] < 128 ? 1 : b[i] < 0xE0 ? 2 : b[i] < 0xF0 ? 3 : 4; l = Math.Min(l, b.Length - i); o.Write(b, i, l); i += l; }
        }
        var s = new StringBuilder(); foreach (var w in Encoding.UTF8.GetString(o.ToArray()).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) s.Append('\u2581').Append(w); return s.ToString();
    }
    public List<int> Encode(string t) { // la divisione piu' probabile
        string n = Normal(t); int L = n.Length; var s = new float[L + 1]; var from = new int[L + 1]; var id = new int[L + 1]; for (int i = 1; i <= L; i++) s[i] = -1e30f;
        for (int i = 0; i < L; i++) {
            if (s[i] < -1e29f) continue; int cl = char.IsHighSurrogate(n[i]) && i + 1 < L ? 2 : 1; bool one = false;
            for (int l = 1; l <= longest && i + l <= L; l++) { int h; if (!map.TryGetValue(n.Substring(i, l), out h)) continue; float c = s[i] + score[h]; if (c > s[i + l]) { s[i + l] = c; from[i + l] = i; id[i + l] = h; } if (l == cl) one = true; }
            if (!one && s[i] + min - 10 > s[i + cl]) { s[i + cl] = s[i] + min - 10; from[i + cl] = i; id[i + cl] = Unk; }
        }
        var r = new List<int>(); var st = new Stack<int>(); for (int e = L; e > 0; e = from[e]) st.Push(e);
        while (st.Count > 0) { int e = st.Pop(); if (id[e] != Unk || !raw) r.Add(id[e]); else foreach (byte c in Encoding.UTF8.GetBytes(n.Substring(from[e], e - from[e]))) r.Add(bytes[c]); } return r;
    }
    public string Decode(List<int> ids) {
        var o = new MemoryStream(); foreach (int i in ids) { if (type[i] == 6) o.WriteByte(Convert.ToByte(piece[i].Substring(3, 2), 16)); else if (type[i] == 1 || type[i] == 4) { var b = Encoding.UTF8.GetBytes(piece[i]); o.Write(b, 0, b.Length); } }
        return Encoding.UTF8.GetString(o.ToArray()).Replace('\u2581', ' ').Trim(' ');
    }
}

// Rete neurale per una direzione (per esempio italiano -> inglese): i modelli aperti di Firefox, calcolati qui senza librerie.
// I pesi a 8 bit restano nel file, mappato in memoria; solo quelli del decodificatore, usati a ogni parola, si tengono pronti in virgola mobile.
sealed unsafe class Neural : IDisposable {
    sealed class Mat { public sbyte* P; public float* F; public int I, O; public float A, S; public float[] B; } // O righe da I pesi; A porta gli ingressi a 8 bit, S riporta il risultato alla scala vera
    MemoryMappedFile mf; MemoryMappedViewAccessor va; byte* at; readonly Dictionary<string, long[]> T = new Dictionary<string, long[]>(); float[][] store = new float[0][]; readonly List<System.Runtime.InteropServices.GCHandle> pins = new List<System.Runtime.InteropServices.GCHandle>();
    readonly Pieces src, trg; readonly int D, H, enc, dec, first; readonly long[] off; readonly uint[] near; readonly float[] outB; readonly sbyte* Es, Et; readonly float qs, qt, qo, root; readonly Mat[][] e, d; readonly float[][][] ln; readonly float[] freq;
    public const int MAX = 160; // pezzi per frase
    const int COMMON = 4000; // parole piu' usate, sempre tra le candidate: con le sole traduzioni probabili (come fa Firefox) escono refusi tipo "GitHun"
    readonly float[] basic; readonly int NB; // le loro righe gia' pronte

    long[] Get(string n) { long[] t; if (!T.TryGetValue(n, out t)) throw new InvalidDataException("manca " + n); return t; }
    float[] Vec(string n) { var t = Get(n); if (t[1] != 0x404) throw new InvalidDataException(n); var r = new float[t[2] * t[3]]; for (int i = 0; i < r.Length; i++) r[i] = ((float*)(at + t[0]))[i]; return r; }
    Mat Load(string p, string w, string b, bool ready) {
        var t = Get(p + w); if (t[1] != 0x4101) throw new InvalidDataException(p + w); var m = new Mat { P = (sbyte*)(at + t[0]), I = (int)t[2], O = (int)t[3], B = b == null ? null : Vec(p + b), A = Vec(p + w + "_QuantMultA")[0] }; m.S = 1f / (m.A * *(float*)(at + t[0] + t[2] * t[3])); if (m.I % 8 != 0 || m.O % 4 != 0) throw new InvalidDataException("misure " + p + w);
        if (ready) { int n = m.I * m.O; var f = new float[n]; var h = System.Runtime.InteropServices.GCHandle.Alloc(f, System.Runtime.InteropServices.GCHandleType.Pinned); pins.Add(h); m.F = (float*)h.AddrOfPinnedObject(); Widen(m.P, m.F, n, 1); } return m;
    }
    static void Widen(sbyte* s, float* f, int n, float k) { for (int i = 0; i < n; i += 4) { f[i] = s[i] * k; f[i + 1] = s[i + 1] * k; f[i + 2] = s[i + 2] * k; f[i + 3] = s[i + 3] * k; } }
    public Neural(string model, string lex, string vsrc, string vtrg) {
        try {
            long size = new FileInfo(model).Length; mf = MemoryMappedFile.CreateFromFile(new FileStream(model, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete), null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false); va = mf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read); va.SafeMemoryMappedViewHandle.AcquirePointer(ref at);
            if (*(long*)at != 1) throw new InvalidDataException("formato"); if (size < 400) throw new InvalidDataException("corto"); int n = (int)*(long*)(at + 8); if (n < 10 || n > 5000) throw new InvalidDataException("intestazione"); long* h = (long*)(at + 16); long p = 16 + 32L * n; var nm = new string[n]; for (int i = 0; i < n; i++) { if (h[4 * i] < 1 || h[4 * i] > 200 || p + h[4 * i] > size) throw new InvalidDataException("nomi"); nm[i] = new string((sbyte*)(at + p), 0, (int)h[4 * i] - 1); p += h[4 * i]; }
            var sh = new long[n][]; for (int i = 0; i < n; i++) { int k = (int)h[4 * i + 2]; int* s = (int*)(at + p); sh[i] = new long[] { k > 1 ? s[k - 2] : 1, s[k - 1] }; p += 4 * k; } p += 8 + *(long*)(at + p);
            for (int i = 0; i < n; i++) { T[nm[i]] = new[] { p, h[4 * i + 1], sh[i][0], sh[i][1], h[4 * i + 3] }; p += h[4 * i + 3]; if (p > size) throw new InvalidDataException("file incompleto"); }
            var c = Get("special:model.yml"); string y = new string((sbyte*)(at + c[0]), 0, (int)c[4]); enc = Int(y, "enc-depth"); dec = Int(y, "dec-depth"); D = Int(y, "dim-emb"); H = Int(y, "transformer-heads"); root = (float)Math.Sqrt(D); if (D % 8 != 0 || D / H % 4 != 0) throw new InvalidDataException("dimensioni");
            string ws = T.ContainsKey("Wemb") ? "Wemb" : "encoder_Wemb", wt = T.ContainsKey("Wemb") ? "Wemb" : "decoder_Wemb"; var a = Get(ws); Es = (sbyte*)(at + a[0]); qs = 1f / *(float*)(at + a[0] + a[2] * a[3]); a = Get(wt); Et = (sbyte*)(at + a[0]); qt = 1f / *(float*)(at + a[0] + a[2] * a[3]); outB = Vec("decoder_ff_logit_out_b"); a = Get(wt + "_QuantMultA"); qo = a[1] == 0x404 ? *(float*)(at + a[0]) : at[a[0]] / *(float*)(at + a[0] + 1); a = Get(wt);
            src = new Pieces(File.ReadAllBytes(vsrc)); trg = vtrg == vsrc ? src : new Pieces(File.ReadAllBytes(vtrg)); if (src.Count != Get(ws)[2] || trg.Count != a[2] || outB.Length != a[2]) throw new InvalidDataException("vocabolario");
            e = new Mat[enc][]; d = new Mat[dec][]; ln = new float[enc + dec][][];
            for (int l = 0; l < enc; l++) { string q = "encoder_l" + (l + 1) + "_self", f = "encoder_l" + (l + 1) + "_ffn"; e[l] = new[] { Load(q, "_Wq", "_bq", false), Load(q, "_Wk", "_bk", false), Load(q, "_Wv", "_bv", false), Load(q, "_Wo", "_bo", false), Load(f, "_W1", "_b1", false), Load(f, "_W2", "_b2", false) }; ln[l] = Norms(q + "_Wo", f + "_ffn", null); }
            for (int l = 0; l < dec; l++) { string r = "decoder_l" + (l + 1) + "_rnn", q = "decoder_l" + (l + 1) + "_context", f = "decoder_l" + (l + 1) + "_ffn"; d[l] = new[] { Load(q, "_Wq", "_bq", true), Load(q, "_Wk", "_bk", false), Load(q, "_Wv", "_bv", false), Load(q, "_Wo", "_bo", true), Load(f, "_W1", "_b1", true), Load(f, "_W2", "_b2", true), Load(r, "_W", null, true), Load(r, "_Wf", "_bf", true) }; ln[enc + l] = Norms(q + "_Wo", f + "_ffn", r + "_ffn"); }
            var b = File.ReadAllBytes(lex); first = (int)BitConverter.ToInt64(b, 16); if (first < 0 || first > outB.Length) throw new InvalidDataException("lessico"); off = new long[BitConverter.ToInt64(b, 32)]; near = new uint[BitConverter.ToInt64(b, 40)]; if (b.Length < 48 + off.Length * 8L + near.Length * 4L || off.Length != src.Count + 1) throw new InvalidDataException("lessico"); Buffer.BlockCopy(b, 48, off, 0, off.Length * 8); Buffer.BlockCopy(b, 48 + off.Length * 8, near, 0, near.Length * 4);
            NB = Math.Max(first, Math.Min(COMMON, outB.Length)); basic = new float[NB * D]; fixed (float* q = basic) Widen(Et, q, basic.Length, 1); freq = new float[D / 2]; double g = Math.Log(10000) / (D / 2 - 1); for (int i = 0; i < freq.Length; i++) freq[i] = (float)Math.Exp(-g * i);
        } catch { Dispose(); throw; }
    }
    static int Int(string y, string k) { int a = y.IndexOf(k + ": ", StringComparison.Ordinal) + k.Length + 2, b = a; while (b < y.Length && char.IsDigit(y[b])) b++; return int.Parse(y.Substring(a, b - a)); }
    float[][] Norms(string a, string b, string c) { return new[] { Vec(a + "_ln_scale"), Vec(a + "_ln_bias"), Vec(b + "_ln_scale"), Vec(b + "_ln_bias"), c == null ? null : Vec(c + "_ln_scale"), c == null ? null : Vec(c + "_ln_bias") }; }
    public void Dispose() { foreach (var h in pins) h.Free(); pins.Clear(); if (at != null) { va.SafeMemoryMappedViewHandle.ReleasePointer(); at = null; } if (va != null) va.Dispose(); if (mf != null) mf.Dispose(); va = null; mf = null; }

    // --- Calcolo: quattro numeri alla volta, con i registri vettoriali del processore ---------------------------------
    static void Four(float* w, float* x0, float* x1, float* x2, float* x3, int n, float* r) { // una riga di pesi per quattro parole
        Vector4 a = Vector4.Zero, b = a, c = a, d = a; for (int i = 0; i < n; i += 4) { var v = *(Vector4*)(w + i); a += v * *(Vector4*)(x0 + i); b += v * *(Vector4*)(x1 + i); c += v * *(Vector4*)(x2 + i); d += v * *(Vector4*)(x3 + i); } var u = Vector4.One; r[0] = Vector4.Dot(a, u); r[1] = Vector4.Dot(b, u); r[2] = Vector4.Dot(c, u); r[3] = Vector4.Dot(d, u);
    }
    static float Dot(float* w, float* x, int n) { Vector4 a = Vector4.Zero, b = a; int i = 0; for (; i + 8 <= n; i += 8) { a += *(Vector4*)(w + i) * *(Vector4*)(x + i); b += *(Vector4*)(w + i + 4) * *(Vector4*)(x + i + 4); } for (; i < n; i += 4) a += *(Vector4*)(w + i) * *(Vector4*)(x + i); return Vector4.Dot(a + b, Vector4.One); }
    // Vettori di lavoro riusati: crearne di nuovi a ogni passaggio riempirebbe la memoria di roba da buttare.
    readonly Dictionary<int, Stack<float[]>> spare = new Dictionary<int, Stack<float[]>>(); readonly List<float[]> lent = new List<float[]>();
    float[] New(int n) { int k = 256; while (k < n) k *= 2; Stack<float[]> s; var a = spare.TryGetValue(k, out s) && s.Count > 0 ? s.Pop() : new float[k]; lent.Add(a); return a; }
    float[] Zero(int n) { var a = New(n); Array.Clear(a, 0, n); return a; }
    void Back(int mark) { for (int i = lent.Count - 1; i >= mark; i--) { Stack<float[]> s; if (!spare.TryGetValue(lent[i].Length, out s)) spare[lent[i].Length] = s = new Stack<float[]>(); s.Push(lent[i]); lent.RemoveAt(i); } }
    float[] Round(float[] x, int n, float k) { // stessi arrotondamenti a 8 bit con cui la rete e' stata addestrata: senza, sceglie parole un po' peggiori
        var r = New(n); Vector4 A = new Vector4(k), hi = new Vector4(127), lo = new Vector4(-127), M = new Vector4(12582912f); fixed (float* X = x, R = r) for (int i = 0; i < n; i += 4) { var v = Vector4.Min(hi, Vector4.Max(lo, *(Vector4*)(X + i) * A)) + M; *(Vector4*)(R + i) = v - M; } return r;
    }
    float[] Mul(float[] x, int rows, Mat m, bool relu = false) { // x per matrice, piu' il termine fisso
        int I = m.I, O = m.O; var y = New(rows * O); int mark = lent.Count; x = Round(x, rows * I, m.A); long work = (long)rows * I * O; Par.Rows(0, O / 4, work / 12, (g0, g1) => { fixed (float* X = x, Y = y, B = m.B) {
            float* w = stackalloc float[m.F == null ? I : 4], r = stackalloc float[4];
            for (int c = g0 * 4; c < g1 * 4; c++) {
                if (rows == 1 && m.F != null) { float* f = m.F + (long)c * I; Four(X, f, f + I, f + 2 * I, f + 3 * I, I, Y + c); c += 3; continue; }
                float* q = w; if (m.F != null) q = m.F + (long)c * I; else Widen(m.P + (long)c * I, w, I, 1); int k = 0; for (; k + 4 <= rows; k += 4) { float* z = X + k * I; Four(q, z, z + I, z + 2 * I, z + 3 * I, I, r); Y[k * O + c] = r[0]; Y[(k + 1) * O + c] = r[1]; Y[(k + 2) * O + c] = r[2]; Y[(k + 3) * O + c] = r[3]; } for (; k < rows; k++) Y[k * O + c] = Dot(q, X + k * I, I);
            }
            var S = new Vector4(m.S); for (int k = 0; k < rows; k++) for (int c = g0 * 4; c < g1 * 4; c += 4) { var v = *(Vector4*)(Y + k * O + c) * S; if (B != null) v += *(Vector4*)(B + c); if (relu) v = Vector4.Max(v, Vector4.Zero); *(Vector4*)(Y + k * O + c) = v; }
        } }); Back(mark); return y;
    }
    void AddNorm(float[] y, float[] x, int n, float[] scale, float[] bias) { // somma l'ingresso e riporta tutto alla stessa scala
        fixed (float* Y = y, X = x, G = scale, B = bias) for (int r = 0; r < n; r++) { float* o = Y + r * D, z = X + r * D; Vector4 s = Vector4.Zero, q = s; for (int i = 0; i < D; i += 4) { var v = *(Vector4*)(o + i) + *(Vector4*)(z + i); *(Vector4*)(o + i) = v; s += v; } var mean = new Vector4(Vector4.Dot(s, Vector4.One) / D); for (int i = 0; i < D; i += 4) { var v = *(Vector4*)(o + i) - mean; q += v * v; } var k = new Vector4(1f / (float)Math.Sqrt(Vector4.Dot(q, Vector4.One) / D + 1e-6f)); for (int i = 0; i < D; i += 4) *(Vector4*)(o + i) = (*(Vector4*)(o + i) - mean) * k * *(Vector4*)(G + i) + *(Vector4*)(B + i); }
    }
    float[] Attend(float[] q, int nq, float[] key, float[] val, int nk) { // ogni parola guarda le altre e prende quello che le serve
        var y = Zero(nq * D); int h = D / H; float s = 1f / (float)Math.Sqrt(h); Par.Rows(0, H, nq > 1 ? (long)nq * nk * D / 4 : 0, (h0, h1) => { fixed (float* Q = q, K = key, V = val, Y = y) { float* z = stackalloc float[nk]; for (int j = h0; j < h1; j++) for (int i = 0; i < nq; i++) {
            float* a = Q + i * D + j * h; float top = -1e30f, sum = 0; for (int k = 0; k < nk; k++) { z[k] = Dot(a, K + k * D + j * h, h) * s; if (z[k] > top) top = z[k]; } for (int k = 0; k < nk; k++) { z[k] = (float)Math.Exp(z[k] - top); sum += z[k]; }
            float* o = Y + i * D + j * h; for (int k = 0; k < nk; k++) { var w = new Vector4(z[k] / sum); float* v = V + k * D + j * h; for (int c = 0; c < h; c += 4) *(Vector4*)(o + c) += w * *(Vector4*)(v + c); }
        } } }); return y;
    }
    void Embed(float[] x, int o, sbyte* E, float q, int id, int pos) { if (id >= 0) { float s = root * q; sbyte* w = E + (long)id * D; for (int i = 0; i < D; i++) x[o + i] = w[i] * s; } int n = D / 2; for (int i = 0; i < n; i++) { double a = (double)pos * freq[i]; x[o + i] += (float)Math.Sin(a); x[o + n + i] += (float)Math.Cos(a); } }

    public string Translate(string text) {
        var ids = src.Encode(text); if (ids.Count == 0) return ""; if (ids.Count > MAX && text.Length > 1) { int k = text.LastIndexOfAny(new[] { ' ', '\uFF0C', '\u3001' }, text.Length / 2) + 1; if (k < 2) k = text.Length / 2; while (k > 1 && Lines.Glued(text, k)) k--; return Translate(text.Substring(0, k)) + (text[k - 1] == ' ' ? " " : "") + Translate(text.Substring(k)); } ids.Add(0); int n = ids.Count; Back(0); var x = New(n * D); Array.Clear(x, 0, n * D); for (int i = 0; i < n; i++) Embed(x, i * D, Es, qs, ids[i], i);
        for (int l = 0; l < enc; l++) { var m = e[l]; var g = ln[l]; var a = Mul(Attend(Mul(x, n, m[0]), n, Mul(x, n, m[1]), Mul(x, n, m[2]), n), n, m[3]); AddNorm(a, x, n, g[0], g[1]); var f = Mul(Mul(a, n, m[4], true), n, m[5]); AddNorm(f, a, n, g[2], g[3]); x = f; }
        var K = new float[dec][]; var V = new float[dec][]; var C = new float[dec][]; for (int l = 0; l < dec; l++) { K[l] = Mul(x, n, d[l][1]); V[l] = Mul(x, n, d[l][2]); C[l] = Zero(D); }
        // si sceglie solo tra le parole che possono tradurre quelle scritte, non tra tutte e 32000
        var on = new bool[outB.Length]; foreach (int i in ids) for (long j = off[i]; j < off[i + 1]; j++) if (near[j] < on.Length) on[near[j]] = true; if (src == trg) foreach (int i in ids) on[i] = true; var may = new List<int>(); for (int i = NB; i < on.Length; i++) if (on[i] && i != trg.Unk) may.Add(i);
        var pool = New(may.Count * D); fixed (float* P = pool) for (int i = 0; i < may.Count; i++) Widen(Et + (long)may[i] * D, P + i * D, D, 1); var o = new List<int>(); int prev = -1, keep = lent.Count; fixed (float* P = pool, Z = basic) for (int p = 0; p < 2 * n + 8; p++) {
            Back(keep); var y = Zero(D); Embed(y, 0, Et, qt, prev, p);
            for (int l = 0; l < dec; l++) {
                var m = d[l]; var g = ln[enc + l]; var w = Mul(y, 1, m[6]); var f = Mul(y, 1, m[7]); var r = New(D); var c = C[l]; for (int i = 0; i < D; i++) { float a = (float)(1 / (1 + Math.Exp(-f[i]))); c[i] = a * c[i] + (1 - a) * w[i]; r[i] = c[i] > 0 ? c[i] : 0; } AddNorm(r, y, 1, g[4], g[5]);
                var h = Mul(Attend(Mul(r, 1, m[0]), 1, K[l], V[l], n), 1, m[3]); AddNorm(h, r, 1, g[0], g[1]); var u = Mul(Mul(h, 1, m[4], true), 1, m[5]); AddNorm(u, h, 1, g[2], g[3]); y = u;
            }
            y = Round(y, D, qo); float best = -1e30f, back = qt / qo; int bi = 0; fixed (float* Y = y) { for (int i = 0; i < NB; i++) { float z = Dot(Z + i * D, Y, D) * back + outB[i]; if (z > best && i != trg.Unk) { best = z; bi = i; } } for (int i = 0; i < may.Count; i++) { float z = Dot(P + i * D, Y, D) * back + outB[may[i]]; if (z > best) { best = z; bi = may[i]; } } } if (bi == 0) break; o.Add(bi); prev = bi;
        }
        Back(0); return trg.Decode(o);
    }
}
