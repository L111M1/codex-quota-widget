# Codex Quota Widget

A small native Windows companion for the Codex desktop app. It displays the remaining Codex allowance, reset countdown, plan, and rate-limit window in a compact dark widget attached to the lower-left edge of the Codex window.

![Codex Quota Widget](assets/preview.svg)

_The preview uses sample data and does not show a real account's quota._

## Features

- Reads the latest server-provided Codex rate-limit snapshot from local session logs.
- Shows remaining percentage, plan, quota window, and reset countdown.
- Uses a smooth animated progress ring with green, amber, and red status colors.
- Attaches outside the lower-left edge of Codex without covering its content.
- Follows window movement while keeping a fixed physical size.
- Hides when Codex is minimized, closed, or not the foreground app.
- Supports multiple displays and per-monitor DPI scaling.
- Starts automatically after sign-in and waits quietly for Codex.
- Includes a tray menu for refresh, autostart, and exit.
- Makes no network requests and does not read authentication credentials.

## Requirements

- Windows 10 or Windows 11
- Codex desktop app
- .NET Framework 4.8 (included with current Windows releases)
- PowerShell 5.1 or later

## Install

Clone the repository and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
```

The installer builds the executable, copies it to `%LOCALAPPDATA%\CodexQuotaWidget`, adds a current-user startup entry, and launches it.

## Build only

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

The executable is written to `bin\CodexQuotaWidget.exe`.

## Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```

## How it works

Codex writes server-returned `token_count.rate_limits` snapshots to JSONL files under `%USERPROFILE%\.codex\sessions`. The widget scans recent session files, selects the newest valid snapshot, and displays:

- `used_percent` as `100 - used_percent`
- `window_minutes`
- `resets_at`
- `plan_type`
- `rate_limit_reached_type`, when present

The widget does not estimate quota from token counts. It displays the latest rate-limit values already returned to the Codex client.

## Privacy

The application runs locally and reads only the rate-limit fields needed for the display. It does not read `auth.json`, API keys, cookies, message bodies, prompts, or account credentials. It performs no network requests. See [PRIVACY.md](PRIVACY.md) for details.

## Limitations

- This relies on the current local Codex session-log format and may require updates if that format changes.
- The displayed value is the latest snapshot available locally; it refreshes when Codex writes a new snapshot.
- Codex currently exposes a reset time, not a "remaining reset count," so the widget displays a countdown.
- On layouts with no space to the left of Codex, the widget moves to the right side when possible; otherwise it hides.

## Development

The project intentionally uses WinForms and the built-in .NET Framework compiler, keeping installation dependency-free on standard Windows systems.

Project layout:

```text
assets/       Public screenshots
scripts/      Build, install, and uninstall scripts
src/          Application source
```

## License

[MIT](LICENSE)
