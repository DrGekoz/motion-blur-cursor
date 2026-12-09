// MotionBlurCursor - system-wide version of the "mouse cursor motion blur" CodePen effect.
// A trail of semi-transparent dots (or copies of the current cursor) chases the pointer,
// each one starting a little later than the one before, so fast movement smears into a blur.
// Each dot is a tiny click-through layered window; only positions/alpha change per frame.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class N
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; }
    [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT pt; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    // MONITORINFOEXW: 104 bytes, the szDevice name is what per-monitor refresh rates are keyed by.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }
    // DEVMODEW: only the current-settings mode is asked for, to read dmDisplayFrequency.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    public delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT lprc, IntPtr data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASSEX
    {
        public int cbSize; public uint style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
    }

    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern bool GetCursorInfo(ref CURSORINFO ci);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr CreateWindowEx(int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    // Banded creation (Windows 8+). Only ZBID_DEFAULT/ZBID_DESKTOP work for an ordinary process; ZBID_UIACCESS
    // needs a UIAccess token, which is why this is attempted and then fallen back from.
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateWindowInBandEx(int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param, uint band, uint typeFlags);
    [DllImport("user32")] public static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] public static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr hdcDst, ref POINT ptDst, ref SIZE size, IntPtr hdcSrc, ref POINT ptSrc, int key, ref BLENDFUNCTION bf, int flags);
    [DllImport("user32", EntryPoint = "UpdateLayeredWindow")] public static extern bool UpdateLayeredWindowPos(IntPtr h, IntPtr hdcDst, ref POINT ptDst, IntPtr size, IntPtr hdcSrc, IntPtr ptSrc, int key, ref BLENDFUNCTION bf, int flags);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32")] public static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32")] public static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32")] public static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("dwmapi")] public static extern int DwmFlush();
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32")] public static extern IntPtr MonitorFromPoint(POINT pt, uint f);
    [DllImport("user32")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] public static extern bool GetMonitorInfoEx(IntPtr m, ref MONITORINFOEX mi);
    [DllImport("user32")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32")] public static extern uint GetDpiForSystem();
    [DllImport("shcore")] public static extern int GetDpiForMonitor(IntPtr hmon, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("user32")] public static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
    [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32")] public static extern IntPtr GetTopWindow(IntPtr h);
    [DllImport("user32")] public static extern IntPtr WindowFromPoint(POINT pt);
    [DllImport("user32")] public static extern bool DestroyCursor(IntPtr h);
    [DllImport("user32")] public static extern bool SetSystemCursor(IntPtr hcur, uint id);
    [DllImport("user32")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);
    [DllImport("user32")] public static extern IntPtr CreateCursor(IntPtr inst, int x, int y, int w, int h, byte[] andPlane, byte[] xorPlane);
    [DllImport("kernel32")] public static extern IntPtr GetModuleHandle(IntPtr n);

    // Window trails (DWM live thumbnails + WinEvent hooks)
    [StructLayout(LayoutKind.Sequential)]
    public struct DWM_THUMBNAIL_PROPERTIES
    {
        public uint dwFlags; public RECT rcDestination; public RECT rcSource; public byte opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
        [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
    }
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("dwmapi")] public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
    [DllImport("dwmapi")] public static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi")] public static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES p);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("gdi32")] public static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32")] public static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
    [DllImport("user32")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("winmm")] public static extern uint timeBeginPeriod(uint p);
}

// One attached display, as the renderer and the Settings window see it.
public struct MonitorInfo
{
    public string Device;   // "\\.\DISPLAY1" (MONITORINFOEX.szDevice, exact)
    public int X, Y, W, H;  // virtual-desktop pixels, real px (process is per-monitor v2 aware)
    public bool Primary;
    public int Hz;          // live refresh rate of that display; 0 = unknown
}

// Display enumeration. Never null, never throws: a machine that reports nothing gives an empty array.
public static class Monitors
{
    // Every attached monitor, ordered left-to-right then top-to-bottom.
    public static MonitorInfo[] All()
    {
        var acc = new List<MonitorInfo>();
        try
        {
            N.MonitorEnumProc cb = delegate(IntPtr hm, IntPtr hdc, ref N.RECT r, IntPtr data)
            {
                var mi = new N.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(N.MONITORINFOEX));
                if (N.GetMonitorInfoEx(hm, ref mi)) acc.Add(FromInfo(mi));
                return true;
            };
            N.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
        }
        catch { }
        MonitorInfo[] a = acc.ToArray();
        try { Array.Sort(a, Compare); } catch { }
        return a;
    }

    static MonitorInfo FromInfo(N.MONITORINFOEX mi)
    {
        var info = new MonitorInfo();
        info.Device = mi.szDevice == null ? "" : mi.szDevice;
        info.X = mi.rcMonitor.L; info.Y = mi.rcMonitor.T;
        info.W = mi.rcMonitor.R - mi.rcMonitor.L;
        info.H = mi.rcMonitor.B - mi.rcMonitor.T;
        info.Primary = (mi.dwFlags & 1) != 0; // MONITORINFOF_PRIMARY
        info.Hz = HzOf(info.Device);
        return info;
    }

    // Live refresh rate for one display device; 0 when the driver will not say.
    public static int HzOf(string device)
    {
        if (string.IsNullOrEmpty(device)) return 0;
        try
        {
            var dm = new N.DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(N.DEVMODE));
            if (!N.EnumDisplaySettings(device, -1, ref dm)) return 0; // ENUM_CURRENT_SETTINGS
            return dm.dmDisplayFrequency > 1 ? dm.dmDisplayFrequency : 0;
        }
        catch { return 0; }
    }

    // DPI of the monitor containing (x, y). Windows draws the pointer at the size chosen in Settings
    // scaled by this, so the copies need it to match. Falls back to the system DPI, then to 96.
    public static int DpiAt(int x, int y)
    {
        try
        {
            IntPtr hm = N.MonitorFromPoint(new N.POINT { X = x, Y = y }, 2); // MONITOR_DEFAULTTONEAREST
            if (hm != IntPtr.Zero)
            {
                uint dx, dy;
                if (N.GetDpiForMonitor(hm, 0, out dx, out dy) == 0 && dx > 0) return (int)dx; // MDT_EFFECTIVE_DPI
            }
        }
        catch { }
        try { uint s = N.GetDpiForSystem(); if (s > 0) return (int)s; } catch { }
        return 96;
    }

    // Monitor under a virtual-screen point. Null only if Windows reports no monitor at all.
    public static MonitorInfo? At(int x, int y)
    {
        MonitorInfo[] a = All();
        for (int i = 0; i < a.Length; i++)
            if (x >= a[i].X && x < a[i].X + a[i].W && y >= a[i].Y && y < a[i].Y + a[i].H) return a[i];
        // On a seam between two rects: let Windows pick the nearest and match it by device.
        try
        {
            IntPtr hm = N.MonitorFromPoint(new N.POINT { X = x, Y = y }, 2); // MONITOR_DEFAULTTONEAREST
            if (hm != IntPtr.Zero)
            {
                var mi = new N.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(N.MONITORINFOEX));
                if (N.GetMonitorInfoEx(hm, ref mi))
                {
                    for (int i = 0; i < a.Length; i++)
                        if (string.Compare(a[i].Device, mi.szDevice, StringComparison.OrdinalIgnoreCase) == 0) return a[i];
                    return FromInfo(mi);
                }
            }
        }
        catch { }
        return null;
    }

    // Monitor a window is on (MONITOR_DEFAULTTONEAREST), matched back to the enumerated list by device.
    public static MonitorInfo? ForWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        try
        {
            IntPtr hm = N.MonitorFromWindow(hwnd, 2);
            if (hm == IntPtr.Zero) return null;
            var mi = new N.MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(N.MONITORINFOEX));
            if (!N.GetMonitorInfoEx(hm, ref mi)) return null;
            MonitorInfo[] a = All();
            for (int i = 0; i < a.Length; i++)
                if (string.Compare(a[i].Device, mi.szDevice, StringComparison.OrdinalIgnoreCase) == 0) return a[i];
            return FromInfo(mi);
        }
        catch { return null; }
    }

    // Position of a device in All(), or -1 when it is not attached any more.
    public static int IndexOf(string device)
    {
        if (string.IsNullOrEmpty(device)) return -1;
        MonitorInfo[] a = All();
        for (int i = 0; i < a.Length; i++)
            if (string.Compare(a[i].Device, device, StringComparison.OrdinalIgnoreCase) == 0) return i;
        return -1;
    }

    static int Compare(MonitorInfo a, MonitorInfo b)
    {
        if (a.X != b.X) return a.X < b.X ? -1 : 1;
        if (a.Y != b.Y) return a.Y < b.Y ? -1 : 1;
        return string.Compare(a.Device, b.Device, StringComparison.OrdinalIgnoreCase);
    }
}

class Settings
{
    // Frame-blend model: like 240 fps footage blended down to 60 fps. The copies sit exactly on the
    // path travelled during the last "shutter" interval, all equally faint, so they merge into one smear.
    public string Mode = "cursor";     // cursor | circle
    public int Count = 20;             // copies spread across the shutter interval (more = smoother smear)
    public int ShutterMs = 25;         // 17 = one 60 fps frame, 33 = one 30 fps frame (longer smear)
    public int Strength = 45;          // how solid the smear looks, in %
    public int Size = 25;              // circle diameter at 100% scaling (circle mode only)
    public string Color = "FFFFFF";    // circle colour (circle mode only)
    public bool PauseInFullscreen = true;
    public bool WindowBlur = true;     // smear when dragging app windows / dragged items
    public int WindowCopies = 8;
    public int WindowShutterMs = 17;
    public int WindowStrength = 25;
    public int LeadMs = 6;             // predict ahead to cancel display delay (closes the gap at the cursor)
    public int WindowLeadMs = 0;       // windows are composited in the same frame as their copies: no look-ahead needed
    public bool CursorBlur = true;     // smear behind the mouse pointer

    // Speed thresholds, px/s (at 100% scaling), below which the smear stays off. Hard floor of 400:
    // under that the smear is effectively always on and reads as a permanent smudge, so every write is
    // clamped. Field-style properties keep `S.MinSpeed = 1200` valid for the UI and for Load/Save.
    public const int SpeedFloor = 400, SpeedCeiling = 3000;
    int minSpeed = 600;
    int windowMinSpeed = 400;
    public int MinSpeed { get { return minSpeed; } set { minSpeed = ClampSpeed(value); } }
    public int WindowMinSpeed { get { return windowMinSpeed; } set { windowMinSpeed = ClampSpeed(value); } }
    public static int ClampSpeed(int v) { return v < SpeedFloor ? SpeedFloor : (v > SpeedCeiling ? SpeedCeiling : v); }

