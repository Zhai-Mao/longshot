# Changelog

## [1.0.0] - 2026-12-23

### Added

- Global `Ctrl + Alt + N` hotkey and system tray launcher.
- Continuous high-rate capture driven by wheel and WinEvent activity.
- RGB row signatures, whole-frame shift search, and pixel verification.
- Forward, reverse, stationary, and sub-pixel scroll handling.
- `Ctrl + S` clipboard export.
- GitHub Actions build and automatic tagged releases.

### Fixed

- Missing sections caused by dropped frames during fast scrolling.
- Duplicate stitching caused by fallback full-frame appends.
- Worker shutdown and bitmap resource races.

### Verified

- Synthetic 10-frame test with forward, reverse, and stationary frames.
- Exact `640px` output height and byte-for-byte pixel verification.
- Hotkey registration, selection window, cancel flow, and process lifetime.
