la ini # LiTer — Linux Terminal (Dokumentasi Teknis Lengkap)

**LiTer** (*Linux Terminal*, `applicationId: com.liter.app`) adalah aplikasi emulator terminal Android bergaya terminal desktop Linux murni yang menjalankan lingkungan **Debian ARM64** secara penuh di *user-space* (**PRoot**) tanpa memerlukan akses *root*.

LiTer dirancang agar tampil bersih tanpa GUI tambahan, responsif untuk layar sentuh maupun keyboard fisik, siap pakai secara offline sejak peluncuran pertama, serta memiliki integrasi **copy-paste dua arah** antara Android dan shell Linux.

---

## 1. Arsitektur Sistem

LiTer menggunakan pendekatan **Terminal Emulator + Termux PRoot (`5.1.107.102`) + Offline Debian ARM64 Rootfs**, sehingga seluruh repositori resmi paket Debian ARM64 (`apt`) langsung dapat digunakan tanpa perlu mengompilasi ulang ribuan paket seperti ekosistem Bionic.

```mermaid
flowchart TD
    UI["MainActivity (Linux Terminal UI)\nMulti-Tab • TerminalView (Low-Latency) • Extra Keys • Disclaimer • Share Intent"]
    SVC["TerminalService (Foreground Service)\nMenjaga sesi Debian tetap hidup di latar belakang"]
    BOOT["DebianBootstrapManager\nEkstraksi offline .tar.xz (v2) • Config DNS & APT • liter-help modular"]
    CLIP["ClipboardBridgeServer (127.0.0.1)\nLoopback TCP + Token Acak 128-bit per Sesi"]
    PROOT["ProotSessionFactory\nTermux PRoot 5.1.107.102 + libtalloc + libandroid-shmem + libtermux (PTY)"]
    DEB["Debian 13 Trixie ARM64 Rootfs\n/bin/bash --login • apt • ssh • git • python3 • /sdcard"]

    UI <--> SVC
    SVC --> BOOT
    SVC --> CLIP
    SVC --> PROOT
    BOOT --> DEB
    PROOT --> DEB
    DEB <-->|"clip-get / clip-set (/dev/tcp)"| CLIP
```

### Penjelasan Lapisan Arsitektur

1. **Presentation / UI Layer (`MainActivity`, `ExtraKeysBar`)**
   - Menggunakan engine rendering terminal `com.termux.view.TerminalView` (VT100, xterm-256color, truecolor, seleksi teks, *pinch-to-zoom*).
   - **Input Low-Latency:** `shouldEnforceCharBasedInput()` diset `false` (`InputType.TYPE_NULL`, standar Termux) agar setiap ketikan langsung dikirim ke PTY tanpa *composition buffer* IME/Gboard.
   - Header minimalis 36dp berisi daftar tab sesi (`+` / `×`, update judul *in-place* tanpa *layout thrashing*), tombol `PASTE` satu ketuk, dan tombol `⌨` untuk *show/hide* bar tombol cepat 2 baris (`ESC`, `TAB`, `CTRL`, `ALT`, panah, simbol shell, `COPY`, `PASTE`).
   - **First-Run Disclaimer:** dialog informasi sekali tampil saat pertama kali aplikasi dibuka (disimpan di `SharedPreferences`), menjelaskan kemampuan mode non-root PRoot dan batasannya.

2. **Lifecycle & Background Layer (`TerminalService`)**
   - Menjalankan *Foreground Service* (`foregroundServiceType="specialUse"` via `ServiceCompat.startForeground` dengan *safe fallback*) agar sesi shell Debian dan proses yang sedang berjalan (`apt`, `ssh`, `python`, `vim`) tidak terhenti saat berpindah aplikasi.
   - Mengelola daftar `TerminalSession` aktif (kapasitas *scrollback* 2000 baris per sesi) dan siklus hidup `ClipboardBridgeServer`.

