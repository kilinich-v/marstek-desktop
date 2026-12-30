# Marstek Desktop Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** Windows tray app that monitors and controls a Marstek Venus E 3.0 over its Local API.

**Architecture:** `Marstek.Core` holds protocol, client, polling and storage with no UI. `Marstek.Desktop` is WPF. `Marstek.Emulator` is a fake station used by the tests and as a console tool.

**Tech Stack:** .NET 10, WPF, WinForms NotifyIcon, System.Text.Json, xUnit.

**Spec:** ../specs/2026-12-30-marstek-desktop-design.md

## Global Constraints
- Poll interval 60 s, minimum gap between requests 1 s, one request in flight.
- `Bat.GetStatus` is never sent.
- Writes: negative power = charge. Power limit 2500 W. Slots 0-9. `week_set` bit 0 = Monday.
- Writes are never retried automatically.
- UPS is offered only for `ver >= 150`.

## Review Focus
- Late reply to a timed-out request: ignored, not matched to the next request.
- Missing or null numeric fields: shown as "–", no crash.
- Station offline: last values stay, marked stale; polling recovers alone.
- Corrupt settings or history line: skipped, app starts.
- `set_result: false`: reported as a failure.

## Tasks
- [x] 1. **Protocol** (`Core/Protocol.cs`, `Core/Models.cs`): `ModeCommand` factories `Auto() Ai() Ups() Passive(int watts, TimeSpan) Manual(ScheduleSlot)`; parsing of ES/EM/device replies. Tests: exact JSON per mode, range checks, null fields.
- [x] 2. **Client + emulator** (`Core/MarstekClient.cs`, `tools/Marstek.Emulator`): `GetDeviceAsync GetEnergyAsync GetModeAsync GetMeterAsync SetModeAsync`, `Discovery.FindAsync`. Tests: round trip, stale reply, read retry, write not retried, device error.
- [x] 3. **Storage** (`Core/Settings.cs`, `Core/HistoryStore.cs`). Tests: round trip, corrupt data.
- [x] 4. **Desktop** (`src/Marstek.Desktop`): view model, window, chart, mode dialogs, tray icon, autostart, single instance.
- [x] 5. **Verify**: run against the emulator, then read-only against the real station.
- [x] 6. **Publish**: README, CI, scan for private data, public GitHub repo.
