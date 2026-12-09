// Blurr (motion blur cursor) - tray menu and settings window (Windows 11 style, dark, custom drawn).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Theme
{
    public static readonly float K = N.GetDpiForSystem() / 96f;
    public static int P(float v) { return (int)Math.Round(v * K); }

    public static readonly Color Bg = Color.FromArgb(32, 32, 32);
    public static readonly Color Card = Color.FromArgb(43, 43, 43);
    public static readonly Color CardBorder = Color.FromArgb(54, 54, 54);
    public static readonly Color Text = Color.FromArgb(255, 255, 255);
    public static readonly Color Sub = Color.FromArgb(166, 166, 166);
    public static readonly Color Dim = Color.FromArgb(105, 105, 105);
    public static readonly Color Accent = Color.FromArgb(145, 80, 240);
    public static readonly Color AccentHi = Color.FromArgb(162, 104, 245);
    public static readonly Color Track = Color.FromArgb(78, 78, 78);
    public static readonly Color MenuBg = Color.FromArgb(44, 44, 44);
    public static readonly Color MenuHover = Color.FromArgb(61, 61, 61);
    public static readonly Color MenuSep = Color.FromArgb(66, 66, 66);

    static readonly string UiFamily = Pick("Segoe UI Variable Text", "Segoe UI");
    static readonly string DisplayFamily = Pick("Segoe UI Variable Display", "Segoe UI");
    static readonly string IconFamily = Pick("Segoe Fluent Icons", "Segoe MDL2 Assets");

    static string Pick(params string[] names)
    {
        foreach (var n in names) { try { using (new FontFamily(n)) return n; } catch { } }
        return "Segoe UI";
    }

    public static Font Ui(float px, FontStyle st = FontStyle.Regular) { return new Font(UiFamily, px * K, st, GraphicsUnit.Pixel); }
    public static Font Display(float px, FontStyle st = FontStyle.Regular) { return new Font(DisplayFamily, px * K, st, GraphicsUnit.Pixel); }
    public static Font Glyph(float px) { return new Font(IconFamily, px * K, FontStyle.Regular, GraphicsUnit.Pixel); }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    public static void Fill(Graphics g, Color c, RectangleF r, float rad)
    {
        using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
    }

    public static void Stroke(Graphics g, Color c, RectangleF r, float rad, float w)
    {
        using (var p = Round(r, rad)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p);
    }

    const TextFormatFlags TF = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
    public static void Draw(Graphics g, string s, Font f, Color c, int x, int y) { TextRenderer.DrawText(g, s, f, new Point(x, y), c, TF); }
    public static void DrawRight(Graphics g, string s, Font f, Color c, int right, int y)
    {
        var sz = TextRenderer.MeasureText(g, s, f, Size.Empty, TF);
        TextRenderer.DrawText(g, s, f, new Point(right - sz.Width, y), c, TF);
    }
    public static void DrawCentered(Graphics g, string s, Font f, Color c, Rectangle r)
    {
        TextRenderer.DrawText(g, s, f, r, c, TF | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    // Icon-font glyphs: greyscale anti-aliasing (ClearType adds colour fringes to thin icon strokes)
    public static void DrawGlyph(Graphics g, string s, Font f, Color c, int x, int y)
    {
        var old = g.TextRenderingHint;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, StringFormat.GenericTypographic);
        g.TextRenderingHint = old;
    }
    public static int Measure(string s, Font f) { return TextRenderer.MeasureText(s, f, Size.Empty, TF).Width; }

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    // --- DWM: dark title bar, rounded corners, border/caption colours ---
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    static int Ref(Color c) { return c.R | (c.G << 8) | (c.B << 16); }
    public static void DarkWindow(IntPtr h, Color caption)
    {
        int one = 1; DwmSetWindowAttribute(h, 20, ref one, 4);   // DWMWA_USE_IMMERSIVE_DARK_MODE
        int cap = Ref(caption); DwmSetWindowAttribute(h, 35, ref cap, 4); // DWMWA_CAPTION_COLOR
    }
    public static void RoundPopup(IntPtr h, Color border)
    {
        int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4); // DWMWA_WINDOW_CORNER_PREFERENCE = ROUND
        int b = Ref(border); DwmSetWindowAttribute(h, 34, ref b, 4); // DWMWA_BORDER_COLOR
        int one = 1; DwmSetWindowAttribute(h, 20, ref one, 4);
    }

    // --- Icons: soft rounded pointer (tip, bottom corner, inner notch, right corner in a unit square) ---
    static readonly float[,] Ptr = { { 0.10f, 0.06f }, { 0.30f, 0.94f }, { 0.46f, 0.60f }, { 0.94f, 0.52f } };

    public static void DrawPointer(Graphics g, float x, float y, float s, Color c)
    {
        var pts = new PointF[Ptr.GetLength(0)];
        for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(x + Ptr[i, 0] * s, y + Ptr[i, 1] * s);
        using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
        using (var pen = new Pen(c, s * 0.13f) { LineJoin = LineJoin.Round }) g.DrawPolygon(pen, pts); // rounds the corners
    }

    // App icon: lavender tile, white pointer, faint blur swept down-left along the pointer's edges.
    public static void DrawAppIcon(Graphics g, RectangleF r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float S = r.Width;
        var tile = new RectangleF(r.X + S * 0.02f, r.Y + S * 0.02f, S * 0.96f, S * 0.96f);
        float ps = tile.Width * 0.52f, px = tile.X + tile.Width * 0.5f - ps * 0.47f, py = tile.Y + tile.Height * 0.5f - ps * 0.49f;
        using (var path = Round(tile, tile.Width * 0.227f))
        {
            using (var br = new LinearGradientBrush(tile, Color.FromArgb(196, 202, 250), Color.FromArgb(140, 150, 236), 45f))
                g.FillPath(br, path);
            if (S >= 40)
            {
                var st = g.Save(); g.SetClip(path);
                const int n = 80; const float amax = 3.0f, len = 1.15f, slope = 0.58f;
                for (int i = n; i >= 1; i--)
                {
                    float f = i / (float)n, v = amax * (1 - f) + 1;
                    int a = (int)Math.Floor(v); if (v - a > (i * 0.618f) % 1) a++;
                    DrawPointer(g, px - len * ps * f, py + len * slope * ps * f, ps, Color.FromArgb(a, 255, 255, 255));
                }
                g.Restore(st);
            }
        }
        DrawPointer(g, px, py, ps, Color.White);
    }

    // Tray icon: plain white pointer (monochrome, like other tray icons).
    public static void DrawTrayIcon(Graphics g, RectangleF r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = r.Width * 0.80f;
        DrawPointer(g, r.X + r.Width * 0.5f - s * 0.52f, r.Y + r.Height * 0.5f - s * 0.50f, s, Color.White);
    }

    public static Icon MakeIcon(int size) { return Render(size, DrawAppIcon); }
    public static Icon MakeTrayIcon(int size) { return Render(size, DrawTrayIcon); }

    static Icon Render(int size, Action<Graphics, RectangleF> draw)
    {
        using (var bmp = new Bitmap(size, size))
        {
            using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); draw(g, new RectangleF(0, 0, size, size)); }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }
}

// Current refresh rate of the monitor under the mouse.
static class Display
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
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
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);

    public static int CurrentHz()
    {
        var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        string dev = Screen.FromPoint(Cursor.Position).DeviceName;
        if (!EnumDisplaySettings(dev, -1, ref dm)) return 0; // ENUM_CURRENT_SETTINGS
        return dm.dmDisplayFrequency > 1 ? dm.dmDisplayFrequency : 0;
    }
}

static class App
{
    public static Settings S;
    public static string SettingsPath;
    public static Renderer R;
    public static NotifyIcon Tray;
    public static event Action Changed;
    public const string Version = "1.5.0";
    public const string Repo = "https://github.com/Amith-John/motion-blur-cursor";

    static Thread worker;
    static System.Windows.Forms.Timer saveTimer;
    static SettingsForm form;
    static TrayMenu menu;

    [DllImport("user32")] static extern int GetSystemMetrics(int i);

    public static void Run(Renderer r, Thread t, string path)
    {
        R = r; worker = t; SettingsPath = path;
        for (int i = 0; i < 10 && S == null; i++) { try { S = Settings.Load(path); } catch (IOException) { Thread.Sleep(50); } }
        if (S == null) S = new Settings();
        R.Paused = !S.Enabled;

        saveTimer = new System.Windows.Forms.Timer { Interval = 120 };
        saveTimer.Tick += (a, b) => Flush();

        int ic = Math.Max(16, GetSystemMetrics(49)); // SM_CXSMICON
        Tray = new NotifyIcon { Icon = Theme.MakeTrayIcon(ic), Text = "Blurr", Visible = true };
        Tray.MouseUp += (s, e) =>
        {
            if (e.Button == MouseButtons.Right) ShowMenu();
            else if (e.Button == MouseButtons.Left) ShowSettings();
        };
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--settings") > 0) ShowSettings();
        Application.Run();
        Tray.Visible = false;
        Tray.Dispose();
    }

    // Settings changed in the UI: save (debounced) and let the renderer reload.
    public static void Commit()
    {
        saveTimer.Stop(); saveTimer.Start();
        if (Changed != null) Changed();
    }

    static void Flush()
    {
        saveTimer.Stop();
        try { S.Save(SettingsPath); R.ReloadRequested = true; } catch (IOException) { saveTimer.Start(); }
    }

    public static void ReloadFromFile()
    {
        try { S = Settings.Load(SettingsPath); } catch (IOException) { }
        R.ReloadRequested = true;
        if (Changed != null) Changed();
    }

    public static bool Paused
    {
        // Master switch: saved in settings (Enabled=0/1) so it survives restarts; R.Paused applies it
        // to the renderer immediately, before the debounced save + reload.
        get { return !S.Enabled; }
        set { S.Enabled = !value; R.Paused = value; Commit(); }
    }

    // --- Launch at startup (HKCU Run key). Also cleans up entries from the old "Motion Blur Cursor" name. ---
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Blurr", OldRunName = "MotionBlurCursor";
    static string OldStartupLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Motion Blur Cursor.lnk"); } }

    public static bool Startup
    {
        get
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    if (k != null && (k.GetValue(RunName) != null || k.GetValue(OldRunName) != null)) return true;
            }
            catch { }
            return File.Exists(OldStartupLnk);
        }
        set
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                    k.DeleteValue(OldRunName, false);
                }
                if (File.Exists(OldStartupLnk)) File.Delete(OldStartupLnk);
            }
            catch { }
            if (Changed != null) Changed();
        }
    }

    public static void ShowSettings()
    {
        if (menu != null && !menu.IsDisposed) menu.Close();
        if (form == null || form.IsDisposed) form = new SettingsForm();
        if (!form.Visible) form.Show();
        if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
        form.Activate();
    }

    public static void ShowMenu()
    {
        if (menu != null && !menu.IsDisposed) menu.Close();
        menu = new TrayMenu();
        menu.ShowAt(Cursor.Position);
    }

    public static void Exit()
    {
        if (saveTimer.Enabled) Flush();
        R.Running = false;
        Tray.Visible = false;
        worker.Join(500);
        Application.Exit();
    }

    public static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(url); } catch { }
    }
}

