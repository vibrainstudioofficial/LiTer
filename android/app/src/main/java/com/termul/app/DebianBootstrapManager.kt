package com.termul.app

import android.content.Context
import android.system.Os
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.apache.commons.compress.archivers.tar.TarArchiveInputStream
import org.apache.commons.compress.compressors.xz.XZCompressorInputStream
import java.io.BufferedInputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.net.HttpURLConnection
import java.net.URL

/**
 * Downloads and extracts an official Debian ARM64 rootfs tarball on first run,
 * then configures networking, Linux shell profile, and Android clipboard CLI bridges.
 */
class DebianBootstrapManager(private val context: Context) {

    val rootfsDir: File
        get() = File(context.filesDir, "debian-arm64")

    val readyMarker: File
        get() = File(rootfsDir, ".termul_ready")

    fun isInstalled(): Boolean {
        if (!readyMarker.exists() || !File(rootfsDir, "bin/bash").exists()) return false
        return try {
            readyMarker.readText().trim() == ROOTFS_VERSION
        } catch (_: Exception) {
            false
        }
    }

    fun refreshConfig() {
        if (rootfsDir.exists()) {
            try {
                configureRootfs(rootfsDir)
            } catch (_: Exception) {
            }
        }
    }

    suspend fun ensureInstalled(
        onLog: (String) -> Unit,
        onProgress: (Int) -> Unit
    ): Result<Unit> = withContext(Dispatchers.IO) {
        if (isInstalled()) {
            // Always refresh PRoot-safe configs (DNS, APT sandbox, clipboard CLI) on startup
            try {
                configureRootfs(rootfsDir)
            } catch (_: Exception) {
            }
            onProgress(100)
            return@withContext Result.success(Unit)
        }

        val archiveFile = File(context.cacheDir, "debian-arm64-rootfs.tar.xz")
        try {
            onLog("[liter] Debian ARM64 rootfs not found. Starting offline bootstrap...")
            onProgress(2)

            // Clean any partial previous install
            if (rootfsDir.exists()) {
                onLog("[liter] Cleaning previous incomplete rootfs...")
                rootfsDir.deleteRecursively()
            }
            rootfsDir.mkdirs()

            // 1. Prefer offline bundled rootfs inside APK assets; fall back to download if absent
            val bundledSize = getBundledAssetSize()
            if (bundledSize > 0L) {
                val mb = "%.1f MB".format(bundledSize / (1024.0 * 1024.0))
                onLog("[liter] Using bundled offline Debian ARM64 rootfs ($mb)...")
                onLog("[liter] Extracting rootfs (this may take 20-60s)...")
                onProgress(5)
                context.assets.open(BUNDLED_ASSET_NAME).use { assetStream ->
                    extractTarXzStream(assetStream, bundledSize, rootfsDir, onLog) { pct ->
                        onProgress(5 + (pct * 90) / 100)
                    }
                }
            } else {
                downloadWithFallback(archiveFile, onLog) { pct ->
                    onProgress(5 + (pct * 50) / 100)
                }
                onLog("[liter] Extracting Debian ARM64 rootfs (this may take 30-90s)...")
                FileInputStream(archiveFile).use { fis ->
                    extractTarXzStream(fis, archiveFile.length().coerceAtLeast(1L), rootfsDir, onLog) { pct ->
                        onProgress(55 + (pct * 40) / 100)
                    }
                }
                archiveFile.delete()
            }

            // 2. Configure Debian for PRoot on Android
            onLog("[liter] Configuring DNS, Linux profile, and Android clipboard CLI...")
            configureRootfs(rootfsDir)
            onProgress(98)

            // 3. Mark ready
            readyMarker.writeText("$ROOTFS_VERSION\n")

            onProgress(100)
            onLog("[liter] Bootstrap complete. Launching Debian ARM64 shell...")
            Result.success(Unit)
        } catch (e: Exception) {
            onLog("[liter] ERROR: ${e.message}")
            Result.failure(e)
        }
    }

