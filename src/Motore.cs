using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

sealed class Lang {
    public readonly string Id, Name; public readonly bool Rtl; public string In { get { return Name.ToLowerInvariant(); } }
    Lang(string id, string name, bool rtl = false) { Id = id; Name = name; Rtl = rtl; }
    public static readonly Lang[] All = {
        new Lang("sq", "Albanese"), new Lang("ar", "Arabo", true), new Lang("bg", "Bulgaro"), new Lang("ca", "Catalano"), new Lang("cs", "Ceco"), new Lang("zh", "Cinese"), new Lang("ko", "Coreano"), new Lang("hr", "Croato"), new Lang("da", "Danese"), new Lang("he", "Ebraico", true),
        new Lang("et", "Estone"), new Lang("fi", "Finlandese"), new Lang("fr", "Francese"), new Lang("ja", "Giapponese"), new Lang("el", "Greco"), new Lang("hi", "Hindi"), new Lang("id", "Indonesiano"), new Lang("en", "Inglese"), new Lang("it", "Italiano"), new Lang("lv", "Lettone"),
        new Lang("lt", "Lituano"), new Lang("no", "Norvegese"), new Lang("nl", "Olandese"), new Lang("fa", "Persiano", true), new Lang("pl", "Polacco"), new Lang("pt", "Portoghese"), new Lang("ro", "Rumeno"), new Lang("ru", "Russo"), new Lang("sr", "Serbo"), new Lang("sk", "Slovacco"),
        new Lang("sl", "Sloveno"), new Lang("es", "Spagnolo"), new Lang("sv", "Svedese"), new Lang("de", "Tedesco"), new Lang("th", "Thailandese"), new Lang("tr", "Turco"), new Lang("uk", "Ucraino"), new Lang("hu", "Ungherese"), new Lang("vi", "Vietnamita") };
    public static int Rows(int cols) { return (All.Length + cols - 1) / cols; }
    public static Lang Of(string id) { return Array.Find(All, l => l.Id == id); }
    public static Lang From, To; // le due lingue scelte
    public static void Read() { string mine = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; From = Of(Config.From) ?? Of(mine == "nb" || mine == "nn" ? "no" : mine) ?? Of("it"); To = Of(Config.To) ?? Of("en"); if (To == From) To = Of(From.Id == "en" ? "es" : "en"); }
    public static void Save() { Config.From = From.Id; Config.To = To.Id; Config.Tell(8, Array.IndexOf(All, From) * 100 + Array.IndexOf(All, To)); }
}

// Traduce in un thread a parte sempre l'ultimo testo scritto. Tutto avviene su questo PC: internet serve solo a scaricare una lingua la prima volta.
static class Motore {
    public sealed class State { public int Kind; public string Words = ""; public double Part; } // 0 pronto, 1 sta scaricando, 2 non riesce
    public sealed class Reply { public string Of, Text; public Lang From, To; }
    sealed class Job { public string Text; public Lang From, To; }
    public static volatile State Now = new State(); static volatile Job want; static Reply reply; static readonly AutoResetEvent wake = new AutoResetEvent(false); static IntPtr owner; static volatile bool failed; static Thread th; static volatile Job doing; static volatile HttpWebRequest net;
    static readonly Dictionary<string, Neural> nets = new Dictionary<string, Neural>(); static readonly Dictionary<string, string> known = new Dictionary<string, string>(); static string Dir { get { return Path.Combine(Log.Dir, "lingue"); } }

