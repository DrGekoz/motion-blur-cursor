# Blurr: mouse cursor motion blur for Windows 11 & macOS

**Blurr is a free, open-source motion blur cursor app** that adds motion blur to your mouse cursor on Windows 10/11 and macOS. Your mouse pointer and the app windows you drag get a soft smear while they move. It's the look you get when high-refresh-rate footage (240 Hz / 144 Hz / 120 Hz) is blended down to 60 fps, the "cursor motion blur" you see in YouTube videos and edits.

Website: **https://amith-john.github.io/motion-blur-cursor/** · Download: **[Windows](../../releases/latest)** · **[macOS (beta)](../../releases)**

<p align="center">
  <img src="docs/screenshots/settings.png" alt="Blurr settings window" width="640">
  &nbsp;
  <img src="docs/screenshots/menu.png" alt="Blurr tray menu" width="210">
</p>

- **Frame-blend blur**, not a cursor trail: the smear covers only the last ~25 ms of movement and disappears the moment you stop.
- **Uses your real cursor**, at the size you've set in Windows (any scheme, shape or size): the smear
  copies are scaled to match the pointer exactly, so a large cursor gets a large smear.
- **Dragged windows** get the same smear behind them; the window itself stays sharp.
- **Draws on top of the taskbar** and other always-on-top overlays while the smear is moving, instead of
  disappearing behind them. (Optional: an [UIAccess build](#going-above-the-start-menu-optional) also draws
  over the Start menu.)
- **Starts right at the cursor tip**: it predicts a few milliseconds ahead to cancel the display delay overlays normally have.
- **Light**: ~0.2% CPU when the mouse is still, pauses in fullscreen apps and games.
- Single small `.exe`, no installer, no admin rights.

## Download & run

1. Download `Blurr.zip` from the [latest release](../../releases/latest) and unzip it anywhere (for example `%LOCALAPPDATA%\Blurr`).
2. Run `Blurr.exe`. A tray icon appears near the clock.
3. To start it with Windows, turn on **Launch at startup** in the Settings window (click the tray icon).

Windows SmartScreen may warn because the app isn't code-signed. Choose **More info → Run anyway**, or build it yourself from source (below).

## Going above the Start menu (optional)

Windows puts the Start menu, Task View and the notification centre in a higher z-order band than any
ordinary window can reach, so the portable build cannot draw over them. A build with a `uiAccess="true"`
manifest can: it is allowed into `ZBID_UIACCESS`, the one band above the shell. It has to be signed and
installed in a secure location, so it's an opt-in build rather than the download:

```
powershell -ExecutionPolicy Bypass -File .\build.ps1 -UiAccess        # -> dist\uiaccess\Blurr.exe
# sign it with a code-signing certificate that chains to a root your machine trusts, then put it under
# C:\Program Files\Blurr\ and run it from there. Unsigned or elsewhere, Windows refuses to start it at all.
```

With a self-signed certificate you must trust the certificate yourself on each machine that runs it. The
portable build is unaffected: it tries the privileged band, is refused, and carries on as a normal
topmost window. Settings for the installed build live in `%LOCALAPPDATA%\Blurr` because Program Files is
not writable.

## macOS (beta)

A cursor-only version for macOS 13 or later (Apple Silicon and Intel) is available as a **beta** on the [Releases page](../../releases): download `Blurr-macOS.zip` from the newest **Pre-release**.

1. Unzip it and move **Blurr.app** to your **Applications** folder.
2. Open it. macOS will block it the first time because the app isn't notarised by Apple: go to **System Settings → Privacy & Security**, scroll down, and click **Open Anyway** next to "Blurr".
3. A cursor icon appears in the menu bar: **Pause**, **Edit Settings…**, **Reload Settings**, **Open at Login**, **Quit**.

Settings live in `~/Library/Application Support/MotionBlurCursor/settings.ini`. With `Auto=1` (default) the blur length and prediction are picked from your display's refresh rate (60 Hz, 120 Hz ProMotion, …); just adjust `Strength`. No special permissions are needed.

## Tray menu & settings window

- **Right-click** the tray icon: **Pause / Resume**, quick **Cursor blur** / **Window blur** switches, **Settings**, **Exit**.
- **Left-click** the tray icon to open the **Settings window**:
  - **Multiple monitors, each with its own refresh rate.** The Settings window draws your monitors
    exactly as they sit in Windows Display Settings. Click one to select it, then drag the slider,
    click a mark (60 / 120 / 144 / 240), click the number to type any rate (30–500 Hz), or press
    **Detect** to read that screen's rate. The blur timing follows the pointer: move onto another
    monitor and the timing swaps to that monitor's rate in the same frame.
  - **Detect all** reads every monitor's rate at once, and **Defaults** clears your overrides and
    derives the ideal timing for each monitor from the table further down. The diagram scales to
    fit any monitor layout; drag to pan and use the scroll wheel to zoom if you want a closer look.
  - **Opacity falloff** shapes each copy's alpha, from flat (off) to a steep tail, so the smear can
    fade away instead of ending in a hard edge.
  - **Post-blur** (0–4 px) gaussian-blurs each copy, for a softer, more diffuse smear.
  - **Native cursor opacity** below 100% hides the real pointer while the smear is drawing and puts
    a sharp, unblurred copy in its place at that opacity. At 100% the real pointer is used and every
    copy is post-blurred.
  - **Paint on top of window** draws the window copies over the dragged window instead of behind it,
    so the window's own contents appear to smear too.
  - **Presets** (footer of the Settings window): Amith John (dev), DrGekoz, Silk, Phantom, Snap and
    Vapour. A **Save Preset** button appears as soon as a slider no longer matches the active preset,
    offering **Overwrite** or **Save As New**. Your presets are stored in `presets.ini` next to the
    executable, so they survive restarts; delete a section to fall back to the shipped values.
  - Separate switches for **cursor blur** and **window blur**, plus **Launch at startup** and **Pause in fullscreen**.
  - Sliders for each trail: **Strength**, **Blur length**, **Min. speed** (slow moves stay sharp), **Smoothness**, and **Gap fix**.
  - The **On / Paused** switch at the top turns everything off (and is remembered after a restart).
  - Click any value to type an exact number. Every change applies instantly.

## Settings file (`settings.ini`, created next to the exe)

Everything below can be changed in the Settings window. The file is only needed if you prefer editing by hand.

| Setting | Default | What it does |
|---|---|---|
| `Mode` | `cursor` | `cursor` = smear of your pointer, `circle` = round dots |
| `ShutterMs` | `25` | Blur length. 17 ≈ one 60 fps frame (subtle), 33 ≈ 30 fps (stronger) |
| `Strength` | `45` | How visible the cursor smear is (10–90 %) |
| `Count` | `20` | Copies used to draw the smear (more = smoother) |
| `LeadMs` | `6` | Predict ahead to close the gap at the cursor. Raise if there's a gap, lower if the smear pokes out in front |
| `WindowBlur` | `1` | Smear for dragged app windows (1/0) |
| `WindowShutterMs` | `17` | Blur length for windows |
| `WindowStrength` | `25` | How visible the window smear is |
| `WindowCopies` | `8` | Copies used for the window smear |
| `WindowLeadMs` | `0` | Predict ahead for windows (not needed: windows and their blur are drawn in the same frame) |
| `PauseInFullscreen` | `1` | Turn the effect off while a fullscreen app/game is in front |
| `CursorBlur` | `1` | Cursor smear on/off |
| `MinSpeed` | `600` | Only blur the cursor above this speed (px/s), so slow moves stay sharp. Range 400–3000 |
| `WindowMinSpeed` | `400` | Same for dragged windows. Range 400–3000 |
| `CursorFalloff` | `0` | Opacity-falloff exponent ×100 for the cursor trail (0 = every copy equal, 250 = 2.50) |
| `WindowFalloff` | `0` | Same for the window trail |
| `CursorPostBlur` | `0` | Gaussian blur applied to each cursor copy, px (0 = off, max 4) |
| `WindowPostBlur` | `0` | Same for window copies (0–4) |
| `NativeCursorOpacity` | `100` | Below 100 hides the real pointer while drawing and draws a sharp copy at that opacity |
| `WindowOnTop` | `0` | 1 = window copies are painted over the dragged window, so its contents smear too |
| `RefreshHz` | `240` | Your display refresh rate (set by the Settings window, which derives the timing from it) |
| `MonHz.<device>` | *(none)* | Per-monitor refresh rate, one line per monitor, e.g. `MonHz.\\.\DISPLAY1=180`. Delete a line and that monitor auto-detects. Written by **Detect** / **Detect all** |
| `Enabled` | `1` | Master switch (0 = paused) |

Save the file, then choose **Reload settings** from the tray menu.

## Match the settings to your refresh rate

> **Easiest:** open Settings (click the tray icon) and press **Detect all**. Every monitor gets the timing below, interpolated for its own rate, for any rate from 30 to 500 Hz.

Mixing a 180 Hz centre screen with 75 Hz side screens and a 60 Hz TV is fine: each monitor keeps its
own timing, and the blur swaps over the moment the pointer crosses onto a different screen. Dragged
windows use the timing of the monitor the window is on.

The overlay redraws once per display frame, so on a lower refresh rate each copy has to cover a longer step (`ShutterMs`), and the screen delay the smear has to make up for is longer (`LeadMs` ≈ 1.5 frames). Values the Settings window uses:

| Your display | `ShutterMs` | `Count` | `LeadMs` | `WindowShutterMs` |
|---|---|---|---|---|
| **240 Hz** (defaults) | 25 | 20 | 6 | 17 |
| 165 Hz | 25 | 16 | 9 | 18 |
| 144 Hz | 25 | 16 | 10 | 20 |
| 120 Hz | 30 | 16 | 12 | 25 |
| 60 Hz | 33 | 12 | 20 | 33 |
- **Gap between the cursor and the smear?** Raise `LeadMs` (Gap fix).
- **Smear pokes out in front of the cursor when you stop?** Lower `LeadMs`.
- **Too strong or too faint?** Change `Strength` / `WindowStrength` (around 25 = subtle, 45 = clear, 65 = bold).
- Not sure of your refresh rate? **Settings → System → Display → Advanced display → Choose a refresh rate.**

## Build from source

Needs only Windows (uses the C# compiler that ships with .NET Framework 4.x):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The exe is written to `dist\Blurr.exe`.

## How it works

- **Cursor:** a ring buffer records the pointer position every display frame. Each frame, copies of the current cursor image are placed along the path from the last `ShutterMs`, each as a tiny click-through layered window with equal low opacity, so they merge into one smear. Opacity adapts to how many copies overlap at the current speed. Windows hands back the unscaled cursor icon, so the copies are resized to the pointer size set in Windows (read from `HKCU\Control Panel\Cursors\CursorBaseSize`, scaled by the monitor's DPI) and the hotspot scales with them. Those copies are `WS_EX_TOPMOST`, but topmost only means "top of the desktop band", and the shell raises its own surfaces into that band too: so while a smear is on screen the copies are put back on top whenever a *visible* window is sitting above them (one cheap z-order read per 100 ms, not a per-frame fight).
- **Windows:** a WinEvent hook detects window drags (`EVENT_SYSTEM_MOVESIZESTART`). The window is captured once as it looks on screen, and faint click-through copies of that snapshot are placed along its recent path, just below the real window in z-order. Click-through matters: copies the mouse can hit would become drop targets and break drag-and-drop.
- Frames are paced with `DwmFlush`, so it runs at your display's refresh rate and sleeps when nothing moves.

## Known issues & planned

These are known and on the list. They'll be fixed in a future version:

- [x] **Smear looks slightly rotated when moving in circles.** The look-ahead now follows the curve instead of a straight tangent.
- [x] **Smear size vs a large pointer.** Copies are now scaled to the cursor size set in Windows, and the
      replacement pointer used by *Native cursor opacity* is genuinely transparent.
- [ ] **"Shake to locate" (macOS) / enlarged cursor looks bad.** When the cursor grows while you shake the mouse, the trail doesn't follow the size change cleanly.
- [x] **Better icons.** New app icon and tray / menu bar icon.
- [x] **Refresh-rate picker (Windows).** 60 / 120 / 144 / 165 / 240 Hz in the Settings window.
- [ ] **Refresh-rate picker (macOS).** 60 Hz / 120 Hz.
- [x] **Settings window (Windows).** Sliders and toggles that apply live, instead of a text file.
- [ ] **Settings window (macOS).**
- [x] **Separate on/off switches for cursor blur and window blur (Windows).** In the tray menu and Settings window.
- [x] **No blur at slow speeds (Windows).** `Min. speed` slider; the smear fades in only above it.
- [ ] **Donations.** A way to support the project (e.g. a Sponsor / donate button on GitHub and in the app).
- [ ] **macOS: "Edit Settings…" doesn't open anything.** Will be replaced by the settings window above.

Found something else? Open an [issue](../../issues).

**Can't be fixed:** the Start menu, Task View / Alt-Tab, the notification centre, Windows Search and Task
Manager's *Always on top* live in a higher Windows z-order **band** (`ZBID_IMMERSIVE_*`, `ZBID_SYSTEM_TOOLS`)
than any normal application can create a window in — Windows rejects the attempt with `ACCESS_DENIED`. The
taskbar and other always-on-top overlays are reachable and are covered as of 1.4.1; these shell surfaces are
not, and a portable `.exe` cannot reach them by design. Details and measurements: [docs/zorder-audit.md](docs/zorder-audit.md).

## License

MIT — see [LICENSE](LICENSE).
