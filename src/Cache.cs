using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Icone, nomi e collegamenti gia' pronti su disco. Li prepara un processo di servizio (--icone) che poi si chiude:
// leggere le icone carica in memoria decine di MB di componenti di Windows, che cosi' non restano nel Dock.
static class Cache {
    const string VER = "3"; static readonly UTF8Encoding utf = new UTF8Encoding(false);
    static string Dir { get { return Path.Combine(Log.Dir, "cache"); } }
    static string F(string key, string ext) { ulong h = 14695981039346656037; foreach (char c in key.ToLowerInvariant() + "|" + VER) h = (h ^ c) * 1099511628211; return Path.Combine(Dir, h.ToString("x16") + ext); }
    static string Key(string t, int s, int b, bool d) { return t + "|" + s + "|" + b + "|" + d; }

    public static Img Load(string target, int size, int small, bool dark) {
        try {
            string f = F(Key(target, size, small, dark), ".ico32"); if (!File.Exists(f)) return null; var raw = File.ReadAllBytes(f); if (raw.Length != 4 * (size * size + small * small)) return null;
            var m = new Img { S = size, P = new uint[size * size] }; Buffer.BlockCopy(raw, 0, m.P, 0, 4 * size * size); if (small > 0) { m.SmallS = small; m.Small = new uint[small * small]; Buffer.BlockCopy(raw, 4 * size * size, m.Small, 0, 4 * small * small); } return m;
        } catch { return null; }
    }
    public static bool Stale(string target, int size, int small, bool dark) { try { string f = F(Key(target, size, small, dark), ".ico32"); if (!File.Exists(f)) return true; var t = File.GetLastWriteTimeUtc(f); return (DateTime.UtcNow - t).TotalDays > 20 || (target.Length > 3 && target[1] == ':' && File.Exists(target) && File.GetLastWriteTimeUtc(target) > t); } catch { return false; } }
    public static void Save(string target, int small, bool dark, Img m) { var raw = new byte[4 * (m.S * m.S + small * small)]; Buffer.BlockCopy(m.P, 0, raw, 0, 4 * m.S * m.S); if (small > 0 && m.Small != null) Buffer.BlockCopy(m.Small, 0, raw, 4 * m.S * m.S, 4 * small * small); Write(F(Key(target, m.S, small, dark), ".ico32"), raw); }
    static void Write(string f, byte[] b) { try { Directory.CreateDirectory(Dir); string t = f + "." + System.Diagnostics.Process.GetCurrentProcess().Id; File.WriteAllBytes(t, b); if (!N.MoveFileExW(t, f, 1)) File.Delete(t); } catch (Exception e) { Log.Write("cache: " + e.Message); } }

    // Informazioni testuali: nome, eseguibile e identificativo di un pin o di un'app.
    public static string[] Info(string key) { try { string f = F("info|" + key, ".txt"); return File.Exists(f) ? File.ReadAllText(f, utf).Split('\n') : null; } catch { return null; } }
    public static bool Partial(string key) { var v = Info(key); return v == null || v.Length < 4; } // le versioni fino alla 1.2 non salvavano se l'app puo' partire come amministratore
    public static bool Admin(string key) { var v = Info(key); return v != null && v.Length > 3 && v[3] == "1"; }
    static void SaveInfo(string key, params string[] v) { Write(F("info|" + key, ".txt"), utf.GetBytes(string.Join("\n", v))); }

    public static List<AppEntry> Apps() { var r = new List<AppEntry>(); var v = Info("elenco app"); if (v != null) foreach (var l in v) { var p = l.Split('\t'); if (p.Length == 3) r.Add(new AppEntry { Id = p[0], Name = p[1], Extra = p[2] == "1" }); } return r; }
    public static void SaveApps(List<AppEntry> a) { var l = new List<string>(); foreach (var e in a) l.Add(e.Id + "\t" + e.Name.Replace('\t', ' ').Replace('\n', ' ') + "\t" + (e.Extra ? "1" : "0")); SaveInfo("elenco app", l.ToArray()); }

    static int asked;
    public static void Ask(List<string> lines) { // avvia il processo di servizio
        if (lines.Count == 0) return; try { Directory.CreateDirectory(Dir); string f = Path.Combine(Dir, "richiesta" + System.Diagnostics.Process.GetCurrentProcess().Id + "-" + asked++ + ".txt"); File.WriteAllLines(f, lines, utf); Shell.Self("--icone \"" + f + "\""); } catch (Exception e) { Log.Write(e); }
    }
    public static string Line(string target, string alt, int size, int small, bool dark) { return target + "\t" + alt + "\t" + size + "\t" + small + "\t" + (dark ? 1 : 0); }

    // Corpo del processo di servizio.
    public static int Serve(string file) {
        var lines = File.ReadAllLines(file, utf); try { File.Delete(file); } catch { } System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
        IntPtr dock = N.FindWindowW("LiquidDock", null);
        foreach (var l in lines) {
            try {
                var p = l.Split('\t'); if (p[0] == "TUTTE") { All(int.Parse(p[2]), p[4] == "1"); continue; } string t = p[0]; int s = int.Parse(p[2]), b = int.Parse(p[3]); bool d = p[4] == "1"; Describe(t);
                if (s > 0) { string real = t.StartsWith("cestino|") ? "shell:RecycleBinFolder" : t; var m = t == "launcher" ? Icons.Launchpad(s, b, d) : Icons.App(real, s, b, d) ?? (p[1].Length > 0 ? Icons.App(p[1], s, b, d) : null); if (m != null) Save(t, b, d, m); }
                if (dock != IntPtr.Zero) N.PostMessageW(dock, App.WM_ICONS, (IntPtr)1, IntPtr.Zero);
            } catch (Exception e) { Log.Write("icona " + l + ": " + e.Message); }
        }
        return 0;
    }
    static void Describe(string t) {
        const string A = @"shell:AppsFolder\"; if (t == "launcher" || t.StartsWith("cestino|")) return;
        if (t.StartsWith(A, StringComparison.OrdinalIgnoreCase)) { var i = Icons.Item(t); string n = i == null ? "" : Icons.Name(i, 0) ?? ""; if (i != null) Marshal.ReleaseComObject(i); string exe2 = i == null ? "" : Shell.TargetOf(t); SaveInfo(t, n, exe2.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe2 : "", t.Substring(A.Length), i != null && Shell.CanAdmin(t) ? "1" : "0"); return; }
        if (!File.Exists(t)) return; string exe = t, id = "", name; if (t.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { Shell.Link(t, out exe, out id); name = Path.GetFileNameWithoutExtension(t); } else name = Shell.Describe(t); SaveInfo(t, name, exe, id, Shell.CanAdmin(t) ? "1" : "0");
    }
    public static void All(int size, bool dark) { var a = Launcher.Enumerate(); SaveApps(a); foreach (var e in a) { string t = @"shell:AppsFolder\" + e.Id; if (!Stale(t, size, 0, dark)) continue; var m = Icons.App(t, size, 0, dark); if (m != null) Save(t, 0, dark, m); } Clean(); }
    static void Clean() { try { foreach (var f in Directory.GetFiles(Dir)) if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays > 45) File.Delete(f); } catch { } }
}