    public static void Start(IntPtr h) { owner = h; if (th != null) return; th = new Thread(Run) { IsBackground = true }; th.Start(); }
    public static void Ask(string text, Lang from, Lang to) { var old = want; want = new Job { Text = text, From = from, To = to }; if (old != null && (old.From != from || old.To != to)) { var n = net; if (n != null) n.Abort(); if (failed) Retry(); } if (!failed) wake.Set(); }
    public static void Retry() { failed = false; Now = new State(); wake.Set(); }
    public static Reply Take() { return Interlocked.Exchange(ref reply, null); }
    static void Tell(int kind, string words, double part) { Now = new State { Kind = kind, Words = words, Part = part }; N.PostMessageW(owner, App.WM_DATA, IntPtr.Zero, IntPtr.Zero); }
    static string[] Path_(Lang a, Lang b) { return a.Id == "en" ? new[] { "en" + b.Id } : b.Id == "en" ? new[] { a.Id + "en" } : new[] { a.Id + "en", "en" + b.Id }; } // tra due lingue diverse dall'inglese si passa dall'inglese
    static void Run() {
        while (true) {
            wake.WaitOne(); failed = false; var j = doing = want; if (j == null) continue;
            try {
                var way = Path_(j.From, j.To); if (!Ready(way, j)) { if (want != j) wake.Set(); continue; }
                bool gone = false; foreach (var k in new List<string>(nets.Keys)) if (Array.IndexOf(way, k) < 0) { nets[k].Dispose(); nets.Remove(k); gone = true; } if (gone) GC.Collect(); foreach (var k in way) if (!nets.ContainsKey(k)) nets[k] = Open(k);
                if (Now.Kind != 0) Tell(0, "", 0); string t = Turn(j.Text, way); Interlocked.Exchange(ref reply, new Reply { Of = j.Text, Text = t, From = j.From, To = j.To }); N.PostMessageW(owner, App.WM_DATA, IntPtr.Zero, IntPtr.Zero);
            } catch (OperationCanceledException) { } catch (Exception e) { if (want.From != j.From || want.To != j.To) { wake.Set(); continue; } Log.Write("traduttore: " + e.GetType().Name + " " + e.Message); failed = true; Tell(2, e is WebException ? "Non riesco a scaricare la lingua: controlla internet" : e is IOException || e is UnauthorizedAccessException ? "Non riesco a salvare la lingua: controlla lo spazio sul disco" : "Qualcosa non ha funzionato", 0); }
        }
    }

