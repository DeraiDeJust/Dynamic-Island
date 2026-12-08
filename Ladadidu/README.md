# 🎵 Lyrinote - Always-on-Top Notepad & Lyrics Finder

**Lyrinote** is a modern Windows notepad application that stays **Always-on-Top** above other windows and comes with built-in **real-time lyrics search and synchronized playback (LRCLIB)**.

---

## ✨ Key Features

1. 🎤 **Karaoke Mode: Real-Time Synced Lyrics & Auto-Scroll**:
   - When a song has `.lrc` time-sync data, lyrics automatically advance in sync with the track currently playing on Windows (Spotify / YouTube / Apple Music / VLC).
   - **Highlighted Active Line**: The current vocal line lights up clearly while surrounding lines stay dimmed.
   - **Smooth Auto-Scroll**: The lyrics panel scrolls automatically without manual scrolling.
   - **Interactive Click-to-Seek**: Click any lyric line to jump and sync playback time to that line.
   - **Time Offset Controls (`-3s` / `+3s`)**: Quickly shift lyric timing backward or forward to match video intros.
   - Quick toggle between **`Karaoke`** and **`Plain Text`** views.

2. 🪟 **Floating Mini Widget Mode**:
   - Opens in a compact **Mini Mode** in the bottom-right corner of the screen.
   - Focuses on showing the detected song title and lyrics from YouTube / Spotify without taking up screen space.
   - Switch seamlessly between **Mini Mode** and **Full Editor Mode** via header buttons, **`F11`**, **`Ctrl + M`**, or double-clicking the title bar.

3. 🔄 **Real-Time Music Auto-Sync (YouTube, Spotify, Apple Music, etc.)**:
   - Detects currently playing media via the Windows GSMTC API (*Global System Media Transport Controls*).
   - Includes a **Smart Keyword Sanitizer** that strips noise like `(Official Music Video)`, `(Lyric Video)`, `(Audio)`, `Lyrics`, `Live`, `Cover`, `Remix`, `Feat/Ft`, `HD`, `[4K]`, etc.
   - **Multi-Pass Search**: Automatically retries shorter query variations if an exact `Artist + Title` search returns no match.
   - Includes an `Auto-Sync` toggle in the header.

4. 🌐 **"Search on Google" Safety Net & 1-Click Clipboard Paste**:
   - If a track is not yet available in LRCLIB, click **Search Lyrics on Google** directly from Mini or Full mode.
   - Use **Paste Clipboard** to insert copied lyrics directly into the viewer or editor.

5. 📌 **Always on Top**:
   - Keeps the window floating above browsers, games, video players, and IDEs (`Ctrl + T` to toggle).

6. 🎛 **Opacity Slider**:
   - Adjustable window transparency from 30% to 100%.

7. 🔍 **Open-Source Lyrics Search (LRCLIB)**:
   - Powered by [LRCLIB](https://lrclib.net/), requiring no API key.
   - Displays song metadata (Title, Artist, Album, Duration) in Plain or Synced LRC format.

8. 📥 **1-Click Notes Integration & 3 Flexible Views**:
   - Insert, append, copy, or export lyrics as `.txt` or `.lrc`.
   - Switch between **Notes**, **Split View**, and **Lyrics Search** layouts.

9. 📝 **Full Notepad Editor**:
   - Open, Save, Save As (`.txt`, `.lrc`, `.md`, etc.), font size controls (`A+` / `A-`), Word Wrap, word/character/line counters, and unsaved-changes prompt.

---

## ⌨️ Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + M` / `F11` | Toggle between **Mini Mode (Lyrics Widget)** and **Full Mode (Notepad)** |
| `Ctrl + T` | Toggle Always on Top (Pin) |
| `Ctrl + F` | Focus lyrics search box |
| `Ctrl + N` | New note document |
| `Ctrl + O` | Open text file |
| `Ctrl + S` | Save note |
| `Ctrl + +` / `Ctrl + -` | Increase / Decrease editor font size |

---

## 🚀 How to Run

### Option 1: Run via Terminal (.NET CLI)
Open PowerShell inside the `Ladadidu` folder and run:
```powershell
dotnet run
```

### Option 2: Build Release / Publish
```powershell
dotnet publish -c Release -o publish
```
Then launch `publish\Lyrinote.exe`.

---

## 🛠 Tech Stack

- **Language & Framework**: C# / .NET 10 WPF (Windows Presentation Foundation)
- **UI Design**: Dark Fluent Theme, Custom WindowChrome (frameless draggable & resizable)
- **Lyrics Source**: [LRCLIB](https://lrclib.net/) REST API
- **File Formats**: UTF-8 Text (`.txt`), Synced LRC Lyrics (`.lrc`)
