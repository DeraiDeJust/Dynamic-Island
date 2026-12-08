# 🏝️ Windows Dynamic Island - Lyrics & Media Player

Aplikasi **Dynamic Island** untuk Windows dengan integrasi lirik lagu *real-time* (LRCLIB) dan kontrol pemutar musik otomatis (Spotify, YouTube, Apple Music, VLC) berbasis .NET 10 WPF.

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

## ✨ Fitur Utama

### 1. 🪟 Desain Top-Notch Dynamic Island
* Menempel langsung di tepi paling atas monitor (*top bezel*), presisi di tengah layar secara simetris (serta mendukung mode *floating pill*).
* Mode *Always-on-Top* melayang di atas semua aplikasi.
* Desain hitam obsidian dengan *concave top ears*, *drop shadow*, dan *aurora ambient glow*.

### 2. 🔄 Tiga Tahapan Interaksi (3-State Morphing)

1. **State 1 (Compact Idle Companion — `100 × 26`)**:
   * Menampilkan sepasang mata digital ekspresif (`Sleep`, `Standby`, `Drowsy`, `Happy`, `Wink`, `Shocked`) lengkap dengan partikel mikro (`Zzz`, `✦`, `♥`, tetes keringat).
2. **State 2 (Playing & Lyrics Pill — `320 × 46`)**:
   * Saat musik diputar, island melebar halus menampilkan lirik aktif hingga 2 baris (*auto-wrap*) dan *4-bar wave equalizer*.
3. **State 3 (Full Player & 3-Line Lyrics — `490 × 100`)**:
   * **Kolom Kiri**:
     * Cover album HD (klik untuk melipat kembali ke State 1).
     * Judul lagu + Artis/Album dengan *auto-marquee*.
     * Bilah durasi *interactive scrubber* (`01:40` ──●── `-03:04`).
     * Tombol pemutar: `Fold`, `Previous`, `Play/Pause`, `Next`, serta koreksi sinkronisasi waktu `-3s` / `+3s`.
   * **Kolom Kanan (3-Line Synced Lyrics)**:
     * Baris 1: Lirik sebelumnya (redup, dapat diklik untuk menyelaraskan waktu).
     * Baris 2: Lirik yang sedang dinyanyikan (putih tebal menyala).
     * Baris 3: Lirik berikutnya (redup, dapat diklik untuk lompat/sinkronisasi).

---

## 🚀 Cara Menjalankan

### Opsi 1: Menjalankan via Terminal (.NET CLI)
Buka PowerShell di folder `DynamicIsland`:
```powershell
dotnet run
```

### Opsi 2: Build Release / Publish
```powershell
dotnet publish -c Release -o publish
```
Lalu jalankan `publish\DynamicIsland.exe`.