3. **Runtime & PRoot Execution Layer (`ProotSessionFactory`)**
   - Membundel binary resmi **Termux PRoot `5.1.107.102`** beserta dependensinya di `app/src/main/jniLibs/arm64-v8a/` dengan `useLegacyPackaging = true`:
     - `libproot.so` (di-*patch* `DT_NEEDED` dari `libtalloc.so.2` → `libtalloc.so` agar kompatibel dengan mekanisme ekstraksi `jniLibs` Android)
     - `libtalloc.so` (`libtalloc 2.5.0`, di-*patch* `SONAME` menjadi `libtalloc.so`)
     - `libandroid-shmem.so` (`0.7`)
     - `libproot-loader.so` & `libproot-loader32.so`
   - Android mengekstrak seluruh `lib*.so` ke `nativeLibraryDir` dengan izin eksekusi (`+x`), mematuhi kebijakan **W^X** pada Android 10–15 (`targetSdk = 34`).
   - Argumen `TerminalSession` diawali `argv[0] = "proot"` diikuti `--link2symlink`, `-0` (*fake root* untuk `apt`/`dpkg`), `-r <rootfs>`, `-b /dev`, `-b /proc`, `-b /sys`, `-b <rootfs>/tmp:/dev/shm`, dan `-b /storage/emulated/0:/sdcard`.

4. **Offline Bootstrap & Rootfs Layer (`DebianBootstrapManager`)**
   - Membundel image resmi **Debian 13 Trixie ARM64** (`debian-arm64-rootfs.tar.xz`, ~33.8 MB) di `app/src/main/assets/` dengan `noCompress += "xz"` agar dapat diekstrak secara *streaming* tanpa menyalin arsip ke cache dan tanpa internet saat *setup* awal (dengan fallback unduhan online jika aset tidak dibundel).
   - Menggunakan `XZCompressorInputStream` + `TarArchiveInputStream` (pure Kotlin/Java) sambil mempertahankan *symlink* (`Os.symlink`), *hardlink* (`Os.link`), dan izin POSIX (`Os.chmod`).
   - Marker versi *rootfs* (`liter-debian-arm64-v2`) memastikan migrasi bersih jika format *rootfs* berubah, dan `refreshConfig()` menyegarkan file konfigurasi penting di setiap startup:
     - `/etc/resolv.conf` (`1.1.1.1`, `8.8.8.8`, izin `0644`)
     - `/etc/hosts` (`127.0.0.1 localhost debian liter`, izin `0644`)
     - `/etc/apt/apt.conf.d/99-liter-proot` (`APT::Sandbox::User "root";` dan `APT::Sandbox::Seccomp "false";`)
     - `/etc/profile.d/termul.sh` (prompt Linux berwarna, alias, dan `command_not_found_handle()` interaktif `[y/N]`)
     - `/usr/local/bin/clip-get`, `/usr/local/bin/clip-set`, dan `/usr/local/bin/liter-help` (modular)

5. **Android ↔ Debian Clipboard Bridge (`ClipboardBridgeServer`)**
   - Server TCP lokal yang hanya mendengarkan di `127.0.0.1` pada port *ephemeral* acak (`ServerSocket(0)`), berjalan di *background thread* dan diamankan dengan token heksadesimal acak 128-bit (`TERMUL_CLIP_TOKEN`) per sesi proses.
   - Protokol ringan (`GET <token>` / `SET <token>`) yang diakses dari skrip Bash murni via `/dev/tcp/127.0.0.1/$TERMUL_CLIP_PORT` tanpa memerlukan paket tambahan seperti `curl` atau `python`.

---

## 2. Tech Stack & Dependensi

| Kategori | Teknologi / Komponen | Versi / Detail | Fungsi |
| :--- | :--- | :--- | :--- |
| **Bahasa** | Kotlin | 2.0.21 (JVM 17) | Logika aplikasi Android, UI, service, dan bootstrapper |
| **Build System** | Gradle + AGP | Gradle 8.9 / AGP 8.6.1 | Konfigurasi build, packaging `jniLibs` & `assets` |
| **Target Platform** | Android SDK | `minSdk 26`, `targetSdk 34`, ABI `arm64-v8a` | Kompatibel Android 8.0 – 15 pada perangkat ARM64 |
| **UI Framework** | AndroidX + Material | `appcompat 1.7.0`, `core-ktx 1.13.1`, `material 1.12.0` | Activity, ServiceCompat, tema gelap minimalis |
| **Concurrency** | Kotlin Coroutines | `kotlinx-coroutines-android 1.8.1` | Ekstraksi *rootfs* asinkron & pembaruan progress UI |
| **Terminal Engine** | Termux `terminal-view` | `v0.119.0-beta.3` (JitPack) | Emulasi VT100/xterm-256color, `libtermux.so` (PTY), seleksi teks |
| **Archive Extraction** | Apache Commons Compress + Tukaani XZ | `commons-compress 1.27.1`, `xz 1.10` | Dekompresi & ekstraksi `.tar.xz` langsung di JVM Android |
| **Linux Virtualization** | Termux `proot` + `libtalloc` + `libandroid-shmem` | `5.1.107.102` / `2.5.0` / `0.7` (`arm64-v8a`) | Menjalankan rootfs Debian user-space tanpa *root* (dukungan Android 14+ syscalls) |
| **Linux Rootfs** | Debian 13 Trixie ARM64 (`termux/proot-distro`) | `v4.29.0` (~33.8 MB `.tar.xz`) | Lingkungan OS Linux Debian penuh (`bash`, `apt`, `dpkg`) |