    // --- v1.4 look ---
    public int NativeCursorOpacity = 100; // 0..100 %: 100 = real pointer visible and every copy post-blurred
    public int CursorFalloff = 0;         // opacity falloff exponent x100 (0 = every copy the same alpha)
    public int WindowFalloff = 0;         // same, window trail
    public int CursorPostBlur = 0;        // gaussian blur applied per copy, px (0 = off, max 4)
    public int WindowPostBlur = 0;        // same, window trail
    public bool WindowOnTop = false;      // paint the window-trail copies OVER the dragged window

    // Keep the v1.4 ranges true no matter who wrote them: hand-edited files, a preset, the UI.
    public void ClampLook()
    {
        CursorFalloff = CursorFalloff < 0 ? 0 : (CursorFalloff > 250 ? 250 : CursorFalloff);
        WindowFalloff = WindowFalloff < 0 ? 0 : (WindowFalloff > 250 ? 250 : WindowFalloff);
        CursorPostBlur = CursorPostBlur < 0 ? 0 : (CursorPostBlur > 4 ? 4 : CursorPostBlur);
        WindowPostBlur = WindowPostBlur < 0 ? 0 : (WindowPostBlur > 4 ? 4 : WindowPostBlur);
        NativeCursorOpacity = NativeCursorOpacity < 0 ? 0 : (NativeCursorOpacity > 100 ? 100 : NativeCursorOpacity);
        MinSpeed = minSpeed;
        WindowMinSpeed = windowMinSpeed;
    }

    // Opacity multiplier for copy i of n (i = 0 is the copy nearest the pointer). Falloff 0 is exactly
    // 1.0 for every copy, which is what keeps the default look byte-identical to 1.3.0.
    public static double FalloffWeight(int i, int n, int falloff)
    {
        if (n <= 1 || falloff <= 0) return 1;
        if (i <= 0) return 1;
        if (i >= n - 1) return falloff > 0 ? Math.Pow(0, 1) * 0 : 0; // last copy: base 0
        return Math.Pow(1 - (double)i / (n - 1), falloff / 100.0);
    }

    // Per-copy alpha after falloff, rounded to a byte. 0 means "do not draw", as in 1.3.0.
    // Alpha (0..255) of the sharp head copy that stands in for the blanked pointer. The slider IS
    // this copy's opacity: it is drawn at full brightness, not at the faint smear alpha, so 99% looks
    // like the real cursor and 50% is a half-transparent one.
    public static byte HeadAlpha(int nativeOpacity)
    {
        int o = nativeOpacity < 0 ? 0 : (nativeOpacity > 100 ? 100 : nativeOpacity);
        return (byte)Math.Round(255 * (o / 100.0));
    }

    // Alpha for copy i of the cursor trail. The head copy (i == 0 while the real pointer is blanked) is
    // drawn at full brightness with its opacity coming from the slider, and it ignores the dist cut -
    // that cut exists to drop the copy sitting on the visible pointer, and the head IS the pointer.
    public static byte CopyAlpha(bool isHead, int nativeOpacity, byte copyA, int i, int n, int falloff,
                                 bool cursorOff, double dist)
    {
        if (cursorOff) return 0;   // paused or cursor blur switched off: draw nothing, head included
        if (isHead) return HeadAlpha(nativeOpacity);
        if (dist < 1.0) return 0;
        return ApplyFalloff(copyA, i, n, falloff);
    }

    public static byte ApplyFalloff(byte copyA, int i, int n, int falloff)
    {
        if (falloff <= 0 || n <= 1 || i <= 0) return copyA;
        double w = FalloffWeight(i, n, falloff);
        int v = (int)Math.Round(copyA * w);
        return v <= 0 ? (byte)0 : (v > 255 ? (byte)255 : (byte)v);
    }

    // 0 below the threshold, fading to 1 by 1.5x the threshold (no popping).
    public static double SpeedFade(double pxPerSec, int min)
    {
        if (min <= 0) return 1;
        return Math.Max(0, Math.Min(1, (pxPerSec - min) / (min * 0.5)));
    }
    public static readonly double DpiScale = Math.Max(1, N.GetDpiForSystem()) / 96.0;
    public int RefreshHz = 240;        // display refresh rate the timing values were derived from
    public bool Enabled = true;        // master on/off (also the tray menu's Pause)
    public const int MinHz = 30, MaxHz = 500;

    // Per-monitor refresh rate overrides. Key = device name ("\\.\DISPLAY1"), value = Hz.
    // A monitor with no entry (or 0) auto-detects its own live rate.
    public Dictionary<string, int> MonitorHz;

