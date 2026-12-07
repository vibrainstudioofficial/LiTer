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
import urllib.request
import uuid
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
WEB_DIR = BASE_DIR / "web"
DEFAULT_CONTAINERS_DIR = Path(os.environ.get("LITER_CONTAINERS_DIR", "/opt/liter/containers"))
GITHUB_RELEASES_API = "https://api.github.com/repos/vibrainstudioofficial/LiTer/releases/latest"
FALLBACK_VERSION = "1.0.5"

COMPOSE_FILENAMES = ("docker-compose.yml", "docker-compose.yaml", "compose.yml", "compose.yaml")

ACTIVITY_LOG = []
LOG_LOCK = threading.Lock()
BUILD_JOBS = {}
JOBS_LOCK = threading.Lock()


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


def _registry_file(containers_dir: Path) -> Path:
    return containers_dir / ".liter-projects.json"


def load_custom_projects(containers_dir: Path) -> dict:
    reg = _registry_file(containers_dir)
    if not reg.is_file():
        return {}
    try:
        data = json.loads(reg.read_text(encoding="utf-8", errors="replace"))
        if isinstance(data, dict):
            return {str(k): str(v) for k, v in data.items() if k and v}
    except Exception:
        pass
    return {}


def save_custom_projects(containers_dir: Path, mapping: dict) -> None:
    try:
        containers_dir.mkdir(parents=True, exist_ok=True)
        _registry_file(containers_dir).write_text(
            json.dumps(mapping, indent=2, sort_keys=True), encoding="utf-8"
        )
    except Exception:
        pass


def register_custom_project(containers_dir: Path, name: str, proj_dir: Path) -> None:
    mapping = load_custom_projects(containers_dir)
    try:
        is_default = proj_dir.resolve().parent == containers_dir.resolve()
    except Exception:
        is_default = False
    if is_default:
        if name in mapping:
            del mapping[name]
            save_custom_projects(containers_dir, mapping)
        return
    mapping[name] = str(proj_dir.resolve())
    save_custom_projects(containers_dir, mapping)


def _autorun_file(containers_dir: Path) -> Path:
    return containers_dir / ".liter-autorun.json"


def load_autorun_projects(containers_dir: Path) -> set:
    f = _autorun_file(containers_dir)
    if not f.is_file():
        return set()
    try:
        data = json.loads(f.read_text(encoding="utf-8", errors="replace"))
        if isinstance(data, list):
            return {str(x).strip().lower() for x in data if str(x).strip()}
    except Exception:
        pass
    return set()


def save_autorun_projects(containers_dir: Path, names: set) -> None:
    try:
        containers_dir.mkdir(parents=True, exist_ok=True)
        _autorun_file(containers_dir).write_text(
            json.dumps(sorted(names), indent=2), encoding="utf-8"
        )
    except Exception:
        pass


def set_project_autorun(containers_dir: Path, name: str, enabled: bool, proj_dir: Path = None) -> None:
    clean = sanitize_name(name)
    if not clean:
        return
    names = load_autorun_projects(containers_dir)
    if enabled:
        names.add(clean)
    else:
        names.discard(clean)
    save_autorun_projects(containers_dir, names)

    target_dir = proj_dir if proj_dir is not None else resolve_project_dir(containers_dir, clean)
    cf = find_compose_file(target_dir)
    if cf and cf.is_file():
        try:
            yaml_text = cf.read_text(encoding="utf-8", errors="replace")
            target_pol = "unless-stopped" if enabled else '"no"'
            updated = re.sub(r"(?m)^(\s*restart\s*:\s*).*$", r"\g<1>" + target_pol, yaml_text)
            if updated != yaml_text:
                cf.write_text(updated, encoding="utf-8")
        except Exception:
            pass


def start_autorun_projects(containers_dir: Path) -> None:
    autorun = load_autorun_projects(containers_dir)
    if not autorun:
        return
    ok, _ = ensure_docker_running(max_wait_sec=12)
    if not ok:
        return
    compose = detect_compose_cmd()
    for proj_name, entry in iter_all_project_dirs(containers_dir):
        if proj_name.lower() not in autorun:
            continue
        if not find_compose_file(entry):
            continue
        add_log(f"Autorun: menyalakan project '{proj_name}'...")
        run_cmd(compose + ["up", "-d"], cwd=entry, timeout=180)


def unregister_custom_project(containers_dir: Path, name: str) -> None:
    mapping = load_custom_projects(containers_dir)
    if name in mapping:
        del mapping[name]
        save_custom_projects(containers_dir, mapping)
    names = load_autorun_projects(containers_dir)
    if name.lower() in names:
        names.discard(name.lower())
        save_autorun_projects(containers_dir, names)


