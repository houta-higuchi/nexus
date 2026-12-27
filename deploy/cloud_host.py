"""Fixed operations sent over the pinned installation channel."""
from __future__ import annotations

import base64
import hashlib
import ipaddress
import json
import os
import pwd
import re
import subprocess
import sys
from pathlib import Path
from typing import Any

ROOT = Path("/opt/nexus")


def run(*args: str, data: bytes = b"") -> bytes:
    result = subprocess.run(args, input=data, capture_output=True, timeout=360)
    if result.returncode:
        # Arguments and standard streams can contain host-specific data.
        raise subprocess.CalledProcessError(result.returncode, args[0])
    return result.stdout


def require(condition: bool) -> None:
    if not condition:
        raise ValueError("unmanaged or incompatible state")


def grant(role: str, source: str, public: str) -> str:
    require(role in ("deploy", "ops"))
    require(str(ipaddress.IPv4Address(source)) == source)
    require(re.fullmatch(r"ssh-ed25519 [A-Za-z0-9+/]{68}", public) is not None)
    return f'restrict,from="{source}",command="/usr/local/bin/nexus-{role}" {public}\n'


def directory(path: Path, mode: int = 0o700) -> None:
    if not path.exists():
        path.mkdir(mode=mode)
        path.chmod(mode)
    require(not path.is_symlink() and path.is_dir() and path.stat().st_uid == os.geteuid()
            and path.stat().st_mode & 0o777 == mode)


def fixed(path: Path, content: bytes, mode: int = 0o600) -> None:
    if not path.exists():
        with path.open("xb") as out:
            out.write(content)
        path.chmod(mode)
    require(not path.is_symlink() and path.stat().st_uid == os.geteuid() and path.stat().st_mode & 0o777 == mode
            and path.read_bytes() == content)


def site_grant(source: str, key: str) -> str:
    return grant("ops", source, key).replace("/usr/local/bin/nexus-ops", "/usr/bin/nc -N 127.0.0.1 18443")


def restricted_account(name: str, home: Path) -> None:
    try:
        user = pwd.getpwnam(name)
    except KeyError:
        run("useradd", "--system", "--no-create-home", "--user-group", "--home-dir", str(home),
            "--shell", "/bin/sh", name)
        user = pwd.getpwnam(name)
    require(user.pw_dir == str(home) and user.pw_shell == "/bin/sh" and user.pw_uid != 0
            and run("id", "-Gn", name).decode().strip() == name)


def install_command(path: Path, content: bytes) -> None:
    # Upgrade only the exact previously managed version of the forced command.
    if path.exists() and not path.is_symlink() and path.read_bytes() != content:
        previous = path.read_bytes()
        require(hashlib.sha256(previous).hexdigest() == "25119fdc66bb53f8aebd18d8ad1d8f9ce6a343df2b9e76d6452f9dac68cd454c")
        fixed(path, previous, 0o755)
        staged = path.with_suffix(".new")
        fixed(staged, content, 0o755)
        staged.replace(path)
    fixed(path, content, 0o755)


def setup(node: str, source: str, keys: dict[str, str], command: str) -> None:
    for role, key in keys.items():
        grant(role, source, key)
    if not ROOT.exists():
        for role in keys:
            require(subprocess.run(["id", "nexus-" + role], capture_output=True).returncode == 1)
        directory(ROOT, 0o755)
        fixed(ROOT / ".owner", ("nexus-cloud-" + node).encode())
    directory(ROOT, 0o755)
    require((ROOT / ".owner").read_text() == "nexus-cloud-" + node)
    for name in ("config", "secrets", "certificates", "state", "data", "data-protection", "releases"):
        directory(ROOT / name)
    directory(ROOT / "accounts", 0o755)
    for role, key in keys.items():
        name = "nexus-" + role
        home = ROOT / "accounts" / name
        directory(home, 0o755)
        directory(home / ".ssh", 0o755)
        install_command(Path("/usr/local/bin") / name, command.encode())
        restricted_account(name, home)
        file = home / ".ssh/authorized_keys"
        desired = grant(role, source, key)
        if node == "B" and role == "ops" and file.exists():
            existing = file.read_text().splitlines(keepends=True)
            if len(existing) == 2:
                expected = site_grant(source, "ssh-ed25519 " + existing[1].split()[-1])
                desired += expected
        fixed(file, desired.encode(), 0o644)


def main(request: dict[str, Any]) -> None:
    require(os.geteuid() == 0)
    os.umask(0o077)
    node, peer, local, source = sys.argv[1:5]
    require(node in ("A", "B") and peer != local)
    for address in (peer, local):
        require(ipaddress.IPv4Address(address).is_private)
    require(" src " + local + " " in run("ip", "-4", "route", "get", peer).decode())
    run("ping", "-c1", "-W2", "-I", local, peer)
    run("systemctl", "is-active", "docker")
    require(os.statvfs("/opt").f_bavail * os.statvfs("/opt").f_frsize > 10 * 1024 ** 3)
    if request["action"] != "access":
        require((ROOT / ".owner").read_text() == "nexus-cloud-" + node)
    if request["action"] == "images":
        images = request["images"]
        for name in (images if node == "A" else ("postgres", "redis", "nginx")):
            ref = images[name]
            require(re.fullmatch(r"mirror[.]ccs[.]tencentyun[.]com/[a-z0-9-]+/[a-z0-9-]+@sha256:[0-9a-f]{64}", ref) is not None)
            run("docker", "pull", ref)
            require(run("docker", "image", "inspect", "-f", "{{.Os}}/{{.Architecture}}", ref).strip() == b"linux/amd64")
    elif request["action"] == "site" and node == "B":
        file = ROOT / "accounts/nexus-ops/.ssh/authorized_keys"
        original = grant("ops", source, request["ops"])
        expected = original + site_grant(source, request["public"])
        if file.read_text() != expected:
            require(file.read_text() == original and not file.is_symlink() and request["public"] != request["ops"])
            staged = file.with_suffix(".new")
            fixed(staged, expected.encode(), 0o644)
            staged.replace(file)
    elif request["action"] in ("launch", "verify") and node == "B":
        from cloud_apps import launch
        launch(request)
    elif request["action"] == "monitor" and node == "A":
        from cloud_monitor import monitoring
        monitoring(request)
    elif request["action"] == "receive" and node == "B":
        from cloud_receive import receive
        receive(request)
    elif request["action"] == "configuration" and node == "A":
        from cloud_config import nacos
        print("transfer=" + base64.b64encode(json.dumps(nacos(request["images"])).encode()).decode())
    elif request["action"] == "readers" and node == "B":
        from cloud_config import APPS
        for app in APPS:
            fixed(ROOT / ("secrets/nacos-" + app), request["users"][app].encode())
    elif request["action"] == "prepare" and node == "B":
        from cloud_data import prepare_link
        print("transfer=" + base64.b64encode(json.dumps(prepare_link()).encode()).decode())
    elif request["action"] == "check" and node == "B":
        from cloud_data import check_data, link
        link(peer, request["bundle"])
        check_data(request["images"], peer)
    elif request["action"] == "database" and node == "A":
        from cloud_data import allow_link
        from cloud_data import databases
        bundle = databases(request["images"], local, peer)
        bundle["hostkey"] = allow_link(peer, request["keys"])
        print("transfer=" + base64.b64encode(json.dumps(bundle).encode()).decode())
    elif request["action"] == "access":
        setup(node, source, request["keys"], request["command"])
    else:
        raise ValueError("unrecognized operation")
    print("result=ok")