    public Settings() { MonitorHz = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); }

    // Tuned timing at known refresh rates; any other rate is interpolated between them.
    // Columns: ShutterMs, Count, LeadMs, WindowShutterMs. Windows need no look-ahead: DWM draws the
    // copies in the same frame as the window itself, so WindowLeadMs is always 0.
    public static readonly int[] PresetHz = { 60, 120, 144, 165, 240 };
    static readonly double[][] PresetVals = {
        new double[] { 33, 12, 20, 33 }, new double[] { 30, 16, 12, 25 }, new double[] { 25, 16, 10, 20 },
        new double[] { 25, 16, 9, 18 },  new double[] { 25, 20, 6, 17 } };

    static int[] TimingFor(int hz)
    {
        var r = new int[4];
        for (int c = 0; c < 4; c++)
        {
            double v;
            if (hz <= PresetHz[0]) v = PresetVals[0][c];
            else if (hz >= PresetHz[PresetHz.Length - 1])
                v = c == 2 ? Math.Max(3, 1450.0 / hz) : PresetVals[PresetHz.Length - 1][c]; // look-ahead ~1.5 frames
            else
            {
                int i = 1; while (PresetHz[i] < hz) i++;
                double f = (hz - PresetHz[i - 1]) / (double)(PresetHz[i] - PresetHz[i - 1]);
                v = PresetVals[i - 1][c] + (PresetVals[i][c] - PresetVals[i - 1][c]) * f;
            }
            r[c] = (int)Math.Round(v);
        }
        return r;
    }

    public void ApplyRefresh(int hz)
    {
        hz = Math.Max(MinHz, Math.Min(MaxHz, hz));
        var v = TimingFor(hz);
        ShutterMs = v[0]; Count = v[1]; LeadMs = v[2]; WindowShutterMs = v[3]; WindowLeadMs = 0; RefreshHz = hz;
    }

    // True when the timing values are exactly what RefreshHz gives (false = hand-tuned).
    public bool TimingMatchesRefresh()
    {
        var v = TimingFor(RefreshHz);
        return ShutterMs == v[0] && Count == v[1] && LeadMs == v[2] && WindowShutterMs == v[3] && WindowLeadMs == 0;
    }

    // Hz that applies to one monitor: explicit override, else that display's live rate, else RefreshHz.
    public int HzFor(string device)
    {
        int hz;
        if (!string.IsNullOrEmpty(device) && MonitorHz != null && MonitorHz.TryGetValue(device, out hz) && hz > 0)
            return Math.Max(MinHz, Math.Min(MaxHz, hz));
        if (!string.IsNullOrEmpty(device))
        {
            MonitorInfo[] all = Monitors.All();
            for (int i = 0; i < all.Length; i++)
                if (all[i].Hz > 0 && string.Compare(all[i].Device, device, StringComparison.OrdinalIgnoreCase) == 0)
                    return Math.Max(MinHz, Math.Min(MaxHz, all[i].Hz));
        }
        return Math.Max(MinHz, Math.Min(MaxHz, RefreshHz));
    }

    // Store a per-monitor override (the Settings window's slider); the monitor then ignores auto-detect.
    public void SetHz(string device, int hz)
    {
        if (string.IsNullOrEmpty(device)) return;
        if (MonitorHz == null) MonitorHz = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        MonitorHz[device] = Math.Max(MinHz, Math.Min(MaxHz, hz));
    }

    // Drop every override so all monitors go back to auto-detecting their live rate.
    public void ClearMonitorHz()
    {
        if (MonitorHz == null) MonitorHz = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        else MonitorHz.Clear();
    }

    // A copy of these settings with the timing for one monitor. Auto mode (the base timing still
    // matches the refresh table) derives this monitor's timing from its real refresh rate; manual mode
    // (the user moved the timing sliders) keeps the user's values, which then apply to every monitor.
    public Settings ForMonitor(string device)
    {
        Settings c = Clone();
        if (TimingMatchesRefresh()) c.ApplyRefresh(c.HzFor(device));
        return c;
    }

    // Layered windows to pre-allocate: the largest copy count any attached monitor would ask for,
    // so a monitor switch only changes how many are drawn and never rebuilds them.
    public int MaxMonitorCount()
    {
        MonitorInfo[] all = Monitors.All();
        int m = all.Length == 0 ? Count : 0; // nothing reported: fall back to the file's own count
        for (int i = 0; i < all.Length; i++)
        {
            int c = ForMonitor(all[i].Device).Count;
            if (c > m) m = c;
        }
        return Math.Max(1, Math.Min(64, m));
    }

    // Same for the dragged-window trail: the most copies any attached monitor asks for.
    public int MaxMonitorWindowCopies()
    {
        MonitorInfo[] all = Monitors.All();
        int m = all.Length == 0 ? WindowCopies : 0;
        for (int i = 0; i < all.Length; i++)
        {
            int c = ForMonitor(all[i].Device).WindowCopies;
            if (c > m) m = c;
        }
        return Math.Max(1, Math.Min(64, m));
    }

    // MemberwiseClone shares the dictionary reference: the clone needs its own copy or editing one
    // settings object would silently rewrite every per-monitor override in the other.
    public Settings Clone()
    {
        Settings c = (Settings)MemberwiseClone();
        c.MonitorHz = MonitorHz == null
            ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, int>(MonitorHz, StringComparer.OrdinalIgnoreCase);
        return c;
    }

    // Opacity of each copy so that N stacked copies add up to the requested total strength.
    public static byte PerCopyAlpha(int strengthPct, int n)
    {
        double total = Math.Max(0.01, Math.Min(0.99, strengthPct / 100.0));
        double a = 1 - Math.Pow(1 - total, 1.0 / Math.Max(1, n));
        return (byte)Math.Max(1, Math.Round(a * 255));
    }

    public static Settings Load(string path)
    {
        var s = new Settings();
        if (!File.Exists(path)) { s.Save(path); return s; }
        bool oldFormat = true;
        foreach (var raw in File.ReadAllLines(path)) if (raw.Trim().ToLowerInvariant().StartsWith("shutterms")) oldFormat = false;
        if (oldFormat) { s.Save(path); return s; } // upgrade the old CodePen-style settings file
        bool pre121 = true; // files from before 1.2.1 have no Enabled= line
        foreach (var raw in File.ReadAllLines(path)) if (raw.Trim().ToLowerInvariant().StartsWith("enabled")) pre121 = false;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
            int eq = line.IndexOf('='); if (eq < 0) continue;
            // MonHz.<device>=<hz>. The device name is taken exactly as written (case and backslashes
            // preserved); anything that is not a sane rate is skipped so a bad hand-edit cannot brick us.
            if (line.Length > 6 && string.Compare(line, 0, "monhz.", 0, 6, StringComparison.OrdinalIgnoreCase) == 0)
            {
                if (s.MonitorHz == null) s.MonitorHz = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                string dev = line.Substring(6, eq - 6).Trim();
                int hv;
                if (dev.Length > 0 && int.TryParse(line.Substring(eq + 1).Trim(), out hv) && hv > 0)
                    s.MonitorHz[dev] = Math.Max(MinHz, Math.Min(MaxHz, hv));
                continue;
            }
            string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
            int n; bool ok = int.TryParse(v, out n);
            switch (k)
            {
                case "mode": s.Mode = v.ToLowerInvariant(); break;
                case "count": if (n > 0) s.Count = Math.Min(n, 60); break;
                case "shutterms": if (n > 0) s.ShutterMs = Math.Min(n, 200); break;
                case "strength": if (n > 0) s.Strength = Math.Min(n, 95); break;
                case "size": if (n > 0) s.Size = n; break;
                case "color": s.Color = v.TrimStart('#'); break;
                case "pauseinfullscreen": s.PauseInFullscreen = v != "0" && v.ToLowerInvariant() != "false"; break;
                case "windowblur": s.WindowBlur = v != "0" && v.ToLowerInvariant() != "false"; break;
                case "windowcopies": if (n > 0) s.WindowCopies = Math.Min(n, 20); break;
                case "windowshutterms": if (n > 0) s.WindowShutterMs = Math.Min(n, 200); break;
                case "windowstrength": if (n > 0) s.WindowStrength = Math.Min(n, 95); break;
                case "leadms": if (n >= 0) s.LeadMs = Math.Min(n, 20); break;
                case "windowleadms": if (n >= 0) s.WindowLeadMs = Math.Min(n, 20); break;
                case "cursorblur": s.CursorBlur = v != "0" && v.ToLowerInvariant() != "false"; break;
                case "refreshhz": if (n > 0) s.RefreshHz = Math.Max(MinHz, Math.Min(MaxHz, n)); break;
                case "enabled": s.Enabled = v != "0" && v.ToLowerInvariant() != "false"; break;
                case "minspeed": if (ok) s.MinSpeed = n; break;               // property clamps to 400..3000
                case "windowminspeed": if (ok) s.WindowMinSpeed = n; break;
                case "cursorfalloff": if (ok) s.CursorFalloff = n; break;
                case "windowfalloff": if (ok) s.WindowFalloff = n; break;
                case "cursorpostblur": if (ok) s.CursorPostBlur = n < 0 ? 0 : (n > 4 ? 4 : n); break;
                case "windowpostblur": if (ok) s.WindowPostBlur = n < 0 ? 0 : (n > 4 ? 4 : n); break;
                case "nativecursoropacity": if (ok) s.NativeCursorOpacity = n; break;
                case "windowontop": s.WindowOnTop = v != "0" && v.ToLowerInvariant() != "false"; break;
            }
        }
        s.ClampLook(); // ranges hold for hand-edited files too
        // 1.2.1: window look-ahead caused jitter on dragged windows/folders, so it starts at 0.
        if (pre121) s.WindowLeadMs = 0;
        return s;
    }

    // Per-monitor overrides, one line each, written above the ordinary keys. Device names keep their
    // backslashes verbatim; a monitor with no line here auto-detects its own refresh rate.
    string MonHzLines()
    {
        if (MonitorHz == null || MonitorHz.Count == 0) return "";
        var keys = new List<string>(MonitorHz.Keys);
        keys.Sort(StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        sb.Append("\r\n; Per-monitor refresh rate overrides (one line per monitor; delete a line to auto-detect)\r\n");
        for (int i = 0; i < keys.Count; i++)
        {
            int hz = MonitorHz[keys[i]];
            if (hz > 0) sb.Append("MonHz." + keys[i] + "=" + hz + "\r\n");
        }
        return sb.ToString();
    }

    public void Save(string path)
    {
        ClampLook(); // whatever wrote these fields, the file never carries an out-of-range look
        File.WriteAllText(path,
            "; Blurr settings. Easiest: use the Settings window (click the tray icon).\r\n" +
            "; If you edit this file by hand, save it, then choose \"Reload settings\" from the tray icon.\r\n" +
            "; Works like high-refresh footage blended down to a lower frame rate: everything that moved\r\n" +
            "; during the last ShutterMs is smeared into one soft blur.\r\n" +
            MonHzLines() +
            "\r\n; Master switch (1 = on, 0 = paused)\r\nEnabled=" + (Enabled ? 1 : 0) + "\r\n" +
            "; Your display refresh rate in Hz (the Settings window derives the timing below from it)\r\nRefreshHz=" + RefreshHz + "\r\n" +
            "\r\n; --- Cursor ---\r\n" +
            "; On/off (1/0)\r\nCursorBlur=" + (CursorBlur ? 1 : 0) + "\r\n" +
            "; cursor = smear of your real pointer, circle = round dots\r\nMode=" + Mode + "\r\n" +
            "; Blur length: 17 = one 60 fps frame (subtle), 33 = one 30 fps frame (stronger)\r\nShutterMs=" + ShutterMs + "\r\n" +
            "; How visible the smear is, 10-90 %\r\nStrength=" + Strength + "\r\n" +
            "; Copies used to draw the smear (more = smoother)\r\nCount=" + Count + "\r\n" +
            "; Only blur above this speed in px/s (slow moves stay sharp). Minimum 400\r\nMinSpeed=" + MinSpeed + "\r\n" +
            "; How much each copy fades towards the tail of the smear, 0-250 % (0 = every copy the same)\r\nCursorFalloff=" + CursorFalloff + "\r\n" +
            "; Gaussian blur applied to each trail copy, px (0 = off, 4 = softest)\r\nCursorPostBlur=" + CursorPostBlur + "\r\n" +
            "; Opacity of your real pointer, 0-100 %. 100 = normal; below 100 the pointer is hidden and a\r\n" +
            "; sharp copy is drawn in its place while the trail is on screen\r\nNativeCursorOpacity=" + NativeCursorOpacity + "\r\n" +
            "; Circle mode only: size in px at 100% scaling, and colour\r\nSize=" + Size + "\r\nColor=" + Color + "\r\n" +
            "; Hide the effect while a fullscreen app or game is in front (1/0)\r\nPauseInFullscreen=" + (PauseInFullscreen ? 1 : 0) + "\r\n" +
            "\r\n; --- Dragged app windows and dragged items (files, icons) ---\r\n" +
            "; On/off (1/0)\r\nWindowBlur=" + (WindowBlur ? 1 : 0) + "\r\n" +
            "; Blur length in ms (17 = 60 fps frame)\r\nWindowShutterMs=" + WindowShutterMs + "\r\n" +
            "; How visible the smear is, 10-90 %\r\nWindowStrength=" + WindowStrength + "\r\n" +
            "; Copies used to draw the smear\r\nWindowCopies=" + WindowCopies + "\r\n" +
            "; Only blur above this speed in px/s. Minimum 400\r\nWindowMinSpeed=" + WindowMinSpeed + "\r\n" +
            "; Opacity falloff for the window trail, 0-250 % (0 = every copy the same)\r\nWindowFalloff=" + WindowFalloff + "\r\n" +
            "; Gaussian blur applied to each window copy, px (0 = off)\r\nWindowPostBlur=" + WindowPostBlur + "\r\n" +
            "; Draw the copies over the dragged window instead of behind it (1/0)\r\nWindowOnTop=" + (WindowOnTop ? 1 : 0) + "\r\n" +
            "\r\n; --- Gap fix ---\r\n" +
            "; Predict ahead (ms) so the smear starts right at the cursor. Raise if there's still a gap,\r\n" +
            "; lower if the smear pokes out in front of the cursor. 0 = off.\r\nLeadMs=" + LeadMs + "\r\nWindowLeadMs=" + WindowLeadMs + "\r\n");
    }
}

// v1.4 post-blur. Three box passes approximate a Gaussian, and the whole thing runs on PREMULTIPLIED
// alpha: GDI+ keeps Format32bppArgb as STRAIGHT alpha, so blurring those bytes directly pulls the
// colour of fully transparent pixels into the edge and leaves a dark halo around a hard edge.
// Convert in, blur, convert out. Everything is integer maths, so Falloff/PostBlur 0 stays byte-exact
// (both simply skip this class entirely).
public static class Img
{
    // Per-pass box radius. Three box passes of radius r approximate a Gaussian whose sigma is
    // r / 0.577, so the caller's radiusPx is treated as that sigma.
    static int BoxRadius(double radiusPx)
    {
        double r = Math.Round(radiusPx * 0.577);
        return r < 0 ? 0 : (int)r;
    }

