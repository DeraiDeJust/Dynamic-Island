# 🏝️ Windows Dynamic Island — Lyrics & Media Player

A **Dynamic Island** desktop widget for Windows built with **.NET 10 WPF**. It docks seamlessly at the top edge of your screen (*top bezel*) with smooth morphing animations, expressive digital eyes while idle, an animated audio equalizer, real-time media playback controls (Windows GSMTC), and synchronized karaoke lyrics powered by **LRCLIB**.

---

## 📸 Screenshots

### State 1 — Compact Idle Companion (`100 × 26`)
When no media is playing, Dynamic Island displays a pair of expressive digital eyes (`Standby`, `Drowsy`, `Sleep` + `Zzz`, `Happy` + `✦`, `Wink` + `♥`, `Shocked`) with an ambient aurora glow.

| Idle (Standby) | Hover (Happy) |
| :---: | :---: |
| ![State 1 Idle](screenshots/state1-idle.png) | ![State 1 Happy](screenshots/state1-happy.png) |

### State 2 — Playing & Lyrics Pill (`320 × 46`)
While music is playing, the island expands smoothly to show up to 2 lines of auto-wrapped active lyrics alongside a 4-bar animated wave equalizer.

![State 2 Music](screenshots/state2-music.png)

### State 3 — Full Player & 3-Line Synced Lyrics (`490 × 100`)
Click the island to expand into the full player with album cover art, scrolling title & artist (*auto-marquee*), an interactive progress scrubber, playback & sync controls (`Fold`, `Previous`, `Play/Pause`, `Next`, `-3s` / `+3s`), and 3-line click-to-sync lyrics.

![State 3 Full Player](screenshots/state3-full.png)

---

## ✨ Key Features

- **🪟 Top-Notch & Floating Pill Morphing**: Obsidian black (`#000000`) design with concave top ears, drop shadow, aurora ambient glow, and elastic drag physics.
- **👀 Interactive Eye Expressions (State 1)**: Reacts to hover (`Happy`), click (`Wink`), drag or right-click (`Shocked`), and transitions through an idle cycle (`Standby` → `Drowsy` → `Sleep`).
- **🎵 Automatic Media Detection (GSMTC + Fallback)**: Integrates with Windows *Global System Media Transport Controls* (`SystemMediaListener`) and fallback detection (`FallbackMediaWatcher`) for Spotify, browsers (YouTube / YouTube Music), Apple Music, VLC, and more.
- **🎤 Real-Time Synced Lyrics (LRCLIB)**: Automatically fetches `.lrc` synced lyrics from [LRCLIB](https://lrclib.net/) with smart track title cleanup (`QuerySanitizer`) and quick `-3s` / `+3s` time offset adjustments.
- **🖼️ Automatic Cover Art**: Retrieves album artwork from active Windows media sessions with `CoverArtService` fallback.

---

## 📁 Project Structure

```text
Dynamic-Island/
├── DynamicIsland/          # Main Windows Dynamic Island app (.NET 10 WPF)
│   ├── Assets/             # Icons and expression assets
│   ├── Models/             # LyricLine & LyricTrack models
│   └── Services/           # SystemMediaListener, FallbackMediaWatcher, LyricService, CoverArtService, QuerySanitizer
├── Ladadidu/               # Companion Lyrinote app (Always-on-Top Notepad & Lyrics Finder)
└── screenshots/            # Application screenshots
```

---

## 🚀 Getting Started

Make sure the [.NET 10 SDK (Windows)](https://dotnet.microsoft.com/) is installed, then run from the terminal:

```powershell
cd DynamicIsland
dotnet run
```

To build in Release mode:

```powershell
dotnet build DynamicIsland/DynamicIsland.csproj -c Release
```

---

## 🛠 Tech Stack

- **Framework**: C# / .NET 10 WPF (`net10.0-windows10.0.19041.0`)
- **Media Control**: Windows Runtime GSMTC (`Windows.Media.Control`)
- **Lyrics API**: [LRCLIB](https://lrclib.net/) REST API