    private fun downloadWithFallback(
        target: File,
        onLog: (String) -> Unit,
        onPercent: (Int) -> Unit
    ) {
        var lastError: Exception? = null
        for (urlStr in ROOTFS_URLS) {
            try {
                onLog("[liter] Fetching: $urlStr")
                downloadFile(urlStr, target, onLog, onPercent)
                return
            } catch (e: Exception) {
                lastError = e
                onLog("[liter] Mirror failed (${e.message}), trying next...")
            }
        }
        throw lastError ?: IllegalStateException("All Debian rootfs mirrors failed")
    }

    private fun downloadFile(
        urlStr: String,
        target: File,
        onLog: (String) -> Unit,
        onPercent: (Int) -> Unit
    ) {
        var currentUrl = urlStr
        var redirects = 0
        var conn: HttpURLConnection
        while (true) {
            conn = (URL(currentUrl).openConnection() as HttpURLConnection).apply {
                connectTimeout = 20_000
                readTimeout = 60_000
                instanceFollowRedirects = false
                setRequestProperty("User-Agent", "LiTer/1.0 (Android; arm64-v8a)")
            }
            val code = conn.responseCode
            if (code in 300..399 && redirects < 6) {
                val loc = conn.getHeaderField("Location") ?: break
                conn.disconnect()
                currentUrl = URL(URL(currentUrl), loc).toString()
                redirects++
                continue
            }
            if (code != HttpURLConnection.HTTP_OK) {
                conn.disconnect()
                throw IllegalStateException("HTTP $code")
            }
            break
        }

        val totalBytes = conn.contentLengthLong
        val totalMb = if (totalBytes > 0) "%.1f MB".format(totalBytes / (1024.0 * 1024.0)) else "unknown size"
        onLog("[liter] Connected ($totalMb). Downloading...")

        conn.inputStream.use { input ->
            FileOutputStream(target).use { output ->
                val buffer = ByteArray(64 * 1024)
                var downloaded = 0L
                var lastPct = -1
                var read: Int
                while (input.read(buffer).also { read = it } != -1) {
                    output.write(buffer, 0, read)
                    downloaded += read
                    if (totalBytes > 0) {
                        val pct = ((downloaded * 100) / totalBytes).toInt().coerceIn(0, 100)
                        if (pct != lastPct) {
                            lastPct = pct
                            onPercent(pct)
                            if (pct % 20 == 0) {
                                onLog("[liter] Downloaded $pct% (${downloaded / (1024 * 1024)} MB)")
                            }
                        }
                    }
                }
            }
        }
        conn.disconnect()
        onPercent(100)
    }

    private fun getBundledAssetSize(): Long {
        return try {
            context.assets.openFd(BUNDLED_ASSET_NAME).use { it.length }
        } catch (_: Exception) {
            -1L
        }
    }