def resolve_project_dir(containers_dir: Path, name: str) -> Path:
    mapping = load_custom_projects(containers_dir)
    custom = mapping.get(name)
    if custom:
        p = Path(custom)
        if p.is_dir():
            return p
    return containers_dir / name


def iter_all_project_dirs(containers_dir: Path):
    containers_dir.mkdir(parents=True, exist_ok=True)
    seen = set()
    for entry in sorted(containers_dir.iterdir()):
        if not entry.is_dir() or entry.name.startswith("."):
            continue
        seen.add(entry.name.lower())
        yield entry.name, entry
    for name, raw_path in sorted(load_custom_projects(containers_dir).items()):
        if name.lower() in seen:
            continue
        p = Path(raw_path)
        if not p.is_dir():
            continue
        seen.add(name.lower())
        yield name, p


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


def run_cmd(cmd, cwd=None, timeout=180, stdout_only=False):
    try:
        res = subprocess.run(
            cmd,
            cwd=str(cwd) if cwd else None,
            capture_output=True,
            text=True,
            timeout=timeout,
        )
        if stdout_only:
            return res.returncode, (res.stdout or "").strip()
        out = ((res.stdout or "") + "\n" + (res.stderr or "")).strip()
        return res.returncode, out
    except FileNotFoundError:
        return 127, f"Command not found: {cmd[0]}"
    except subprocess.TimeoutExpired:
        return 124, f"Command timed out after {timeout}s"
    except Exception as exc:
        return 1, str(exc)


def control_docker_service(action: str):
    """Run start/stop/restart on the system Docker service via systemd or SysVinit."""
    if shutil.which("systemctl") and Path("/run/systemd/system").is_dir():
        return run_cmd(["systemctl", action, "docker"], timeout=30)
    return run_cmd(["service", "docker", action], timeout=30)


def ensure_docker_running(max_wait_sec: int = 15):
    """Ensure Docker daemon socket is ready, starting the service if needed."""
    rc, _ = run_cmd(["docker", "info", "--format", "{{.ServerVersion}}"], timeout=4, stdout_only=True)
    if rc == 0:
        return True, ""

    if not shutil.which("docker"):
        return False, "Docker is not installed on this host."

    add_log("Docker daemon belum aktif, mencoba menyalakan service Docker...")
    srv_rc, srv_out = control_docker_service("start")
    deadline = time.monotonic() + max_wait_sec
    while time.monotonic() < deadline:
        rc, _ = run_cmd(["docker", "info", "--format", "{{.ServerVersion}}"], timeout=4, stdout_only=True)
        if rc == 0:
            return True, ""
        time.sleep(0.4)

    msg = srv_out or "Docker daemon gagal siap (cek status service docker / /var/run/docker.sock)."
    return False, msg


def load_dot_env(project_dir):
    env = {}
    if not project_dir:
        return env
    try:
        env_path = Path(project_dir) / ".env"
        if not env_path.is_file():
            return env
        for raw_line in env_path.read_text(encoding="utf-8", errors="replace").splitlines():
            line = raw_line.strip()
            if not line or line.startswith("#"):
                continue
            if line.startswith("export "):
                line = line[7:].strip()
            if "=" not in line:
                continue
            key, val = line.split("=", 1)
            key = key.strip()
            val = val.strip()
            if not key:
                continue
            if len(val) >= 2 and ((val[0] == '"' and val[-1] == '"') or (val[0] == "'" and val[-1] == "'")):
                val = val[1:-1]
            else:
                for sep in (" #", "\t#"):
                    if sep in val:
                        val = val.split(sep, 1)[0].strip()
            env[key] = val
    except Exception:
        pass
    return env


def interpolate_compose_env(text: str, env: dict) -> str:
    if not text or "$" not in text:
        return text or ""

    def repl_braced(m):
        var_name = m.group(1)
        op = m.group(2) or ""
        fallback = m.group(3) or ""
        has_val = var_name in env
        val = env.get(var_name, "")
        if op == ":-":
            return val if (has_val and val != "") else fallback
        if op == "-":
            return val if has_val else fallback
        if op in (":?", "?"):
            return val if (has_val and val != "") else ""
        return val if has_val else ""

    s = re.sub(r"\$\{([A-Za-z_][A-Za-z0-9_]*)(?:(:?-|:?\?)([^}]*))?\}", repl_braced, text)
    s = re.sub(r"(?<!\$)\$([A-Za-z_][A-Za-z0-9_]*)", lambda m: env.get(m.group(1), ""), s)
    return s.replace("$$", "$")


def strip_yaml_inline_comment(line: str) -> str:
    in_single = False
    in_double = False
    for i, ch in enumerate(line):
        if ch == "'" and not in_double:
            in_single = not in_single
        elif ch == '"' and not in_single and (i == 0 or line[i - 1] != "\\"):
            in_double = not in_double
        elif ch == "#" and not in_single and not in_double and (i == 0 or line[i - 1].isspace()):
            return line[:i]
    return line