    // A blurred copy of src - a NEW bitmap the caller disposes, or src itself when radiusPx <= 0.
    public static Bitmap Blur(Bitmap src, double radiusPx)
    {
        if (src == null) return null;
        if (radiusPx <= 0 || BoxRadius(radiusPx) < 1) return src; // identity, not a copy
        int w = Math.Max(1, src.Width), h = Math.Max(1, src.Height);
        var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            // SourceCopy: an exact 1:1 copy of the straight-alpha ARGB, whatever format src came in
            // (GetIconInfo icons arrive as 32bppPArgb or 24bppRgb depending on the cursor).
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(src, new Rectangle(0, 0, w, h));
        }
        BlurInPlace(dst, radiusPx);
        return dst;
    }

    // In-place blur of a Format32bppArgb bitmap. No-op when radiusPx <= 0 or the bitmap is too small.
    public static void BlurInPlace(Bitmap bmp, double radiusPx)
    {
        if (bmp == null || radiusPx <= 0 || BoxRadius(radiusPx) < 1) return;
        if (bmp.PixelFormat != PixelFormat.Format32bppArgb) return; // see Blur(): the caller normalises
        int w = bmp.Width, h = bmp.Height;
        if (w < 1 || h < 1) return;
        int[] px = Read(bmp);
        for (int i = 0; i < px.Length; i++) px[i] = Premultiply(px[i]);
        BlurPremultiplied(px, w, h, radiusPx);
        for (int i = 0; i < px.Length; i++) px[i] = Unpremultiply(px[i]);
        Write(bmp, px);
    }

    // The same blur over an int[] of ALREADY PREMULTIPLIED ARGB - the window snapshot's DIB section,
    // which the rounded-corner pass has already premultiplied.
    public static void BlurPremultiplied(int[] px, int w, int h, double radiusPx)
    {
        if (px == null || radiusPx <= 0 || w < 1 || h < 1) return;
        if (px.Length < w * h) return;
        int r = BoxRadius(radiusPx);
        if (r < 1) return;
        var tmp = new int[w * h];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxH(px, tmp, w, h, r);
            BoxV(tmp, px, w, h, r);
        }
    }

    // Straight -> premultiplied. a = 0 collapses to 0 (no colour survives where nothing is visible).
    static int Premultiply(int c)
    {
        int a = (c >> 24) & 255;
        if (a == 255) return c;
        if (a == 0) return 0;
        int r = (((c >> 16) & 255) * a + 127) / 255;
        int g = (((c >> 8) & 255) * a + 127) / 255;
        int b = ((c & 255) * a + 127) / 255;
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    // Premultiplied -> straight. The blur is a convex combination of values that satisfy r <= a, so the
    // quotient cannot exceed 255; the clamp is belt and braces.
    static int Unpremultiply(int c)
    {
        int a = (c >> 24) & 255;
        if (a == 0) return 0;
        if (a == 255) return c;
        int r = ((c >> 16) & 255) * 255, g = ((c >> 8) & 255) * 255, b = (c & 255) * 255;
        int half = a / 2;
        r = (r + half) / a; g = (g + half) / a; b = (b + half) / a;
        if (r > 255) r = 255; if (g > 255) g = 255; if (b > 255) b = 255;
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    static int Clamp(int i, int n) { return i < 0 ? 0 : (i >= n ? n - 1 : i); }

    // Horizontal box pass with the edges clamped (not wrapped), so partial coverage at the border
    // stays partial instead of bleeding round to the other side. Running sums keep it O(1) per pixel.
    static void BoxH(int[] src, int[] dst, int w, int h, int r)
    {
        int div = 2 * r + 1, half = r;
        for (int y = 0; y < h; y++)
        {
            int row = y * w, sa = 0, sr = 0, sg = 0, sb = 0;
            for (int k = -r; k <= r; k++)
            {
                int c = src[row + Clamp(k, w)];
                sa += (c >> 24) & 255; sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255;
            }
            for (int x = 0; x < w; x++)
            {
                dst[row + x] = (((sa + half) / div) << 24) | (((sr + half) / div) << 16) | (((sg + half) / div) << 8) | ((sb + half) / div);
                int oc = src[row + Clamp(x - r, w)], ic = src[row + Clamp(x + r + 1, w)];
                sa += ((ic >> 24) & 255) - ((oc >> 24) & 255);
                sr += ((ic >> 16) & 255) - ((oc >> 16) & 255);
                sg += ((ic >> 8) & 255) - ((oc >> 8) & 255);
                sb += (ic & 255) - (oc & 255);
            }
        }
    }

    // Vertical box pass, same scheme. A 1-pixel-wide or 1-pixel-tall bitmap just clamps every index.
    static void BoxV(int[] src, int[] dst, int w, int h, int r)
    {
        int div = 2 * r + 1, half = r;
        for (int x = 0; x < w; x++)
        {
            int sa = 0, sr = 0, sg = 0, sb = 0;
            for (int k = -r; k <= r; k++)
            {
                int c = src[Clamp(k, h) * w + x];
                sa += (c >> 24) & 255; sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255;
            }
            for (int y = 0; y < h; y++)
            {
                dst[y * w + x] = (((sa + half) / div) << 24) | (((sr + half) / div) << 16) | (((sg + half) / div) << 8) | ((sb + half) / div);
                int oc = src[Clamp(y - r, h) * w + x], ic = src[Clamp(y + r + 1, h) * w + x];
                sa += ((ic >> 24) & 255) - ((oc >> 24) & 255);
                sr += ((ic >> 16) & 255) - ((oc >> 16) & 255);
                sg += ((ic >> 8) & 255) - ((oc >> 8) & 255);
                sb += (ic & 255) - (oc & 255);
            }
        }
    }

    static int[] Read(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var px = new int[w * h];
        var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), px, y * w, w); }
        finally { bmp.UnlockBits(bd); }
        return px;
    }

    static void Write(Bitmap bmp, int[] px)
    {
        int w = bmp.Width, h = bmp.Height;
        var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, IntPtr.Add(bd.Scan0, y * bd.Stride), w); }
        finally { bmp.UnlockBits(bd); }
    }
}

// v1.4 native-cursor opacity. While the trail is drawing, the real pointer is swapped for a fully
// transparent cursor and copy 0 (sharp, at NativeCursorOpacity %) takes its place. A stranded blank
// pointer is the worst thing this app could do to a machine, so the rules here are:
//   * Restore() is idempotent (a bool, not a force-reload), so it can be called every frame;
//   * restore uses SPI_SETCURSORS, which reloads EVERY cursor from the user's registry scheme - no
//     saved handles that could go stale or point at something we already destroyed;
//   * every exit path calls it: the frame that stops drawing, Paused, Destroy(), a finally around the
//     render loop, and a ProcessExit hook;
//   * start-up repairs a blank left behind by a hard kill (see Program.Main).
static class SysCursor
{
    const uint OCR_NORMAL = 32512, SPI_SETCURSORS = 0x0057, SPIF_SENDCHANGE = 0x2;

    static readonly object gate = new object();
    static bool hidden, hooked;

    public static bool Hidden { get { lock (gate) { return hidden; } } }

    // Swap the arrow for a transparent one. False when Windows refused (nothing was changed).
    public static bool Hide()
    {
        lock (gate)
        {
            if (hidden) return true;
            HookExit();
            if (!Install()) return false;
            hidden = true;
            return true;
        }
    }

    // Put the user's own cursors back. Safe to call at any time, any number of times.
    public static void Restore()
    {
        lock (gate)
        {
            if (!hidden) return;
            hidden = false;
            Reload();
        }
    }

    // One-shot at start-up: if the pointer we inherited is invisible, the previous run was killed
    // before it could restore. Reloading the scheme is the same repair, so do it and say so.
    public static bool RepairIfBlank()
    {
        lock (gate)
        {
            if (!IsBlank()) return false;
            hidden = false;
            Reload();
            return true;
        }
    }

    static void Reload()
    {
        try { N.SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, SPIF_SENDCHANGE); } catch { }
    }

    // A 32x32 cursor whose AND mask is all 1s leaves the screen untouched: fully transparent, any XOR.
    static bool Install()
    {
        try
        {
            int n = 32, bytes = n / 8; // 1bpp: 32 rows of 4 bytes
            var and = new byte[n * bytes];
            // AND bit 1 + XOR bit 0 = leave the screen alone. Every BIT must be set: writing 0x01
            // per byte only clears one bit in eight, which paints the other seven BLACK - a solid
            // black cursor that reads as black bars behind the pointer.
            for (int i = 0; i < and.Length; i++) and[i] = 0xFF;
            var xor = new byte[n * bytes];
            IntPtr h = N.CreateCursor(N.GetModuleHandle(IntPtr.Zero), 0, 0, n, n, and, xor);
            if (h == IntPtr.Zero) return false;
            // SetSystemCursor consumes the handle; deleting it afterwards would double free.
            if (!N.SetSystemCursor(h, OCR_NORMAL)) { N.DestroyCursor(h); return false; }
            return true;
        }
        catch { return false; }
    }

    static void HookExit()
    {
        if (hooked) return;
        hooked = true;
        try { AppDomain.CurrentDomain.ProcessExit += delegate { Restore(); }; } catch { }
    }

    // True when the pointer Windows is drawing has no visible pixels at all, or is a monochrome
    // (AND/XOR only) cursor like the blank this class installs - false positives only cost an
    // SPI_SETCURSORS reload of the user's own scheme.
    public static bool IsBlank()
    {
        int handle, w, hgt, maxA, nonZero; bool hasColour;
        Probe(out handle, out w, out hgt, out maxA, out nonZero, out hasColour);
        return handle == 0 || maxA == 0 || !hasColour;
    }

    // Read the LIVE pointer back: handle, bitmap size, peak alpha, visible-pixel count and whether it
    // has a colour bitmap. Handle values are recycled by the system, so the SHAPE is the reliable
    // signal - which is exactly why Restore() reloads the scheme instead of remembering a handle.
    public static void Probe(out int handle, out int w, out int hgt, out int maxA, out int nonZero, out bool hasColour)
    {
        handle = 0; w = 0; hgt = 0; maxA = 0; nonZero = 0; hasColour = false;
        try
        {
            var ci = new N.CURSORINFO();
            ci.cbSize = Marshal.SizeOf(typeof(N.CURSORINFO));
            if (!N.GetCursorInfo(ref ci)) return;
            handle = (int)ci.hCursor.ToInt64();
            if (ci.hCursor == IntPtr.Zero) return;
            N.ICONINFO ii;
            if (N.GetIconInfo(ci.hCursor, out ii))
            {
                hasColour = ii.hbmColor != IntPtr.Zero;
                if (ii.hbmMask != IntPtr.Zero) N.DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) N.DeleteObject(ii.hbmColor);
            }
            using (var ico = Icon.FromHandle(ci.hCursor))
            using (var bmp = ico.ToBitmap())
            {
                w = bmp.Width; hgt = bmp.Height;
                if (w < 1 || hgt < 1) return;
                var bd = bmp.LockBits(new Rectangle(0, 0, w, hgt), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var px = new int[w * hgt];
                try { for (int y = 0; y < hgt; y++) Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), px, y * w, w); }
                finally { bmp.UnlockBits(bd); }
                for (int i = 0; i < px.Length; i++)
                {
                    int a = (px[i] >> 24) & 255;
                    if (a > 0) nonZero++;
                    if (a > maxA) maxA = a;
                }
            }
        }
        catch { }
    }
}

