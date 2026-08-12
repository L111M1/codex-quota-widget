# Codex Quota Widget

A small native Windows companion for the Codex desktop app. It displays the remaining Codex allowance, reset countdown, plan, and rate-limit window in a compact dark widget attached to the lower-left edge of the Codex window.

![Codex Quota Widget](assets/preview.svg)

_The preview uses sample data and does not show a real account's quota._

## Features

- Reads the latest server-provided Codex rate-limit snapshot from local session logs.
- Shows remaining percentage, plan, quota window, and reset countdown.
- Smoothly animates the progress ring when the remaining quota rises or decreases.
- Uses green, amber, and red status colors.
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

### Option 1: ask Codex to install it

The easiest method is to copy this repository link into Codex:

```text
https://github.com/L111M1/codex-quota-widget
```

You can also paste this complete instruction:

```text
Please install this Windows Codex quota widget for me:
https://github.com/L111M1/codex-quota-widget

Clone the repository, read its README, run scripts/install.ps1, and verify that
CodexQuotaWidget is running and its current-user startup entry is enabled.
```

中文提示词：

```text
请帮我一键安装这个 Windows Codex 额度小组件：
https://github.com/L111M1/codex-quota-widget

请克隆仓库、阅读 README、运行 scripts/install.ps1，并在完成后确认
CodexQuotaWidget 进程正在运行且当前用户的开机启动项已经启用。
```

Codex can clone, build, install, and verify the widget using your local terminal. Review the repository before allowing any local installation command.

### Option 2: install manually with PowerShell

1. Open PowerShell. Administrator privileges are not required.
2. Clone the repository and enter its directory:

```powershell
git clone https://github.com/L111M1/codex-quota-widget.git
cd .\codex-quota-widget
```

3. Run the installer:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
```

4. Open or focus the Codex desktop app. The widget should appear immediately outside its lower-left edge.

The installer:

- builds `CodexQuotaWidget.exe` locally from `src\Program.cs`;
- copies it to `%LOCALAPPDATA%\CodexQuotaWidget`;
- creates the current-user startup entry `CodexQuotaWidget`;
- launches the widget in watch mode.

If Git is unavailable, download the repository ZIP from GitHub, extract it, open PowerShell inside the extracted folder, and run the same installer command from step 3.

### Verify the installation

Run:

```powershell
Get-Process CodexQuotaWidget
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name CodexQuotaWidget
```

Both commands should return a result. The widget waits quietly when Codex is closed or minimized and reappears when Codex is active.

## Build only

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

The executable is written to `bin\CodexQuotaWidget.exe`.

## Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```

This stops the widget, removes its current-user startup entry, and deletes `%LOCALAPPDATA%\CodexQuotaWidget`.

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
