# Codex Quota Widget

[中文](#中文) · [English](#english)

![Codex Quota Widget](assets/preview.svg)

> The preview uses sample data. / 预览图使用示例数据，不代表真实账户额度。

## 中文

一个为 Windows 版 Codex 桌面应用设计的原生额度小组件。它会紧贴在 Codex 窗口左下侧，不遮挡主界面，并显示剩余额度、重置倒计时、套餐及额度周期。

### 功能

- 从本地会话日志读取 Codex 服务端返回的最新额度快照。
- 实时监测 Codex 会话日志的创建与更新，并在新额度快照出现后约 1 秒内刷新。
- 到达已知重置时间但尚未写入新快照时，先将剩余额度恢复为 100%，随后以服务端新快照校准。
- 显示剩余百分比、套餐、额度周期和重置倒计时。
- 剩余额度增加或减少时，圆环都会平滑过渡。
- 根据额度状态使用绿色、橙色和红色。
- 紧贴 Codex 窗口外侧，不覆盖 Codex 原有内容。
- 跟随 Codex 窗口移动，组件自身大小保持固定。
- 使用 Windows 窗口位置事件，并异步合并重复更新，兼顾贴合度和主窗口拖动流畅度。
- 不是全局置顶窗口，不会覆盖其他应用。
- Codex 最小化、关闭或失去前台焦点时自动隐藏。
- 支持多显示器和按显示器 DPI 缩放。
- 登录 Windows 后自动启动，并静默等待 Codex。
- 不显示系统托盘图标；在小组件上右键可立即刷新、切换开机启动或退出。
- 不发起网络请求，不读取身份认证凭据。

### 系统要求

- Windows 10 或 Windows 11
- Codex 桌面应用
- .NET Framework 4.8（当前 Windows 通常已内置）
- PowerShell 5.1 或更高版本

### 安装方法一：让 Codex 一键安装

把下面的仓库链接直接复制给 Codex：

```text
https://github.com/L111M1/codex-quota-widget
```

也可以复制这段完整提示词：

```text
请帮我一键安装这个 Windows Codex 额度小组件：
https://github.com/L111M1/codex-quota-widget

请克隆仓库、阅读 README、运行 scripts/install.ps1，并在完成后确认
CodexQuotaWidget 进程正在运行，且当前用户的开机启动项已经启用。
```

Codex 可以通过本地终端完成克隆、编译、安装和验证。允许执行本地安装命令前，建议先查看仓库内容。

### 安装方法二：使用 PowerShell 手动安装

1. 打开 PowerShell，不需要管理员权限。
2. 克隆仓库并进入项目目录：

```powershell
git clone https://github.com/L111M1/codex-quota-widget.git
cd .\codex-quota-widget
```

3. 运行安装脚本：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
```

4. 打开或切换到 Codex 桌面应用，小组件会出现在 Codex 窗口左下侧外部。

安装脚本会：

- 使用 `src\Program.cs` 在本地编译 `CodexQuotaWidget.exe`；
- 将程序复制到 `%LOCALAPPDATA%\CodexQuotaWidget`；
- 创建当前用户的 `CodexQuotaWidget` 开机启动项；
- 以监视模式启动小组件。

如果电脑没有 Git，可以在 GitHub 下载仓库 ZIP，解压后在该目录打开 PowerShell，再执行第 3 步的命令。

### 验证安装

在 PowerShell 中运行：

```powershell
Get-Process CodexQuotaWidget
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name CodexQuotaWidget
```

两条命令都应返回结果。Codex 关闭或最小化时，小组件会静默等待；重新激活 Codex 后会自动出现。

### 仅编译

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

编译结果位于 `bin\CodexQuotaWidget.exe`。

### 卸载

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```

卸载脚本会停止小组件、移除当前用户的开机启动项，并删除 `%LOCALAPPDATA%\CodexQuotaWidget`。

### 工作原理与隐私

Codex 会把服务端返回的 `token_count.rate_limits` 快照写入 `%USERPROFILE%\.codex\sessions` 下的 JSONL 文件。小组件扫描近期会话文件，选择最新的有效快照，并使用其中的：

- `used_percent`，显示值为 `100 - used_percent`
- `window_minutes`
- `resets_at`
- `plan_type`
- `rate_limit_reached_type`（存在时）

小组件不会根据 Token 数自行估算额度，只显示 Codex 客户端已经收到的最新额度数据。它只读取显示所需的额度字段，不读取 `auth.json`、API Key、Cookie、提示词、回复正文或账户密码，也不会发起网络请求。更多信息见 [PRIVACY.md](PRIVACY.md)。

### 已知限制

- 本项目依赖当前 Codex 本地会话日志格式；如果格式改变，可能需要更新。
- 显示的是本地最新快照，Codex 写入新快照后才会更新。
- Codex 当前提供重置时间而不是“剩余重置次数”，因此小组件显示倒计时。
- Codex 左侧空间不足时，小组件会尝试移动到右侧；两侧都没有空间时会隐藏。

### 开发

项目使用 WinForms 和 Windows 自带的 .NET Framework 编译器，尽量避免额外安装运行环境。

```text
assets/       公开预览资源
scripts/      编译、安装和卸载脚本
src/          应用程序源码
```

许可证：[MIT](LICENSE)

---

## English

A native quota companion for the Codex desktop app on Windows. It sits outside the lower-left edge of Codex without covering the main interface and displays the remaining quota, reset countdown, plan, and rate-limit window.

### Features

- Reads the latest server-provided Codex rate-limit snapshot from local session logs.
- Watches Codex session logs for changes and refreshes about one second after a new quota snapshot is written.
- When a known reset time passes before a new snapshot is written, it temporarily restores the display to 100% and then reconciles with the next server snapshot.
- Shows the remaining percentage, plan, quota window, and reset countdown.
- Smoothly animates the progress ring when the remaining quota rises or decreases.
- Uses green, amber, and red status colors.
- Attaches outside Codex without covering its existing content.
- Follows Codex window movement while keeping a fixed size.
- Uses Windows location-change events with asynchronous update coalescing, keeping the widget attached without slowing the main window drag.
- Is not globally always-on-top and does not cover other applications.
- Hides when Codex is minimized, closed, or not the foreground app.
- Supports multiple displays and per-monitor DPI scaling.
- Starts automatically after Windows sign-in and waits quietly for Codex.
- Shows no system tray icon; right-click the widget to refresh, toggle autostart, or exit.
- Makes no network requests and does not read authentication credentials.

### Requirements

- Windows 10 or Windows 11
- Codex desktop app
- .NET Framework 4.8, normally included with current Windows releases
- PowerShell 5.1 or later

### Option 1: ask Codex to install it

Copy this repository link into Codex:

```text
https://github.com/L111M1/codex-quota-widget
```

Or paste this complete instruction:

```text
Please install this Windows Codex quota widget for me:
https://github.com/L111M1/codex-quota-widget

Clone the repository, read its README, run scripts/install.ps1, and verify that
CodexQuotaWidget is running and its current-user startup entry is enabled.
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

4. Open or focus the Codex desktop app. The widget should appear outside its lower-left edge.

The installer:

- builds `CodexQuotaWidget.exe` locally from `src\Program.cs`;
- copies it to `%LOCALAPPDATA%\CodexQuotaWidget`;
- creates the current-user startup entry `CodexQuotaWidget`;
- launches the widget in watch mode.

If Git is unavailable, download the repository ZIP from GitHub, extract it, open PowerShell inside the extracted folder, and run the command from step 3.

### Verify the installation

Run:

```powershell
Get-Process CodexQuotaWidget
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name CodexQuotaWidget
```

Both commands should return a result. The widget waits quietly when Codex is closed or minimized and reappears when Codex is active.

### Build only

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

The executable is written to `bin\CodexQuotaWidget.exe`.

### Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```

This stops the widget, removes its current-user startup entry, and deletes `%LOCALAPPDATA%\CodexQuotaWidget`.

### How it works and privacy

Codex writes server-returned `token_count.rate_limits` snapshots to JSONL files under `%USERPROFILE%\.codex\sessions`. The widget scans recent session files, selects the newest valid snapshot, and uses:

- `used_percent`, displayed as `100 - used_percent`
- `window_minutes`
- `resets_at`
- `plan_type`
- `rate_limit_reached_type`, when present

The widget does not estimate quota from token counts. It displays the latest rate-limit values already returned to the Codex client. It reads only the quota fields required for display. It does not read `auth.json`, API keys, cookies, prompts, response bodies, or account passwords, and it makes no network requests. See [PRIVACY.md](PRIVACY.md) for details.

### Limitations

- The project relies on the current local Codex session-log format and may require updates if that format changes.
- The displayed value is the latest local snapshot and refreshes after Codex writes a new snapshot.
- Codex currently exposes a reset time, not a remaining reset count, so the widget displays a countdown.
- If there is no room to the left of Codex, the widget moves to the right when possible; otherwise it hides.

### Development

The project uses WinForms and the built-in .NET Framework compiler to avoid extra runtime dependencies.

```text
assets/       Public preview assets
scripts/      Build, install, and uninstall scripts
src/          Application source
```

License: [MIT](LICENSE)