// ---------------------------------------------------------------------------------------------
// Tray menu: dark rounded popup with icons, like the Windows 11 shell menus.
class TrayMenu : Form
{
    class Item
    {
        public string Glyph; public Func<string> Label; public Func<bool> Toggle; public Action Act; public bool Sep;
    }

    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);

    readonly List<Item> items = new List<Item>();
    readonly List<Rectangle> rects = new List<Rectangle>();
    int hover = -1;
    readonly Font font = Theme.Ui(14), icon = Theme.Glyph(16);

    public TrayMenu()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; BackColor = Theme.MenuBg; KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

        items.Add(new Item { Glyph = "", Label = () => App.Paused ? "Resume" : "Pause", Act = () => App.Paused = !App.Paused });
        items[0].Glyph = null;
        items.Add(new Item { Sep = true });
        items.Add(new Item { Glyph = "", Label = () => "Cursor blur", Toggle = () => App.S.CursorBlur, Act = () => { App.S.CursorBlur = !App.S.CursorBlur; App.Commit(); } });
        items.Add(new Item { Glyph = "", Label = () => "Window blur", Toggle = () => App.S.WindowBlur, Act = () => { App.S.WindowBlur = !App.S.WindowBlur; App.Commit(); } });
        items.Add(new Item { Sep = true });
        items.Add(new Item { Glyph = "", Label = () => "Settings", Act = App.ShowSettings });
        items.Add(new Item { Glyph = "", Label = () => "Reload settings file", Act = App.ReloadFromFile });
        items.Add(new Item { Sep = true });
        items.Add(new Item { Glyph = "", Label = () => "Exit", Act = App.Exit });

        int pad = Theme.P(5), y = pad, w = Theme.P(248);
        foreach (var it in items)
        {
            int h = it.Sep ? Theme.P(9) : Theme.P(38);
            rects.Add(new Rectangle(pad, y, w - 2 * pad, h));
            y += h;
        }
        ClientSize = new Size(w, y + pad);
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; } // WS_EX_TOOLWINDOW: no Alt+Tab entry
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.RoundPopup(Handle, Theme.MenuSep); }

    public void ShowAt(Point p)
    {
        var wa = Screen.FromPoint(p).WorkingArea;
        int x = p.X, y = p.Y - Height;
        if (x + Width > wa.Right) x = p.X - Width;
        if (x < wa.Left) x = wa.Left;
        if (y < wa.Top) y = Math.Min(p.Y, wa.Bottom - Height);
        Location = new Point(x, y);
        Show(); Activate(); SetForegroundWindow(Handle);
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Close(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.MenuBg);
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i]; var r = rects[i];
            if (it.Sep)
            {
                using (var pen = new Pen(Theme.MenuSep, Math.Max(1, Theme.P(1))))
                    g.DrawLine(pen, r.X - Theme.P(1), r.Y + r.Height / 2, r.Right + Theme.P(1), r.Y + r.Height / 2);
                continue;
            }
            if (i == hover) Theme.Fill(g, Theme.MenuHover, r, Theme.P(5));
            string glyph = it.Glyph ?? (App.Paused ? "" : "");
            int ty = r.Y + (r.Height - font.Height) / 2;
            Theme.DrawGlyph(g, glyph, icon, Theme.Text, r.X + Theme.P(12), r.Y + (r.Height - icon.Height) / 2 + Theme.P(1));
            Theme.Draw(g, it.Label(), font, Theme.Text, r.X + Theme.P(44), ty);
            if (it.Toggle != null) MiniSwitch(g, it.Toggle(), new RectangleF(r.Right - Theme.P(48), r.Y + (r.Height - Theme.P(18)) / 2f, Theme.P(36), Theme.P(18)));
        }
    }

    static void MiniSwitch(Graphics g, bool on, RectangleF r)
    {
        float rad = r.Height / 2, k = r.Height * (on ? 0.28f : 0.22f);
        if (on) Theme.Fill(g, Theme.Accent, r, rad);
        else Theme.Stroke(g, Theme.Sub, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), rad, Math.Max(1f, Theme.K));
        float cx = on ? r.Right - rad : r.X + rad, cy = r.Y + rad;
        using (var b = new SolidBrush(on ? Color.White : Theme.Sub)) g.FillEllipse(b, cx - k, cy - k, 2 * k, 2 * k);
    }

    int HitTest(Point p)
    {
        for (int i = 0; i < rects.Count; i++) if (!items[i].Sep && rects[i].Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e) { int h = HitTest(e.Location); if (h != hover) { hover = h; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { int h = HitTest(e.Location); if (h >= 0) Run(h); }

    void Run(int i)
    {
        var act = items[i].Act;
        Close();
        BeginInvokeSafe(act);
    }

    static void BeginInvokeSafe(Action a)
    {
        var t = new System.Windows.Forms.Timer { Interval = 1 };
        t.Tick += (s, e) => { t.Stop(); t.Dispose(); a(); };
        t.Start();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        if (keyData == Keys.Down || keyData == Keys.Up)
        {
            int d = keyData == Keys.Down ? 1 : -1, i = hover;
            for (int n = 0; n < items.Count; n++) { i = (i + d + items.Count) % items.Count; if (!items[i].Sep) break; }
            hover = i; Invalidate(); return true;
        }
        if (keyData == Keys.Enter && hover >= 0) { Run(hover); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing) { if (disposing) { font.Dispose(); icon.Dispose(); } base.Dispose(disposing); }
}

// ---------------------------------------------------------------------------------------------
// One named look. Every value a preset owns lives here (and nowhere else) so presets can later be
// captured, appended, removed and renamed at runtime without touching the menu code: the popup
// indexes this list, the picker hands back an index, and ApplyPreset() reads it fresh each time.
class Preset
{
    public string Name;
    public int CursorStrength, CursorShutterMs, CursorMinSpeed, CursorCount, CursorLeadMs,
               CursorFalloff, CursorPostBlur, NativeCursorOpacity,
               WindowStrength, WindowShutterMs, WindowMinSpeed, WindowCopies, WindowLeadMs,
               WindowFalloff, WindowPostBlur;
    public bool WindowOnTop;

    public Preset() { }

    public Preset Clone() { return (Preset)MemberwiseClone(); }

    // Copy every preset value (not the name) across, so an overwrite keeps the target's name and
    // position in the list and only takes the new numbers.
    public void CopyValuesFrom(Preset o)
    {
        if (o == null) return;
        CursorStrength = o.CursorStrength;
        CursorShutterMs = o.CursorShutterMs;
        CursorMinSpeed = o.CursorMinSpeed;
        CursorCount = o.CursorCount;
        CursorLeadMs = o.CursorLeadMs;
        CursorFalloff = o.CursorFalloff;
        CursorPostBlur = o.CursorPostBlur;
        NativeCursorOpacity = o.NativeCursorOpacity;
        WindowStrength = o.WindowStrength;
        WindowShutterMs = o.WindowShutterMs;
        WindowMinSpeed = o.WindowMinSpeed;
        WindowCopies = o.WindowCopies;
        WindowLeadMs = o.WindowLeadMs;
        WindowFalloff = o.WindowFalloff;
        WindowPostBlur = o.WindowPostBlur;
        WindowOnTop = o.WindowOnTop;
    }

    public bool SameAs(Preset o)
    {
        return o != null && CursorStrength == o.CursorStrength && CursorShutterMs == o.CursorShutterMs &&
               CursorMinSpeed == o.CursorMinSpeed && CursorCount == o.CursorCount && CursorLeadMs == o.CursorLeadMs &&
               CursorFalloff == o.CursorFalloff && CursorPostBlur == o.CursorPostBlur &&
               NativeCursorOpacity == o.NativeCursorOpacity &&
               WindowStrength == o.WindowStrength && WindowShutterMs == o.WindowShutterMs &&
               WindowMinSpeed == o.WindowMinSpeed && WindowCopies == o.WindowCopies &&
               WindowLeadMs == o.WindowLeadMs && WindowFalloff == o.WindowFalloff &&
               WindowPostBlur == o.WindowPostBlur && WindowOnTop == o.WindowOnTop;
    }

    // The dirty test: does the live look differ from this preset on any of its 16 values?
    // Pure read - it must never touch App.S or App.Commit(), or Sync -> dirty -> Sync would loop
    // and dragging a slider back onto the preset's value would fight the user.
    public bool Matches(Settings s)
    {
        if (s == null) return false;
        return CursorStrength == s.Strength && CursorShutterMs == s.ShutterMs && CursorMinSpeed == s.MinSpeed &&
               CursorCount == s.Count && CursorLeadMs == s.LeadMs && CursorFalloff == s.CursorFalloff &&
               CursorPostBlur == s.CursorPostBlur && NativeCursorOpacity == s.NativeCursorOpacity &&
               WindowStrength == s.WindowStrength && WindowShutterMs == s.WindowShutterMs &&
               WindowMinSpeed == s.WindowMinSpeed && WindowCopies == s.WindowCopies &&
               WindowLeadMs == s.WindowLeadMs && WindowFalloff == s.WindowFalloff &&
               WindowPostBlur == s.WindowPostBlur && WindowOnTop == s.WindowOnTop;
    }

    // Write this look onto the live settings. Mode / Size / Color / Enabled / CursorBlur /
    // WindowBlur / PauseInFullscreen / MonitorHz are deliberately not preset values.
    public void Apply()
    {
        Settings s = App.S;
        if (s == null) return;
        s.Strength = CursorStrength;
        s.ShutterMs = CursorShutterMs;
        s.MinSpeed = CursorMinSpeed;
        s.Count = CursorCount;
        s.LeadMs = CursorLeadMs;
        s.CursorFalloff = CursorFalloff;
        s.CursorPostBlur = CursorPostBlur;
        s.NativeCursorOpacity = NativeCursorOpacity;
        s.WindowStrength = WindowStrength;
        s.WindowShutterMs = WindowShutterMs;
        s.WindowMinSpeed = WindowMinSpeed;
        s.WindowCopies = WindowCopies;
        s.WindowLeadMs = WindowLeadMs;
        s.WindowFalloff = WindowFalloff;
        s.WindowPostBlur = WindowPostBlur;
        s.WindowOnTop = WindowOnTop;
    }

    // Read the live settings back out into a preset of this name (the "Save Preset" follow-up).
    public static Preset Capture(string name)
    {
        var p = new Preset();
        p.Name = name;
        Settings s = App.S;
        if (s == null) return p;
        p.CursorStrength = s.Strength;
        p.CursorShutterMs = s.ShutterMs;
        p.CursorMinSpeed = s.MinSpeed;
        p.CursorCount = s.Count;
        p.CursorLeadMs = s.LeadMs;
        p.CursorFalloff = s.CursorFalloff;
        p.CursorPostBlur = s.CursorPostBlur;
        p.NativeCursorOpacity = s.NativeCursorOpacity;
        p.WindowStrength = s.WindowStrength;
        p.WindowShutterMs = s.WindowShutterMs;
        p.WindowMinSpeed = s.WindowMinSpeed;
        p.WindowCopies = s.WindowCopies;
        p.WindowLeadMs = s.WindowLeadMs;
        p.WindowFalloff = s.WindowFalloff;
        p.WindowPostBlur = s.WindowPostBlur;
        p.WindowOnTop = s.WindowOnTop;
        return p;
    }

    // The six shipped looks, in the order the popup lists them.
    public static List<Preset> BuiltIn()
    {
        var list = new List<Preset>();
        list.Add(new Preset
        {
            Name = "Amith John (dev)",
            CursorStrength = 45, CursorShutterMs = 25, CursorMinSpeed = 600, CursorCount = 20, CursorLeadMs = 6,
            CursorFalloff = 0, CursorPostBlur = 0, NativeCursorOpacity = 100,
            WindowStrength = 25, WindowShutterMs = 17, WindowMinSpeed = 400, WindowCopies = 8, WindowLeadMs = 0,
            WindowFalloff = 0, WindowPostBlur = 0, WindowOnTop = false
        });
        list.Add(new Preset
        {
            Name = "DrGekoz",
            CursorStrength = 90, CursorShutterMs = 34, CursorMinSpeed = 400, CursorCount = 17, CursorLeadMs = 8,
            CursorFalloff = 35, CursorPostBlur = 3, NativeCursorOpacity = 41,
            WindowStrength = 32, WindowShutterMs = 41, WindowMinSpeed = 400, WindowCopies = 7, WindowLeadMs = 0,
            WindowFalloff = 35, WindowPostBlur = 1, WindowOnTop = true
        });
        list.Add(new Preset
        {
            Name = "Silk",
            CursorStrength = 55, CursorShutterMs = 28, CursorMinSpeed = 700, CursorCount = 24, CursorLeadMs = 10,
            CursorFalloff = 60, CursorPostBlur = 4, NativeCursorOpacity = 85,
            WindowStrength = 30, WindowShutterMs = 22, WindowMinSpeed = 450, WindowCopies = 10, WindowLeadMs = 0,
            WindowFalloff = 60, WindowPostBlur = 4, WindowOnTop = false
        });
        list.Add(new Preset
        {
            Name = "Phantom",
            CursorStrength = 35, CursorShutterMs = 45, CursorMinSpeed = 900, CursorCount = 30, CursorLeadMs = 12,
            CursorFalloff = 120, CursorPostBlur = 4, NativeCursorOpacity = 45,
            WindowStrength = 22, WindowShutterMs = 40, WindowMinSpeed = 400, WindowCopies = 10, WindowLeadMs = 0,
            WindowFalloff = 120, WindowPostBlur = 4, WindowOnTop = true
        });
        list.Add(new Preset
        {
            Name = "Snap",
            CursorStrength = 70, CursorShutterMs = 14, CursorMinSpeed = 1200, CursorCount = 12, CursorLeadMs = 8,
            CursorFalloff = 20, CursorPostBlur = 0, NativeCursorOpacity = 100,
            WindowStrength = 28, WindowShutterMs = 12, WindowMinSpeed = 600, WindowCopies = 6, WindowLeadMs = 0,
            WindowFalloff = 20, WindowPostBlur = 0, WindowOnTop = false
        });
        list.Add(new Preset
        {
            Name = "Vapour",
            CursorStrength = 60, CursorShutterMs = 40, CursorMinSpeed = 800, CursorCount = 26, CursorLeadMs = 14,
            CursorFalloff = 200, CursorPostBlur = 4, NativeCursorOpacity = 30,
            WindowStrength = 26, WindowShutterMs = 38, WindowMinSpeed = 400, WindowCopies = 9, WindowLeadMs = 0,
            WindowFalloff = 200, WindowPostBlur = 4, WindowOnTop = true
        });
        return list;
    }
}

// ---------------------------------------------------------------------------------------------
// Preset edits on disk: presets.ini beside settings.ini. The six built-in looks stay in code; this
// file carries only what deviates - a built-in the user overwrote, plus presets saved as new.
// Reads are tolerant (people hand-edit these files) and writes are atomic (a crash must not cost
// the file), and every number is clamped to the range its slider offers.
static class PresetStore
{
    public const int BuiltInCount = 6;   // Preset.BuiltIn() ships exactly six, in popup order
    const int MaxNameLength = 40;

    // Same folder as settings.ini; falls back to the exe folder if that path has no directory part.
    public static string FilePath()
    {
        string dir = null;
        if (App.SettingsPath != null) { try { dir = System.IO.Path.GetDirectoryName(App.SettingsPath); } catch { } }
        if (string.IsNullOrEmpty(dir)) { try { dir = Application.StartupPath; } catch { } }
        if (string.IsNullOrEmpty(dir)) dir = ".";
        return System.IO.Path.Combine(dir, "presets.ini");
    }

    static int Clamp(int v, int lo, int hi)
    {
        return v < lo ? lo : (v > hi ? hi : v);
    }

    // Merge the file OVER the in-code looks by name (case-insensitive). An existing name takes the
    // file's values in its built-in position; a new name is appended and sorts with the customs.
    public static List<Preset> Load()
    {
        List<Preset> list = Preset.BuiltIn();
        string path = FilePath();
        string[] lines;
        try
        {
            if (!File.Exists(path)) return list;        // no file = pure built-ins
            lines = File.ReadAllLines(path);
        }
        catch (Exception) { return list; }              // unreadable: still a working app

        Preset cur = null;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;   // comment / blank
            if (line[0] == '[')
            {
                cur = null;
                int end = line.IndexOf(']');
                if (end < 2) continue;                  // malformed header: drop its keys
                string name = line.Substring(1, end - 1).Trim();
                if (name.Length == 0 || name.Length > MaxNameLength) continue;
                for (int j = 0; j < list.Count; j++)
                    if (string.Compare(list[j].Name, name, StringComparison.OrdinalIgnoreCase) == 0) { cur = list[j]; break; }
                if (cur == null) { cur = new Preset(); cur.Name = name; list.Add(cur); }
                continue;
            }
            if (cur == null) continue;                  // keys before any header are ignored
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            ApplyKey(cur, line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
        }
        SortCustoms(list);
        return list;
    }

    // Keep the six built-ins in shipped order; put the customs after them, alphabetically.
    static void SortCustoms(List<Preset> list)
    {
        if (list.Count <= BuiltInCount) return;
        List<Preset> customs = list.GetRange(BuiltInCount, list.Count - BuiltInCount);
        customs.Sort(delegate(Preset a, Preset b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
        list.RemoveRange(BuiltInCount, list.Count - BuiltInCount);
        list.AddRange(customs);
    }

    // Unknown keys are ignored, values that do not parse leave the fallback (built-in or zero) in
    // place, and every accepted number goes through the same range its slider uses.
    static void ApplyKey(Preset p, string key, string val)
    {
        int n;
        bool num = int.TryParse(val, out n);
        switch (key.ToLowerInvariant())
        {
            case "cursorstrength": if (num) p.CursorStrength = Clamp(n, 5, 90); break;
            case "cursorshutterms": if (num) p.CursorShutterMs = Clamp(n, 8, 60); break;
            case "cursorminspeed": if (num) p.CursorMinSpeed = Clamp(n, Settings.SpeedFloor, Settings.SpeedCeiling); break;
            case "cursorcount": if (num) p.CursorCount = Clamp(n, 4, 40); break;
            case "cursorleadms": if (num) p.CursorLeadMs = Clamp(n, 0, 20); break;
            case "cursorfalloff": if (num) p.CursorFalloff = Clamp(n, 0, 250); break;
            case "cursorpostblur": if (num) p.CursorPostBlur = Clamp(n, 0, 4); break;
            case "nativecursoropacity": if (num) p.NativeCursorOpacity = Clamp(n, 0, 100); break;
            case "windowstrength": if (num) p.WindowStrength = Clamp(n, 5, 90); break;
            case "windowshutterms": if (num) p.WindowShutterMs = Clamp(n, 8, 60); break;
            case "windowminspeed": if (num) p.WindowMinSpeed = Clamp(n, Settings.SpeedFloor, Settings.SpeedCeiling); break;
            case "windowcopies": if (num) p.WindowCopies = Clamp(n, 2, 16); break;
            case "windowleadms": if (num) p.WindowLeadMs = Clamp(n, 0, 20); break;
            case "windowfalloff": if (num) p.WindowFalloff = Clamp(n, 0, 250); break;
            case "windowpostblur": if (num) p.WindowPostBlur = Clamp(n, 0, 4); break;
            case "windowontop": p.WindowOnTop = val != "0" && val.ToLowerInvariant() != "false"; break;
        }
    }

    // One section per overridden built-in or saved custom; untouched built-ins are not written, so
    // deleting a section is the documented way back to the shipped values.
    public static void Save(List<Preset> presets)
    {
        if (presets == null) return;
        string path = FilePath();
        string dir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

        string tmp = path + ".tmp";
        File.WriteAllText(tmp, Build(presets));
        try
        {
            if (File.Exists(path)) File.Replace(tmp, path, null);   // atomic on NTFS
            else File.Move(tmp, path);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            throw;
        }
    }

    static string Build(List<Preset> presets)
    {
        string NL = Environment.NewLine;
        List<Preset> built = Preset.BuiltIn();
        string s = "; Blurr presets. Only looks that differ from the built-ins are stored here." + NL +
                   "; Delete a section to fall back to the shipped values for that name." + NL;
        for (int i = 0; i < presets.Count; i++)
        {
            Preset p = presets[i];
            if (p.Name == null || p.Name.Trim().Length == 0) continue;
            if (i < BuiltInCount && SameAsBuiltIn(p, built)) continue;
            s += NL + "[" + p.Name + "]" + NL + Lines(p);
        }
        return s;
    }

    static bool SameAsBuiltIn(Preset p, List<Preset> built)
    {
        for (int i = 0; i < built.Count; i++)
            if (string.Compare(built[i].Name, p.Name, StringComparison.OrdinalIgnoreCase) == 0) return p.SameAs(built[i]);
        return false;
    }

    static string Num(string key, int v) { return key + "=" + v + Environment.NewLine; }
    static string Flag(string key, bool v) { return key + "=" + (v ? 1 : 0) + Environment.NewLine; }

    static string Lines(Preset p)
    {
        return Num("CursorStrength", p.CursorStrength) +
               Num("CursorShutterMs", p.CursorShutterMs) +
               Num("CursorMinSpeed", p.CursorMinSpeed) +
               Num("CursorCount", p.CursorCount) +
               Num("CursorLeadMs", p.CursorLeadMs) +
               Num("CursorFalloff", p.CursorFalloff) +
               Num("CursorPostBlur", p.CursorPostBlur) +
               Num("NativeCursorOpacity", p.NativeCursorOpacity) +
               Num("WindowStrength", p.WindowStrength) +
               Num("WindowShutterMs", p.WindowShutterMs) +
               Num("WindowMinSpeed", p.WindowMinSpeed) +
               Num("WindowCopies", p.WindowCopies) +
               Num("WindowLeadMs", p.WindowLeadMs) +
               Num("WindowFalloff", p.WindowFalloff) +
               Num("WindowPostBlur", p.WindowPostBlur) +
               Flag("WindowOnTop", p.WindowOnTop);
    }

    // Insert a new custom just after the built-ins, in the alphabetical spot a reload would put it,
    // so the popup order does not jump the first time the app restarts. Returns its index.
    public static int InsertCustom(List<Preset> presets, Preset p)
    {
        int i = Math.Min(BuiltInCount, presets.Count);
        while (i < presets.Count && string.Compare(presets[i].Name, p.Name, StringComparison.OrdinalIgnoreCase) < 0) i++;
        presets.Insert(i, p);
        return i;
    }

    // Inline validation for the name dialog. Returns null when the name is usable.
    public static string ValidateName(string raw, List<Preset> presets)
    {
        string n = raw == null ? "" : raw.Trim();
        if (n.Length == 0) return "Enter a name.";
        if (n.Length > MaxNameLength) return "Use 40 characters or fewer.";
        if (n.IndexOf('[') >= 0 || n.IndexOf(']') >= 0) return "Names cannot contain [ or ].";
        if (presets != null)
            for (int i = 0; i < presets.Count; i++)
                if (string.Compare(presets[i].Name, n, StringComparison.OrdinalIgnoreCase) == 0)
                    return "A preset named " + '"' + n + '"' + " already exists.";
        return null;
    }
}

// ---------------------------------------------------------------------------------------------
// Preset picker: the same dark rounded popup as the tray menu, anchored above the Presets pill.
// It indexes the list it is handed, so entries appended at runtime show up on the next repaint.
class PresetMenu : Form
{
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);

    readonly List<Preset> items;
    readonly Action<int> pick;
    readonly List<Rectangle> rects = new List<Rectangle>();
    int hover = -1;
    readonly Font font = Theme.Ui(14);

    public PresetMenu(List<Preset> source, Action<int> onPick)
    {
        items = source;
        pick = onPick;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; BackColor = Theme.MenuBg; KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

        int pad = Theme.P(6), y = pad, w = Theme.P(196), ih = Theme.P(34);
        for (int i = 0; i < items.Count; i++) { rects.Add(new Rectangle(pad, y, w - 2 * pad, ih)); y += ih; }
        ClientSize = new Size(w, y + pad);
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; } // WS_EX_TOOLWINDOW: no Alt+Tab entry
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.RoundPopup(Handle, Theme.MenuSep); }

    // Right-aligned to the pill and sitting above it; hangs below when there is no room above and
    // never leaves the working area. Pulled out so the geometry can be asserted headlessly.
    public static Point AnchorFor(Rectangle anchor, Size size, Rectangle wa, int gap)
    {
        int x = anchor.Right - size.Width;
        int y = anchor.Top - gap - size.Height;
        if (y < wa.Top) y = anchor.Bottom + gap;
        if (y + size.Height > wa.Bottom) y = Math.Max(wa.Top, wa.Bottom - size.Height);
        if (x + size.Width > wa.Right) x = wa.Right - size.Width;
        if (x < wa.Left) x = wa.Left;
        return new Point(x, y);
    }

    public void ShowAbove(Rectangle anchor)
    {
        Location = AnchorFor(anchor, Size, Screen.FromRectangle(anchor).WorkingArea, Theme.P(8));
        Show(); Activate(); SetForegroundWindow(Handle);
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Close(); } // click-away

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.MenuBg);
        for (int i = 0; i < items.Count && i < rects.Count; i++)
        {
            Rectangle r = rects[i];
            if (i == hover) Theme.Fill(g, Theme.MenuHover, r, Theme.P(5));
            Theme.Draw(g, items[i].Name == null ? "" : items[i].Name, font, Theme.Text, r.X + Theme.P(10), r.Y + (r.Height - font.Height) / 2);
        }
    }

    int HitTest(Point p)
    {
        for (int i = 0; i < rects.Count && i < items.Count; i++) if (rects[i].Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e) { int h = HitTest(e.Location); if (h != hover) { hover = h; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { int h = HitTest(e.Location); if (h >= 0) Run(h); }

    void Run(int i)
    {
        Close();
        var t = new System.Windows.Forms.Timer { Interval = 1 };
        t.Tick += (s, e) => { t.Stop(); t.Dispose(); if (pick != null) pick(i); };
        t.Start();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        if (keyData == Keys.Down || keyData == Keys.Up)
        {
            if (items.Count > 0)
            {
                int d = keyData == Keys.Down ? 1 : -1, i = hover < 0 ? (d > 0 ? -1 : 0) : hover;
                hover = (i + d + items.Count) % items.Count;
                Invalidate();
            }
            return true;
        }
        if (keyData == Keys.Enter && hover >= 0) { Run(hover); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing) { if (disposing) font.Dispose(); base.Dispose(disposing); }
}

// ---------------------------------------------------------------------------------------------
// Controls
abstract class Smooth : Control
{
    protected Smooth()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        SetStyle(ControlStyles.StandardDoubleClick, false); // quick repeated clicks each count as a click
        BackColor = Theme.Card;
    }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
}

// Win11-style on/off switch with a sliding knob.
class ToggleSwitch : Smooth
{
    bool on; float pos; readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 15 };
    public event EventHandler Toggled;

    public ToggleSwitch()
    {
        Size = new Size(Theme.P(44), Theme.P(22)); Cursor = Cursors.Hand;
        anim.Tick += (s, e) =>
        {
            float target = on ? 1 : 0, d = target - pos;
            if (Math.Abs(d) < 0.08f) { pos = target; anim.Stop(); } else pos += Math.Sign(d) * 0.16f;
            Invalidate();
        };
    }

    public bool On
    {
        get { return on; }
        set { if (on == value) return; on = value; if (IsHandleCreated && Visible) anim.Start(); else { pos = on ? 1 : 0; Invalidate(); } }
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e); if (!Enabled) return;
        On = !On; if (Toggled != null) Toggled(this, EventArgs.Empty);
    }

    protected override bool IsInputKey(Keys k) { return k == Keys.Space || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) OnClick(e); base.OnKeyDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float rad = r.Height / 2;
        Color fill = Theme.Mix(BackColor, Enabled ? Theme.Accent : Theme.Dim, pos);
        Theme.Fill(g, fill, r, rad);
        if (pos < 1) Theme.Stroke(g, Theme.Mix(Enabled ? Theme.Sub : Theme.Dim, fill, pos), r, rad, Math.Max(1f, Theme.K));
        float k = r.Height * (0.22f + 0.07f * pos);
        float cx = r.X + rad + (r.Width - 2 * rad) * pos, cy = r.Y + rad;
        using (var b = new SolidBrush(Theme.Mix(Enabled ? Theme.Sub : Theme.Dim, Color.White, pos))) g.FillEllipse(b, cx - k, cy - k, 2 * k, 2 * k);
        if (Focused && ShowFocusCues) Theme.Stroke(g, Color.FromArgb(120, 255, 255, 255), new RectangleF(0, 0, Width - 1, Height - 1), Height / 2f, 1);
    }

    protected override void Dispose(bool d) { if (d) anim.Dispose(); base.Dispose(d); }
}

// Pill-shaped segmented picker (white "thumb" slides over a purple pill).
class Segmented : Smooth
{
    public string[] Items = new string[0];
    int sel = -1, hover = -1; float pos = -1;
    readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 15 };
    readonly Font font = Theme.Ui(14, FontStyle.Bold);
    public event EventHandler Changed;

    public Segmented()
    {
        Cursor = Cursors.Hand;
        anim.Tick += (s, e) =>
        {
            float d = sel - pos;
            if (Math.Abs(d) < 0.04f) { pos = sel; anim.Stop(); } else pos += d * 0.3f;
            Invalidate();
        };
    }

    public int Selected
    {
        get { return sel; }
        set
        {
            if (sel == value) return;
            bool animate = sel >= 0 && value >= 0 && IsHandleCreated && Visible;
            sel = value;
            if (animate) anim.Start(); else { pos = sel; Invalidate(); }
        }
    }

    float SegW { get { return (Width - 2f * Theme.P(5)) / Math.Max(1, Items.Length); } }
    int IndexAt(int x) { return Math.Max(0, Math.Min(Items.Length - 1, (int)((x - Theme.P(5)) / SegW))); }

    protected override void OnMouseMove(MouseEventArgs e) { int h = IndexAt(e.X); if (h != hover) { hover = h; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        Pick(IndexAt(e.X));
    }

    void Pick(int i)
    {
        if (i == sel) return;
        if (sel < 0) pos = i;
        Selected = i;
        if (Changed != null) Changed(this, EventArgs.Empty);
    }

    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left) Pick(Math.Max(0, sel - 1));
        if (e.KeyCode == Keys.Right) Pick(Math.Min(Items.Length - 1, sel + 1));
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        var outer = new RectangleF(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Theme.Accent, outer, outer.Height / 2);
        float pad = Theme.P(5), sw = SegW, ih = Height - 1 - 2 * pad;
        if (hover >= 0 && hover != sel)
            Theme.Fill(g, Color.FromArgb(34, 255, 255, 255), new RectangleF(pad + hover * sw, pad, sw, ih), ih / 2);
        if (sel >= 0)
            Theme.Fill(g, Color.White, new RectangleF(pad + pos * sw, pad, sw, ih), ih / 2);
        for (int i = 0; i < Items.Length; i++)
        {
            float t = sel >= 0 ? 1 - Math.Min(1, Math.Abs(pos - i)) : 0;
            var r = new Rectangle((int)(pad + i * sw), (int)pad, (int)sw, (int)ih);
            Theme.DrawCentered(g, Items[i], font, Theme.Mix(Color.White, Theme.Accent, t), r);
        }
        if (Focused && ShowFocusCues) Theme.Stroke(g, Color.FromArgb(160, 255, 255, 255), outer, outer.Height / 2, 1);
    }

    protected override void Dispose(bool d) { if (d) { anim.Dispose(); font.Dispose(); } base.Dispose(d); }
}

