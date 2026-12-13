# ARCHEION — Environment Audit

**Last Verified:** 2026-12-14  
**Operating System:** Windows 11 Pro 64-bit (`Microsoft Windows 10.0.26200` / Build `26200`)

---

## 1. Observed Toolchain Inventory

### 1.1 .NET, C#, & WinUI 3
- **Installed .NET SDKs:** `10.0.401`
- **Desktop Framework:** `Archeion.App` targets `net10.0-windows10.0.26100.0` (`Platform=x64`) with **Windows App SDK `2.7.0`**, **Microsoft.Windows.SDK.BuildTools `10.0.28000.2957`**, and **Microsoft.Windows.SDK.BuildTools.WinApp `0.8.0`**.
- **Core Libraries:** All domain, security, persistence, CAS, ADB, capability, backup, restore, and comparison libraries target pure `net10.0` for headless cross-project testing.
- **MSIX Packaging Note:** `Archeion.App` runs with MSIX package identity, which virtualizes `%LOCALAPPDATA%`. `AdbClient.LocateAdb()` explicitly checks `Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)\AppData\Local\Android\Sdk\platform-tools\adb.exe` first so ADB discovery works inside the packaged desktop app as well as CLI test runners.

### 1.2 Java, Gradle, & Android Toolchain
- **JDK Used for Android Builds:** `C:\Program Files\Microsoft\jdk-25.0.5.103-hotspot`
- **Gradle Distribution:** `gradle-9.7.1` (located at `C:\Users\vishwa\.gradle\wrapper\dists\gradle-9.7.1-bin\1w1c7tv4s851m17nbqdsro2tv\gradle-9.7.1\bin\gradle.bat`).
  - *Note:* `android/gradle/wrapper/gradle-wrapper.jar` is not committed in the repository, and `C:\Program Files\Android\openjdk\jdk-21.0.8` is not present on this host; set `JAVA_HOME` to JDK 25 and invoke the cached Gradle 9.7.1 binary directly.
- **Android SDK Path:** `C:\Users\vishwa\AppData\Local\Android\Sdk`
- **ADB Binary:** `C:\Users\vishwa\AppData\Local\Android\Sdk\platform-tools\adb.exe` (Android Debug Bridge `1.0.41`)
- **Android Build Config (`android/app/build.gradle.kts`):** `compileSdk = 35`, `minSdk = 26`, `targetSdk = 35`, Kotlin `2.1.0`, AGP `8.8.0`, Compose BOM `2025.01.01`.

### 1.3 Attached Physical Hardware Observed
- **Physical Device (`adb devices -l`):** `117AXS00JZG` (`product:bonito model:Pixel_3a_XL device:bonito`)
- **OS & Security Patch:** Android `12` (API `32`), build `google/bonito/bonito:12/SP2A.220505.008/8782922:user/release-keys`, security patch `2022-05-05`
- **Free Internal Storage Observed:** `27 GB` free of `50 GB`
- **Indexed Non-Root Content Inventory Observed on Device:** `2273` Photos, `118` Videos, `4` Audio tracks, `228` Contacts, `1041` Calendar events, `277` Installed Apps
