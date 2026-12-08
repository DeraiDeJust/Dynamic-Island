# 🎵 Lyrinote - Always-on-Top Notepad & Lyrics Finder

**Lyrinote** adalah aplikasi catatan Windows modern (mirip Notepad) yang memiliki kemampuan khusus: **selalu berada di atas aplikasi lain (Always-on-Top)** dan dilengkapi fitur **pencarian serta penampil lirik lagu dari sumber terbuka (LRCLIB)** secara langsung di dalam aplikasi.

---

## ✨ Fitur Utama

1. 🎤 **Mode Karaoke: Lirik Berjalan Otomatis & Auto-Scroll Real-time**:
   - Jika lagu memiliki data sinkronisasi waktu (`.lrc`), lirik akan otomatis berjalan mengikuti ketukan dan detik lagu yang sedang diputar di Windows (Spotify / YouTube / Apple Music / VLC).
   - **Baris Lirik Aktif Ter-highlight**: Baris lirik yang sedang dinyanyikan akan menyala terang (berwarna putih tebal dengan aksen ungu *glow*), sedangkan baris lainnya otomatis meredup.
   - **Auto-Scroll Halus**: Panel lirik otomatis bergulir ke bawah (*autoscroll*) mengikuti vokal lagu tanpa perlu Anda *scroll* manual.
   - **Interaktif (Klik untuk Lompat Waktu)**: Anda dapat mengklik baris lirik mana saja untuk langsung menyelaraskan (*seek*) waktu lirik ke detik tersebut.
   - **Koreksi Waktu (+ / - 3 Detik)**: Tersedia tombol `⏪ -3s` dan `⏩ +3s` untuk menyesuaikan sinkronisasi jika intro video YouTube memiliki jeda.
   - Tersedia tombol toggle **`[ 🎤 Karaoke ]`** dan **`[ 📄 Teks Biasa ]`**.

2. 🪟 **Mode Jendela Mini Pertama Buka (Floating Mini Widget)**:
   - Saat aplikasi pertama kali dibuka, jendela otomatis tampil dalam **Mode Mini yang ringkas** di sudut kanan bawah layar.
   - Fokus utama mode mini adalah menampilkan judul lagu dan lirik yang otomatis terdeteksi dari YouTube / Spotify tanpa memakan ruang layar.
   - Tombol **`⤢ Mode Penuh`** (atau tombol di header) untuk memperluas aplikasi ke tampilan penuh editor catatan.
   - Tombol **`⤡ Mode Mini`** di tampilan penuh untuk kembali ke mode widget ringkas kapan saja.
   - Dapat di-toggle dengan cepat menggunakan tombol **`F11`** atau **`Ctrl + M`**, atau dengan klik dua kali (double-click) pada title bar!

2. 🔄 **Auto-Sync Musik Real-time (YouTube, Spotify, Apple Music, dll.)**:
   - Mendeteksi lagu yang sedang diputar di Windows secara otomatis via Windows GSMTC API (*Global System Media Transport Controls*).
   - Begitu Anda memutar video musik di YouTube (Chrome/Edge/Firefox) atau Spotify, aplikasi otomatis mendeteksi judul lagu dan mengambil liriknya secara *background*.
   - Dilengkapi **Smart Keyword Sanitizer**: otomatis membersihkan kata pengganggu seperti `(Official Music Video)`, `(Lyric Video)`, `(Audio)`, `Lirik`, `Lyrics`, `Live`, `Cover`, `Remix`, `Feat/Ft`, `HD`, `[4K]`, dsb.
   - **Multi-Pass Search**: jika pencarian format `Artis + Judul` gagal, aplikasi otomatis mencoba variasi kata kunci yang lebih ringkas.
   - Tombol toggle `Auto-Sync: Aktif / Mati` di bagian header untuk kemudahan kontrol.

3. 🌐 **Safety Net "Cari di Google" & Tempel Clipboard 1-Klik**:
   - Jika suatu lagu belum terdaftar di basis data LRCLIB (misal: lagu cover indie lokal atau lagu yang baru rilis), aplikasi menyediakan tombol langsung: **`[ 🔍 Cari Lirik di Google ]`** (tersedia di Mode Mini maupun Tampilan Penuh).
   - Sekali klik, browser langsung terbuka tepat pada halaman pencarian lirik lagu tersebut di Google.
   - Tombol **`📋 Tempel Clipboard`**: setelah Anda menyalin lirik dari Google, klik tombol ini untuk langsung memasukkan lirik ke penampil lirik atau lembar catatan Lyrinote!