// Labelled slider: "Label ............ value" on top, track below, optional tick marks under it.
// Click the value to type an exact number.
class Slider : Smooth
{
    public string Label = "", Suffix = "";
    public int Min, Max, Step = 1;
    public int EditMax;                // typed values may go up to this (beyond the track); 0 = Max
    public string ZeroText;            // shown instead of "0" + suffix, e.g. "Always"
    public int[] Marks;                // labelled ticks under the track (click to jump)
    int val; bool drag, hover, hoverValue; int hoverMark = -1;
    Rectangle valueRect;
    TextBox editor;
    readonly Font font = Theme.Ui(14), valFont = Theme.Ui(13), markFont = Theme.Ui(12);
    public event EventHandler ValueChanged;

    public Slider() { Height = Theme.P(52); Cursor = Cursors.Hand; }

    int Upper { get { return EditMax > Max ? EditMax : Max; } }
    public int Value { get { return val; } set { int v = Math.Max(Min, Math.Min(Upper, value)); if (v != val) { val = v; Invalidate(); } } }

    float R { get { return Theme.P(10); } }
    float TrackY { get { return Theme.P(37); } }
    float X0 { get { return R; } }
    float X1 { get { return Width - R - 1; } }
    float XOf(int v) { return Max > Min ? X0 + (X1 - X0) * (Math.Min(Max, Math.Max(Min, v)) - Min) / (float)(Max - Min) : X0; }
    float ThumbX { get { return XOf(val); } }
    string ValueText { get { return val == 0 && ZeroText != null ? ZeroText : val + Suffix; } }

