<div align="center">

  <img src="Assets/bibi-player.ico" width="88" height="88" alt="BIBI-player Logo" />

  <h1>BIBI-player</h1>

  <p>
    <strong>A sleek, frameless translucent desktop music player for Windows built with .NET 11 WPF.</strong><br />
    Multi-output simultaneous audio, real-time FFT equalizer timeline, Bluetooth headset battery tracking, and GitHub Releases auto-updates.
  </p>

  <p>
    <img src="https://img.shields.io/badge/.NET-11.0--windows-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 11" />
    <img src="https://img.shields.io/badge/WPF-Windows%2010%2F11-0078D4?style=for-the-badge&logo=windows&logoColor=white" alt="WPF Windows" />
    <img src="https://img.shields.io/badge/Audio-NAudio%202.3.0-2D7DF6?style=for-the-badge" alt="NAudio" />
    <img src="https://img.shields.io/badge/Theme-Dark%20%26%20Light%20Glass-7C5CE6?style=for-the-badge" alt="Dual Glass Theme" />
    <img src="https://img.shields.io/badge/License-MIT-22C55E?style=for-the-badge" alt="MIT License" />
  </p>

  <p>
    <img src="https://github.com/White-Wolf-dv/White-Wolf-dv/blob/main/Gif/101.gif?raw=true" width="500" alt="Divider" />
  </p>

</div>

---

## 🚀 Overview

**BIBI-player** is a lightweight, floating desktop music player widget engineered for Windows in **`.NET 11 WPF`**. Designed with translucent frosted glass aesthetics, a subtle grain texture, and a violet-to-blue gradient frame, it stays effortlessly accessible on your desktop or tucked away inside the System Tray with a customizable global shortcut (`Alt + M`).

This project and repository are named **BIBI** in honor of Prime Minister **Benjamin Netanyahu**. Under the hood, it prioritizes low idle overhead (`0 ms` idle CPU wakeups when paused or hidden), native multi-device WASAPI audio routing, real-time spectrum analysis, and clean MVVM architecture powered by `CommunityToolkit.Mvvm`.

---

## ✨ Key Features

### 🎵 Playback & Equalizer Timeline
- **Live FFT Equalizer Timeline:** Replaces the classic seek bar with 30 logarithmically spaced vertical bars (`~47 Hz` to `~14 kHz`) driven by a real-time 1024-point Hann-windowed FFT (`NAudio.Dsp.FastFourierTransform`) on pre-gain audio.
- **Dual-Role Interactive Bar:** Played bars fill with the active theme accent while unplayed bars stay muted; click or drag anywhere across the bars to seek instantaneously.
- **GPU-Friendly Rendering:** Animates via `ScaleTransform.ScaleY` capped at ~60fps via `CompositionTarget.Rendering`, automatically stopping when paused, minimized, hidden, or viewing Playlist/Settings.
- **Embedded Album Art & Formats:** Reads ID3 tags, artist/title metadata, duration, and cover art via `TagLibSharp` (cached atomically on disk) for `.mp3`, `.wav`, `.flac`, `.m4a`, `.aac`, `.wma`, `.aiff`, and `.aif`.
- **Repeat Modes:** Cycle cleanly between `Off`, `All`, and `One` with visual accent indicators.

### 🔊 Multi-Output Audio & Volume
- **Simultaneous Multi-Device Output:** Check multiple Windows render endpoints in the Audio Outputs popup to stream the same track synchronously to headsets, speakers, virtual cables, or HDMI displays at the same time via `NAudio` `WasapiOut`.
- **Live Hot-Plug & Fault Recovery:** Add or remove output devices without interrupting playback; disconnected devices are dropped gracefully and removed from active selection.
- **Click-Free Volume Control:** Floating vertical pill slider with drag and `MouseWheel` support, speaker icon mute toggle, and smooth per-sample linear volume ramping with soft clipping protection.

### 🔋 Bluetooth Battery & Desktop UX
- **Connected Bluetooth Battery Tracking:** Reads real-time charge levels directly from Windows `SetupAPI` (`DEVPKEY_Bluetooth_Battery` across `BTHENUM`, `BTHHFENUM`, and `BTHLEDEVICE`), prioritizing the active audio output headset and displaying an inline percentage badge plus a dedicated `Bluetooth Battery` popup.
- **Dual Glass Themes:** Switch live between **Dark Glass** and **Light Glass** themes via Settings, with theme-matched `ContextMenu`, popups, scrollbars, and `ToolTip` styling.
- **Top Pill Quick Menu:** Right-click the `BIBI-player` header pill to toggle **`Always on top`**, **`Minimize`** to the taskbar, or **`Exit`** cleanly.
- **Global Hotkey & System Tray:** Press `Alt + M` (rebindable in Settings) to show, restore, or hide the player in the System Tray; closing with `Alt + F4` safely hides to tray without losing playback.
- **Drag & Drop Playlist:** Drop individual audio files or entire folders anywhere onto the player window, or right-click `+` inside Playlist to add folders or clear the queue.