---

## 3. Struktur Proyek

```text
.
├── LICENSE                                        # Lisensi resmi GNU GPLv3
├── README.md                                      # Ringkasan proyek, logo teks LiTer, dan panduan build
├── .gitignore                                     # Aturan ignore build Gradle, APK, & rootfs besar
├── dokumen/
│   └── LITER_DOCUMENTATION.md                     # Dokumentasi teknis lengkap ini
└── android/
    ├── settings.gradle.kts                        # Nama proyek (LiTer) & repositori (Google, MavenCentral, JitPack)
    ├── build.gradle.kts                           # Plugin AGP & Kotlin
    ├── gradle.properties                          # Konfigurasi JVM & AndroidX
    ├── scripts/
    │   ├── fetch-proot.ps1                        # Pengunduh & ELF-patcher Termux PRoot 5.1.107.102 (arm64-v8a)
    │   └── fetch-rootfs.ps1                       # Pengunduh Debian ARM64 rootfs offline ke app/src/main/assets/
    └── app/
        ├── build.gradle.kts                       # Konfigurasi modul app, ABI arm64-v8a, noCompress xz
        └── src/main/
            ├── AndroidManifest.xml                # Izin, Foreground Service, Share Intent (text/*)
            ├── assets/
            │   └── debian-arm64-rootfs.tar.xz     # (Di-ignore di Git) Bundel offline Debian ARM64 rootfs
            ├── jniLibs/arm64-v8a/
            │   ├── libproot.so                    # Binary utama Termux PRoot 5.1.107.102
            │   ├── libtalloc.so                   # Library talloc 2.5.0 (SONAME dipatch)
            │   ├── libandroid-shmem.so            # Library shared memory Android
            │   ├── libproot-loader.so             # Unbundled loader PRoot 64-bit
            │   └── libproot-loader32.so           # Unbundled loader PRoot 32-bit
            ├── res/
            │   ├── layout/activity_main.xml       # Layout tab bar, TerminalView, bootstrap console, extra keys
            │   ├── drawable/ic_launcher_termul.xml # Ikon vektor LiTer
            │   └── values/{colors,strings,themes}.xml # Palet warna gelap Linux & metadata aplikasi
            └── java/com/termul/app/
                ├── MainActivity.kt                # UI terminal, multi-tab, disclaimer, copy-paste, Share Intent
                ├── TerminalService.kt             # Foreground service penjaga sesi & ClipboardBridgeServer
                ├── DebianBootstrapManager.kt      # Ekstraksi rootfs offline/online & generator config Debian
                ├── ProotSessionFactory.kt         # Pembentuk argumen & environment PRoot untuk TerminalSession
                ├── ClipboardBridgeServer.kt       # Server TCP lokal 127.0.0.1 untuk clip-get & clip-set
                └── ExtraKeysBar.kt                # Bar tombol cepat 2 baris (ESC, TAB, CTRL, ALT, panah, COPY/PASTE)
```

---

## 4. Daftar Fitur Lengkap

### A. Tampilan Terminal Linux Murni
- **Antarmuka gelap minimalis** (`#121216` viewport, `#1B1C22` header bar) dengan font monospace, kursor blok hijau (`#50FA7B`), dan dukungan warna 256-color / truecolor.
- **Input Responsif (Low-Latency):** menggunakan `InputType.TYPE_NULL` tanpa buffer komposisi IME agar ketikan keyboard sentuh maupun fisik terasa instan.
- **Multi-Tab Sesi:** buka banyak shell Debian sekaligus dengan `+`, pindah antar tab, atau tutup tab dengan `×`.
- **Pinch-to-Zoom:** perbesar/perkecil ukuran font terminal secara dinamis (`8sp` – `28sp`).
- **Bar Extra Keys 2 Baris (`⌨`):** `ESC`, `TAB`, `CTRL`, `ALT`, panah, `/`, `-`, `|`, `~`, `HOME`, `END`, `COPY`, `PASTE` yang bisa disembunyikan dengan satu ketukan ikon `⌨`.
- **First-Run Disclaimer:** dialog informasi sekali tampil tentang mode non-root PRoot & batasannya.

