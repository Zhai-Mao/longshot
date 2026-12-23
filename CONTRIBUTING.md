# Contributing

Issues and pull requests are welcome.

## Reporting Bugs

Include the Windows version, display scaling, scroll direction, page type, and whether the problem is a gap, duplicate, shift, or crash.

## Algorithm Changes

Changes to matching or verification should be tested with:

- stationary frames
- small 1–2 px scrolling
- fast scrolling
- reverse scrolling
- fixed headers or footers
- cursors and small animations
- repeated lists or tables

Include before/after output height and pixel-alignment results in the pull request.

## Build Check

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 `
  /out:LongShot.exe /r:System.dll /r:System.Core.dll `
  /r:System.Drawing.dll /r:System.Windows.Forms.dll LongShot.cs
```

Keep `LongShot.cs` compatible with C# 5 and .NET Framework 4.x. Do not add third-party dependencies.
