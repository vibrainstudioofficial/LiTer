# Fitur LiTer for Windows & LiTer for Android

Dokumen ini merangkum seluruh fitur yang tersedia pada **LiTer (*Linux Terminal*)** versi **Windows (`LiTer.exe`)** dan **Android (`LiTer.apk`)** beserta perbedaan peran dan arsitekturnya.

---

## Ringkasan Perbandingan Cepat (Windows vs Android)

| Aspek | **LiTer for Windows** (`LiTer.exe`) | **LiTer for Android** (`LiTer.apk`) |
| :--- | :--- | :--- |
| **Peran Utama** | *Lightweight Local Docker Workstation* (pengganti Docker Desktop bergaya Laragon) | *Mobile Linux CLI Workstation & Remote Client* di HP / Tablet |
| **Bentuk Aplikasi** | 1 file aplikasi desktop Windows (`WinForms` dark-mode, ~128 KB) + mode CLI | Aplikasi Android native (`arm64-v8a`, `minSdk 26`, `targetSdk 34`) |
| **Engine & Distro Linux** | **Alpine Linux x86_64** (~3.4 MB minirootfs) di atas **WSL2** | **Debian 13 (Trixie) ARM64** via **Termux PRoot `5.1.107.102`** (tanpa *root*) |
| **Package Manager** | `apk` (untuk host Alpine) + **Docker Compose** (untuk stack aplikasi) | `apt` / `dpkg` (repositori resmi Debian ARM64) |
| **Docker Daemon (`dockerd`)** | ✅ Penuh & otomatis berjalan di WSL2 (`docker` + `docker compose`) | ❌ Diblokir kernel Android non-root — gunakan **Docker Remote CLI** (`DOCKER_HOST=ssh://...`) |
| **Manajemen Project / GUI** | ✅ Dashboard 3 halaman + Container Manager (`1 folder = 1 project`) + Modal Multi-Modul | ❌ Fokus emulator terminal murni multi-tab + `liter-help` + install interaktif `[y/N]` |
| **Clipboard & Integrasi OS** | `clip-get` / `clip-set` (Windows Clipboard), akses `/mnt/c`, `/mnt/d`, `/containers` | Tombol `PASTE`, Share Intent (`~/shared.sh`), `clip-get` / `clip-set` (`127.0.0.1`), akses `/sdcard` |
| **Kontrol Resource** | `sparseVhd=true`, `.wslconfig` (`autoMemoryReclaim=gradual`), tombol **Stop All (0 MB)** | Foreground Service (`specialUse`) menjaga sesi tetap hidup di latar belakang |

---

## 1. LiTer for Windows (`LiTer.exe`)

