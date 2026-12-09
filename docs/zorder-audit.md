# Blurr — z-order audit: why the trail renders under the taskbar / Start menu / Windhawk panels

Measured on the live desktop, 2026-12-09, Blurr 1.4.0 (PID 22392, running from `dist\Blurr.exe`).
Windows 11, primary display 1920x1080, taskbar at the bottom, Windhawk running a Mac-Island dock,
`Count=17` trail copies in `settings.ini`.

Question asked: the blurred trail sometimes renders BELOW the taskbar, the Start menu, and Windhawk
custom panels. Is it fixable at all?

Short answer: **partly.** The taskbar and the Windhawk panels are fixable and cheap to fix. The Start
menu (and everything else sitting in an "immersive" z-band) is not fixable by any normal application —
it is blocked by the Windows window-band architecture, not by Blurr's code.

---

## 1. The mechanism (confirmed, not assumed)

Since Windows 8, the desktop z-order is split into **bands** (`ZBID_*`). Bands cannot interleave: a
window in a lower band can never appear above a window in a higher band, no matter how many times it
re-asserts `HWND_TOPMOST`. Topmost is only "top of your own band".

Third-party applications can only create windows in `ZBID_DEFAULT`/`ZBID_DESKTOP` (band 1). Everything
interesting the shell shows lives in a higher band. Measured band values on this machine:

| Surface | Class | Band | Above a band-1 window? |
|---|---|---|---|
| Normal app windows (Opera, Discord, Lemonade…) | `Chrome_WidgetWin_1`, `Tauri Window`, … | 1 | no |
| Taskbar (Start closed) | `Shell_TrayWnd` | 1 (topmost) | **yes, if raised after it** |
| Secondary taskbars (3 monitors) | `Shell_SecondaryTrayWnd` | 1 (topmost) | **yes, if raised after it** |
| Windhawk Mac-Island dock | `WindhawkMacIslandDockIsland` / `…Glass` / `…Panel` | 1 (topmost) | **yes, if raised after it** |
| Start menu + taskbar while Start is open | `Windows.UI.Core.CoreWindow` ("Search") | **6 (MOGO)** | **never** |
| Task View / Alt-Tab | — | 5 / 16 | never |
| Notification centre | — | 4 | never |
| Search flyout | — | 13 | never |
| Task Manager "always on top" | — | 16 (`SYSTEM_TOOLS`) | never |
| Lock screen / UAC secure desktop | — | 17 / 18 | never |

Blurr's cursor trail is 17 separate layered popup windows, each created with `WS_EX_TOPMOST` **once,
at build time** (`MotionBlurCursor.cs:1439`). Nothing ever re-raises them afterwards — the frame loop
only calls `UpdateLayeredWindowPos` (content/position) and `SetWindowPos` is never used on them.

So they sit at whatever z-position they had when the app started, and every topmost window created or
raised later — the taskbar raising itself, a Windhawk panel, a notification-area flyout — ends up
above them. That is exactly the reported symptom.

Live z-order dump while Blurr was idle (`EnumWindows` order, lower index = higher on screen):

```
z=14   Shell_TrayWnd              (pid 27000 explorer)
z=16   WindhawkMacIslandDockIsland (pid 2284)
z=17   WindhawkMacIslandDockGlass  (pid 2284)
z=62…78  MotionBlurCursorDot  ×17  (pid 22392, Blurr)
```

All 17 trail windows are below the taskbar and below the Windhawk dock, while being in the same band.

---

## 2. Ten ranked candidate causes (GDM phase 1)

