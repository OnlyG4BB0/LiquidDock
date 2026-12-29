using System;
using System.Runtime.InteropServices;
using System.Text;

[StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; public POINT(int a, int b) { x = a; y = b; } }
[StructLayout(LayoutKind.Sequential)] struct SIZE { public int w, h; public SIZE(int a, int b) { w = a; h = b; } }
[StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
[StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; }
[StructLayout(LayoutKind.Sequential)] unsafe struct LAYERED { public int cb; public IntPtr dst; public POINT* to; public SIZE* size; public IntPtr src; public POINT* from; public uint key; public BLEND* blend; public uint flags; public RECT* dirty; }
[StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, fmt; }
[StructLayout(LayoutKind.Sequential)] struct BMI { public int sz, w, h; public short planes, bpp; public int comp, img, xp, yp, used, imp, c0; }
[StructLayout(LayoutKind.Sequential)] struct BITMAP { public int type, w, h, stride; public short planes, bpp; public IntPtr bits; }
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public uint style; public N.WndProc proc; public int cbc, cbw; public IntPtr inst, icon, cursor, bg; public string menu, name; }
[StructLayout(LayoutKind.Sequential)] struct TRACK { public int cb; public uint flags; public IntPtr h; public uint time; }
[StructLayout(LayoutKind.Sequential)] struct KBHOOK { public uint vk, scan, flags, time; public IntPtr extra; }
[StructLayout(LayoutKind.Sequential)] struct COPYDATA { public IntPtr id; public int cb; public IntPtr p; }
[StructLayout(LayoutKind.Sequential)] struct APPBAR { public int cb; public IntPtr h; public uint msg, edge; public RECT rc; public IntPtr l; }
[StructLayout(LayoutKind.Sequential)] struct POWER { public byte ac, flag, pct, saver; public int life, full; }
[StructLayout(LayoutKind.Sequential)] struct RECYCLE { public int cb; public long size, count; }
[StructLayout(LayoutKind.Sequential)] struct PKEY { public Guid id; public uint pid; }
[StructLayout(LayoutKind.Sequential)] struct PROPVAR { public ushort vt, a, b, c; public IntPtr p, q; }
[StructLayout(LayoutKind.Sequential)] struct MONITOR { public int cb; public RECT mon, work; public uint flags; }
[StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT64 {
    [FieldOffset(0)] public uint type; [FieldOffset(8)] public ushort vk; [FieldOffset(10)] public ushort scan;
    [FieldOffset(12)] public uint flags; [FieldOffset(16)] public uint time; [FieldOffset(24)] public IntPtr extra;
}
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SHEXEC {
    public int cb; public uint mask; public IntPtr h; public string verb, file, args, dir; public int show; public IntPtr inst, idl; public string cls; public IntPtr key; public uint hot; public IntPtr icon, proc;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct STARTUP { public int cb; public string r1, desk, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public IntPtr r3, i, o, e; }
[StructLayout(LayoutKind.Sequential)] struct PROCINFO { public IntPtr p, t; public uint pid, tid; }

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ICONINFOEX { public int cb, icon, hx, hy; public IntPtr mask, color; public ushort id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string module; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; }

[StructLayout(LayoutKind.Sequential)] struct PIDNAME { public IntPtr pid; public ushort len, max; public IntPtr name; }

static class N {
    public delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);

    const string U = "user32", G = "gdi32", K = "kernel32", S = "shell32";
    [DllImport(U, CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassW(ref WNDCLASS c);
    [DllImport(U, CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateWindowExW(uint ex, string c, string n, uint st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport(U)] public static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport(U)] public static extern bool DestroyWindow(IntPtr h);
    [DllImport(U)] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport(U)] public static extern bool ShowWindowAsync(IntPtr h, int c);
    [DllImport(U)] public static extern bool IsWindow(IntPtr h);
    [DllImport(U)] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport(U)] public static extern bool IsIconic(IntPtr h);
    [DllImport(U)] public static extern bool IsZoomed(IntPtr h);
    [DllImport(U)] public static extern int GetSystemMetrics(int i);
    [DllImport(U)] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport(U)] public static extern uint GetDpiForSystem();
    [DllImport(U)] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport(U)] public static extern bool PeekMessageW(out MSG m, IntPtr h, uint a, uint b, uint r);
    [DllImport(U)] public static extern int GetMessageW(out MSG m, IntPtr h, uint a, uint b);
    [DllImport(U)] public static extern bool WaitMessage();
    [DllImport(U)] public static extern bool TranslateMessage(ref MSG m);
    [DllImport(U)] public static extern IntPtr DispatchMessageW(ref MSG m);
    [DllImport(U)] public static extern void PostQuitMessage(int c);
    [DllImport(U, SetLastError = true)] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport(U)] public static extern bool UpdateLayeredWindowIndirect(IntPtr h, ref LAYERED u);
    [DllImport(U)] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr d, ref POINT p, ref SIZE s, IntPtr sd, ref POINT sp, uint k, ref BLEND b, uint f);
    [DllImport(U)] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint k, byte a, uint f);
    [DllImport(U)] public static extern IntPtr GetDC(IntPtr h);
    [DllImport(U)] public static extern int ReleaseDC(IntPtr h, IntPtr d);
    [DllImport(U)] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, string n);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowExW(IntPtr p, IntPtr a, string c, string n);
    [DllImport(U)] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport(U)] public static extern bool SendNotifyMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport(U)] public static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
    [DllImport(U)] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport(U)] public static extern int GetWindowTextLengthW(IntPtr h);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport(U)] public static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport(U, EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport(U)] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport(U)] public static extern IntPtr GetForegroundWindow();
    [DllImport(U)] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport(U)] public static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport(U)] public static extern IntPtr GetShellWindow();
    [DllImport(U)] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport(U)] public static extern bool GetCursorPos(out POINT p);
    [DllImport(U)] public static extern IntPtr SetCapture(IntPtr h);
    [DllImport(U)] public static extern bool ReleaseCapture();
    [DllImport(U)] public static extern bool TrackMouseEvent(ref TRACK t);
    [DllImport(U)] public static extern IntPtr LoadCursorW(IntPtr i, IntPtr n);
    [DllImport(U)] public static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr p);
    [DllImport(U)] public static extern bool KillTimer(IntPtr h, IntPtr id);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string s);
    [DllImport(U)] public static extern bool RegisterShellHookWindow(IntPtr h);
    [DllImport(U)] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEventProc p, uint pid, uint tid, uint f);
    [DllImport(U)] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport(U, SetLastError = true)] public static extern IntPtr SetWindowsHookExW(int id, HookProc p, IntPtr m, uint t);
    [DllImport(U)] public static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
    [DllImport(U)] public static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport(U)] public static extern uint SendInput(uint n, INPUT64[] i, int cb);
    [DllImport(U)] public static extern short GetAsyncKeyState(int k);
    [DllImport(U)] public static extern short GetKeyState(int k);
    [DllImport(U)] public static extern bool PostThreadMessageW(uint t, uint m, IntPtr w, IntPtr l);
    [DllImport(U)] public static extern IntPtr CopyIcon(IntPtr i);
    [DllImport(U)] public static extern bool DestroyIcon(IntPtr i);
    [DllImport(U)] public static extern bool DrawIconEx(IntPtr d, int x, int y, IntPtr i, int w, int h, uint s, IntPtr b, uint f);
    [DllImport(U)] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport(U)] public static extern bool GetMonitorInfoW(IntPtr m, ref MONITOR i);
    [DllImport(U)] public static extern bool LockWorkStation();
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int DrawTextW(IntPtr d, string s, int n, ref RECT r, uint f);
    [DllImport(U)] public static extern bool IsHungAppWindow(IntPtr h);
    [DllImport(U)] public static extern IntPtr LoadIconW(IntPtr i, IntPtr n);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern bool GetIconInfoExW(IntPtr h, ref ICONINFOEX i);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern uint PrivateExtractIconsW(string f, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint n, uint flags);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern IntPtr LoadImageW(IntPtr inst, string name, uint type, int cx, int cy, uint f);
    [DllImport(K, CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibraryExW(string f, IntPtr r, uint flags);
    [DllImport(K)] public static extern bool FreeLibrary(IntPtr h);
    [DllImport(U)] public static extern bool OpenClipboard(IntPtr h);
    [DllImport(U)] public static extern bool CloseClipboard();
    [DllImport(U)] public static extern IntPtr GetClipboardData(uint f);
    [DllImport(U)] public static extern IntPtr SetClipboardData(uint f, IntPtr h);
    [DllImport(U)] public static extern bool EmptyClipboard();
    [DllImport(U)] public static extern uint EnumClipboardFormats(uint f);
    [DllImport(U)] public static extern uint GetClipboardSequenceNumber();
    [DllImport(U)] public static extern IntPtr GetClipboardOwner();
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormatW(string s);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern int GetClipboardFormatNameW(uint f, StringBuilder s, int n);
    [DllImport(U)] public static extern IntPtr SetCursor(IntPtr c);
    [DllImport(K)] public static extern IntPtr GlobalAlloc(uint f, IntPtr n);
    [DllImport(K)] public static extern IntPtr GlobalFree(IntPtr h);
    [DllImport(K)] public static extern IntPtr GlobalSize(IntPtr h);
    [DllImport(K)] public static extern IntPtr GlobalLock(IntPtr h);
    [DllImport(K)] public static extern bool GlobalUnlock(IntPtr h);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern bool SetWindowTextW(IntPtr h, string s);
    [DllImport(U)] public static extern bool SystemParametersInfoW(uint a, uint b, out int v, uint f);
    [DllImport(U)] public static extern uint GetDoubleClickTime();
    [DllImport(U)] public static extern IntPtr GetLastActivePopup(IntPtr h);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern bool SetPropW(IntPtr h, string n, IntPtr v);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern IntPtr GetPropW(IntPtr h, string n);
    [DllImport(U)] public static extern IntPtr GetTaskmanWindow();
    [DllImport(U)] public static extern bool InSendMessage();
    [DllImport(U)] public static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport(K, CharSet = CharSet.Unicode)] public static extern int GetApplicationUserModelId(IntPtr p, ref int n, StringBuilder s);

    [DllImport(G)] public static extern IntPtr CreateCompatibleDC(IntPtr d);
    [DllImport(G)] public static extern bool DeleteDC(IntPtr d);
    [DllImport(G)] public static extern IntPtr CreateDIBSection(IntPtr d, ref BMI b, uint u, out IntPtr bits, IntPtr s, uint o);
    [DllImport(G)] public static extern IntPtr SelectObject(IntPtr d, IntPtr o);
    [DllImport(G)] public static extern bool DeleteObject(IntPtr o);
    [DllImport(G)] public static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint r);
    [DllImport(G)] public static extern bool GdiFlush();
    [DllImport(G)] public static extern int GetObjectW(IntPtr o, int n, out BITMAP b);
    [DllImport(G)] public static extern int GetDIBits(IntPtr d, IntPtr b, uint s, uint n, uint[] bits, ref BMI i, uint u);
    [DllImport(G, CharSet = CharSet.Unicode)] public static extern IntPtr CreateFontW(int h, int w, int e, int o, int wt, uint i, uint u, uint s, uint cs, uint op, uint cp, uint q, uint pf, string n);
    [DllImport(G, CharSet = CharSet.Unicode)] public static extern bool GetTextExtentExPointW(IntPtr d, string s, int n, int max, out int fit, int[] dx, out SIZE z);
    [DllImport(G)] public static extern uint SetTextColor(IntPtr d, uint c);
    [DllImport(G)] public static extern int SetBkMode(IntPtr d, int m);

    [DllImport(K)] public static extern IntPtr GetCurrentProcess();
    [DllImport(K)] public static extern uint GetCurrentThreadId();
    [DllImport(K)] public static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr a, IntPtr b);
    [DllImport(K, SetLastError = true)] public static extern IntPtr OpenProcess(uint a, bool i, uint pid);
    [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr env, string dir, ref STARTUP s, out PROCINFO p);
    [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool MoveFileExW(string a, string b, uint f);
    [DllImport("advapi32")] public static extern bool OpenProcessToken(IntPtr p, uint a, out IntPtr t);
    [DllImport("advapi32")] public static extern bool GetTokenInformation(IntPtr t, int c, out int v, int n, out int r);
    [DllImport(K)] public static extern bool CloseHandle(IntPtr h);
    [DllImport(K, CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(IntPtr h, uint f, StringBuilder s, ref int n);
    [DllImport(K)] public static extern bool GetSystemPowerStatus(out POWER p);
    [DllImport(K, EntryPoint = "RtlZeroMemory")] public static extern unsafe void Zero(void* p, IntPtr n);
    [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateFileW(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
    [DllImport(K, SetLastError = true)] public static extern bool DeviceIoControl(IntPtr h, uint c, byte[] i, int ni, byte[] o, int no, out int r, IntPtr ov);
    [DllImport(K, CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string n);

    [DllImport("ntdll")] public static extern int NtQuerySystemInformation(int kind, ref PIDNAME q, int n, IntPtr r);
    [DllImport(K, CharSet = CharSet.Unicode)] public static extern uint QueryDosDeviceW(string d, StringBuilder s, int n);
    [DllImport("dwmapi")] public static extern int DwmFlush();
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
    [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")] public static extern int DwmGetRect(IntPtr h, int a, out RECT v, int n);
    [DllImport(U)] public static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, uint f);
    [DllImport(K)] public static extern IntPtr OpenThread(uint a, bool i, uint t);
    [DllImport(K)] public static extern int GetThreadDescription(IntPtr t, out IntPtr s);
    [DllImport(K)] public static extern IntPtr LocalFree(IntPtr p);
    [DllImport("wtsapi32")] public static extern bool WTSRegisterSessionNotification(IntPtr h, uint f);
    [DllImport("powrprof")] public static extern bool SetSuspendState(bool hib, bool force, bool wake);

    [DllImport(S)] public static extern IntPtr SHAppBarMessage(uint m, ref APPBAR d);
    [DllImport(S, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool ShellExecuteExW(ref SHEXEC e);
    [DllImport(S, CharSet = CharSet.Unicode)] public static extern int SHQueryRecycleBinW(string p, ref RECYCLE r);
    [DllImport(S, CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBinW(IntPtr h, string p, uint f);
    [DllImport(S)] public static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore s);
    [DllImport(S, CharSet = CharSet.Unicode)] public static extern int SHGetPropertyStoreFromParsingName(string p, IntPtr b, uint f, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore s);
    [DllImport(S, CharSet = CharSet.Unicode)] public static extern int SHCreateItemFromParsingName(string p, IntPtr b, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem s);
    [DllImport("ole32")] public static extern int PropVariantClear(ref PROPVAR v);

    public static readonly IntPtr TOP = (IntPtr)(-1);
    public static int Lo(IntPtr v) { return (short)(v.ToInt64() & 0xFFFF); }
    public static int Hi(IntPtr v) { return (short)((v.ToInt64() >> 16) & 0xFFFF); }
    public static IntPtr Pack(int lo, int hi) { return (IntPtr)(int)(((uint)(hi & 0xFFFF) << 16) | (uint)(lo & 0xFFFF)); }
    public static string Cls(IntPtr h) { var s = new StringBuilder(128); GetClassNameW(h, s, 128); return s.ToString(); }
    public static string Title(IntPtr h) { int n = GetWindowTextLengthW(h); if (n <= 0) return ""; var s = new StringBuilder(n + 1); GetWindowTextW(h, s, n + 1); return s.ToString(); }
}

[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItem {
    [PreserveSig] int BindToHandler(IntPtr bc, ref Guid bhid, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o);
    [PreserveSig] int GetParent(out IShellItem p);
    [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
    [PreserveSig] int GetAttributes(uint mask, out uint a);
    [PreserveSig] int Compare(IShellItem o, uint hint, out int order);
}
[ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE s, uint flags, out IntPtr bmp); }
[ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IEnumShellItems { [PreserveSig] int Next(uint n, out IShellItem i, out uint got); [PreserveSig] int Skip(uint n); [PreserveSig] int Reset(); [PreserveSig] int Clone(out IEnumShellItems e); }
[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PKEY k); [PreserveSig] int GetValue(ref PKEY k, out PROPVAR v); [PreserveSig] int SetValue(ref PKEY k, ref PROPVAR v); [PreserveSig] int Commit(); }
[ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellLinkW { [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, IntPtr fd, uint f); }
[ComImport, Guid("0000010b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPersistFile { void GetClassID(out Guid g); [PreserveSig] int IsDirty(); [PreserveSig] int Load([MarshalAs(UnmanagedType.LPWStr)] string f, uint m); }
[ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int f, int m, out IntPtr c); [PreserveSig] int GetDefaultAudioEndpoint(int f, int r, out IMMDevice d); [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int m, out IPropertyStore s); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); [PreserveSig] int GetState(out int s); }
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume {
    [PreserveSig] int Reg(IntPtr p); [PreserveSig] int Unreg(IntPtr p); [PreserveSig] int Channels(out uint n);
    [PreserveSig] int SetDb(float v, ref Guid c); [PreserveSig] int SetScalar(float v, ref Guid c);
    [PreserveSig] int GetDb(out float v); [PreserveSig] int GetScalar(out float v);
    [PreserveSig] int SetChDb(uint c, float v, ref Guid g); [PreserveSig] int SetChScalar(uint c, float v, ref Guid g);
    [PreserveSig] int GetChDb(uint c, out float v); [PreserveSig] int GetChScalar(uint c, out float v);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid c); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
}
