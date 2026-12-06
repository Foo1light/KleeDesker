<div align="center">
  <img src="docs/logo.png" alt="可莉桌面盒子 KleeDesker Logo" width="112" height="112" />
  <h1>可莉桌面盒子 · KleeDesker</h1>
  <p>免费、轻量、沉浸的 Windows 开源桌面整理工具（Inspired by Coodesker 1.0）</p>
  <p>
    <img src="https://img.shields.io/badge/.NET-8.0%20WPF-2660C8?style=flat-square" alt=".NET 8 WPF" />
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0EA5E9?style=flat-square" alt="Windows 10/11" />
    <img src="https://img.shields.io/badge/License-MIT-10A576?style=flat-square" alt="MIT License" />
  </p>
</div>

[中文说明](#中文说明) | [English](#english)

---

## 中文说明

**可莉桌面盒子（KleeDesker）** 是一款受 **Coodesker 1.0（酷呆桌面）** 启发的免费、轻量、开源 Windows 桌面整理工具，使用 `.NET 8 (WPF)` + 原生 Win32 / Shell API 开发，零第三方商业依赖、无广告、无联网遥测，采用 **MIT 开源协议**。

### 核心特性

- **无界沉浸式桌面盒子（Immersive Desktop Fences）**
  - 一体化磨砂玻璃质感（支持 Windows 10 圆角裁剪防漏边 + DWM 模糊透明特效），轻量矢量图标，零多余干扰。
  - **静置呼吸与悬停显现**：静置时保持低存在感透明度、自动隐藏标题按钮与滚动条；鼠标悬停时平滑浮现（支持关闭悬停高亮效果）。
  - **4 套沉浸预设 + 随壁纸智能取色**：内置 **极简通透**、**无界禅意**（静置完全隐藏边框与底色，图标直接融入壁纸）、**暗夜琉璃**、**霜白轻雾**，支持读取 Windows 聚焦/本地壁纸一键采样生成和谐配色。
  - **高自由度视觉定制与对齐辅助线**：配备可视化 HSB 取色器与实时桌面效果预览画布，可独立调节顶部栏颜色/透明度、标题对齐（按下方图标区域真实居中 / 居左 / 居右）与显隐/字号、边框粗细（0～4px 无边框到粗边框）/颜色/透明度、圆角、图标间距与内边距，支持单盒覆盖、一键「应用到全部盒子」与「统一盒子尺寸」；拖动或缩放盒子时自动显示对齐辅助线、14px 等距标记与同宽/同高尺寸吸附提示。
- **壁纸优先自动排版（Wallpaper-First Layout）**
  - 一键整理桌面时，按优先级规则（快捷方式、文件夹、文档、图片影音、压缩包/安装包、通配符）将紧凑盒子停靠在屏幕左右两侧，将壁纸中央主视觉区域完整留白。
- **文件夹映射 / 传送门（Folder Portal）**
  - 将任意本地文件夹（如 `Downloads`、`Projects`）直接映射到桌面盒子中，支持盒子内进入子目录与返回上级，并通过 `FileSystemWatcher` 实时同步。
- **双击桌面隐藏/显示全部图标**
  - 全局低级鼠标钩子（`WH_MOUSE_LL`）仅在双击桌面空白处时平滑淡入淡出隐藏/显示全部盒子；支持隐藏 Windows 原生桌面图标并在软件退出时自动恢复。
- **完整拖拽、右键菜单与快捷搜索**
  - 支持跨盒拖拽、盒内排序、拖入/拖出到资源管理器；右键菜单支持打开、管理员运行、定位文件、重命名、复制路径、移入回收站、系统属性；`Alt+Space` 一键呼出全局快捷搜索。
- **布局快照备份与便携模式**
  - 支持导出/导入 `.json` 布局与规则快照；在程序同级目录放置 `portable.txt` 即可启用便携模式（自动兼容读取 `KleeDesker.config.json` 与历史 `OpenDesker.config.json`）。

### 构建与运行

环境要求：[.NET 8.0 SDK (Windows)](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
# 构建解决方案
dotnet build OpenDesker.sln -c Release

# 运行核心逻辑单元测试
dotnet run --project tests/OpenDesker.Tests/OpenDesker.Tests.csproj -c Release

# 发布便携版（输出 KleeDesker.exe）
dotnet publish src/OpenDesker/OpenDesker.csproj -c Release -o publish/KleeDesker
```

### 默认快捷键

- `Alt + Space`：打开 / 关闭快捷搜索
- `Ctrl + Alt + H`：隐藏 / 显示全部桌面盒子
- 双击桌面空白处：隐藏 / 显示全部桌面盒子

---

## English

**KleeDesker (可莉桌面盒子)** is a free, lightweight, open-source Windows desktop organizer inspired by **Coodesker 1.0**, built with `.NET 8 (WPF)` and native Win32 / Shell APIs under the **MIT License** — zero ads, zero telemetry, zero third-party commercial dependencies.

### Features

- **Immersive Desktop Fences**: Frosted glass boxes with Windows 10 rounded blur-region clipping, 4 curated presets (*Seamless Glass*, *Borderless Zen*, *Obsidian Acrylic*, *Frosted Mist*), one-click *Match Wallpaper* palette sampling (including Windows Spotlight / `TranscodedWallpaper`), visual HSB color picker, embedded live preview studio, customizable top-bar color/opacity, border width (`0–4px`), title font size/visibility/icon-area centering, visual drag/resize alignment guides with equal-size snapping, and batch "Apply to All".
- **Wallpaper-First Auto-Layout**: Docks compact boxes cleanly along left/right screen edges while keeping your wallpaper's centerpiece open.
- **Folder Portals**: Mirror any local folder onto your desktop with subfolder navigation and live `FileSystemWatcher` sync.
- **Double-Click Desktop to Hide/Show**: Detects double-clicks on empty desktop space (`WH_MOUSE_LL`), plus native desktop icon hiding with automatic restore on exit.
- **Quick Search (`Alt+Space`) & Portable Mode**: Instant keyboard launcher and portable JSON config support (`portable.txt`).

### Build & Test

Requires [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows:

```powershell
dotnet build OpenDesker.sln -c Release
dotnet run --project tests/OpenDesker.Tests/OpenDesker.Tests.csproj -c Release
dotnet publish src/OpenDesker/OpenDesker.csproj -c Release -o publish/KleeDesker
```

### License

[MIT License](LICENSE)
