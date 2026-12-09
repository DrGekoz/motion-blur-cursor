# Changelog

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
