"""Prepare only the fixed staging receiver. Run from the trusted installation workstation."""
from __future__ import annotations

import base64
import ipaddress
import json
import os
import re
import subprocess
import sys
import urllib.request
from pathlib import Path

from cloud import HERE, locations, public_key
from preflight import pinned_ssh
from projects import InventoryError

SOCKET = """[Unit]
Description=Nexus staging delivery (local socket)
[Socket]
ListenStream=/run/nexus-staging.sock
SocketUser=nexus-ci
SocketMode=0600
MaxConnections=2
Accept=yes
[Install]
WantedBy=sockets.target
"""

SERVICE = """[Unit]
Description=Verify and activate Nexus staging application packages
After=docker.service
[Service]
Type=exec
ExecStart=/usr/bin/python3 -I -B -S /usr/local/lib/nexus-staging
ExecStopPost=/usr/bin/python3 -I -B -S /usr/local/lib/nexus-staging recover
StandardInput=socket
StandardOutput=socket
StandardError=journal
UMask=0077
NoNewPrivileges=true
PrivateTmp=true
ProtectHome=true
ProtectSystem=strict
ReadWritePaths=/opt/nexus/releases /opt/nexus/state /opt/nexus/config
RuntimeMaxSec=2400
"""

INSTALL = '''
import ipaddress
from pathlib import Path
require(ROOT.joinpath(".owner").read_text() == "nexus-cloud-B")
require(ROOT.joinpath("state/first-release").is_file())
require(run("systemctl", "is-active", "docker").strip() == b"active")
require(Path("/usr/bin/nc").is_file())
name = "nexus-ci"
home = ROOT / "accounts" / name
if not home.exists():
    require(subprocess.run(["id", name], capture_output=True).returncode == 1)
directory(home, 0o755)
directory(home / ".ssh", 0o755)
restricted_account(name, home)
lib = Path("/usr/local/lib/nexus-staging")
directory(lib)
previous = {'staging.py': '1db355f414c4b8925406db7cc13ce4f399e45051702bc5b115f379d280ea23e4', 'cloud_receive.py': '31478c8b45cc8c93633dd77137def9527f25e5029eebb185b7cca3d30b93f01a'}
for filename, data in files.items():
    path = lib / filename
    if filename in previous and path.exists() and path.read_bytes() != data.encode():
        old = path.read_bytes()
        require(hashlib.sha256(old).hexdigest() == previous[filename])
        fixed(path, old)
        staged = path.with_suffix(".new")
        fixed(staged, data.encode())
        staged.replace(path)
    fixed(path, data.encode())
fixed(Path("/usr/local/bin/nexus-staging-gate"), gate.encode(), 0o755)
fixed(ROOT / "certificates/staging.pub", signing.encode())
fixed(ROOT / "config/staging-images.json", images.encode())
fixed(Path("/etc/systemd/system/nexus-staging@.service"), service.encode(), 0o644)
fixed(Path("/etc/systemd/system/nexus-staging.socket"), unit.encode(), 0o644)
require(re.fullmatch(r"ssh-ed25519 [a-zA-Z0-9+/]{68}", key) is not None)
grant_line = 'restrict,command="/usr/local/bin/nexus-staging-gate" ' + key + chr(10)
source = str(ipaddress.IPv4Address(sys.argv[1])) + "/32"
nets = Path("/etc/nexus-staging-sources")
values = sorted(set(prefixes + [source]))
require(all(ipaddress.ip_network(s).prefixlen > 0 for s in values))
fixed(nets, (chr(10).join(values) + chr(10)).encode(), 0o644)
run("systemctl", "daemon-reload")
run("systemctl", "enable", "--now", "nexus-staging.socket")
run("systemctl", "is-active", "nexus-staging.socket")
fixed(home / ".ssh/authorized_keys", grant_line.encode(), 0o644)
print("receiver=ready")
'''


