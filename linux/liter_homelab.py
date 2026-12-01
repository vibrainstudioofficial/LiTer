#!/usr/bin/env python3
"""
LiTer Homelab — Debian Linux Docker & Project Manager
Zero-dependency Python 3 backend + modern dark web dashboard.
License: GNU GPLv3
"""

import argparse
import http.server
import json
import os
import platform
import re
import shutil
import socket
import socketserver
import subprocess
import threading
import time
import urllib.parse
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
WEB_DIR = BASE_DIR / "web"
DEFAULT_CONTAINERS_DIR = Path(os.environ.get("LITER_CONTAINERS_DIR", "/opt/liter/containers"))

COMPOSE_FILENAMES = ("docker-compose.yml", "docker-compose.yaml", "compose.yml", "compose.yaml")

ACTIVITY_LOG = []
LOG_LOCK = threading.Lock()


def add_log(msg: str) -> None:
    ts = time.strftime("%H:%M:%S")
    line = f"[{ts}] {msg}"
    with LOG_LOCK:
        ACTIVITY_LOG.append(line)
        if len(ACTIVITY_LOG) > 400:
            del ACTIVITY_LOG[: len(ACTIVITY_LOG) - 400]


def sanitize_name(raw: str) -> str:
    return re.sub(r"[^a-z0-9\-_]", "", (raw or "").strip().lower())


def find_compose_file(folder: Path):
    for name in COMPOSE_FILENAMES:
        p = folder / name
        if p.is_file():
            return p
    return None


def detect_compose_cmd():
    """Return ['docker', 'compose'] if plugin exists, else ['docker-compose'] if standalone exists."""
    try:
        res = subprocess.run(["docker", "compose", "version"], capture_output=True, text=True, timeout=5)
        if res.returncode == 0:
            return ["docker", "compose"]
    except Exception:
        pass
    if shutil.which("docker-compose"):
        return ["docker-compose"]
    return ["docker", "compose"]


def run_cmd(cmd, cwd=None, timeout=180):
    try:
        res = subprocess.run(
            cmd,
            cwd=str(cwd) if cwd else None,
            capture_output=True,
            text=True,
            timeout=timeout,
        )
        out = ((res.stdout or "") + "\n" + (res.stderr or "")).strip()
        return res.returncode, out
    except FileNotFoundError:
        return 127, f"Command not found: {cmd[0]}"
    except subprocess.TimeoutExpired:
        return 124, f"Command timed out after {timeout}s"
    except Exception as exc:
        return 1, str(exc)


def parse_ports_from_yaml(yaml_text: str):
    ports = []
    for m in re.finditer(r'["\']?(\d+):\d+["\']?', yaml_text or ""):
        p = int(m.group(1))
        if 1 <= p <= 65535 and p not in ports:
            ports.append(p)
    return ports


def parse_images_from_yaml(yaml_text: str):
    images = []
    for m in re.finditer(r"image:\s*([^\s#]+)", yaml_text or ""):
        img = m.group(1).split(":")[0]
        if img and img not in images:
            images.append(img)
    return images


def get_used_ports(containers_dir: Path, exclude_name: str = ""):
    used = {}
    if not containers_dir.exists():
        return used
    for entry in sorted(containers_dir.iterdir()):
        if not entry.is_dir() or entry.name.startswith("."):
            continue
        if exclude_name and entry.name.lower() == exclude_name.lower():
            continue
        cf = find_compose_file(entry)
        if not cf:
            continue
        try:
            text = cf.read_text(encoding="utf-8", errors="replace")
            for p in parse_ports_from_yaml(text):
                if str(p) not in used:
                    used[str(p)] = entry.name
        except Exception:
            pass
    return used


def get_running_container_names():
    rc, out = run_cmd(["docker", "ps", "--format", "{{.Names}}"], timeout=6)
    if rc != 0:
        return set()
    return {line.strip() for line in out.splitlines() if line.strip()}


