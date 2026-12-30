# Marstek Desktop: design

**Status:** approved 2026-12-30.

**Intent:** monitor and control one Marstek Venus E 3.0 (5120 Wh) from a Windows PC, over the LAN only, with the charge always visible in the tray.

## Goals
- Show SOC, stored energy, battery/grid/backup power, mode, CT power, energy totals, and a history chart kept locally.
- Set modes: Auto, AI, Manual (schedule slots 0-9), Passive (signed power + duration), UPS (firmware 150+).
- Every write needs confirmation in a dialog.
- Tray: icon shows SOC %, tooltip shows kWh and power. Closing the window hides it; Exit is in the tray menu. Optional autostart.
- Auto-discovery or a manually entered IP.

## Non-goals
Cloud account, multiple batteries, Modbus, BLE, factory reset, firmware updates.

## Constraints
- UDP JSON, default port 30000. One request at a time. Poll every 60 s: faster polling is reported to hang devices.
- Never call `Bat.GetStatus` (reported to reset some batteries); therefore no temperature.
- Power sign on writes: negative = charge, positive = discharge. The UI says "charge"/"discharge" and never asks for a sign.
- The schedule is write-only on older firmware; show the last one sent from this app.
- No IP, MAC, SSID or history in the repository. Data lives in `%APPDATA%\MarstekDesktop`.

## Approaches
1. **C# / .NET 10 WPF (chosen):** native tray, low memory, one exe; Windows only.
2. Tauri: small and flexible, but two languages and a harder build.
3. Electron: simplest UI, too much memory for a tray app.

## Builder's calls
History is one CSV per day (no database dependency). Tests are xUnit against an in-process emulator that also runs as a console tool.
