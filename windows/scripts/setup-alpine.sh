#!/bin/sh
# Provisioning script executed inside Alpine Linux WSL2 by install-liter.ps1
set -eu

echo "[liter-setup] Updating Alpine package index..."
apk update

echo "[liter-setup] Installing Bash, Docker Engine, Docker Compose, Git, SSH, and core utilities..."
apk add --no-cache \
    bash \
    bash-completion \
    ca-certificates \
    curl \
    docker \
    docker-cli-compose \
    git \
    nano \
    openssh-client \
    shadow \
    tzdata

# Set root login shell to /bin/bash
chsh -s /bin/bash root 2>/dev/null || sed -i 's|^root:.*:/bin/ash$|root:x:0:0:root:/root:/bin/bash|' /etc/passwd

# Configure /etc/wsl.conf so dockerd starts automatically and NTFS supports POSIX metadata
cat > /etc/wsl.conf <<'EOF'
[boot]
command="/usr/local/bin/liter-boot.sh"

[automount]
enabled=true
options="metadata"

[network]
hostname=liter

[interop]
enabled=true
appendWindowsPath=true
EOF

# LiTer Linux marker inside distro
cat > /etc/liter-release <<'EOF'
LITER_MANAGED=1
EOF

# Auto-boot script: starts dockerd cleanly in the background if not already running
# Note: WSL [boot] command runs with an empty PATH, so export PATH and pass userland-proxy-path explicitly.
cat > /usr/local/bin/liter-boot.sh <<'EOF'
#!/bin/sh
export PATH="/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"
mkdir -p /var/log /run
if ! docker info >/dev/null 2>&1 && ! pgrep -f '/usr/bin/dockerd' >/dev/null 2>&1; then
    nohup /usr/bin/dockerd --userland-proxy-path=/usr/bin/docker-proxy >/var/log/dockerd.log 2>&1 </dev/null &
fi
EOF
chmod 755 /usr/local/bin/liter-boot.sh

# Keepalive helper used by Dashboard Start All and optional Windows Task Scheduler autostart
cat > /usr/local/bin/liter-keepalive <<'EOF'
#!/bin/sh
export PATH="/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"
echo $$ > /var/run/liter-keepalive.pid
/usr/local/bin/liter-boot.sh
exec sleep infinity
EOF
chmod 755 /usr/local/bin/liter-keepalive

# Android-parity clipboard utilities bridged directly to Windows clipboard
cat > /usr/local/bin/clip-get <<'EOF'
#!/bin/bash
powershell.exe -NoProfile -Command "Get-Clipboard -Raw" 2>/dev/null | tr -d '\r'
EOF
chmod 755 /usr/local/bin/clip-get

cat > /usr/local/bin/clip-set <<'EOF'
#!/bin/bash
clip.exe
EOF
chmod 755 /usr/local/bin/clip-set

# Modular help command matching LiTer Android UX
cat > /usr/local/bin/liter-help <<'EOF'
#!/bin/bash
case "$1" in
  docker)
    cat <<'HELP'
LiTer Windows — Native Docker Engine (Alpine WSL2)
==================================================
Docker daemon (dockerd) starts automatically on boot (no Docker Desktop needed!).

  docker info                    Verify Docker Engine is running
  docker run --rm hello-world    Run a quick container test
  docker compose up -d           Start a docker-compose.yml stack
  docker system df               Check Docker disk usage
  docker system prune -af        Reclaim unused images/cache (auto-shrinks VHD)
  tail -f /var/log/dockerd.log   Inspect dockerd logs
HELP
    ;;
  disk)
    cat <<'HELP'
LiTer Windows — Disk & Memory Tips
==================================
  docker system prune -af        Clean unused containers, images, and build cache
  apk cache clean                Clean Alpine package cache
  df -h                          Check disk usage inside LiTer
  liter-stop.cmd (on Windows)    Shut down LiTer VM to free 100% of RAM
HELP
    ;;
  dev)
    cat <<'HELP'
LiTer Windows — Common Alpine Packages (apk)
============================================
  apk add vim htop tmux jq rsync tree unzip zip
  apk add python3 py3-pip nodejs npm
  apk add build-base cmake go rust cargo
  apk add fastfetch
HELP
    ;;
  net)
    cat <<'HELP'
LiTer Windows — Networking & Remote
===================================
  ssh user@host                  Connect via SSH (openssh-client preinstalled)
  apk add mosh nmap bind-tools   Install Mosh, Nmap, and dig/nslookup
  ls /mnt/c /mnt/d               Access Windows C:\ and D:\ drives directly
HELP
    ;;
  *)
    cat <<'HELP'