4. 📌 **Always on Top (Pin ke Atas)**:
   - Jendela aplikasi otomatis melayang di atas aplikasi lain (browser, game, video player, IDE, dll.).
   - Tombol toggle Pin di bagian header untuk mengaktifkan/menonaktifkan kapan saja (`Ctrl + T`).

3. 🎛 **Pengatur Transparansi (Opacity Slider)**:
   - Slider transparansi dari 30% hingga 100%. Sangat nyaman untuk membaca lirik sambil menonton video atau mengetik catatan tanpa menghalangi pandangan layar di baliknya.

4. 🔍 **Pencarian Lirik Sumber Terbuka (LRCLIB)**:
   - Terintegrasi langsung dengan database terbuka **LRCLIB** (`https://lrclib.net`), basis data lirik bebas royalti tanpa memerlukan API key.
   - Mendukung pencarian lagu internasional maupun lagu Indonesia (misal: *Sheila On 7, Tulus, Queen, Coldplay, dll.*).
   - Menampilkan informasi lengkap lagu: Judul, Penyanyi, Album, Durasi.
   - Pilihan format: **Teks Biasa (Plain)** atau **Format Sinkronisasi Waktu (Synced LRC `[00:12.34]`)**.

5. 📥 **Integrasi Lirik & Catatan 1-Klik**:
   - **Masukkan ke Catatan**: Timpa atau masukkan lirik lagu langsung ke editor catatan untuk diedit, dipelajari, atau dicatat.
   - **Sisipkan di Bawah**: Menambahkan lirik ke bagian bawah dokumen yang sedang aktif tanpa merusak teks yang sudah Anda ketik.
   - **Salin ke Clipboard**: Salin lirik dalam 1 klik.
   - **Ekspor File**: Simpan lirik sebagai file `.txt` atau file lirik `.lrc`.

6. 🔀 **3 Mode Tampilan Fleksibel**:
   - **📝 Catatan**: Tampilan penuh editor catatan bebas distraksi.
   - **🔀 Dua Kolom (Split View)**: Editor catatan di sisi kiri dan pencarian lirik di sisi kanan secara berdampingan (dapat digeser ukurannya).
   - **🔍 Cari Lirik**: Tampilan penuh untuk membaca dan mencari lirik lagu.

7. 📝 **Fitur Lengkap Editor Catatan**:
   - Buka, Simpan, dan Simpan Sebagai (`.txt`, `.lrc`, `.md`, dll.).
   - Pengatur ukuran teks cepat (`A+` dan `A-`).
   - Word Wrap (Bungkus Teks otomatis).
   - Penghitung kata, karakter, dan baris otomatis di Status Bar.
   - Peringatan saat ada perubahan yang belum disimpan sebelum keluar atau membuka dokumen baru.

---

## ⌨️ Pintasan Keyboard (Shortcuts)

| Shortcut | Fungsi |
| :--- | :--- |
| `Ctrl + M` / `F11` | Beralih antara **Mode Mini (Widget Lirik)** dan **Tampilan Penuh (Notepad)** |
| `Ctrl + T` | Mengaktifkan / Menonaktifkan Always on Top (Pin) |
| `Ctrl + F` | Langsung fokus ke kolom pencarian lirik |
| `Ctrl + N` | Membuat dokumen catatan baru |
| `Ctrl + O` | Membuka file teks dari komputer |
| `Ctrl + S` | Menyimpan catatan |
| `Ctrl + +` / `Ctrl + -` | Memperbesar / Memperkecil ukuran huruf editor |

---

## 🚀 Cara Menjalankan Aplikasi

### Opsi 1: Menjalankan file `.exe` yang sudah siap
Aplikasi telah selesai di-compile dan siap dijalankan langsung di folder:
```text
C:\Ladadidu\publish\Lyrinote.exe
```
Cukup *double-click* file `Lyrinote.exe` tersebut.

### Opsi 2: Menjalankan via Terminal (.NET CLI)
Buka PowerShell atau Command Prompt di folder ini (`C:\Ladadidu`), lalu jalankan:
```powershell
dotnet run
```

---

## 🛠 Arsitektur & Teknologi

- **Bahasa & Framework**: C# / .NET 10 WPF (Windows Presentation Foundation)
- **Desain UI**: Dark Fluent Theme, Custom WindowChrome (frameless draggable & resizable)
- **Sumber Data Lirik**: [LRCLIB](https://lrclib.net/) REST API (Open-Source Lyrics Database)
- **Format File**: UTF-8 Text (`.txt`), LRC Synced Lyrics (`.lrc`)

