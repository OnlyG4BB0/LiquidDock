using System;

// Riquadro di vetro per volume e luminosita', al posto di quello di Windows. Si puo' anche trascinare.
sealed class Osd : GlassWindow {
    int kind; double shown, value; Spring vis, bump; bool mute, drag; int until, restY; public Action<int, double> Set;
    public Osd() { Make("LiquidDockVolume", false); }
    public void Pop(int k, double v, bool m, int bottom) { // k: 0 volume, 1 luminosita'
        v = Math.Max(0, Math.Min(1, v)); if (!Visible || k != kind) shown = v; if (k == kind && Visible && v == value && (v >= 1 || v <= 0)) bump.V += 7; kind = k; value = v; mute = m; int p = App.Dip(24), w = App.Dip(252), h = App.Dip(46); until = Environment.TickCount + 1700; restY = bottom - h - p;
        if (!Visible) { vis = new Spring { X = App.Offscreen ? 1 : 0, To = 1 }; bump = new Spring(); Pose(); Place((App.Screen.l + App.Screen.r - w) / 2 - p, restY, w + 2 * p, h + 2 * p); Bd.Region(X + p, restY + p, w, h, Math.Max(1, App.Dip(2))); PivX = W / 2.0; PivY = H - p; Show(); }
        if (!App.Offscreen) { N.SetTimer(Hwnd, (IntPtr)1, 1750, IntPtr.Zero); N.SetWindowPos(Hwnd, N.TOP, 0, 0, 0, 0, 0x13); } Dirty = true;
    }
    void Pose() { Fade = Math.Min(1, Math.Max(0, vis.X) * 1.5); Zoom = .84 + .16 * vis.X + .035 * bump.X; } // al massimo o al minimo da' un piccolo colpetto
    public override bool Animate(double dt) {
        bool stay = drag || until - Environment.TickCount > 0; vis.To = stay ? 1 : 0; bool a = vis.Step(dt, stay ? 480 : 300, stay ? .72 : 1); a |= bump.Step(dt, 700, .45); if (a) Pose();
        if (shown != value) { shown += (value - shown) * (1 - Math.Exp(-26 * dt)); if (!App.Motion || Math.Abs(value - shown) < .002) shown = value; a = Dirty = true; }
        if (!stay && vis.X < .03) { Hide(); Drop(); return false; } return a;
    }
    int P { get { return App.Dip(24); } } double TrackX { get { return P + App.Dip(50); } } double TrackW { get { return W - 2 * P - App.Dip(50) - App.Dip(56); } }
    protected override void Paint() {
        int w = W - 2 * P, h = H - 2 * P; uint ink = App.Ink; Draw.Shadow(Cv, P, P, w, h, h / 2.0, P - 1, App.Dip(4), .34); var s = Shape.Get(h / 2.0, h * .30, h * .40, Math.Max(1.1, App.Scale), (h + 1) / 2); Draw.Glass(Cv, P, P, w, h, s, Bd, X + P, Y + P, Tint.Make(App.Dark, Bd.Luma, 1.15), 1);
        double cy = P + h / 2.0, th = App.Dip(drag ? 9 : 7), v = mute ? 0 : shown; string g = kind == 1 ? "\uE706" : mute || value < .005 ? "\uE74F" : value < .34 ? "\uE993" : value < .67 ? "\uE994" : "\uE995";
        var ic = Text.Get(g, Text.ICON, App.Dip(19), 400); if (ic != null) Draw.Text(Cv, ic, P + App.Dip(27) - ic.W / 2, (int)(cy - ic.H / 2.0), ink, .97);
        Draw.Round(Cv, TrackX, cy - th / 2, TrackW, th, th / 2, ink, .22); if (v > .004) Draw.Round(Cv, TrackX, cy - th / 2, Math.Max(th, TrackW * v), th, th / 2, App.Dark ? 0xFFFFFFu : 0x15171Cu, .96);
        var t = Text.Get(mute ? "Muto" : Math.Round(value * 100).ToString(), Text.UI, App.Dip(14), 600); if (t != null) Draw.Text(Cv, t, (int)(W - P - App.Dip(29) - t.W / 2.0), (int)(cy - t.H / 2.0), ink, .97);
    }
    void Drag(IntPtr l) { value = Math.Max(0, Math.Min(1, (N.Lo(l) - TrackX) / TrackW)); mute = false; until = Environment.TickCount + 1700; if (Set != null) Set(kind, value); Dirty = true; }
    protected override IntPtr On(uint m, IntPtr w, IntPtr l) {
        switch (m) {
            case 0x21: return (IntPtr)3;
            case 0x113: N.KillTimer(Hwnd, w); Dirty = true; return IntPtr.Zero;
            case 0x201: drag = true; N.SetCapture(Hwnd); Drag(l); return IntPtr.Zero;
            case 0x200: if (drag) Drag(l); return IntPtr.Zero;
            case 0x202: if (drag) { drag = false; N.ReleaseCapture(); N.SetTimer(Hwnd, (IntPtr)1, 1750, IntPtr.Zero); Dirty = true; } return IntPtr.Zero;
        }
        return base.On(m, w, l);
    }
}
