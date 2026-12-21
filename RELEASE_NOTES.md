# Release Notes — Insight Recovery Key v1.4.0

**Release Date**: 2026-12-21  
**Publisher**: INSIGHT Software  
**Official Page**: https://software.insight-ye.com/software/insight-recovery-key

## Highlights in v1.4.0
- **Smart Registry License Scan**: Generic, noise-filtered read-only discovery across `HKCU\SOFTWARE` & `HKLM\SOFTWARE` (64/32-bit).
- **Vendor License File Discovery**: Generic discovery of local license files (`rarreg.key`, `*.lic`, `license.dat`, `key.txt`, `info.file`, `passport.userinfo`, `Adobe PCD` reference).
- **Microsoft DigitalProductId & Office 16/24**: Decodes Windows/Office `DigitalProductId` and shows Office partial keys/status.
- **Hardware Serials & System IDs**: Dedicated view for BIOS, BaseBoard, CPU `ProcessorId`, `System UUID`, Disks, and Volume Serials.
- **Offline Windows Folder & Registry Hive**: Read-only `SOFTWARE` hive inspection via `RegLoadAppKeyW`.
- **Multi-Format Export & CLI**: Added `XML` export alongside `HTML`, `CSV`, `JSON`, and `TXT`, plus headless CLI (`InsightRecoveryKey.exe report.html`).
- **UI & UX Polish**:
  - New transparent sky-blue fluent icon (`appicon.ico`).
  - Live sidebar count badges and color-coded KPI cards & category pills.
  - 5 clean generic engine checkboxes + single-row filter bar + DataGrid header **Select All**.
  - Right-click **Open Source Location** (`regedit.exe` / `explorer.exe`) & **Copy Source Path**.
  - Settings: manual **Check for Updates** (`software.insight-ye.com` / GitHub) and optional **Insight License Studio** activation.