### B. Copy-Paste & Integrasi Android ↔ Debian
- **Tombol `PASTE` satu ketuk** di header bar (dan di extra keys bar), menggunakan `TerminalEmulator.paste()` yang mendukung *Bracketed Paste Mode* agar skrip panjang/multi-baris tidak rusak atau tereksekusi prematur di `bash`, `vim`, `nano`, maupun `python`.
- **Seleksi teks langsung** di viewport terminal untuk menyalin output ke clipboard Android.
- **Shortcut Keyboard Fisik ala Linux Desktop:**
  - `Ctrl+Shift+C` / `Ctrl+Shift+V` — Copy / Paste
  - `Ctrl+Shift+T` / `Ctrl+Shift+W` — Buka tab baru / Tutup tab aktif
- **Android Share Intent (`ACTION_SEND`, `text/*`):** bagikan teks atau skrip dari Chrome, WhatsApp, Telegram, atau Notes langsung ke **LiTer** dengan pilihan **Paste into Terminal** atau **Save to `~/shared.sh`**.
- **Utilitas CLI Clipboard di dalam Debian:**
  - `clip-get` — mencetak isi clipboard Android ke `stdout` (contoh: `clip-get > script.sh`)
  - `clip-set` — menyalin `stdin` langsung ke clipboard Android (contoh: `cat log.txt | clip-set`)
- **Akses Penyimpanan Android:** penyimpanan internal perangkat di-*bind mount* ke `/sdcard`.

### C. Lingkungan Debian ARM64 Offline & Bantuan Interaktif
- **Bootstrap 100% Offline:** ekstrak langsung dari *assets* APK saat pertama kali dibuka (tampilan log konsol + progress bar), lalu langsung masuk ke prompt `root@debian:~#`.
- **APT Siap Pakai:** `apt update` dan `apt install` langsung berjalan dengan repositori resmi Debian ARM64 (`trixie`), telah terverifikasi pada Android 14 (misal instalasi `openssh-client`, `nano`, `git`, `python3`, dll.).
- **Interaktif `command_not_found_handle` (`[y/N]`):** mengetik perintah yang belum terpasang (seperti `ssh`, `git`, `curl`, `wget`, `nano`, `vim`, `python3`, `node`, `gcc`, `ping`, `htop`, `tmux`, `jq`, `rsync`, `docker`, dll.) otomatis menampilkan nama paket Debian dan menawarkan instalasi instan dari `/root` (`DEBIAN_FRONTEND=noninteractive`):
  ```text
  Command 'ssh' not found (package: openssh-client).
  Install 'openssh-client' now? [y/N]
  ```
- **Panduan Modular `liter-help`:**
  - `liter-help` — ringkasan APT, integrasi Android (`clip-get`/`clip-set`, `/sdcard`), dan shortcut keyboard
  - `liter-help docker` — panduan kontrol **Docker Remote CLI** via `DOCKER_HOST=ssh://user@host` & batasan lokal
  - `liter-help server` — panduan menjalankan server & database lokal pada port `> 1024` (Python HTTP, Node.js, Redis, SQLite, Nginx `8080`, SSHD `8022`)
  - `liter-help dev` — daftar paket pengembangan (`git`, `python3`, `nodejs`, `build-essential`, `golang-go`, `tmux`, `vim`)
  - `liter-help net` — alat jaringan & remote (`openssh-client`, `mosh`, `rsync`, `dnsutils`, `nmap -sT`)

---

## 5. Catatan Teknis Penting (Android 14+ & PRoot)

Beberapa detail teknis penting yang sudah diselesaikan dalam implementasi LiTer (berguna bagi pengembang yang ingin mem-fork atau berkontribusi):

