```text
 _     _ _____
| |   (_)_   _|__ _ __
| |   | | | |/ _ \ '__|
| |___| | | |  __/ |
|_____|_| |_|\___|_|    Cross-Platform Linux Terminal & Docker Workspace
```

[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](LICENSE)
[![Version](https://img.shields.io/badge/Version-1.0.0-brightgreen.svg)](https://github.com/vibrainstudioofficial/LiTer/releases/tag/v1.0.0)
[![Android](https://img.shields.io/badge/Android-Debian%20ARM64%20(PRoot)-green.svg)](#android-debian-arm64-via-proot)
[![Windows](https://img.shields.io/badge/Windows-Alpine%20WSL2%20%2B%20Docker-blue.svg)](#windows-alpine-wsl2--native-docker)
[![Linux](https://img.shields.io/badge/Linux-Debian%20Homelab%20Dashboard-purple.svg)](#linux--debian-homelab-dashboard)

**LiTer** (*Linux Terminal*) adalah ekosistem terminal & pengelola *environment* Linux minimalis lintas platform. Meski membawa identitas dan gaya kerja yang seragam, **setiap platform memiliki fungsi dan fokus berbeda** sesuai kapabilitas OS masing-masing:

---

## Perbedaan Fungsi LiTer di Android, Windows, dan Linux

| Aspek | **LiTer Android** (`LiTer.apk`) | **LiTer Windows** (`LiTer.exe`) | **LiTer Linux / Debian** (`liter-homelab`) |
| :--- | :--- | :--- | :--- |
| **Peran Utama** | **Mobile Linux CLI Workstation & Remote Client** (di HP / Tablet) | **Lightweight Local Docker Workstation** (pengganti Docker Desktop bergaya Laragon) | **Managed Homelab & Server Dashboard** (untuk Debian/Ubuntu Desktop, Mini-PC, & VPS) |
| **Bentuk Aplikasi** | Aplikasi Android native (Emulator Terminal Linux + Multi-Tab) | Aplikasi Desktop Windows (`WinForms` Dark Dashboard + Terminal launcher) | Web Dashboard (`http://localhost:9090` / LAN) + service `systemd` + CLI |
| **Engine / Distro Host** | **Debian 13 (Trixie) ARM64** berjalan di user-space via **PRoot** (tanpa *root*) | **Alpine Linux x86_64** (~3.4 MB) di atas **WSL2** (`sparseVhd=true`, hemat RAM & disk) | **Docker Engine Native** langsung di atas kernel Debian / Ubuntu (tanpa VM/WSL) |
| **Package Manager Host** | `apt` / `dpkg` (repositori resmi Debian ARM64) | `apk` (untuk host Alpine) + **Docker Compose** (untuk stack aplikasi) | `apt` (Debian host) + **Docker Compose** (untuk stack aplikasi) |
| **Docker Daemon Lokal (`dockerd`)** | ❌ Tidak didukung (diblokir kernel Android non-root) — pakai **Docker Remote CLI** via SSH | ✅ **Didukung penuh & otomatis terinstall** (termasuk `docker compose` & autostart) | ✅ **Didukung penuh** (mengelola Docker Engine & container native Debian) |
| **Multi-Module Create Project UI** | ❌ Fokus CLI terminal murni + `liter-help` & install interaktif `[y/N]` | ✅ **Ada** (Desktop modal: Quick Presets, 14 modul, deteksi port bentrok, `containers\`) | ✅ **Ada** (Web modal: Quick Presets, 14 modul, deteksi port bentrok, `/opt/liter/containers`) |
| **Akses Remote / LAN** | Mengakses server/homelab lewat `ssh`, `mosh`, atau `DOCKER_HOST=ssh://...` | Lokal di PC Windows (`localhost:<port>`), bisa dihentikan ke **0 MB RAM** (`Stop All`) | Bisa diakses dari **browser HP/tablet di jaringan LAN** (`http://<ip-server>:9090`) |
| **Integrasi Khas OS** | Tombol `PASTE`, Share Intent, `clip-get`/`clip-set`, akses `/sdcard` | Folder mandiri (`wsl\` + `containers\`), `.wslconfig`, Task Scheduler autostart | Ikon & menu Debian Desktop (`.desktop`), `systemd` autostart, live container logs |

### Bagaimana Ketiganya Saling Melengkapi?
- **Di Tablet / HP (`LiTer.apk`):** jalankan `ssh`, `git`, `python3`, `nodejs`, editor `nano`/`vim`, atau kendalikan Docker yang ada di PC/Server melalui `DOCKER_HOST=ssh://user@ip-server`.
- **Di Laptop / PC Windows (`LiTer.exe`):** bangun & jalankan proyek multi-container (PHP+SQLite, WordPress, Node+Postgres+Redis, dll.) lewat dashboard ala Laragon tanpa beratnya Docker Desktop.
- **Di Mini-PC / Server Debian (`liter-homelab`):** kelola seluruh container homelab 24/7 lewat dashboard web yang ringan, dan pantau atau jalankan stack langsung dari browser laptop maupun tablet Android kamu!

---

## Fitur Utama

- **UI Terminal Linux Murni:** tampilan gelap minimalis tanpa GUI tambahan, dukungan VT100 / xterm-256color / truecolor, mode input *low-latency* (`InputType.TYPE_NULL`), *pinch-to-zoom* font, multi-tab sesi (`+` / `×`), *first-run disclaimer*, dan *foreground service* agar proses tetap hidup di latar belakang.
- **Bootstrap Debian 13 (Trixie) ARM64 100% Offline:** *rootfs* Debian ARM64 dibundel di dalam APK (dengan fallback unduhan otomatis) sehingga siap dipakai tanpa menunggu download saat pertama dibuka.
- **APT Siap Pakai (Termux PRoot `5.1.107.102`):** langsung mendukung `apt update` dan `apt install` dari repositori resmi Debian ARM64 (`ssh`, `git`, `python3`, `nodejs`, `nano`, `vim`, `gcc`, `tmux`, `nginx`, `redis`, `sqlite3`, dll.) — terverifikasi berjalan mulus di Android 14 (`arm64-v8a`).
- **Install Interaktif (`command_not_found_handle`):** ketik perintah yang belum terpasang (misal `ssh`, `nano`, `git`, `python3`) → otomatis muncul tawaran `Install '<paket>' now? [y/N]`.
- **Panduan Modular (`liter-help`):** ketik `liter-help`, `liter-help docker`, `liter-help server`, `liter-help dev`, atau `liter-help net` langsung di terminal.
- **Copy-Paste & Integrasi Android ↔ Debian:**
  - Tombol **PASTE** satu ketuk dengan *Bracketed Paste Mode* (aman untuk skrip multi-baris).
  - Seleksi teks langsung & shortcut keyboard fisik (`Ctrl+Shift+C`, `Ctrl+Shift+V`, `Ctrl+Shift+T`, `Ctrl+Shift+W`).
  - **Android Share Intent:** bagikan teks/skrip dari aplikasi lain langsung ke LiTer (paste ke terminal atau simpan ke `~/shared.sh`).
  - **CLI Clipboard Bridge:** `clip-get` (baca clipboard Android) dan `clip-set` (salin output ke clipboard Android).
  - Akses penyimpanan internal Android melalui `/sdcard`.

---

## Disclaimer: Mengapa Docker & Aplikasi Sejenis Tidak Bisa Berjalan Langsung

**LiTer** berjalan di *user-space* Android menggunakan **PRoot** (emulasi `chroot` dan *fake root* `-0` tanpa akses *root* perangkat). Karena batasan keamanan **kernel Android & SELinux** (sama seperti di Termux non-root), aplikasi yang membutuhkan akses *kernel-level* berikut **tidak dapat dijalankan langsung secara lokal**:

| Kategori | Contoh Aplikasi | Alasan Teknis | Alternatif di LiTer |
| :--- | :--- | :--- | :--- |
| **Container Engine** | Docker daemon (`dockerd`), `containerd`, `k3s`, LXC, Podman, Flatpak, Snap | Membutuhkan Linux kernel *namespaces* (`CLONE_NEWNET`/`PID`/`MOUNT`), `cgroups`, `overlayfs`, dan `veth`/`iptables` yang diblokir Android non-root serta sering tidak diaktifkan di kernel bawaan pabrikan. | Gunakan **Docker Remote CLI** ke PC/VPS via SSH (`DOCKER_HOST=ssh://user@server`). |
| **Init / Service Manager** | `systemd` (`systemctl`) | Tidak berjalan sebagai PID 1 dengan akses `cgroups` kernel. | Jalankan service langsung di terminal atau di dalam `tmux`. |
| **Mount & Virtual FS** | `mount`, FUSE, `sshfs`, `loop` device | Membutuhkan kapabilitas kernel `CAP_SYS_ADMIN`. | Akses file Android lewat `/sdcard` atau transfer via `scp`/`rsync`. |
| **Jaringan Privileged** | Port `< 1024` (80, 443, 22), VPN TUN/WireGuard kernel, `nmap -sS` | Membutuhkan `CAP_NET_BIND_SERVICE` / `CAP_NET_RAW` / `/dev/net/tun`. | Gunakan port `> 1024` (mis. `8080`, `8022`, `3000`) dan `nmap -sT`. |

> **Catatan:** Menjalankan `dockerd` lokal di Android umumnya membutuhkan perangkat yang sudah *root* **plus** *custom kernel* yang mengaktifkan modul Docker, atau virtualisasi penuh via QEMU (sangat berat tanpa `/dev/kvm`). Untuk penggunaan harian di HP/tablet, **LiTer** difokuskan pada utilitas CLI Debian native yang ringan, cepat, dan aman tanpa mengubah sistem Android.

---

## Android (Debian ARM64 via PRoot)

### Langkah Build (Windows PowerShell)
```powershell
cd android

# 1. Unduh binary PRoot arm64-v8a terbaru (Termux proot + libtalloc + libandroid-shmem)
powershell -ExecutionPolicy Bypass -File .\scripts\fetch-proot.ps1

# 2. (Opsional, untuk APK offline) Unduh Debian ARM64 rootfs ke android/app/src/main/assets/
powershell -ExecutionPolicy Bypass -File .\scripts\fetch-rootfs.ps1

# 3. Build Debug APK
gradle assembleDebug --no-daemon

# 4. Install ke perangkat Android (arm64-v8a) via ADB
adb install -r .\app\build\outputs\apk\debug\app-debug.apk
```

---

## Windows (Alpine WSL2 + Native Docker — 1 File `LiTer.exe`)

Pengganti Docker Desktop yang jauh lebih hemat disk (~200 MB di folder `wsl\` sebelah `LiTer.exe` + `sparseVhd=true`) dan hemat RAM (`autoMemoryReclaim=gradual`), dikemas dalam **1 file tunggal `LiTer.exe` (~127 KB)** berdesain **Modern Dark Dashboard** ala Laragon:

- **Sidebar & 4 Kartu Status Live:** pantau distro WSL2, Docker Engine, Autostart, dan ukuran `ext4.vhdx`.
- **Container Manager (`1 Folder = 1 Project` di `containers\`):**
  - Deteksi otomatis folder kosong sebagai `(Empty Project)` maupun `docker-compose.yml` manual.
  - **+ Create Project (Multi-Modul):** centang kombinasi modul (*PHP 8.3 Apache+SQLite, SQLite Web UI, Nginx, Node.js, Python, MySQL, MariaDB, PostgreSQL, Redis, WordPress, phpMyAdmin, Adminer, n8n, Mailpit*) atau pakai **Quick Preset**, lengkap dengan indikator dependensi & deteksi bentrok port otomatis!
- **Aksi cepat CLI:**
  ```powershell
  .\LiTer.exe                 # Buka Dashboard Modern LiTer (auto-install saat klik Start All / Terminal)
  .\LiTer.exe stop            # Matikan VM agar RAM kembali 0 MB
  .\LiTer.exe autostart on    # Autostart dockerd senyap saat Windows login
  .\LiTer.exe uninstall       # Hapus distro WSL2 (folder containers\ tetap aman)
  ```

Untuk build `LiTer.exe` dari source (`windows/src/*.cs`, memakai `csc.exe` bawaan Windows):
```powershell
cd windows
powershell -ExecutionPolicy Bypass -File .\build-exe.ps1
```

Panduan lengkap versi Windows tersedia di [`windows/README.md`](windows/README.md).

---

## Linux / Debian Homelab Dashboard

Dashboard web modern tanpa dependensi eksternal (*pure Python 3 stdlib + Docker*) untuk mengelola server/homelab Debian atau Ubuntu dengan sistem **1 folder = 1 project** yang identik dengan versi Windows:

```bash
cd linux
sudo bash install.sh          # Install python3, Docker, & aktifkan systemd service (port 9090)
```
Atau install langsung lewat paket `.deb`:
```bash
sudo apt install ./liter-homelab_1.0.0_all.deb
```

Panduan lengkap versi Debian/Linux tersedia di [`linux/README.md`](linux/README.md).

---

## Dokumentasi Teknis

Penjelasan mendalam mengenai arsitektur, *tech stack*, struktur proyek, dan siklus hidup aplikasi tersedia di:
- [`dokumen/LITER_DOCUMENTATION.md`](dokumen/LITER_DOCUMENTATION.md)

---

## Lisensi & Atribusi Pihak Ketiga

**LiTer** dirilis di bawah lisensi **GNU General Public License v3.0 (GPLv3)** — lihat file [`LICENSE`](LICENSE) untuk detail lengkap.

Proyek ini memanfaatkan komponen *open-source* berikut:
- [Termux `termux-app` (`terminal-view` & `terminal-emulator`)](https://github.com/termux/termux-app) — GPLv3 / Apache-2.0
- [Termux `proot`](https://github.com/termux/proot) — GPLv2+
- [Termux `proot-distro` (Debian ARM64 rootfs)](https://github.com/termux/proot-distro) — GPLv3 / Debian DFSG
- [`libtalloc`](https://talloc.samba.org/) — LGPLv3+
- [`libandroid-shmem`](https://github.com/termux/libandroid-shmem) — Apache-2.0
- [Apache Commons Compress](https://commons.apache.org/proper/commons-compress/) — Apache-2.0
- [XZ for Java (Tukaani)](https://tukaani.org/xz/java.html) — Public Domain / 0BSD