def _add_port_from_host_part(host_part: str, out_ports: list):
    clean = (host_part or "").strip().strip('"').strip("'")
    if "-" in clean:
        clean = clean.split("-", 1)[0].strip()
    if clean.isdigit():
        p = int(clean)
        if 1 <= p <= 65535 and p not in out_ports:
            out_ports.append(p)


def _extract_host_ports_from_spec(raw_spec: str, env: dict, out_ports: list):
    spec = interpolate_compose_env((raw_spec or "").strip(), env).strip().strip('"').strip("'")
    if not spec:
        return
    if "/" in spec:
        spec = spec.split("/", 1)[0].strip()
    if spec.startswith("[") and "]:" in spec:
        spec = spec.split("]:", 1)[1]
    parts = spec.split(":")
    if len(parts) == 2:
        _add_port_from_host_part(parts[0], out_ports)
    elif len(parts) >= 3:
        _add_port_from_host_part(parts[1], out_ports)


def parse_ports_from_yaml(yaml_text: str, project_dir=None):
    ports = []
    if not yaml_text:
        return ports
    env = load_dot_env(project_dir)
    in_ports = False
    ports_indent = -1
    for raw_line in yaml_text.splitlines():
        indent = 0
        for ch in raw_line:
            if ch == " ":
                indent += 1
            elif ch == "\t":
                indent += 2
            else:
                break
        trimmed = strip_yaml_inline_comment(raw_line).strip()
        if not trimmed:
            continue
        if in_ports and (indent < ports_indent or (indent == ports_indent and not trimmed.startswith("-"))):
            in_ports = False
        if not in_ports:
            m = re.match(r"^ports\s*:\s*(.*)$", trimmed)
            if m:
                rest = m.group(1).strip()
                if rest.startswith("[") and rest.endswith("]"):
                    for item in rest[1:-1].split(","):
                        _extract_host_ports_from_spec(item, env, ports)
                else:
                    in_ports = True
                    ports_indent = indent
            continue
        pub_m = re.match(r"^(?:-\s*)?published\s*:\s*(.+)$", trimmed)
        if pub_m:
            _add_port_from_host_part(interpolate_compose_env(pub_m.group(1).strip(), env), ports)
            continue
        if re.match(r"^(?:-\s*)?(?:target|host_ip|protocol|mode|name|app_protocol)\s*:", trimmed):
            continue
        if trimmed.startswith("-"):
            _extract_host_ports_from_spec(trimmed[1:].strip(), env, ports)
    return ports


def extract_project_host_ports(compose_file: Path, yaml_text: str, project_dir: Path):
    ports = parse_ports_from_yaml(yaml_text, project_dir)
    if project_dir:
        for ov_name in ("docker-compose.override.yml", "docker-compose.override.yaml", "compose.override.yml", "compose.override.yaml"):
            ov_path = project_dir / ov_name
            try:
                if ov_path.is_file() and (not compose_file or ov_path.resolve() != compose_file.resolve()):
                    for p in parse_ports_from_yaml(ov_path.read_text(encoding="utf-8", errors="replace"), project_dir):
                        if p not in ports:
                            ports.append(p)
            except Exception:
                pass
    return ports


def extract_live_docker_ports(ports_raw: str, out_ports: list):
    if not ports_raw:
        return
    for m in re.finditer(r":(\d+)(?:-\d+)?->\d+", ports_raw):
        p = int(m.group(1))
        if 1 <= p <= 65535 and p not in out_ports:
            out_ports.append(p)


def parse_images_from_yaml(yaml_text: str):
    images = []
    for m in re.finditer(r"image:\s*([^\s#]+)", yaml_text or ""):
        img = m.group(1).split(":")[0]
        if img and img not in images:
            images.append(img)
    return images


def get_host_listening_ports():
    """Return active TCP listening ports on the Linux host from /proc/net/tcp*."""
    ports = set()
    for proc_file in ("/proc/net/tcp", "/proc/net/tcp6"):
        p = Path(proc_file)
        if not p.is_file():
            continue
        try:
            lines = p.read_text(encoding="utf-8", errors="replace").splitlines()[1:]
            for line in lines:
                cols = line.split()
                if len(cols) >= 4 and cols[3] == "0A":  # 0A = TCP_LISTEN
                    hex_port = cols[1].rsplit(":", 1)[-1]
                    port_num = int(hex_port, 16)
                    if 1 <= port_num <= 65535:
                        ports.add(port_num)
        except Exception:
            pass
    return ports