### 🔄 Auto-Updater
- **GitHub Releases Integration:** Automatically checks `White-Wolf-dv/BIBI` releases in the background (deferred 5s after startup for fast launch), streams downloads with dual-contrast progress (`XXMB/YYMB`), verifies `SHA-256` when provided by GitHub's asset digest, handles `.zip`/`.exe`/`.msi` assets cleanly, and cleans up `.part` temporary files on cancel/error.
- **UI Preview Mode:** Test the `New Update` dialog appearance and download animation anytime via **Settings -> Preview UI**.

<div align="center">
  <img src="https://github.com/White-Wolf-dv/White-Wolf-dv/blob/main/Gif/136.gif?raw=true" width="500" alt="Divider" />
</div>

---

## 📸 Screenshots

> _Note: Place captured screenshots in the `doc/` directory to populate the preview grid below._

<div align="center">
  <table>
    <tr>
      <td align="center">
        <img src="doc/player-dark.png" width="280" alt="Main Player (Dark Glass)" /><br />
        <sub><strong>Player & Live Equalizer Timeline (Dark)</strong></sub>
      </td>
      <td align="center">
        <img src="doc/player-light.png" width="280" alt="Main Player (Light Glass)" /><br />
        <sub><strong>Player & Controls (Light Glass)</strong></sub>
      </td>
    </tr>
    <tr>
      <td align="center">
        <img src="doc/outputs-volume.png" width="280" alt="Multi-Output & Volume Popups" /><br />
        <sub><strong>Multi-Output Selector & Volume Slider</strong></sub>
      </td>
      <td align="center">
        <img src="doc/playlist-settings.png" width="280" alt="Playlist & Settings Views" /><br />
        <sub><strong>Playlist, Settings & Update Dialog</strong></sub>
      </td>
    </tr>
  </table>
</div>

---

## 📦 Requirements & Installation

| Requirement | Details |
| :--- | :--- |
| **Operating System** | Windows 10 (1809+) or Windows 11 (x64) |
| **Runtime (Framework-Dependent)** | `.NET 11 Desktop Runtime` (not required if using a self-contained build) |
| **Audio Backend** | Windows WASAPI (built-in) |
| **Bluetooth Battery (Optional)** | Bluetooth headset/device reporting `DEVPKEY_Bluetooth_Battery` via Windows HFP/LE |

