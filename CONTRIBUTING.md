# 参与贡献

感谢你愿意改进 LongShot！

## 提交 Issue

报告拼接问题时，请尽量包含：

1. Windows 版本、显示器缩放比例和程序版本。
2. 滚动方向、滚动速度和大致页面高度。
3. 问题属于缺片段、重复片段、错位还是程序异常。
4. 可公开的页面类型，例如网页、PDF、聊天记录或长列表。
5. 如条件允许，请提供脱敏后的测试截图或合成数据。

## 提交 Pull Request

请保持修改范围清晰，并在描述中说明：

- 问题现象与复现方法。
- 修改后的行为与实现思路。
- 已执行的测试和结果。
- 是否影响原有剪贴板格式、快捷键或线程生命周期。

## 算法修改要求

涉及位移检测、锚点选择、阈值或像素校验的修改，至少需要覆盖：

- 静止帧
- 1～2px 小幅滚动
- 高速大位移滚动
- 向下滚动后反向回滚
- 固定页头或固定底栏
- 含动态光标或小面积动画的页面
- 重复列表或等距表格

## 代码风格

- 保持 C# 5 / .NET Framework 4.x 兼容，不引入额外 NuGet 依赖。
- Win32 P/Invoke 需要明确写出 `SetLastError`、委托签名和结构布局。
- 线程退出必须先停止标志、卸载钩子，再 `Join` 工作线程。
- 修改长图时必须保持预览、剪贴板和资源释放之间的同步关系。

## 本地检查

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 `
  /out:LongShot.exe /r:System.dll /r:System.Core.dll `
  /r:System.Drawing.dll /r:System.Windows.Forms.dll LongShot.cs
```

提交前请确认：

- 构建退出码为 0。
- 程序可启动并注册 `Ctrl + Alt + N`。
- 选区可以创建、取消和保存。
- 快速滚动测试没有缺片或多拼。
