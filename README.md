<div align="center">

# ☁️ Cloudlet（云檐）

**轻盈如云、栖于屏檐的 Windows 10/11 顶部灵动伴侣**

[简体中文](./README.md) · [English](./README_EN.md)

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-0078D6?style=flat-square&logo=windows)](https://github.com/RaidenMeiDes/Cloudlet)
[![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com)
[![UI](https://img.shields.io/badge/UI-React%20%2B%20Framer%20Motion-38BDF8?style=flat-square&logo=react)](https://react.dev)
[![Release](https://img.shields.io/github/v/release/RaidenMeiDes/Cloudlet?style=flat-square&color=6366F1)](https://github.com/RaidenMeiDes/Cloudlet/releases)
[![License](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](./LICENSE)

*为桌面美化爱好者打造：明亮通透的玻璃质感、丝滑弹簧形变，与 **Start11**、**Wallpaper Engine** 及游戏反作弊 **100% 零冲突**。*

<br />

<img src="./docs/screenshots/hero-showcase.png" alt="Cloudlet 主视觉与多主题展示" width="100%" />

</div>

---

## ✨ 为什么选择 Cloudlet？

许多桌面美化工具会深度 Hook `explorer.exe` 或接管壁纸渲染层，容易与已有美化工具冲突，或在玩游戏时触发反作弊告警。**Cloudlet（云檐）** 从架构之初就坚持克制与纯净：

- **零冲突桌面生态**：不碰任务栏和开始菜单（与 **Start11 / TranslucentTB** 零冲突），不接管 `WorkerW` 壁纸层（与 **Wallpaper Engine / Lively** 零冲突），不劫持原生系统弹窗。
- **真正内核级点击穿透**：基于 Win32 `SetWindowRgn` 动态紧贴胶囊边界裁剪，未展开时下方浏览器标签页和窗口 **100% 原生可点**，全屏游戏/视频自动隐藏。
- **反作弊安全优先**：默认普通用户权限运行，采用 Win32 `GetSystemTimes` 与用户态 NVIDIA `nvml.dll` 读取 CPU/内存/网速/显卡温度，**零内核驱动、零 UAC 弹窗**；设置中可选手动开启管理员高精度传感器。
- **明亮通透的高颜值 UI**：内置 **晨光云白 (Pearl)**、**Fluent 冰晶**、**极光柔雾 (Aurora)**、**系统自适应** 与 **深邃夜曜 (OLED)** 5 套主题，告别沉闷纯黑。

---

## 🧩 五大核心模块

| 模块 | 核心能力 |
| :--- | :--- |
| **🎵 媒体控制与实时音频频谱** | 接入 Windows SMTC（兼容网易云音乐、QQ音乐、Spotify、Edge/Chrome B站/YouTube、PotPlayer 等）；支持**多媒体源一键切换**、专辑取色微光、20 段 WASAPI Loopback 实时对数频谱（静音 10s 自动休眠）、防回弹拖拽进度条 |
| **🔔 系统事件动态 HUD** | 音量/静音、屏幕亮度、蓝牙设备连接与电量、CapsLock/NumLock、简繁中/日/韩/英输入法切换、电源插拔与低电量提醒（插拔音频设备自动重绑） |
| **📊 硬件性能监控** | CPU / GPU（含 NVIDIA 用户态温度）/ 内存淡彩玻璃卡片 + 实时上下行网速；按展开/收起状态自适应降频采样；可选管理员高精度模式读取 CPU 封装温度 |
| **📁 智能混合文件暂存架** | 拖入本地文件仅存路径引用与高清 Shell 缩略图不占磁盘；支持**一键粘贴剪贴板截图/文本/文件**；支持单卡片拖出与勾选**多文件批量原生拖出**至微信、资源管理器、浏览器 |
| **⏱️ 效率小工具** | **番茄钟 / 倒计时**（紧凑态联动、面板一键停止、右键快捷停止）、**剪贴板历史抽屉**（最近 30 条文字/截图、搜索、置顶、隐私暂停）、**快捷便签待办**；所有模块均可在设置中独立开关 |

<div align="center">
  <img src="./docs/screenshots/modules-grid.png" alt="Cloudlet 硬件监控、文件暂存架、效率工具与系统 HUD 展示" width="100%" />
  <br />
  <sub>硬件性能监控 · 智能文件暂存架 · 效率小工具 · 多主题系统事件 HUD</sub>
</div>

### 🎨 明亮通透的独立设置中心

<div align="center">
  <img src="./docs/screenshots/settings-studio.png" alt="Cloudlet 明亮设置中心与 5 套主题预设" width="92%" />
  <br />
  <sub>内置 5 套主题预设（晨光云白 / Fluent 冰晶 / 极光柔雾 / 系统自适应 / 深邃夜曜），所见即所得实时生效</sub>
</div>

---

## 🖱️ 快捷交互一览

| 操作 | 效果 |
| :--- | :--- |
| 鼠标悬停顶部胶囊（默认 `200ms`） | 防误触丝滑弹性展开（可在设置改为纯点击） |
| 按住胶囊或展开顶栏 **自由拖动** | 120fps 拖动到屏幕任意位置（自动磁吸居中、防边缘裁切，右键菜单或设置可一键「回居中」） |
| 胶囊上 **滚动滚轮** | 直接平滑调节系统音量 |
| 胶囊上 **鼠标中键点击** | 直接播放 / 暂停当前媒体 |
| 胶囊上 **鼠标右键点击** | 原地弹出轻量快捷条（停番茄钟 / 静音 / 粘贴暂存 / 切主题 / 设置） |
| 展开面板右上角 **图钉按钮** | 固定展开状态，移出鼠标不自动收起 |
| 拖拽文件至胶囊 | 自动展开并收入暂存架，按住卡片或「拖出全部」原生拖出到其他软件 |
| 全局热键（默认 `Alt + Space`） | 随时展开 / 收起云檐（支持在设置自定义） |

---

## 🖥️ 兼容性矩阵

| 环境 / 软件 | 支持状态 | 说明 |
| :--- | :---: | :--- |
| **Windows 11 (22H2 / 23H2 / 24H2)** | ✅ 完整支持 | 支持无边框圆角透明 DWM 与混合 DPI 多屏 |
| **Windows 10 (19041 / 2004+)** | ✅ 完整支持 | 自动跳过 Win11 专属 DWM 属性；若缺 WebView2 运行时会自动弹出微软官方安装引导 |
| **Start11 / TranslucentTB** | ✅ 零冲突 | 完全不触碰任务栏与开始菜单 |
| **Wallpaper Engine / Lively** | ✅ 零冲突 | 不修改 `WorkerW` 壁纸渲染层，不影响 `Win+D` |
| **全屏游戏 & 反作弊 (Vanguard / EAC / ACE)** | ✅ 安全兼容 | 全屏独占自动隐藏穿透；默认无内核驱动、无管理员提权 |
| **NVIDIA / AMD / Intel 显卡** | ✅ 支持 | NVIDIA 无需管理员即可读取温度与占用；AMD/Intel 兼容基础识别（高精度模式支持全平台） |

---

## 📦 安装与使用

### 方式一：直接下载便携版（推荐）
1. 前往 [Releases](https://github.com/RaidenMeiDes/Cloudlet/releases) 页面下载最新版本压缩包：
   - **`Cloudlet-win-x64-portable.zip`**（轻巧版，需本机已装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)）
   - **`Cloudlet-win-x64-standalone.zip`**（独立完整版，解压即用无需安装 .NET）
2. 解压至任意目录，双击运行 `Cloudlet.exe` 即可驻留屏幕顶部。

### 方式二：从源码构建

**环境要求**：Node.js 20+、`pnpm`、.NET 8 SDK（Windows x64）。

```powershell
# 克隆仓库
git clone https://github.com/RaidenMeiDes/Cloudlet.git
cd Cloudlet

# 一键构建前端与发布便携版 (输出至 dist/Cloudlet)
./build.ps1

# 或构建无需 .NET 运行时的独立版本
./build.ps1 -SelfContained
```

手动分步开发：
```powershell
# 1. 构建前端界面 (输出至 src/AuraIsland.Host/wwwroot)
cd src/AuraIsland.UI
pnpm install
pnpm build

# 2. 编译并运行宿主程序
cd ../..
dotnet run --project src/AuraIsland.Host/AuraIsland.Host.csproj
```

---

## 🏗️ 技术架构

```mermaid
flowchart LR
    UI["React 18 + Tailwind v4 + Framer Motion\n(Edge WebView2 硬件加速)"]
    IPC["双向 JSON / CoreWebView2File IPC"]
    HOST[".NET 8 WPF 宿主\nSetWindowRgn 裁剪 · 多屏 DPI · DisplaySettingsChanged"]
    SYS["Windows 原生 API\nWinRT SMTC · WASAPI FFT · GetSystemTimes · NVML · OLE DoDragDrop"]

    UI <--> IPC <--> HOST <--> SYS
```

- **数据与隐私**：配置、便签与文件暂存架索引仅保存在本地 `%AppData%\Cloudlet\`，临时缓存位于 `%LocalAppData%\Cloudlet\`；剪贴板历史仅驻留当前会话内存（图片临时缓存退出自动清理，并自动识别 Windows 密码管理器防采集标记），**零遥测、零联网上传**。

---

## 🤝 参与贡献与开源协议

欢迎提交 [Bug 反馈](https://github.com/RaidenMeiDes/Cloudlet/issues/new?template=bug_report.md)、[功能建议](https://github.com/RaidenMeiDes/Cloudlet/issues/new?template=feature_request.md) 或 Pull Request！  
本项目基于 [MIT License](./LICENSE) 开源。
