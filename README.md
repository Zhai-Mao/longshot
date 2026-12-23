<div align="center">
  <img src="assets/banner.svg" alt="LongShot - 滚动截屏" width="100%">
</div>

<div align="center">

### 快而不缺，拼而不重

一个专为 Windows 打造的高速滚动截屏工具。连续采集、整帧匹配、像素复核，让快速滚动下的长图依然完整、准确、可直接粘贴。

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-0078D4?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![Runtime](https://img.shields.io/badge/Runtime-.NET%20Framework%204.x-512BD4?logo=dotnet&logoColor=white)](docs/build.md)
[![C++](https://img.shields.io/badge/C%2B%2B-Optimized-00599C?logo=cplusplus&logoColor=white)](test_v38_2026_09_15_22_21.cpp)
[![License](https://img.shields.io/badge/License-MIT-22C55E)](LICENSE)
[![PRs](https://img.shields.io/badge/PRs-welcome-FF69B4)](#贡献指南)

[**立即使用**](#-快速开始) · [**核心原理**](#-为什么快速滚动也不会缺片) · [**项目文档**](docs/algorithm.md) · [**参与贡献**](#贡献指南)

</div>

---

## ✨ 为什么是 LongShot

普通滚动截屏最怕两件事：滚得快时**丢片段**，重叠区域判断不准时**重复拼接**。LongShot 把这两个问题当作同一个目标来解决：**只追加真正新露出的像素行，一行不多，一行不少。**

<table>
<tr>
<td width="33%" valign="top">
<h3>⚡ 高频连续采集</h3>
滚动触发后立即进入高帧率采集，不使用会丢帧的固定长度队列。滚动越快，采集越积极。
</td>
<td width="33%" valign="top">
<h3>🧠 全幅位移识别</h3>
不再依赖一小块模板。相邻帧的 48 段 RGB 行签名参与全局位移匹配，支持大位移与反向滚动。
</td>
<td width="33%" valign="top">
<h3>🎯 原始像素复核</h3>
候选位移必须再次通过原始像素 RMS 校验。置信度不足时保持锚点并等待下一帧，拒绝猜测式追加。
</td>
</tr>
<tr>
<td width="33%" valign="top">
<h3>🪟 固定区域也稳定</h3>
固定页头、动态光标和滚动条会被上下文匹配与边缘裁剪自然降权，不干扰主体内容对齐。
</td>
<td width="33%" valign="top">
<h3>↕️ 支持上下滚动</h3>
向下滚动追加新行，向上滚动回退视口位置；来回滚动不会重复写入已有内容。
</td>
<td width="33%" valign="top">
<h3>📋 一键剪贴板</h3>
完成后按 <code>Ctrl + S</code>，长图直接进入系统剪贴板，按 <code>Ctrl + V</code> 即可粘贴。
</td>
</tr>
</table>

## 🚀 快速开始

### 方式一：下载可执行文件

从仓库的 **[Releases](../../releases)** 页面下载 `LongShot.exe`，双击运行。程序会常驻系统托盘。

### 方式二：本地直接运行

如果 `LongShot.exe` 已经在项目目录中，直接双击即可。

> [!NOTE]
> 当前可执行版使用系统自带的 .NET Framework 4.x 编译器构建，不需要安装额外依赖。

### 三步完成长截图

```text
① Ctrl + Alt + N                         ② 拖动鼠标                       ③ 滚动完成后 Ctrl + S
┌────────────────────┐             ┌────────────────────┐             ┌────────────────────┐
│  唤出半透明选区     │  ────────▶  │ 松开后开始连续抓帧 │  ────────▶  │ 完整长图进入剪贴板 │
└────────────────────┘             └────────────────────┘             └────────────────────┘
```

1. 按 `Ctrl + Alt + N` 唤出选区遮罩。
2. 按住鼠标左键拖动，框选需要截取的页面区域。
3. 松开鼠标后滚动页面。
4. 滚动到目标位置，按 `Ctrl + S` 将长图复制到剪贴板。
5. 在任意支持图片粘贴的软件中按 `Ctrl + V`。

## 🧩 核心流程

```mermaid
flowchart LR
    A[滚轮 / WinEvent] --> B[高帧率连续抓帧]
    B --> C[RGB 行签名分析]
    C --> D[全局纵向位移匹配]
    D --> E[原始像素 RMS 复核]
    E -->|置信| F[只追加新露出的底部行]
    E -->|不明确| G[保持锚点帧]
    G --> B
    F --> H[长图画布]
    H --> I[Ctrl+S 写入剪贴板]
```

## 🔬 为什么快速滚动也不会缺片

设上一帧为 `A`、当前帧为 `B`，视口高度为 `H`。如果页面向下滚动了 `d` 像素，那么两帧应满足：

```text
B[y] = A[y + d]      0 ≤ y < H - d
```

也就是说，当前帧底部只有这 `d` 行是长图中尚未存在的：

```text
B[H - d ... H - 1]
```

LongShot 只把这 `d` 行追加到长图末尾。

| 以前常见的做法 | LongShot |
| --- | --- |
| 队列满时丢帧，快滚后帧与帧之间断开 | 滚动期间同步连续抓帧，不丢过渡帧 |
| 从长图底部截一小块模板进行全图搜索 | 先计算相邻完整帧的全局纵向位移 |
| 找不到模板时整帧追加，产生大片重复 | 位移不明确时保持锚点，不做猜测式追加 |
| 仅比较灰度或少量采样点 | RGB 行签名 + 原始像素 RMS 双重验证 |
| 只支持向下滚动 | 跟踪视口位置，支持上下反向滚动 |

更详细的算法推导和阈值设计见 [docs/algorithm.md](docs/algorithm.md)。

## ⌨️ 快捷键

| 快捷键 | 作用 |
| --- | --- |
| `Ctrl + Alt + N` | 唤出全屏选区 |
| `Ctrl + S` | 结束采集并将长图复制到剪贴板 |
| `Esc` | 取消当前选区或截图 |

## 🛠️ 技术栈

- **Win32 API**：全局热键、低级鼠标钩子、WinEvent 监听、窗口区域裁剪
- **GDI / GDI+**：屏幕采集、DIB 长图缓冲、剪贴板图片转换
- **C++17 源码**：保留高性能原生实现，包含行特征匹配、像素复核与线程同步
- **C# / .NET Framework 4.x**：当前已验证的可执行版本，使用系统自带 `csc.exe` 即可构建
- **GitHub Actions**：Windows Runner 自动构建并上传可执行文件

## 📁 项目结构

```text
screen_cap_10/
├── assets/
│   └── banner.svg                  # GitHub 顶部视觉横幅
├── docs/
│   ├── algorithm.md                # 拼接算法与防错策略
│   └── build.md                    # 构建、运行与发布说明
├── .github/workflows/build.yml     # 自动构建 LongShot.exe
├── LongShot.cs                     # 已验证的 Windows 可执行版源码
├── test_v38_2026_09_15_22_21.cpp   # 优化后的原生 C++ 实现
├── CHANGELOG.md                    # 版本更新记录
├── CONTRIBUTING.md                 # 贡献指南
├── LICENSE                         # MIT 许可证
└── README.md
```

## 🧪 已验证

- `LongShot.exe` 可正常编译、启动并保持托盘进程存活。
- `Ctrl + Alt + N` 全局热键成功注册，选区窗口可以打开和取消。
- 使用 10 帧合成网页进行滚动回归测试：包含停留帧、向下滚动、向上回滚和再次向下滚动。
- 测试视口 `360 × 360`，最大滚动 `280px`，输出高度精确为 `640px`。
- 长图新增区域逐字节与源网页一致，`PIXELS_OK = True`。

## 🗺️ Roadmap

- [x] 高速连续抓帧
- [x] 邻帧全局位移匹配
- [x] 原始像素二次校验
- [x] 上下滚动与静止帧处理
- [x] 剪贴板输出
- [ ] PNG 自动保存与导出目录配置
- [ ] 内置缩略预览窗口
- [ ] 开机自启动选项
- [ ] 更多浏览器与 PDF 阅读器的专项回归测试

## ❓ 常见问题

<details>
<summary><b>为什么要一直保持程序运行？</b></summary>

LongShot 需要常驻托盘才能响应全局热键 `Ctrl + Alt + N`。在托盘中双击图标也可以直接唤起选区。
</details>

<details>
<summary><b>为什么框选后没有粘贴到内容？</b></summary>

请确认已经按 `Ctrl + S`，并且滚动区域始终位于框选范围内。如果程序无法抓取屏幕，会在项目目录生成 `LongShot.log` 并给出提示。建议在已登录且保持可见的桌面中运行。
</details>

<details>
<summary><b>滚动速度特别快时还能使用吗？</b></summary>

可以。LongShot 在每次滚轮或窗口滚动事件后进入 300ms 高频采集窗口，抓完一帧立即抓下一帧。只要相邻两帧仍有可验证重叠，就会完整衔接。
</details>

## 🤝 贡献指南

欢迎提交 Issue、测试样本和 Pull Request。提交算法相关修改时，请附带：

1. 能复现问题的页面类型或合成测试数据。
2. 修改前后的累计高度与像素对齐结果。
3. 至少一组快速滚动和反向滚动用例。

详细规范见 [CONTRIBUTING.md](CONTRIBUTING.md)。

## 📄 License

本项目基于 [MIT License](LICENSE) 开源，可自由用于个人和商业项目。

<div align="center">

**如果 LongShot 帮到了你，欢迎点一个 ⭐ Star，让更多需要完整滚动长图的人看到它。**

</div>
