<div align="right">

[日本語](README.md) ｜ [**English**](README.en.md)

</div>

<div align="center">

<img src="images/main-icon_64x64.png" alt="Hyoi" width="96" height="96" />

# Hyoi

**A Windows file shelf for tossing files aside while you drag**

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Avalonia 11](https://img.shields.io/badge/Avalonia-11.3-5C2D91)](https://avaloniaui.net/)
[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white)](#system-requirements)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

</div>

---

## What is Hyoi?

**Hyoi** is a Windows file shelf inspired by the popular macOS utility [Yoink](https://eternalstorms.at/yoink/mac/). The word *yoink* itself is slang for "to grab something quickly" — and the Japanese onomatopoeia *hyoi* (ひょい) carries roughly the same nuance, which is where the name comes from.

There are similar tools on Windows already, but none of them quite matched the look and feel of Yoink, so I decided to build my own.

When you're working on a small monitor and want to move files or folders from Explorer to another location, the usual chore is to open both the source and destination windows side by side and drag between them. Hyoi removes that friction by keeping a shelf docked at the edge of your screen — visible **only while you're dragging** — so you can **toss** files onto it temporarily, then drop them wherever you want, whenever you want.

By acting as a **drag relay point**, Hyoi saves you from juggling windows or hopping back and forth between Explorer tabs.

> Hyoi only stores **references** to the original files. Dropping something on the shelf does not copy the file.

---

## Screenshot

<div align="center">

<img src="images/screen-shot.jpg" alt="Shelf snapped to the left edge" width="420" />

</div>

---

## Highlights

- **Auto-snaps to all four edges** — Dock to the left, right, top, or bottom. Drag the shelf and let go; it snaps to the nearest edge.
- **Auto-shows only while dragging** — Normally hidden off-screen; slides in the moment an OLE drag (file drag) is detected.
- **Robust two-stage detection** — Instead of naive distance/time thresholds, Hyoi uses an invisible hit-test window combined with `IDropTarget` to confirm a *real* file drag. It won't trigger on text selection or scrollbar dragging.
- **File stacking** — Drop multiple files at once and Hyoi bundles them into a single group item. They're sent out together as a single Move/Copy action when you drop them off.
- **References only** — The original files are never copied, so the shelf takes no extra disk space.
- **Persistent layout** — Dock edge, offset, and shelf contents are all saved under `%LOCALAPPDATA%\Hyoi\` and restored on the next launch.
- **Taskbar follow** (when docked at the bottom) — Even with auto-hide taskbars, the shelf slides along with the taskbar as it appears and disappears.
- **Three timing modes** for showing the shelf:
  - **Snap on drag start** (default)
  - **Show only on cursor proximity** — A discreet mode where the shelf only peeks out when your cursor approaches it.
  - **Show at cursor position** (floating) — A Yoink-style mode where the shelf pops up right next to where the drag began.
- **Theme** — Auto / Light / Dark, applied immediately.
- **Tray ⇔ taskbar XOR** — Show the icon in either the tray or the taskbar, your choice.
- **Run at login** (optional)
- **SmartScreen-friendly installer** — The installer build is signed with an EV code-signing certificate so it doesn't get flagged by Microsoft SmartScreen.

---

## System Requirements

- Windows 10 / 11 (x64)
- Self-contained single-file executable with the .NET 10 runtime bundled (available in both installer and ZIP form)

---

## Installation

Grab the installer from [Releases](../../releases).

Or download the installer / ZIP build from the official site:

Official site
[https://hibara.jp/software/hyoi/](https://hibara.jp/software/hyoi/)

---

## Usage

1. Launch Hyoi. The shelf docks at the left edge of your screen, hidden by default.
2. Start dragging something from Explorer — the shelf slides in automatically.
3. Drop the file onto the shelf. Only a reference to the original file is kept.
4. Open another folder or app, then grab the item from the shelf and drop it on your destination.
5. Drag the shelf itself to move it to any edge (110×270 vertical for left/right, 320×120 horizontal for top/bottom — switched automatically).
6. Hide via the **✕** button at the top-right of the shelf, or bring it back from the tray icon.

### Settings

Open via the tray menu → "Preferences…" or from the shelf's own menu.

| Section | Settings |
|---|---|
| General | Run at login / Tray icon and taskbar XOR display |
| Behavior | Show timing (3 modes) / Stack multiple files |
| Appearance | Theme (Auto / Light / Dark) |

All settings are applied **immediately** — no OK/Cancel needed.

---

## Building from Source

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Windows 10 / 11
- Any IDE (recommended: [JetBrains Rider](https://www.jetbrains.com/rider/) — Visual Studio 2022 or later also works)

### Steps

```bash
git clone https://github.com/<your-name>/Hyoi.git
cd Hyoi/Hyoi
dotnet build
dotnet run
```

Or open `Hyoi.slnx` (slnx format) in Rider and press F5.

---

## Architecture Overview

```
Views (MainWindow)
   ↓
ViewModels (MainWindowViewModel)
   ↓
Services (IShellIconService / IDragWatcherService /
          IShelfDockService / IShelfStorageService /
          IAppSettingsService / ITaskbarStateService ...)
   ↓
Models (ShelfItem / DockEdge / AppSettings)
```

Dependencies flow in one direction: **Views → ViewModels → Services → Models**. All Win32 P/Invoke is confined to the Services layer. No DI container is used; wiring is done by hand in `App.axaml.cs`.

For design rationale and trade-offs, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). For deferred features and future expansion ideas, see [docs/ROADMAP.md](docs/ROADMAP.md).

### Tech Stack

- **.NET 10** / **C# 14**
- **Avalonia 11.3** — Cross-platform UI framework (Hyoi is Windows-only because it leans heavily on Windows-specific features)
- **CommunityToolkit.Mvvm** — `ObservableObject` / `RelayCommand`
- **Win32 API** (P/Invoke) — Shell icon retrieval (`IShellItemImageFactory` / `SHGetImageList`), OLE drag detection (`WH_MOUSE_LL` + `IDropTarget`), taskbar state polling (`SHAppBarMessage`)

---

## Project Layout

```
Hyoi/
├── Hyoi/                  # The application (csproj lives here)
│   ├── Assets/            # Embedded resources
│   ├── Models/            # ShelfItem / DockEdge / AppSettings, etc.
│   ├── Services/          # Win32 integration, persistence, dock control
│   ├── ViewModels/
│   ├── Views/             # MainWindow / SettingsWindow / AboutWindow / ConfirmWindow
│   ├── Resources/         # AppResources.resx (.ja.resx)
│   └── Hyoi.csproj
├── docs/
│   ├── ARCHITECTURE.md
│   └── ROADMAP.md
├── images/                # Icon assets
├── CLAUDE.md              # Development guidelines
├── LICENSE
└── README.md              # ← Japanese version
```

---

## Roadmap

Currently considered (see also [docs/ROADMAP.md](docs/ROADMAP.md)):

- Installer (MSIX or Inno Setup)
- Animated GIF help (using `Avalonia.GIF`)
- Accepting text / URL / image drops (currently files and folders only)
- Expanded localization (currently Japanese / English)

---

## License

[MIT License](LICENSE)

Copyright © 2026 HiBARA Software, LLC

---

## Credits

- Inspired by: [Yoink for macOS](https://eternalstorms.at/yoink/mac/) by Matthias Gansrigler
- Author: [M.Hibara](<mailto:m@hibara.jp>) / [HiBARA Software, LLC](https://hibara.jp/)
- Product page: <https://hibara.jp/software/hyoi/>
