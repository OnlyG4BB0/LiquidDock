using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IMMDevice d); }
[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPolicyConfig { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }
[ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfig { }
[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAudioSessionManager2 { void a(); void b(); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e); }
[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
[ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAudioSessionControl2 { [PreserveSig] int GetState(out int s); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); void k(); [PreserveSig] int GetProcessId(out uint pid); [PreserveSig] int IsSystemSounds(); }
[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISimpleAudioVolume { [PreserveSig] int Set(float v, ref Guid c); [PreserveSig] int Get(out float v); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid c); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
[ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDeviceTopology { [PreserveSig] int GetConnectorCount(out uint n); [PreserveSig] int GetConnector(uint i, out IConnector c); }
[ComImport, Guid("9c2c4058-23f5-41de-877a-df3af236a09e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IConnector { void a(); void b(); void c(); void d(); void e(); void f(); void g(); [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id); }
[ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IKsControl { [PreserveSig] int KsProperty(ref KSPROP p, int n, IntPtr d, int dn, out int got); }
[StructLayout(LayoutKind.Sequential)] struct KSPROP { public Guid set; public uint id, flags; }

sealed class Speaker { public string Id, Name, Detail; public int Form; public bool On; }
sealed class Voice { public string Name, Exe; public float Vol; public bool Mute; public Img Icon; public readonly List<ISimpleAudioVolume> Out = new List<ISimpleAudioVolume>(); }

// Uscite audio, volume delle singole app e collegamento delle cuffie Bluetooth. Si usa solo dal thread di servizio del centro notifiche.
static class Sound {
    static Guid none = Guid.Empty; static readonly Dictionary<string, Img> icons = new Dictionary<string, Img>();
    static List<IMMDevice> Devices(int flow, int state) {
        var r = new List<IMMDevice>(); object en = new MMDeviceEnumerator(); IntPtr p; if (((IMMDeviceEnumerator)en).EnumAudioEndpoints(flow, state, out p) != 0 || p == IntPtr.Zero) return r; var c = (IMMDeviceCollection)Marshal.GetObjectForIUnknown(p); Marshal.Release(p); uint n; c.GetCount(out n); for (uint i = 0; i < n; i++) { IMMDevice d; if (c.Item(i, out d) == 0) r.Add(d); } return r;
    }
    static object Prop(IMMDevice d, string g, uint pid) {
        IPropertyStore s; if (d.OpenPropertyStore(0, out s) != 0) return null; try { var k = new PKEY { id = new Guid(g), pid = pid }; PROPVAR v; if (s.GetValue(ref k, out v) != 0) return null; object o = v.vt == 31 && v.p != IntPtr.Zero ? (object)Marshal.PtrToStringUni(v.p) : v.vt == 19 ? (object)(int)(v.p.ToInt64() & 0xFFFFFFFF) : null; N.PropVariantClear(ref v); return o; } finally { Marshal.ReleaseComObject(s); }
    }
    public static List<Speaker> Speakers() {
        var r = new List<Speaker>(); IMMDevice def; string on = ""; if (((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out def) == 0 && def != null) def.GetId(out on);
        foreach (var d in Devices(0, 1)) { string id; if (d.GetId(out id) != 0) continue; var f = Prop(d, "1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0); r.Add(new Speaker { Id = id, On = id == on, Name = Prop(d, "a45c254e-df1c-4efd-8020-67d146a850e0", 2) as string ?? "Uscita audio", Detail = Prop(d, "b3f8fa53-0004-438e-9003-51a46e139bfc", 6) as string ?? "", Form = f is int ? (int)f : -1 }); }
        r.Sort((a, b) => string.Compare(a.Name + a.Detail, b.Name + b.Detail, StringComparison.CurrentCulture)); return r;
    }
    public static void Use(string id) { var p = (IPolicyConfig)new PolicyConfig(); for (int role = 0; role < 3; role++) p.SetDefaultEndpoint(id, role); }
    public static List<Voice> Voices() {
        var r = new List<Voice>(); IMMDevice d; if (((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null) return r; var g = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"); object o; if (d.Activate(ref g, 23, IntPtr.Zero, out o) != 0) return r; IAudioSessionEnumerator e; if (((IAudioSessionManager2)o).GetSessionEnumerator(out e) != 0) return r; int n; e.GetCount(out n);
        for (int i = 0; i < n; i++) {
            object s; if (e.GetSession(i, out s) != 0) continue; var c = s as IAudioSessionControl2; var v = s as ISimpleAudioVolume; int st; uint pid; if (c == null || v == null || c.GetState(out st) != 0 || st == 2 || c.IsSystemSounds() == 0) continue; c.GetProcessId(out pid); string exe = Shell.ExeOfPid(pid); if (exe.Length == 0) continue;
            var q = r.Find(z => string.Equals(z.Exe, exe, StringComparison.OrdinalIgnoreCase)); if (q == null) { q = new Voice { Exe = exe, Name = Shell.Describe(exe) }; v.Get(out q.Vol); v.GetMute(out q.Mute); Img im; if (!icons.TryGetValue(exe, out im)) icons[exe] = im = Icons.App(exe, App.Dip(30), 0, App.Dark); q.Icon = im; r.Add(q); } q.Out.Add(v);
        }
        r.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase)); return r;
    }
    public static void Volume(Voice v, float x) { foreach (var o in v.Out) { o.Set(x, ref none); if (x > 0) o.SetMute(false, ref none); } }
    // Chiede al driver audio Bluetooth di collegare o scollegare le cuffie con questo indirizzo.
    public static bool Bluetooth(string address, bool connect) {
        string a = address.Replace(":", "").ToLowerInvariant(); bool done = false; if (a.Length != 12) return false; var en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); var tried = new HashSet<string>();
        foreach (int flow in new[] { 0, 1 }) foreach (var d in Devices(flow, 15)) {
            try {
                var gt = new Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"); object o; if (d.Activate(ref gt, 23, IntPtr.Zero, out o) != 0) continue; IConnector c; string id; if (((IDeviceTopology)o).GetConnector(0, out c) != 0 || c.GetDeviceIdConnectedTo(out id) != 0 || id == null || id.ToLowerInvariant().IndexOf(a) < 0 || !tried.Add(id)) continue;
                IMMDevice f; if (en.GetDevice(id, out f) != 0) continue; var gk = new Guid("28F54685-06FD-11D2-B27A-00A0C9223196"); if (f.Activate(ref gk, 23, IntPtr.Zero, out o) != 0) continue; var p = new KSPROP { set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), id = connect ? 0u : 1u, flags = 1 }; int got; if (((IKsControl)o).KsProperty(ref p, Marshal.SizeOf(typeof(KSPROP)), IntPtr.Zero, 0, out got) >= 0) done = true;
            } catch (Exception e) { Log.Write("bluetooth: " + e.Message); }
        }
        return done;
    }
}
