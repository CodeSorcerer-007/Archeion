<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="../assets/branding/archeion-wordmark-dark-transparent-1800.png" />
    <source media="(prefers-color-scheme: light)" srcset="../assets/branding/archeion-wordmark-transparent-1800.png" />
    <img src="../assets/branding/archeion-wordmark-transparent-1800.png" alt="ARCHEION — Private Backup / Preservation / Recovery" width="440" />
  </picture>
</p>

# ARCHEION — User Guide

## 1. Quick Start

1. **Create or Unlock a Local Vault (`Overview`):**
   - Launch **ARCHEION** on Windows.
   - Choose a local folder or external drive path, enter a vault password for chunked **AES-256-GCM** encryption (recommended), and click **Create New Vault**.
   - **Save your 256-bit Emergency Recovery Key** displayed in the banner immediately. It is not stored in plaintext on disk and can unlock the vault if you forget your password.
   - Alternatively, you can unlock an existing vault using either your password or your recovery key, or lock it anytime from **Lock Vault**.

2. **Connect & Pair Your Android Device (`Devices & Discovery`):**
   - **USB ADB (Recommended):** Enable USB Debugging on Android, install [`releases/archeion-companion-v1.0.0-release.apk`](../releases/archeion-companion-v1.0.0-release.apk) (`adb install -r releases\archeion-companion-v1.0.0-release.apk`), open **ARCHEION Companion**, connect via USB, and click **Scan USB & mDNS** (plus **ADB Forward 8742** or **Install / Launch Companion** if needed).
   - **Wi-Fi LAN Mode:** Enter the Wi-Fi IP displayed on the Companion **Home** card (`e.g., 192.168.x.x`), click **Probe LAN**, tap **Generate 6-Digit Pairing PIN** on your phone, enter the 6 digits on Windows, and click **Pair Device**.
   - Click **Register & Audit Selected** to save the hardware profile and inspect live non-root permissions for every category.

3. **Run Verified Backups (`Backup Studio`):**
   - Select your categories (`DeviceIdentity`, `Contacts`, `Calendar`, `AppInventory`, `Documents`, `Downloads`, `Audio`, `Photos`, `Videos`, `UserFolders` authorized via SAF on Android, or `Apks`) and optional ADB custom paths / exclusion patterns (`*.tmp, */.thumbnails/*`).
   - Click **Build Plan Preview**, verify the capability warning banner, then click **Start Backup Now** (you can cancel safely anytime from Windows or the Android notification/Transfer screen).

4. **Verify, Export Portable Bundles & Explore Offline (`Backups & Snapshots`, `Backup Explorer`, `Compare Snapshots`):**
   - In **Backups & Snapshots**, verify cryptographic integrity (**Verify SHA-256**), enforce snapshot retention policies, export unencrypted self-contained portable bundles, or import a bundle into another vault.
   - In **Backup Explorer**, search/filter items without connecting your phone, inspect SHA-256 digests, preview text/vCard/iCalendar/JSON/images directly, and export single files.
   - In **Compare Snapshots**, select any two backups to inspect `Added`, `Modified`, `RemovedFromSource`, `Renamed`, and `Unchanged` items.

5. **Conflict-Aware Restore (`Restore & Migration`):**
   - **Restore to Local Windows Folder:** Choose `Skip Existing`, `Rename Conflicting File`, `Merge Folders`, or `Replace Existing`, click **Preview Restore Plan** to inspect conflicts, then **Execute Restore**.
   - **Restore to Connected Android Device:** Media/documents are placed cleanly under `/sdcard/Download/Archeion_Restored/` preserving relative folders without touching app private sandboxes; `.vcf` contacts and `.ics` calendar events support duplicate-aware Android provider import.

6. **Health Maintenance & Preferences (`Activity & Diagnostics`, `Settings`):**
   - Run **Full Integrity Scan**, clean orphan staging files, garbage-collect unreferenced CAS objects, export redacted JSON diagnostic bundles, relocate your active vault to a larger drive, or configure default retention and theme preferences.