def get_used_ports(containers_dir: Path, exclude_name: str = ""):
    used = {}
    for proj_name, entry in iter_all_project_dirs(containers_dir):
        if exclude_name and proj_name.lower() == exclude_name.lower():
            continue
        cf = find_compose_file(entry)
        if not cf:
            continue
        try:
            text = cf.read_text(encoding="utf-8", errors="replace")
            for p in extract_project_host_ports(cf, text, entry):
                if str(p) not in used:
                    used[str(p)] = proj_name
        except Exception:
            pass
    for hp in get_host_listening_ports():
        if str(hp) not in used:
            used[str(hp)] = "Host OS"
    return used


def get_running_docker_info():
    rc, out = run_cmd(["docker", "ps", "--format", "{{.Names}}|{{.Ports}}|{{.Labels}}"], timeout=6, stdout_only=True)
    if rc != 0:
        return []
    containers = []
    for line in out.splitlines():
        if not line.strip():
            continue
        parts = line.split("|", 2)
        cname = parts[0].strip().lower() if len(parts) > 0 else ""
        ports_raw = parts[1].strip() if len(parts) == 3 else ""
        labels = parts[2] if len(parts) == 3 else (parts[1] if len(parts) == 2 else "")
        project = ""
        workdir = ""
        if labels:
            pm = re.search(r"com\.docker\.compose\.project=([^,]+)", labels)
            if pm:
                project = pm.group(1).strip().lower()
            wm = re.search(r"com\.docker\.compose\.project\.working_dir=([^,]+)", labels)
            if wm:
                workdir = wm.group(1).strip().rstrip("/").lower()
        if cname or project or workdir:
            containers.append({
                "name": cname,
                "portsRaw": ports_raw,
                "project": project,
                "workdir": workdir,
            })
    return containers


def get_running_container_names():
    return {c["name"] for c in get_running_docker_info() if c["name"]}