def list_projects(containers_dir: Path, check_docker: bool = True):
    containers_dir.mkdir(parents=True, exist_ok=True)
    running_names = get_running_container_names() if check_docker else set()
    projects = []

    for entry in sorted(containers_dir.iterdir()):
        if not entry.is_dir() or entry.name.startswith("."):
            continue
        name = entry.name
        cf = find_compose_file(entry)
        if not cf:
            projects.append({
                "name": name,
                "hasCompose": False,
                "composeFile": "",
                "images": [],
                "ports": [],
                "running": False,
                "path": str(entry),
            })
            continue

        yaml_text = cf.read_text(encoding="utf-8", errors="replace")
        images = parse_images_from_yaml(yaml_text)
        ports = parse_ports_from_yaml(yaml_text)
        is_running = any(
            rn.lower().startswith(f"liter-{name.lower()}")
            or rn.lower().startswith(f"{name.lower()}-")
            or rn.lower().startswith(f"{name.lower()}_")
            for rn in running_names
        )
        projects.append({
            "name": name,
            "hasCompose": True,
            "composeFile": cf.name,
            "images": images,
            "ports": ports,
            "running": is_running,
            "path": str(entry),
        })

    return projects


def read_os_pretty_name():
    os_release = Path("/etc/os-release")
    if os_release.is_file():
        for line in os_release.read_text(encoding="utf-8", errors="replace").splitlines():
            if line.startswith("PRETTY_NAME="):
                return line.split("=", 1)[1].strip().strip('"')
    return f"{platform.system()} {platform.machine()}"


def get_lan_ips():
    rc, out = run_cmd(["hostname", "-I"], timeout=3)
    if rc == 0 and out.strip():
        return [ip for ip in out.strip().split() if ":" not in ip]
    return []


def get_host_stats(containers_dir: Path, listen_port: int = 9090):
    docker_ver = ""
    docker_running = False
    docker_installed = shutil.which("docker") is not None
    rc, out = run_cmd(["docker", "version", "--format", "{{.Server.Version}}"], timeout=5)
    if rc == 0 and out.strip():
        docker_running = True
        docker_ver = out.strip().splitlines()[0]

    compose_ver = ""
    rc_c, out_c = run_cmd(detect_compose_cmd() + ["version", "--short"], timeout=5)
    if rc_c == 0 and out_c.strip():
        compose_ver = out_c.strip().splitlines()[0]

    mem_total_mb = 0
    mem_used_mb = 0
    meminfo = Path("/proc/meminfo")
    if meminfo.exists():
        vals = {}
        for line in meminfo.read_text(encoding="utf-8", errors="replace").splitlines():
            parts = line.split(":")
            if len(parts) == 2:
                m = re.search(r"(\d+)", parts[1])
                if m:
                    vals[parts[0].strip()] = int(m.group(1))
        total_kb = vals.get("MemTotal", 0)
        avail_kb = vals.get("MemAvailable", vals.get("MemFree", 0))
        mem_total_mb = round(total_kb / 1024)
        mem_used_mb = round(max(0, total_kb - avail_kb) / 1024)

    uptime_str = "—"
    uptime_file = Path("/proc/uptime")
    if uptime_file.exists():
        try:
            secs = int(float(uptime_file.read_text().split()[0]))
            days, rem = divmod(secs, 86400)
            hrs, rem = divmod(rem, 3600)
            mins, _ = divmod(rem, 60)
            uptime_str = f"{days}d {hrs}h {mins}m" if days > 0 else f"{hrs}h {mins}m"
        except Exception:
            pass

    containers_dir.mkdir(parents=True, exist_ok=True)
    du = shutil.disk_usage(str(containers_dir))
    disk_total_gb = round(du.total / (1024 ** 3), 1)
    disk_used_gb = round(du.used / (1024 ** 3), 1)

    running_count = len(get_running_container_names()) if docker_running else 0

    return {
        "hostname": socket.gethostname(),
        "os": read_os_pretty_name(),
        "arch": platform.machine(),
        "kernel": platform.release(),
        "lanIps": get_lan_ips(),
        "port": listen_port,
        "uptime": uptime_str,
        "cpuCores": os.cpu_count() or 1,
        "memTotalMb": mem_total_mb,
        "memUsedMb": mem_used_mb,
        "diskTotalGb": disk_total_gb,
        "diskUsedGb": disk_used_gb,
        "dockerInstalled": docker_installed,
        "dockerRunning": docker_running,
        "dockerVersion": docker_ver,
        "composeVersion": compose_ver,
        "runningContainers": running_count,
        "containersDir": str(containers_dir),
    }