    Rectangle MarkRect(int i)
    {
        string s = Marks[i].ToString();
        int w = Theme.Measure(s, markFont) + Theme.P(10), x = (int)XOf(Marks[i]) - w / 2;
        return new Rectangle(x, (int)TrackY + Theme.P(12), w, markFont.Height + Theme.P(4));
    }
    int MarkAt(Point p)
    {
        if (Marks == null) return -1;
        for (int i = 0; i < Marks.Length; i++) if (MarkRect(i).Contains(p)) return i;
        return -1;
    }

    void SetFromX(int x)
    {
        float f = Math.Max(0, Math.Min(1, (x - X0) / Math.Max(1, X1 - X0)));
        Set(Min + (int)Math.Round(f * (Max - Min) / Step) * Step);
    }

    void Set(int v)
    {
        v = Math.Max(Min, Math.Min(Upper, v));
        if (v == val) return;
        val = v; Invalidate();
        if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
    }

    // --- typing an exact value ---
    void BeginEdit()
    {
        if (editor != null || Parent == null) return;
        int w = Math.Max(valueRect.Width + Theme.P(16), Theme.P(64));
        editor = new TextBox
        {
            Text = val.ToString(), BorderStyle = BorderStyle.FixedSingle, Font = valFont, TextAlign = HorizontalAlignment.Right,
            BackColor = Color.FromArgb(30, 30, 30), ForeColor = Color.White, MaxLength = 5,
        };
        editor.Bounds = new Rectangle(Left + Width - w, Top - Theme.P(2), w, valueRect.Height + Theme.P(4));
        editor.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EndEdit(true); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEdit(false); }
        };
        editor.KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
        editor.LostFocus += (s, e) => EndEdit(true);
        Parent.Controls.Add(editor); editor.BringToFront(); editor.Focus(); editor.SelectAll();
    }

    void EndEdit(bool commit)
    {
        if (editor == null) return;
        var ed = editor; editor = null;
        int v;
        if (commit && int.TryParse(ed.Text, out v)) Set(v);
        if (ed.Parent != null) ed.Parent.Controls.Remove(ed);
        ed.Dispose();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); if (!Enabled) return;
        if (valueRect.Contains(e.Location)) { BeginEdit(); return; }
        int m = MarkAt(e.Location);
        if (m >= 0) { Focus(); Set(Marks[m]); return; }
        Focus(); drag = true; Capture = true; SetFromX(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (drag) SetFromX(e.X);
        bool h = Math.Abs(e.X - ThumbX) <= R * 1.4f && Math.Abs(e.Y - TrackY) <= R * 1.4f;
        bool hv = !drag && valueRect.Contains(e.Location);
        int hm = drag ? -1 : MarkAt(e.Location);
        if (h != hover || hv != hoverValue || hm != hoverMark) { hover = h; hoverValue = hv; hoverMark = hm; Invalidate(); }
        Cursor = hv ? Cursors.IBeam : Cursors.Hand;
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; Capture = false; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; hoverValue = false; hoverMark = -1; Invalidate(); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left) Set(val - Step);
        if (e.KeyCode == Keys.Right) Set(val + Step);
        if (e.KeyCode == Keys.Enter) BeginEdit();
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        Color txt = Enabled ? Theme.Text : Theme.Dim, sub = Enabled ? Theme.Sub : Theme.Dim, acc = Enabled ? Theme.Accent : Theme.Dim;
        Theme.Draw(g, Label, font, txt, 0, Theme.P(2));

        // value (clickable: a subtle pill appears on hover)
        string vt = ValueText;
        int vw = Theme.Measure(vt, valFont);
        valueRect = new Rectangle(Width - 1 - vw - Theme.P(8), 0, vw + Theme.P(8), valFont.Height + Theme.P(6));
        if (hoverValue && Enabled) Theme.Fill(g, Color.FromArgb(28, 255, 255, 255), valueRect, Theme.P(4));
        Theme.DrawRight(g, vt, valFont, hoverValue && Enabled ? Theme.Text : sub, Width - 1 - Theme.P(4), Theme.P(3));

        float th = Theme.P(4), y = TrackY, x = ThumbX;
        Theme.Fill(g, Theme.Track, new RectangleF(X0, y - th / 2, X1 - X0, th), th / 2);
        Theme.Fill(g, acc, new RectangleF(X0, y - th / 2, Math.Max(th, x - X0), th), th / 2);

        if (Marks != null)
            for (int i = 0; i < Marks.Length; i++)
            {
                var mr = MarkRect(i);
                bool on = Marks[i] == val;
                if (i == hoverMark && Enabled) Theme.Fill(g, Color.FromArgb(28, 255, 255, 255), mr, Theme.P(4));
                Theme.DrawCentered(g, Marks[i].ToString(), markFont, on && Enabled ? Theme.Text : sub, mr);
            }

        float r = R;
        using (var b = new SolidBrush(Color.FromArgb(69, 69, 69))) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        using (var pen = new Pen(Color.FromArgb(90, 90, 90), 1)) g.DrawEllipse(pen, x - r, y - r, 2 * r, 2 * r);
        float ir = r * (drag ? 0.42f : hover ? 0.62f : 0.52f);
        using (var b = new SolidBrush(Enabled && hover ? Theme.AccentHi : acc)) g.FillEllipse(b, x - ir, y - ir, 2 * ir, 2 * ir);
    }

    protected override void Dispose(bool d) { if (d) { EndEdit(false); font.Dispose(); valFont.Dispose(); markFont.Dispose(); } base.Dispose(d); }
}