    private fun extractTarXzStream(
        sourceStream: java.io.InputStream,
        totalSize: Long,
        destDir: File,
        onLog: (String) -> Unit,
        onPercent: (Int) -> Unit
    ) {
        val archiveSize = totalSize.coerceAtLeast(1L)
        var fileCount = 0
        val pendingHardLinks = mutableListOf<Pair<File, File>>()

        CountingInputStream(sourceStream).use { countingIn ->
            BufferedInputStream(countingIn, 64 * 1024).use { bufferedIn ->
                XZCompressorInputStream(bufferedIn).use { xzIn ->
                    TarArchiveInputStream(xzIn).use { tarIn ->
                        var entry = tarIn.nextEntry
                        var lastPct = -1

                        while (entry != null) {
                            // Strip top-level wrapper directory (e.g. debian-trixie-aarch64/)
                            val relPath = stripLeadingComponent(entry.name)
                            if (relPath.isNotEmpty() && !shouldSkip(relPath)) {
                                val outFile = File(destDir, relPath)
                                // Guard against ZipSlip / path traversal
                                if (outFile.canonicalPath.startsWith(destDir.canonicalPath)) {
                                    when {
                                        entry.isDirectory -> {
                                            outFile.mkdirs()
                                            safeChmod(outFile, entry.mode and 0xFFF)
                                        }
                                        entry.isSymbolicLink -> {
                                            outFile.parentFile?.mkdirs()
                                            if (outFile.exists()) outFile.delete()
                                            try {
                                                Os.symlink(entry.linkName, outFile.absolutePath)
                                            } catch (_: Exception) {
                                            }
                                        }
                                        entry.isLink -> {
                                            val linkRel = stripLeadingComponent(entry.linkName)
                                            if (linkRel.isNotEmpty()) {
                                                pendingHardLinks.add(outFile to File(destDir, linkRel))
                                            }
                                        }
                                        entry.isFile -> {
                                            outFile.parentFile?.mkdirs()
                                            if (outFile.exists()) outFile.delete()
                                            FileOutputStream(outFile).use { fos ->
                                                tarIn.copyTo(fos, 32 * 1024)
                                            }
                                            safeChmod(outFile, (entry.mode and 0xFFF).let { if (it == 0) 0b110100100 else it })
                                        }
                                    }
                                    fileCount++
                                }
                            }

                            val pct = ((countingIn.bytesRead * 100) / archiveSize).toInt().coerceIn(0, 100)
                            if (pct != lastPct) {
                                lastPct = pct
                                onPercent(pct)
                                if (pct % 25 == 0 && pct > 0) {
                                    onLog("[liter] Extracted $pct% ($fileCount entries)...")
                                }
                            }
                            entry = tarIn.nextEntry
                        }
                    }
                }
            }
        }

        // Resolve hardlinks after all regular files exist
        for ((linkFile, targetFile) in pendingHardLinks) {
            try {
                linkFile.parentFile?.mkdirs()
                if (linkFile.exists()) linkFile.delete()
                if (targetFile.exists()) {
                    Os.link(targetFile.absolutePath, linkFile.absolutePath)
                }
            } catch (_: Exception) {
            }
        }
        onLog("[liter] Extracted $fileCount files.")
    }

