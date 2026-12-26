"""Only fixed read-only probes are sent over SSH. Pin the key before authentication."""
import base64
import hashlib
import ipaddress
import os
import re
import subprocess
import tempfile
import time
from pathlib import Path
from typing import Any

from projects import InventoryError

PROBE = r"""
set -eu
export LC_ALL=C
. /etc/os-release
[ "$ID" = ubuntu ] || exit 41
echo ubuntu="$VERSION_ID"
echo arch="$(dpkg --print-architecture)"
echo cpu="$(nproc)"
awk '/MemAvailable:/ {print "memoryMB=" int($2/1024)}' /proc/meminfo
echo epoch="$(date +%s)"
echo kernel="$(uname -r)"
if [ "$(id -u)" = 0 ] || sudo -n -l /usr/bin/apt-get >/dev/null 2>&1; then echo sudo=1; else echo sudo=0; fi
disk=/
for dir in /opt /opt/nexus /opt/nexus/data; do if [ -d "$dir" ]; then disk=$dir; fi; done
df -Pm "$disk" | awk 'END {print "freeMB=" $4}'
for dir in / /opt /var/lib/docker /opt/nexus /opt/nexus/backups /opt/nexus/data; do
  if [ -d "$dir" ]; then df -Pm "$dir" | awk -v d="$dir" 'END {print "mount=" d " " $6 " " $4}'; fi
done
if [ ! -e /opt/nexus ] || { [ -d /opt/nexus ] && [ ! -L /opt/nexus ] && [ -r /opt/nexus ] &&
    [ -z "$(ls -A /opt/nexus)" ]; }; then echo known=1; else echo known=0; fi
awk '$4=="0A" {split($2,a,":");print "port=" a[2]}' /proc/net/tcp /proc/net/tcp6
ip -4 route get "$1" 2>/dev/null | grep -q " src $2 " && echo route=1 || echo route=0
timeout 5 getent hosts archive.ubuntu.com >/dev/null && echo dns=1 || echo dns=0
connect() {
    timeout 5 bash -c 'exec 3<>/dev/tcp/$1/443' _ "$1" 2>/dev/null && echo 1 || echo 0
}
echo apt="$(connect archive.ubuntu.com)"
echo registry="$(connect registry-1.docker.io)"
echo ghcr="$(connect ghcr.io)"
if [ -r /var/cache/nexus/bundle.json ]; then echo offline=1; else echo offline=0; fi
for pkg in ca-certificates curl gnupg docker-ce docker.io docker-compose-v2 docker-compose-plugin restic systemd ufw logrotate chrony postgresql-client-16 certbot; do
  dpkg-query -W -f='pkg=${Package} ${db:Status-Status} ${Version}\n' "$pkg" 2>/dev/null || :
done
"""


def assess(data: dict[str, Any], ports: set[int], now: int) -> list[str]:
    checks = {
        "permission": data["sudo"], "ubuntu": data["ubuntu"] in ("22.04", "24.04"),
        "architecture": data["arch"] in ("amd64", "arm64"), "clock": abs(now - data["epoch"]) < 120,
        "memory": data["memoryMB"] >= 1024, "disk": data["freeMB"] >= 10240,
        "port": not ports.intersection(data["occupied"]), "unknown-data": data["known"],
        "private-route": data["route"], "dns": data["dns"], "packages": data["apt"],
        "registry": data["registry"], "ghcr": data["ghcr"],
    }
    return [name for name, ok in checks.items() if not ok]


def parse_probe(raw: str) -> dict[str, Any]:
    data: dict[str, Any] = {"occupied": [], "software": {}, "mounts": {}}
    for line in raw.splitlines():
        key, _, value = line.partition("=")
        if key in ("sudo", "cpu", "memoryMB", "epoch", "freeMB", "known", "route", "dns",
                   "apt", "registry", "ghcr", "offline"):
            data[key] = int(value)
        elif key == "port":
            data["occupied"].append(int(value, 16))
        elif key == "pkg" and re.fullmatch(r"[a-z0-9.-]+ installed [a-zA-Z0-9.+:~_-]+", value):
            name, _, version = value.split()
            data["software"][name] = version
        elif key == "mount" and re.fullmatch(r"[/a-z-]+ [/a-z-]+ [0-9]+", value):
            directory, mount, free = value.split()
            data["mounts"][directory] = {"mount": mount, "freeMB": int(free)}
        elif key in ("ubuntu", "arch", "kernel") and re.fullmatch("[A-Za-z0-9.+_-]{1,64}", value):
            data[key] = value
    data["occupied"] = sorted(set(data["occupied"]))
    return data