// Rounded button: filled (accent) or outlined.
class PillButton : Smooth
{
    public bool Primary; bool hover, down;
    readonly Font font = Theme.Ui(14, FontStyle.Bold);
    public PillButton() { Cursor = Cursors.Hand; Height = Theme.P(36); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Space || k == Keys.Enter || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(e); base.OnKeyDown(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (Primary) Theme.Fill(g, down ? Theme.Accent : hover ? Theme.AccentHi : Theme.Accent, r, r.Height / 2);
        else
        {
            if (hover) Theme.Fill(g, Color.FromArgb(down ? 18 : 28, 255, 255, 255), r, r.Height / 2);
            Theme.Stroke(g, Color.FromArgb(80, 80, 80), r, r.Height / 2, Math.Max(1f, Theme.K));
        }
        Theme.DrawCentered(g, Text, font, Enabled ? Color.White : Theme.Dim, ClientRectangle);
        if (Focused && ShowFocusCues) Theme.Stroke(g, Color.FromArgb(160, 255, 255, 255), r, r.Height / 2, 1);
    }
    protected override void Dispose(bool d) { if (d) font.Dispose(); base.Dispose(d); }
}

// ---------------------------------------------------------------------------------------------
// Themed modal cards for the Save Preset flow. A stock MessageBox would look nothing like the
// app: these are the same dark card, rounded corners and pill buttons as the settings window.
abstract class ModalCard : Form
{
    protected readonly string TitleText;
    protected readonly Font TitleFont = Theme.Ui(16, FontStyle.Bold), BodyFont = Theme.Ui(13);
    protected static readonly Color ErrorRed = Color.FromArgb(255, 122, 122);
    Point dragFrom; bool dragging;

    protected ModalCard(string title, int w, int h)
    {
        TitleText = title;
        Text = title;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        ClientSize = new Size(w, h);
        UpdateRegion();
    }

    void UpdateRegion()
    {
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        using (var path = Theme.Round(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), Theme.P(10)))
        {
            Region old = Region;
            Region = new Region(path);
            if (old != null) old.Dispose();
        }
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateRegion(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Card);
        Theme.Stroke(g, Theme.CardBorder, new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f), Theme.P(10), 1);
        Theme.Draw(g, TitleText, TitleFont, Theme.Text, Theme.P(24), Theme.P(18));
    }

    // Escape and the Cancel pill both come here: close with DialogResult.Cancel, write nothing.
    public void Cancel() { DialogResult = DialogResult.Cancel; Close(); }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Cancel(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // The card is borderless, so let the header drag it.
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && e.Y < Theme.P(48)) { dragging = true; dragFrom = PointToScreen(e.Location); }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;
        Point p = PointToScreen(e.Location);
        Location = new Point(Location.X + p.X - dragFrom.X, Location.Y + p.Y - dragFrom.Y);
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; }

    protected override void Dispose(bool d)
    {
        if (d) { TitleFont.Dispose(); BodyFont.Dispose(); }
        base.Dispose(d);
    }
}

enum SaveChoice { Overwrite, SaveAsNew, Cancel }

// Overwrite "<active preset>" / Save As New / Cancel, all in the app's own language.
class SavePresetDialog : ModalCard
{
    public SaveChoice Choice = SaveChoice.Cancel;
    public Func<string> OnOverwrite;   // null = written, else the message to show while staying open

    readonly string line1, line2;
    string error;

    public SavePresetDialog(string presetName) : base("Save preset", Theme.P(560), Theme.P(232))
    {
        // presetName is null when the live settings match no saved preset: there is nothing to
        // overwrite, so only Save As New and Cancel are offered.
        bool canOverwrite = presetName != null && presetName.Length > 0;
        if (canOverwrite)
        {
            line1 = "Changes to " + '"' + presetName + '"' + " are not saved yet.";
            line2 = "Overwrite that preset, or keep the new values as a separate preset.";
        }
        else
        {
            line1 = "These settings don't match a saved preset yet.";
            line2 = "Save them as a new preset to keep this look for later.";
        }

        Font bf = Theme.Ui(14, FontStyle.Bold);
        string ow = canOverwrite ? "Overwrite " + '"' + presetName + '"' : null;
        int owW = canOverwrite ? Math.Max(Theme.P(150), Theme.Measure(ow, bf) + Theme.P(36)) : 0;
        int nwW = Math.Max(Theme.P(128), Theme.Measure("Save As New", bf) + Theme.P(36));
        int cwW = Math.Max(Theme.P(96), Theme.Measure("Cancel", bf) + Theme.P(36));
        bf.Dispose();

        int body = Math.Max(Theme.Measure(line1, BodyFont), Theme.Measure(line2, BodyFont)) + Theme.P(48);
        int need = Theme.P(48) + nwW + Theme.P(12) + cwW + (canOverwrite ? owW + Theme.P(12) : 0);
        int w = Math.Max(Theme.P(560), Math.Max(need, body));
        ClientSize = new Size(w, Theme.P(232));

        int y = ClientSize.Height - Theme.P(24) - Theme.P(36);
        PillButton cancel = new PillButton { Text = "Cancel", Bounds = new Rectangle(w - Theme.P(24) - cwW, y, cwW, Theme.P(36)) };
        PillButton saveNew = new PillButton { Text = "Save As New", Primary = !canOverwrite,
            Bounds = new Rectangle(cancel.Left - Theme.P(12) - nwW, y, nwW, Theme.P(36)) };
        cancel.Click += (s, e) => Cancel();
        saveNew.Click += (s, e) => { Choice = SaveChoice.SaveAsNew; DialogResult = DialogResult.OK; Close(); };
        Controls.Add(saveNew); Controls.Add(cancel);
        if (canOverwrite)
        {
            PillButton over = new PillButton { Text = ow, Primary = true,
                Bounds = new Rectangle(saveNew.Left - Theme.P(12) - owW, y, owW, Theme.P(36)) };
            over.Click += (s, e) =>
            {
                string err = OnOverwrite == null ? null : OnOverwrite();
                if (err != null) { error = err; Invalidate(); return; }
                Choice = SaveChoice.Overwrite; DialogResult = DialogResult.OK; Close();
            };
            Controls.Add(over);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Theme.Draw(g, line1, BodyFont, Theme.Text, Theme.P(24), Theme.P(56));
        Theme.Draw(g, line2, BodyFont, Theme.Sub, Theme.P(24), Theme.P(80));
        if (error != null) Theme.Draw(g, error, BodyFont, ErrorRed, Theme.P(24), Theme.P(112));
    }
}

// Name prompt for Save As New. Validation is shown inside the card, never in a MessageBox.
class NameDialog : ModalCard
{
    public Func<string, string> Commit;   // name -> null when saved, else the inline message
    readonly TextBox box;
    string error;

    public NameDialog() : base("Save as new preset", Theme.P(520), Theme.P(252))
    {
        box = new TextBox();
        box.BorderStyle = BorderStyle.FixedSingle;
        box.Font = Theme.Ui(14);
        box.MaxLength = 60;                 // long names must be typeable so they can be rejected inline
        box.BackColor = Color.FromArgb(30, 30, 30);
        box.ForeColor = Color.White;
        box.Bounds = new Rectangle(Theme.P(24), Theme.P(84), ClientSize.Width - Theme.P(48), Theme.P(26));
        box.TextChanged += (s, e) => { if (error != null) { error = null; Invalidate(); } };
        box.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Accept(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Cancel(); }
        };

        int y = ClientSize.Height - Theme.P(24) - Theme.P(36);
        PillButton cancel = new PillButton { Text = "Cancel", Bounds = new Rectangle(ClientSize.Width - Theme.P(24) - Theme.P(96), y, Theme.P(96), Theme.P(36)) };
        PillButton ok = new PillButton { Text = "OK", Primary = true, Bounds = new Rectangle(cancel.Left - Theme.P(12) - Theme.P(104), y, Theme.P(104), Theme.P(36)) };
        cancel.Click += (s, e) => Cancel();
        ok.Click += (s, e) => Accept();
        Controls.Add(box); Controls.Add(ok); Controls.Add(cancel);
    }

    void Accept()
    {
        string err = Commit == null ? null : Commit(box.Text);
        if (err != null) { error = err; Invalidate(); return; }
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); box.Focus(); box.SelectAll(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Theme.Draw(g, "Give the new preset a name.", BodyFont, Theme.Sub, Theme.P(24), Theme.P(56));
        if (error != null) Theme.Draw(g, error, BodyFont, ErrorRed, Theme.P(24), Theme.P(120));
    }
}

// ---------------------------------------------------------------------------------------------
// Monitor layout diagram: every display at its true Windows Display-Settings position.
// Click a display to select it, wheel to zoom (anchored at the cursor), drag to pan,
// double-click to reset to fit.
class MonitorMap : Control
{
    public MonitorInfo[] Items = new MonitorInfo[0];
    public event EventHandler SelectionChanged;
    // Effective rate per monitor (a saved override wins over the detected rate): what the tiles show.
    public int[] Rates = new int[0];

    int selected = -1, hover = -1;
    float zoom = 1f;
    PointF pan = PointF.Empty;
    bool drag, moved;
    Point downAt;
    PointF panAt;
    const float MinZoom = 0.5f, MaxZoom = 6f;

    readonly Font idxFont = Theme.Ui(15, FontStyle.Bold), hzFont = Theme.Ui(10.5f);

