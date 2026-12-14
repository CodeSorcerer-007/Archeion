<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/branding/archeion-wordmark-dark-transparent-1800.png" />
    <source media="(prefers-color-scheme: light)" srcset="assets/branding/archeion-wordmark-transparent-1800.png" />
    <img src="assets/branding/archeion-wordmark-transparent-1800.png" alt="ARCHEION — Private Backup / Preservation / Recovery" width="520" />
  </picture>
</p>

# ARCHEION — Personal Android Backup, Preservation & Recovery System

<p align="center">
  <img src="assets/archeion.gif" alt="ARCHEION Hardware & Desktop Showcase" width="100%" />
</p>

ARCHEION is a free, local-first, private Windows WinUI 3 desktop application and native Android Jetpack Compose companion designed to preserve, verify, explore, compare, and restore your Android data without cloud lock-in, accounts, telemetry, or root access.

## Android Release APK (Prebuilt & Signed)
- **Download / Install:** [`releases/archeion-companion-v1.0.0-release.apk`](releases/archeion-companion-v1.0.0-release.apk) (`v1.0.0`, `minSdk 26` / Android 8.0 through Android 15 `targetSdk 35`)
  ```powershell
  adb install -r releases\archeion-companion-v1.0.0-release.apk
  ```

## Screenshots — Google Pixel 3a XL (Android 12) Companion
<table>
  <tr>
    <td align="center" width="33%"><img src="assets/screenshots/android-dashboard.png" alt="Companion Dashboard" width="230" /><br /><sub><b>Dashboard &amp; LAN PIN Pairing</b></sub></td>
    <td align="center" width="33%"><img src="assets/screenshots/android-capabilities.png" alt="Capabilities &amp; Storage Audit" width="230" /><br /><sub><b>Non-Root Capability Audit</b></sub></td>
    <td align="center" width="33%"><img src="assets/screenshots/android-permissions.png" alt="Permission Access" width="230" /><br /><sub><b>API-Aware Permission Ledger</b></sub></td>
  </tr>
  <tr>
    <td align="center" width="33%"><img src="assets/screenshots/android-transfer.png" alt="Live Transfer Session" width="230" /><br /><sub><b>Live Bridge Transfer &amp; Hash Log</b></sub></td>
    <td align="center" width="33%"><img src="assets/screenshots/android-export.png" alt="Local Export &amp; SAF" width="230" /><br /><sub><b>SAF Folders, Export &amp; Restore</b></sub></td>
    <td align="center" width="33%"><img src="assets/screenshots/android-launcher.png" alt="Pixel Launcher Adaptive Icon" width="230" /><br /><sub><b>Pixel Launcher Adaptive Icon</b></sub></td>
  </tr>
</table>

## Screenshots — Windows 11 Desktop Vault (`Archeion.App`)
<table>
  <tr>
    <td align="center" width="50%"><img src="assets/screenshots/desktop-overview.png" alt="Vault Overview" width="100%" /><br /><sub><b>Overview — Encrypted AES-256-GCM Vault &amp; CAS Savings</b></sub></td>
    <td align="center" width="50%"><img src="assets/screenshots/desktop-devices.png" alt="Devices &amp; Discovery" width="100%" /><br /><sub><b>Devices &amp; Discovery — USB ADB + mDNS / LAN Pairing</b></sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="assets/screenshots/desktop-backup.png" alt="Backup Studio" width="100%" /><br /><sub><b>Backup Studio — Verified Category &amp; Stream Execution</b></sub></td>
    <td align="center" width="50%"><img src="assets/screenshots/desktop-snapshots.png" alt="Backups &amp; Snapshots" width="100%" /><br /><sub><b>Backups &amp; Snapshots — SHA-256 Verification &amp; Portable Bundles</b></sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="assets/screenshots/desktop-explorer.png" alt="Offline Backup Explorer" width="100%" /><br /><sub><b>Offline Backup Explorer — SHA-256 Provenance &amp; Preview</b></sub></td>
    <td align="center" width="50%"><img src="assets/screenshots/desktop-compare.png" alt="Compare Snapshots" width="100%" /><br /><sub><b>Compare Snapshots — Byte-Level Snapshot Diffs</b></sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="assets/screenshots/desktop-restore.png" alt="Restore &amp; Migration" width="100%" /><br /><sub><b>Restore &amp; Migration — Conflict Preview &amp; Recovery</b></sub></td>
    <td align="center" width="50%"><img src="assets/screenshots/desktop-diagnostics.png" alt="Activity &amp; Diagnostics" width="100%" /><br /><sub><b>Activity &amp; Diagnostics — Full CAS Integrity &amp; Reachability Scan</b></sub></td>
  </tr>