    // --- Testo: si traduce frase per frase, cosi' mentre si scrive si ricalcola solo l'ultima --------------------------
    public static string Turn(string text, string[] way) { var o = new StringBuilder(); string last = way[way.Length - 1]; bool dense = last.EndsWith("ja", StringComparison.Ordinal) || last.EndsWith("zh", StringComparison.Ordinal); foreach (var p in Split(text)) if (p.Key || !dense || p.Value != " " || o.Length == 0 || o[o.Length - 1] < 0x3000) o.Append(p.Key ? One(p.Value, way) : p.Value); return o.ToString(); } // in cinese e giapponese niente spazio tra le frasi
    static string One(string s, string[] way) {
        string k = string.Join(">", way) + "|" + s, r; if (known.TryGetValue(k, out r)) return r; if (doing != null && want != doing) throw new OperationCanceledException(); r = way[0].StartsWith("it", StringComparison.Ordinal) ? Slang.Plain(s) : s; if (way[0].StartsWith("it", StringComparison.Ordinal) && r.Length > 0 && char.IsLower(r[0])) r = char.ToUpper(r[0]) + r.Substring(1); // in chat si comincia in minuscolo, ma cosi' il modello capisce meno
        foreach (var w in way) r = nets[w].Translate(r);
        var fixed_ = Places(s); if (fixed_.Count > 0) { bool all = true; foreach (var p in fixed_) if (r.IndexOf(s.Substring(p.Key, p.Value), StringComparison.Ordinal) < 0) all = false; if (!all) { var o = new StringBuilder(); int at = 0; fixed_.Add(new KeyValuePair<int, int>(s.Length, 0)); foreach (var p in fixed_) { var l = new List<KeyValuePair<bool, string>>(); Piece(l, s.Substring(at, p.Key - at)); foreach (var q in l) o.Append(q.Key ? One(q.Value, way) : q.Value); o.Append(s, p.Key, p.Value); at = p.Key + p.Value; } r = o.ToString(); } } // un indirizzo e' uscito cambiato: si traduce intorno, lasciandolo com'era
        char z = s[s.Length - 1]; if ((char.IsLetterOrDigit(z) || z == ',') && r.Length > 1) { char q = r[r.Length - 1]; if ((q == '.' || q == '\u3002' || q == '\u0964') && r[r.Length - 2] != '.' && !(r.Length > 3 && r[r.Length - 3] == '.' && char.IsLetter(r[r.Length - 2]))) r = r.Substring(0, r.Length - 1); } // frase ancora a meta': niente punto finale inventato
        if (known.Count > 500) known.Clear(); return known[k] = r;
    }
    static List<KeyValuePair<int, int>> Places(string s) { var r = new List<KeyValuePair<int, int>>(); for (int i = 0; i < s.Length; i++) if (i == 0 || char.IsWhiteSpace(s[i - 1])) { int e = Address(s, i); if (e > i) { r.Add(new KeyValuePair<int, int>(i, e - i)); i = e; } } return r; }
    static readonly HashSet<string> shorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sig", "sigg", "sig.ra", "dott", "dr", "prof", "ing", "avv", "arch", "geom", "ecc", "es", "pag", "tel", "art", "n", "nr", "vs", "mr", "mrs", "ms", "st", "etc", "approx", "e.g", "i.e", "p.es", "a.c", "d.c", "sr", "sra", "bzw", "usw", "z.b" };
    // true = da tradurre, false = da lasciare com'e' (spazi, a capo, emoji).
    public static List<KeyValuePair<bool, string>> Split(string s) {
        var r = new List<KeyValuePair<bool, string>>(); int i = 0, from = 0; Action<int> cut = to => { if (to > from) Piece(r, s.Substring(from, to - from)); from = to; }; Action<int> keep = to => { r.Add(new KeyValuePair<bool, string>(false, s.Substring(i, to - i))); from = i = to; };
        while (i < s.Length) {
            char c = s[i]; if (c == '\n') { cut(i); keep(i + 1); continue; } int e = Emoji(s, i); if (e > i) { cut(i); while (e < s.Length && Emoji(s, e) > e) e = Emoji(s, e); keep(e); continue; }
            if ((i == 0 || char.IsWhiteSpace(s[i - 1])) && (e = Address(s, i)) > i) { i = e; continue; }
            if (c == '\u3002' || c == '\uFF01' || c == '\uFF1F' || c == '\u0964') { i++; while (i < s.Length && "\u3002\uFF01\uFF1F\u300D\u300F\u201D\uFF09".IndexOf(s[i]) >= 0) i++; cut(i); continue; }
            if (c == '.' || c == '!' || c == '?' || c == '\u2026' || c == '\u061F') {
                int k = i; while (k < s.Length && ".!?\u2026\u061F".IndexOf(s[k]) >= 0) k++; bool dot = k == i + 1 && c == '.'; while (k < s.Length && "\"'\u00BB\u201D\u2019)]".IndexOf(s[k]) >= 0) k++;
                if (k >= s.Length || char.IsWhiteSpace(s[k])) { int a = i; while (a > from && !char.IsWhiteSpace(s[a - 1])) a--; string w = s.Substring(a, i - a).TrimStart('(', '"', '\'', '\u201C', '\u00AB'); int n = k; while (n < s.Length && s[n] == ' ') n++; bool lower = n < s.Length && char.IsLower(s[n]); if (!dot || !(shorts.Contains(w) || w.Length == 1 && char.IsLetter(w[0]) || w.Length > 0 && w.Length < 3 && char.IsDigit(w[0]) && lower)) { i = k; cut(i); continue; } }
                i = k; continue;
            }
            i++;
        }
        cut(s.Length); return r;
    }
    static void Piece(List<KeyValuePair<bool, string>> r, string s) { // separa gli spazi intorno e spezza le frasi lunghissime
        int a = 0, b = s.Length; while (a < b && char.IsWhiteSpace(s[a])) a++; while (b > a && char.IsWhiteSpace(s[b - 1])) b--; if (a > 0) r.Add(new KeyValuePair<bool, string>(false, s.Substring(0, a))); string m = s.Substring(a, b - a);
        while (m.Length > 420) { int k = m.LastIndexOf(", ", 400, 300); if (k < 0) k = m.LastIndexOf(' ', 400, 300); if (k < 0) { k = 399; while (Lines.Glued(m, k + 1)) k--; } r.Add(new KeyValuePair<bool, string>(true, m.Substring(0, k + 1).TrimEnd())); if (m[k] == ' ' || k + 1 < m.Length && m[k + 1] == ' ') r.Add(new KeyValuePair<bool, string>(false, " ")); m = m.Substring(k + 1).TrimStart(); }
        bool word = false; foreach (char c in m) if (char.IsLetter(c) || c >= 0x900) { word = true; break; } if (m.Length > 0) r.Add(new KeyValuePair<bool, string>(word, m)); if (b < s.Length) r.Add(new KeyValuePair<bool, string>(false, s.Substring(b)));
    }
    static int Emoji(string s, int i) {
        char c = s[i]; bool e = c == 0xD83C || c == 0xD83D || c == 0xD83E || c >= 0x2600 && c <= 0x27BF || c >= 0x2B00 && c <= 0x2BFF || (c == '#' || c == '*' || c >= '0' && c <= '9') && i + 1 < s.Length && (s[i + 1] == 0x20E3 || s[i + 1] == 0xFE0F) || i + 1 < s.Length && s[i + 1] == 0xFE0F && !char.IsLetterOrDigit(c); if (!e) return i; i++; while (i < s.Length && Lines.Glued(s, i)) i++; return i;
    }
    static int Address(string s, int i) { // siti, email, @nomi, #etichette
        int e = i; while (e < s.Length && !char.IsWhiteSpace(s[e])) e++; string w = s.Substring(i, e - i); while (w.Length > 1 && ".,;:!?)\"'\u00BB\u201D".IndexOf(w[w.Length - 1]) >= 0) w = w.Substring(0, w.Length - 1); if (w.Length < 2) return i;
        int at = w.IndexOf('@'), sl = w.IndexOf('/'), dot = w.IndexOf('.'); bool yes = w.IndexOf("://", StringComparison.Ordinal) > 0 || w.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || at > 0 && w.IndexOf('.', at) > at || (w[0] == '@' || w[0] == '#') && char.IsLetterOrDigit(w[1]) || dot > 0 && sl > dot + 1 && char.IsLetter(w[dot + 1]) || w.Length > 3 && w[1] == ':' && w[2] == '\\'; return yes ? i + w.Length : i;
    }

