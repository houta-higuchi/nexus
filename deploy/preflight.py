"""Read-only host checks and pinned SSH transport."""
import base64
from contextlib import contextmanager
from typing import Iterator
import hashlib
import ipaddress
import re
import subprocess
import tempfile
import time
from pathlib import Path
from typing import Any, Optional

from pack import RUNTIME_INDEX
from projects import InventoryError
from packages import PROBE_PACKAGES, compare_packages

HAPROXY_INDEX = "b0277d2d1dd31051fc74fe5f81b3ed1c9df10046b43a5ec3cf7eb3ce1e7a7d62"

PROBE = r"""
set -eu
export LC_ALL=C
. /etc/os-release
[ "$ID" = ubuntu ] || exit 41
echo ubuntu="$VERSION_ID"
echo arch="$(dpkg --print-architecture)"
echo cpu="$(nproc)"
awk '/MemTotal:/ {print "totalMB=" int($2/1024)} /MemAvailable:/ {print "memoryMB=" int($2/1024)}' /proc/meminfo
echo epoch="$(date +%s)"
echo kernel="$(uname -r)"
if [ -d /run/systemd/system ]; then
    if [ "$(timedatectl show -p NTPSynchronized --value 2>/dev/null)" = yes ]; then
        echo timeSync=1
    else
        echo timeSync=0
    fi
fi
if [ "$(id -u)" = 0 ] || sudo -n -l /usr/bin/apt-get >/dev/null 2>&1; then echo sudo=1; else echo sudo=0; fi
disk=/
for dir in /opt /opt/nexus /opt/nexus/data; do if [ -d "$dir" ]; then disk=$dir; fi; done
df -Pm "$disk" | awk 'END {print "freeMB=" $4}'
for dir in / /opt /var /var/lib /var/lib/docker /var/lib/containerd /opt/nexus /opt/nexus/backups /opt/nexus/data; do
  if [ -d "$dir" ]; then df -Pm "$dir" | awk -v d="$dir" 'END {print "mount=" d " " $6 " " $4}'; fi
done
if { [ ! -e /opt/nexus ] && [ ! -L /opt/nexus ]; } || { [ -d /opt/nexus ] && [ ! -L /opt/nexus ] && [ -r /opt/nexus ] &&
    entries=$(ls -A /opt/nexus) && [ -z "$entries" ]; }; then echo known=1; else echo known=0; fi
awk '$4=="0A" {split($2,a,":");print "port=" a[2]}' /proc/net/tcp /proc/net/tcp6
ip -4 route get "$1" 2>/dev/null | grep -q " src $2 " && echo route=1 || echo route=0
# Prefer the configured Ubuntu archive over an unrelated public endpoint.
mirror=archive.ubuntu.com
uri=https://archive.ubuntu.com/ubuntu
case "${VERSION_CODENAME:-}" in
    jammy|noble|resolute)
        candidate=$(apt-get indextargets --format '$(REPO_URI) $(CODENAME) $(TRUSTED)' 2>/dev/null |
            awk -v suite="$VERSION_CODENAME" '$2==suite && $3=="yes" {print $1; exit}')
        case "${candidate%/}" in
            http://mirrors.tencentyun.com/ubuntu|https://mirrors.tencentyun.com/ubuntu)
                mirror=mirrors.tencentyun.com
                uri=${candidate%/}
                echo archive=tencent ;;
            http://archive.ubuntu.com/ubuntu|https://archive.ubuntu.com/ubuntu)
                uri=${candidate%/}
                echo archive=ubuntu ;;
            *) echo archive=unconfirmed ;;
        esac ;;
esac
timeout 5 getent hosts "$mirror" >/dev/null && echo dns=1 || echo dns=0
connect() {
    timeout 4 bash -c 'exec 3<>/dev/tcp/$1/$2' _ "$1" "$2" 2>/dev/null && echo 1 || echo 0
}
case "$uri" in http:*) port=80 ;; *) port=443 ;; esac
echo apt="$(connect "$mirror" "$port")"
echo registry="$(connect registry-1.docker.io 443)"
echo ghcr="$(connect ghcr.io 443)"
if command -v curl >/dev/null; then
    manifest_hash() {
        curl -q --connect-timeout 4 --max-time 10 -fs "$@" | sha256sum
    }
    http_status() {
        curl -q --connect-timeout 3 --max-time 5 -s -o /dev/null -w '%{http_code}' "$1" || :
    }
    echo registryHttp="$(http_status https://registry-1.docker.io/v2/)"
    echo ghcrHttp="$(http_status https://ghcr.io/v2/)"
    if [ "$mirror" = mirrors.tencentyun.com ]; then
        result=$(manifest_hash \
            -H 'Accept: application/vnd.oci.image.index.v1+json, application/vnd.oci.image.manifest.v1+json, application/vnd.docker.distribution.manifest.list.v2+json, application/vnd.docker.distribution.manifest.v2+json' \
            https://mirror.ccs.tencentyun.com/v2/library/haproxy/manifests/sha256:@HAPROXY@)
        [ "${result%% *}" = "@HAPROXY@" ] && echo mirrorVerified=1 || echo mirrorVerified=0
    fi
    if command -v gpgv >/dev/null && [ -r /usr/share/keyrings/ubuntu-archive-keyring.gpg ]; then
        if curl -q --connect-timeout 3 --max-time 7 -fs "$uri/dists/$VERSION_CODENAME/InRelease" |
            gpgv --keyring /usr/share/keyrings/ubuntu-archive-keyring.gpg - >/dev/null 2>&1; then
            echo aptSigned=1
        else
            echo aptSigned=0
        fi
    fi
    manifest=$(manifest_hash \
        https://mcr.microsoft.com/v2/dotnet/aspnet/manifests/sha256:@INDEX@)
    [ "${manifest%% *}" = "@INDEX@" ] && echo mcr=1 || echo mcr=0
fi
if [ -r /var/cache/nexus/bundle.json ]; then echo offline=1; else echo offline=0; fi
for pkg in @PACKAGES@; do
  dpkg-query -W -f='pkg=${Package} ${db:Status-Status} ${Version}\n' "$pkg" 2>/dev/null || :
done
""".replace("@INDEX@", RUNTIME_INDEX).replace("@HAPROXY@", HAPROXY_INDEX).replace(
    "@PACKAGES@", " ".join(PROBE_PACKAGES))


