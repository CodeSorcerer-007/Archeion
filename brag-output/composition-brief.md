# HyperFrames Composition Brief: ARCHEION

## Project Parameters
- **Root Entry:** `brag-output/composition/index.html` + modular scenes in `compositions/*.html`
- **Spec Reference:** `brag-output/composition/SPEC.md`
- **Resolution & FPS:** `1920x1080` (`16:9`), `30 fps`, total duration `22.0s` (`660 frames`)
- **Look:** Architectural Deep Ink (`#101927`) alternating cleanly with Architectural Ivory (`#F3EBDD`) and rationed Antique Brass (`#C49A62`) + Semantic Verified Emerald (`#34D399`). Zero neon/cyber-cyan/HUD clutter.

## Source Assets (All Local Under `assets/`)
- Branding:
  - `assets/branding/archeion-wordmark-dark-transparent-1800.png`
  - `assets/branding/archeion-mark-1024.png`
- Pixel 3a XL Hardware UI (`117AXS00JZG`, Android 12 API 32):
  - `assets/screenshots/android-dashboard.png`
  - `assets/screenshots/android-capabilities.png`
  - `assets/screenshots/android-permissions.png`
  - `assets/screenshots/android-transfer.png`
- Windows WinUI 3 Desktop UI (`Archeion.App` x64):
  - `assets/screenshots/desktop-overview.png`
  - `assets/screenshots/desktop-devices.png`
  - `assets/screenshots/desktop-backup.png`
  - `assets/screenshots/desktop-explorer.png`
  - `assets/screenshots/desktop-compare.png`
  - `assets/screenshots/desktop-diagnostics.png`
- Audio:
  - Music bed: `assets/music/track.mp3` (`vol-11`, `114.84 BPM`) — cues at `1.60s`, `3.70s`, `5.80s`, `7.90s`, `9.50s`, `12.65s`, `14.76s`, `17.91s`, `21.07s`
  - Pre-extracted FFT energy: `assets/music/audio-data.json`
  - SFX: `assets/sfx/impact/{impactSoft_medium_001,impactSoft_medium_002,impactBell_heavy_000}.ogg`, `assets/sfx/interface/{click_003,drop_001,bong_001}.ogg`, `assets/sfx/casino/{card-slide-1,card-place-1}.ogg`

## Privacy & Truthfulness Guardrails
- Zero personal contacts, phone numbers, email addresses, or user credentials in any frame.
- Only verified metrics directly observed in captured Pixel 3a XL & WinUI 3 screenshots (`6 items`, `74.10 MB -> 37.05 MB Vault`, `50.0% saved`, `6 intact, 0 corrupted`).
- Every text element renders at `>= 28px` within 80%/90% safe margins with high WCAG contrast (`#F3EBDD` on `#101927`; `#101927` on `#F3EBDD`).