    public MonitorMap()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
    }

    public int Selected
    {
        get { return selected; }
        set
        {
            int v = value < 0 || value >= Items.Length ? -1 : value;
            if (v == selected) return;
            selected = v;
            Invalidate();
        }
    }

    // Re-set the list, keeping the selection by device name; else the primary, else the first.
    public void SetRates(int[] rates) { Rates = rates == null ? new int[0] : rates; Invalidate(); }

    public void Refresh(MonitorInfo[] items)
    {
        string keep = selected >= 0 && selected < Items.Length ? Items[selected].Device : null;
        Items = items == null ? new MonitorInfo[0] : items;
        int idx = -1;
        if (keep != null) for (int i = 0; i < Items.Length; i++) if (Items[i].Device == keep) { idx = i; break; }
        if (idx < 0) for (int i = 0; i < Items.Length; i++) if (Items[i].Primary) { idx = i; break; }
        if (idx < 0 && Items.Length > 0) idx = 0;
        selected = idx;
        hover = -1;
        Invalidate();
    }

    // --- geometry: virtual-desktop pixels -> control pixels ---

    // Bounding box of every monitor, in virtual-desktop pixels.
    bool Box(out float x, out float y, out float w, out float h)
    {
        x = 0; y = 0; w = 0; h = 0;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        for (int i = 0; i < Items.Length; i++)
        {
            var m = Items[i];
            if (m.W <= 0 || m.H <= 0) continue;
            if (m.X < x0) x0 = m.X;
            if (m.Y < y0) y0 = m.Y;
            if (m.X + m.W > x1) x1 = m.X + m.W;
            if (m.Y + m.H > y1) y1 = m.Y + m.H;
        }
        if (x1 <= x0 || y1 <= y0) return false;
        x = x0; y = y0; w = x1 - x0; h = y1 - y0;
        return true;
    }

    // Uniform scale that fits the whole layout into the control minus a 10 px margin.
    float FitScale()
    {
        float bx, by, bw, bh;
        if (!Box(out bx, out by, out bw, out bh)) return 1f;
        float aw = Width - 2 * Theme.P(10), ah = Height - 2 * Theme.P(10);
        if (aw < 8 || ah < 8) return 1f;
        float s = Math.Min(aw / bw, ah / bh);
        return s > 0 ? s : 1f;
    }

    // A monitor's on-screen rectangle at the current zoom and pan.
    RectangleF RectOf(MonitorInfo m)
    {
        float bx, by, bw, bh;
        if (!Box(out bx, out by, out bw, out bh)) return RectangleF.Empty;
        float s = FitScale() * zoom;
        float cx = Width / 2f + pan.X, cy = Height / 2f + pan.Y;
        float ox = bx + bw / 2f, oy = by + bh / 2f;
        return new RectangleF(cx + (m.X - ox) * s, cy + (m.Y - oy) * s, m.W * s, m.H * s);
    }

    static float Clamp(float v, float lo, float hi)
    {
        if (lo > hi) { float c = (lo + hi) / 2f; lo = c; hi = c; }
        return v < lo ? lo : v > hi ? hi : v;
    }

    // Keep at least 25% of the diagram inside the control.
    void ClampPan()
    {
        float bx, by, bw, bh;
        if (!Box(out bx, out by, out bw, out bh) || Width <= 0 || Height <= 0) { pan = PointF.Empty; return; }
        float s = FitScale() * zoom, w = bw * s, h = bh * s;
        float l = Width / 2f - w / 2f, t = Height / 2f - h / 2f; // diagram rect at pan = 0
        pan = new PointF(Clamp(pan.X, 0.25f * w - (l + w), Width - 0.25f * w - l),
                         Clamp(pan.Y, 0.25f * h - (t + h), Height - 0.25f * h - t));
    }

    int HitTest(Point p)
    {
        for (int i = 0; i < Items.Length; i++)
        {
            var r = RectOf(Items[i]);
            if (r.Width > 1 && r.Height > 1 && r.Contains(p.X, p.Y)) return i;
        }
        return -1;
    }

    // --- input ---

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        drag = true; moved = false; downAt = e.Location; panAt = pan; Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (drag)
        {
            int dx = e.X - downAt.X, dy = e.Y - downAt.Y;
            if (!moved && Math.Abs(dx) + Math.Abs(dy) > Theme.P(3)) moved = true;
            if (moved) { pan = new PointF(panAt.X + dx, panAt.Y + dy); ClampPan(); Invalidate(); }
            Cursor = Cursors.SizeAll;
            return;
        }
        int h = HitTest(e.Location);
        if (h != hover) { hover = h; Invalidate(); }
        Cursor = h >= 0 && Enabled ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        bool wasDrag = moved;
        drag = false; moved = false; Capture = false;
        if (wasDrag) return;
        int h = HitTest(e.Location);
        if (h < 0 || h == selected) return;
        selected = h;
        Invalidate();
        if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = -1;
        if (!drag) Cursor = Cursors.Default;
        Invalidate();
    }

    // Wheel zooms about the cursor: the point under it stays under it.
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        float nz = zoom * (e.Delta > 0 ? 1.2f : 1f / 1.2f);
        nz = Math.Max(MinZoom, Math.Min(MaxZoom, nz));
        if (Math.Abs(nz - zoom) < 0.0001f) return;
        float r = nz / zoom;
        float px = e.X - Width / 2f - pan.X, py = e.Y - Height / 2f - pan.Y;
        pan = new PointF(pan.X - px * (r - 1f), pan.Y - py * (r - 1f));
        zoom = nz;
        ClampPan();
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        zoom = 1f; pan = PointF.Empty;
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); ClampPan(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    // --- painting ---

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (Items.Length == 0)
        {
            Theme.DrawCentered(g, "No monitors detected", hzFont, Theme.Dim, ClientRectangle);
            return;
        }
        Color txt = Enabled ? Theme.Text : Theme.Dim, sub = Enabled ? Theme.Sub : Theme.Dim;
        for (int i = 0; i < Items.Length; i++)
        {
            var m = Items[i];
            var r = RectOf(m);
            if (r.Width < 2 || r.Height < 2) continue;
            bool sel = i == selected;
            float rad = Math.Min(Theme.P(4), Math.Min(r.Width, r.Height) * 0.3f);
            Theme.Fill(g, sel ? Theme.Mix(Theme.Card, Color.White, 0.07f) : Theme.Card, r, rad);
            if (sel) Theme.Stroke(g, Enabled ? Theme.Accent : Theme.Dim, Inset(r, 1f), rad, 2);
            else if (i == hover && Enabled) Theme.Stroke(g, Theme.Accent, Inset(r, 0.5f), rad, 1);
            else Theme.Stroke(g, Theme.CardBorder, Inset(r, 0.5f), rad, 1);

            string num = (i + 1).ToString();
            int eff = (Rates.Length > i && Rates[i] > 0) ? Rates[i] : m.Hz;
            string hzs = eff > 0 ? eff + " Hz" : null;
            int ih = idxFont.Height, hh = hzFont.Height;
            bool both = hzs != null && r.Width >= Theme.P(46) && r.Height >= Theme.P(34)
                        && Theme.Measure(hzs, hzFont) <= r.Width - Theme.P(8)
                        && ih + hh + Theme.P(2) <= r.Height - Theme.P(4);
            if (both)
            {
                int top = (int)Math.Round(r.Y + (r.Height - (ih + hh + Theme.P(1))) / 2f);
                Theme.DrawCentered(g, num, idxFont, txt, new Rectangle((int)r.X, top, (int)r.Width, ih));
                Theme.DrawCentered(g, hzs, hzFont, sub, new Rectangle((int)r.X, top + ih, (int)r.Width, hh));
            }
            else if (r.Width >= Theme.P(12) && r.Height >= Theme.P(12))
                Theme.DrawCentered(g, num, idxFont, txt, new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height));

            if (m.Primary && r.Width > Theme.P(16) && r.Height > Theme.P(16))
            {
                float d = Math.Max(3f, Theme.P(6));
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillEllipse(b, r.Right - d - Theme.P(4), r.Y + Theme.P(4), d, d);
            }
        }
    }

    static RectangleF Inset(RectangleF r, float n)
    {
        return new RectangleF(r.X + n, r.Y + n, Math.Max(0, r.Width - 2 * n), Math.Max(0, r.Height - 2 * n));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { idxFont.Dispose(); hzFont.Dispose(); }
        base.Dispose(disposing);
    }
}

// ---------------------------------------------------------------------------------------------
// Settings window
class SettingsForm : Form
{
    class CardInfo { public Rectangle R; public string Glyph, Title, Desc; public Func<bool> Active; }
    class RowInfo { public Rectangle R; public string Glyph, Title, Desc; public Func<bool> Active; public bool TextOnly; }

    readonly List<CardInfo> cards = new List<CardInfo>();
    readonly List<RowInfo> rows = new List<RowInfo>();
    readonly Font titleFont = Theme.Display(22, FontStyle.Bold), subFont = Theme.Ui(13), cardTitle = Theme.Ui(15, FontStyle.Bold),
        rowTitle = Theme.Ui(14), rowDesc = Theme.Ui(12.5f), glyphFont = Theme.Glyph(18), smallFont = Theme.Ui(12.5f);

    ToggleSwitch enabledSw, cursorSw, windowSw, startupSw, fullscreenSw;
    MonitorMap map;
    Slider hz;
    PillButton detect, detectAll, defaults, presetBtn, github, saveBtn;
    Slider cStrength, cShutter, cSpeed, cCount, cLead, cFalloff, cPost, cNative;
    Slider wStrength, wShutter, wSpeed, wCount, wLead, wFalloff, wPost;
    RowInfo wtRow;                 // "Paint on top of window" row inside the Window trail card
    ToggleSwitch windowTopSw;
    CardInfo hzCard;
    MonitorInfo[] monitors = new MonitorInfo[0];
    int selIndex = -1;
    bool syncing;

    // --- presets: the merged list (built-ins + presets.ini), plus the Save Preset state ---
    readonly List<Preset> presets = PresetStore.Load();
    string activePreset;           // name of the look last applied or saved; null = none yet
    int activeIndex = -1;          // its position in presets: the authority for Overwrite
    Preset applied;                // that look's values at the moment it was applied
    bool saveWanted;               // Save Preset should show (the control's Visible only takes effect
                                   // once the form is visible, so the intent is kept here too)
    PresetMenu presetMenu;
    DateTime presetClosed = DateTime.MinValue;

    int selY;        // y of the "Monitor N of M - Hz" line, set by LayoutMonitorColumn
    CardInfo swCard; // the Switches card, stretched to fill whatever the monitor card leaves

    static Rectangle Rc(int x, int y, int w, int h) { return new Rectangle(Theme.P(x), Theme.P(y), Theme.P(w), Theme.P(h)); }

    public SettingsForm()
    {
        Text = "Blurr Settings";
        Icon = Theme.MakeIcon(Theme.P(32));
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg; ForeColor = Theme.Text;
        DoubleBuffered = true;
        ClientSize = new Size(Theme.P(1340), Theme.P(816));
        KeyPreview = true;

        // Header: master on/off
        enabledSw = AddToggle(1340 - 24 - 44, 33, Theme.Bg);
        enabledSw.Toggled += (s, e) => { App.Paused = !enabledSw.On; };

        // --- Left column: display refresh rate, one rate per monitor ---
        const int LX = 24, LW = 412;
        hzCard = AddCard(LX, 92, LW, 398, "", "Display refresh rate", "", () => !App.Paused);

        map = new MonitorMap();
        map.Bounds = Rc(LX + 20, 92 + 64, LW - 40, 176);
        map.BackColor = Theme.Card;
        map.SelectionChanged += (s, e) => { selIndex = map.Selected; SyncSliders(); Invalidate(hzCard.R); };
        Controls.Add(map);

        hz = new Slider { Label = "Refresh rate", Suffix = " Hz", Min = Settings.MinHz, Max = 300, EditMax = Settings.MaxHz,
            Marks = new[] { 60, 120, 144, 240 }, Bounds = Rc(LX + 20, 92 + 264, LW - 40, 70) };
        hz.ValueChanged += (s, e) => { if (syncing) return; SetHzForSelected(hz.Value); };
        Controls.Add(hz);

        detect = new PillButton { Text = "Detect", Bounds = Rc(LX + 20, 92 + 350, 118, 32) };
        detect.Click += (s, e) => DetectSelected();
        detectAll = new PillButton { Text = "Detect all", Bounds = Rc(LX + 20 + 126, 92 + 350, 118, 32) };
        detectAll.Click += (s, e) => DetectAll();
        defaults = new PillButton { Text = "Defaults", Bounds = Rc(LX + 20 + 252, 92 + 350, 118, 32) };
        defaults.Click += (s, e) => Defaults();
        Controls.Add(detect); Controls.Add(detectAll); Controls.Add(defaults);

        // --- Left column: one card, four switch rows ---
        swCard = AddCard(LX, 506, LW, 298, "", "Switches", "", null);
        int ry = 560;
        cursorSw = ToggleRow(LX, ry, LW, "\ue962", "Cursor blur", "Smear behind the mouse pointer",
            on => App.S.CursorBlur = on, () => !App.Paused); ry += 58;
        windowSw = ToggleRow(LX, ry, LW, "\ue7c4", "Window blur", "Smear behind app windows you drag",
            on => App.S.WindowBlur = on, () => !App.Paused); ry += 58;
        startupSw = ToggleRow(LX, ry, LW, "\ue7e8", "Launch at startup", "Start automatically when you sign in", null, null); ry += 58;
        startupSw.Toggled += (s, e) => App.Startup = startupSw.On;
        fullscreenSw = ToggleRow(LX, ry, LW, "\ue740", "Pause in fullscreen", "Turn off while games or fullscreen apps run",
            on => App.S.PauseInFullscreen = on, () => !App.Paused);

        // --- Middle and right columns: Cursor trail and Window trail sit side by side ---
        // 8 and 7 slider rows at a 52 px pitch: 58 + 8*52 = 474 <= CH, and the Window card's
        // extra toggle row (436..496) still fits with 18 px to spare.
        const int CX = 456, CW = 420, WX = 896, WW = 420, CY = 92, CH = 584;
        AddCard(CX, CY, CW, CH, "\ue962", "Cursor trail", "Changes apply instantly", () => !App.Paused && App.S.CursorBlur);
        cStrength = AddSlider(CX, CY, 0, CW, "Strength", "%", 5, 90, v => App.S.Strength = v);
        cShutter = AddSlider(CX, CY, 1, CW, "Blur length", " ms", 8, 60, v => App.S.ShutterMs = v);
        cSpeed = AddSlider(CX, CY, 2, CW, "Min. speed (slow moves stay sharp)", " px/s", 400, 3000, v => App.S.MinSpeed = v);
        cSpeed.Step = 50;
        cCount = AddSlider(CX, CY, 3, CW, "Smoothness", " copies", 4, 40, v => App.S.Count = v);
        cLead = AddSlider(CX, CY, 4, CW, "Gap fix (look-ahead)", " ms", 0, 20, v => App.S.LeadMs = v);
        cFalloff = AddSlider(CX, CY, 5, CW, "Opacity falloff", " %", 0, 250, v => App.S.CursorFalloff = v);
        cFalloff.ZeroText = "Off";
        cPost = AddSlider(CX, CY, 6, CW, "Post-blur", " px", 0, 4, v => App.S.CursorPostBlur = v);
        cPost.ZeroText = "Off";
        cNative = AddSlider(CX, CY, 7, CW, "Native cursor opacity", " %", 0, 100, v => App.S.NativeCursorOpacity = v);

        AddCard(WX, CY, WW, CH, "\ue7c4", "Window trail", "For app windows you drag", () => !App.Paused && App.S.WindowBlur);
        wStrength = AddSlider(WX, CY, 0, WW, "Strength", "%", 5, 90, v => App.S.WindowStrength = v);
        wShutter = AddSlider(WX, CY, 1, WW, "Blur length", " ms", 8, 60, v => App.S.WindowShutterMs = v);
        wSpeed = AddSlider(WX, CY, 2, WW, "Min. speed (slow moves stay sharp)", " px/s", 400, 3000, v => App.S.WindowMinSpeed = v);
        wSpeed.Step = 50;
        wCount = AddSlider(WX, CY, 3, WW, "Smoothness", " copies", 2, 16, v => App.S.WindowCopies = v);
        wLead = AddSlider(WX, CY, 4, WW, "Gap fix (look-ahead)", " ms", 0, 20, v => App.S.WindowLeadMs = v);
        wFalloff = AddSlider(WX, CY, 5, WW, "Opacity falloff", " %", 0, 250, v => App.S.WindowFalloff = v);
        wFalloff.ZeroText = "Off";
        wPost = AddSlider(WX, CY, 6, WW, "Post-blur", " px", 0, 4, v => App.S.WindowPostBlur = v);
        wPost.ZeroText = "Off";

        // Below the window sliders (last one ends at CY+422): a labelled toggle row, same visual
        // language as the switch rows on the left. Two desc lines because the one-line text
        // (378 px) would run under the switch (only 316 px is free beside it).
        wtRow = new RowInfo
        {
            R = Rc(WX + 20, CY + 499, WW - 40, 60), TextOnly = true,
            Title = "Paint on top of window",
            Desc = "Copies draw over the dragged window,\nso its contents blur too",
            Active = () => !App.Paused && App.S.WindowBlur
        };
        windowTopSw = new ToggleSwitch { Location = new Point(Theme.P(WX + WW - 20 - 44), Theme.P(CY + 499 + 12)) };
        windowTopSw.Toggled += (s, e) => { App.S.WindowOnTop = windowTopSw.On; App.Commit(); UpdateSave(); };
        Controls.Add(windowTopSw);

        // --- Footer band (drawn in OnPaint): version, licence, presets, repo ---
        presetBtn = new PillButton { Text = "Presets", Bounds = Rc(948, 724, 168, 36) };
        presetBtn.Click += (s, e) => ShowPresetMenu();
        // Save Preset fills the gap left of Presets (768..936: 12 px clear of it) and only shows
        // while the sliders deviate from the applied preset. Hidden also means disabled and out of
        // the Tab order, so it can neither be seen, clicked nor reached with the keyboard.
        saveBtn = new PillButton { Text = "Save Preset", Bounds = Rc(768, 724, 168, 36), Visible = false, Enabled = false, TabStop = false };
        saveBtn.Click += (s, e) => ShowSaveDialog();
        github = new PillButton { Text = "View on GitHub", Primary = true, Bounds = Rc(1128, 724, 168, 36) };
        github.Click += (s, e) => App.OpenUrl(App.Repo);
        Controls.Add(saveBtn); Controls.Add(presetBtn); Controls.Add(github);

        LoadMonitors();
        Sync();
        Baseline();
        App.Changed += OnAppChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    void OnAppChanged() { if (!IsDisposed) Sync(); }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkWindow(Handle, Theme.Bg); }

