<div align="center">

<img src="app.ico" width="96" alt="Insight Recovery Key Icon" />

# Insight Recovery Key

**Fast, Clean, Read-Only Windows Product Key, Software License, & Hardware ID Recovery Center**

[![Version](https://img.shields.io/badge/Version-1.4.0-0284C7?style=flat-square)](RELEASE_NOTES.md)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0E2338?style=flat-square)](#requirements)
[![Framework](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square)](#architecture)
[![Privacy](https://img.shields.io/badge/Privacy-100%25%20Local%20Read--Only-16A34A?style=flat-square)](SECURITY.md)

[Official Website](https://software.insight-ye.com/software/insight-recovery-key) · [العربية (README.ar.md)](README.ar.md) · [Release Notes](RELEASE_NOTES.md) · [Support](SUPPORT.md) · [Security](SECURITY.md)

</div>

---

## Overview

**Insight Recovery Key** (by **INSIGHT Software**) is a lightweight, fast, read-only Windows desktop utility engineered to recover, organize, and export your **Windows product keys**, **Microsoft Office partial license details**, **third-party software serials**, **local vendor license files**, and **hardware serial numbers / system IDs** — cleanly separated from installed software inventory.

Unlike legacy key finders that clutter results with `.NET` manifests, `true/false` flags, or Windows SIDs, **Insight Recovery Key** applies strict validation rules, masks sensitive keys by default, and gives you per-row reveal/copy controls and multi-format reporting (`HTML`, `XML`, `CSV`, `JSON`, `TXT`) plus **Command-Line Automation (CLI)**.

<div align="center">
<img src="screenshots/dashboard_en.png" width="880" alt="Insight Recovery Key Dashboard" />
</div>

---

## Key Features & Capabilities

### 1. Comprehensive Key & License Recovery
- **Windows Firmware OEM Key**: Reads embedded OEM keys (`OA3xOriginalProductKey`) directly from firmware via WMI when present.
- **Microsoft & Office DigitalProductId**: Decodes documented `DigitalProductId` registry entries for Windows and Microsoft Office.
- **Windows & Office License Status**: Displays activation channel, license status, and 5-character `PartialProductKey` for Windows and Office (e.g., Office 16 / Office 24).
- **Smart Registry License Scan (Read-Only)**: Scans `HKCU\SOFTWARE` and `HKLM\SOFTWARE` (64-bit & 32-bit `WOW6432Node`) across installed applications for documented license/serial value names while automatically filtering out noise (`true`, `false`, `free`, `en-us`, SIDs, paths, and short flags).
- **Local Vendor License File Discovery**: Discovers local license files (`rarreg.key`, `*.lic`, `license.dat`, `key.txt`, `info.file`, `passport.userinfo`, `Adobe PCD cache.db` reference) across `%ProgramData%`, `%AppData%`, and `%LocalAppData%` without cracking or bypassing protection.
- **Offline Windows Folder & Registry Hive Support**: Inspects offline `Windows\System32\config\SOFTWARE` hives read-only via `RegLoadAppKeyW`.

### 2. Hardware Serials & System Identifiers
Dedicated **Hardware & System IDs** view reading WMI hardware metadata:
- BIOS Manufacturer, Version & Serial Number
- Motherboard / BaseBoard Serial Number
- CPU `ProcessorId`
- System `UUID` (`Win32_ComputerSystemProduct`)
- Physical Disk Drive Serials & Logical Volume Serial Numbers

<div align="center">
<img src="screenshots/hardware_ids.png" width="880" alt="Hardware Serials & System IDs" />
</div>

### 3. Clean, Modern Bilingual UI (English LTR & Arabic RTL)
- **Live Sidebar Counters**: Instant counts for *All Keys*, *Registry Keys*, *License Files*, *Hardware & System IDs*, *License Info*, and *Software Inventory*.
- **Color-Coded Categories**: Visual distinction for *Microsoft*, *Security*, *PC Games*, *Software*, and *Hardware & System* in both the UI and HTML reports.
- **Privacy-First Display**: Keys are masked (`••••••••••••`) by default with per-row temporary reveal (eye button), auto-hide on timeout or Windows session lock, and clipboard auto-clear.
- **Multi-Filter & Select-All**: Filter in one row by Search, Value Kind, Validation Status, Scope, Software Class, Publisher, and Product — with header **Select All** and right-click **Open Source Location** (`regedit.exe` / `explorer.exe`).

<div align="center">
<img src="screenshots/dashboard_ar.png" width="880" alt="Insight Recovery Key Arabic RTL" />
</div>

### 4. Multi-Format Export & Command-Line Automation (CLI)
Export selected or displayed rows (masked by default, or full keys on explicit user confirmation) to:
- **HTML** (styled, color-coded printable report)
- **XML** (`InsightRecoveryKeyReport` structured XML)
- **CSV** (formula-injection safe)
- **JSON** (Schema v2 with round-trip redacted load support)
- **TXT** (UTF-8 with Arabic & English support)

Run headless scheduled exports from Command Prompt / Task Scheduler:
```bat
InsightRecoveryKey.exe report.html
InsightRecoveryKey.exe report.xml
InsightRecoveryKey.exe report.csv
InsightRecoveryKey.exe report.json
InsightRecoveryKey.exe report.txt
```

---

## Requirements

- **Operating System**: Windows 10 / Windows 11 (x64)
- **Runtime**: `.NET 10 Windows Desktop Runtime (x64)` *(for the lightweight framework-dependent build)*
- **Privileges**: Runs as standard user (`asInvoker`)

---

## Privacy & Scope Transparency

**Insight Recovery Key** is strictly a **local, read-only** license and hardware discovery tool:
- Zero automatic telemetry or background uploads.
- Does **not** extract browser passwords, email passwords, saved Wi-Fi passwords, Credential Manager secrets, `SAM`/`LSA`/`BootKey`/`DPAPI_SYSTEM` keys, or BitLocker system secrets.
- Network requests occur **only** when you explicitly click **Check for Updates** or **Activate / Unbind Device** in Settings.

---

## Download & Links

- **Official Product Page**: [https://software.insight-ye.com/software/insight-recovery-key](https://software.insight-ye.com/software/insight-recovery-key)
- **GitHub Organizations**:
  - [https://github.com/InsightSoftwareHub](https://github.com/InsightSoftwareHub)
  - [https://github.com/alarifi](https://github.com/alarifi)
- **Verify Downloads**: Check file hashes against [`SHA256SUMS.txt`](SHA256SUMS.txt).

---

<div align="center">
Made by <strong>INSIGHT Software</strong> · © 2026 INSIGHT Software. All rights reserved.
</div>