1. **`argv[0]` pada `TerminalSession`:** `com.termux.terminal.TerminalSession` meneruskan array `args[]` langsung sebagai `argv[]` ke `execvp()`. Elemen `args[0]` **wajib** berisi nama program (`"proot"`), bukan flag pertama—jika `"--link2symlink"` ditaruh di `args[0]`, `getopt()` akan melewatinya dan `dpkg` akan gagal membuat *hardlink* `/var/lib/dpkg/status-old` (`Permission denied` akibat kebijakan SELinux `neverallow untrusted_app app_data_file:file link`).
2. **Patch `SONAME` `libtalloc.so.2` → `libtalloc.so`:** PackageManager Android hanya mengekstrak file berpola `lib*.so` dari `jniLibs/arm64-v8a/`. Skrip `scripts/fetch-proot.ps1` mengganti string null-terminated `libtalloc.so.2\0` menjadi `libtalloc.so\0\0\0` di `libproot.so` dan `libtalloc.so` sehingga `linker64` langsung menemukannya di `nativeLibraryDir`.
3. **Konfigurasi APT PRoot:** Debian `apt` secara default menurunkan privilese ke user `_apt` yang gagal di PRoot; `/etc/apt/apt.conf.d/99-liter-proot` menonaktifkan sandbox tersebut (`APT::Sandbox::User "root";`) dan seluruh file `/etc/resolv.conf` serta `/etc/hosts` diset berizin `0644`.
4. **Urutan Inisialisasi `TerminalView`:** `terminalView.setTextSize(...)` wajib dipanggil sebelum `terminalView.setTypeface(...)` agar `TerminalRenderer` sudah terinisialisasi.
5. **Kompatibilitas Android 14+ Syscalls:** Termux PRoot `5.1.107.102` menerjemahkan *syscall* baru milik Debian Trixie (`glibc 2.41`) seperti `faccessat2` dan `fchmodat2` yang diblokir filter Seccomp Zygote Android 14.

---

## 6. Panduan Build & Instalasi

### Prasyarat Lokal
- **JDK 17**
- **Android SDK** (Platform `android-34`, Build-Tools `34.0.0`)
- **Gradle 8.9+**
- **ADB** (opsional, untuk instalasi langsung ke perangkat via USB)

### Langkah Build (Windows PowerShell)
```powershell
cd android

# 1. Unduh & patch binary Termux PRoot 5.1.107.102 (arm64-v8a)
powershell -ExecutionPolicy Bypass -File .\scripts\fetch-proot.ps1

# 2. Unduh Debian ARM64 rootfs untuk bundel offline (opsional, ~34 MB)
powershell -ExecutionPolicy Bypass -File .\scripts\fetch-rootfs.ps1

# 3. Build Debug APK & salin ke root repositori
gradle assembleDebug --no-daemon
Copy-Item -Force .\app\build\outputs\apk\debug\app-debug.apk ..\LiTer.apk

# 4. Install ke perangkat Android (arm64-v8a) via ADB
adb install -r ..\LiTer.apk
adb shell am start -n com.liter.app/com.termul.app.MainActivity
```

---

## 7. Disclaimer & Batasan Teknis (Mengapa Docker & Aplikasi Sejenis Tidak Didukung Lokal)

**LiTer** berjalan sepenuhnya di *user-space* Android menggunakan **PRoot** (emulasi *root* `-0` dan translasi path melalui `ptrace`, bukan *root* kernel asli). Batasan berikut berasal dari **arsitektur keamanan kernel Android & SELinux** (berlaku sama pada LiTer maupun Termux non-root):

### Yang Berjalan Penuh
- `bash`, `apt`, `dpkg`, `ssh`/`scp`/`mosh`, `git`, `python3`, `nodejs`/`npm`, `gcc`/`g++`/`make`, `golang`, `rust`, `vim`/`nano`, `tmux`, `htop`, `fastfetch`, `ffmpeg`, `jq`, `rsync`, dan ribuan paket CLI Debian ARM64 lainnya.
- Server & database lokal pada **port `> 1024`** (Python HTTP `:8000`, Node.js `:3000`, Redis `:6379`, SQLite3, Nginx `:8080`, SSH Server `:8022`).
- **Docker Remote CLI** (`DOCKER_HOST=ssh://user@ip-server docker ps`) untuk mengendalikan Docker di PC/VPS/server dari perangkat Android.

