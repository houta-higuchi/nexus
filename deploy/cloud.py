"""Run approved Cloud Dev stages using the installation identity, never CI credentials."""
from __future__ import annotations

import base64
import json
import hashlib
import os
import re
import subprocess
from pathlib import Path
from typing import Any

from preflight import access_table, pinned_ssh
from projects import InventoryError

HERE = Path(__file__).resolve().parent


def locations() -> tuple[dict[str, Any], Path]:
    base = Path(os.getenv("NEXUS_ACCESS_ROOT", str(HERE.parent))).resolve()
    targets = access_table(base / "docs/platform/cicd/ssh-access.local.md", base)
    keys = base / "pems/cloud-dev"
    keys.mkdir(exist_ok=True, mode=0o700)
    if keys.is_symlink() or keys.stat().st_mode & 0o077:
        raise InventoryError("运维密钥目录权限错误")
    return targets, keys


def public_key(path: Path) -> str:
    if not path.exists() and not path.is_symlink() and not path.with_suffix(".pub").exists():
        subprocess.run(["ssh-keygen", "-q", "-t", "ed25519", "-f", str(path), "-N", "", "-C", "cloud-dev"],
                       check=True, capture_output=True)
    if path.is_symlink() or not path.is_file() or path.stat().st_mode & 0o077:
        raise InventoryError("运维密钥无效")
    value = subprocess.check_output(["ssh-keygen", "-y", "-f", str(path)], stderr=subprocess.DEVNULL)
    return " ".join(value.decode().split()[:2])


def remote(targets: dict[str, Any], node: str, request: dict[str, Any]) -> str:
    if node not in ("A", "B"):
        raise InventoryError("目标未登记")
    modules = ("cloud_host", "cloud_data", "cloud_config", "cloud_receive", "cloud_monitor", "cloud_apps")
    code = "import base64,json,sys,types\n"
    for name in modules:
        source = (HERE / (name + ".py")).read_text()
        code += (f"module = sys.modules['{name}'] = types.ModuleType('{name}')\n"
                 f"exec(compile({source!r}, '{name}', 'exec'), module.__dict__)\n")
    body = base64.b64encode(json.dumps(request).encode()).decode()
    script = f"""set -eu
sudo -nk python3 -I -S - {node} "$1" "$2" "${{SSH_CONNECTION%% *}}" <<'CLOUD'
{code}
sys.modules['cloud_host'].main(json.loads(base64.b64decode('{body}')))
CLOUD
"""
    peer = targets["B" if node == "A" else "A"]["private"]
    result = pinned_ssh(targets[node], peer, script, 600)
    if result.returncode or "result=ok" not in result.stdout.splitlines():
        stages = {"release", "credentials", "migrate-iam", "migrate-file", "start", "sso", "file", "iam",
                  "namespace", "collector", "storage", "readiness", "nacos", "private", "assets",
                  "verify", "import", "signature", "redis", "compose", "roles"}
        completed = [s[6:] for s in result.stdout.splitlines() if s.startswith("stage=") and s[6:] in stages]
        stage = completed[-1] if completed else "connect"
        raise InventoryError(f"{node} {stage} 执行失败，已停止后续操作")
    return result.stdout


def migrations(source: str) -> dict[str, list[str]]:
    if not re.fullmatch("[a-f0-9]{40}", source):
        raise InventoryError("需要完整的发布提交")
    result = {}
    for app in ("iam", "file"):
        listing = subprocess.check_output(["git", "ls-tree", "-r", "--name-only", source, "--",
                                           f"aspnet-core/modules/{app}/src"], cwd=HERE.parent, text=True)
        ids = sorted(re.findall(r"/Migrations/([0-9]{14}_[a-zA-Z0-9_]+)[.]cs$", listing, re.MULTILINE))
        if not ids or len(set(ids)) != len(ids):
            raise InventoryError("迁移清单无效")
        result[app] = ids
    return result