// Fading copies of a window that is being dragged, placed just below it.
// When the drag starts, the window's on-screen pixels are captured once; each trail copy is a
// click-through layered window showing that snapshot (like the cursor copies). Click-through matters:
// a trail window that can be hit by the mouse becomes a drop target, which blocks drag-and-drop
// (red "no" cursor) and makes dragged items flicker.
class WindowTrail
{
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);

    const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80;
    const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;
    const uint WS_POPUP = 0x80000000;
    const int ULW_ALPHA = 2;

    Settings S;
    Settings D;                     // settings of the monitor the dragged window started on (whole drag)
    int nUse;                       // copies actually drawn this drag (<= wins.Length)
    IntPtr target = IntPtr.Zero;
    bool dragging;
    double lastActivity;
    IntPtr[] wins = new IntPtr[0];
    double[] x = new double[0], y = new double[0];
    byte[] alpha = new byte[0];
    int w, h;                       // size of the captured visible frame
    double[] ht = new double[2048], hx = new double[2048], hy = new double[2048];
    int head, count;

    public bool Active { get { return target != IntPtr.Zero; } }

    public void Build(Settings s, string cls)
    {
        S = s;
        // Pre-allocate for the largest copy count any attached monitor asks for: a drag that starts on
        // a 180 Hz screen must not have to build its windows mid-drag.
        int n = s.MaxMonitorWindowCopies();
        D = s;
        nUse = Math.Max(1, Math.Min(s.WindowCopies, n));
        wins = new IntPtr[n]; x = new double[n]; y = new double[n]; alpha = new byte[n];
        for (int i = 0; i < n; i++)
            wins[i] = N.CreateWindowEx(WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, cls, "", WS_POPUP,
                0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, N.GetModuleHandle(IntPtr.Zero), IntPtr.Zero);
    }

    public void Destroy()
    {
        Release();
        foreach (var h2 in wins) if (h2 != IntPtr.Zero) N.DestroyWindow(h2);
        wins = new IntPtr[0];
    }

    // Visible frame of a window (without the invisible resize borders).
    static bool Frame(IntPtr hwnd, out N.RECT fb)
    {
        if (N.DwmGetWindowAttribute(hwnd, 9, out fb, Marshal.SizeOf(typeof(N.RECT))) == 0) return true;
        return N.GetWindowRect(hwnd, out fb);
    }

    public void Begin(IntPtr hwnd, double now)
    {
        if (S == null || !S.WindowBlur || wins.Length == 0 || hwnd == IntPtr.Zero) return;
        lastActivity = now;
        if (hwnd == target) { dragging = true; return; }
        Release();
        N.RECT fb; if (!Frame(hwnd, out fb)) return;
        int nw = fb.R - fb.L, nh = fb.B - fb.T;
        if (nw < 8 || nh < 8 || (long)nw * nh > 8000L * 5000L) return;
        // Bind the monitor the drag started on: its shutter / copies / lead / look apply for the whole
        // drag, even if the window is dragged onto a different screen. Done before the capture because
        // the snapshot itself needs this drag's post-blur radius.
        D = S;
        MonitorInfo? mi = Monitors.ForWindow(hwnd);
        if (mi.HasValue) D = S.ForMonitor(mi.Value.Device);
        w = nw; h = nh;
        if (!Snapshot(fb)) return;
        target = hwnd; dragging = true; count = 0;
        nUse = Math.Max(1, Math.Min(D.WindowCopies, wins.Length));
        Push(now, fb.L, fb.T);
        for (int i = 0; i < wins.Length; i++)
        {
            x[i] = fb.L; y[i] = fb.T; alpha[i] = 0;
            // Behind the dragged window (1.3.0) or over it (WindowOnTop: pass HWND_TOP instead).
            N.SetWindowPos(wins[i], ZOrderAfter(), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }

    // hWndInsertAfter for the trail copies: the dragged window (behind it) or HWND_TOP (over it).
    IntPtr ZOrderAfter()
    {
        return D != null && D.WindowOnTop ? IntPtr.Zero : target;
    }

    // Capture the window as it looks on screen and load it into every trail window (invisible for now).
    bool Snapshot(N.RECT fb)
    {
        IntPtr screen = N.GetDC(IntPtr.Zero), mem = N.CreateCompatibleDC(screen), bits;
        var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER)), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        IntPtr bmp = CreateDIBSection(screen, ref bi, 0, out bits, IntPtr.Zero, 0);
        if (bmp == IntPtr.Zero) { N.DeleteDC(mem); N.ReleaseDC(IntPtr.Zero, screen); return false; }
        IntPtr old = N.SelectObject(mem, bmp);
        BitBlt(mem, 0, 0, w, h, screen, fb.L, fb.T, 0x00CC0020 | 0x40000000); // SRCCOPY | CAPTUREBLT

        // Opaque, with the rounded Windows 11 corners cut out (premultiplied alpha).
        var px = new int[w * h];
        Marshal.Copy(bits, px, 0, px.Length);
        int rad = Math.Max(1, (int)Math.Round(8 * Settings.DpiScale));
        for (int yy = 0; yy < h; yy++)
        {
            bool edgeRow = yy < rad || yy >= h - rad;
            for (int xx = 0; xx < w; xx++)
            {
                int i = yy * w + xx;
                double cov = 1;
                if (edgeRow && (xx < rad || xx >= w - rad))
                {
                    double cx = xx < rad ? rad : w - rad, cy = yy < rad ? rad : h - rad;
                    double d = Math.Sqrt((xx + 0.5 - cx) * (xx + 0.5 - cx) + (yy + 0.5 - cy) * (yy + 0.5 - cy));
                    cov = Math.Max(0, Math.Min(1, rad - d + 0.5));
                }
                int c = px[i];
                if (cov >= 1) px[i] = c | unchecked((int)0xFF000000);
                else
                {
                    int a = (int)(cov * 255);
                    int r = ((c >> 16) & 255) * a / 255, g = ((c >> 8) & 255) * a / 255, b = (c & 255) * a / 255;
                    px[i] = (a << 24) | (r << 16) | (g << 8) | b;
                }
            }
        }
        // v1.4 post-blur: the capture is already premultiplied by the corner pass above, so the window
        // trail blurs those bits directly. Every copy shares this one blurred snapshot.
        if (D != null && D.WindowPostBlur > 0) Img.BlurPremultiplied(px, w, h, D.WindowPostBlur);
        Marshal.Copy(px, 0, bits, px.Length);

        var size = new N.SIZE { cx = w, cy = h };
        var src = new N.POINT();
        var dst = new N.POINT { X = fb.L, Y = fb.T };
        var bf = new N.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 0, Format = 1 };
        bool ok = true;
        for (int i = 0; i < wins.Length; i++)
            ok &= N.UpdateLayeredWindow(wins[i], screen, ref dst, ref size, mem, ref src, 0, ref bf, ULW_ALPHA);
        N.SelectObject(mem, old); N.DeleteObject(bmp); N.DeleteDC(mem); N.ReleaseDC(IntPtr.Zero, screen);
        return ok;
    }

    public void End(IntPtr hwnd, double now)
    {
        if (hwnd == target) { dragging = false; lastActivity = now; }
    }

    // Returns true while the trail needs frames.
    public bool Update(double now, double dt, bool off)
    {
        if (target == IntPtr.Zero) return false;
        if (!N.IsWindow(target) || !N.IsWindowVisible(target)) { Release(); return false; }
        N.RECT fb; if (!Frame(target, out fb)) { Release(); return false; }
        // Being resized (or restored from maximised): the snapshot no longer fits, stop the trail.
        if (Math.Abs((fb.R - fb.L) - w) > 2 || Math.Abs((fb.B - fb.T) - h) > 2) { Release(); return false; }
        if (count == 0 || hx[head] != fb.L || hy[head] != fb.T) lastActivity = now;
        Push(now, fb.L, fb.T);

        byte copyA = Settings.PerCopyAlpha(D.WindowStrength, nUse);
        bool any = false;
        for (int i = 0; i < nUse; i++)
        {
            double delay = i * (double)D.WindowShutterMs / nUse - D.WindowLeadMs, tx, ty;
            Sample(now - delay, out tx, out ty);
            x[i] = tx; y[i] = ty;
        }
        if (nUse > 1)
        {
            double sx = x[0] - x[nUse - 1], sy = y[0] - y[nUse - 1];
            double spanMs = D.WindowShutterMs * (nUse - 1.0) / nUse;
            double speed = Math.Sqrt(sx * sx + sy * sy) / Math.Max(1, spanMs) * 1000 / Settings.DpiScale;
            double fade = Settings.SpeedFade(speed, D.WindowMinSpeed);
            copyA = fade <= 0 ? (byte)0 : (byte)Math.Max(1, Math.Round(copyA * fade));
        }
        for (int i = 0; i < wins.Length; i++)
        {
            // Copies the current monitor does not use stay hidden instead of being destroyed.
            if (i >= nUse) { Hide(i); continue; }
            double dx = x[i] - fb.L, dy = y[i] - fb.T, dist = Math.Sqrt(dx * dx + dy * dy);
            byte a = (off || dist < 1.0) ? (byte)0 : Settings.ApplyFalloff(copyA, i, nUse, D.WindowFalloff);
            if (a > 0) any = true;
            if (a == 0 && alpha[i] == 0) continue;
            var pt = new N.POINT { X = (int)Math.Round(x[i]), Y = (int)Math.Round(y[i]) };
            var bf = new N.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = a, Format = 1 };
            N.UpdateLayeredWindowPos(wins[i], IntPtr.Zero, ref pt, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref bf, ULW_ALPHA);
            // Keep the copies behind the real window (1.3.0) - or over it, so the window's contents
            // appear to smear too. Re-asserted every frame because the dragged window climbs back above
            // them as it moves; NOMOVE|NOSIZE|NOACTIVATE makes this a z-order-only change. The copies are
            // WS_EX_TRANSPARENT either way, so they stay click-through and cannot be drop targets.
            if (a > 0) N.SetWindowPos(wins[i], ZOrderAfter(), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            alpha[i] = a;
        }
        if (!dragging && !any && now - lastActivity > 150) { Release(); return false; }
        return true;
    }

    // Alpha 0 on one pre-allocated copy (never touched while it is already invisible: idle stays cheap).
    void Hide(int i)
    {
        if (alpha[i] == 0) return;
        var pt = new N.POINT { X = (int)Math.Round(x[i]), Y = (int)Math.Round(y[i]) };
        var bf = new N.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 0, Format = 1 };
        N.UpdateLayeredWindowPos(wins[i], IntPtr.Zero, ref pt, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref bf, ULW_ALPHA);
        alpha[i] = 0;
    }

    void Release()
    {
        for (int i = 0; i < wins.Length; i++)
        {
            N.SetWindowPos(wins[i], IntPtr.Zero, 0, 0, 0, 0, SWP_HIDEWINDOW | SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER);
            alpha[i] = 0;
        }
        target = IntPtr.Zero; dragging = false;
    }

    void Push(double t, double px, double py)
    {
        head = (head + 1) % ht.Length; ht[head] = t; hx[head] = px; hy[head] = py;
        if (count < ht.Length) count++;
    }

    void Sample(double t, out double sx, out double sy) { Hist.Sample(ht, hx, hy, head, count, t, out sx, out sy); }
}

