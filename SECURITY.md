# Security & Privacy Policy

## Local-Only, Read-Only Design
- **Insight Recovery Key** operates locally in read-only mode (`asInvoker`).
- It does **not** modify Windows registry keys, product activations, or vendor license files.
- It does **not** collect telemetry or upload recovered license keys or hardware IDs.
- Keys are masked (`••••••••••••`) by default in the UI and automatically hidden on timeout or Windows session lock.

## Out of Scope (Not Implemented)
To protect user security and avoid credential-dumping behavior, **Insight Recovery Key** does **not** extract:
- Saved web browser passwords
- Email client passwords
- Saved Wi-Fi passwords
- Windows Credential Manager secrets
- `SAM`, `LSA`, `SysKey/BootKey`, `DPAPI_SYSTEM`, or BitLocker system secrets

## Network Requests
Outbound HTTPS requests occur **only** when the user explicitly clicks:
- **Check for Updates** (`https://software.insight-ye.com/` and GitHub Releases)
- **Activate / Unbind Device** (`https://software.insight-ye.com/api/license/`)

## Reporting Issues
Please report security concerns via [https://software.insight-ye.com/](https://software.insight-ye.com/) or GitHub Issues.
