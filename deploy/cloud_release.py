"""Local signed private candidate transport. No Git or registry writes."""
from __future__ import annotations

import base64
import sys
import io
import json
import re
import subprocess
import tarfile
from pathlib import Path
from typing import Any

from artifacts import digest
from cloud import HERE, locations, migrations, remote
from inventory.projects import IMAGES, SITES
from pack import inspect_layout
from preflight import pinned_ssh
from projects import InventoryError


def candidate(base: Path) -> Path:
    source = (base / "commit").read_text().strip()
    components = json.loads((base / "built.json").read_text())
    if not re.fullmatch("[a-f0-9]{40}", source) or set(components) != set(SITES) | set(IMAGES):
        raise InventoryError("缺少可发布的完整提交或制品")
    subprocess.run(["git", "merge-base", "--is-ancestor", source, "HEAD"], check=True)
    output = base / "delivery.tar.gz"
    if output.exists():
        if not (base / "delivery.sha256").is_file() or (base / "delivery.sha256").read_text() != digest(output):
            raise InventoryError("暂存包不完整")
        return output
    manifest = []
    configs = {}
    with tarfile.open(output, "x:gz", compresslevel=2) as out:
        def add_json(name: str, data: Any) -> None:
            raw = json.dumps(data, sort_keys=True).encode()
            info = tarfile.TarInfo(name)
            info.size = len(raw)
            out.addfile(info, io.BytesIO(raw))

        used = set()
        for name, sha in sorted(components.items()):
            if not re.fullmatch("sha256:[a-f0-9]{64}", sha):
                raise InventoryError("制品摘要格式错误")
            path = base / "bundle" / sha[7:]
            if name in SITES:
                if path.is_symlink() or digest(path) != sha:
                    raise InventoryError("站点归档摘要错误")
                out.add(path, name + ".tar")
                continue
            if inspect_layout(path, "linux/amd64") != sha:
                raise InventoryError("镜像清单摘要错误")
            layout = path / "blobs/sha256"
            image = json.loads((layout / sha[7:]).read_bytes())
            configs[name] = image["config"]["digest"]
            layers = [layer["digest"][7:] for layer in image["layers"]]
            config = configs[name][7:]
            manifest.append({"Config": config, "RepoTags": ["nexus/" + name.lower() + ":" + source], "Layers": layers})
            for item in [config, *layers]:
                if item not in used:
                    out.add(layout / item, item)
                    used.add(item)
        add_json("manifest.json", manifest)
        add_json("release.json", {"source": source, "components": components, "configs": configs,
                                  "migrations": migrations(source)})
    (base / "delivery.sha256").write_text(digest(output))
    return output


def send(base: Path, *, uploaded: bool = False) -> dict[str, Any]:
    targets, keys = locations()
    archive = candidate(base)
    key = keys / "release-signing.pem"
    if not key.exists() and not key.is_symlink():
        subprocess.run(["openssl", "genpkey", "-algorithm", "ED25519", "-out", key], check=True)
    if key.is_symlink() or key.stat().st_mode & 0o077:
        raise InventoryError("签名密钥权限错误")
    public = subprocess.check_output(["openssl", "pkey", "-in", key, "-pubout"])
    sha = digest(archive)
    signature = subprocess.check_output(["openssl", "pkeyutl", "-sign", "-rawin", "-inkey", key, "-in",
                                         base / "delivery.sha256"])
    job = {"action": "receive", "sha": sha, "public": public.decode(),
           "signature": base64.b64encode(signature).decode(), "source": (base / "commit").read_text().strip()}
    if not uploaded:
        print("upload", archive.stat().st_size, flush=True, file=sys.stderr)
        result = pinned_ssh(targets["B"], targets["A"]["private"], "", 1800, upload=archive)
        if result.returncode:
            raise InventoryError("上传未完成")
    remote(targets, "B", job)
    return {"ok": True, "digest": sha, "source": job["source"]}