static class Hist
{
    // Position at time t from a ring buffer. Past times are interpolated; times after the newest
    // sample are predicted from the recent velocity (to cancel the 1-2 frame display delay).
    public static void Sample(double[] ht, double[] hx, double[] hy, int head, int count, double t, out double x, out double y)
    {
        int len = ht.Length, i = head;
        x = hx[i]; y = hy[i];
        if (count == 0) return;
        if (t >= ht[head])
        {
            // Look-ahead. A quadratic least-squares fit over the last ~24 ms is robust to the uneven
            // timing of position updates (a 2-point estimate jumps around and caused artifacts) and
            // carries the curvature, so circular movement keeps its copies on the arc instead of
            // letting a straight tangent line splay them outward.
            double ahead = Math.Min(t - ht[head], 20);
            if (ahead <= 0 || count < 3) return;
            double t0 = ht[head], sn = 0, st = 0, sx = 0, sy = 0, stt = 0, stx = 0, sty = 0;
            double st3 = 0, st4 = 0, st2x = 0, st2y = 0;
            int j = head;
            for (int n = 0; n < count && n < 96; n++)
            {
                double tt = ht[j] - t0; if (tt < -24) break;
                double t2 = tt * tt;
                sn++; st += tt; sx += hx[j]; sy += hy[j]; stt += t2; stx += tt * hx[j]; sty += tt * hy[j];
                st3 += t2 * tt; st4 += t2 * t2; st2x += t2 * hx[j]; st2y += t2 * hy[j];
                j = (j - 1 + len) % len;
            }
            double den = sn * stt - st * st;
            if (sn < 3 || den < 1e-6) return;
            double vx = (sn * stx - st * sx) / den, vy = (sn * sty - st * sy) / den;
            double m2 = vx * vx + vy * vy;
            if (m2 < 1e-6) return;
            // A quadratic through the same window carries the curvature: c1 is the velocity and c2 the
            // second-order term at t0, so the prediction follows the bend instead of leaving tangentially.
            double qdet = sn * (stt * st4 - st3 * st3) - st * (st * st4 - st3 * stt) + stt * (st * st3 - stt * stt);
            double c1x = vx, c2x = 0, c1y = vy, c2y = 0;
            if (sn >= 4 && Math.Abs(qdet) > 1e-9)
            {
                c1x = (sn * (stx * st4 - st3 * st2x) - sx * (st * st4 - st3 * stt) + stt * (st * st2x - stx * stt)) / qdet;
                c2x = (sn * (stt * st2x - stx * st3) - st * (st * st2x - stx * stt) + sx * (st * st3 - stt * stt)) / qdet;
                c1y = (sn * (sty * st4 - st3 * st2y) - sy * (st * st4 - st3 * stt) + stt * (st * st2y - sty * stt)) / qdet;
                c2y = (sn * (stt * st2y - sty * st3) - st * (st * st2y - sty * stt) + sy * (st * st3 - stt * stt)) / qdet;
            }
            // Only predict while the recent motion (last ~8 ms) agrees with the fit: when the pointer
            // stops, slows or changes direction, prediction fades out instead of overshooting.
            int k = head;
            for (int n = 1; n < count; n++) { k = (k - 1 + len) % len; if (t0 - ht[k] >= 8) break; }
            double span = t0 - ht[k];
            if (span < 0.5) return;
            double rx = (hx[head] - hx[k]) / span, ry = (hy[head] - hy[k]) / span;
            double agree = Math.Max(0, Math.Min(1, (rx * vx + ry * vy) / m2));
            // ...and the newest step on its own (catches a stop within the last frame)
            int p = (head - 1 + len) % len; double step = t0 - ht[p];
            if (step > 0.2)
            {
                double qx = (hx[head] - hx[p]) / step, qy = (hy[head] - hy[p]) / step;
                agree = Math.Min(agree, Math.Max(0, Math.Min(1, (qx * vx + qy * vy) / m2)));
            }
            x += (c1x + c2x * ahead) * ahead * agree;
            y += (c1y + c2y * ahead) * ahead * agree;
            return;
        }
        for (int n = 1; n < count; n++)
        {
            int j = (i - 1 + len) % len;
            if (ht[j] <= t)
            {
                double span = ht[i] - ht[j], f = span > 0 ? (t - ht[j]) / span : 0;
                x = hx[j] + (hx[i] - hx[j]) * f; y = hy[j] + (hy[i] - hy[j]) * f;
                return;
            }
            i = j; x = hx[i]; y = hy[i];
        }
    }
}