def registry_path(data: dict[str, Any]) -> str:
    if data["registry"] and data.get("registryHttp") in (200, 401):
        return "docker-hub"
    if data.get("archive") == "tencent" and data.get("mirrorVerified") == 1:
        return "tencent-mirror"
    return "unavailable"


def assess(data: dict[str, Any], ports: set[int], now: int) -> list[str]:
    checks = {
        "permission": data["sudo"], "ubuntu": data["ubuntu"] in ("22.04", "24.04", "26.04"),
        "architecture": data["arch"] in ("amd64", "arm64"), "clock": abs(now - data["epoch"]) < 120,
        "memory": data["memoryMB"] >= 1024, "disk": data["freeMB"] >= 10240 and all(
            item["freeMB"] >= 10240 for item in data.get("mounts", {}).values()),
        "port": not ports.intersection(data["occupied"]), "unknown-data": data["known"],
        "private-route": data["route"], "dns": data["dns"],
        "packages": data["apt"] and data.get("archive") in ("ubuntu", "tencent"),
        "registry": registry_path(data) != "unavailable",
        "ghcr": data["ghcr"] and data.get("ghcrHttp") in (200, 401),
        "time-sync": data.get("timeSync", 1), "apt-signature": data.get("aptSigned") == 1,
    }
    return [name for name, ok in checks.items() if not ok]


def parse_probe(raw: str) -> dict[str, Any]:
    data: dict[str, Any] = {"occupied": [], "software": {}, "mounts": {}}
    for line in raw.splitlines():
        key, _, value = line.partition("=")
        if key in ("sudo", "cpu", "memoryMB", "epoch", "freeMB", "known", "route", "dns",
                   "apt", "registry", "ghcr", "offline", "totalMB", "timeSync", "aptSigned", "mcr",
                   "registryHttp", "ghcrHttp", "mirrorVerified"):
            data[key] = int(value)
        elif key == "archive" and value in ("tencent", "ubuntu", "unconfirmed"):
            data[key] = value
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


class IdentityError(InventoryError):
    """No authentication has been attempted."""


def validate_target(target: dict[str, Any], peer: str) -> Path:
    if not re.fullmatch(r"SHA256:[A-Za-z0-9+/]{43}", str(target.get("fingerprint", ""))):
        raise IdentityError("缺失主机指纹")
    ipaddress.IPv4Address(target["address"])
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
    return key


def validate_pair(targets: dict[str, Any]) -> None:
    if not isinstance(targets, dict) or set(targets) != {"A", "B"}:
        raise InventoryError("必须提供两个已授权目标")
    try:
        first, second = targets["A"], targets["B"]
        validate_target(first, second["private"])
        validate_target(second, first["private"])
        if (first["fingerprint"] == second["fingerprint"] or
                (first["address"], first["port"]) == (second["address"], second["port"])):
            raise InventoryError("两节点主机指纹及连接端点必须独立")
    except (KeyError, TypeError, AttributeError):
        raise InventoryError("节点字段缺失或格式错误") from None


def inspect_host(target: dict[str, Any], peer: str) -> dict[str, Any]:
    result = pinned_ssh(target, peer, PROBE, 85)
    if result.returncode:
        raise InventoryError("授权失败或基础探测未完成")
    return parse_probe(result.stdout)


