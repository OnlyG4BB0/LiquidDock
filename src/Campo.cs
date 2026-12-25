using System;
using System.Collections.Generic;
using System.Globalization;

// Testo gia' diviso in righe, con la posizione di ogni carattere: serve a disegnarlo, a mettere il cursore e a capire dove si clicca.
sealed class Lines {
    public struct Line { public int At, Len; public int[] Dx; public string S; public int W { get { return Len > 0 ? Dx[Len - 1] : 0; } } }
    public readonly List<Line> All = new List<Line>(); public string S = "\0"; public int Px, Width;
    public int Count { get { return All.Count; } }
    // Va a capo sugli spazi; una parola piu' larga della riga si spezza. Restituisce true se e' cambiato qualcosa.
    public bool Set(string s, int px, int width) {
        if (s == S && px == Px && width == Width) return false; int eq = 0, keep = 0; // si rimisura solo da dove il testo e' cambiato: in cinese e giapponese misurare e' lento
        if (px == Px && width == Width) { while (eq < s.Length && eq < S.Length && s[eq] == S[eq]) eq++; while (keep + 2 < All.Count && All[keep + 2].At < eq) keep++; } int at = keep > 0 ? All[keep].At : 0; S = s; Px = px; Width = width; All.RemoveRange(keep, All.Count - keep);
        while (true) {
            int nl = s.IndexOf('\n', at), end = nl < 0 ? s.Length : nl; if (end == at) Add(at, 0, null);
            while (at < end) {
                int n = Math.Min(end - at, 160), fit; int[] dx; while (true) { dx = Text.Widths(s.Substring(at, n), Text.UI, px, 400); fit = 0; while (fit < n && dx[fit] <= width) fit++; if (fit < n || n == end - at || n >= 1200) break; n = Math.Min(end - at, n * 2); }
                if (fit < n) { int sp = fit; if (s[at + fit] != ' ') { while (sp > 0 && !Break(s, at + sp)) sp--; if (sp == 0) { sp = Math.Max(1, fit); while (sp > 1 && Glued(s, at + sp)) sp--; } } while (sp < n && s[at + sp] == ' ') sp++; fit = sp; } // gli spazi a fine riga restano sulla riga
                else if (at + n < end) while (fit > 1 && Glued(s, at + fit)) fit--;
                Add(at, fit, dx); at += fit;
            }
            if (nl < 0) break; at = nl + 1;
        }
        return true;
    }
    void Add(int at, int len, int[] dx) { All.Add(new Line { At = at, Len = len, Dx = dx, S = S.Substring(at, len).TrimEnd(' ') }); }
    static bool Break(string s, int i) { char a = s[i - 1], b = s[i]; return a == ' ' || a == '-' || Wide(a) && !Glued(s, i) || Wide(b) && !Glued(s, i); } // cinese e giapponese vanno a capo ovunque
    static bool Wide(char c) { return c >= 0x2E80 && c <= 0x9FFF || c >= 0xF900 && c <= 0xFAFF || c >= 0xFF00 && c <= 0xFF60; }
    // Vero se tra i-1 e i non ci si puo' fermare: meta' di un'emoji, accenti aggiunti, emoji composte.
    public static bool Glued(string s, int i) {
        if (i <= 0 || i >= s.Length) return false; char c = s[i], p = s[i - 1]; if (char.IsLowSurrogate(c) && char.IsHighSurrogate(p)) return true; if (c == 0x200D || c == 0xFE0F || p == 0x200D || c == 0x20E3) return true;
        if (c == 0xD83C && i + 1 < s.Length && s[i + 1] >= 0xDFFB && s[i + 1] <= 0xDFFF) return true; // tono della pelle
        if (c == 0xD83C && i + 1 < s.Length && Flag(s, i) && i >= 2 && Flag(s, i - 2)) { int n = 0; for (int k = i - 2; k >= 0 && Flag(s, k); k -= 2) n++; return n % 2 == 1; } // bandiere: due lettere speciali
        var u = CharUnicodeInfo.GetUnicodeCategory(c); return u == UnicodeCategory.NonSpacingMark || u == UnicodeCategory.EnclosingMark;
    }
    static bool Flag(string s, int i) { return i >= 0 && i + 1 < s.Length && s[i] == 0xD83C && s[i + 1] >= 0xDDE6 && s[i + 1] <= 0xDDFF; }
    public int Row(int i) { int r = 0; while (r + 1 < All.Count && All[r + 1].At <= i) r++; return r; }
    public int X(int i) { var l = All[Row(i)]; int k = Math.Min(i - l.At, l.Len); return k <= 0 ? 0 : Math.Min(l.Dx[k - 1], Width); }
    public int At(int row, int x) { // carattere piu' vicino a x
        row = Math.Max(0, Math.Min(All.Count - 1, row)); var l = All[row]; int k = 0; while (k < l.Len && (k == 0 ? l.Dx[0] / 2.0 : (l.Dx[k - 1] + l.Dx[k]) / 2.0) < x) k++;
        if (k == l.Len && k > 0 && row + 1 < All.Count && All[row + 1].At == l.At + l.Len) k--; while (k > 0 && Glued(S, l.At + k)) k--; return l.At + k;
    }
}