| # | Candidate | Verdict |
|---|---|---|
| 1 | Trail windows are never re-raised after creation, so newer topmost windows win | **CONFIRMED — the cause for the taskbar + Windhawk panels.** z-dump above; no `SetWindowPos` in the cursor path |
| 2 | The shell surfaces are in a higher z-band, so no band-1 window can ever cover them | **CONFIRMED — the cause for the Start menu.** Start measured at band 6; probe at top of band 1 still covered |
| 3 | `WS_EX_TRANSPARENT` makes the window un-composited / click-through only | Killed — layered windows with `WS_EX_TRANSPARENT` still render normally (probe rendered fine) |
| 4 | Layered + `UpdateLayeredWindow` windows are excluded from DWM composition | Killed — probe rendered on top of a normal window and on top of the taskbar |
| 5 | Per-monitor copies get the wrong DPI/z-order on the monitor under the pointer | Killed — the z-order problem reproduces on the primary monitor with default settings |
| 6 | `PauseInFullscreen` / idle-sleep leaves stale alpha at 0 so the trail looks "missing" | Killed — windows are alive and visible (z-dump), just occluded; alpha is 0 only when idle by design |
| 7 | The trail is drawn on a different desktop / window station | Killed — same desktop, same PID, visible in `EnumWindows` |
| 8 | Windows 11 hardware-overlay (MPO) promotion hides layered windows | Killed — the probe's pixels were readable from a screen capture while it was on top |
| 9 | Explorer/Windhawk re-raises itself in a tight loop, so re-assertion would z-fight | Not observed — the taskbar was raised once and stayed; a raise afterwards won cleanly |
| 10 | Blurr needs admin/UIAccess privileges and is being blocked | Half-true — privileges would only matter for bands ≥ 2, which is the Start-menu case, not the taskbar case |

---

## 3. What is actually possible (measured, not assumed)

Experiments run with a throwaway topmost layered window, magenta/green solid, from a normal
non-elevated, non-UIAccess process:

| Experiment | Result |
|---|---|
| Topmost band-1 window created over an open desktop window | renders (pixel changed to the probe colour) |
| Same window moved over the taskbar (`Shell_TrayWnd` rect 0,1046..1920,1147) | **renders — the trail CAN be above the taskbar** |
| Same window over an **open Start menu** (band 6) | **covered** — pixel unchanged, even though the probe was at z=14 |
| `SetWindowBand(hwnd, HWND_TOP, 2)` / `3` / `16` | `FALSE`, `GetLastError()=5` (ACCESS_DENIED) |
| `CreateWindowInBandEx(..., band 0)` / `1` | OK |
| `CreateWindowInBandEx(..., band 2)` / `16` | `FALSE`, `GetLastError()=5` (ACCESS_DENIED) |

So the privilege boundary is real and enforced on this machine: an unsigned, non-UIAccess process can
only ever live in band 1. Microsoft's own UI (explorer tooltips, `ForegroundStaging`) sits in band 16
in the same dump — that is how they stay on top of everything.

**Consequence:** the Start menu, Task View, Alt-Tab, notification centre, the Search flyout and Task
Manager's "always on top" are permanently out of reach for a portable Blurr build.

### Post-release confirmation (1.4.1 in daily use)
- The Windhawk Mac-Island surfaces (`WindhawkMacIslandDockIsland` / `…Glass` / `…Panel`, band 1 topmost)
  are now covered by the smear in normal use — the fix works there.
- The surface the Win key opens on this machine is a `Windows.UI.Core.CoreWindow` titled "Search" owned by
  `SearchHost.exe`, measured at **band 6**, rect 560,282..1360,1032. A band-1 topmost probe placed inside
  it stays covered (pixel unchanged before/after), while the same probe renders over the taskbar and the
  desktop. `StartMenuExperienceHost` exposed no visible top-level window at all, before or after the shell
  surface was opened, so the visible Start/Search UI here is the SearchHost window.
- The taskbar is only band 1 while Start is closed; with that shell surface open it is no longer present
  as a band-1 `Shell_TrayWnd` (class lookup returns nothing), which is the same "taskbar joins
  `ZBID_IMMERSIVE_MOGO` while Start is open" behaviour documented above.