class Renderer
{
    readonly WindowTrail wt = new WindowTrail();
    N.WinEventProc evProc;
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || hwnd == IntPtr.Zero) return; // OBJID_WINDOW only
        double now = clock.Elapsed.TotalMilliseconds;
        switch (ev)
        {
            case 0x000A: wt.Begin(hwnd, now); break;          // EVENT_SYSTEM_MOVESIZESTART: window drag begins
            case 0x000B: wt.End(hwnd, now); break;            // EVENT_SYSTEM_MOVESIZEEND
            // Dragged files/icons (SysDragImage) are not followed: their pixels can't be captured cleanly,
            // and trail windows near the cursor during drag-and-drop interfered with dropping.
        }
    }

    const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x8000000;
    const uint WS_POPUP = 0x80000000;
    const int ULW_ALPHA = 2;
    const uint GW_HWNDPREV = 3;
    const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
    const uint ZBID_UIACCESS = 2;   // above every shell band, UIAccess token required

    public volatile bool Running = true, Paused = false, ReloadRequested = false;
    readonly string settingsPath;
    Settings S;
    Settings A;                        // S with the timing of the monitor the pointer is on
    IntPtr activeMon = IntPtr.Zero;    // the HMONITOR that A was resolved for
    string activeDev;
    N.WndProc proc;
    IntPtr[] wins = new IntPtr[0];
    double[] px, py; byte[] curAlpha;
    int bmpW, bmpH, hotX, hotY;
    IntPtr lastCursor = IntPtr.Zero;
    int lastCursorPx; // pointer size the layers were built at (the user's Windows cursor size x DPI)
    Bitmap contentSharp, contentBlur; // sharp head copy + post-blurred tail copies (contentBlur == contentSharp when off)

    // pointer history (time ms, x, y)
    double[] ht = new double[4096], hx = new double[4096], hy = new double[4096];
    int hHead = 0, hCount = 0;

    // Layering (1.4.1). WS_EX_TOPMOST only means "top of the desktop band", and the shell raises its
    // own surfaces into that same band after we are created, so the copies end up under the taskbar,
    // the secondary taskbars and overlay docks. KeepOnTop puts them back while the smear is on screen.
    double lastLayerCheck = -1000;
    bool trailWasVisible;
    bool uiBand;                       // copies live in ZBID_UIACCESS (signed+installed build only)

    public bool InUiAccessBand { get { return uiBand; } }

    public Renderer(string settingsPath) { this.settingsPath = settingsPath; }

    // The hidden windows' message proc: a display or session change invalidates monitors and rates,
    // so ask the loop to reload from scratch. Everything else goes to Windows as before.
    IntPtr WindowProc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (m == 0x007E || m == 0x001A) ReloadRequested = true; // WM_DISPLAYCHANGE | WM_SETTINGCHANGE
        return N.DefWindowProc(h, m, w, l);
    }

    public void Run()
    {
        N.timeBeginPeriod(1);
        proc = WindowProc;
        var wc = new N.WNDCLASSEX();
        wc.cbSize = Marshal.SizeOf(typeof(N.WNDCLASSEX));
        wc.lpfnWndProc = proc;
        wc.hInstance = N.GetModuleHandle(IntPtr.Zero);
        wc.lpszClassName = "MotionBlurCursorDot";
        N.RegisterClassEx(ref wc);

        Build();
        evProc = OnWinEvent;
        // WINEVENT_OUTOFCONTEXT (0) | WINEVENT_SKIPOWNPROCESS (2); delivered while this thread pumps messages
        IntPtr hk1 = N.SetWinEventHook(0x000A, 0x000B, IntPtr.Zero, evProc, 0, 0, 2);
        double last = 0, lastMove = 0, lastFsCheck = -1000;
        bool fullscreen = false, idle = false;
        N.POINT prev; N.GetCursorPos(out prev);

        // The pointer must never be left blank: any exit from this loop - normal stop, a
        // ReloadRequested rebuild that throws, or an exception - runs the finally below.
        try
        {
            while (Running)
            {
                N.MSG msg;
                while (N.PeekMessage(out msg, IntPtr.Zero, 0, 0, 1)) { N.TranslateMessage(ref msg); N.DispatchMessage(ref msg); }
                if (ReloadRequested) { ReloadRequested = false; Destroy(); Build(); idle = false; }

                N.POINT p; N.GetCursorPos(out p);
                bool moved = p.X != prev.X || p.Y != prev.Y;

                // Idle: all copies hidden and the pointer hasn't moved -> just poll the pointer, nothing else.
                if (idle && !moved && !wt.Active) { Thread.Sleep(15); continue; }

                double now = clock.Elapsed.TotalMilliseconds;
                if (idle)
                {
                    // Waking up: seed the history with the resting position so the trail starts from there.
                    Push(now - 1, prev.X, prev.Y);
                    for (int i = 0; i < px.Length; i++) { px[i] = prev.X; py[i] = prev.Y; }
                    last = now - 4;
                    idle = false;
                }
                double dt = Math.Max(0.1, Math.Min(50, now - last)); last = now;
                if (moved) lastMove = now;
                prev = p;
                Push(now, p.X, p.Y);

                if (S.PauseInFullscreen && now - lastFsCheck > 250) { fullscreen = IsFullscreenForeground(); lastFsCheck = now; }
                // Timing follows the monitor the pointer is on; the windows themselves never get rebuilt.
                ResolveMonitor(p.X, p.Y);
                Settings F = A;
                bool off = Paused || !F.Enabled || (F.PauseInFullscreen && fullscreen);
                bool cursorOff = off || !F.CursorBlur;

                if (F.Mode == "cursor" && !cursorOff) RefreshCursorBitmap();

                // Frame blend: copies sit exactly where the pointer was during the last ShutterMs,
                // evenly spaced in time and equally faint, so together they read as one soft smear.
                bool anyVisible = false;
                int nCopies = Math.Min(F.Count, wins.Length);
                for (int i = 0; i < nCopies; i++)
                {
                    double delay = i * (double)F.ShutterMs / nCopies - F.LeadMs;
                    Sample(now - delay, out px[i], out py[i]);
                }
                // Strength = how solid the smear looks at any point. At any spot only the copies within
                // about one cursor-width overlap, so size each copy's opacity by that overlap count.
                double spread = 0;
                if (nCopies > 1) { double sx = px[0] - px[nCopies - 1], sy = py[0] - py[nCopies - 1]; spread = Math.Sqrt(sx * sx + sy * sy); }
                double spacing = nCopies > 1 ? spread / (nCopies - 1) : 1;
                double overlap = spacing > 0.01 ? Math.Max(1, Math.Min(nCopies, bmpW * 0.6 / spacing)) : nCopies;
                byte copyA = Settings.PerCopyAlpha(F.Strength, (int)Math.Round(overlap));
                // Slow movement stays sharp: fade the smear in only above MinSpeed.
                double spanMs = nCopies > 1 ? F.ShutterMs * (nCopies - 1.0) / nCopies : 1;
                double speed = spread / Math.Max(1, spanMs) * 1000 / Settings.DpiScale;
                double fade = Settings.SpeedFade(speed, F.MinSpeed);
                copyA = fade <= 0 ? (byte)0 : (byte)Math.Max(1, Math.Round(copyA * fade));

                for (int i = 0; i < nCopies; i++)
                {
                    double dx = px[i] - p.X, dy = py[i] - p.Y, dist = Math.Sqrt(dx * dx + dy * dy);
                    // Copy 0 stands in for the blanked pointer, so it is drawn at FULL brightness with
                    // its alpha taken from the slider alone, and it is exempt from the "dist < 1.0" cut
                    // below - that cut exists to drop the copy sitting on top of the visible pointer, and
                    // copy 0 IS the pointer here. Applying it zeroed the head at every normal speed, so
                    // the effect read as a straight on/off switch: 100% showed the real cursor, 99% showed
                    // nothing at all. ApplyContent keeps copy 0 unblurred at the same time.
                    bool isHead = i == 0 && F.NativeCursorOpacity < 100 && !cursorOff && copyA > 0;
                    byte a = Settings.CopyAlpha(isHead, F.NativeCursorOpacity, copyA, i, nCopies,
                                                F.CursorFalloff, cursorOff, dist);
                    // (checked after every multiplier: a copy already on screen must still be told to
                    // go to 0, or the last frame it was visible at stays painted)
                    if (a == 0 && curAlpha[i] == 0) continue;
                    curAlpha[i] = a;
                    if (a > 0) anyVisible = true;
                    var pt = new N.POINT { X = (int)Math.Round(px[i]) - hotX, Y = (int)Math.Round(py[i]) - hotY };
                    var bf = new N.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = a, Format = 1 };
                    N.UpdateLayeredWindowPos(wins[i], IntPtr.Zero, ref pt, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref bf, ULW_ALPHA);
                }
                // Spares belong to other monitors (max count was pre-allocated): just keep them invisible.
                for (int i = nCopies; i < wins.Length; i++) Hide(i);

                // v1.4 native-cursor opacity: blank the real pointer only while the trail is actually being
                // drawn, because copy 0 is what replaces it. The moment the smear fades out, the pointer is
                // still, or we are paused, the real cursor goes back - a blank pointer with nothing under it
                // is the one failure this app cannot ship. Hide()/Restore() are cheap no-ops when already in
                // that state, so this costs one bool compare per frame.
                // ...and never at 0%: there would be nothing to draw in its place.
                bool wantBlank = F.NativeCursorOpacity > 0 && F.NativeCursorOpacity < 100 && !off
                                 && F.CursorBlur && F.Mode == "cursor" && copyA > 0;
                if (wantBlank) SysCursor.Hide();
                else SysCursor.Restore();

                // The cursor copies only: the window-drag copies below belong to the dragged window's
                // own z-order and must not be lifted out of it.
                bool cursorVisible = anyVisible;

                // Idle: nothing drawn and pointer still -> sleep instead of running every frame.
                if (wt.Update(now, dt, off)) anyVisible = true;

                // 1.4.1: re-check the z-order when the smear appears and then at most every 100 ms -
                // fast enough for a 34 ms trail, and cheap because KeepOnTop returns early unless
                // something is actually sitting above us.
                if (cursorVisible != trailWasVisible || (cursorVisible && now - lastLayerCheck > 100))
                {
                    trailWasVisible = cursorVisible;
                    lastLayerCheck = now;
                    KeepOnTop();
                }

                if (!anyVisible && now - lastMove > 100) idle = true;
                else N.DwmFlush(); // pace to the display refresh rate
            }
        }
        finally
        {
            SysCursor.Restore();
        }
        N.UnhookWinEvent(hk1);
        Destroy();
    }

    void Build()
    {
        S = Settings.Load(settingsPath);
        // Never capture the pointer while our own blank is installed: we would copy the blank, and the
        // pointer would stay invisible even once the trail stopped.
        if (SysCursor.Hidden) SysCursor.Restore();
        double scale = N.GetDpiForSystem() / 96.0;
        DisposeContent();
        if (S.Mode == "cursor") contentSharp = CursorBitmap(out hotX, out hotY);
        else
        {
            int d = Math.Max(4, (int)Math.Round(S.Size * scale));
            contentSharp = new Bitmap(d + 2, d + 2, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(contentSharp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);
                int rgb; try { rgb = Convert.ToInt32(S.Color, 16); } catch { rgb = 0xFFFFFF; }
                using (var br = new SolidBrush(System.Drawing.Color.FromArgb(255, System.Drawing.Color.FromArgb(rgb))))
                    g.FillEllipse(br, 1, 1, d, d);
            }
            hotX = contentSharp.Width / 2; hotY = contentSharp.Height / 2;
        }
        // Post-blur is built here, once per content change: the hot loop never allocates.
        contentBlur = S.CursorPostBlur > 0 ? Img.Blur(contentSharp, S.CursorPostBlur) : contentSharp;
        bmpW = contentSharp.Width; bmpH = contentSharp.Height;

        // One window per copy of the BUSIEST attached monitor - computed through ForMonitor(), so a
        // manual-mode file's hand-tuned Count is honoured too - so switching screens only changes how
        // many are drawn, never the window set.
        int n = S.MaxMonitorCount();
        wins = new IntPtr[n]; px = new double[n]; py = new double[n]; curAlpha = new byte[n];
        N.POINT p; N.GetCursorPos(out p);
        for (int i = 0; i < n; i++)
        {
            wins[i] = CreateTrailWindow(bmpW, bmpH);
            px[i] = p.X; py[i] = p.Y;
        }
        ApplyContent();
        foreach (var w in wins) N.ShowWindow(w, 4); // SW_SHOWNOACTIVATE (alpha 0 = invisible)
        // Start on the display under the pointer so the very first frame already has its timing.
        activeMon = IntPtr.Zero; activeDev = null; A = S;
        ResolveMonitor(p.X, p.Y);
        wt.Build(S, "MotionBlurCursorDot");
    }

    // Which monitor is the pointer on? One cheap handle compare per frame; the enumeration and the
    // ForMonitor clone happen only when the pointer crosses onto a different display.
    void ResolveMonitor(int x, int y)
    {
        IntPtr hm = N.MonitorFromPoint(new N.POINT { X = x, Y = y }, 2); // MONITOR_DEFAULTTONEAREST
        if (hm == activeMon && A != null) return;
        activeMon = hm;
        string dev = null;
        MonitorInfo? mi = Monitors.At(x, y);
        if (mi.HasValue) dev = mi.Value.Device;
        if (dev == activeDev && A != null) return;
        activeDev = dev;
        A = dev == null ? S : S.ForMonitor(dev);
    }

    // Alpha 0 on a spare copy (skipped entirely while it is already invisible: idle stays cheap).
    void Hide(int i)
    {
        if (curAlpha[i] == 0) return;
        curAlpha[i] = 0;
        var pt = new N.POINT { X = (int)Math.Round(px[i]) - hotX, Y = (int)Math.Round(py[i]) - hotY };
        var bf = new N.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 0, Format = 1 };
        N.UpdateLayeredWindowPos(wins[i], IntPtr.Zero, ref pt, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref bf, ULW_ALPHA);
    }

    void SetContent(Bitmap bmp, byte alpha) { SetContent(bmp, 0, wins.Length, alpha); }

    // Put the copies back at the top of the desktop band, but only when something foreign is above
    // them: one GetWindow per check instead of 17 SetWindowPos calls every frame, which also stops us
    // fighting any other app that re-asserts itself. The Start menu and the other immersive bands are
    // out of reach for a normal app no matter what this does (docs/zorder-audit.md).
    void KeepOnTop()
    {
        if (wins.Length == 0) return;
        // Walk up the z-order past anything invisible (the shell keeps hidden tooltips and staging
        // windows above every visible window) and past our own copies: only a VISIBLE foreign window
        // can actually cover the smear, and re-asserting when there is none would just churn z-order.
        IntPtr above = N.GetWindow(wins[wins.Length - 1], GW_HWNDPREV);
        while (above != IntPtr.Zero && (Mine(above) || !N.IsWindowVisible(above)))
            above = N.GetWindow(above, GW_HWNDPREV);
        if (above == IntPtr.Zero) return;                  // nothing visible above us: already correct
        IntPtr topmost = new IntPtr(-1);                   // HWND_TOPMOST
        // 0..n-1 so the copies keep the stacking they were created with (the last one stays on top).
        for (int i = 0; i < wins.Length; i++)
            N.SetWindowPos(wins[i], topmost, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    bool Mine(IntPtr h)
    {
        for (int i = 0; i < wins.Length; i++) if (wins[i] == h) return true;
        return false;
    }

    // Load one bitmap into wins[from..to). Loading only the head copy (sharp) or only the tail
    // (blurred) is what lets copy 0 stay crisp while copies 1..n-1 carry the post-blur.
    void SetContent(Bitmap bmp, int from, int to, byte alpha)
    {
        if (bmp == null || wins.Length == 0) return;
        if (from < 0) from = 0;
        if (to > wins.Length) to = wins.Length;
        if (from >= to) return;
        IntPtr screen = N.GetDC(IntPtr.Zero), mem = N.CreateCompatibleDC(screen);
        IntPtr hb = bmp.GetHbitmap(System.Drawing.Color.FromArgb(0)), old = N.SelectObject(mem, hb);
        var size = new N.SIZE { cx = bmp.Width, cy = bmp.Height };
        var src = new N.POINT();
        for (int i = from; i < to; i++)
        {
            var dst = new N.POINT { X = (int)px[i] - hotX, Y = (int)py[i] - hotY };
            var bf = new N.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = alpha, Format = 1 };
            N.UpdateLayeredWindow(wins[i], screen, ref dst, ref size, mem, ref src, 0, ref bf, ULW_ALPHA);
            curAlpha[i] = alpha;
        }
        N.SelectObject(mem, old); N.DeleteObject(hb); N.DeleteDC(mem); N.ReleaseDC(IntPtr.Zero, screen);
        bmpW = bmp.Width; bmpH = bmp.Height;
    }

    // Copies go into ZBID_UIACCESS when this build is allowed to: that band sits above the Start menu,
    // Task View and every other shell surface, which no ordinary topmost window can reach. Without a
    // UIAccess token Windows refuses with ERROR_ACCESS_DENIED and the normal topmost window is used.
    IntPtr CreateTrailWindow(int cw, int ch)
    {
        const int EX = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
        IntPtr h = N.CreateWindowInBandEx(EX, "MotionBlurCursorDot", "", WS_POPUP, 0, 0, cw, ch,
            IntPtr.Zero, IntPtr.Zero, N.GetModuleHandle(IntPtr.Zero), IntPtr.Zero, ZBID_UIACCESS, 0);
        if (h != IntPtr.Zero) { uiBand = true; return h; }
        uiBand = false;
        return N.CreateWindowEx(EX, "MotionBlurCursorDot", "", WS_POPUP, 0, 0, cw, ch,
            IntPtr.Zero, IntPtr.Zero, N.GetModuleHandle(IntPtr.Zero), IntPtr.Zero);
    }

    // At NativeCursorOpacity 100 every copy uses the same (possibly blurred) bitmap - 1.3.0's look.
    // Below 100 copy 0 keeps the sharp bitmap because it stands in for the hidden pointer, and the
    // tail copies keep the post-blur.
    void ApplyContent()
    {
        if (contentSharp == null || wins.Length == 0) return;
        bool sharpHead = S != null && S.NativeCursorOpacity < 100 && S.Mode == "cursor";
        SetContent(sharpHead ? contentSharp : contentBlur, 0, 1, 0);
        if (wins.Length > 1) SetContent(contentBlur, 1, wins.Length, 0);
    }

    void DisposeContent()
    {
        if (contentBlur != null && !object.ReferenceEquals(contentBlur, contentSharp)) contentBlur.Dispose();
        if (contentSharp != null) contentSharp.Dispose();
        contentBlur = null; contentSharp = null;
    }

    // The pointer size chosen in Windows (Settings > Accessibility > Mouse pointer and touch, or the
    // older Mouse Properties dialog), in pixels at 100% scaling. Absent means the Windows default 32.
    static int CursorBasePx()
    {
        try
        {
            object o = Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Control Panel\Cursors", "CursorBaseSize", null);
            if (o != null)
            {
                int v = Convert.ToInt32(o);
                if (v >= 16 && v <= 512) return v;
            }
        }
        catch { }
        return 32;
    }

    // Physical pixels the pointer is actually drawn at on the monitor under (x, y).
    static int DrawnCursorPx(int x, int y)
    {
        double px = CursorBasePx() * (Monitors.DpiAt(x, y) / 96.0);
        return (int)Math.Max(8, Math.Min(512, Math.Round(px)));
    }

    // GetCursorInfo hands back the UNSCALED source icon, but Windows draws the pointer at the user's
    // cursor size, so copies are resized to match - otherwise the smear sits too small behind a big pointer.
    Bitmap CursorBitmap(out int hx, out int hy)
    {
        var ci = new N.CURSORINFO { cbSize = Marshal.SizeOf(typeof(N.CURSORINFO)) };
        N.GetCursorInfo(ref ci);
        lastCursor = ci.hCursor;
        hx = 0; hy = 0;
        if (ci.hCursor == IntPtr.Zero) return new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        N.ICONINFO ii;
        if (N.GetIconInfo(ci.hCursor, out ii))
        {
            hx = ii.xHotspot; hy = ii.yHotspot;
            if (ii.hbmMask != IntPtr.Zero) N.DeleteObject(ii.hbmMask);
            if (ii.hbmColor != IntPtr.Zero) N.DeleteObject(ii.hbmColor);
        }
        Bitmap raw;
        try { using (var ico = Icon.FromHandle(ci.hCursor)) raw = new Bitmap(ico.ToBitmap()); }
        catch { return new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb); }

        int want = DrawnCursorPx(ci.pt.X, ci.pt.Y);
        lastCursorPx = want;
        if (want <= 0 || Math.Abs(raw.Width - want) < 2) return raw; // already matching

        int w = want, hgt = Math.Max(1, (int)Math.Round(raw.Height * (double)want / raw.Width));
        var scaled = new Bitmap(w, hgt, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var gs = Graphics.FromImage(scaled))
        {
            gs.InterpolationMode = InterpolationMode.HighQualityBicubic;
            gs.PixelOffsetMode = PixelOffsetMode.HighQuality;
            gs.Clear(Color.Transparent);
            gs.DrawImage(raw, new Rectangle(0, 0, w, hgt));
        }
        // The hotspot is part of the image, so it scales with it.
        hx = (int)Math.Round(hx * (double)w / raw.Width);
        hy = (int)Math.Round(hy * (double)hgt / raw.Height);
        raw.Dispose();
        return scaled;
    }

    void RefreshCursorBitmap()
    {
        // While our blank is installed GetCursorInfo reports the blank, not the user's arrow: rebuilding
        // from it would draw an invisible pointer for ever.
        if (SysCursor.Hidden) return;
        var ci = new N.CURSORINFO { cbSize = Marshal.SizeOf(typeof(N.CURSORINFO)) };
        N.GetCursorInfo(ref ci);
        if (ci.hCursor == IntPtr.Zero) return;
        // Rebuild when the cursor image changes AND when the user changes their cursor size in Windows.
        int want = DrawnCursorPx(ci.pt.X, ci.pt.Y);
        if (ci.hCursor == lastCursor && want == lastCursorPx) return;
        DisposeContent();
        contentSharp = CursorBitmap(out hotX, out hotY);
        contentBlur = S.CursorPostBlur > 0 ? Img.Blur(contentSharp, S.CursorPostBlur) : contentSharp;
        ApplyContent();
    }

    void Destroy()
    {
        SysCursor.Restore(); // nothing is drawing any more, so the real pointer must come back
        DisposeContent();
        foreach (var w in wins) if (w != IntPtr.Zero) N.DestroyWindow(w);
        wins = new IntPtr[0];
        wt.Destroy();
    }

    void Push(double t, double x, double y)
    {
        hHead = (hHead + 1) % ht.Length; ht[hHead] = t; hx[hHead] = x; hy[hHead] = y;
        if (hCount < ht.Length) hCount++;
    }

    // Pointer position at time t (linear interpolation through the history).
    void Sample(double t, out double x, out double y) { Hist.Sample(ht, hx, hy, hHead, hCount, t, out x, out y); }

    static bool IsFullscreenForeground()
    {
        IntPtr fg = N.GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        var sb = new StringBuilder(64); N.GetClassName(fg, sb, 64);
        string cls = sb.ToString();
        if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
        // A maximized app (browser, editor...) is not a fullscreen game: its frame pokes past the
        // screen edges, so the rect test alone would wrongly pause the blur.
        if (N.IsZoomed(fg)) return false;
        if ((N.GetWindowLong(fg, -16) & 0x00C00000) == 0x00C00000) return false; // has a title bar (WS_CAPTION)
        N.RECT r; if (!N.GetWindowRect(fg, out r)) return false;
        var mi = new N.MONITORINFO { cbSize = Marshal.SizeOf(typeof(N.MONITORINFO)) };
        if (!N.GetMonitorInfo(N.MonitorFromWindow(fg, 2), ref mi)) return false;
        return r.L <= mi.rcMonitor.L && r.T <= mi.rcMonitor.T && r.R >= mi.rcMonitor.R && r.B >= mi.rcMonitor.B;
    }
}

