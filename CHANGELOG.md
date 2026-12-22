# Changelog

## 0.1.0 - 2026-12-23

First public release.

- `tools/fetch.py`: download selected Rocketbox avatars and animations (blob SHA-1 verified, resumable, `--catalog-anims`).
- `tools/prepare_rocketbox.py`: resize textures to 1024, build hair / clothing tint masks, copy FBX and clips.
  Optional `--example-recolor` (example tuned for a Japanese street scene, with gray-hair and uniform variants).
- Unity package `com.masterhrnb.rocketbox-urp`:
  - `RocketboxImport`: Humanoid import settings, clip settings (loop, baked rotation / height), texture settings.
  - `RocketboxSetup`: URP Lit materials with palette tinting, `RocketboxCatalog` asset, auto-discovers avatars.
  - `PersonLook`: runtime look (tinted materials, idle / walk blend by speed, gestures, look-at, detail levels).
  - `PeopleStyle`: height ranges and hair tint rules (`Default`, `JapanExample`).
  - `PeopleShot`: batchmode screenshot of 30 people for visual checks.
- Root folder configurable through `ProjectSettings/RocketboxUrpSettings.json`.