The one documented escape hatch: a binary with a `uiAccess="true"` manifest, Authenticode-signed, and
installed in a secure location (Program Files) is allowed to create a window in `ZBID_UIACCESS`, which
is the highest band of all — above MOGO, above SYSTEM_TOOLS, above everything but the lock screen.
**Implemented in 1.5.0** as `build.ps1 -UiAccess`; measured on this machine with a self-signed
certificate trusted in the local machine root store: process token `uiaccess=1`, all 27 trail windows
`band=2`, sitting at z-index 0 while the band-6 Start/Search surface was foreground, and confirmed
visually. The portable build still tries that band, is refused with `ACCESS_DENIED`, and falls back.
It also changes distribution: no more portable single exe, and every machine that runs it has to trust
the signing certificate. It cannot cover the lock screen, UAC secure desktop, or DRM surfaces.

---

## 4. Five ranked solutions (GDM phase 2)

Cost figures are measured: `SetWindowPos(HWND_TOPMOST)` = **~85 µs/call** on this machine.

### S1 — Re-assert `HWND_TOPMOST` while the trail is actually visible (recommended)
In `Renderer.Run()`, when at least one copy has non-zero alpha, raise the copies back to the top of
band 1. Rate-limited (see S2) and ordered 0→n so the existing stacking is preserved.

- Fixes: taskbar (Start closed), secondary taskbars, Windhawk dock/panels, notification-area overflow,
  every other topmost utility window.
- Does not fix: Start menu and the other immersive bands (nothing can, at band 1).
- Risk: **low.** No hit-testing change (`WS_EX_TRANSPARENT` untouched), no rendering change, no new
  privileges, nothing to install. Worst case is a z-order wobble if another app also re-asserts.
- Cost: ~85 µs × 17 windows per raise. At 8 Hz that is **1.15 % of one core while the trail is drawn**,
  0 % when idle. At every frame (240 Hz) it would be 34 % — so it must be throttled.

### S2 — Occlusion-triggered raise instead of blind raising (recommended companion to S1)
The copies form one contiguous run, so one `GetWindow(topCopy, GW_HWNDPREV)` tells you whether anything
foreign is above them. Raise only when something is, plus once when the trail wakes, plus on
`EVENT_SYSTEM_FOREGROUND`/`EVENT_OBJECT_REORDER` from the WinEvent hook already installed for drags.

- Risk: **low** (read-only check + same raise as S1). Brings steady-state cost to ~0 and removes the
  z-fight risk in S1 almost entirely.
- Effort: ~10 extra lines.

### S3 — Topmost flag for the window-drag copies when `WindowOnTop=1`
Today the drag copies are deliberately non-topmost so they sit behind the dragged window (1.3.0
behaviour, correct). But with `WindowOnTop=1` they are still band-1 non-topmost, so they fall under the
taskbar even though the setting promises "over the window".

- Risk: **low**, but it only affects the `WindowOnTop` path, which is opt-in.
- Verdict: worth doing, but it is not what was reported.

### S4 — UIAccess build (optional, heavy)
`uiAccess="true"` manifest + signed exe + Program Files install + `CreateWindowInBandEx(ZBID_UIACCESS)`
→ covers the Start menu and every immersive band.

- Risk: **high operational cost** — code-signing certificate, admin install, SmartScreen/AV friction,
  loses the "portable single exe" property, grants the app the ability to drive elevated windows.
- Verdict: only worth it if the Start menu case really matters. It is documented, **not verified here**.

### S5 — Explorer DLL injection / IAM key theft (`SetWindowBand` with the IAM key)
How some other tools do it (inject into explorer, hook `NtUserEnableIAMAccess`, steal the key, call
`SetWindowBand`).

- Risk: **unacceptable** — anti-cheat and AV treat this as malware behaviour, it breaks on every Windows
  update, and it is not something to ship in a small open-source utility.
- Verdict: reject.

---

## 5. Recommendation

Implement **S1 + S2** (they are one change: a rate-limited, occlusion-checked raise of the 17 cursor
copies). That removes the taskbar and Windhawk-panel cases entirely, which is the bulk of what is seen
in daily use, at effectively zero cost and zero privilege.

Document the Start-menu case honestly in the README as a Windows platform limit, not a Blurr bug —
with one sentence explaining that the shell moves the taskbar and Start into a higher z-band and only a
signed UIAccess build can ever go above it.

Optionally add S3 afterwards.

**Not yet done:** no code has been changed. This file is the audit only.