**LiTer for Windows** ([windows/src/LiTer.cs](file:///d:/docker/termul/windows/src/LiTer.cs)) dikemas sebagai satu file executable mandiri (`LiTer.exe`, ~128 KB) yang dibangun memakai `csc.exe` bawaan Windows tanpa memerlukan Visual Studio maupun .NET SDK.

### A. Efisiensi Disk & Memori (Tanpa Docker Desktop)
- **Alpine Linux WSL2 Ultra-Ringan:** mengunduh `alpine-minirootfs` (~3.4 MB) lalu mengimpornya ke WSL2 dengan nama distro `LiTer`.
- **Lokasi Bebas (Tidak Memenuhi Drive `C:`):** disk virtual `ext4.vhdx` disimpan di folder `wsl\` tepat di sebelah `LiTer.exe` (misalnya di drive `D:\`), dan seluruh project disimpan di folder `containers\`.
- **Auto-Shrink Disk (`sparseVhd=true`):** diaktifkan otomatis lewat `wsl --manage LiTer --set-sparse true` sehingga ukuran `ext4.vhdx` otomatis mengecil setelah menjalankan prune Docker.
- **Konfigurasi Hemat RAM (`.wslconfig`):** otomatis menyediakan profil rekomendasi (`memory=2GB`, `processors=4`, `swap=1GB`, `localhostForwarding=true`, `autoMemoryReclaim=gradual`, `sparseVhd=true`).
- **Bebaskan RAM ke 0 MB Kapan Saja:** tombol **Stop All (0 MB)** atau perintah `LiTer.exe stop` mematikan VM WSL2 (`wsl --terminate LiTer`) sepenuhnya.

### B. Dashboard Desktop Modern (3 Halaman Utama)
Antarmuka WinForms bertema gelap (dengan dukungan DWM dark titlebar dan High-DPI scaling) yang terdiri dari:
1. **Sidebar Navigasi & Panel Quick Engine:**
   - Indikator status engine live (`Not Installed` / `Docker Idle` / `Docker Running`).
   - **▶ Start All:** menyalakan distro WSL2 dan daemon `dockerd` (otomatis menjalankan instalasi jika belum terpasang).
   - **>_ Open Terminal:** membuka shell Linux `LiTer` langsung di direktori `/containers` menggunakan Windows Terminal (`wt.exe`) atau `wsl.exe` fallback.
   - **⏹ Stop All (0 MB):** menghentikan VM WSL2 untuk membebaskan seluruh RAM.
2. **Halaman `Dashboard & Projects`:**
   - **4 Kartu Status Live:** `WSL2 DISTRO`, `DOCKER ENGINE`, `AUTOSTART`, dan `DISK (VHDX)`.
   - **Top Bar Cepat:** tombol `📂 Containers` (buka folder `containers\` di Explorer), `🐳 Docker PS` (cek versi Docker & daftar container), dan `↻ Refresh`.
   - **Tabel `PROJECTS & CONTAINERS`:** menampilkan daftar folder project beserta kolom `PROJECT`, `MODULES / IMAGES`, `PORTS`, dan `STATUS` (`● Running`, `○ Stopped`, atau `○ Empty Project`). Klik ganda baris project untuk langsung membuka modal Edit.
   - **Panel `RECENT ACTIVITY`:** ringkasan log aktivitas real-time di bagian bawah dashboard.
3. **Halaman `Activity Console`:**
   - Konsol log lengkap seluruh aktivitas WSL2, instalasi, serta output `docker compose up/down/prune`, lengkap dengan tombol `Clear Log`.
4. **Halaman `Settings & WSL2`:**
   - Menampilkan path aktif `containers\` dan `wsl\ext4.vhdx`.
   - **Toggle Autostart (`⚡ Aktifkan/Matikan Autostart`):** mendaftarkan Task Scheduler Windows (`LiTer-Docker-Autostart`) untuk menjalankan `/usr/local/bin/liter-keepalive` secara tersembunyi saat login Windows.
   - **Edit `.wslconfig` (RAM):** membuka file `.wslconfig` di Notepad.
   - **Prune Docker & Shrink Disk:** menjalankan `docker system prune -af` untuk menghapus container berhenti, image tak terpakai, dan build cache.
   - **Distro Lifecycle:** tombol `Install / Setup LiTer` (`Reinstall`) dan `Uninstall LiTer` (menghapus distro & task autostart dengan tetap menjaga folder `containers\` tetap aman).

### C. Container Manager (`1 Folder = 1 Project`) & Modal Multi-Modul
Setiap subfolder di dalam `containers\` otomatis dikenali sebagai satu project Docker (`docker-compose.yml`, `docker-compose.yaml`, `compose.yml`, atau `compose.yaml`). Folder tanpa file compose tetap tampil sebagai `(Empty Project)` dan dapat langsung diisi modul melalui tombol **Edit**.

- **Toolbar Aksi Project:**
  - `+ Create Project`: membuka modal pembuat stack multi-modul.
  - `✏ Edit`: mengedit `docker-compose.yml` langsung di panel kanan (atau memilih modul jika folder masih kosong).
  - `▶ Run`: menyalakan `dockerd` jika belum aktif lalu menjalankan `docker compose up -d`.
  - `⏹ Stop`: menghentikan stack dengan `docker compose down`.
  - `🌐 Open`: membuka `http://localhost:<port>` di browser default Windows berdasarkan port HTTP yang terdeteksi.
  - `🗑 Hapus`: menjalankan `docker compose down -v` lalu menghapus folder project setelah konfirmasi.

- **Fitur Modal `+ Create Project` ([ContainerModal.cs](file:///d:/docker/termul/windows/src/ContainerModal.cs)):**
  - **Konfigurasi Global:** nama project (nama folder di `containers\`), `Database Name`, `DB Root Password`, serta jaringan internal otomatis `app-net` agar seluruh modul dalam satu project saling terhubung.
  - **Quick Presets:** `PHP + SQLite`, `PHP + MySQL`, `WordPress`, `Node + Postgres + Redis`, dan `Reset`.
  - **14 Modul Docker Siap Centang + Kustomisasi Host Port:**
    1. **PHP 8.3 (Apache+SQLite)** (`php:8.3-apache`, default `:8080` — otomatis membuat starter `app/index.php` dan `data/database.sqlite`).
    2. **SQLite Web UI** (`coleifer/sqlite-web`, default `:8083`).
    3. **Nginx (Web Server)** (`nginx:alpine`, default `:8088` — otomatis membuat starter `html/index.html`).
    4. **Node.js 22 (App)** (`node:22-alpine`, default `:3000`).
    5. **Python 3.12 (App)** (`python:3.12-alpine`, default `:8000`).
    6. **MySQL 8 (Database)** (`mysql:8`, default `:3306`).
    7. **MariaDB 11 (Database)** (`mariadb:11`, default `:3307`).
    8. **PostgreSQL 16 (DB)** (`postgres:16-alpine`, default `:5432`).
    9. **Redis 7 (Cache/Queue)** (`redis:7-alpine`, default `:6379`).
    10. **WordPress (Apache)** (`wordpress:latest`, default `:8085`).
    11. **phpMyAdmin (Opsional)** (`phpmyadmin:latest`, default `:8081`).
    12. **Adminer (Opsional)** (`adminer:latest`, default `:8082`).
    13. **n8n (Automation)** (`n8nio/n8n:latest`, default `:5678`).
    14. **Mailpit (Email Tester)** (`axllent/mailpit:latest`, default `:8025`).
  - **Validasi Pintar & Preview YAML:**
    - **Auto-Avoid & Deteksi Bentrok Port:** otomatis menggeser port default jika sudah dipakai project lain, serta memberi peringatan real-time jika port bentrok dengan project lain atau antar-modul.
    - **Tips Dependensi Otomatis:** memberi peringatan jika memilih `WordPress` / `phpMyAdmin` tanpa database SQL, atau `Adminer` / `SQLite Web UI` tanpa pasangannya.
    - **Live `docker-compose.yml` Preview:** YAML ter-generate otomatis dan bisa langsung disimpan atau **Simpan & Run Project**.

### D. Lingkungan Terminal Linux & Utilitas CLI (Windows)
Saat provisioning Alpine WSL2 ([setup-alpine.sh](file:///d:/docker/termul/windows/scripts/setup-alpine.sh)), LiTer otomatis memasang dan mengonfigurasi:
- **Paket Pre-Installed:** `bash`, `bash-completion`, `ca-certificates`, `curl`, `docker`, `docker-cli-compose`, `git`, `nano`, `openssh-client`, `shadow`, `tzdata`.
- **Autostart `dockerd` via `/etc/wsl.conf`:** hostname `liter`, interop Windows aktif, dan `/usr/local/bin/liter-boot.sh` dijalankan otomatis saat distro menyala.
- **Symlink Workspace & Akses Drive:** folder `containers\` ditautkan ke `/containers` dan `/root/containers`; drive Windows dapat diakses langsung di `/mnt/c`, `/mnt/d`, dst.
- **Clipboard Bridge Windows:** `clip-get` (membaca clipboard Windows lewat PowerShell) dan `clip-set` (menyalin ke clipboard Windows lewat `clip.exe`).
- **Panduan & Helper Shell:** `liter-help` (`docker`, `disk`, `dev`, `net`) serta `command_not_found_handle()` interaktif `[y/N]` untuk menginstal paket Alpine lewat `apk add --no-cache`.
- **Mode CLI `LiTer.exe` & Skrip Cadangan:** mendukung `LiTer.exe stop`, `LiTer.exe autostart on|off`, dan `LiTer.exe uninstall`, serta skrip terpisah di `windows/` (`install-liter.ps1`, `LiTer.cmd`, `liter-stop.cmd`, `enable-autostart.ps1`, `disable-autostart.ps1`, `uninstall-liter.ps1`).

---

## 2. LiTer for Android (`LiTer.apk`)

**LiTer for Android** (`applicationId: com.liter.app`, `arm64-v8a`) adalah aplikasi emulator terminal Linux murni untuk Android 8.0–15 (`minSdk 26`, `targetSdk 34`) yang menjalankan lingkungan **Debian 13 (Trixie) ARM64** penuh di *user-space* tanpa akses *root*.

### A. Bootstrap Debian 13 ARM64 Offline & PRoot User-Space
- **Bootstrap 100% Offline:** membundel `debian-arm64-rootfs.tar.xz` (~33.8 MB) langsung di dalam APK (dengan fallback unduhan online jika tidak dibundel). Saat pertama kali dibuka, proses ekstraksi menampilkan overlay log konsol dan progress bar dengan tetap mempertahankan *symlink*, *hardlink*, dan izin POSIX.
- **Termux PRoot `5.1.107.102` (W^X Compliant):** membundel `libproot.so`, `libtalloc.so` (`2.5.0`), `libandroid-shmem.so` (`0.7`), `libproot-loader.so`, dan `libproot-loader32.so` di `jniLibs/arm64-v8a/` dengan flag `--link2symlink` dan `-0` (*fake root*), kompatibel dengan filter Seccomp Android 14+.
- **APT Siap Pakai Sejak Awal:** setiap startup, [DebianBootstrapManager.kt](file:///d:/docker/termul/android/app/src/main/java/com/termul/app/DebianBootstrapManager.kt) menyegarkan `/etc/resolv.conf` (`1.1.1.1`, `8.8.8.8`), `/etc/hosts`, dan `/etc/apt/apt.conf.d/99-liter-proot` agar `apt update` dan `apt install` langsung berjalan tanpa error privilese `_apt`.

### B. Antarmuka Terminal Linux Murni & Produktivitas
- **Emulator Terminal Kelas Desktop:** memakai `com.termux.view.TerminalView` (`v0.119.0-beta.3`) dengan dukungan VT100, xterm-256color, truecolor, scrollback 2000 baris per sesi, tema gelap (`#121216`), font monospace, dan kursor blok hijau (`#50FA7B`).
- **Input Low-Latency:** memakai `InputType.TYPE_NULL` (`shouldEnforceCharBasedInput() = false`) sehingga setiap ketikan langsung dikirim ke PTY tanpa buffer komposisi IME/Gboard.
- **Multi-Tab Sesi:** tombol `+` untuk membuat tab shell Debian baru, klik tab untuk berpindah sesi, dan tombol `×` untuk menutup sesi; judul tab diperbarui secara *in-place*.
- **Pinch-to-Zoom Font:** cubit layar terminal untuk memperbesar/memperkecil ukuran teks secara dinamis (`8sp` – `28sp`).
- **Extra Keys Bar 2 Baris (Tombol Toggle `⌨`):**
  - **Baris 1:** `ESC`, `TAB`, `CTRL` (sticky toggle), `ALT` (sticky toggle), `/`, `-`, `|`, `COPY`
  - **Baris 2:** `HOME`, `END`, `←`, `↓`, `↑`, `→`, `~`, `PASTE`
- **Foreground Service Penjaga Sesi:** [TerminalService.kt](file:///d:/docker/termul/android/app/src/main/java/com/termul/app/TerminalService.kt) menjaga sesi Debian dan proses yang berjalan (`apt`, `ssh`, `python3`, `vim`, `tmux`) tetap hidup saat pengguna berpindah aplikasi.
- **First-Run Disclaimer:** dialog informasi sekali tampil saat aplikasi pertama dibuka untuk menjelaskan kapabilitas serta batasan mode non-root PRoot.

### C. Copy-Paste Dua Arah & Integrasi Android ↔ Debian
- **Tombol `PASTE` Satu Ketuk (Header & Extra Keys):** memakai `TerminalEmulator.paste()` dengan dukungan *Bracketed Paste Mode* sehingga skrip multi-baris aman saat ditempel ke `bash`, `vim`, `nano`, atau `python3`.
- **Seleksi Teks Langsung:** tekan tombol `COPY` (atau gesture seleksi) di viewport terminal untuk menyalin output ke clipboard Android.
- **Shortcut Keyboard Fisik (Tablet / Bluetooth Keyboard):**
  - `Ctrl+Shift+C` — Copy teks terpilih
  - `Ctrl+Shift+V` — Paste dari clipboard Android
  - `Ctrl+Shift+T` — Buka tab terminal baru
  - `Ctrl+Shift+W` — Tutup tab aktif
- **Android Share Intent (`ACTION_SEND`, `text/*`):** bagikan teks atau skrip dari browser, WhatsApp, Telegram, atau aplikasi catatan ke LiTer, lalu pilih **Paste into Terminal** atau **Save to `~/shared.sh`**.
- **CLI Clipboard Bridge (`clip-get` & `clip-set`):** berjalan melalui server TCP loopback lokal (`127.0.0.1`) dengan port *ephemeral* dan token acak 128-bit per sesi proses ([ClipboardBridgeServer.kt](file:///d:/docker/termul/android/app/src/main/java/com/termul/app/ClipboardBridgeServer.kt)), diakses dari Bash murni via `/dev/tcp` tanpa paket tambahan.
- **Akses Penyimpanan Android:** penyimpanan internal `/storage/emulated/0` di-*bind mount* langsung ke `/sdcard`.

### D. Bantuan Terminal Interaktif & Panduan Modular
- **Interactive `command_not_found_handle()` (`[y/N]`):** mengetik perintah yang belum terpasang (seperti `ssh`, `git`, `curl`, `wget`, `nano`, `vim`, `python3`, `node`, `gcc`, `go`, `rustc`, `php`, `sqlite3`, `nginx`, `redis-server`, `nmap`, `htop`, `btop`, `fastfetch`, `rg`, `fzf`, `tmux`, `jq`, `rsync`, `ffmpeg`, dll.) otomatis menampilkan nama paket Debian dan menawarkan instalasi langsung (`apt-get install -y`).
- **Panduan `liter-help` Modular:**
  - `liter-help` — ringkasan perintah `apt`, `clip-get`/`clip-set`, `/sdcard`, dan shortcut keyboard.
  - `liter-help docker` — panduan **Docker Remote CLI** ke PC/server via `DOCKER_HOST=ssh://user@host`.
  - `liter-help server` — contoh menjalankan server/database lokal pada port `> 1024` (Python HTTP `:8000`, Node.js `:3000`, Redis `:6379`, SQLite3, Nginx `:8080`, SSHD `:8022`).
  - `liter-help dev` — daftar paket development (`git`, `python3`, `nodejs`, `build-essential`, `golang-go`, `tmux`, `vim`).
  - `liter-help net` — alat jaringan & remote (`openssh-client`, `mosh`, `rsync`, `dnsutils`, `nmap -sT`).

### E. Kapabilitas & Batasan Non-Root PRoot di Android
- **Berjalan Penuh:** utilitas CLI Debian ARM64 (`bash`, `apt`, `ssh`, `mosh`, `git`, `python3`, `nodejs`, `gcc`, `golang`, `rust`, `vim`, `nano`, `tmux`, `ffmpeg`, dll.), server/database lokal di **port `> 1024`**, serta **Docker Remote CLI** untuk mengendalikan Docker Engine di **LiTer Windows** atau server/homelab Linux melalui SSH.
- **Tidak Didukung Secara Lokal (Batasan Kernel Android Non-Root):** Docker daemon lokal (`dockerd`), `systemd`/`systemctl`, `mount`/FUSE/loop device, port sistem `< 1024` (`80`, `443`, `22`), serta *raw network socket* (`nmap -sS`, VPN TUN kernel).

---

## Referensi Dokumentasi Terkait
- Detail lengkap LiTer versi Windows (Portable, Setup Installer, Wizard, & Docker): [FITUR_WINDOWS.md](file:///d:/docker/termul/dokumen/FITUR_WINDOWS.md)
- Arsitektur teknis mendalam: [LITER_DOCUMENTATION.md](file:///d:/docker/termul/dokumen/LITER_DOCUMENTATION.md)
- Panduan & ringkasan LiTer Windows: [windows/README.md](file:///d:/docker/termul/windows/README.md)
- Ringkasan lintas platform (Android, Windows, Linux): [README.md](file:///d:/docker/termul/README.md)
