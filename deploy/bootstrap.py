"""Base packages for the approved Shanghai Ubuntu 26.04 amd64 hosts."""
from __future__ import annotations

import base64
import hashlib
import subprocess
from pathlib import Path
from typing import Any
from urllib.request import urlopen

from packages import ROLES, compare_packages
from preflight import pinned_ssh, preflight
from projects import InventoryError

VERSIONS = {
    "docker.io": "29.1.3-0ubuntu4.1",
    "docker-compose-v2": "2.40.3+ds1-0ubuntu1",
    "restic": "0.18.1-3ubuntu1",
    "certbot": "4.0.0-4ubuntu0.1",
    "postgresql-client-16": "16.16-1.pgdg26.04+1",
}
CLIENT = "postgresql-client-16"
CLIENT_URL = ("https://apt.postgresql.org/pub/repos/apt/pool/main/p/postgresql-16/"
              f"postgresql-client-16_{VERSIONS[CLIENT]}_amd64.deb")
# From the signed resolute-pgdg main/binary-amd64 index, see change 0018.
CLIENT_HASH = "ddc8a023f135d8d984d9b11787d139e34b62ab93d4a8de5162f17b4eb13e7050"


def selection(node: str, facts: dict[str, Any]) -> dict[str, str]:
    if (facts["ubuntu"], facts["arch"], facts.get("archive")) != ("26.04", "amd64", "tencent"):
        raise InventoryError("当前软件锁仅适用于上海 Ubuntu 26.04 amd64")
    rows = compare_packages(node, facts["software"])
    if any(row["action"] == "conflict" for row in rows.values()):
        raise InventoryError("软件版本或渠道冲突")
    missing = {}
    for name in ("docker.io", "docker-compose-v2", "restic", ROLES[node]):
        if name not in rows:
            raise InventoryError("未锁定的软件渠道")
        if rows[name]["action"] == "missing":
            missing[name] = VERSIONS[name]
    return missing


def client_payload(path: Path | None) -> str:
    if path is None:
        with urlopen(CLIENT_URL, timeout=60) as response:
            data = response.read(2_000_000)
    else:
        if not path.is_file() or path.stat().st_size > 2_000_000:
            raise InventoryError("PostgreSQL 客户端文件无效")
        data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != CLIENT_HASH:
        raise InventoryError("PostgreSQL 客户端摘要错误")
    return base64.encodebytes(data).decode("ascii")


SCRIPT = r"""set -eu
sudo -n -k /bin/bash -s <<'NEXUS_BASE'
set -euo pipefail
export LC_ALL=C DEBIAN_FRONTEND=noninteractive NEEDRESTART_MODE=l
stage() { printf 'stage=%s\n' "$1"; }
stage guard
. /etc/os-release
[[ $ID == ubuntu && $VERSION_ID == 26.04 && $(dpkg --print-architecture) == amd64 ]]
[[ ! -L /opt/nexus && ! -e /opt/nexus ]]
[[ $(ufw status) == 'Status: inactive' ]]
audit=$(dpkg --audit)
[[ -z $audit ]]
[[ $(timedatectl show -p NTPSynchronized --value) == yes ]]
if [[ @ENGINE@ == new ]]; then
    for item in /var/lib/docker /var/lib/containerd /etc/docker /etc/containerd /run/docker.sock; do
        [[ ! -e "$item" && ! -L "$item" ]]
    done
else
    volumes=$(docker -H unix:///run/docker.sock volume ls -q)
    containers=$(docker -H unix:///run/docker.sock ps -aq)
    [[ -z $volumes && -z $containers ]]
fi
if [[ @CERT@ == new ]]; then
    for item in /etc/letsencrypt /var/lib/letsencrypt; do
        [[ ! -e "$item" && ! -L "$item" ]]
    done
fi
work=$(mktemp -d)
trap 'rm -f "$work/client.deb" "$work/plan"; rmdir "$work"' EXIT
set -- @LOCKS@
@CLIENT@
if (( $# )); then
    stage sources
    sources=$(apt-get indextargets --format '$(REPO_URI) $(TRUSTED)' | sort -u)
    [[ $sources =~ ^https?://mirrors\.tencentyun\.com/ubuntu/?[[:space:]]yes$ ]]
    options=(--no-install-recommends --no-remove --no-upgrade -o Acquire::Retries=2
             -o Acquire::AllowInsecureRepositories=false -o APT::Get::AllowUnauthenticated=false)
    stage resolve
    apt-get -s "${options[@]}" install "$@" >"$work/plan"
    grep -Eq '^0 upgraded, [1-9][0-9]* newly installed, 0 to remove and [0-9]+ not upgraded[.]$' "$work/plan"
    stage download
    apt-get -y --download-only "${options[@]}" install "$@" </dev/null >/dev/null
    if [[ @ACTION@ == apply ]]; then
        stage install
        apt-get -y "${options[@]}" install "$@" </dev/null >/dev/null
        if [[ @CERT@ == new ]]; then systemctl disable --now certbot.timer; fi
    fi
fi
if [[ @ACTION@ == apply ]]; then
    stage verify
    systemctl is-active --quiet docker.service
    systemctl is-enabled --quiet docker.service
    systemctl is-active --quiet containerd.service
    systemctl is-enabled --quiet containerd.service
    systemctl is-active --quiet logrotate.timer
    systemctl is-enabled --quiet logrotate.timer
    [[ $(ufw status) == 'Status: inactive' ]]
    [[ $(timedatectl show -p NTPSynchronized --value) == yes ]]
    docker -H unix:///run/docker.sock version --format '{{.Server.Version}}' >/dev/null
    docker compose version --short | grep -Eq '^v?2\.'
    restic version >/dev/null
    if [[ @NODE@ == A ]]; then
        /usr/lib/postgresql/16/bin/pg_dump --version | grep -q ' 16\.'
        /usr/lib/postgresql/16/bin/pg_restore --version | grep -q ' 16\.'
    else
        certbot --version >/dev/null
        [[ $(systemctl is-enabled certbot.timer) == disabled ]]
        [[ $(systemctl is-active certbot.timer) == inactive ]]
    fi
fi
stage done
NEXUS_BASE
"""