def save_project(containers_dir: Path, name: str, yaml_text: str, create_helpers: dict):
    clean = sanitize_name(name)
    if not clean:
        raise ValueError("Invalid project name")
    proj_dir = containers_dir / clean
    proj_dir.mkdir(parents=True, exist_ok=True)
    compose_path = proj_dir / "docker-compose.yml"
    compose_path.write_text(yaml_text.replace("\r\n", "\n"), encoding="utf-8")

    if create_helpers.get("nginx"):
        html_dir = proj_dir / "html"
        html_dir.mkdir(parents=True, exist_ok=True)
        idx = html_dir / "index.html"
        if not idx.exists():
            idx.write_text(
                f"<!doctype html><html><body style='background:#0e0f14;color:#50fa7b;font-family:monospace;padding:40px;'>"
                f"<h1>&gt;_ LiTer Homelab: {clean}</h1>"
                f"<p style='color:#eaedf5'>Edit <code>{html_dir}/index.html</code></p></body></html>\n",
                encoding="utf-8",
            )

    if create_helpers.get("php") or create_helpers.get("appDir"):
        app_dir = proj_dir / "app"
        app_dir.mkdir(parents=True, exist_ok=True)
        if create_helpers.get("php"):
            idx_php = app_dir / "index.php"
            if not idx_php.exists():
                idx_php.write_text(
                    "<?php\n"
                    "$dbFile = '/var/www/data/database.sqlite';\n"
                    "$pdo = new PDO('sqlite:' . $dbFile);\n"
                    "$pdo->exec('CREATE TABLE IF NOT EXISTS notes (id INTEGER PRIMARY KEY, msg TEXT, created_at DATETIME DEFAULT CURRENT_TIMESTAMP)');\n"
                    "echo '<body style=\"background:#0e0f14;color:#50fa7b;font-family:monospace;padding:40px;\">';\n"
                    f"echo '<h1>&gt;_ LiTer PHP ' . phpversion() . ' + SQLite Ready!</h1>';\n"
                    f"echo '<p style=\"color:#eaedf5\">Project: <b>{clean}</b> | SQLite DB: <code>data/database.sqlite</code></p>';\n"
                    "echo '</body>';\n",
                    encoding="utf-8",
                )

    if create_helpers.get("sqlite") or create_helpers.get("php"):
        data_dir = proj_dir / "data"
        data_dir.mkdir(parents=True, exist_ok=True)
        db_file = data_dir / "database.sqlite"
        if not db_file.exists():
            db_file.write_bytes(b"")

    return proj_dir