LiTer — Linux Terminal for Windows (Alpine WSL2 + Docker)
=========================================================

Package Management (APK):
  apk update                     Update package index
  apk add <pkg>                  Install an Alpine package
  apk search <keyword>           Search available packages
  apk del <pkg>                  Uninstall a package

Help Topics:
  liter-help docker              Docker Engine & Docker Compose commands
  liter-help disk                Reclaiming disk space (sparseVhd) & RAM
  liter-help dev                 Common dev tools (Python, Node, Go, Vim, Tmux)
  liter-help net                 SSH, networking, and Windows drives (/mnt/d)

Windows Clipboard Integration:
  clip-get                       Print Windows clipboard to stdout
  clip-get > script.sh           Save copied text/script to a file
  cat file.txt | clip-set        Copy output to Windows clipboard
HELP
    ;;
esac
EOF
chmod 755 /usr/local/bin/liter-help

# Clean Linux Bash profile + interactive command_not_found_handle [y/N]
mkdir -p /etc/profile.d
cat > /etc/profile.d/liter.sh <<'EOF'
export TERM=xterm-256color
export COLORTERM=truecolor
export PS1='\[\033[01;32m\]\u@liter\[\033[00m\]:\[\033[01;34m\]\w\[\033[00m\]\$ '
alias ls='ls --color=auto'
alias ll='ls -la --color=auto'
alias grep='grep --color=auto'

# Ensure dockerd is running when opening an interactive shell
if [ -x /usr/local/bin/liter-boot.sh ] && ! pgrep -x dockerd >/dev/null 2>&1; then
    /usr/local/bin/liter-boot.sh
fi

command_not_found_handle() {
    local cmd="$1"
    local pkg=""
    case "$cmd" in
        vim|vi) pkg="vim" ;;
        nano) pkg="nano" ;;
        git) pkg="git" ;;
        curl) pkg="curl" ;;
        wget) pkg="wget" ;;
        ssh|scp|sftp) pkg="openssh-client" ;;
        sshd) pkg="openssh-server" ;;
        python|python3) pkg="python3" ;;
        pip|pip3) pkg="py3-pip" ;;
        node|npm|npx) pkg="nodejs npm" ;;
        gcc|g++|make) pkg="build-base" ;;
        cmake) pkg="cmake" ;;
        go) pkg="go" ;;
        rustc|cargo) pkg="rust cargo" ;;
        htop) pkg="htop" ;;
        btop) pkg="btop" ;;
        tmux) pkg="tmux" ;;
        jq) pkg="jq" ;;
        zip) pkg="zip" ;;
        unzip) pkg="unzip" ;;
        rsync) pkg="rsync" ;;
        tree) pkg="tree" ;;
        nmap) pkg="nmap" ;;
        dig|nslookup) pkg="bind-tools" ;;
        neofetch|fastfetch) pkg="fastfetch" ;;
        sqlite3) pkg="sqlite" ;;
        nginx) pkg="nginx" ;;
        redis-server|redis-cli) pkg="redis" ;;
    esac

    if [ -n "$pkg" ]; then
        if [ "$cmd" = "neofetch" ]; then
            printf "\033[33mNote:\033[0m Recommending '\033[32mfastfetch\033[0m' instead of neofetch.\n" >&2
        fi
        printf "\033[33mCommand '%s' not found\033[0m (package: \033[32m%s\033[0m).\n" "$cmd" "$pkg" >&2
        if [ -t 0 ] && [ -t 1 ]; then
            printf "Install '%s' now? [y/N] " "$pkg" >&2
            local ans=""
            read -r ans
            case "$ans" in
                [yY]|[yY][eE][sS])
                    apk add --no-cache $pkg
                    return $?
                    ;;
            esac
        fi
        printf "Install manually with: \033[36mapk add %s\033[0m\n" "$pkg" >&2
    else
        printf "\033[33mCommand '%s' not found.\033[0m\n" "$cmd" >&2
        printf "Search Alpine packages: \033[36mapk search %s\033[0m\n" "$cmd" >&2
        printf "Type \033[32mliter-help\033[0m for usage and Docker commands.\n" >&2
    fi
    return 127
}
EOF
chmod 644 /etc/profile.d/liter.sh

# Ensure interactive login bash loads /etc/profile.d/liter.sh
cat > /root/.bashrc <<'EOF'
[ -f /etc/profile.d/liter.sh ] && . /etc/profile.d/liter.sh
EOF
cat > /root/.bash_profile <<'EOF'
[ -f /root/.bashrc ] && . /root/.bashrc
EOF

echo "[liter-setup] Alpine WSL2 + Docker provisioning complete!"
