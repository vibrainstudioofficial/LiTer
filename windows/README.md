# LiTer for Windows (Alpine WSL2 + Native Docker Engine)

Lingkungan development Linux super ringan untuk Windows 10/11 dengan **Docker Engine + Docker Compose** native—**tanpa Docker Desktop**!

## Kenapa Alpine WSL2?
- **Super hemat disk:** *rootfs* Alpine hanya ~3.4 MB (~200–250 MB total setelah pasang Docker Engine + Compose + Git + SSH + Bash).
- **Bebas pilih lokasi drive (`D:\`):** file `ext4.vhdx` disimpan di `windows\data\` (atau path kustom via `-InstallDir`) sehingga drive `C:\` tetap lega.
- **Auto-shrink disk (`sparseVhd=true`):** ukuran VHD otomatis mengecil saat kamu menjalankan `docker system prune -af`.
- **Hemat RAM:** otomatis memakai `autoMemoryReclaim=gradual` di `.wslconfig` dan bisa dimatikan jadi **0 MB** kapan saja dengan `liter-stop.cmd`.
- **Autostart `dockerd`:** Docker daemon otomatis menyala saat LiTer dibuka (dan opsional otomatis saat Windows login via Task Scheduler).

## Prasyarat
- Windows 10 (build 19041+) atau Windows 11 dengan **WSL2** aktif.
  Jika WSL2 belum aktif, jalankan sekali di PowerShell (Administrator) lalu restart:
  ```powershell
  wsl --install --no-distribution
  ```

## Cara Pakai (Dashboard Modern — 1 File `LiTer.exe`)
Cukup taruh **`LiTer.exe`** (~127 KB, *self-contained* dengan ikon LiTer) di folder pilihanmu (mis. `D:\LiTer\LiTer.exe`), lalu **klik ganda `LiTer.exe`**:
- **Dashboard Dark-Mode Modern** (DWM dark titlebar + sidebar navigasi + 4 kartu status + tabel project + Activity Console):
  - **▶ Start All / >_ Open Terminal:** saat pertama kali dijalankan otomatis mengunduh Alpine minirootfs (~3.4 MB), mengimpor ke `wsl\`, memasang **Docker Engine + Compose + Bash + `liter-help` + `clip-get`/`clip-set`**, dan menautkan folder `containers\` ke `/containers`.
  - **+ Create Project (Multi-Modul):** pilih beberapa modul (*PHP 8.3 Apache+SQLite, SQLite Web UI, Nginx, Node.js, Python, MySQL, MariaDB, PostgreSQL, Redis, WordPress, phpMyAdmin, Adminer, n8n, Mailpit*) atau pakai **Quick Preset**, lengkap dengan tips dependensi & deteksi bentrok port otomatis.
  - **1 Folder = 1 Project (`containers\`):** folder kosong terdeteksi sebagai `(Empty Project)`, file compose manual langsung terbaca.
- Perintah CLI opsional:
  ```powershell
  .\LiTer.exe stop            # Matikan VM agar RAM kembali 0 MB
  .\LiTer.exe autostart on    # Aktifkan autostart dockerd senyap saat Windows login
  .\LiTer.exe autostart off   # Matikan autostart
  .\LiTer.exe uninstall       # Hapus task autostart & distro WSL2 (folder containers\ tetap aman)
  ```

### Build `LiTer.exe` dari Source
```powershell
cd windows
powershell -ExecutionPolicy Bypass -File .\build-exe.ps1
```
*(Memakai `csc.exe` bawaan Windows 10/11 — tidak perlu install Visual Studio atau .NET SDK).*

*(Alternatif: skrip PowerShell terpisah `install-liter.ps1`, `LiTer.cmd`, `liter-stop.cmd`, `enable-autostart.ps1`, `disable-autostart.ps1`, dan `uninstall-liter.ps1` juga tetap tersedia di folder ini).*
