"""Content-addressed staging. Never updates the active release."""
import hashlib
import json
import os
import re
import shutil
import subprocess
import tarfile
import tempfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Optional

from impact import COMPONENTS
from inventory.projects import IMAGES, SITES
from projects import InventoryError
from topology import unique_fields


def digest(path: Path) -> str:
    checksum = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            checksum.update(block)
    return "sha256:" + checksum.hexdigest()


def credential_file(path: Path) -> bool:
    return path.name.lower().startswith(".env") or path.suffix.lower() in (".pem", ".key", ".pfx", ".p12")


def archive_site(dist: Path, output: Path) -> None:
    if dist.is_symlink() or not (dist / "index.html").is_file():
        raise InventoryError("静态制品缺少入口")
    with tarfile.open(output, "x") as archive:
        for path in sorted(dist.rglob("*")):
            if path.is_symlink() or not (path.is_dir() or path.is_file()):
                raise InventoryError("静态目录包含链接或特殊文件")
            if path.is_dir():
                continue
            name = path.relative_to(dist).as_posix()
            if credential_file(path):
                raise InventoryError("静态目录含凭据文件")
            info = tarfile.TarInfo(name)
            info.size = path.stat().st_size
            with path.open("rb") as content:
                archive.addfile(info, content)


def unpack_site(archive: Path, destination: Path) -> None:
    if destination.is_symlink() or destination.exists():
        raise InventoryError("必须使用全新暂存目录")
    with tempfile.TemporaryDirectory(dir=destination.parent) as temp, tarfile.open(archive, "r:") as source:
        folder = Path(temp)
        for item in source:
            parts = item.name.split("/")
            if (not item.isfile() or item.issparse() or "\\" in item.name or
                    any(part in ("", ".", "..") for part in parts)):
                raise InventoryError("非法归档路径或类型")
            target = folder.joinpath(*parts)
            stream = source.extractfile(item)
            if stream is None or target.exists() or credential_file(target):
                raise InventoryError("归档条目无效")
            target.parent.mkdir(parents=True, exist_ok=True)
            with stream, target.open("xb") as out:
                shutil.copyfileobj(stream, out)
        if not (folder / "index.html").is_file():
            raise InventoryError("静态制品不完整")
        folder.rename(destination)


def manifest(source: str, release: str, previous: Optional[str], components: dict[str, Any],
             report: dict[str, Any], metadata: dict[str, Any]) -> dict[str, Any]:
    if not re.fullmatch("[a-f0-9]{40}", source) or report.get("ok") is not True or report.get("source") != source:
        raise InventoryError("验证未通过或来源不一致")
    value = {"source": source, "releaseId": release, "previous": previous, "components": components,
             "createdAt": datetime.now(timezone.utc).isoformat()}
    if value.keys() & metadata.keys():
        raise InventoryError("清单字段冲突")
    value.update(metadata)
    check_manifest(value)
    return value


def check_manifest(value: dict[str, Any], *, legacy: bool = False) -> None:
    def identifier(name: Any) -> bool:
        return isinstance(name, str) and bool(re.fullmatch("[A-Za-z0-9_.-]{1,96}", name)) and name not in (".", "..")

    def checksum(name: Any) -> bool:
        return isinstance(name, str) and bool(re.fullmatch("sha256:[a-f0-9]{64}", name))

    if set(value) != {"source", "releaseId", "previous", "components", "createdAt",
                       "config", "inventory", "keyRefs", "migrations", "compatibility"}:
        raise InventoryError("清单字段不完整")
    components = value["components"]
    if (not re.fullmatch("[a-f0-9]{40}", value["source"]) or not identifier(value["releaseId"])
            or set(components) != COMPONENTS or not checksum(value["inventory"])
            or (value["previous"] is not None and not identifier(value["previous"]))
            or datetime.fromisoformat(value["createdAt"]).tzinfo != timezone.utc):
        raise InventoryError("清单标识或拓扑摘要无效")
    documents = {s + ".json" for services in IMAGES.values() for s in services if s != "db-migrator"}
    config = value["config"]
    if not isinstance(config, dict) or config.keys() != documents or not all(map(checksum, config.values())):
        raise InventoryError("缺少启动快照摘要")
    migrations = value["migrations"]
    if (not isinstance(migrations, dict) or set(migrations) != {"iam", "file"} or any(
            not isinstance(pair, dict) or set(pair) != {"from", "to"} or not all(map(identifier, pair.values()))
            for pair in migrations.values())):
        raise InventoryError("缺少双库起止版本")
    compatibility = value["compatibility"]
    # Older signed manifests remain readable. New manifests never include this field.
    if legacy and isinstance(compatibility, dict) and "recoveryPoint" in compatibility:
        compatibility = compatibility.copy()
        if not identifier(compatibility.pop("recoveryPoint")):
            raise InventoryError("历史清单标识无效")
    if (not isinstance(compatibility, dict) or set(compatibility) != {"evidence", "together"}
            or not checksum(compatibility["evidence"])
            or not isinstance(compatibility["together"], list) or set(compatibility["together"]) - COMPONENTS):
        raise InventoryError("缺少兼容证据或成组更新要求")
    for descriptor in components.values():
        if (set(descriptor) != {"source", "digest", "size", "build", "platform"}
                or not re.fullmatch("sha256:[a-f0-9]{64}", descriptor["digest"])
                or not re.fullmatch("[a-f0-9]{40}", descriptor["source"])
                or type(descriptor["size"]) is not int or descriptor["size"] <= 0
                or descriptor["platform"] not in ("linux/amd64", "linux/arm64")
                or not re.fullmatch("[A-Za-z0-9_-]{1,96}", descriptor["build"])):
            raise InventoryError("组件描述符错误")
    if not isinstance(value["keyRefs"], list) or not value["keyRefs"] or not all(re.fullmatch("cloud-dev/[a-z0-9-]+/v[0-9]+", ref)
                                         for ref in value["keyRefs"]):
        raise InventoryError("缺少密钥版本引用")