// Campo di testo scritto da zero: cursore, selezione, annulla, appunti. Il disegno lo fa chi lo usa.
sealed class Field {
    public const int MAX = 4000; public bool Cut; public string S = ""; public int C, A; public readonly Lines L = new Lines(); int wish = -1; // colonna da mantenere andando su e giu'
    struct Old { public string S; public int C, A; } readonly List<Old> undo = new List<Old>(), redo = new List<Old>(); int kind, lastAt; // le lettere scritte di seguito si annullano insieme
    public int From { get { return Math.Min(A, C); } } public int To { get { return Math.Max(A, C); } } public bool Sel { get { return A != C; } } public string Selected { get { return S.Substring(From, To - From); } }
    int Next(int i) { if (i >= S.Length) return i; i++; while (Lines.Glued(S, i)) i++; return i; }
    int Prev(int i) { if (i <= 0) return 0; i--; while (Lines.Glued(S, i)) i--; return i; }
    static bool Word(char c) { return char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c); }
    int NextWord(int i) { while (i < S.Length && (Word(S[i]) || Lines.Glued(S, i))) i++; while (i < S.Length && (!Word(S[i]) || Lines.Glued(S, i))) i++; return i; }
    int PrevWord(int i) { while (i > 0 && !Word(S[i - 1])) i--; while (i > 0 && (Word(S[i - 1]) || Lines.Glued(S, i))) i--; return i; }
    void Keep(int k) { // k: 1 scrive, 2 cancella, 0 altro
        if (k == 0 || k != kind || Environment.TickCount - lastAt > 1200) { undo.Add(new Old { S = S, C = C, A = A }); if (undo.Count > 200) undo.RemoveAt(0); } redo.Clear(); kind = k; lastAt = Environment.TickCount;
    }
    public static string Clean(string t) { var b = new System.Text.StringBuilder(); t = t.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' '); foreach (char c in t) if (c == '\n' || c >= 32 && c != 127 && c != 0xFFFE && c != 0xFFFF) b.Append(c); return b.ToString(); }
    public void Insert(string t, bool typed = false) {
        t = Clean(t); int room = MAX - (S.Length - (To - From)); if (t.Length > room) { Cut = true; t = t.Substring(0, Math.Max(0, room)); if (t.Length > 0 && char.IsHighSurrogate(t[t.Length - 1])) t = t.Substring(0, t.Length - 1); } if (t.Length == 0 && !Sel) return;
        Keep(typed && !Sel && t != " " ? 1 : 0); if (typed) kind = 1; int f = From; S = S.Substring(0, f) + t + S.Substring(To); C = A = f + t.Length; wish = -1;
    }
    public void Delete(bool back, bool word) {
        int f = From, t = To; if (!Sel) { if (back) f = word ? PrevWord(C) : C > 1 && !char.IsSurrogate(S[C - 1]) && Lines.Glued(S, C - 1) && S[C - 1] != 0xFE0F && S[C - 1] != 0x20E3 ? C - 1 : Prev(C); else t = word ? NextWord(C) : Next(C); } if (f == t) return;
        Keep(Sel ? 0 : 2); S = S.Substring(0, f) + S.Substring(t); C = A = f; wish = -1;
    }
    public void Set(string t) { Keep(0); if (t.Length > MAX) { Cut = true; t = t.Substring(0, char.IsHighSurrogate(t[MAX - 1]) ? MAX - 1 : MAX); } S = t; C = A = S.Length; wish = -1; }
    void Swap(List<Old> from, List<Old> to) { if (from.Count == 0) return; to.Add(new Old { S = S, C = C, A = A }); var o = from[from.Count - 1]; from.RemoveAt(from.Count - 1); S = o.S; C = o.C; A = o.A; kind = 0; wish = -1; }
    public void Undo() { Swap(undo, redo); } public void Redo() { Swap(redo, undo); }
    void Go(int i, bool shift) { C = Math.Max(0, Math.Min(S.Length, i)); if (!shift) A = C; kind = 0; }
    public void All() { A = 0; C = S.Length; kind = 0; }
    public void Click(int row, int x, bool shift) { Go(L.At(row, x), shift); wish = -1; }
    public void WordAt(int i) { int a = i, b = i; while (a > 0 && (Word(S[a - 1]) || Lines.Glued(S, a))) a--; while (b < S.Length && (Word(S[b]) || Lines.Glued(S, b))) b++; A = a; C = b; kind = 0; }
    // Tasti di movimento. false = tasto non suo.
    public bool Key(int k, bool shift, bool ctrl) {
        int r = L.Row(C); switch (k) {
            case 0x25: Go(!shift && Sel && !ctrl ? From : ctrl ? PrevWord(C) : Prev(C), shift); break;
            case 0x27: Go(!shift && Sel && !ctrl ? To : ctrl ? NextWord(C) : Next(C), shift); break;
            case 0x26: case 0x28: { if (wish < 0) wish = L.X(C); int w = wish, n = r + (k == 0x26 ? -1 : 1); Go(n < 0 ? 0 : n >= L.Count ? S.Length : L.At(n, w), shift); wish = w; return true; }
            case 0x24: Go(ctrl ? 0 : L.All[r].At, shift); break;
            case 0x23: { var l = L.All[r]; int e = l.At + l.Len; if (r + 1 < L.Count && L.All[r + 1].At == e && e > l.At) { e--; while (Lines.Glued(S, e)) e--; } Go(ctrl ? S.Length : e, shift); } break;
            default: return false;
        }
        wish = -1; return true;
    }
}