class LiTerHandler(http.server.BaseHTTPRequestHandler):
    containers_dir = DEFAULT_CONTAINERS_DIR
    listen_port = 9090

    def log_message(self, format, *args):
        pass

    def _send_json(self, code: int, payload) -> None:
        raw = json.dumps(payload).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(raw)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(raw)

    def _read_json(self):
        length = int(self.headers.get("Content-Length", "0") or "0")
        if length <= 0:
            return {}
        raw = self.rfile.read(length)
        return json.loads(raw.decode("utf-8"))

    def do_GET(self):
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path
        qs = urllib.parse.parse_qs(parsed.query)

        if path == "/" or path == "/index.html":
            index_file = WEB_DIR / "index.html"
            if not index_file.is_file():
                self.send_error(404, "Dashboard UI missing")
                return
            data = index_file.read_bytes()
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)
            return

        if path == "/api/status":
            stats = get_host_stats(self.containers_dir, self.listen_port)
            projects = list_projects(self.containers_dir, check_docker=stats["dockerRunning"])
            with LOG_LOCK:
                logs = list(ACTIVITY_LOG)
            self._send_json(200, {"host": stats, "projects": projects, "logs": logs})
            return

        if path == "/api/ports":
            exclude = (qs.get("exclude") or [""])[0]
            self._send_json(200, {"used": get_used_ports(self.containers_dir, exclude)})
            return

        if path == "/api/docker/ps":
            rc, out = run_cmd(
                ["docker", "ps", "-a", "--format", "{{.Names}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}"],
                timeout=10,
            )
            items = []
            if rc == 0:
                for line in out.splitlines():
                    cols = line.split("\t")
                    if len(cols) >= 3:
                        items.append({
                            "name": cols[0],
                            "image": cols[1],
                            "status": cols[2],
                            "ports": cols[3] if len(cols) > 3 else "",
                        })
            self._send_json(200, {"ok": rc == 0, "containers": items, "raw": out})
            return

        m = re.match(r"^/api/projects/([a-zA-Z0-9\-_]+)$", path)
        if m:
            name = sanitize_name(m.group(1))
            proj_dir = self.containers_dir / name
            if not proj_dir.is_dir():
                self._send_json(404, {"error": "Project not found"})
                return
            cf = find_compose_file(proj_dir)
            yaml_text = cf.read_text(encoding="utf-8", errors="replace") if cf else ""
            self._send_json(200, {"name": name, "hasCompose": cf is not None, "yaml": yaml_text})
            return

        m_logs = re.match(r"^/api/projects/([a-zA-Z0-9\-_]+)/logs$", path)
        if m_logs:
            name = sanitize_name(m_logs.group(1))
            proj_dir = self.containers_dir / name
            if not proj_dir.is_dir():
                self._send_json(404, {"error": "Project not found"})
                return
            rc, out = run_cmd(detect_compose_cmd() + ["logs", "--tail", "150", "--no-color"], cwd=proj_dir, timeout=15)
            self._send_json(200, {"ok": rc == 0, "logs": out})
            return

        self.send_error(404, "Not found")

    def do_POST(self):
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path

        if path == "/api/projects":
            try:
                body = self._read_json()
                name = sanitize_name(body.get("name", ""))
                yaml_text = body.get("yaml", "")
                run_now = bool(body.get("run", False))
                helpers = body.get("helpers") or {}

                proj_dir = save_project(self.containers_dir, name, yaml_text, helpers)
                add_log(f"Project '{name}' disimpan di {proj_dir}/docker-compose.yml")

                cmd_out = ""
                rc = 0
                if run_now:
                    add_log(f"Menjalankan project '{name}' (docker compose up -d)...")
                    rc, cmd_out = run_cmd(detect_compose_cmd() + ["up", "-d"], cwd=proj_dir, timeout=300)
                    add_log(f"Project '{name}' up selesai (exit={rc}).")

                self._send_json(200 if rc == 0 else 500, {"ok": rc == 0, "name": name, "output": cmd_out})
            except Exception as exc:
                self._send_json(400, {"ok": False, "error": str(exc)})
            return

        m_action = re.match(r"^/api/projects/([a-zA-Z0-9\-_]+)/(up|down|restart|pull)$", path)
        if m_action:
            name = sanitize_name(m_action.group(1))
            action = m_action.group(2)
            proj_dir = self.containers_dir / name
            if not proj_dir.is_dir():
                self._send_json(404, {"ok": False, "error": "Project not found"})
                return
            compose = detect_compose_cmd()
            if action == "up":
                rc, out = run_cmd(compose + ["up", "-d"], cwd=proj_dir, timeout=300)
            elif action == "down":
                rc, out = run_cmd(compose + ["down"], cwd=proj_dir, timeout=120)
            elif action == "restart":
                rc, out = run_cmd(compose + ["restart"], cwd=proj_dir, timeout=120)
            else:
                add_log(f"Mengunduh image terbaru untuk '{name}' (pull & up)...")
                rc, out = run_cmd(compose + ["pull"], cwd=proj_dir, timeout=300)
                if rc == 0:
                    rc2, out2 = run_cmd(compose + ["up", "-d"], cwd=proj_dir, timeout=300)
                    rc = rc2
                    out = (out + "\n" + out2).strip()
            add_log(f"Project '{name}' {action} selesai (exit={rc}).")
            self._send_json(200 if rc == 0 else 500, {"ok": rc == 0, "output": out})
            return

        if path == "/api/docker/service":
            body = self._read_json()
            action = body.get("action", "start")
            if action not in ("start", "stop", "restart"):
                self._send_json(400, {"ok": False, "error": "Invalid action"})
                return
            add_log(f"Menjalankan Docker service {action}...")
            if shutil.which("systemctl") and Path("/run/systemd/system").is_dir():
                rc, out = run_cmd(["systemctl", action, "docker"], timeout=30)
            else:
                rc, out = run_cmd(["service", "docker", action], timeout=30)
            add_log(f"Docker service {action} selesai (exit={rc}).")
            self._send_json(200 if rc == 0 else 500, {"ok": rc == 0, "output": out})
            return

        if path == "/api/docker/prune":
            add_log("Menjalankan 'docker system prune -af'...")
            rc, out = run_cmd(["docker", "system", "prune", "-af"], timeout=120)
            add_log("Docker prune selesai.")
            self._send_json(200 if rc == 0 else 500, {"ok": rc == 0, "output": out})
            return

        self.send_error(404, "Not found")

    def do_DELETE(self):
        m = re.match(r"^/api/projects/([a-zA-Z0-9\-_]+)$", urllib.parse.urlparse(self.path).path)
        if not m:
            self.send_error(404, "Not found")
            return
        name = sanitize_name(m.group(1))
        proj_dir = self.containers_dir / name
        if not proj_dir.is_dir():
            self._send_json(404, {"ok": False, "error": "Project not found"})
            return

        if find_compose_file(proj_dir):
            run_cmd(detect_compose_cmd() + ["down", "-v"], cwd=proj_dir, timeout=60)
        shutil.rmtree(proj_dir, ignore_errors=True)
        add_log(f"Project '{name}' dihapus dari {proj_dir}")
        self._send_json(200, {"ok": True})


class ThreadingHTTPServer(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True
    allow_reuse_address = True


def main():
    parser = argparse.ArgumentParser(description="LiTer Debian Homelab Web Dashboard")
    parser.add_argument("--host", default=os.environ.get("LITER_HOST", "0.0.0.0"))
    parser.add_argument("--port", type=int, default=int(os.environ.get("LITER_PORT", "9090")))
    parser.add_argument("--containers", default=str(DEFAULT_CONTAINERS_DIR))
    args = parser.parse_args()

    containers_dir = Path(args.containers).resolve()
    containers_dir.mkdir(parents=True, exist_ok=True)
    LiTerHandler.containers_dir = containers_dir
    LiTerHandler.listen_port = args.port

    add_log(f"LiTer Homelab aktif di http://{args.host}:{args.port} (containers: {containers_dir})")
    server = ThreadingHTTPServer((args.host, args.port), LiTerHandler)
    print(f"[LiTer] Homelab Dashboard listening on http://{args.host}:{args.port} (containers={containers_dir})", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
