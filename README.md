<div align="center">
  <img src="assets/banner.svg" alt="LongShot - fast and exact scrolling screenshots" width="100%">
</div>

<div align="center">

### Fast scrolling. Complete capture. No duplicate rows.

A Windows scrolling screenshot tool built around one rule: **append only the pixels that were not captured before.**

[![Windows](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-0078D4?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![.NET](https://img.shields.io/badge/Runtime-.NET%20Framework%204.x-512BD4?logo=dotnet&logoColor=white)](docs/build.md)
[![C++](https://img.shields.io/badge/C%2B%2B-Optimized-00599C?logo=cplusplus&logoColor=white)](test.cpp)
[![License](https://img.shields.io/badge/License-MIT-22C55E)](LICENSE)

[Download](../../releases) · [Algorithm](docs/algorithm.md) · [Build](docs/build.md)

</div>

## Why LongShot

Most scrolling captures break in two ways: fast scrolling drops frames, or weak overlap matching repeats content. LongShot treats both as one problem: find the exact vertical shift between two frames and copy only the new bottom rows.

- **Continuous capture** during scroll bursts, with no frame-dropping queue.
- **Whole-frame alignment** using compact RGB row signatures.
- **Pixel-level verification** before any row is appended.
- **Safe fallback**: ambiguous matches wait for the next frame.
- **Two-way scrolling** with viewport tracking and no duplicate appends.
- **One-key export** with `Ctrl + S` directly to the clipboard.

## Quick Start

1. Download `LongShot.exe` from [Releases](../../releases) and run it.
2. Press `Ctrl + Alt + N`.
3. Drag to select an area, then release the mouse.
4. Scroll to the end of the content.
5. Press `Ctrl + S`, then paste with `Ctrl + V`.

| Shortcut | Action |
| --- | --- |
| `Ctrl + Alt + N` | Start a new selection |
| `Ctrl + S` | Finish and copy the long image |
| `Esc` | Cancel |

## How It Works

```mermaid
flowchart LR
    A[Scroll event] --> B[High-rate capture]
    B --> C[RGB row signatures]
    C --> D[Vertical shift search]
    D --> E[Pixel verification]
    E -->|Confident| F[Append new bottom rows]
    E -->|Ambiguous| G[Hold anchor frame]
    G --> B
    F --> H[Long image]
    H --> I[Ctrl+S clipboard]
```

For adjacent frames `A` and `B` with viewport height `H`, a downward scroll of `d` pixels means:

```text
B[y] = A[y + d]       0 <= y < H - d
```

Only `B[H - d ... H - 1]` is new. LongShot appends exactly those `d` rows.

If no displacement passes verification, nothing is appended. This prevents both missing content and guessed duplicates.

Read the full method in [docs/algorithm.md](docs/algorithm.md).

## Build

The verified executable is built with the C# compiler included in Windows:

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 `
  /out:LongShot.exe /r:System.dll /r:System.Core.dll `
  /r:System.Drawing.dll /r:System.Windows.Forms.dll LongShot.cs
```

No Visual Studio installation or third-party packages are required. See [docs/build.md](docs/build.md) for GitHub Actions and release steps.

## Validation

- Hotkey registration, selection window, cancel flow, and tray process were tested.
- A 10-frame synthetic page covered stationary frames, forward scroll, reverse scroll, and forward scroll again.
- Viewport: `360 x 360`; maximum scroll: `280px`; output: exactly `640px` high.
- Every appended pixel matched the source page byte for byte.

## Project Layout

```text
assets/banner.svg        Project banner
.github/workflows/       Automatic Windows build and tagged releases
docs/algorithm.md        Matching and verification details
docs/build.md            Build and release guide
LongShot.cs              Verified Windows application
test.cpp                 Optimized native C++ implementation
LongShot.exe             Local build output / release asset
```

## License

[MIT](LICENSE)

<div align="center">

If LongShot helps you, consider giving the project a star.

</div>
