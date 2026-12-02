<div align="center">

# ☁️ Cloudlet

**An airy, luminous, zero-conflict Dynamic Island companion for Windows 10 & 11**

[简体中文](./README.md) · [English](./README_EN.md)

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-0078D6?style=flat-square&logo=windows)](https://github.com/RaidenMeiDes/Cloudlet)
[![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com)
[![UI](https://img.shields.io/badge/UI-React%20%2B%20Framer%20Motion-38BDF8?style=flat-square&logo=react)](https://react.dev)
[![Release](https://img.shields.io/github/v/release/RaidenMeiDes/Cloudlet?style=flat-square&color=6366F1)](https://github.com/RaidenMeiDes/Cloudlet/releases)
[![License](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](./LICENSE)

*Built for desktop enthusiasts: bright frosted glass aesthetics, fluid spring physics, and **100% zero conflict** with **Start11**, **Wallpaper Engine**, and game anti-cheat.*

<br />

<img src="./docs/screenshots/hero-showcase.png" alt="Cloudlet Hero & Themes Showcase" width="100%" />

</div>

---

## ✨ Highlights

- **Zero-Conflict Ecosystem**: Never hooks Taskbar or Start Menu (100% compatible with **Start11 / TranslucentTB**), never hijacks the `WorkerW` wallpaper layer (100% compatible with **Wallpaper Engine / Lively**), and peacefully coexists with native Windows OSDs.
- **OS-Level Click-Through & Free Positioning**: Dynamically clips the overlay HWND via DPI-aware Win32 `SetWindowRgn` so every pixel outside the compact pill passes clicks natively to apps behind it; drag the pill or expanded header bar at 120fps to park Cloudlet anywhere on screen with magnetic center snap and edge-safe expansion.
- **Anti-Cheat Safe by Default**: Runs without admin privileges or kernel drivers. Uses Win32 `GetSystemTimes` + user-mode NVIDIA `nvml.dll` for telemetry, with an optional opt-in Admin High-Precision Sensor mode for CPU package temperatures.
- **5 Bright & Translucent Themes**: **Pearl (Cloud White)**, **Fluent Ice Glass**, **Aurora Mist**, **System Adaptive**, and **Obsidian OLED**, plus a clean bright Settings Studio.

---

## 🧩 Core Modules

1. **Media & Real-Time Audio Spectrum**: Windows SMTC integration (Spotify, Apple Music, browsers, local players) with **multi-session switcher**, album accent glow, scrubbable seek bar, and 20-band WASAPI Loopback FFT visualizer (auto-sleeps after 10s of silence).
2. **System Event Dynamic HUD**: Volume/Mute (auto-rebinds on audio output switch), Brightness, Bluetooth device connect & battery, CapsLock/NumLock, CJK/EN IME toggle, and Power/Low-battery notifications.
3. **Hardware Telemetry**: Pastel-glass CPU, GPU (user-mode NVML temp & load), RAM, and real-time Up/Down network throughput with adaptive polling cadence.
4. **Smart Hybrid File Shelf**: Local files stored as zero-copy path references with native Windows Shell thumbnails; clipboard screenshots/text snippets cached cleanly in temp storage; **1-click paste from clipboard** and **single or batch native OLE drag-out** into any Windows app.
5. **Productivity Tools**: Pomodoro/Countdown timer (with compact badge & quick stop), Clipboard History drawer (last 30 text/image items, search, pin, privacy pause), and Quick Notes/Todo. Every module can be toggled independently.

<div align="center">
  <img src="./docs/screenshots/modules-grid.png" alt="Cloudlet Core Modules Showcase" width="100%" />
  <br />
  <sub>Hardware Telemetry · Smart File Shelf · Productivity Tools · Dynamic System HUDs</sub>
</div>

### 🎨 Bright Fluent Settings Studio

<div align="center">
  <img src="./docs/screenshots/settings-studio.png" alt="Cloudlet Settings Studio" width="92%" />
  <br />
  <sub>5 live themes (Pearl / Fluent Ice Glass / Aurora Mist / System Adaptive / Obsidian OLED)</sub>
</div>

---

## 🚀 Installation & Build from Source

### Pre-built Packages
Download from [GitHub Releases](https://github.com/RaidenMeiDes/Cloudlet/releases):
- `Cloudlet-win-x64-portable.zip` (compact, requires [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0))
- `Cloudlet-win-x64-standalone.zip` (self-contained, extract and run `Cloudlet.exe`)

### Build from Source
Prerequisites: Node.js 20+, `pnpm`, and .NET 8 SDK on Windows x64.

```powershell
git clone https://github.com/RaidenMeiDes/Cloudlet.git
cd Cloudlet

# Build UI + publish portable Cloudlet.exe to dist/Cloudlet
./build.ps1

# Or publish self-contained build (no .NET runtime required)
./build.ps1 -SelfContained
```

---

## 🔒 Privacy & License

All configuration, notes, and shelf index files stay strictly local under `%AppData%\Cloudlet\`, with temporary caches under `%LocalAppData%\Cloudlet\`. Clipboard history stays in session memory only (respecting Windows password-manager exclusion formats, with temporary image caches cleared on exit). Zero telemetry, zero cloud tracking.

Licensed under the [MIT License](./LICENSE).
