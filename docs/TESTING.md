# ARCHEION — Testing & Quality Gates

## 1. Automated Test Tiers

1. **Unit & Protocol Tests (`windows/tests/Archeion.UnitTests` — 20 tests):**
   - Domain models, `StoragePath` traversal rejection, `RecoveryKey`, `CapabilityEvaluator` (including truthful `NotTested` when unprobed, Android 12 legacy storage vs Android 13+ granular media, Android 14+ `PartialAccess`, and `BlockedByOS` on private app/SMS/call-log sandboxes).
   - Binary framing & JSON envelope checks (`ProtocolTests`).
   - Full mock TCP `ArcheionBridgeClient` suite (`BridgeClientTests`) covering handshake, capabilities, backup chunked streaming, 6-digit PIN pairing, and bridge restore.
2. **Security Tests (`windows/tests/Archeion.SecurityTests` — 7 tests):**
   - AES-256-GCM encryption/decryption, AAD binding, PBKDF2-SHA256 (`600,000` iter) + Emergency Recovery Key envelope round-trips.
   - Multi-chunk non-aligned (`300,013` bytes) `ARCHENC1` stream round-trip, wrong-AAD rejection, ciphertext tampering rejection, and stream truncation detection.
3. **Storage Tests (`windows/tests/Archeion.StorageTests` — 6 tests):**
   - SQLite Migration v1 & v2 (`devices.is_archived`, `job_events`), CAS unencrypted/encrypted put/get/verify, snapshot item persistence, non-cascading device archival, and snapshot deletion + unreferenced CAS garbage collection.
4. **Integration Tests (`windows/tests/Archeion.IntegrationTests` — 3 tests):**
   - Full unencrypted backup/verify/explore/compare/restore end-to-end flow.
   - Encrypted AES-256-GCM vault lifecycle: create with password -> exclude patterns -> lock & unlock with Recovery Key -> preview decrypted items -> `RelocateRepositoryAsync` -> portable bundle export & import -> delete & GC.
   - Live Companion Bridge test when `127.0.0.1:8742` is actively serving.
5. **Android JVM Unit Tests (`android/app/src/test/kotlin/org/archeion/companion/CompanionUnitTests.kt` — 4 tests):**
   - `ArcheionHeader` binary framing roundtrip & invalid magic rejection.
   - Kotlin `ProtocolModels` serialization (`HandshakeRequest`/`Response`, `PairingRequest`/`Response`, `StartBackupAck`, `RestoreCompleteSummary`).
   - `ContactsVcfExporter` & `CalendarIcsExporter` RFC 6350 / RFC 5545 escaping lossless round-trips.

## 2. Commands

### Run All `.NET` Tests & Build WinUI 3 Desktop App
```powershell
dotnet test windows\Archeion.slnx --no-restore
dotnet build windows\src\Archeion.App\Archeion.App.csproj -p:Platform=x64 --no-restore
```

### Run Android Companion Unit Tests & Build APK
```powershell
$env:JAVA_HOME = 'C:\Program Files\Microsoft\jdk-25.0.5.103-hotspot'
$env:ANDROID_HOME = "$env:USERPROFILE\AppData\Local\Android\Sdk"
Push-Location android
& 'C:\Users\vishwa\.gradle\wrapper\dists\gradle-9.7.1-bin\1w1c7tv4s851m17nbqdsro2tv\gradle-9.7.1\bin\gradle.bat' testDebugUnitTest assembleDebug --no-daemon
Pop-Location
```

### Run USB ADB Bridge Protocol E2E Script (With Pixel / Android Companion Open)
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test_bridge_e2e.ps1
```