    // Every time the window opens: re-enumerate displays (monitors may have been plugged in since).
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated) { LoadMonitors(); Sync(); }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (presetMenu != null && !presetMenu.IsDisposed) presetMenu.Close();
        App.Changed -= OnAppChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        base.OnFormClosed(e);
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // --- monitors: re-enumerate, keep the selected display by device name ---
    void LoadMonitors()
    {
        MonitorInfo[] all = Monitors.All();
        monitors = all == null ? new MonitorInfo[0] : all;
        map.Refresh(monitors);
        selIndex = map.Selected;
        UpdateRates();
        LayoutMonitorColumn();
    }

    // Size the diagram to the arrangement it actually has to show: a 4-across row needs a short
    // box, a 2x2 stack needs a taller one. The Switches card then takes the rest of the column, so
    // no card is ever left with dead space, at any monitor count, layout or DPI.
    void LayoutMonitorColumn()
    {
        const int LX = 24, LW = 412, TOP = 92, COL_BOTTOM = 676, PAD = 20;
        int pad = Theme.P(PAD), left = Theme.P(LX), cardW = Theme.P(LW), mapW = cardW - 2 * pad;
        int top = Theme.P(TOP), bottom = Theme.P(COL_BOTTOM);

        // Bounding box of every monitor, in virtual-desktop pixels.
        double bw = 1, bh = 1;
        if (monitors.Length > 0)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            for (int i = 0; i < monitors.Length; i++)
            {
                MonitorInfo m = monitors[i];
                if (m.X < x0) x0 = m.X;
                if (m.Y < y0) y0 = m.Y;
                if (m.X + m.W > x1) x1 = m.X + m.W;
                if (m.Y + m.H > y1) y1 = m.Y + m.H;
            }
            bw = Math.Max(1, x1 - x0); bh = Math.Max(1, y1 - y0);
        }
        // Height the diagram takes when it fills the card width, plus the map's own margin.
        int fitH = (int)Math.Round((mapW - Theme.P(20)) * bh / bw);
        int mapH = Math.Max(Theme.P(84), Math.Min(Theme.P(280), fitH + Theme.P(20)));

        // Two passes at most: if the column would overflow, give the diagram less room.
        for (int pass = 0; pass < 2; pass++)
        {
            map.Bounds = new Rectangle(left + pad, top + Theme.P(64), mapW, mapH);
            selY = map.Bottom + Theme.P(8);
            int sliderY = selY + Theme.P(22);
            hz.Bounds = new Rectangle(left + pad, sliderY, mapW, Theme.P(70));
            int btnY = sliderY + Theme.P(70) + Theme.P(8);
            detect.Bounds = new Rectangle(left + pad, btnY, Theme.P(118), Theme.P(32));
            detectAll.Bounds = new Rectangle(left + pad + Theme.P(126), btnY, Theme.P(118), Theme.P(32));
            defaults.Bounds = new Rectangle(left + pad + Theme.P(252), btnY, Theme.P(118), Theme.P(32));
            hzCard.R = new Rectangle(left, top, cardW, btnY + Theme.P(32) + Theme.P(16) - top);

            int minSw = Theme.P(226);
            int over = (hzCard.R.Bottom + Theme.P(16) + minSw) - bottom;
            if (over <= 0 || pass > 0) break;
            mapH = Math.Max(Theme.P(64), mapH - over);
        }

        if (swCard == null) return;
        int swTop = hzCard.R.Bottom + Theme.P(16);
        int swH = Math.Max(Theme.P(226), bottom - swTop);
        if (swTop + swH > bottom) { swH = bottom - swTop; swTop = bottom - swH; }
        swCard.R = new Rectangle(left, swTop, cardW, swH);

        // Spread the four switch rows evenly through the card, below its heading.
        int head = Theme.P(52), foot = Theme.P(20), rowH = Theme.P(46);
        int span = swH - head - foot, n = rows.Count;
        if (n < 1 || span < rowH) return;
        int pitch = n > 1 ? (span - rowH) / (n - 1) : rowH;
        if (pitch < rowH + Theme.P(4)) pitch = rowH + Theme.P(4);
        int used = pitch * (n - 1) + rowH;
        int r0 = swTop + head + Math.Max(0, (span - used) / 2);
        ToggleSwitch[] sw = new ToggleSwitch[] { cursorSw, windowSw, startupSw, fullscreenSw };
        for (int i = 0; i < n && i < sw.Length; i++)
        {
            rows[i].R = new Rectangle(left, r0 + i * pitch, cardW, rowH);
            if (sw[i] != null) sw[i].Location = new Point(left + cardW - pad - Theme.P(44), r0 + i * pitch + Theme.P(12));
        }
        Invalidate();
    }

    // Tiles and the slider must show the rate actually in effect: a saved override wins over the
    // rate Windows reports, so a hand-edited settings.ini or a Detect is reflected immediately.
    void UpdateRates()
    {
        int[] eff = new int[monitors.Length];
        for (int i = 0; i < monitors.Length; i++) eff[i] = App.S.HzFor(monitors[i].Device);
        map.SetRates(eff);
    }

    void OnDisplayChanged(object sender, EventArgs e)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired) { try { BeginInvoke(new EventHandler(OnDisplayChanged), sender, e); } catch { } return; }
        LoadMonitors();
        Sync();
    }

    string SelDevice()
    {
        return selIndex >= 0 && selIndex < monitors.Length ? monitors[selIndex].Device : null;
    }

    // The selected monitor's rate: its override, else its live rate, else the shared rate.
    int SelHz()
    {
        string d = SelDevice();
        if (d == null) return App.S.RefreshHz;
        int v = App.S.HzFor(d);
        return v > 0 ? v : App.S.RefreshHz;
    }

    void SetHzForSelected(int v)
    {
        string d = SelDevice(); if (d == null) return;
        App.S.SetHz(d, v);
        App.S.ApplyRefresh(App.S.HzFor(d));
        App.Commit();
        SyncSliders();
        Invalidate(hzCard.R);
    }

    // Detect: the selected monitor's live rate, applied to that monitor only.
    void DetectSelected()
    {
        string d = SelDevice(); if (d == null) return;
        int v = 0;
        for (int i = 0; i < monitors.Length; i++) if (monitors[i].Device == d) { v = monitors[i].Hz; break; }
        if (v <= 0) return;
        App.S.SetHz(d, v);
        App.S.ApplyRefresh(v);
        App.Commit(); Sync();
    }

    void DetectAll()
    {
        bool any = false;
        for (int i = 0; i < monitors.Length; i++)
            if (monitors[i].Hz > 0) { App.S.SetHz(monitors[i].Device, monitors[i].Hz); any = true; }
        if (!any) return;
        App.S.ApplyRefresh(SelHz());
        App.Commit(); Sync();
    }

    // Documented defaults: drop every per-monitor override, restore the shared README values.
    void Defaults()
    {
        App.S.ClearMonitorHz();
        App.S.Strength = 45;
        App.S.MinSpeed = 600;
        App.S.WindowStrength = 25;
        App.S.WindowCopies = 8;
        App.S.WindowLeadMs = 0;
        // v1.4: "defaults" must also mean the flat look, or Defaults after a preset would leave
        // its falloff / post-blur / native-cursor values behind.
        App.S.CursorFalloff = 0;
        App.S.WindowFalloff = 0;
        App.S.CursorPostBlur = 0;
        App.S.WindowPostBlur = 0;
        App.S.NativeCursorOpacity = 100;
        App.S.WindowOnTop = false;
        App.S.ApplyRefresh(SelHz());
        App.Commit(); Sync();
    }

    // --- presets -------------------------------------------------------------------------

    // Apply by index so a later task can load extra presets into the same list.
    public void ApplyPreset(int i)
    {
        if (i < 0 || i >= presets.Count) return;
        Preset p = presets[i];
        p.Apply();
        activeIndex = i;
        activePreset = p.Name;
        applied = p.Clone();
        App.Commit();
        Sync();
        Invalidate();
        if (IsHandleCreated && Visible) Activate();
    }

    void ShowPresetMenu()
    {
        if (presetMenu != null && !presetMenu.IsDisposed && presetMenu.Visible) { presetMenu.Close(); return; }
        // The click that closed the popup (by re-activating this window) must not reopen it.
        if ((DateTime.UtcNow - presetClosed).TotalMilliseconds < 250) return;
        presetMenu = new PresetMenu(presets, ApplyPreset);
        presetMenu.FormClosed += (s, e) => { presetClosed = DateTime.UtcNow; };
        presetMenu.ShowAbove(RectangleToScreen(presetBtn.Bounds));
    }

    // --- Save Preset -------------------------------------------------------------------------

    // Dirty = the live look differs from the applied preset on any of the 16 values it owns.
    // Pure comparison: never writes App.S, never raises App.Changed, so it cannot loop with Sync().
    // With no preset applied there is nothing to save against, so the button stays away.
    public bool Dirty { get { return App.S != null && applied != null && !applied.Matches(App.S); } }

    // What "unchanged" means the moment the window opens. Without this nothing has been applied yet,
    // so `applied` is null, Dirty can never be true and Save Preset never appears - which is exactly
    // what happens if you open Settings and move a slider without first choosing a preset.
    // If the live settings already equal a preset, that preset becomes the baseline (so Overwrite has
    // a target); otherwise the current values become an unnamed baseline and only Save As New is offered.
    public void Baseline()
    {
        activeIndex = -1; activePreset = null; applied = null;
        for (int i = 0; i < presets.Count; i++)
        {
            if (presets[i].Matches(App.S))
            {
                activeIndex = i; activePreset = presets[i].Name; applied = presets[i].Clone();
                break;
            }
        }
        if (applied == null) applied = Preset.Capture("");
        UpdateSave();
    }

    public bool SaveButtonWanted { get { return saveWanted; } }
    public List<Preset> Presets { get { return presets; } }
    public string ActivePresetName { get { return activePreset; } }

    // The only thing the dirty flag is allowed to do: show/hide and enable/disable the pill.
    void UpdateSave()
    {
        bool d = Dirty;
        saveWanted = d;
        if (saveBtn.Visible != d) saveBtn.Visible = d;
        saveBtn.Enabled = d;
        saveBtn.TabStop = d;
    }

    public void NoteSettingsChanged() { UpdateSave(); }

    void ShowSaveDialog()
    {
        if (applied == null) return;   // Baseline() always sets one; guard anyway
        bool hasTarget = activeIndex >= 0 && activeIndex < presets.Count;
        if (presetMenu != null && !presetMenu.IsDisposed) presetMenu.Close();
        SaveChoice choice;
        using (var d = new SavePresetDialog(hasTarget ? presets[activeIndex].Name : null))
        {
            if (hasTarget) d.OnOverwrite = delegate { return OverwriteActive(); };
            if (d.ShowDialog(this) != DialogResult.OK) return;   // Cancel / Escape: nothing written
            choice = d.Choice;
        }
        if (choice == SaveChoice.SaveAsNew) ShowNameDialog();
    }

    void ShowNameDialog()
    {
        using (var d = new NameDialog())
        {
            d.Commit = delegate(string name) { return SaveAsNew(name); };
            d.ShowDialog(this);
        }
    }

    // Replace the active preset's 16 values with what is on screen, keeping its name and place.
    // Built-ins overwrite exactly like customs. Returns null on success, else the inline message.
    public string OverwriteActive()
    {
        if (activeIndex < 0 || activeIndex >= presets.Count) return "That preset is no longer available.";
        Preset target = presets[activeIndex];
        Preset before = target.Clone();
        target.CopyValuesFrom(Preset.Capture(target.Name));
        try { PresetStore.Save(presets); }
        catch (Exception)
        {
            target.CopyValuesFrom(before);
            return "Could not write presets.ini. Nothing was changed.";
        }
        applied = target.Clone();
        UpdateSave();
        Invalidate();
        return null;
    }

    // Keep the current look as a new preset, make it active and store it. Returns null on success.
    public string SaveAsNew(string rawName)
    {
        string err = PresetStore.ValidateName(rawName, presets);
        if (err != null) return err;
        Preset p = Preset.Capture(rawName.Trim());
        int prevIndex = activeIndex; string prevName = activePreset; Preset prevApplied = applied;
        activeIndex = PresetStore.InsertCustom(presets, p);
        activePreset = p.Name;
        applied = p.Clone();
        try { PresetStore.Save(presets); }
        catch (Exception)
        {
            presets.RemoveAt(activeIndex);
            activeIndex = prevIndex; activePreset = prevName; applied = prevApplied;
            return "Could not write presets.ini. Nothing was changed.";
        }
        UpdateSave();
        Invalidate();
        return null;
    }

    CardInfo AddCard(int x, int y, int w, int h, string glyph, string title, string desc, Func<bool> active)
    {
        var c = new CardInfo { R = Rc(x, y, w, h), Glyph = glyph, Title = title, Desc = desc, Active = active };
        cards.Add(c); return c;
    }

    ToggleSwitch AddToggle(int x, int y, Color bg)
    {
        var t = new ToggleSwitch { Location = new Point(Theme.P(x), Theme.P(y)), BackColor = bg };
        Controls.Add(t); return t;
    }

    ToggleSwitch ToggleRow(int x, int y, int w, string glyph, string title, string desc, Action<bool> apply, Func<bool> active)
    {
        rows.Add(new RowInfo { R = Rc(x, y, w, 46), Glyph = glyph, Title = title, Desc = desc, Active = active });
        var t = AddToggle(x + w - 20 - 44, y + 12, Theme.Card);
        if (apply != null) t.Toggled += (s, e) => { apply(t.On); App.Commit(); };
        return t;
    }

    Slider AddSlider(int cx, int cy, int row, int cw, string label, string suffix, int min, int max, Action<int> apply)
    {
        var sl = new Slider { Label = label, Suffix = suffix, Min = min, Max = max, Bounds = Rc(cx + 20, cy + 58 + row * 63, cw - 40, 52) };
        sl.ValueChanged += (s, e) =>
        {
            if (syncing) return;
            apply(sl.Value);
            App.Commit(); UpdateSave(); Invalidate(hzCard.R);
        };
        Controls.Add(sl); return sl;
    }

    void Sync()
    {
        syncing = true;
        var s = App.S;
        enabledSw.On = !App.Paused;
        cursorSw.On = s.CursorBlur; windowSw.On = s.WindowBlur; fullscreenSw.On = s.PauseInFullscreen;
        startupSw.On = App.Startup;
        bool live = !App.Paused;
        cursorSw.Enabled = live; windowSw.Enabled = live; fullscreenSw.Enabled = live;
        windowTopSw.On = s.WindowOnTop;
        windowTopSw.Enabled = live && s.WindowBlur;
        SyncSliders();
        syncing = false;
        UpdateSave();      // pure: compares App.S with the applied preset, touches only the pill
        Invalidate();
    }

    void SyncSliders()
    {
        bool was = syncing; syncing = true;
        var s = App.S;
        int v = SelHz();
        hz.Value = v > 0 ? v : s.RefreshHz;
        UpdateRates();
        bool live = !App.Paused, sel = selIndex >= 0 && selIndex < monitors.Length;
        hz.Enabled = live && sel;
        map.Enabled = live;
        detect.Enabled = live && sel; defaults.Enabled = live && sel;
        detectAll.Enabled = live && monitors.Length > 0;
        cStrength.Value = s.Strength; cShutter.Value = s.ShutterMs; cSpeed.Value = s.MinSpeed; cCount.Value = s.Count; cLead.Value = s.LeadMs;
        cFalloff.Value = s.CursorFalloff; cPost.Value = s.CursorPostBlur; cNative.Value = s.NativeCursorOpacity;
        wStrength.Value = s.WindowStrength; wShutter.Value = s.WindowShutterMs; wSpeed.Value = s.WindowMinSpeed; wCount.Value = s.WindowCopies; wLead.Value = s.WindowLeadMs;
        wFalloff.Value = s.WindowFalloff; wPost.Value = s.WindowPostBlur;
        foreach (var c in new[] { cStrength, cShutter, cSpeed, cCount, cLead, cFalloff, cPost, cNative }) c.Enabled = !App.Paused && s.CursorBlur;
        foreach (var c in new[] { wStrength, wShutter, wSpeed, wCount, wLead, wFalloff, wPost }) c.Enabled = !App.Paused && s.WindowBlur;
        syncing = was;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Bg);

        // Header
        Theme.DrawAppIcon(g, new RectangleF(Theme.P(24), Theme.P(22), Theme.P(48), Theme.P(48)));
        Theme.Draw(g, "Blurr", titleFont, Theme.Text, Theme.P(86), Theme.P(20));
        Theme.Draw(g, "Motion blur for your cursor and the windows you drag", subFont, Theme.Sub, Theme.P(88), Theme.P(51));
        string st = App.Paused ? "Paused" : "On";
        Theme.DrawRight(g, st, rowTitle, App.Paused ? Theme.Sub : Theme.Text, enabledSw.Left - Theme.P(12), enabledSw.Top + (enabledSw.Height - rowTitle.Height) / 2);

        foreach (var c in cards) DrawCard(g, c);
        foreach (var r in rows) DrawRow(g, r);
        if (wtRow != null) DrawRow(g, wtRow);
        DrawFooter(g);
    }

    void DrawCard(Graphics g, CardInfo c)
    {
        Theme.Fill(g, Theme.Card, c.R, Theme.P(8));
        Theme.Stroke(g, Theme.CardBorder, new RectangleF(c.R.X + 0.5f, c.R.Y + 0.5f, c.R.Width - 1, c.R.Height - 1), Theme.P(8), 1);
        bool active = c.Active == null || c.Active();
        Color tc = active ? Theme.Text : Theme.Dim, sc = active ? Theme.Sub : Theme.Dim;
        bool hasGlyph = !string.IsNullOrEmpty(c.Glyph);
        int gx = c.R.X + Theme.P(20), tx = c.R.X + (hasGlyph ? Theme.P(56) : Theme.P(20));
        if (c.R.Height <= Theme.P(80))
        {
            if (hasGlyph) Theme.DrawGlyph(g, c.Glyph, glyphFont, tc, gx, c.R.Y + (c.R.Height - glyphFont.Height) / 2 + Theme.P(1));
            Theme.Draw(g, c.Title, rowTitle, tc, tx, c.R.Y + Theme.P(15));
            Theme.Draw(g, c.Desc, rowDesc, sc, tx, c.R.Y + Theme.P(38));
        }
        else
        {
            if (hasGlyph) Theme.DrawGlyph(g, c.Glyph, glyphFont, tc, gx, c.R.Y + Theme.P(19));
            Theme.Draw(g, c.Title, cardTitle, tc, tx, c.R.Y + Theme.P(15));
            string desc = c == hzCard ? HzDesc() : c.Desc;
            var lines = desc.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].Length > 0) Theme.Draw(g, lines[i], rowDesc, sc, tx, c.R.Y + Theme.P(39 + i * 20));
            if (c == hzCard) DrawSelection(g, c.R);
        }
    }

    // "Monitor 2 of 4 . 180 Hz" under the diagram.
    void DrawSelection(Graphics g, Rectangle card)
    {
        Color c = App.Paused ? Theme.Dim : Theme.Sub;
        string s = "No monitor selected";
        if (selIndex >= 0 && selIndex < monitors.Length)
        {
            var m = monitors[selIndex];
            int v = App.S.HzFor(m.Device);
            s = "Monitor " + (selIndex + 1) + " of " + monitors.Length + " \u00b7 " + (v > 0 ? v + " Hz" : "refresh rate unknown");
            if (m.Primary) s += " \u00b7 primary";
        }
        Theme.Draw(g, s, rowDesc, c, card.X + Theme.P(20), selY);
    }

    void DrawRow(Graphics g, RowInfo r)
    {
        bool active = r.Active == null || r.Active();
        Color tc = active ? Theme.Text : Theme.Dim, sc = active ? Theme.Sub : Theme.Dim;
        int tx = r.R.X + (r.TextOnly ? Theme.P(20) : Theme.P(56));
        if (!r.TextOnly)
            Theme.DrawGlyph(g, r.Glyph, glyphFont, tc, r.R.X + Theme.P(20), r.R.Y + (r.R.Height - glyphFont.Height) / 2 + Theme.P(1));
        Theme.Draw(g, r.Title, rowTitle, tc, tx, r.R.Y + Theme.P(2));
        var lines = r.Desc.Split('\n');
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].Length > 0) Theme.Draw(g, lines[i], rowDesc, sc, tx, r.R.Y + Theme.P(23 + i * 18));
    }

    void DrawFooter(Graphics g)
    {
        var r = Rc(24, 692, 1292, 100);
        Theme.Fill(g, Theme.Card, r, Theme.P(8));
        Theme.Stroke(g, Theme.CardBorder, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.P(8), 1);
        Theme.Draw(g, "Blurr " + App.Version, rowTitle, Theme.Text, r.X + Theme.P(20), r.Y + Theme.P(22));
        Theme.Draw(g, "Free and open source (MIT)", rowDesc, Theme.Sub, r.X + Theme.P(20), r.Y + Theme.P(48));
    }

    string HzDesc()
    {
        int n = monitors.Length;
        if (n > 1) return n + " monitors \u00b7 timing set per monitor";
        if (n == 0) return "No monitors detected";
        int v = SelHz();
        if (v <= 0) return "Refresh rate unknown";
        return App.S.TimingMatchesRefresh() ? "Timing tuned for " + v + " Hz" : "Custom timing (sliders changed)";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) foreach (var f in new[] { titleFont, subFont, cardTitle, rowTitle, rowDesc, glyphFont, smallFont }) f.Dispose();
        base.Dispose(disposing);
    }
}