def sign(value: dict[str, Any], key: Path, folder: Path) -> None:
    check_manifest(value)
    path = folder / "manifest.json"
    with path.open("x", encoding="utf-8") as out:
        json.dump(value, out, sort_keys=True, separators=(",", ":"), allow_nan=False)
    subprocess.run(["openssl", "pkeyutl", "-sign", "-rawin", "-inkey", key, "-in", path,
                    "-out", folder / "manifest.sig"], stdin=subprocess.DEVNULL, check=True)


def stage_image(source: Path, cached: Path, scratch: Path, sha: str, size: int, platform: str) -> None:
    from pack import inspect_layout

    def verify(layout: Path) -> None:
        if (inspect_layout(layout, platform) != sha or
                (layout / "blobs/sha256" / sha[7:]).stat().st_size != size):
            raise InventoryError("OCI 清单与签名描述符不一致")

    if cached.exists():
        verify(cached)
        return
    if source.is_symlink() or not source.is_dir():
        raise InventoryError("缺失 OCI 布局")
    staged = scratch / sha[7:]
    for item in source.rglob("*"):
        name = item.relative_to(source).as_posix()
        if item.is_symlink():
            raise InventoryError("OCI 暂存禁止链接")
        if item.is_dir() and name in ("blobs", "blobs/sha256"):
            continue
        if not item.is_file() or not re.fullmatch(r"index[.]json|oci-layout|blobs/sha256/[a-f0-9]{64}", name):
            raise InventoryError("非法 OCI 路径")
        dest = staged / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(item, dest)
    verify(staged)
    staged.rename(cached)


def stage(incoming: Path, public: Path, dest: Path, platform: str) -> dict[str, Any]:
    dest.mkdir(parents=True, exist_ok=True)
    if dest.is_symlink() or incoming.is_symlink():
        raise InventoryError("非法暂存路径")
    with tempfile.TemporaryDirectory(dir=dest) as temp:
        folder = Path(temp)
        for filename in ("manifest.json", "manifest.sig"):
            item = incoming / filename
            if not item.is_file() or item.is_symlink() or item.stat().st_size > 1024 * 1024:
                raise InventoryError("清单或签名无效")
            shutil.copyfile(item, folder / filename)
        path = folder / "manifest.json"
        check = subprocess.run(["openssl", "pkeyutl", "-verify", "-rawin", "-pubin", "-inkey", public,
                                "-in", path, "-sigfile", folder / "manifest.sig"], capture_output=True)
        if check.returncode:
            raise InventoryError("清单验签失败")
        value = json.loads(path.read_bytes(), object_pairs_hook=unique_fields)
        check_manifest(value, legacy=True)
        for component, descriptor in value["components"].items():
            sha = descriptor["digest"]
            if descriptor["platform"] != platform or not re.fullmatch("sha256:[a-f0-9]{64}", sha):
                raise InventoryError("制品平台或摘要格式不符")
            name = sha[7:]
            cached = dest / name
            if cached.is_symlink():
                raise InventoryError("暂存区禁止链接")
            source = incoming / name
            if component not in SITES:
                stage_image(source, cached, folder, sha, descriptor["size"], platform)
                continue
            if cached.is_file() and cached.stat().st_size == descriptor["size"] and digest(cached) == sha:
                continue
            if not source.is_file() or source.is_symlink() or source.stat().st_size != descriptor["size"]:
                raise InventoryError("制品缺失或长度不符")
            staged = folder / name
            shutil.copyfile(source, staged)
            if digest(staged) != sha:
                raise InventoryError("制品校验失败")
            with tempfile.TemporaryDirectory(dir=folder) as check_dir:
                unpack_site(staged, Path(check_dir) / "site")
            os.replace(staged, cached)
        return value


def collectable(history: list[dict[str, Any]], protected: set[str]) -> set[str]:
    keep = protected | {v["id"] for v in [r for r in history if r["success"]][-5:]}
    referenced = {d for r in history if r["id"] in keep for d in r["digests"]}
    return {d for r in history for d in r["digests"]} - referenced
