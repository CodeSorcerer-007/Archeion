# ARCHEION Composition Review (`REVIEW.md`)

## Creative Calls Made & Rejected Storylines
- **Selected Storyline (`hook -> pixel-bridge -> desktop-capture -> explore-compare -> seal-integrity -> endcard`):** Replaced the prior cyber-cyan synthetic mockup with authentic WinUI 3 Desktop and physical Google Pixel 3a XL captures across alternating Deep Ink (`#101927`) and Architectural Ivory (`#F3EBDD`) worlds, anchored on Antique Brass (`#C49A62`) and verified Emerald (`#34D399`).
- **Rejected Storylines:**
  1. Pure terminal/protocol hex-stream tour (too abstract for general desktop/mobile users).
  2. Long single-window scroll walkthrough without hardware alternating rhythm (misses the dual-device bridge story).

## What Was Measured vs Visually Inspected
- **Measured via `npx hyperframes check --json`:** `lint` (0 errors, 0 warnings across 7 files), `runtime` (0 errors, 0 warnings), `layout` (0 collisions/overflows), `contrast` (19/19 passed), `craft` (176 samples, 0 issues), `audio` (0 errors/warnings).
- **Audio & Timing Analysis:** Measured `track.mp3` at `114.84 BPM` via `hyperframes beats` and extracted 30fps 8-band FFT energy (`audio-data.json`) to place hero motion hits at `1.60s`, `3.70s`, `5.80s`, `9.50s`, `14.75s`, and `17.91s`. Note: audio loudness and synchronization are verified programmatically via FFmpeg/HyperFrames measurements, not subjectively heard by human ear.
- **Visually Inspected via `snapshot --review` and targeted `--at` captures (`t=0s, 0.3s, 1.85s, 4s, 5.8s, 8.2s, 10.275s, 12.95s, 14.75s, 17.15s, 18.175s, 19.8s, 20.75s`) + `review-phone.jpg`:**
  - Caught & fixed delayed entrance opacity on Scene 2 (`#phone-perm` at `4.0s`) by tightening entrance window (`0.08s..0.44s`).
  - Caught & fixed Scene 4 transition overlap at midpoint (`14.75s`) so `Compare Snapshots` lands settled on the beat.
  - Replaced Scene 5 `desktop-diagnostics.png` (which displayed a local Windows user folder string in the export path input) with `desktop-snapshots.png` (`Verification: Verified` + SHA-256 `Manifest Object`) paired alongside Pixel 3a XL `android-transfer.png`.

## Weakest Shot & Future Improvement
- Scene 1 (`hook`) WinUI `Overview` still contains a tiny `ADB ready:` path in the background window subtitle; while barely legible at 1080p thumbnail scale, future captures can point `ADB` env override to a system-neutral path (`C:\Android\platform-tools\adb.exe`).

## Kept Warnings
- None: all lint, runtime, layout, contrast, craft, and audio checks reported 0 errors and 0 warnings.
