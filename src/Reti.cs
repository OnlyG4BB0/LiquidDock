using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

sealed class Net {
    public string Ssid, Profile = ""; public byte[] Raw; public int Quality, Auth, Cipher; public bool On, Known, Secure;
    public bool Simple { get { return !Secure || Auth == 4 || Auth == 7 || Auth == 9 || Auth == 10; } } // aperta, WPA, WPA2, WPA3 personali; le aziendali passano dalle impostazioni di Windows
    public bool NeedsKey { get { return Secure && Auth != 10; } }
}

// Reti Wi-Fi tramite le funzioni di sistema (wlanapi). Le password vanno solo a Windows, che le conserva cifrate: qui non si salvano ne' si registrano.
static class Wlan {
    const string D = "wlanapi";
    [DllImport(D)] static extern int WlanOpenHandle(int v, IntPtr r, out int n, out IntPtr h);
    [DllImport(D)] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr l);
    [DllImport(D)] static extern int WlanScan(IntPtr h, ref Guid g, IntPtr s, IntPtr i, IntPtr r);
    [DllImport(D)] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid g, int f, IntPtr r, out IntPtr l);
    [DllImport(D)] static extern int WlanConnect(IntPtr h, ref Guid g, ref CONN p, IntPtr r);
    [DllImport(D)] static extern int WlanDisconnect(IntPtr h, ref Guid g, IntPtr r);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int WlanSetProfile(IntPtr h, ref Guid g, int f, string xml, string sec, bool over, IntPtr r, out int reason);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int WlanDeleteProfile(IntPtr h, ref Guid g, string name, IntPtr r);
    [DllImport(D)] static extern void WlanFreeMemory(IntPtr p);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct CONN { public int mode; [MarshalAs(UnmanagedType.LPWStr)] public string profile; public IntPtr ssid, bssids; public int type, flags; }
    static IntPtr h; static Guid itf; static bool ok;

    static bool Ready() {
        if (ok) return true; int n; if (h == IntPtr.Zero && WlanOpenHandle(2, IntPtr.Zero, out n, out h) != 0) { h = IntPtr.Zero; return false; }
        IntPtr l; if (WlanEnumInterfaces(h, IntPtr.Zero, out l) != 0) return false; try { if (Marshal.ReadInt32(l) < 1) return false; var b = new byte[16]; Marshal.Copy((IntPtr)(l.ToInt64() + 8), b, 0, 16); itf = new Guid(b); return ok = true; } finally { WlanFreeMemory(l); }
    }
    public static void Scan() { if (Ready()) WlanScan(h, ref itf, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); }
    // Restituisce il codice di errore di Windows: 5 = la posizione e' disattivata, -1 = nessuna scheda Wi-Fi.
    public static int List(List<Net> r) {
        if (!Ready()) return -1; IntPtr l; int e = WlanGetAvailableNetworkList(h, ref itf, 0, IntPtr.Zero, out l); if (e != 0) { if (e != 5) ok = false; return e; }
        try {
            int c = Marshal.ReadInt32(l); for (int i = 0; i < c; i++) {
                long p = l.ToInt64() + 8 + 628L * i; int len = Math.Min(32, Marshal.ReadInt32((IntPtr)(p + 512))); if (len <= 0) continue; var raw = new byte[len]; Marshal.Copy((IntPtr)(p + 516), raw, 0, len); int f = Marshal.ReadInt32((IntPtr)(p + 620));
                var n = new Net { Ssid = Encoding.UTF8.GetString(raw), Raw = raw, Profile = Marshal.PtrToStringUni((IntPtr)p) ?? "", Quality = Marshal.ReadInt32((IntPtr)(p + 604)), Secure = Marshal.ReadInt32((IntPtr)(p + 608)) != 0, Auth = Marshal.ReadInt32((IntPtr)(p + 612)), Cipher = Marshal.ReadInt32((IntPtr)(p + 616)), On = (f & 1) != 0, Known = (f & 2) != 0 };
                var o = r.Find(q => q.Ssid == n.Ssid); if (o == null) r.Add(n); else { int best = Math.Max(o.Quality, n.Quality); if (n.On && !o.On || n.Known && !o.Known) { r.Remove(o); r.Add(n); o = n; } o.Quality = best; } // la stessa rete puo' comparire due volte
            }
        } finally { WlanFreeMemory(l); }
        r.Sort((a, b) => a.On != b.On ? (a.On ? -1 : 1) : a.Known != b.Known ? (a.Known ? -1 : 1) : a.Quality / 25 != b.Quality / 25 ? (b.Quality / 25).CompareTo(a.Quality / 25) : string.Compare(a.Ssid, b.Ssid, StringComparison.CurrentCultureIgnoreCase)); return 0;
    }
    public static bool KeyOk(string k) { if (k.Length == 64) { foreach (char c in k) if (!Uri.IsHexDigit(c)) return false; return true; } return k.Length >= 8 && k.Length <= 63; }
    static string Xml(Net n, string key) {
        string name = SecurityElement.Escape(n.Ssid), auth = !n.Secure ? "open" : n.Auth == 9 ? "WPA3SAE" : n.Auth == 10 ? "OWE" : n.Auth == 4 ? "WPAPSK" : "WPA2PSK", enc = !n.Secure ? "none" : n.Auth == 4 && n.Cipher == 2 ? "TKIP" : "AES";
        var s = new StringBuilder("<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + name + "</name><SSIDConfig><SSID><hex>" + BitConverter.ToString(n.Raw).Replace("-", "") + "</hex><name>" + name + "</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security><authEncryption><authentication>" + auth + "</authentication><encryption>" + enc + "</encryption><useOneX>false</useOneX></authEncryption>");
        if (n.NeedsKey) s.Append("<sharedKey><keyType>" + (key.Length == 64 ? "networkKey" : "passPhrase") + "</keyType><protected>false</protected><keyMaterial>" + SecurityElement.Escape(key) + "</keyMaterial></sharedKey>"); return s.Append("</security></MSM></WLANProfile>").ToString();
    }
    public static int Connect(Net n, string key, out bool created) {
        created = false; if (!Ready()) return -1; string prof = n.Profile; if (!n.Known || key != null) { int why; string x = Xml(n, key ?? ""); int e = WlanSetProfile(h, ref itf, 0, x, null, true, IntPtr.Zero, out why); if (e == 5) e = WlanSetProfile(h, ref itf, 2, x, null, true, IntPtr.Zero, out why); if (e != 0) return e; created = !n.Known; prof = n.Ssid; }
        var c = new CONN { mode = 0, profile = prof, type = 1 }; return WlanConnect(h, ref itf, ref c, IntPtr.Zero);
    }
    public static void Disconnect() { if (Ready()) WlanDisconnect(h, ref itf, IntPtr.Zero); }
    public static void Forget(string profile) { if (Ready() && profile.Length > 0) WlanDeleteProfile(h, ref itf, profile, IntPtr.Zero); }
}

static class Energy {
    [DllImport("powrprof")] static extern int PowerGetEffectiveOverlayScheme(out Guid g); [DllImport("powrprof")] static extern int PowerSetActiveOverlayScheme(Guid g);
    static readonly Guid[] m = { new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"), Guid.Empty, new Guid("ded574b5-45a0-4f42-8737-46345c09c238") }; // efficienza, equilibrata, prestazioni
    public static int Get() { Guid g; if (PowerGetEffectiveOverlayScheme(out g) != 0) return -1; int i = Array.IndexOf(m, g); return i < 0 ? 1 : i; }
    public static bool Set(int i) { return PowerSetActiveOverlayScheme(m[i]) == 0; }
}
