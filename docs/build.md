# Build and Release

## Requirements

- Windows 10 or 11
- .NET Framework 4.x, included with Windows

No Visual Studio installation or third-party package is required for the verified executable.

## Build `LongShot.exe`

Run from the repository root in PowerShell:

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

& $csc `
  /nologo `
  /target:winexe `
  /platform:anycpu `
  /optimize+ `
  /codepage:65001 `
  /out:LongShot.exe `
  /r:System.dll `
  /r:System.Core.dll `
  /r:System.Drawing.dll `
  /r:System.Windows.Forms.dll `
  LongShot.cs
```

Run the build output:

```powershell
.\LongShot.exe
```

## Native C++ Source

`test.cpp` contains the optimized Win32/GDI+ implementation. Building it requires Visual Studio C++ tools and the Windows SDK.

From a Developer Command Prompt:

```bat
cl /nologo /EHsc /O2 /std:c++17 /utf-8 ^
  /DUNICODE /D_UNICODE ^
  /Fe:LongShot-native.exe ^
  test.cpp user32.lib gdi32.lib gdiplus.lib
```

## GitHub Actions

`.github/workflows/build.yml` builds `LongShot.exe` on pushes and pull requests. Pushing a tag such as `v1.0.0` also creates a release and attaches the executable and SHA-256 checksum.

## Runtime Notes

- Keep LongShot running in the system tray so `Ctrl + Alt + N` remains available.
- If another application owns the hotkey, LongShot reports the conflict.
- Screen capture requires a signed-in, visible Windows desktop.
- Capture errors are written to `LongShot.log` beside the executable.