def execute(action: str) -> dict[str, Any]:
    if action == "images":
        targets, _ = locations()
        images = json.loads((HERE / "inventory/cloud-images.json").read_text())
        for node in "AB":
            remote(targets, node, {"action": action, "images": images})
        return {"ok": True, "action": action}
    if action == "site":
        targets, keys = locations()
        remote(targets, "B", {"action": action, "public": public_key(keys / "B-site"),
                              "ops": public_key(keys / "B-ops")})
        return {"ok": True, "action": action}
    if action in ("launch", "verify"):
        targets, keys = locations()
        images = json.loads((HERE / "inventory/cloud-images.json").read_text())
        source = os.getenv("NEXUS_SOURCE", "")
        result = remote(targets, "B", {"action": action, "images": images, "source": source,
                                       "migrations": migrations(source)})
        if action == "verify":
            return {"ok": True, "action": action, "source": source}
        [ca] = [s[3:] for s in result.splitlines() if s.startswith("ca=")]
        path = keys / "private-ca.crt"
        if not path.exists():
            path.write_bytes(base64.b64decode(ca, validate=True))
        if path.read_bytes() != base64.b64decode(ca, validate=True):
            raise InventoryError("受信 CA 发生变化")
        return {"ok": True, "action": action}
    if action == "monitor":
        from cloud_monitor import ASSETS
        import urllib.request
        targets, _ = locations()
        images = json.loads((HERE / "inventory/cloud-images.json").read_text())
        folder = HERE.parent / "aspnet-core/observability"
        assets = {file: (folder / file).read_text() for file in (*ASSETS, "compose.yaml", "ingestion.yaml")}
        if "NEXUS_HISTOGRAM" in os.environ:
            archive = Path(os.environ["NEXUS_HISTOGRAM"]).read_bytes()
        else:
            with urllib.request.urlopen("https://github.com/SigNoz/signoz/releases/download/"
                                        "histogram-quantile%2Fv0.0.1/histogram-quantile_linux_amd64.tar.gz",
                                        timeout=60) as response:
                archive = response.read(1_000_000)
        remote(targets, "A", {"action": action, "images": images, "assets": assets,
                              "histogram": base64.b64encode(archive).decode()})
        return {"ok": True, "action": action}
    if action == "configuration":
        targets, _ = locations()
        images = json.loads((HERE / "inventory/cloud-images.json").read_text())
        result = remote(targets, "A", {"action": action, "images": images})
        [encoded] = [s[9:] for s in result.splitlines() if s.startswith("transfer=")]
        remote(targets, "B", {"action": "readers", "users": json.loads(base64.b64decode(encoded, validate=True))})
        return {"ok": True, "action": action}
    if action == "database":
        targets, _ = locations()
        images = json.loads((HERE / "inventory/cloud-images.json").read_text())
        def transfer(node: str, job: dict[str, Any]) -> dict[str, str]:
            result = remote(targets, node, job)
            [line] = [s[9:] for s in result.splitlines() if s.startswith("transfer=")]
            return json.loads(base64.b64decode(line, validate=True))
        public_keys = transfer("B", {"action": "prepare"})
        bundle = transfer("A", {"action": action, "images": images, "keys": public_keys})
        digest = hashlib.sha256(base64.b64decode(bundle["hostkey"].split()[1], validate=True)).digest()
        if "SHA256:" + base64.b64encode(digest).decode().rstrip("=") != targets["A"]["fingerprint"]:
            raise InventoryError("私网 SSH 主机指纹错误")
        remote(targets, "B", {"action": "check", "images": images, "bundle": bundle})
        return {"ok": True, "nodes": ["A", "B"], "action": action}
    if action != "access":
        raise InventoryError("未知云端操作")
    targets, keys = locations()
    for node in "AB":
        public = {role: public_key(keys / (node + "-" + role)) for role in ("deploy", "ops")}
        remote(targets, node, {"action": action, "keys": public, "command": (HERE / "scripts/restricted.py").read_text()})
        for role in public:
            target = dict(targets[node], user="nexus-" + role, key=str(keys / (node + "-" + role)))
            peer = targets["B" if node == "A" else "A"]["private"]
            ok = pinned_ssh(target, peer, "", 20, operation="status")
            if ok.returncode or json.loads(ok.stdout) != {"docker": "active", "role": target["user"]}:
                raise InventoryError(f"{node} {role} 身份核对失败")
            reject = pinned_ssh(target, peer, "", 20, operation="id")
            if reject.returncode != 64:
                raise InventoryError(f"{node} {role} 白名单核对失败")
    return {"ok": True, "nodes": ["A", "B"], "action": action}
