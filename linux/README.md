# LiTer Homelab for Debian (Desktop & Server / Homelab)

Dashboard manajemen **Docker & Multi-Module Project** berdesain gelap modern untuk **Debian / Ubuntu** (Desktop, Mini-PC Homelab, maupun VPS). Tanpa dependensi eksternal—cukup Python 3 bawaan sistem dan Docker!

## Fitur Utama
- **Tinggal Install & Jalan (`systemd` + Desktop Launcher):**
  - Otomatis aktif saat boot dan bisa diakses dari browser lokal (`http://localhost:9090`) maupun dari HP/tablet di jaringan LAN (`http://<ip-server>:9090`).
  - Di **Debian Desktop** (GNOME/XFCE/KDE), **LiTer Homelab** otomatis muncul di menu aplikasi dengan ikon `>_ LiTer` yang sama persis dengan versi Android & Windows.
- **1 Folder = 1 Project (`/opt/liter/containers/<nama>`):** otomatis mendeteksi folder kosong sebagai `Empty Project` maupun file `docker-compose.yml` manual.
- **Create Project Multi-Modul & Quick Presets:** centang kombinasi modul (*PHP 8.3 Apache+SQLite, SQLite Web UI, Nginx, Node.js, Python, MySQL, MariaDB, PostgreSQL, Redis, WordPress, phpMyAdmin, Adminer, n8n, Mailpit*) → otomatis generate `docker-compose.yml` dengan network `app-net`.
- **Deteksi Port Terpakai:** otomatis menghindari bentrok port dengan project lain.
- **Kontrol Penuh dari Browser:** tombol `Run`, `Stop`, `Pull & Update`, `Logs`, `Prune Disk`, kontrol service Docker (`Start`/`Restart`/`Stop`), serta tab **Host & Remote Access** (lengkap dengan perintah `DOCKER_HOST=ssh://...` untuk dihubungkan dari **LiTer Android**).

---

## Cara Install di Debian / Ubuntu

### Opsi 1: 1-Command Installer (Otomatis Pasang Docker Jika Belum Ada)
```bash
cd linux
sudo bash install.sh
```

### Opsi 2: Install Langsung via Paket `.deb`
```bash
sudo apt update
sudo apt install -y ./liter-homelab_1.0.2_all.deb docker.io docker-compose-v2
```
*(Untuk mem-build ulang file `.deb`: jalankan `bash build-deb.sh` di dalam folder `linux/`).*

---

## Perintah CLI (`liter-homelab`)
```bash
liter-homelab open      # Buka dashboard di browser (Debian Desktop)
liter-homelab url       # Tampilkan URL lokal & LAN untuk akses dari tablet/HP
liter-homelab status    # Cek status systemd service
liter-homelab logs      # Lihat log dashboard real-time
liter-homelab restart   # Restart service dashboard
liter-homelab stop      # Hentikan service dashboard
```