# B runs the pinned receiver from 283f216b. Upgrade the two changed modules only.
UPGRADE = """
import fcntl
lib = Path("/usr/local/lib/nexus-staging")
require(ROOT.joinpath(".owner").read_text() == "nexus-cloud-B")
require(lib.is_dir() and not lib.is_symlink() and lib.stat().st_uid == 0 and lib.stat().st_mode & 0o777 == 0o700)
previous = {
    "cloud_apps.py": "a0fa186defff52fb309356a18c4ad0f9fad7741f8d44aacdb0ab6a9f18a830c4",
    "staging.py": "ec96ee2592cc35be096105328f34ee59d46a5cf34ab5e150eccd749715bbe7f7",
}
with (ROOT / "state/deployment.lock").open("a") as lock, (ROOT / "releases/.receive-lock").open("a") as upload:
    for handle in (lock, upload):
        fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
    require(not any((ROOT / "state" / name).exists() for name in ("staging-pending", "staging-migration")))
    require(run("systemctl", "is-active", "nexus-staging.socket").strip() == b"active")
    changes = {}
    for name, content in files.items():
        path = lib / name
        require(path.is_file() and not path.is_symlink())
        old = path.read_bytes()
        fixed(path, old)
        if old != content.encode():
            require(hashlib.sha256(old).hexdigest() == previous.get(name))
            compile(content, name, "exec")
            changes[name] = old
    # Install the backward-compatible helper first. A process that has already
    # imported the old receiver must not observe a new receiver with old helpers.
    for name in previous:
        if name in changes:
            path = lib / name
            target = path.with_suffix(".new")
            fixed(target, files[name].encode())
            target.replace(path)
    for name, content in files.items():
        fixed(lib / name, content.encode())
print("receiver=ready")
"""


def actions_sources() -> list[str]:
    with urllib.request.urlopen("https://api.github.com/meta", timeout=30) as response:
        nets = [ipaddress.ip_network(value) for value in json.load(response)["actions"]]
    v4 = [n for n in nets if isinstance(n, ipaddress.IPv4Network)]
    if not v4 or any(n.prefixlen == 0 for n in v4):
        raise InventoryError("GitHub Actions 出口清单无效")
    return [str(n) for n in ipaddress.collapse_addresses(v4)]


def install(*, upgrade: bool = False) -> None:
    os.umask(0o077)
    targets, keys = locations()
    files = {name + ".py": (HERE / (name + ".py")).read_text() for name in
             ("staging_pull", "staging", "cloud_host", "cloud_data", "cloud_apps", "cloud_config", "cloud_receive")}
    files["__main__.py"] = 'import runpy\nrunpy.run_module("staging", run_name="__main__")\n'
    if upgrade:
        values = dict(files=files)
    else:
        private = keys / "staging-sign.pem"
        if not private.exists() and not private.is_symlink():
            subprocess.run(["openssl", "genpkey", "-algorithm", "ED25519", "-out", private], check=True)
        if private.is_symlink() or private.stat().st_mode & 0o077:
            raise InventoryError("签名密钥权限无效")
        values = dict(files=files, key=public_key(keys / "B-staging"), prefixes=actions_sources(),
                      gate=(HERE / "staging_gate.py").read_text(), service=SERVICE, unit=SOCKET,
                      images=(HERE / "inventory/cloud-images.json").read_text(),
                      signing=subprocess.check_output(["openssl", "pkey", "-in", private, "-pubout"]).decode())
    body = base64.b64encode(json.dumps(values).encode()).decode()
    script = ('set -eu\nsudo -nk python3 -I -S - "${SSH_CONNECTION%% *}" <<\'STAGING\'\n'
              + files["cloud_host.py"] + '\nos.umask(0o077)\n'
              + f'globals().update(json.loads(base64.b64decode("{body}")))\n' + (UPGRADE if upgrade else INSTALL) + '\nSTAGING\n')
    result = pinned_ssh(targets["B"], targets["A"]["private"], script, 120)
    if result.returncode or "receiver=ready" not in result.stdout.splitlines():
        raise InventoryError("部署接收端安装失败")
    print("receiver=ready")


if __name__ == "__main__":
    if sys.argv[1:] not in ([], ["--upgrade"]):
        sys.exit("usage: staging_setup.py [--upgrade]")
    install(upgrade=sys.argv[1:] == ["--upgrade"])