STAGE_CLIENT = r"""stage client
base64 -d >"$work/client.deb" <<'END_CLIENT'
@PAYLOAD@END_CLIENT
echo "@HASH@  $work/client.deb" | sha256sum --check --status
[[ $(dpkg-deb -f "$work/client.deb" Package) == postgresql-client-16 ]]
[[ $(dpkg-deb -f "$work/client.deb" Version) == @VERSION@ ]]
set -- "$@" "$work/client.deb"
"""


def build_script(node: str, facts: dict[str, Any], apply: bool, client: Path | None) -> str:
    missing = selection(node, facts)
    locks = " ".join(f"{name}={version}" for name, version in missing.items() if name != CLIENT)
    stage = ""
    if CLIENT in missing:
        stage = (STAGE_CLIENT.replace("@HASH@", CLIENT_HASH).replace("@VERSION@", VERSIONS[CLIENT])
                 .replace("@PAYLOAD@", client_payload(client)))
    return (SCRIPT.replace("@NODE@", node).replace("@ACTION@", "apply" if apply else "prepare")
            .replace("@ENGINE@", "new" if "docker.io" in missing else "reuse")
            .replace("@CERT@", "new" if "certbot" in missing else "reuse")
            .replace("@LOCKS@", locks).replace("@CLIENT@", stage))


def install_base(targets: dict[str, Any], plan: dict[str, Any], apply: bool, client: Path | None) -> dict[str, Any]:
    report = preflight(targets, plan)
    if not report["ok"]:
        return report
    nodes = report["nodes"]
    for node in "AB":
        if any(name not in VERSIONS and row["action"] != "reuse"
               for name, row in nodes[node]["packages"].items()):
            raise InventoryError("当前安装器缺少已锁定的系统前置软件")
    scripts = {n: build_script(n, nodes[n]["facts"], apply, client) for n in "AB"}
    for node, peer in (("A", "B"), ("B", "A")):
        current = nodes[node]
        current["stage"] = "connect"
        try:
            process = pinned_ssh(targets[node], targets[peer]["private"], scripts[node], 600)
            for line in process.stdout.splitlines():
                if line in ("stage=guard", "stage=client", "stage=sources", "stage=resolve", "stage=download",
                            "stage=install", "stage=verify", "stage=done"):
                    current["stage"] = line[6:]
            if process.returncode or current["stage"] != "done":
                current["blocked"].append("基础软件步骤失败，请先核对当前阶段")
        except (InventoryError, OSError, subprocess.SubprocessError, ValueError):
            current["blocked"].append("连接或操作中断，复核主机状态后重试")
        if current["blocked"]:
            report["ok"] = False
            return report
    if not apply:
        return {**report, "action": "prepared"}
    after = preflight(targets, plan)
    for node in "AB":
        current = after["nodes"][node]
        if current["blocked"]:
            continue
        current["stage"] = "verify"
        current["verifiedServices"] = {
            "docker": "active-enabled", "containerd": "active-enabled", "logrotate.timer": "active-enabled",
            "ufw": "inactive", "ntp": "synchronized",
            **({"pg_dump": "16.x", "pg_restore": "16.x"} if node == "A" else {"certbot.timer": "inactive-disabled"}),
        }
        for name, row in current["packages"].items():
            old = nodes[node]["packages"].get(name)
            if old is None:
                current["blocked"].append("软件来源发生变化 " + name)
                after["ok"] = False
                continue
            expected = old["detected"] or VERSIONS[name]
            row["expected"] = expected
            if row["detected"] != expected:
                current["blocked"].append("安装后版本不符 " + name)
                after["ok"] = False
            elif not old["detected"]:
                row["action"] = "installed"
    return {**after, "action": "checked"}
