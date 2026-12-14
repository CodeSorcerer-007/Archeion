<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/branding/archeion-wordmark-dark-transparent-1800.png" />
    <source media="(prefers-color-scheme: light)" srcset="assets/branding/archeion-wordmark-transparent-1800.png" />
    <img src="assets/branding/archeion-wordmark-transparent-1800.png" alt="ARCHEION — Private Backup / Preservation / Recovery" width="520" />
  </picture>
</p>

# ARCHEION — Personal Android Backup, Preservation & Recovery System

<p align="center">
  <img src="assets/archeion.gif" alt="ARCHEION 20s Showcase" width="100%" />
</p>

ARCHEION is a free, local-first, private Windows WinUI 3 desktop application and native Android Jetpack Compose companion designed to preserve, verify, explore, compare, and restore your Android data without cloud lock-in, accounts, telemetry, or root access.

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