    private fun configureRootfs(root: File) {
        // Ensure rootfs and essential mount points exist with world-readable/traversable modes
        safeChmod(root, 0b111101101) // 0755
        listOf("dev", "proc", "sys", "tmp", "root", "sdcard", "etc/profile.d", "etc/apt/apt.conf.d", "usr/local/bin").forEach {
            val dir = File(root, it)
            dir.mkdirs()
            safeChmod(dir, 0b111101101) // 0755
        }
        safeChmod(File(root, "tmp"), 0b111111111) // 0777

        // DNS configuration (must be 0644 so all processes can resolve hosts)
        val resolv = File(root, "etc/resolv.conf")
        if (resolv.exists()) resolv.delete()
        resolv.writeText(
            """
            nameserver 1.1.1.1
            nameserver 8.8.8.8
            """.trimIndent() + "\n"
        )
        safeChmod(resolv, 0b110100100) // 0644

        // Hosts file
        val hosts = File(root, "etc/hosts")
        hosts.writeText(
            """
            127.0.0.1 localhost debian liter
            ::1       localhost ip6-localhost ip6-loopback
            """.trimIndent() + "\n"
        )
        safeChmod(hosts, 0b110100100) // 0644

        // PRoot-compatible APT configuration (disable _apt user sandbox which fails under PRoot)
        val aptConf = File(root, "etc/apt/apt.conf.d/99-liter-proot")
        aptConf.writeText(
            """
            APT::Sandbox::User "root";
            APT::Sandbox::Seccomp "false";
            """.trimIndent() + "\n"
        )
        safeChmod(aptConf, 0b110100100) // 0644

        // Authentic Linux terminal shell profile + interactive command-not-found helper
        val profile = File(root, "etc/profile.d/termul.sh")
        profile.writeText(
            """
            export TERM=xterm-256color
            export LANG=C.UTF-8
            export LC_ALL=C.UTF-8
            export COLORTERM=truecolor
            export PS1='\[\033[01;32m\]\u@debian\[\033[00m\]:\[\033[01;34m\]\w\[\033[00m\]\$ '
            alias ls='ls --color=auto'
            alias ll='ls -la --color=auto'
            alias grep='grep --color=auto'

            command_not_found_handle() {
                local cmd="${'$'}1"
                local pkg=""
                case "${'$'}cmd" in
                    ssh|scp|sftp|ssh-keygen|ssh-copy-id) pkg="openssh-client" ;;
                    sshd) pkg="openssh-server" ;;
                    mosh) pkg="mosh" ;;
                    docker) pkg="docker.io" ;;
                    git) pkg="git" ;;
                    curl) pkg="curl" ;;
                    wget) pkg="wget" ;;
                    nano) pkg="nano" ;;
                    vim|vi) pkg="vim" ;;
                    python|python3) pkg="python3" ;;
                    pip|pip3) pkg="python3-pip" ;;
                    node|npm|npx) pkg="nodejs npm" ;;
                    gcc|g++|make|cc) pkg="build-essential" ;;
                    cmake) pkg="cmake" ;;
                    go) pkg="golang-go" ;;
                    rustc|cargo) pkg="rustc cargo" ;;
                    php) pkg="php-cli" ;;
                    sqlite3) pkg="sqlite3" ;;
                    nginx) pkg="nginx" ;;
                    redis-server|redis-cli) pkg="redis-server" ;;
                    ping) pkg="iputils-ping" ;;
                    ifconfig|netstat|route|arp) pkg="net-tools" ;;
                    ip|ss) pkg="iproute2" ;;
                    dig|nslookup|host) pkg="dnsutils" ;;
                    whois) pkg="whois" ;;
                    traceroute) pkg="traceroute" ;;
                    nc|netcat) pkg="netcat-openbsd" ;;
                    nmap) pkg="nmap" ;;
                    htop) pkg="htop" ;;
                    btop) pkg="btop" ;;
                    neofetch|fastfetch) pkg="fastfetch" ;;
                    screenfetch) pkg="screenfetch" ;;
                    hyfetch) pkg="hyfetch" ;;
                    cpufetch) pkg="cpufetch" ;;
                    rg) pkg="ripgrep" ;;
                    fzf) pkg="fzf" ;;
                    tmux) pkg="tmux" ;;
                    screen) pkg="screen" ;;
                    jq) pkg="jq" ;;
                    zip) pkg="zip" ;;
                    unzip) pkg="unzip" ;;
                    rsync) pkg="rsync" ;;
                    tree) pkg="tree" ;;
                    less) pkg="less" ;;
                    file) pkg="file" ;;
                    lsof) pkg="lsof" ;;
                    strace) pkg="strace" ;;
                    bc) pkg="bc" ;;
                    ffmpeg) pkg="ffmpeg" ;;
                    man) pkg="man-db" ;;
                    sudo) pkg="sudo" ;;
                esac

                if [ -n "${'$'}pkg" ]; then
                    if [ "${'$'}cmd" = "docker" ]; then
                        printf "\033[33mNote:\033[0m Local Docker daemon is not supported without root, but you can install Docker CLI to control a remote host (DOCKER_HOST=ssh://user@host).\n" >&2
                    elif [ "${'$'}cmd" = "neofetch" ]; then
                        printf "\033[33mNote:\033[0m 'neofetch' is discontinued in Debian 13; recommending '\033[32mfastfetch\033[0m' instead.\n" >&2
                    fi
                    printf "\033[33mCommand '%s' not found\033[0m (package: \033[32m%s\033[0m).\n" "${'$'}cmd" "${'$'}pkg" >&2
                    if [ -t 0 ] && [ -t 1 ]; then
                        printf "Install '%s' now? [y/N] " "${'$'}pkg" >&2
                        local ans=""
                        read -r ans
                        case "${'$'}ans" in
                            [yY]|[yY][eE][sS])
                                (
                                    cd /root
                                    export DEBIAN_FRONTEND=noninteractive
                                    if [ -z "${'$'}(find /var/lib/apt/lists -maxdepth 1 -name '*_Packages' -mmin -60 2>/dev/null)" ]; then
                                        apt-get update
                                    fi
                                    apt-get install -y ${'$'}pkg
                                )
                                return ${'$'}?
                                ;;
                        esac
                    fi
                    printf "Install manually with: \033[36mapt update && apt install -y %s\033[0m\n" "${'$'}pkg" >&2
                else
                    printf "\033[33mCommand '%s' not found.\033[0m\n" "${'$'}cmd" >&2
                    printf "Search Debian packages: \033[36mapt update && apt search %s\033[0m\n" "${'$'}cmd" >&2
                    printf "Type \033[32mliter-help\033[0m for usage and common packages.\n" >&2
                fi
                return 127
            }
            """.trimIndent() + "\n"
        )
        safeChmod(profile, 0b110100100) // 0644

        // Modular terminal reference command: liter-help [docker|server|dev|net]
        val literHelp = File(root, "usr/local/bin/liter-help")
        literHelp.writeText(
            """
            #!/bin/bash
            case "${'$'}1" in
              docker)
                cat <<'EOF'
            LiTer — Docker Guide (Non-Root / PRoot)
            =======================================
            Note: Local Docker daemon (dockerd) requires root + custom kernel
            (cgroups/namespaces/overlayfs) and cannot run directly in PRoot.

            Recommended: Control a Remote Docker Host via SSH!
              apt update && apt install -y docker.io openssh-client
              DOCKER_HOST=ssh://user@your-server-ip docker ps
              export DOCKER_HOST=ssh://user@your-server-ip
              docker images
            EOF
                ;;
              server)
                cat <<'EOF'
            LiTer — Local Servers & Databases (Port > 1024)
            ===============================================
            Note: systemd/systemctl is unavailable in PRoot; run services directly
            (or inside tmux) using ports above 1024:

              Python HTTP:   python3 -m http.server 8000
              Node.js:       node app.js (open http://localhost:3000 in browser)
              Redis:         apt install -y redis-server && redis-server --port 6379
              SQLite:        apt install -y sqlite3 && sqlite3 mydb.db
              Nginx:         apt install -y nginx (change listen port to 8080)
              SSH Server:    apt install -y openssh-server && /usr/sbin/sshd -p 8022 -D
            EOF
                ;;
              dev)
                cat <<'EOF'
            LiTer — Development Tools
            =========================
              apt install -y git curl wget nano vim tmux htop jq
              apt install -y python3 python3-pip python3-venv
              apt install -y nodejs npm
              apt install -y build-essential cmake
              apt install -y golang-go
            EOF
                ;;
              net)
                cat <<'EOF'
            LiTer — Networking & Remote Tools
            =================================
              apt install -y openssh-client mosh rsync
              apt install -y curl wget dnsutils whois netcat-openbsd
              apt install -y nmap   (use TCP scan: nmap -sT <host>)
            EOF
                ;;
              *)
                cat <<'EOF'
            LiTer — Linux Terminal (Debian ARM64 / PRoot)
            =============================================

            Package Management (APT):
              apt update                     Update package index
              apt install -y <pkg>           Install any Debian ARM64 package
              apt search <keyword>           Search available packages
              apt remove <pkg>               Uninstall a package

            Help Topics:
              liter-help docker              Remote Docker CLI & local limitations
              liter-help server              Nginx, Redis, SQLite, Python/Node, SSHD
              liter-help dev                 Git, Python, Node.js, GCC, Go, Vim, Tmux
              liter-help net                 SSH, SCP, Mosh, Rsync, DNS, Nmap

            Android Integration:
              clip-get                       Print Android clipboard to stdout
              clip-get > script.sh           Save copied script to a file
              cat file.txt | clip-set        Copy output to Android clipboard
              ls /sdcard                     Access Android shared storage

            Physical Keyboard Shortcuts:
              Ctrl+Shift+C / Ctrl+Shift+V    Copy / Paste
              Ctrl+Shift+T / Ctrl+Shift+W    New tab / Close tab
            EOF
                ;;
            esac
            """.trimIndent() + "\n"
        )
        safeChmod(literHelp, 0b111101101) // 0755

        // Clipboard CLI: clip-get (Android clipboard -> stdout)
        val clipGet = File(root, "usr/local/bin/clip-get")
        clipGet.writeText(
            """
            #!/bin/bash
            if [ -z "${'$'}TERMUL_CLIP_PORT" ] || [ -z "${'$'}TERMUL_CLIP_TOKEN" ]; then
                echo "clip-get: clipboard bridge unavailable" >&2
                exit 1
            fi
            exec 3<>/dev/tcp/127.0.0.1/"${'$'}TERMUL_CLIP_PORT" || exit 1
            printf 'GET %s\n' "${'$'}TERMUL_CLIP_TOKEN" >&3
            cat <&3
            exec 3<&-
            """.trimIndent() + "\n"
        )
        safeChmod(clipGet, 0b111101101) // 0755

        // Clipboard CLI: clip-set (stdin -> Android clipboard)
        val clipSet = File(root, "usr/local/bin/clip-set")
        clipSet.writeText(
            """
            #!/bin/bash
            if [ -z "${'$'}TERMUL_CLIP_PORT" ] || [ -z "${'$'}TERMUL_CLIP_TOKEN" ]; then
                echo "clip-set: clipboard bridge unavailable" >&2
                exit 1
            fi
            exec 3<>/dev/tcp/127.0.0.1/"${'$'}TERMUL_CLIP_PORT" || exit 1
            printf 'SET %s\n' "${'$'}TERMUL_CLIP_TOKEN" >&3
            cat >&3
            exec 3>&-
            """.trimIndent() + "\n"
        )
        safeChmod(clipSet, 0b111101101) // 0755
    }