</table>

<p align="center">
  <img src="assets/screenshots/desktop-settings.png" alt="Settings &amp; About ARCHEION" width="66%" /><br />
  <sub><b>Settings — Retention Policy, ADB Path, Theme &amp; Wordmark Lockup</b></sub>
</p>

## Key Capabilities
- **Local-First & Private:** All snapshots, SHA-256 content-addressable objects, and SQLite metadata stay strictly on your local Windows drive or external SSD. Zero cloud, zero accounts, zero telemetry.
- **Chunked Authenticated Vault Encryption:** AES-256-GCM chunked stream encryption (`ARCHENC1`, 64 KB chunks with chunk-index and `isFinal` AAD binding), PBKDF2-SHA256 (`600,000` iterations) key derivation, and 256-bit emergency recovery keys (or optional unencrypted mode).
- **Truthful Non-Root Capability Engine:** Probes real device OS version, runtime permissions (`READ_EXTERNAL_STORAGE` on Android <= 12, granular `READ_MEDIA_*` + Android 14+ `PartialAccess` on Android 13+, `Contacts`, `Calendar`, and SAF folders), and explicitly reports non-root boundaries (`AppPrivateData`, `Sms`, `CallLogs` marked `BlockedByOS`).
- **Dual Transport (USB ADB + Authenticated Wi-Fi LAN):** Discovers attached Android devices via ADB (`adb forward tcp:8742`) and Companion LAN/mDNS (`_archeion._tcp`). Wi-Fi LAN connections enforce single-use 6-digit PIN pairing (`PairingAndTrustManager`) and per-session tokens.
- **Full Desktop & Offline Workflows:** Backup Studio with exclusions & cancellation, Backups & Snapshots (SHA-256 verification, portable bundle export/import, retention policy & GC), Offline Backup Explorer (text/JSON/vCard/iCalendar/image preview + single-file export), Snapshot Comparison (`Added`, `Modified`, `RemovedFromSource`, `Renamed`, `Unchanged`), Conflict-Aware Restore (to Windows folder or back to Android device), and Activity & Diagnostics (full CAS scan, staging/GC cleanup, sanitized diagnostic bundles).
- **Android Companion Without a Permission Wall:** Launches cleanly into the Dashboard without modal OS permission prompts; requests read/write access contextually and supports persistent Storage Access Framework (`SAF`) folder authorization plus local `.vcf` / `.ics` / `.json` export & duplicate-aware import.

## Architecture & Build Quickstart
- **Windows Desktop:** Windows 10/11, `.NET 10` (`net10.0` core libraries + `net10.0-windows10.0.26100.0` WinUI 3 `Archeion.App`, Windows App SDK `2.7.0`).
  ```powershell
  dotnet test windows\Archeion.slnx
  dotnet build windows\src\Archeion.App\Archeion.App.csproj -p:Platform=x64
  dotnet run --project windows\src\Archeion.App\Archeion.App.csproj -p:Platform=x64 -p:WinAppRunDevTools=off --no-build
  ```
- **Android Companion:** Min SDK `26` (Android 8.0) through Target SDK `35` (Android 15), Kotlin `2.1.0`, Jetpack Compose BOM `2025.01.01`, Material 3.
  ```powershell
  # Set JAVA_HOME to your local JDK (e.g. C:\Program Files\Microsoft\jdk-25.0.5.103-hotspot)
  # Use Gradle 9.7.1 cleanly if gradle-wrapper.jar is not present locally
  gradle testDebugUnitTest assembleDebug --no-daemon
  ```
- **Documentation:** See [`docs/STATUS.md`](docs/STATUS.md), [`docs/HARDWARE_TEST_MATRIX.md`](docs/HARDWARE_TEST_MATRIX.md), [`docs/USER_GUIDE.md`](docs/USER_GUIDE.md), [`docs/TESTING.md`](docs/TESTING.md), and [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

## Brand Identity & Palette
ARCHEION's visual mark depicts a protective archival vault enclosing three preserved data layers, shipped across both Windows (MSIX icons, tiles, splash, TitleBar, Overview, Settings) and Android (adaptive launcher icon, TopAppBar mark, Material 3 palette), with canonical SVG/PNG sources in [`assets/branding/`](assets/branding/).
- **Deep Ink:** `#101927`
- **Wordmark Ink:** `#142033`
- **Architectural Ivory:** `#F3EBDD`
- **Antique Brass:** `#C49A62`
