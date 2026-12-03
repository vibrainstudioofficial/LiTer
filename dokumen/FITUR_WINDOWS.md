# Detail Fitur LiTer for Windows

Dokumen ini menjelaskan secara rinci seluruh fitur, arsitektur, mode distribusi (**Portable** & **Setup Installer**), manajemen container Docker, serta utilitas CLI pada **LiTer (*Linux Terminal*) for Windows**.

---

## 1. Gambaran Umum

**LiTer for Windows** adalah workstation development Linux & **Docker Engine native** yang ringan untuk **Windows 10/11 (x64)** di atas **WSL2** tanpa memerlukan Docker Desktop. Seluruh antarmuka desktop dan installer dibangun memakai `WinForms` C# (.NET Framework bawaan Windows via `csc.exe`) tanpa ketergantungan SDK eksternal.

- **Dashboard & Engine CLI:** [LiTer.cs](file:///d:/docker/termul/windows/src/LiTer.cs), [OllamaManager.cs](file:///d:/docker/termul/windows/src/OllamaManager.cs), [ContainerModal.cs](file:///d:/docker/termul/windows/src/ContainerModal.cs), [ModernUi.cs](file:///d:/docker/termul/windows/src/ModernUi.cs)
- **Setup Installer Wizard:** [SetupWizard.cs](file:///d:/docker/termul/windows/setup-src/SetupWizard.cs)
- **Provisioning Alpine & Docker:** [setup-alpine.sh](file:///d:/docker/termul/windows/scripts/setup-alpine.sh)
- **Build Script Binary Windows:** [build-exe.ps1](file:///d:/docker/termul/windows/build-exe.ps1)

---

## 2. Dua Model Distribusi Windows (`Portable` vs `Setup`)

LiTer menyediakan dua varian executable di root maupun folder [windows](file:///d:/docker/termul/windows) yang berbagi codebase inti:

| Aspek | **Model Portable** ([LiTer-Portable.exe](file:///d:/docker/termul/LiTer-Portable.exe)) | **Model Setup Installer** ([LiTer-Setup.exe](file:///d:/docker/termul/LiTer-Setup.exe)) |
| :--- | :--- | :--- |
| **Ukuran Binary** | ~166.5 KB (mandiri) | ~230.0 KB (membundel `LiTer.exe` di dalamnya) |
| **Cara Pakai** | Langsung klik ganda di folder mana saja / SSD eksternal | Jalankan wizard instalasi terpandu + cek prasyarat |
| **Lokasi Aplikasi** | Folder tempat `LiTer-Portable.exe` berada | Default `%LocalAppData%\Programs\LiTer` (bisa diubah) |
| **Lokasi Data (`wsl\`, `containers\`, `cache\`)** | Di folder yang sama dengan executable (`AppDir`) | Terpisah melalui `liter-config.ini` (default `%LocalAppData%\LiTer`, bisa diarahkan ke `D:\LiTerData`) |
| **Cek Requirement & Auto-WSL2** | Cek `wsl.exe` saat Install (tawarkan dialog UAC aktivasi WSL2 jika belum aktif) | **System Requirement Checker otomatis** + **checkmark auto-install WSL2** + `RunOnce --resume` jika butuh restart |
| **Integrasi Windows** | Tidak membuat shortcut / entri Apps & Features | Membuat shortcut Start Menu & Desktop + terdaftar di *Apps & Features* (`--uninstall`) |

### Deteksi Mode di `LiTer.exe`
- Executable yang namanya mengandung kata `portable` (seperti `LiTer-Portable.exe`) selalu berjalan dalam **Mode Portable** dan menyimpan semua data (`wsl\`, `containers\`, `cache\`) di sebelah file `.exe`.
- Jika `liter-config.ini` ditemukan di folder aplikasi (`DataDir=...`), aplikasi otomatis berjalan dalam **Mode Installed (Setup)** dan mengarahkan `wsl\`, `containers\`, dan `cache\` ke folder data pilihan user.
- Mode yang sedang aktif ditampilkan pada judul jendela dashboard dan pada kartu **Workspace & Resource Configuration** di halaman *Settings & WSL2*.

---

## 3. Fitur Setup Installer (`LiTer-Setup.exe`)

[SetupWizard.cs](file:///d:/docker/termul/windows/setup-src/SetupWizard.cs) menyediakan alur instalasi 3 tahap plus mode `--resume` dan `--uninstall`:

### A. System Requirement Checker Real-Time (Tanpa Perlu Admin Saat Membuka)
Saat installer dibuka (dan dapat dijalankan ulang lewat tombol `Cek Ulang`), sistem memeriksa:
1. **Sistem Operasi:** mendeteksi Windows 64-bit dan build Windows (`Build 19041+` disarankan untuk WSL2).
2. **Virtualisasi Hardware (VT-x / AMD-V):** mengecek `HypervisorPresent` dan `VirtualizationFirmwareEnabled`; menampilkan peringatan beserta saran BIOS jika terdeteksi mati.
3. **WSL2 & Virtual Machine Platform:** mengecek `wsl.exe`, service `LxssManager` / `wslservice` serta `vmcompute` / `HvHost`, status `wsl --status`, dan status `RebootPending` tanpa memicu prompt UAC terlebih dahulu.
4. **Ruang Disk & Sumber Paket Alpine/Docker:** mengecek kapasitas kosong drive target (`DataDir`) dan konektivitas ke repo `dl-cdn.alpinelinux.org` maupun ketersediaan cache lokal `alpine-minirootfs-*.tar.gz`.

### B. Checkmark Bantuan Instalasi Otomatis
- **Install & Aktifkan WSL2 secara otomatis:** otomatis tercentang jika WSL2 belum aktif. Saat dijalankan, installer meminta elevasi Administrator (UAC) untuk mengaktifkan fitur `Microsoft-Windows-Subsystem-Linux`, `VirtualMachinePlatform`, menjalankan `wsl --install --no-distribution`, dan menetapkan `wsl --set-default-version 2`.
- **Auto-Resume Setelah Restart (`3010`):** jika aktivasi WSL2 dari nol membutuhkan restart Windows, Setup menyimpan state ke `%LocalAppData%\LiTer\setup-pending.ini`, mendaftarkan `RunOnce` (`LiTerSetupResume`), dan otomatis melanjutkan pemasangan Alpine + Docker setelah login kembali.
- **Pasang Distro LiTer:** mengimpor Alpine Linux dan memasang Docker Engine + Docker Compose secara otomatis sambil menampilkan log instalasi real-time di dalam wizard.
- **Shortcut & Uninstaller:** membuat shortcut Desktop, Start Menu (`LiTer` & `Uninstall LiTer`), dan entri *Apps & Features* Windows (`HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\LiTer`).
- **Autostart saat Windows dimulai (Opsional):** mendaftarkan Task Scheduler login Windows jika dicentang.

### C. Mode Uninstall (`--uninstall`)
- Antarmuka konfirmasi dark-mode dengan opsi checkmark untuk menghapus distro WSL2 `LiTer` dan task autostart sekaligus, sambil **tetap menjaga folder `containers\` milik user agar proyek tidak hilang**.
- Membersihkan shortcut Desktop/Start Menu, entri registry Uninstall, dan folder aplikasi.

---

## 4. Arsitektur WSL2, Docker Engine & Efisiensi Resource

- **Alpine Linux Ultra-Ringan:** mengunduh/memakai cache `alpine-minirootfs` (~3.7 MB) dan mengimpornya sebagai distro WSL2 bernama `LiTer` (`wsl --import ... --version 2`).
- **Docker Engine Native Tanpa Docker Desktop:** provisioning melalui [setup-alpine.sh](file:///d:/docker/termul/windows/scripts/setup-alpine.sh) memasang `docker`, `docker-cli-compose`, `bash`, `bash-completion`, `ca-certificates`, `curl`, `git`, `nano`, `openssh-client`, `shadow`, dan `tzdata`.
- **Daemon `dockerd` & Keepalive Stabil:**
  - `/usr/local/bin/liter-boot.sh` menjalankan `/usr/bin/dockerd --userland-proxy-path=/usr/bin/docker-proxy` dengan deteksi socket `/var/run/docker.sock` (`docker info`) yang kompatibel dengan BusyBox Alpine.
  - `/usr/local/bin/liter-keepalive` menjaga VM WSL2 tetap hidup selama Docker aktif (dihentikan bersih saat **Stop All**).
  - Mekanisme *self-heal* di `EnsureDockerReady()` otomatis memperbaiki skrip boot/keepalive pada instalasi lama bila diperlukan.
- **Hemat Disk (`sparseVhd=true`):** otomatis mengaktifkan `wsl --manage LiTer --set-sparse true` saat instalasi dan menyediakan tombol **Prune Docker & Shrink Disk** (`docker system prune -af`) agar ukuran `ext4.vhdx` mengecil kembali.
- **Hemat RAM & Kontrol 0 MB:** menyediakan template `.wslconfig` (`wslconfig.example` dengan `autoMemoryReclaim=gradual`) dan tombol **Stop All (0 MB)** (`wsl --terminate LiTer`).
- **Autostart Terpadu:** dua checkbox tersinkronisasi di **Sidebar** dan **Settings & WSL2** mengatur scheduled task `LiTer-Docker-Autostart` (`AtLogOn`) untuk menjalankan `liter-keepalive` secara senyap di latar belakang.

---

## 5. Dashboard Desktop Modern (`WinForms` Dark-Mode)

Antarmuka utama di [LiTer.cs](file:///d:/docker/termul/windows/src/LiTer.cs) & [ModernUi.cs](file:///d:/docker/termul/windows/src/ModernUi.cs) memakai tema gelap dengan **DWM Dark Titlebar** dan **High-DPI Awareness** (`SetProcessDPIAware`), terbagi menjadi:

1. **Sidebar & Quick Engine Controls:**
   - Indikator live status engine (`Not Installed`, `Docker Idle`, `Docker Running`).
   - Tombol `▶ Start All`, `>_ Open Terminal` (membuka Windows Terminal `wt.exe` atau `wsl.exe` langsung di `/containers`), `⏹ Stop All (0 MB)`, serta checkmark **Autostart saat Windows dimulai**.
2. **Halaman `Dashboard & Projects`:**
   - **5 Kartu Status Live** (diperbarui otomatis tiap 7 detik dengan 1 probe WSL terpadu): `WSL2 DISTRO`, `DOCKER ENGINE`, `OLLAMA AI`, `AUTOSTART`, dan `DISK (VHDX)`.
   - **Aksi Cepat Atas:** `📂 Containers` (buka folder `containers\` di Explorer), `🐳 Docker PS`, dan `↻ Refresh`.
   - **Tabel `PROJECTS & CONTAINERS`:** pola `1 Folder = 1 Project` — memindai subfolder di `containers\` untuk file `docker-compose.yml`, `docker-compose.yaml`, `compose.yml`, atau `compose.yaml`. Folder kosong tetap tampil sebagai `(Empty Project)`. Klik ganda baris project untuk langsung mengedit.
   - **Panel `RECENT ACTIVITY`:** ringkasan log terbaru di bagian bawah dashboard.
3. **Halaman `Activity Console`:**
   - Konsol log lengkap seluruh operasi instalasi, WSL2, dan output `docker compose`, lengkap dengan tombol `Clear Log`.
4. **Halaman `Settings & WSL2`:**
   - Menampilkan mode aktif, `App Dir`, `Containers`, dan lokasi `ext4.vhdx`.
   - Checkmark Autostart Windows, tombol **Edit `.wslconfig` (RAM)**, **Prune Docker & Shrink Disk**, serta **Distro Lifecycle** (`Install / Reinstall` & `Uninstall LiTer`).

---

## 6. Create & Edit Project: Wizard Terpandu, Mode Manual & Live Build Console

Modal di [ContainerModal.cs](file:///d:/docker/termul/windows/src/ContainerModal.cs) menawarkan **2 cara pembuatan project**:

### A. Wizard Terpandu (4 Langkah)
1. **Step 1 — Pilih Tech Stack:**
   - `PHP 8.3 + SQLite` (`php` + `sqliteweb`, opsional `mailpit`, `redis`)
   - `PHP 8.3 + MySQL + Adminer` (`php` + `mysql` + `adminer`, opsional `phpmyadmin`, `redis`, `mailpit`)
   - `WordPress + MariaDB` (`wordpress` + `mariadb`, opsional `phpmyadmin`, `adminer`, `mailpit`)
   - `Node.js 22 + Postgres + Redis` (`nodejs` + `postgres` + `redis`, opsional `adminer`, `mailpit`)
   - `Python 3.12 + PostgreSQL` (`python` + `postgres`, opsional `redis`, `adminer`)
   - `n8n Automation` (`n8n`, opsional `postgres`, `redis`)
   - `Custom Image (Docker Hub)` (image bebas dari `hub.docker.com` + opsional `mariadb`, `postgres`, `redis`)
2. **Step 2 — Template Standar & Pengaturan Dasar:** mengatur nama project, kredensial database default, centang modul inti/tambahan, serta tombol pencarian **Docker Hub**.
3. **Step 3 — Konfirmasi & Cek Modul Composer:** meninjau daftar modul, host port hasil alokasi anti-bentrok, validasi dependensi (mis. database SQL untuk WordPress/phpMyAdmin), serta panduan koneksi antar-service di jaringan `app-net`.
4. **Step 4 — Create + Live Building Console:** menulis `docker-compose.yml` (serta starter `app/index.php` + `data/database.sqlite` atau `html/index.html` bila memakai modul PHP/Nginx), menyalakan `dockerd` jika belum aktif, dan langsung menjalankan `docker compose up -d` dengan output streaming di dalam modal.

### B. Mode Manual + Preview YAML
- Menyusun stack multi-service bebas dari 14 modul bawaan atau menambahkan image custom dari `hub.docker.com`.
- **Auto-Avoid & Deteksi Bentrok Port:** memeriksa port yang sudah dipakai project lain di `containers\` serta bentrok antar-modul dalam satu stack.
- **Live Preview & Edit YAML:** hasil `docker-compose.yml` tampil real-time dan dapat langsung diedit maupun dijalankan (*Simpan* atau *Simpan & Run*).

### C. Katalog 14 Modul Docker Bawaan

| Modul | Image | Port Default | Peran |
| :--- | :--- | :---: | :--- |
| **PHP 8.3 (Apache+SQLite)** | `php:8.3-apache` | `8080` | Web PHP + Apache + starter SQLite |
| **SQLite Web UI** | `coleifer/sqlite-web` | `8083` | Browser UI untuk `database.sqlite` |
| **Nginx (Web Server)** | `nginx:alpine` | `8088` | Static HTML / reverse proxy |
| **Node.js 22 (App)** | `node:22-alpine` | `3000` | Runtime aplikasi Node.js |
| **Python 3.12 (App)** | `python:3.12-alpine` | `8000` | Runtime aplikasi Python |
| **WordPress (Apache)** | `wordpress:latest` | `8085` | CMS WordPress siap pakai |
| **n8n (Automation)** | `n8nio/n8n:latest` | `5678` | Workflow automation self-hosted + bridge Ollama |
| **Open WebUI (AI Chat)** | `ghcr.io/open-webui/open-webui:main` | `3080` | Web UI ala ChatGPT terhubung ke Ollama Portable |
| **MariaDB 11** | `mariadb:11` | `3307` | Database SQL kompatibel MySQL |
| **MySQL 8** | `mysql:8` | `3306` | Server database MySQL 8 |
| **PostgreSQL 16** | `postgres:16-alpine` | `5432` | Database relasional PostgreSQL |
| **Redis 7** | `redis:7-alpine` | `6379` | Cache & message queue in-memory |
| **Adminer** | `adminer:latest` | `8082` | Web UI multi-database (MySQL/MariaDB/Postgres) |
| **phpMyAdmin** | `phpmyadmin:latest` | `8081` | Web UI khusus MySQL / MariaDB |
| **Mailpit** | `axllent/mailpit:latest` | `8025` | Email testing server lokal |

### D. Toolbar Aksi Project & Deteksi URL Aplikasi
- `+ Create Project`, `✏ Edit`, `▶ Run` (`docker compose up -d`), `⏹ Stop` (`docker compose down`), `🌐 Open`, dan `🗑 Hapus` (`docker compose down -v` lalu hapus folder).
- Tombol **🌐 Open** memprioritaskan service aplikasi web utama (mis. `wordpress`, `php`, `nginx`, `nodejs`, `python`, `n8n`) terlebih dahulu di atas service DB/UI pendukung agar URL yang dibuka langsung mengarah ke aplikasi utama.

---

## 7. Lingkungan Terminal Linux & Perintah CLI

- **Workspace Symlink:** folder `containers\` otomatis ditautkan ke `/containers` dan `/root/containers`; drive Windows tersedia di `/mnt/c`, `/mnt/d`, dst.
- **Clipboard Bridge Windows:** `clip-get` (baca clipboard Windows) dan `clip-set` (salin output ke clipboard Windows lewat `clip.exe`).
- **Helper Interaktif & Panduan:**
  - `liter-help` (`docker`, `disk`, `dev`, `net`)
  - `command_not_found_handle()` dengan konfirmasi `[y/N]` untuk memasang paket Alpine (`apk add --no-cache`).
- **Mode CLI `LiTer.exe`:**
  - `LiTer.exe boot` — nyalakan WSL2 `dockerd` & Ollama Portable (bila Auto-Sync aktif)
  - `LiTer.exe install [--force]` — pasang distro `LiTer` dengan output progres di stdout
  - `LiTer.exe stop` — matikan Ollama Portable + VM WSL2 (`wsl --terminate LiTer`) ke 0 MB RAM
  - `LiTer.exe ollama start|stop|status|install|pull <model>` — kelola Ollama Portable dari CLI
  - `LiTer.exe autostart on|off` — aktifkan/nonaktifkan task autostart Windows
  - `LiTer.exe uninstall` — hapus task autostart, distro WSL2, dan folder `wsl\` (menjaga `containers\` & `ollama\`)

---

## 8. Local AI Portable — Ollama Engine & Bridge Container

Diimplementasikan di [OllamaManager.cs](file:///d:/docker/termul/windows/src/OllamaManager.cs) agar AI lokal berjalan **Full Portable** (pakai GPU Windows penuh, tanpa membebani `ext4.vhdx` atau batas RAM `.wslconfig`):

- **Lokasi Mandiri (`<DataDir>\ollama\`):** menyimpan `ollama.exe`, library GPU/CPU (`lib/`), skrip portabel `ollama-cli.cmd`, serta seluruh model LLM di `ollama\models\` (`OLLAMA_MODELS`). Bila folder LiTer dipindahkan ke drive lain / USB / PC lain, seluruh runtime & model ikut berpindah.
- **Sync & Browse Katalog Model Ollama ([OllamaCatalogModal.cs](file:///d:/docker/termul/windows/src/OllamaCatalogModal.cs)):** tombol **🔍 Browse / Sync** menarik daftar model langsung dari `ollama.com/search` (populer, terbaru, coding, tools, vision, reasoning, embedding) dengan cache offline `<DataDir>\cache\ollama-catalog.tsv`, lalu memuat semua varian tag + ukuran GB dari `/library/<model>/tags`, menandai model ringan vs berat, menandai yang sudah terpasang (`✓ Sudah Terpasang`), dan mendukung tombol **✕ Batal** saat download (`ollama pull`).
- **Auto-Sync Mengikuti LiTer:** jika opsi *"Ikut aktif otomatis saat LiTer dibuka / Start All"* dicentang (default aktif), Ollama Portable otomatis menyala saat LiTer dibuka atau klik **▶ Start All**, dan berhenti bersih bersama **⏹ Stop All (0 MB)** agar RAM & VRAM kembali ke **0 MB**.
- **3 Opsi Instalasi:** **⬇ Download Portable** langsung dari rilis resmi `ollama/ollama` (`ollama-windows-amd64.zip` dengan progress bar & cancel), **📦 Import ZIP** lokal offline, atau **📋 Salin Sistem** bila Ollama sudah terpasang di Windows.
- **Bridge ke Container Docker (`host.docker.internal:11434`):** skrip `/usr/local/bin/liter-boot.sh` otomatis menyetel `--host-gateway-ip` ke IP gateway Windows WSL2 sehingga container seperti **Open WebUI**, **n8n**, **Python**, **Node.js**, dan **PHP** dapat memanggil `http://host.docker.internal:11434` tanpa konfigurasi IP manual.
- **Skrip Cadangan PowerShell/CMD:** tersedia di [windows](file:///d:/docker/termul/windows) ([install-liter.ps1](file:///d:/docker/termul/windows/install-liter.ps1), [LiTer.cmd](file:///d:/docker/termul/windows/LiTer.cmd), [liter-stop.cmd](file:///d:/docker/termul/windows/liter-stop.cmd), [enable-autostart.ps1](file:///d:/docker/termul/windows/enable-autostart.ps1), [disable-autostart.ps1](file:///d:/docker/termul/windows/disable-autostart.ps1), [uninstall-liter.ps1](file:///d:/docker/termul/windows/uninstall-liter.ps1)).