@contextmanager
def pinned_command(target: dict[str, Any], peer: str) -> Iterator[list[str]]:
    key = validate_target(target, peer)
    host, port, user = target["address"], target["port"], target["user"]
    local = target["private"]
    scan = subprocess.run(["ssh-keyscan", "-T", "6", "-t", "ed25519", "-p", str(port), host],
                          capture_output=True, text=True, timeout=10)
    if scan.returncode or not scan.stdout:
        raise IdentityError("无法读取主机身份")
    keys = [line.split() for line in scan.stdout.splitlines()
            if line.strip() and not line.lstrip().startswith("#")]
    if len(keys) != 1:
        raise IdentityError("主机密钥数量无效")
    parts = keys[0]
    if len(parts) != 3 or parts[1] != "ssh-ed25519":
        raise IdentityError("主机密钥格式无效")
    digest = hashlib.sha256(base64.b64decode(parts[2], validate=True)).digest()
    if "SHA256:" + base64.b64encode(digest).decode().rstrip("=") != target["fingerprint"]:
        raise IdentityError("主机指纹不匹配")
    with tempfile.NamedTemporaryFile() as known:
        alias = host if port == 22 else f"[{host}]:{port}"
        known.write(f"{alias} ssh-ed25519 {parts[2]}\n".encode())
        known.flush()
        command = [
            "ssh", "-F", "/dev/null", "-T", "-oBatchMode=yes", "-oIdentitiesOnly=yes",
            "-oIdentityAgent=none", "-oStrictHostKeyChecking=yes", "-oGlobalKnownHostsFile=/dev/null",
            "-oUserKnownHostsFile=" + known.name, "-oUpdateHostKeys=no", "-oClearAllForwardings=yes",
            "-oConnectTimeout=8", "-p", str(port), "-i", str(key), user + "@" + host,
        ]
        yield command


def pinned_ssh(target: dict[str, Any], peer: str, script: str, timeout: int, *,
               operation: str = "", upload: Optional[Path] = None) -> subprocess.CompletedProcess[str]:
    if operation not in ("", "status", "versions", "id"):
        raise InventoryError("未登记的操作")
    with pinned_command(target, peer) as command:
        if upload is not None:
            with upload.open("rb") as stream:
                return subprocess.run(command + ["sudo -nk sh -ec 'umask 077; cd /opt/nexus/releases; "
                    "flock -n .receive-lock sh -ec \"cat > candidate.part && mv candidate.part candidate.tar.gz\"'"],
                    stdin=stream, text=True, capture_output=True, timeout=timeout)
        command.extend([operation] if operation else ["sh", "-s", "--", peer, target["private"]])
        return subprocess.run(command, input=script, text=True, capture_output=True, timeout=timeout)


def host_report(node: str, target: dict[str, Any], peer: str, plan: dict[str, Any]) -> dict[str, Any]:
    try:
        facts = inspect_host(target, peer)
        services = plan["nodes"][node]["services"]
        occupied = {p for service in services.values() for p in service["ports"]}
        errors = assess(facts, occupied, int(time.time()))
        packages = compare_packages(node, facts["software"])
        if any(row["action"] == "conflict" for row in packages.values()):
            errors.append("package-conflict")
        return {"facts": facts, "packages": packages, "blocked": errors, "stage": "preflight",
                "registryPath": registry_path(facts),
                "conflictingPorts": sorted(occupied.intersection(facts["occupied"]))}
    except IdentityError as error:
        return {"stage": "identity", "blocked": [str(error)]}
    except InventoryError as error:
        return {"stage": "probe", "blocked": [str(error)]}
    except (ValueError, KeyError, TypeError, OSError, subprocess.SubprocessError, AttributeError):
        return {"stage": "probe", "blocked": ["连接、输入或探测结果无效"]}


def preflight(targets: dict[str, Any], plan: dict[str, Any]) -> dict[str, Any]:
    validate_pair(targets)
    reports: dict[str, Any] = {}
    for node, peer in (("A", "B"), ("B", "A")):
        reports[node] = host_report(node, targets[node], targets[peer]["private"], plan)
    return {"ok": all(not result["blocked"] for result in reports.values()), "nodes": reports}


def access_table(path: Path, base: Path = Path.cwd()) -> dict[str, Any]:
    if path.is_symlink() or not path.is_file() or path.stat().st_mode & 0o077:
        raise InventoryError("接入表必须为本机私有普通文件")
    rows = [line.split("|")[1:-1] for line in path.read_text(encoding="utf-8").splitlines()
            if line.startswith("|") and line.rstrip().endswith("|")]

    def field(label: str, index: int) -> str:
        matches = [row[index].strip().strip("`") for row in rows if len(row) == 3 and label in row[0]]
        if len(matches) != 1:
            raise InventoryError("缺少或重复的接入表字段")
        return matches[0]

    targets: dict[str, Any] = {}
    for index, node in enumerate("AB", 1):
        fp = field("主机公钥指纹", index)
        matched = re.fullmatch(r"(?:256\s+)?(SHA256:[A-Za-z0-9+/]{43})(?:\s+.*\(ED25519\))?", fp)
        if not matched:
            raise InventoryError(f"{node} 主机指纹无效")
        key = Path(field("密钥文件路径", index)).expanduser()
        if not key.is_absolute():
            key = base / key
        port = int(field("SSH 端口", index))
        user = field("SSH 登录用户名", index)
        targets[node] = dict(address=str(ipaddress.IPv4Address(field("公网 IPv4", index))),
                             private=private(field("私网 IPv4", index)), port=port, user=user,
                             key=str(key), fingerprint=matched[1])
    validate_pair(targets)
    return targets
