#!/usr/bin/env bash
# LiTer Homelab — 1-Command Debian/Ubuntu Installer (Desktop & Server/Homelab)
# Installs Python 3, Docker Engine + Compose (if missing), /opt/liter, desktop launcher, and systemd service.
# License: GNU GPLv3
set -eu

if [ "$(id -u)" -ne 0 ]; then
    echo "[LiTer] Please run as root (e.g. sudo bash install.sh)"
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
INSTALL_DIR="/opt/liter"
CONTAINERS_DIR="${LITER_CONTAINERS_DIR:-/opt/liter/containers}"
PORT="${LITER_PORT:-9090}"

echo "[LiTer] Installing prerequisites (python3, curl, ca-certificates)..."
apt-get update -qq
apt-get install -y -qq python3 curl ca-certificates

if ! command -v docker >/dev/null 2>&1; then
    echo "[LiTer] Docker not found. Installing Docker Engine + Compose..."
    if apt-cache show docker.io >/dev/null 2>&1; then
        apt-get install -y -qq docker.io
        if apt-cache show docker-compose-v2 >/dev/null 2>&1; then
            apt-get install -y -qq docker-compose-v2
        elif apt-cache show docker-compose >/dev/null 2>&1; then
            apt-get install -y -qq docker-compose
        fi
    else
        curl -fsSL https://get.docker.com | sh
    fi
fi

if command -v systemctl >/dev/null 2>&1 && [ -d /run/systemd/system ]; then
    systemctl enable --now docker || true
fi

echo "[LiTer] Installing LiTer Homelab into ${INSTALL_DIR}..."
mkdir -p "${INSTALL_DIR}/web" "${CONTAINERS_DIR}" \
         /usr/share/icons/hicolor/scalable/apps \
         /usr/share/applications

cp -f "${SCRIPT_DIR}/liter_homelab.py" "${INSTALL_DIR}/liter_homelab.py"
cp -f "${SCRIPT_DIR}/web/index.html" "${INSTALL_DIR}/web/index.html"
chmod 0755 "${INSTALL_DIR}/liter_homelab.py"
chmod 0644 "${INSTALL_DIR}/web/index.html"

if [ -f "${SCRIPT_DIR}/assets/liter-homelab.svg" ]; then
    cp -f "${SCRIPT_DIR}/assets/liter-homelab.svg" /usr/share/icons/hicolor/scalable/apps/liter-homelab.svg
    chmod 0644 /usr/share/icons/hicolor/scalable/apps/liter-homelab.svg
fi
if [ -f "${SCRIPT_DIR}/liter-homelab.desktop" ]; then
    cp -f "${SCRIPT_DIR}/liter-homelab.desktop" /usr/share/applications/liter-homelab.desktop
    chmod 0644 /usr/share/applications/liter-homelab.desktop
fi

cat > /usr/local/bin/liter-homelab <<EOF
#!/usr/bin/env bash
PORT="${PORT}"
URL="http://localhost:\${PORT}"

case "\${1:-status}" in
  open)
    if command -v systemctl >/dev/null 2>&1 && [ -d /run/systemd/system ]; then
      systemctl is-active --quiet liter-homelab || systemctl start liter-homelab || true
    fi
    if command -v xdg-open >/dev/null 2>&1; then
      exec xdg-open "\${URL}"
    else
      echo "LiTer Homelab URL: \${URL}"
    fi
    ;;
  start)   systemctl start liter-homelab ;;
  stop)    systemctl stop liter-homelab ;;
  restart) systemctl restart liter-homelab ;;
  logs)    journalctl -u liter-homelab -f ;;
  status)  systemctl status liter-homelab --no-pager ;;
  url)
    HOST_IP="\$(hostname -I 2>/dev/null | awk '{print \$1}')"
    echo "Local : \${URL}"
    [ -n "\${HOST_IP}" ] && echo "LAN   : http://\${HOST_IP}:\${PORT}"
    ;;
  *)
    echo "Usage: liter-homelab {open|start|stop|restart|logs|status|url}"
    exit 1
    ;;
esac
EOF
chmod 0755 /usr/local/bin/liter-homelab

sed "s|Environment=LITER_PORT=9090|Environment=LITER_PORT=${PORT}|; s|Environment=LITER_CONTAINERS_DIR=/opt/liter/containers|Environment=LITER_CONTAINERS_DIR=${CONTAINERS_DIR}|" \
    "${SCRIPT_DIR}/liter-homelab.service" > /etc/systemd/system/liter-homelab.service
chmod 0644 /etc/systemd/system/liter-homelab.service

if command -v systemctl >/dev/null 2>&1 && [ -d /run/systemd/system ]; then
    systemctl daemon-reload
    systemctl enable --now liter-homelab
fi

HOST_IP="$(hostname -I 2>/dev/null | awk '{print $1}')"
echo ""
echo "=========================================================="
echo " LiTer Homelab is RUNNING!"
echo "=========================================================="
echo "  Local URL  : http://localhost:${PORT}"
if [ -n "${HOST_IP}" ]; then
echo "  LAN URL    : http://${HOST_IP}:${PORT}"
fi
echo "  Projects   : ${CONTAINERS_DIR}"
echo "  CLI        : liter-homelab {open|status|logs|restart|url}"
echo ""