    // --- Lingue sul disco -------------------------------------------------------------------------------------------------
    static string[] Info(string k) { var s = Array.Find(Models.All, m => m.StartsWith(k + " ", StringComparison.Ordinal)); if (s == null) throw new InvalidDataException("lingua " + k); return s.Split(' '); }
    static readonly string[] files = { "rete.bin", "lessico.bin", "pezzi.spm", "arrivo.spm" };
    static string Remote(string[] v, int i) { string k = v[0], n = i == 0 ? "model." + k + ".intgemm.alphas.bin" : i == 1 ? "lex.50.50." + k + ".s2t.bin" : (v.Length == 5 ? "" : i == 2 ? "src" : "trg") + "vocab." + k + ".spm"; return Models.FROM + k.Substring(0, 2) + "-" + k.Substring(2) + "/" + v[1] + "/exported/" + n + ".gz"; }
    static Neural Open(string k) {
        string d = Path.Combine(Dir, k), v = Path.Combine(d, files[2]), t = Path.Combine(d, files[3]); try { Directory.SetLastWriteTimeUtc(d, DateTime.UtcNow); } catch { } try { return new Neural(Path.Combine(d, files[0]), Path.Combine(d, files[1]), v, File.Exists(t) ? t : v); } catch (Exception e) { if (e is UnauthorizedAccessException || e is OutOfMemoryException || e is IOException && !(e is EndOfStreamException)) throw; Log.Write("lingua " + k + " rovinata: " + e.Message); try { Directory.Delete(d, true); } catch { } throw; } // al prossimo tentativo si riscarica
    }
    static bool Ready(string[] way, Job j) { // false: intanto e' stata scelta un'altra lingua
        long all = 0, got = 0; var need = new List<KeyValuePair<string[], int>>(); foreach (var k in way) { var v = Info(k); for (int i = 0; i + 2 < v.Length; i++) if (!File.Exists(Path.Combine(Dir, k, files[i]))) { need.Add(new KeyValuePair<string[], int>(v, i)); all += long.Parse(v[i + 2].Split(':')[0]); } } if (need.Count == 0) return true;
        string words = "Scarico " + (j.From.Id == "en" ? j.To : j.To.Id == "en" ? j.From : null == Missing(way, 0) ? j.To : null == Missing(way, 1) ? j.From : j.To).In + ", solo la prima volta \u00b7 " + Math.Round(all / 1e6) + " MB"; Tell(1, words, 0); int told = Environment.TickCount;
        try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(3072 | 12288); } catch (NotSupportedException) { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
        foreach (var n in need) {
            var v = n.Key; string d = Path.Combine(Dir, v[0]), f = Path.Combine(d, files[n.Value]), gz = f + ".gz"; var want_ = v[n.Value + 2].Split(':'); long size = long.Parse(want_[0]); Directory.CreateDirectory(d);
            for (int turn = 0; ; turn++) try {
                long part = 0; var q = (HttpWebRequest)WebRequest.Create(Remote(v, n.Value)); net = q; if (want.From != j.From || want.To != j.To) return false; q.UserAgent = "LiquidDock"; q.Timeout = 15000; q.ReadWriteTimeout = 15000; q.AllowAutoRedirect = false; q.KeepAlive = true; if (q.Proxy != null) q.Proxy.Credentials = CredentialCache.DefaultCredentials;
                using (var md = MD5.Create()) { using (var a = q.GetResponse()) using (var s = a.GetResponseStream()) using (var o = new FileStream(gz, FileMode.Create, FileAccess.Write, FileShare.None)) { if (((HttpWebResponse)a).StatusCode != HttpStatusCode.OK) throw new WebException("risposta " + ((HttpWebResponse)a).StatusCode); var b = new byte[65536]; int c; while ((c = s.Read(b, 0, b.Length)) > 0) { part += c; if (part > size) break; o.Write(b, 0, c); md.TransformBlock(b, 0, c, null, 0); if (want.From != j.From || want.To != j.To) return false; if (Environment.TickCount - told > 60) { told = Environment.TickCount; Tell(1, words, (got + part) / (double)all); } } } md.TransformFinalBlock(new byte[0], 0, 0); if (part != size || BitConverter.ToString(md.Hash).Replace("-", "").ToLowerInvariant() != want_[1]) throw new WebException("file diverso da quello atteso"); }
                string tmp = f + ".tmp"; using (var a = new GZipStream(File.OpenRead(gz), CompressionMode.Decompress)) using (var o = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { a.CopyTo(o, 65536); o.Flush(true); } if (!N.MoveFileExW(tmp, f, 1)) throw new IOException("spostamento non riuscito"); got += size; break;
            } catch (Exception e) { if (want.From != j.From || want.To != j.To) return false; if (!(e is WebException) && !(e is IOException) || turn >= 2) throw; Log.Write("riprovo " + v[0] + ": " + e.Message); Thread.Sleep(600 * (turn + 1)); } finally { foreach (var x in new[] { gz, f + ".tmp" }) try { File.Delete(x); } catch { } }
        }
        Prune(way); return true;
    }
    static string Missing(string[] way, int i) { return i < way.Length && Directory.Exists(Path.Combine(Dir, way[i])) && File.Exists(Path.Combine(Dir, way[i], files[0])) ? null : ""; }
    static void Prune(string[] way) { try { foreach (var d in Directory.GetDirectories(Dir)) if (Array.IndexOf(way, Path.GetFileName(d)) < 0 && (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d)).TotalDays > 120) Directory.Delete(d, true); } catch (Exception e) { Log.Write(e.Message); } } // lingue non usate da quattro mesi: si riscaricano se servono
    public static string Test(string text, string from, string to) { var a = Lang.Of(from); var b = Lang.Of(to); var way = Path_(a, b); want = new Job { From = a, To = b, Text = text }; Ready(way, want); foreach (var k in way) if (!nets.ContainsKey(k)) nets[k] = Open(k); return Turn(text, way); } // per le prove
}
