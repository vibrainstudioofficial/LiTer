#!/usr/bin/env bash
# Builds a native Debian .deb package: liter-homelab_<VERSION>_all.deb
set -eu

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
PKG_NAME="liter-homelab"
ROOT_VERSION_FILE="${SCRIPT_DIR}/../VERSION"
if [ -f "${ROOT_VERSION_FILE}" ]; then
    VERSION="$(tr -d ' \t\r\n' < "${ROOT_VERSION_FILE}")"
else
    VERSION="1.0.1"
fi
WORK_DIR="/tmp/${PKG_NAME}-deb-build-$$"
OUT_DEB="${SCRIPT_DIR}/${PKG_NAME}_${VERSION}_all.deb"

cleanup() {
    rm -rf "${WORK_DIR}"
}
trap cleanup EXIT

rm -rf "${WORK_DIR}"
mkdir -p "${WORK_DIR}/DEBIAN" \
         "${WORK_DIR}/opt/liter/web" \
         "${WORK_DIR}/opt/liter/containers" \
         "${WORK_DIR}/etc/systemd/system" \
         "${WORK_DIR}/usr/local/bin" \
         "${WORK_DIR}/usr/share/icons/hicolor/scalable/apps" \
         "${WORK_DIR}/usr/share/applications"

cp -f "${SCRIPT_DIR}/liter_homelab.py" "${WORK_DIR}/opt/liter/liter_homelab.py"
printf "%s\n" "${VERSION}" > "${WORK_DIR}/opt/liter/VERSION"
cp -f "${SCRIPT_DIR}/web/index.html" "${WORK_DIR}/opt/liter/web/index.html"
cp -f "${SCRIPT_DIR}/liter-homelab.service" "${WORK_DIR}/etc/systemd/system/liter-homelab.service"
cp -f "${SCRIPT_DIR}/assets/liter-homelab.svg" "${WORK_DIR}/usr/share/icons/hicolor/scalable/apps/liter-homelab.svg"
cp -f "${SCRIPT_DIR}/liter-homelab.desktop" "${WORK_DIR}/usr/share/applications/liter-homelab.desktop"

chmod 0755 "${WORK_DIR}/DEBIAN" "${WORK_DIR}/opt" "${WORK_DIR}/opt/liter" "${WORK_DIR}/opt/liter/web" \
           "${WORK_DIR}/opt/liter/containers" "${WORK_DIR}/etc" "${WORK_DIR}/etc/systemd" \
           "${WORK_DIR}/etc/systemd/system" "${WORK_DIR}/usr" "${WORK_DIR}/usr/local" "${WORK_DIR}/usr/local/bin" \
           "${WORK_DIR}/usr/share" "${WORK_DIR}/usr/share/icons" "${WORK_DIR}/usr/share/icons/hicolor" \
           "${WORK_DIR}/usr/share/icons/hicolor/scalable" "${WORK_DIR}/usr/share/icons/hicolor/scalable/apps" \
           "${WORK_DIR}/usr/share/applications"
chmod 0755 "${WORK_DIR}/opt/liter/liter_homelab.py"
chmod 0644 "${WORK_DIR}/opt/liter/VERSION" \
           "${WORK_DIR}/opt/liter/web/index.html" \
           "${WORK_DIR}/etc/systemd/system/liter-homelab.service" \
           "${WORK_DIR}/usr/share/icons/hicolor/scalable/apps/liter-homelab.svg" \
           "${WORK_DIR}/usr/share/applications/liter-homelab.desktop"

cat > "${WORK_DIR}/usr/local/bin/liter-homelab" <<'EOF'
#!/usr/bin/env bash
PORT="${LITER_PORT:-9090}"
URL="http://localhost:${PORT}"

case "${1:-status}" in
  open)
    if command -v systemctl >/dev/null 2>&1 && [ -d /run/systemd/system ]; then
      systemctl is-active --quiet liter-homelab || systemctl start liter-homelab || true
    fi
    if command -v xdg-open >/dev/null 2>&1; then
      exec xdg-open "${URL}"
    else
      echo "LiTer Homelab URL: ${URL}"
    fi
    ;;
  start)   systemctl start liter-homelab ;;
  stop)    systemctl stop liter-homelab ;;
  restart) systemctl restart liter-homelab ;;
  logs)    journalctl -u liter-homelab -f ;;
  status)  systemctl status liter-homelab --no-pager ;;
  url)
    HOST_IP="$(hostname -I 2>/dev/null | awk '{print $1}')"
    echo "Local : ${URL}"
    [ -n "${HOST_IP}" ] && echo "LAN   : http://${HOST_IP}:${PORT}"
    ;;
  *)
    echo "Usage: liter-homelab {open|start|stop|restart|logs|status|url}"
    exit 1
    ;;
esac
EOF
chmod 0755 "${WORK_DIR}/usr/local/bin/liter-homelab"

cat > "${WORK_DIR}/DEBIAN/control" <<EOF
Package: ${PKG_NAME}
Version: ${VERSION}
Section: admin
Priority: optional
Architecture: all
Depends: python3
Recommends: docker.io
Maintainer: LiTer Project
Description: LiTer Managed Docker & Homelab Web Dashboard for Debian
 Lightweight zero-dependency web dashboard to manage folder-based Docker
 Compose projects, presets (PHP+SQLite, WordPress, Node, Postgres, etc.),
 port conflict detection, and container logs on Debian Desktop/Server.
EOF

cat > "${WORK_DIR}/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
mkdir -p /opt/liter/containers
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database -q /usr/share/applications || true
fi
if command -v systemctl >/dev/null 2>&1 && [ -d /run/systemd/system ]; then
    systemctl daemon-reload || true
    systemctl enable --now liter-homelab || true
fi
EOF
chmod 0755 "${WORK_DIR}/DEBIAN/postinst"

cat > "${WORK_DIR}/DEBIAN/prerm" <<'EOF'
#!/bin/sh
set -e
if command -v systemctl >/dev/null 2>&1 && [ -d /run/systemd/system ]; then
    systemctl stop liter-homelab || true
    systemctl disable liter-homelab || true
fi
EOF
chmod 0755 "${WORK_DIR}/DEBIAN/prerm"

dpkg-deb --build --root-owner-group "${WORK_DIR}" "${OUT_DEB}"
echo "[LiTer] Built Debian package: ${OUT_DEB}"