def private(value: str) -> str:
    address = ipaddress.IPv4Address(value)
    if not any(address in ipaddress.ip_network(block) for block in ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")):
        raise InventoryError("私网地址无效")
    return str(address)


def inspect_host(target: dict[str, Any], peer: str) -> dict[str, Any]:
    if not re.fullmatch(r"SHA256:[A-Za-z0-9+/]{43}", str(target.get("fingerprint", ""))):
        raise InventoryError("缺失主机指纹")
    host = str(ipaddress.IPv4Address(target["address"]))
    port = target["port"]
    user = target["user"]
    local = private(target["private"])
    peer = private(peer)
    if (type(port) is not int or not 1 <= port <= 65535 or not re.fullmatch("[a-z_][a-z0-9_-]*", user)
            or peer == local):
        raise InventoryError("节点参数无效")
    key = Path(target["key"]).expanduser()
    if not key.is_absolute() or key.is_symlink() or not key.is_file() or key.stat().st_mode & 0o077:
        raise InventoryError("密钥路径或权限无效")
    scan = subprocess.run(["ssh-keyscan", "-T", "6", "-t", "ed25519", "-p", str(port), host],
                          capture_output=True, text=True, timeout=10)
    if scan.returncode or not scan.stdout:
        raise InventoryError("无法读取主机身份")
    parts = scan.stdout.strip().split()
    if len(parts) != 3 or parts[1] != "ssh-ed25519":
        raise InventoryError("主机密钥格式无效")
    digest = hashlib.sha256(base64.b64decode(parts[2], validate=True)).digest()
    if "SHA256:" + base64.b64encode(digest).decode().rstrip("=") != target["fingerprint"]:
        raise InventoryError("主机指纹不匹配")
    with tempfile.NamedTemporaryFile() as known:
        known.write(scan.stdout.encode())
        known.flush()
        result = subprocess.run([
            "ssh", "-F", "/dev/null", "-T", "-oBatchMode=yes", "-oIdentitiesOnly=yes",
            "-oIdentityAgent=none", "-oStrictHostKeyChecking=yes", "-oGlobalKnownHostsFile=/dev/null",
            "-oUserKnownHostsFile=" + known.name, "-oUpdateHostKeys=no", "-oClearAllForwardings=yes",
            "-oConnectTimeout=8", "-p", str(port), "-i", str(key), user + "@" + host,
            "sh", "-s", "--", peer, local], input=PROBE, text=True, capture_output=True, timeout=45)
    if result.returncode:
        raise InventoryError("授权失败或基础探测未完成")
    return parse_probe(result.stdout)


def preflight(targets: dict[str, Any], plan: dict[str, Any]) -> dict[str, Any]:
    if not isinstance(targets, dict) or set(targets) != {"A", "B"}:
        raise InventoryError("必须提供两个已授权目标")
    reports: dict[str, Any] = {}
    for node, peer in (("A", "B"), ("B", "A")):
        try:
            facts = inspect_host(targets[node], targets[peer]["private"])
            services = plan["nodes"][node]["services"]
            occupied = {p for service in services.values() for p in service["ports"]}
            errors = assess(facts, occupied, int(time.time()))
            reports[node] = {"facts": facts, "blocked": errors}
        except InventoryError as error:
            reports[node] = {"blocked": [str(error)]}
        except (ValueError, KeyError, TypeError, OSError, subprocess.SubprocessError, AttributeError):
            reports[node] = {"blocked": ["连接、输入或探测结果无效"]}
    return {"ok": all(not result["blocked"] for result in reports.values()), "nodes": reports}
