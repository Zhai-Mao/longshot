# 构建与发布

## 环境要求

- Windows 10 / 11
- .NET Framework 4.x（Windows 自带）
- 无需安装 Visual Studio 或额外运行时

## 构建可执行版

`LongShot.cs` 可以直接使用 Windows 自带的 C# 编译器构建。

在项目根目录打开 PowerShell：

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

构建成功后直接运行：

```powershell
.\LongShot.exe
```

## 原生 C++ 源码

`test_v38_2026_09_15_22_21.cpp` 保留了优化的 Win32/GDI+ 原生实现。它使用标准 Win32 窗口、GDI+、`std::thread` 和 `std::atomic`。

在安装了 Visual Studio C++ 工具链和 Windows SDK 的开发机中，可在 Developer Command Prompt 内参考以下命令构建：

```bat
cl /nologo /EHsc /O2 /std:c++17 /utf-8 ^
  /DUNICODE /D_UNICODE ^
  /Fe:LongShot-native.exe ^
  test_v38_2026_09_15_22_21.cpp ^
  user32.lib gdi32.lib gdiplus.lib
```

> 当前仓库的自动构建与验证针对 `LongShot.cs` / `LongShot.exe`。原生 C++ 版本需要本机具备 C++ 编译器。

## GitHub Actions

仓库内置 [`.github/workflows/build.yml`](../.github/workflows/build.yml)，会在以下情况自动构建：

- 推送到任意分支
- 提交 Pull Request
- 手动触发 `workflow_dispatch`
- 推送 `v*` 标签时创建 GitHub Release 并附带 `LongShot.exe`

## 创建 Release

1. 在 GitHub 仓库页面进入 **Releases**。
2. 点击 **Draft a new release**。
3. 创建标签，例如 `v1.0.0`。
4. 发布后，Actions 中的 tag 工作流会自动附加 `LongShot.exe`。
5. 也可以在本地构建后手动上传 `LongShot.exe`。

## 运行注意

- 程序需要保持托盘进程运行，才能响应 `Ctrl + Alt + N`。
- 如果热键被其他软件占用，启动时会给出提示。
- 截图应在已登录且保持可见的 Windows 桌面中进行。
- 屏幕捕获失败时，程序目录会生成 `LongShot.log` 便于排查。