def list_projects(containers_dir: Path, check_docker: bool = True):
    containers_dir.mkdir(parents=True, exist_ok=True)
    running_containers = get_running_docker_info() if check_docker else []
    projects = []
    default_resolved = containers_dir.resolve()
    autorun_set = load_autorun_projects(containers_dir)

    for name, entry in iter_all_project_dirs(containers_dir):
        resolved_entry = entry.resolve()
        is_custom = resolved_entry.parent != default_resolved
        is_auto = name.lower() in autorun_set
        cf = find_compose_file(entry)
        if not cf:
            projects.append({
                "name": name,
                "hasCompose": False,
                "composeFile": "",
                "images": [],
                "ports": [],
                "running": False,
                "autoRun": is_auto,
                "path": str(resolved_entry),
                "rootDir": str(resolved_entry.parent),
                "customPath": is_custom,
            })
            continue

        yaml_text = cf.read_text(encoding="utf-8", errors="replace")
        if not re.search(r"(?m)^\s*services\s*:", yaml_text):
            projects.append({
                "name": name,
                "hasCompose": False,
                "emptyCompose": True,
                "composeFile": cf.name,
                "images": [],
                "ports": [],
                "running": False,
                "autoRun": is_auto,
                "path": str(resolved_entry),
                "rootDir": str(resolved_entry.parent),
                "customPath": is_custom,
            })
            continue
        images = parse_images_from_yaml(yaml_text)
        ports = extract_project_host_ports(cf, yaml_text, resolved_entry)
        resolved_str = str(resolved_entry).rstrip("/").lower()
        yaml_cnames = {m.group(1).strip().lower() for m in re.finditer(r"(?m)^\s*container_name\s*:\s*[\"']?([^\s#\"']+)[\"']?", yaml_text)}
        is_running = False
        name_low = name.lower()
        for rc_info in running_containers:
            rn = rc_info["name"]
            matched = (
                (rc_info["workdir"] and rc_info["workdir"] == resolved_str)
                or (rc_info["project"] and rc_info["project"] == name_low)
                or (rn and rn in yaml_cnames)
                or (rn and (
                    rn.startswith(f"liter-{name_low}")
                    or rn.startswith(f"{name_low}-")
                    or rn.startswith(f"{name_low}_")
                ))
            )
            if matched:
                is_running = True
                extract_live_docker_ports(rc_info["portsRaw"], ports)
        projects.append({
            "name": name,
            "hasCompose": True,
            "composeFile": cf.name,
            "images": images,
            "ports": ports,
            "running": is_running,
            "autoRun": is_auto,
            "path": str(resolved_entry),
            "rootDir": str(resolved_entry.parent),
            "customPath": is_custom,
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
    rc, out = run_cmd(["hostname", "-I"], timeout=3, stdout_only=True)
    if rc == 0 and out.strip():
        return [ip for ip in out.strip().split() if ":" not in ip]
    return []


def get_host_stats(containers_dir: Path, listen_port: int = 9090):
    docker_ver = ""
    docker_running = False
    docker_installed = shutil.which("docker") is not None
    rc, out = run_cmd(["docker", "version", "--format", "{{.Server.Version}}"], timeout=5, stdout_only=True)
    if rc == 0 and out.strip():
        docker_running = True
        docker_ver = out.strip().splitlines()[0]

    compose_ver = ""
    rc_c, out_c = run_cmd(detect_compose_cmd() + ["version", "--short"], timeout=5, stdout_only=True)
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
    autostart = get_autostart_status()

    return {
        "appVersion": read_app_version(),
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
        "autostartSupported": autostart["supported"],
        "autostartEnabled": autostart["enabled"],
        "containersDir": str(containers_dir),
    }


def get_autostart_status():
    """Return systemd autostart status for liter-homelab and docker services."""
    if not (shutil.which("systemctl") and Path("/run/systemd/system").is_dir()):
        return {"supported": False, "enabled": False}
    rc_l, out_l = run_cmd(["systemctl", "is-enabled", "liter-homelab"], timeout=4, stdout_only=True)
    rc_d, out_d = run_cmd(["systemctl", "is-enabled", "docker"], timeout=4, stdout_only=True)
    l_on = rc_l == 0 and out_l.strip() == "enabled"
    d_on = rc_d == 0 and out_d.strip() == "enabled"
    return {"supported": True, "enabled": l_on or d_on}


def read_app_version():
    """Read installed LiTer version from local VERSION file or fallback constant."""
    for cand in (BASE_DIR / "VERSION", BASE_DIR.parent / "VERSION"):
        try:
            if cand.is_file():
                val = cand.read_text(encoding="utf-8", errors="ignore").strip().lstrip("vV")
                if val:
                    return val
        except Exception:
            pass
    return FALLBACK_VERSION


def _parse_semver(ver: str):
    parts = []
    for tok in (ver or "").strip().lstrip("vV").split("."):
        m = re.match(r"(\d+)", tok)
        parts.append(int(m.group(1)) if m else 0)
    while len(parts) < 3:
        parts.append(0)
    return tuple(parts[:3])


def check_for_updates():
    """Check GitHub latest release and compare with currently running version."""
    current = read_app_version()
    req = urllib.request.Request(
        GITHUB_RELEASES_API,
        headers={"Accept": "application/vnd.github+json", "User-Agent": f"LiTer-Linux/{current}"},
    )
    try:
        with urllib.request.urlopen(req, timeout=8) as resp:
            rel = json.loads(resp.read().decode("utf-8", errors="replace"))
    except Exception as exc:
        return {"ok": False, "currentVersion": current, "updateAvailable": False, "error": str(exc)}

    latest_tag = (rel.get("tag_name") or "").strip()
    latest_ver = latest_tag.lstrip("vV")
    deb_url = ""
    deb_name = ""
    for asset in rel.get("assets") or []:
        name = asset.get("name") or ""
        if name.endswith("_all.deb") or name.endswith(".deb"):
            deb_name = name
            deb_url = asset.get("browser_download_url") or ""
            break

    has_update = bool(latest_ver) and _parse_semver(latest_ver) > _parse_semver(current)
    return {
        "ok": True,
        "currentVersion": current,
        "latestVersion": latest_ver or current,
        "latestTag": latest_tag or f"v{current}",
        "updateAvailable": has_update,
        "downloadUrl": deb_url,
        "assetName": deb_name,
        "releaseUrl": rel.get("html_url") or "",
        "canSelfUpdate": os.geteuid() == 0 if hasattr(os, "geteuid") else False,
    }


def perform_self_update():
    """Download latest .deb release and upgrade package via apt-get (root required)."""
    info = check_for_updates()
    if not info.get("ok"):
        return False, info.get("error", "Gagal cek update")
    if not info.get("updateAvailable"):
        return True, f"Sudah menggunakan versi terbaru (v{info.get('currentVersion')})."
    deb_url = info.get("downloadUrl")
    if not deb_url:
        return False, "Aset .deb tidak ditemukan di release terbaru."
    if hasattr(os, "geteuid") and os.geteuid() != 0:
        return False, f"Jalankan sebagai root untuk auto-update, atau download: {deb_url}"

    deb_tmp = Path("/tmp/liter-homelab-update.deb")
    req = urllib.request.Request(deb_url, headers={"User-Agent": f"LiTer-Linux/{info['currentVersion']}"})
    try:
        with urllib.request.urlopen(req, timeout=45) as resp:
            deb_tmp.write_bytes(resp.read())
    except Exception as exc:
        return False, f"Gagal mengunduh update: {exc}"

    add_log(f"Menginstall update {info.get('latestTag')} dari {deb_url}...")
    rc, out = run_cmd(["apt-get", "install", "-y", str(deb_tmp)], timeout=180)
    try:
        deb_tmp.unlink(missing_ok=True)
    except Exception:
        pass
    if rc == 0:
        add_log(f"Update {info.get('latestTag')} selesai.")
        return True, out or f"Berhasil update ke {info.get('latestTag')}."
    return False, out or f"apt-get install gagal (rc={rc})"


def set_autostart(enabled: bool):
    """Enable or disable systemd autostart on boot for liter-homelab and docker."""
    if not (shutil.which("systemctl") and Path("/run/systemd/system").is_dir()):
        return False, "systemd tidak aktif pada environment ini."
    op = "enable" if enabled else "disable"
    outputs = []
    ok_any = False
    for svc in ("liter-homelab", "docker"):
        if svc == "docker" and not shutil.which("docker"):
            continue
        rc, out = run_cmd(["systemctl", op, svc], timeout=15)
        if rc == 0:
            ok_any = True
        elif out:
            outputs.append(f"{svc}: {out}")
    add_log(f"Autostart saat Linux boot {'diaktifkan' if enabled else 'dimatikan'}.")
    return ok_any, "\n".join(outputs).strip()


def save_project(containers_dir: Path, name: str, yaml_text: str, create_helpers: dict, root_dir: str = "", auto_run: bool = False):
    clean = sanitize_name(name)
    if not clean:
        raise ValueError("Invalid project name")
    raw_root = (root_dir or "").strip()
    if raw_root:
        base_root = Path(raw_root).expanduser()
        if not base_root.is_absolute():
            raise ValueError("Root folder harus berupa path absolut (contoh: /opt/liter/containers atau /home/user/projects)")
        proj_dir = base_root.resolve() / clean
    else:
        proj_dir = containers_dir / clean
    proj_dir.mkdir(parents=True, exist_ok=True)
    register_custom_project(containers_dir, clean, proj_dir)
    existing_cf = find_compose_file(proj_dir)
    normalized_yaml = (yaml_text or "").replace("\r\n", "\n")
    if normalized_yaml.strip():
        compose_path = existing_cf if existing_cf else (proj_dir / "docker-compose.yml")
        compose_path.write_text(normalized_yaml, encoding="utf-8")
    elif existing_cf is None:
        (proj_dir / "docker-compose.yml").write_text("", encoding="utf-8")
    set_project_autorun(containers_dir, clean, bool(auto_run), proj_dir=proj_dir)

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


def start_build_job(containers_dir: Path, name: str, yaml_text: str, helpers: dict, root_dir: str = "", auto_run: bool = False) -> str:
    """Save project and prepare/build containers without starting them (docker compose up --no-start)."""
    job_id = uuid.uuid4().hex[:12]
    with JOBS_LOCK:
        BUILD_JOBS[job_id] = {"done": False, "ok": False, "rc": None, "logs": []}
        if len(BUILD_JOBS) > 40:
            oldest = next(iter(BUILD_JOBS))
            if oldest != job_id:
                del BUILD_JOBS[oldest]

    def append_job(msg: str) -> None:
        with JOBS_LOCK:
            job = BUILD_JOBS.get(job_id)
            if job is not None:
                job["logs"].append(msg)

    def worker() -> None:
        rc = 1
        try:
            target_root = Path(root_dir).expanduser().resolve() if (root_dir or "").strip() else containers_dir
            append_job(f"[LiTer] Menyimpan {target_root}/{name}/docker-compose.yml ...")
            proj_dir = save_project(containers_dir, name, yaml_text, helpers, root_dir=root_dir, auto_run=auto_run)
            add_log(f"Project '{name}' disimpan di {proj_dir}/docker-compose.yml (Mode: {'Autorun' if auto_run else 'Manual'})")

            if not re.search(r"(?m)^\s*services\s*:", yaml_text or ""):
                append_job("[LiTer] docker-compose.yml masih kosong — dilewati tahap docker compose build.")
                append_job("[LiTer] Silakan isi docker-compose.yml secara manual pakai editor/tool lain, lalu tekan ▶ Run.")
                rc = 0
                return

            ok, err_msg = ensure_docker_running()
            if not ok:
                append_job(f"[ERROR] Docker daemon gagal siap: {err_msg}")
                add_log(f"Gagal menyalakan Docker untuk '{name}': {err_msg}")
                return

            cmd = detect_compose_cmd() + ["up", "--no-start"]
            append_job(f"[LiTer] Menjalankan: {' '.join(cmd)} (siapkan image & container tanpa menjalankan)")
            add_log(f"Menyiapkan project '{name}' (docker compose up --no-start)...")

            proc = subprocess.Popen(
                cmd,
                cwd=str(proj_dir),
                stdout=subprocess.PIPE,
                stderr=subprocess.STDOUT,
                text=True,
                bufsize=1,
            )
            if proc.stdout is not None:
                for raw in proc.stdout:
                    line = raw.rstrip("\r\n")
                    if line:
                        append_job(line)
            rc = proc.wait(timeout=300)
            if rc == 0:
                append_job(f"[LiTer] Selesai! Container dalam keadaan Stopped. Tekan tombol '▶ Run' di dashboard untuk menjalankannya.")
            add_log(f"Project '{name}' build selesai (exit={rc}, belum dijalankan).")
        except Exception as exc:
            append_job(f"[ERROR] {exc}")
            rc = 1
        finally:
            with JOBS_LOCK:
                job = BUILD_JOBS.get(job_id)
                if job is not None:
                    job["done"] = True
                    job["rc"] = rc
                    job["ok"] = (rc == 0)

    threading.Thread(target=worker, daemon=True).start()
    return job_id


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

        if path == "/api/fs/check-compose":
            raw_p = (qs.get("path") or [""])[0].strip()
            if not raw_p:
                self._send_json(200, {"exists": False})
                return
            try:
                target = Path(raw_p).expanduser().resolve()
                cf = find_compose_file(target) if target.is_dir() else None
                if cf and cf.is_file():
                    self._send_json(200, {
                        "exists": True,
                        "fileName": cf.name,
                        "yaml": cf.read_text(encoding="utf-8", errors="replace"),
                        "parent": str(target.parent),
                        "folderName": target.name,
                        "path": str(target),
                    })
                else:
                    self._send_json(200, {"exists": False, "path": str(target)})
            except Exception:
                self._send_json(200, {"exists": False})
            return

        if path == "/api/fs/list":
            raw_p = (qs.get("path") or [""])[0].strip()
            target = Path(raw_p).expanduser() if raw_p else self.containers_dir
            try:
                if not target.is_absolute():
                    target = self.containers_dir
                resolved = target.resolve()
                if not resolved.exists() or not resolved.is_dir():
                    resolved = resolved.parent if resolved.parent.is_dir() else Path("/")
                dirs = []
                for child in sorted(resolved.iterdir(), key=lambda x: x.name.lower()):
                    try:
                        if child.is_dir() and not child.name.startswith("."):
                            dirs.append({"name": child.name, "path": str(child)})
                    except PermissionError:
                        pass
                parent = str(resolved.parent) if resolved.parent != resolved else ""
                self._send_json(200, {"ok": True, "path": str(resolved), "parent": parent, "dirs": dirs})
            except Exception as exc:
                self._send_json(200, {"ok": False, "path": str(target), "parent": "/", "dirs": [], "error": str(exc)})
            return

        if path == "/api/system/update-check":
            self._send_json(200, check_for_updates())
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
            proj_dir = resolve_project_dir(self.containers_dir, name)
            if not proj_dir.is_dir():
                self._send_json(404, {"error": "Project not found"})
                return
            cf = find_compose_file(proj_dir)
            yaml_text = cf.read_text(encoding="utf-8", errors="replace") if cf else ""
            resolved = proj_dir.resolve()
            self._send_json(200, {
                "name": name,
                "hasCompose": cf is not None,
                "yaml": yaml_text,
                "path": str(resolved),
                "rootDir": str(resolved.parent),
                "autoRun": name.lower() in load_autorun_projects(self.containers_dir),
            })
            return

        m_job = re.match(r"^/api/jobs/([a-f0-9]+)$", path)
        if m_job:
            jid = m_job.group(1)
            with JOBS_LOCK:
                job = BUILD_JOBS.get(jid)
                if job is None:
                    self._send_json(404, {"error": "Job not found"})
                    return
                payload = {"done": job["done"], "ok": job["ok"], "rc": job["rc"], "logs": list(job["logs"])}
            self._send_json(200, payload)
            return

        m_logs = re.match(r"^/api/projects/([a-zA-Z0-9\-_]+)/logs$", path)
        if m_logs:
            name = sanitize_name(m_logs.group(1))
            proj_dir = resolve_project_dir(self.containers_dir, name)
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

        if path == "/api/projects/build":
            try:
                body = self._read_json()
                name = sanitize_name(body.get("name", ""))
                yaml_text = body.get("yaml", "")
                helpers = body.get("helpers") or {}
                root_dir = (body.get("rootDir") or "").strip()
                auto_run = bool(body.get("autoRun", False))
                if not name:
                    self._send_json(400, {"ok": False, "error": "Invalid project name"})
                    return
                if root_dir and not Path(root_dir).expanduser().is_absolute():
                    self._send_json(400, {"ok": False, "error": "Root folder harus berupa path absolut (mis. /opt/liter/containers)"})
                    return
                job_id = start_build_job(self.containers_dir, name, yaml_text, helpers, root_dir=root_dir, auto_run=auto_run)
                self._send_json(200, {"ok": True, "jobId": job_id, "name": name})
            except Exception as exc:
                self._send_json(400, {"ok": False, "error": str(exc)})
            return

        if path == "/api/projects":
            try:
                body = self._read_json()
                name = sanitize_name(body.get("name", ""))
                yaml_text = body.get("yaml", "")
                run_now = bool(body.get("run", False))
                helpers = body.get("helpers") or {}
                root_dir = (body.get("rootDir") or "").strip()
                auto_run = bool(body.get("autoRun", False))

                proj_dir = save_project(self.containers_dir, name, yaml_text, helpers, root_dir=root_dir, auto_run=auto_run)
                add_log(f"Project '{name}' disimpan di {proj_dir}/docker-compose.yml (Mode: {'Autorun' if auto_run else 'Manual'})")

                cmd_out = ""
                rc = 0
                if run_now:
                    ok, err_msg = ensure_docker_running()
                    if not ok:
                        add_log(f"Gagal menyalakan Docker untuk '{name}': {err_msg}")
                        self._send_json(500, {"ok": False, "name": name, "output": err_msg})
                        return
                    add_log(f"Menjalankan project '{name}' (docker compose up -d)...")
                    rc, cmd_out = run_cmd(detect_compose_cmd() + ["up", "-d"], cwd=proj_dir, timeout=300)
                    add_log(f"Project '{name}' up selesai (exit={rc}).")

                self._send_json(200 if rc == 0 else 500, {"ok": rc == 0, "name": name, "output": cmd_out})
            except Exception as exc:
                self._send_json(400, {"ok": False, "error": str(exc)})
            return

        m_autorun = re.match(r"^/api/projects/([a-zA-Z0-9\-_]+)/autorun$", path)
        if m_autorun:
            name = sanitize_name(m_autorun.group(1))
            proj_dir = resolve_project_dir(self.containers_dir, name)
            if not proj_dir.is_dir():
                self._send_json(404, {"ok": False, "error": "Project not found"})
                return
            body = self._read_json()
            enabled = bool(body.get("autorun", False))
            set_project_autorun(self.containers_dir, name, enabled, proj_dir=proj_dir)
            add_log(f"Mode startup project '{name}' diubah ke {'Autorun' if enabled else 'Manual'}.")
            self._send_json(200, {"ok": True, "autoRun": enabled})
            return

        m_action = re.match(r"^/api/projects/([a-zA-Z0-9\-_]+)/(up|down|restart|pull)$", path)
        if m_action:
            name = sanitize_name(m_action.group(1))
            action = m_action.group(2)
            proj_dir = resolve_project_dir(self.containers_dir, name)
            if not proj_dir.is_dir():
                self._send_json(404, {"ok": False, "error": "Project not found"})
                return
            if action in ("up", "restart", "pull"):
                ok, err_msg = ensure_docker_running()
                if not ok:
                    add_log(f"Docker tidak siap saat {action} '{name}': {err_msg}")
                    self._send_json(500, {"ok": False, "output": err_msg})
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
            rc, out = control_docker_service(action)
            if rc == 0 and action in ("start", "restart"):
                ok, err_msg = ensure_docker_running()
                if not ok:
                    rc = 1
                    out = err_msg
            add_log(f"Docker service {action} selesai (exit={rc}).")
            self._send_json(200 if rc == 0 else 500, {"ok": rc == 0, "output": out})
            return

        if path == "/api/docker/prune":
            ok, err_msg = ensure_docker_running()
            if not ok:
                self._send_json(500, {"ok": False, "output": err_msg})
                return
            add_log("Menjalankan 'docker system prune -af'...")
            rc, out = run_cmd(["docker", "system", "prune", "-af"], timeout=120)
            add_log("Docker prune selesai.")
            self._send_json(200 if rc == 0 else 500, {"ok": rc == 0, "output": out})
            return

        if path == "/api/system/autostart":
            body = self._read_json()
            enabled = bool(body.get("enabled", False))
            ok, msg = set_autostart(enabled)
            status = get_autostart_status()
            self._send_json(200 if ok else 500, {"ok": ok, "enabled": status["enabled"], "output": msg})
            return

        if path == "/api/system/update":
            ok, msg = perform_self_update()
            self._send_json(200 if ok else 500, {"ok": ok, "output": msg})
            return

        self.send_error(404, "Not found")

    def do_DELETE(self):
        m = re.match(r"^/api/projects/([a-zA-Z0-9\-_]+)$", urllib.parse.urlparse(self.path).path)
        if not m:
            self.send_error(404, "Not found")
            return
        name = sanitize_name(m.group(1))
        proj_dir = resolve_project_dir(self.containers_dir, name)
        if not proj_dir.is_dir():
            unregister_custom_project(self.containers_dir, name)
            self._send_json(404, {"ok": False, "error": "Project not found"})
            return

        if find_compose_file(proj_dir):
            run_cmd(detect_compose_cmd() + ["down", "-v"], cwd=proj_dir, timeout=60)
        shutil.rmtree(proj_dir, ignore_errors=True)
        unregister_custom_project(self.containers_dir, name)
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
    threading.Thread(target=start_autorun_projects, args=(containers_dir,), daemon=True).start()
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
