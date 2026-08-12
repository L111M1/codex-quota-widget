# Privacy

Codex Quota Widget is a local-only desktop utility.

## Data read

The application scans JSONL files under `%USERPROFILE%\.codex\sessions` and extracts only the newest available rate-limit metadata:

- percentage used
- rate-limit window length
- reset timestamp
- plan type
- reached-limit status
- optional credit-status metadata

The current file path and event timestamp are used internally to select the newest snapshot. They are not transmitted or persisted by the widget.

## Data not read

The application does not intentionally read or process:

- prompts or responses
- source-code contents
- `auth.json`
- API keys or access tokens
- browser cookies
- account passwords

Although rate-limit metadata is stored on the same JSONL lines as other Codex session events, parsing is limited to lines whose event type is `token_count`; only the rate-limit fields listed above are extracted.

## Network and telemetry

The application makes no network requests and includes no analytics, crash reporting, advertising, or telemetry SDK.

## Local persistence

The installer copies the executable to `%LOCALAPPDATA%\CodexQuotaWidget` and creates the current-user startup value `CodexQuotaWidget` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. The uninstaller removes both.
