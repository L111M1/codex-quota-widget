# Security Policy

## Reporting a vulnerability

Please open a GitHub security advisory for vulnerabilities that could expose local session data, execute unintended commands, or weaken process isolation. Avoid posting secrets or private session content in public issues.

## Security design

- No network access is used.
- No elevated privileges are requested.
- Authentication files and browser state are not accessed.
- Installation is scoped to the current Windows user.
- Session logs are opened read-only with file sharing enabled.
