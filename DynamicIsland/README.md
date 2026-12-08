# 🏝️ Windows Dynamic Island - Lyrics & Media Player

A **Dynamic Island** desktop application for Windows featuring real-time synchronized lyrics (**LRCLIB**) and automatic media player controls (Spotify, YouTube, Apple Music, VLC) built with **.NET 10 WPF**.

---

## 📸 Screenshots

| State 1: Idle (`100 × 26`) | State 1: Hover (`Happy`) |
| :---: | :---: |
| ![State 1 Idle](../screenshots/state1-idle.png) | ![State 1 Happy](../screenshots/state1-happy.png) |

**State 2: Playing & Lyrics Pill (`320 × 46`)**

![State 2 Music](../screenshots/state2-music.png)

**State 3: Full Player & 3-Line Synced Lyrics (`490 × 100`)**

![State 3 Full Player](../screenshots/state3-full.png)

---

## ✨ Key Features

### 1. 🪟 Top-Notch Dynamic Island Design
* Docks symmetrically along the top edge of the monitor (*top bezel*), with support for *floating pill* mode.
* *Always-on-Top* overlay floating above other applications.
* Obsidian black surface with concave top ears, drop shadow, and animated aurora ambient glow.

### 2. 🔄 Three Interaction States (3-State Morphing)

1. **State 1 (Compact Idle Companion — `100 × 26`)**:
   * Displays expressive digital eyes (`Sleep`, `Standby`, `Drowsy`, `Happy`, `Wink`, `Shocked`) along with micro-particles (`Zzz`, `✦`, `♥`, sweatdrop).
2. **State 2 (Playing & Lyrics Pill — `320 × 46`)**:
   * Automatically expands when media plays to show up to 2 lines of auto-wrapped active lyrics and a 4-bar animated wave equalizer.
3. **State 3 (Full Player & 3-Line Lyrics — `490 × 100`)**:
   * **Left Column**:
     * HD album cover art (click to fold back to State 1).
     * Track title + artist/album with *auto-marquee*.
     * Interactive progress scrubber (`01:40` ──●── `-03:04`).
     * Playback controls: `Fold`, `Previous`, `Play/Pause`, `Next`, plus `-3s` / `+3s` time sync buttons.
   * **Right Column (3-Line Synced Lyrics)**:
     * Line 1: Previous lyric line (dimmed, clickable to sync).
     * Line 2: Currently active lyric line (bright bold white).
     * Line 3: Next lyric line (dimmed, clickable to jump/sync).

---

## 🚀 How to Run

### Option 1: Run via Terminal (.NET CLI)
Open PowerShell inside the `DynamicIsland` folder:
```powershell
dotnet run
```

### Option 2: Build Release / Publish
```powershell
dotnet publish -c Release -o publish
```
Then launch `publish\DynamicIsland.exe`.