    private fun stripLeadingComponent(rawName: String): String {
        val cleaned = rawName.removePrefix("./").removePrefix("/")
        val slash = cleaned.indexOf('/')
        return if (slash >= 0) cleaned.substring(slash + 1) else ""
    }

    private fun shouldSkip(relPath: String): Boolean {
        return relPath == "dev" || relPath.startsWith("dev/")
    }

    private fun safeChmod(file: File, mode: Int) {
        try {
            Os.chmod(file.absolutePath, mode)
        } catch (_: Exception) {
        }
    }

    private class CountingInputStream(delegate: java.io.InputStream) : java.io.FilterInputStream(delegate) {
        var bytesRead: Long = 0
            private set

        override fun read(): Int {
            val r = super.read()
            if (r >= 0) bytesRead++
            return r
        }

        override fun read(b: ByteArray, off: Int, len: Int): Int {
            val n = super.read(b, off, len)
            if (n > 0) bytesRead += n
            return n
        }
    }

    companion object {
        private const val BUNDLED_ASSET_NAME = "debian-arm64-rootfs.tar.xz"
        private const val ROOTFS_VERSION = "liter-debian-arm64-v2"

        // Official Termux proot-distro Debian ARM64 rootfs releases (fallback if asset not bundled)
        private val ROOTFS_URLS = listOf(
            "https://github.com/termux/proot-distro/releases/download/v4.29.0/debian-trixie-aarch64-pd-v4.29.0.tar.xz",
            "https://github.com/termux/proot-distro/releases/download/v4.17.3/debian-bookworm-aarch64-pd-v4.17.3.tar.xz"
        )
    }
}
