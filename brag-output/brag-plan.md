# ARCHEION — Launch & Hardware Verification Video Plan (`/brag`)

## Core One-Thing & Thesis
- **What ARCHEION does:** Private, local-first Android preservation & recovery engine connecting Windows Desktop (`Archeion.App`) and non-root Android phones (`org.archeion.companion`) over USB ADB and PIN-paired LAN into an encrypted, content-addressable SHA-256 vault.
- **One thing viewers remember:** Stop renting your own memories — back up your Android device cleanly to your own encrypted drive with bit-exact proof.
- **Tone:** `polished` — confident, architectural restraint, grounded strictly in real Pixel 3a XL and WinUI 3 Desktop captures (zero cloud claims, zero hype buzzwords, zero fake UI mockups).
- **Duration & Format:** `22.0s` (`660 frames @ 30 fps`), `1920x1080`, stereo mix (`44.1 kHz`).

## Visual Identity (Official Brand Spec)
- **Primary Dark Canvas (Vault World):** Deep Ink `#101927` (`rgba(22, 34, 53, 0.96)` surfaces)
- **Secondary Light Canvas (Device Hardware World):** Architectural Ivory `#F3EBDD` (Ink `#101927` / `#243247`)
- **Primary Accent:** Antique Brass `#C49A62` (rationed to focal emphasis, progress beams, arch rungs, and CTAs)
- **Verification Accent:** Emerald `#34D399` (strictly for verified integrity checks)
- **Typography:** `Inter` (`700`/`800`/`900` headings `60px–78px`; `500`/`600` body `>= 28px`) paired with `JetBrains Mono` (`28px` provenance/hashes)

## Real Screenshots & Brand Media Used
- **Brand Assets:** `assets/branding/archeion-wordmark-dark-transparent-1800.png`, `assets/branding/archeion-mark-1024.png`
- **Google Pixel 3a XL (`117AXS00JZG`, Android 12 API 32):**
  - `assets/screenshots/android-dashboard.png` (Listening Bridge, `127.0.0.1:8742` USB + Wi-Fi LAN PIN Pairing)
  - `assets/screenshots/android-capabilities.png` (Truthful non-root capability audit)
  - `assets/screenshots/android-permissions.png` (`All Runtime Permissions Granted — API 32`)
  - `assets/screenshots/android-transfer.png` (`COMPLETED SUCCESSFULLY`, SHA-256 chunk verification)
- **Windows WinUI 3 Desktop (`Archeion.App` x64 Dark Mica):**
  - `assets/screenshots/desktop-overview.png` (`74.10 MB -> 37.05 MB Vault · 50.0% saved`)
  - `assets/screenshots/desktop-devices.png` (`bonito Pixel_3a_XL · Companion Bridge Ready`)
  - `assets/screenshots/desktop-backup.png` (`Backup Completed: 6 item(s), verification: Verified`)
  - `assets/screenshots/desktop-explorer.png` (`DeviceIdentity/device_identity.json` SHA-256 provenance & preview)
  - `assets/screenshots/desktop-compare.png` (`Removed: 4 (73.89 MB) · Unchanged: 2` byte-level diff)
  - `assets/screenshots/desktop-diagnostics.png` (`Total Checked: 6 · Intact: 6 · Corrupted: 0 · Missing: 0`)

## Scene Storyboard (6 Scenes · 22.0s · Locked to 114.84 BPM Music Cues)
1. **`0.00s – 3.70s` (`hook`, World: Deep Ink `#101927`, strong cue `1.60s`)**
   - Frame 0 starts fully settled and readable (zero fade-from-black): real `desktop-overview.png` + `android-dashboard.png` side-by-side beside `"Stop renting your own memories."` and `"Local-first Android preservation. Zero cloud."`.
   - At `1.60s` (bass peak `0.84`), the Pixel 3a XL frame elevates smoothly to lead directly into Scene 2.
2. **`3.70s – 7.90s` (`pixel-bridge`, World: Architectural Ivory `#F3EBDD`, strong cues `3.70s`, `5.80s`)**
   - Full-bleed Architectural Ivory world matching the Material 3 Android Companion theme.
   - Left column: `"No root. Zero telemetry."` + `"USB ADB & 6-digit PIN LAN pairing on Pixel 3a XL."`.
   - Right stage: `android-capabilities.png` slides cleanly in at `3.75s`, then transitions cleanly to `android-permissions.png` (`All Runtime Permissions Granted`) paired with `android-dashboard.png` at `5.80s`.
3. **`7.90s – 12.65s` (`desktop-capture`, World: Deep Ink `#101927`, strong cues `7.90s`, `9.50s`)**
   - Wipe back into the Deep Ink desktop vault: `"Stream every byte with proof."` + `"Chunked AES-256-GCM · SHA-256 deduplicated CAS"`.
   - Right stage (`60%` frame width): `desktop-devices.png` -> slides at `9.50s` to `desktop-backup.png` + real deduplication callout (`74.10 MB -> 37.05 MB`).
4. **`12.65s – 16.85s` (`explore-compare`, World: Deep Ink `#101927`, strong cue `12.65s`, beat `14.76s`)**
   - Real offline inspection & diffing: `"Inspect, compare & restore offline."`
   - Wide WinUI stage switches cleanly from `desktop-explorer.png` (`device_identity.json` SHA-256 provenance) at `12.65s` to `desktop-compare.png` (byte-level snapshot diff) at `14.76s`.
5. **`16.85s – 19.50s` (`seal-integrity`, World: Deep Ink `#101927`, strong cue `17.91s`)**
   - Verification proof before closing: `"SHA-256 verified. Every snapshot."` paired with `desktop-snapshots.png` (`Verification: Verified · Manifest Object`) and `android-transfer.png` (`Per-item SHA-256 chunk hashes verified`).
6. **`19.50s – 22.00s` (`endcard`, World: Deep Ink `#101927`, cue `21.07s`)**
   - Official Ivory/Brass ARCHEION wordmark lockup wipes cleanly in at center (`archeion-wordmark-dark-transparent-1800.png`), followed by `"Own your hardware history."` and `github.com/CodeSorcerer-007/Archeion · v1.0.0`, holding cleanly through music fade-out.

## Audio Plan
- **Music Bed:** `assets/music/track.mp3` (Sascha Ende, *Happy Beats / Business Moves Vol. 11*, CC BY 4.0, `114.84 BPM`), `data-volume="0.34"`, `0.4s` fade-in, `1.5s` fade-out.
- **Audio-Reactive Treatment:** Pre-extracted `audio-data.json` bass peaks drive subtle border/card presence & warm Brass shadow breathing on beat peaks — zero waveforms or equalizer graphics.
- **SFX (Kenney CC0, non-overlapping tracks `11..19`):** `impactSoft_medium_001.ogg` (`1.58s`), `card-slide-1.ogg` (`3.72s`), `click_003.ogg` (`5.78s`), `impactSoft_medium_002.ogg` (`7.90s`), `card-place-1.ogg` (`9.48s`), `drop_001.ogg` (`12.65s`), `click_003.ogg` (`14.75s`), `bong_001.ogg` (`17.90s`), `impactBell_heavy_000.ogg` (`19.65s`).
