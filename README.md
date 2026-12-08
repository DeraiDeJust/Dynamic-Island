# 🏝️ Windows Dynamic Island — Lyrics & Media Player

Aplikasi **Dynamic Island** untuk Windows berbasis **.NET 10 WPF** yang menempel di tepi atas layar (*top bezel*) dengan animasi morphing halus, mata digital ekspresif saat *idle*, equalizer audio, kontrol pemutar musik real-time (Windows GSMTC), dan sinkronisasi lirik karaoke otomatis dari **LRCLIB**.

---

## 📸 Screenshots

### State 1 — Compact Idle Companion (`100 × 26`)
Saat tidak ada musik yang diputar, Dynamic Island menampilkan sepasang mata digital ekspresif (`Standby`, `Drowsy`, `Sleep` + `Zzz`, `Happy` + `✦`, `Wink` + `♥`, `Shocked`) lengkap dengan *aurora ambient glow*.

| Idle (Standby) | Hover (Happy) |
| :---: | :---: |
| ![State 1 Idle](screenshots/state1-idle.png) | ![State 1 Happy](screenshots/state1-happy.png) |

### State 2 — Playing & Lyrics Pill (`320 × 46`)
Saat musik diputar, island membesar otomatis menampilkan lirik aktif hingga 2 baris (*auto-wrap*) dan animasi 4-bar *wave equalizer*.

![State 2 Music](screenshots/state2-music.png)

### State 3 — Full Player & 3-Line Synced Lyrics (`490 × 100`)
Klik island untuk membuka panel penuh dengan cover album, judul & artis (*auto-marquee*), *interactive scrubber*, kontrol pemutar (`Fold`, `Prev`, `Play/Pause`, `Next`, `-3s` / `+3s`), serta lirik 3 baris yang dapat diklik untuk menyelaraskan waktu.

![State 3 Full Player](screenshots/state3-full.png)

---

## ✨ Fitur Utama

- **🪟 Top-Notch & Floating Pill Morphing**: Desain obsidian gelap (`#000000`) dengan *concave top ears*, *drop shadow*, *aurora glow*, serta dukungan tarikan elastis (*elastic drag physics*).
- **👀 Ekspresi Mata Interaktif (State 1)**: Bereaksi terhadap hover (`Happy`), klik (`Wink`), tarik/klik kanan (`Shocked`), serta siklus mengantuk hingga tertidur (`Standby` → `Drowsy` → `Sleep`).
- **🎵 Deteksi Media Otomatis (GSMTC + Fallback)**: Terintegrasi dengan Windows *Global System Media Transport Controls* (`SystemMediaListener`) dan deteksi fallback (`FallbackMediaWatcher`) untuk Spotify, browser (YouTube/YouTube Music), Apple Music, VLC, dll.
- **🎤 Lirik Sinkronisasi Real-Time (LRCLIB)**: Mengambil lirik `.lrc` secara otomatis melalui [LRCLIB](https://lrclib.net/) lengkap dengan pembersih judul lagu (`QuerySanitizer`) dan koreksi waktu cepat `-3s` / `+3s`.
- **🖼️ Cover Art Otomatis**: Mengambil gambar sampul album dari sesi media Windows maupun fallback `CoverArtService`.

---

## 📁 Struktur Proyek

```text
Dynamic-Island/
├── DynamicIsland/          # Aplikasi utama Windows Dynamic Island (.NET 10 WPF)
│   ├── Assets/             # Aset ikon & ekspresi
│   ├── Models/             # Model LyricLine & LyricTrack
│   └── Services/           # SystemMediaListener, FallbackMediaWatcher, LyricService, CoverArtService, QuerySanitizer
├── Ladadidu/               # Proyek pendamping Lyrinote (Always-on-Top Notepad & Lyrics Finder)
└── screenshots/            # Screenshot tampilan aplikasi
```

---

## 🚀 Cara Menjalankan

Pastikan [.NET 10 SDK (Windows)](https://dotnet.microsoft.com/) sudah terpasang, lalu jalankan via terminal:

```powershell
cd DynamicIsland
dotnet run
```

Untuk build versi Release:

```powershell
dotnet build DynamicIsland/DynamicIsland.csproj -c Release
```

---

## 🛠 Teknologi

- **Framework**: C# / .NET 10 WPF (`net10.0-windows10.0.19041.0`)
- **Media Control**: Windows Runtime GSMTC (`Windows.Media.Control`)
- **Lyrics API**: [LRCLIB](https://lrclib.net/) REST API
