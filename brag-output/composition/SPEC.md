# ARCHEION Composition Spec (`SPEC.md`)

```text
GOAL:    Viewer finishes confident that ARCHEION preserves real Android hardware data offline, without cloud rent, with verifiable SHA-256 integrity.
OUTPUT:  HyperFrames, 1920 x 1080, 30 fps
TIME:    22.0s x 30 fps = 660 frames; 114.84 BPM (~15.7 frames/beat, 62.7 frames/bar)
LOOK:    Alternating Architectural grounds:
           Dark stage = Deep Ink #101927 ground, #162235 elevated plate, #F3EBDD Architectural Ivory ink, #C49A62 Antique Brass accent (ratio <= 15%), #34D399 verified status only.
           Light stage = #F3EBDD Architectural Ivory ground, #E8DFCE soft sweep, #101927 Deep Ink text, #855D2B high-contrast darkened Brass rule.
         Display font: Inter 800, 62-76 px, tracking -0.025em. Body font: Inter 500/600, 28-32 px. Mono badge/CTA font: JetBrains Mono 600, 28 px.
         Depth: 0 28px 72px rgba(5, 10, 18, 0.55) contact shadows under real hardware frames, 2px solid rgba(196, 154, 98, 0.32) border.
OBJECTS: Real WinUI 3 Desktop window frames (1424x892 ratio preserved, dark anodized 2px bezel, rounded 16px) and real Google Pixel 3a XL phone frames (1080x2160 1:2 ratio, matte obsidian bevel rounded 36px, top speaker slit). Official transparent wordmark & arch mark PNGs.
MOTION:  Enter = power4.out / expo.out (14-18 frames); Swap = power3.out (12-16 frames); Exit = power3.in (8-10 frames).
         Staggers: 3 frames between hierarchy layers. Titles dead still once landed. Audio-reactive bass modulate only subtle card shadow & elevation (+0.018 max scale / shadow spread) on peak beats.
SHOTS:
  0.00-3.70s (0-111f)   : hook            | Deep Ink | Frame 0 settled hero: "Stop renting your own memories." + live Desktop Overview & Pixel 3a XL Dashboard. Beat 1.60s bass hit elevates phone forward; exit clip/translate at 3.30s.
  3.70-7.90s (111-237f) : pixel-bridge    | Ivory    | Full-bleed Ivory wipe in. "No root. Zero telemetry." + Pixel Capabilities -> swaps on 5.80s cue to Permissions Granted & Listening Bridge.
  7.90-12.65s (237-380f): desktop-capture | Deep Ink | Wipe to Desktop Devices (Bridge Ready) -> swaps on 9.50s strong cue to Backup Completed (6 items Verified, 50% CAS deduplicated).
  12.65-16.85s (380-506f):explore-compare | Deep Ink | Offline Explorer JSON provenance (device_identity.json) -> swaps at 14.76s to Compare Snapshots byte-level diff.
  16.85-19.50s (506-585f):seal-integrity  | Deep Ink | "SHA-256 verified. Every snapshot." Side-by-side Desktop Snapshots (Verification: Verified) + Pixel Live Transfer SHA-256 verified.
  19.50-22.00s (585-660f):endcard         | Deep Ink | Official ARCHEION wordmark wipe reveal centered at 680px + "Own your hardware history." + GitHub URL CTA held cleanly to fade-out.
BANNED:  Neon cyan (#00E5FF), floating grid particles, dark void thumbnails, corner logos during story, 3-card equal feature rows, dimmed-screenshot backdrops, sub-26px unreadable labels, title drift while holding.
QA:      Check t=0.00s (poster match / zero blank), t=1.60s, t=4.60s (Ivory contrast), t=6.20s, t=10.20s, t=13.40s, t=15.30s, t=18.20s, t=21.20s, plus phone-width 360px readability check.
```