static class Program
{
    [STAThread]
    static void Main()
    {
        bool created;
        using (var mutex = new Mutex(true, "MotionBlurCursor.SingleInstance", out created))
        {
            if (!created) return;
            N.SetProcessDpiAwarenessContext(new IntPtr(-4)); // per-monitor v2: real pixel coordinates
            // If a previous run was killed before it could restore, the pointer we inherit is the blank
            // this app installs. Reloading the user's scheme is the same repair: do it, then carry on.
            SysCursor.RepairIfBlank();

            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            string settingsPath = SettingsPathFor(dir);
            var r = new Renderer(settingsPath);
            var t = new Thread(r.Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            t.Start();

            Application.EnableVisualStyles();
            App.Run(r, t, settingsPath);
        }
    }

    // Settings live beside the exe (the portable case). A UIAccess build has to sit under Program Files,
    // which is not writable, so that install keeps its settings in %LOCALAPPDATA%\Blurr instead of
    // silently failing every save. The first run copies the shipped settings.ini across.
    static string SettingsPathFor(string exeDir)
    {
        string beside = Path.Combine(exeDir, "settings.ini");
        try
        {
            string probe = Path.Combine(exeDir, ".write-test");
            using (var fs = new FileStream(probe, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            return beside;
        }
        catch (Exception) { }
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blurr");
            Directory.CreateDirectory(dir);
            string alt = Path.Combine(dir, "settings.ini");
            if (!File.Exists(alt) && File.Exists(beside)) { try { File.Copy(beside, alt); } catch (Exception) { } }
            return alt;
        }
        catch (Exception) { }
        return beside;
    }
}