### Installation Steps
1. Open the [**Releases**](https://github.com/White-Wolf-dv/BIBI/releases) page on GitHub.
2. Download the latest `BIBI-player-Setup-<version>-win-x64.exe` installer.
3. Run the installer (installs per-user by default with no UAC prompt, keeping in-app auto-updates seamless).
4. Optionally enable **Desktop shortcut** and **Run automatically when Windows starts**.
5. Launch **BIBI-player** from the Start Menu or Desktop.

---

## 🎮 Quick Usage

1. **Add Music:** Drag and drop audio files or folders onto the player window, or open **Playlist** (2nd bottom icon) and click **`+`** (right-click **`+`** to add a folder or clear the playlist).
2. **Play & Seek:** Use the center Play/Pause button or click any track in Playlist; click or drag directly on the equalizer waveform bars to seek.
3. **Route Audio to Multiple Devices:** Click the **Speaker Cabinet** icon (3rd bottom icon) and check one or more active output devices simultaneously.
4. **Adjust Volume:** Click the **Speaker** icon (4th bottom icon) to drag the blue vertical slider, scroll with the mouse wheel, or click the popup speaker icon to mute.
5. **Check Bluetooth Battery:** View the live percentage beside the bottom-right battery icon, or click it to open the full connected Bluetooth battery list.
6. **Window Controls:** Right-click the top **`BIBI-player`** pill for **`Always on top`**, **`Minimize`**, or **`Exit`**. Press **`Alt + M`** anytime to show/hide from the System Tray.

---

## ⚙️ Configuration & Controls

All user settings, playlists, and cached cover art are persisted automatically under `%LocalAppData%\BIBI-player\`.

| Setting / Control | Default | Location / Behavior |
| :--- | :--- | :--- |
| **`Shortcut`** | `Alt + M` | Click the blue keycap chips in **Settings** to record a new global hotkey (`Esc` cancels) |
| **`Theme Mode`** | `Dark` (`false`) | Live toggle between frosted Dark Glass and Light Glass themes |
| **`Auto update`** | `On` (`true`) | Defers startup check by 5s against GitHub Releases |
| **Update Repository** | `White-Wolf-dv/BIBI` | Editable `owner/repo` field in Settings; falls back to default if cleared |
| **`Always on top`** | `On` (`true`) | Toggle from the top `BIBI-player` pill right-click menu |
| **Repeat Mode** | `Off` | Cycles `Off` -> `All` -> `One` via the small loop button above Previous |
| **Volume / Mute** | `75%` / Unmuted | Debounced write (`450ms`) to `settings.json` during drags |
| **Window Position** | Top-left `(32, 32)` | Saved on drag/hide/exit and clamped across multi-monitor `VirtualScreen` bounds |
| **Data Files** | — | `settings.json`, `playlist.json`, `covers\`, and temporary `updates\` |

---

## 🛠️ Technical Specs

| Component | Specification |
| :--- | :--- |
| **Framework & UI** | `.NET 11` (`net11.0-windows`), WPF, `PerMonitorV2` DPI awareness, `AllowDrop` frameless shell |
| **Packages** | `NAudio 2.3.0`, `CommunityToolkit.Mvvm 8.4.2`, `TagLibSharp 2.3.0` |
| **Internal Audio Format** | `48000 Hz`, `2 channels (Stereo)`, `32-bit IEEE Float` (`WdlResamplingSampleProvider` + downmix/upmix) |
| **Multi-Output Engine** | Dedicated `BIBI-AudioPump` thread fanning PCM chunks (`960 frames / 20 ms`) to `BufferedWaveProvider` (`600 ms`) + shared `WasapiOut` (`140 ms` latency) |
| **EOF Drain Protection** | Tracks `_eofReached` and waits until active output buffers drain before firing `TrackEnded` |
| **FFT Equalizer** | `1024`-point Hann-windowed FFT, `30` logarithmic bands (`47 Hz` – `14 kHz`), pre-gain analysis, gated by `SpectrumEnabled` |
| **Bluetooth Battery** | Win32 `SetupAPI` targeting `BTHENUM`, `BTHHFENUM`, and `BTHLEDEVICE` (`DEVPKEY_Bluetooth_Battery`, `BYTE`/`UINT32`, deduplicated by `ContainerId`) |
| **Single Instance** | Named mutex `Local\BIBI-player-SingleInstance` (matched in installer `AppMutex`) |
| **Idle Performance** | `0 ms` idle CPU over 3s (both visible and hidden in System Tray); idle timers and FFT pause automatically |

---

## 📂 Project Structure

```text
BIBI/
├── .gitignore                        # Excludes bin/, obj/, publish/, installer outputs, and IDE files
├── app.manifest                      # Windows application manifest (asInvoker, Win10/11 compatibility)
├── App.xaml                          # Application resources, Dark/Light theme merging, explicit shutdown
├── App.xaml.cs                       # Startup lifecycle, single-instance mutex, tray/hotkey/update wiring
├── BIBIPlayer.csproj                 # .NET 11 WPF project config, icons, and NuGet dependencies
├── MainWindow.xaml                   # Player, Equalizer Timeline, Playlist, Settings, Popups, ContextMenu
├── MainWindow.xaml.cs                # Equalizer animation loop, seek/volume drag, hotkey recording, drag-drop
├── Assets/
│   └── bibi-player.ico               # Multi-size rounded gradient application & tray icon
├── Models/
│   ├── AppSettings.cs                # Persisted user settings schema
│   ├── AudioDeviceItem.cs            # Observable audio render endpoint model
│   ├── BatteryDeviceItem.cs          # Bluetooth/system battery popup item with frozen accent brushes
│   ├── PlaybackState.cs              # RepeatMode and ActiveView enums
│   ├── PlaylistItem.cs               # Observable track metadata model
│   └── UpdateInfo.cs                 # GitHub Release metadata model
├── Services/
│   ├── AudioDeviceService.cs         # MMDeviceEnumerator hot-plug watcher & smart short-name formatter
│   ├── AudioEngineService.cs         # Multi-output WASAPI fan-out engine & real-time FFT analyzer
│   ├── BatteryService.cs             # SetupAPI Bluetooth battery & system power reader
│   ├── GlobalHotkeyService.cs        # Win32 RegisterHotKey wrapper & keycap formatter
│   ├── MetadataService.cs            # TagLibSharp tag reader & atomic cover art cache
│   ├── PlaylistService.cs            # JSON playlist persistence & recursive folder scanning
│   ├── SettingsService.cs            # Atomic JSON settings persistence & default repo migration
│   ├── TrayIconService.cs            # System Tray NotifyIcon with themed dark menu
│   ├── UpdateService.cs              # GitHub Releases API client, SHA-256 verification & self-updater
│   └── WindowGlassService.cs         # Procedural frosted grain brush & multi-monitor position clamping
├── Themes/
│   ├── Controls.xaml                 # Icon buttons, pill toggles, checkboxes, scrollbar, ContextMenu, ToolTip
│   ├── DarkTheme.xaml                # Dark translucent glass palette tokens
│   └── LightTheme.xaml               # Light frosted glass palette tokens
├── ViewModels/
│   ├── MainViewModel.cs              # Playback, multi-output sync, timers, battery, settings & updater logic
│   └── UpdateViewModel.cs            # Download progress, preview mode & install trigger state
└── Views/
    ├── UpdateWindow.xaml             # Floating update modal with dual-contrast progress bar
    └── UpdateWindow.xaml.cs          # Progress clip updates & full-tree button-safe dragging
```

---

## 🏗️ Building from Source

### Local Build
Prerequisites: **.NET 11 SDK** on Windows (`net11.0-windows`).

```powershell
# Restore and build Debug
dotnet build BIBIPlayer.csproj -c Debug

# Build Release
dotnet build BIBIPlayer.csproj -c Release

# Publish standalone single-folder build for Windows x64
dotnet publish BIBIPlayer.csproj -c Release -r win-x64 --self-contained true -o publish
```

> Run the compiled binary from `bin\Release\net11.0-windows\BIBI-player.exe` (or `publish\BIBI-player.exe`).

### Packaging & CI/CD
- Releases are distributed as Windows x64 installers (`BIBI-player-Setup-<version>-win-x64.exe`) or `.zip` archives on [**GitHub Releases**](https://github.com/White-Wolf-dv/BIBI/releases).
- If you package with **Inno Setup 6 / 7+**, match `AppMutex=Local\BIBI-player-SingleInstance` and use per-user installation (`PrivilegesRequired=lowest`) so in-app auto-updates complete cleanly without UAC elevation.

---

## 🔧 Troubleshooting

| Issue | Cause & Solution |
| :--- | :--- |
| **App does not launch on another PC** | Framework-dependent builds require the **`.NET 11 Desktop Runtime`**. Install it or publish with `--self-contained true`. |
| **Bluetooth battery icon stays muted/gray** | Some wired speakers, dongles, or audio adapters do not expose `DEVPKEY_Bluetooth_Battery` via Windows HFP/LE. Verify the headset battery appears under Windows **Settings -> Bluetooth & devices**, then click the battery icon to refresh. |
| **Global shortcut `Alt + M` does not respond** | Another app may already own `Alt + M` (a warning appears briefly in **Settings**). Open **Settings**, click the blue keycaps, and record a different combo (e.g., `Ctrl + Alt + M`). |
| **Two outputs drift slightly over time** | Different Bluetooth and HDMI clocks run independently. `BufferedWaveProvider` automatically caps drift with `DiscardOnBufferOverflow` without halting the healthy output. |
| **No sound when playing** | Open the **Audio Outputs** popup (3rd bottom icon) and verify at least one active endpoint is checked, and confirm the volume slider is unmuted. |
| **Update check says `"No published release found yet."`** | No release has been published under `White-Wolf-dv/BIBI/releases` yet. Use **Settings -> Preview UI** to test the update dialog appearance. |
| **Closed window with `Alt + F4` and cannot find it** | By design, `Alt + F4` hides **BIBI-player** to the **System Tray**. Click the tray icon or press `Alt + M` to restore it; use **Exit** in the top pill menu or **Power** in Settings to quit completely. |

---

## 📄 License

This project is licensed under the **MIT License**.

- **Original Author:** `White-Wolf-dv`
- **Repository:** [https://github.com/White-Wolf-dv/BIBI](https://github.com/White-Wolf-dv/BIBI)
- **Copyright:** © 2026 `White-Wolf-dv`

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files to deal in the software without restriction, including the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the software, subject to including the above copyright notice and this permission notice in all copies or substantial portions of the software.