### Yang Tidak Dapat Dijalankan Secara Lokal (dan Alasannya)
1. **Docker Daemon (`dockerd`), `containerd`, `k3s`, Podman, LXC, Snap, & Flatpak:**
   - Memerlukan fitur kernel Linux seperti *namespaces* (`CLONE_NEWNS`, `CLONE_NEWNET`, `CLONE_NEWPID`, `CLONE_NEWUSER`), `cgroups`, `overlayfs`, *virtual ethernet* (`veth`/`bridge`), dan `iptables`/`nftables`.
   - Pada Android non-root, *syscall* tersebut diblokir oleh SELinux/Seccomp, dan mayoritas kernel bawaan pabrikan HP/tablet tidak mengaktifkan opsi kompilasi kernel Docker (`CONFIG_OVERLAY_FS`, `CONFIG_CGROUP_DEVICE`, `CONFIG_VETH`, dll.). Bahkan *root* saja (Magisk) umumnya belum cukup tanpa *custom kernel*.
2. **`systemd` / `systemctl`:**
   - Tidak ada init PID 1 dan akses manajemen `cgroups` di dalam PRoot. Sebagai gantinya, jalankan service secara langsung di terminal atau di dalam sesi `tmux`.
3. **Kernel Mount, FUSE, & Loop Device (`mount`, `sshfs`, `cryptsetup`, image `.iso`):**
   - Membutuhkan kapabilitas kernel `CAP_SYS_ADMIN` yang dilarang untuk aplikasi *user-space* Android.
4. **Port Sistem `< 1024` & Raw Network Sockets (`nmap -sS`, VPN kernel `/dev/net/tun`):**
   - Membutuhkan `CAP_NET_BIND_SERVICE` / `CAP_NET_RAW`. Gunakan port `> 1024` dan mode TCP connect scan (`nmap -sT`).

> **Catatan tentang Virtualisasi QEMU:** Secara teori, Docker daemon dapat dijalankan di dalam mesin virtual Linux (mis. Alpine Linux di atas `qemu-system-aarch64`) tanpa *root*, namun pada perangkat Android tanpa `/dev/kvm` performanya sangat berat karena menggunakan emulasi CPU murni (TCG). Untuk produktivitas terbaik, gunakan **Docker Remote CLI** via SSH.

---

## 8. Keputusan Desain Distro (Mengapa Android Pakai Debian, Windows Pakai Alpine)

LiTer sengaja memilih distro Linux yang berbeda antara platform **Android (`android/`)** dan rencana **Windows (`windows/`)** karena peran *runtime*-nya berbeda:

| Platform | Distro & Engine | Peran Utama | Alasan Teknis |
| :--- | :--- | :--- | :--- |
| **Android (`android/`)** | **Debian 13 ARM64** (`glibc` + GNU Coreutils + `apt`) di atas **PRoot** | *Workstation* CLI langsung (tanpa Docker daemon lokal) | Seluruh aplikasi, skrip, Python *wheels*, *native addon* Node.js, dan binary ARM64 prebuilt dijalankan langsung di OS utama. Ekosistem `glibc` + GNU Coreutils + `apt` menjamin kompatibilitas maksimal tanpa perlu kompilasi ulang dari *source* (yang berat di HP/tablet). |
| **Windows (`windows/`)** | **Alpine Linux x86_64** (`musl` + `BusyBox` + `apk`) di atas **WSL2 (`sparseVhd=true`)** + **Dashboard `LiTer.exe`** | *Thin host* untuk **Docker Engine + Compose** + **Managed Container Dashboard** | Ukuran rootfs hanya ~3.4 MB (~200 MB total setelah Docker terpasang, di folder `wsl\` + `containers\`), *boot* < 1 detik, `dockerd` *autostart*, RAM standby irit, serta UI Dashboard desktop modern (Multi-Module Create Project, Quick Presets, deteksi bentrok port). |
| **Linux (`linux/`)** | **Debian / Ubuntu Native** + **Python 3 Web Dashboard (`liter-homelab`)** | **Managed Homelab Dashboard** untuk Debian Desktop, Mini-PC, & VPS | Menggunakan Docker Engine native tanpa lapisan WSL2; cukup 1 perintah (`install.sh` atau `liter-homelab_1.0.0_all.deb`) langsung aktif sebagai service `systemd` di port `9090` dengan fitur CRUD multi-modul yang identik dengan versi Windows dan bisa diakses dari browser lokal maupun LAN/tablet. |

---

## 9. Lisensi

**LiTer** dilisensikan di bawah **GNU General Public License v3.0 (GPLv3)**. Lihat file [`LICENSE`](../LICENSE) di root repositori untuk teks lisensi lengkap dan [`README.md`](../README.md) untuk daftar atribusi pustaka pihak ketiga.
