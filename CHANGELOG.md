# Changelog

## 1.5.0 — 2026-12-09

### Added
- **Optional UIAccess build that draws over the Start menu.** The trail copies are created with
  `CreateWindowInBandEx(ZBID_UIACCESS)` when the process is allowed to; that band sits above the Start
  menu, Task View, the notification centre and every other shell surface. An ordinary process is refused
  with `ERROR_ACCESS_DENIED` and silently falls back to the normal topmost window, so the portable build
  behaves exactly as before.
- `build.ps1 -UiAccess` builds that variant into `dist\uiaccess\Blurr.exe`. A `uiAccess="true"` manifest
  makes Windows refuse to start the exe at all unless it is Authenticode-signed and launched from a secure
  location, so it is a separate target and never the shipped zip.
- Settings fall back to `%LOCALAPPDATA%\Blurr\settings.ini` when the exe folder is not writable (the
  Program Files install), copying the shipped `settings.ini` across on first run. The portable build keeps
  writing beside the exe.

### Verified on the maintainer machine
- Signed with a self-signed code-signing certificate trusted in the local machine root store, installed to
  `C:\Program Files\Blurr\`, started from there: process token `uiaccess=1`, all 27 trail windows
  `band=2`, and with the Start/Search surface open (band 6) the copies sat at z-index 0 — the top of the
  enumeration — instead of behind it. Confirmed visually with the Start menu open.
- Portable build on the same machine: token `uiaccess=0`, windows `band=1`, taskbar raise → re-assert
  behaviour from 1.4.1 unchanged.

### Caveat
- A self-signed certificate has to be trusted on every machine that runs the UIAccess build; it is not a
  distribution-friendly artifact and the release still ships the portable exe.

## 1.4.1 — 2026-12-09

### Fixed
- The cursor smear no longer disappears behind the taskbar. It also draws over the secondary-monitor
  taskbars, the notification area flyouts and always-on-top overlay docks (Windhawk panels and similar)
  while it is moving.

### Why it happened
Window z-order on Windows is split into **bands** (`ZBID_*`). `WS_EX_TOPMOST` does not mean "above
everything" — it means "top of the desktop band". The shell's own surfaces are topmost in that same band
and are created or raised *after* Blurr starts, so they ended up above the copies. Blurr's copies were
created once at startup and never re-raised, so whichever topmost window the shell raised last won.

### How it is fixed
While a smear is on screen, the copies are checked at most every 100 ms: one `GetWindow(GW_HWNDPREV)`
walk that skips invisible windows (the shell parks hidden tooltips and staging windows above everything)
and Blurr's own copies. If a *visible* foreign window is above them, the copies are re-asserted with
`SetWindowPos(HWND_TOPMOST)` in creation order. No check is done while the trail is hidden, so idle cost
is unchanged, and the walk means nothing is raised unless something is genuinely covering it.

### Not fixable
The Start menu (and the taskbar while Start is open), Task View / Alt-Tab, the notification centre,
Windows Search and Task Manager's *Always on top* live in higher bands — `ZBID_IMMERSIVE_MOGO` (6),
`ZBID_SYSTEM_TOOLS` (16) and friends. Windows rejects `CreateWindowInBandEx`/`SetWindowBand` into those
bands from a normal process with `ERROR_ACCESS_DENIED` (measured), and re-asserting topmost does nothing
against them (measured: a band-1 window at the top of the desktop band is still covered by Start).
Only a Microsoft-signed binary carrying a `.imrsiv` section, or a UIAccess-signed build, could go higher;
that is out of scope for a portable `.exe`. Measurements and the full write-up: `docs/zorder-audit.md`.

### Cost
A/B against 1.4.0 on the same machine, same settings, sustained 1000 px/s movement: **7.17 % → 7.18 %**
of one core. Idle unchanged (the check only runs while the smear is drawn).

### Verified
- Forced the taskbar to raise itself (`SetWindowPos(Shell_TrayWnd, HWND_TOPMOST)`): copies fell behind
  (dot z-index 16 vs taskbar 15), then a pointer sweep put them back above it (dot 14 vs taskbar 32) and
  they stayed there for the rest of the movement, with no z-order churn.
- Start menu: a topmost band-1 probe window placed over it stays covered (pixel unchanged), confirming
  the documented limit rather than a regression.
