"""Verify the signed transport and the loaded image IDs before allowing deployment."""
import base64
import fcntl
import hashlib
import os
import json
import re
import tarfile
import tempfile
from pathlib import Path
from typing import Any

from cloud_host import ROOT, fixed, require, run


def verified_images(release: dict[str, Any]) -> dict[str, str]:
    result = {}
    for name, expected in release["configs"].items():
        tag = "nexus/" + name.lower() + ":" + release["source"]
        image = json.loads(run("docker", "image", "inspect", tag))[0]
        identifier = image["Id"]
        if identifier != expected:
            # With the containerd image store the Docker image ID is the distribution manifest.
            require(image["Descriptor"]["digest"] == identifier)
            manifest = run("ctr", "-n", "moby", "content", "get", identifier)
            require("sha256:" + hashlib.sha256(manifest).hexdigest() == identifier)
            require(json.loads(manifest)["config"]["digest"] == expected)
            config = run("ctr", "-n", "moby", "content", "get", expected)
            require("sha256:" + hashlib.sha256(config).hexdigest() == expected)
            require(json.loads(config)["rootfs"]["diff_ids"] == image["RootFS"]["Layers"])
        require(image["Os"] == "linux" and image["Architecture"] == "amd64")
        result[name] = tag
    return result


def checksum(path: Path) -> str:
    result = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            result.update(chunk)
    return "sha256:" + result.hexdigest()


def verify_staged(release: Path, *, staging: bool = False) -> dict[str, Any]:
    key = "staging.pub" if staging else "release-signing.pub"
    run("openssl", "pkeyutl", "-verify", "-pubin", "-inkey", str(ROOT / "certificates" / key),
        "-rawin", "-in", str(release / "message"), "-sigfile", str(release / "signature"))
    archive = release / "candidate.tar.gz"
    if not staging and not archive.exists():  # First installation predates the per-release hard link.
        archive = release.parent / archive.name
    require(not archive.is_symlink() and checksum(archive) == (release / "message").read_text())
    with tarfile.open(archive, "r:gz") as tar:
        data = tar.extractfile("release.json")
        if data is None or data.read() != (release / "release.json").read_bytes():
            raise ValueError("release metadata mismatch")
    info: dict[str, Any] = json.loads((release / "release.json").read_bytes())
    require(info["source"] == release.name and len(info["configs"]) == 6)
    for site in ("sso", "iam-admin", "file-admin"):
        bundle = release / (site + ".tar")
        require(checksum(bundle) == info["components"][site])
        root = release / site
        require(root.is_dir() and not root.is_symlink())
        expected = set()
        with tarfile.open(bundle, "r:") as assets:
            for entry in assets:
                item = root / entry.name
                require(entry.isfile() and not entry.name.startswith("/") and ".." not in Path(entry.name).parts)
                stream = assets.extractfile(entry)
                if stream is None or stream.read() != item.read_bytes():
                    raise ValueError("site content mismatch")
                expected.add(item)
        require(all(not p.is_symlink() and (p.is_dir() or p in expected) for p in root.rglob("*")))
    return info


def validate_manifest(rows: list[dict[str, Any]], release: dict[str, Any], blobs: set[str]) -> None:
    from cloud_apps import PROJECT
    configs = release["configs"]
    require(set(configs) == set(PROJECT.values()) | {"Nexus.DbMigrator"})
    expected = {"nexus/" + name.lower() + ":" + release["source"]: digest
                for name, digest in configs.items()}
    require(len(rows) == len(expected))
    used = set()
    for row in rows:
        require(set(row) == {"Config", "RepoTags", "Layers"})
        [tag] = row["RepoTags"]
        require(tag in expected and expected.pop(tag) == "sha256:" + row["Config"])
        require(isinstance(row["Layers"], list) and bool(row["Layers"]))
        used.update([row["Config"], *row["Layers"]])
    require(not expected and used == blobs)


def receive(request: dict[str, Any]) -> None:
    with (ROOT / "releases/.receive-lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        import_candidate(request)


def import_candidate(request: dict[str, Any], *, staging: bool = False) -> None:
    print("stage=signature", flush=True)
    key = ROOT / "certificates" / ("staging.pub" if staging else "release-signing.pub")
    if not staging:
        fixed(key, request["public"].encode())
    folder = ROOT / "releases"
    source = request["source"]
    require(re.fullmatch("[a-f0-9]{40}", source) is not None)
    installed = ROOT / "state/first-release"
    if staging:
        require(installed.is_file() and installed.read_text() != source)
    else:
        require(not installed.exists() or installed.read_text() == source)
    final = folder / source
    if final.exists():
        require((final / "message").read_text() == request["sha"])
    archive = folder / ("staging.tar.gz" if staging else "candidate.tar.gz")
    require(not archive.is_symlink() and checksum(archive) == request["sha"])
    with tempfile.TemporaryDirectory(dir=folder) as work:
        os.link(archive, Path(work) / "candidate.tar.gz")
        signature = Path(work) / "signature"
        fixed(signature, base64.b64decode(request["signature"], validate=True))
        message = Path(work) / "message"
        fixed(message, request["sha"].encode())
        run("openssl", "pkeyutl", "-verify", "-pubin", "-inkey", str(key), "-rawin",
            "-in", str(message), "-sigfile", str(signature))
        print("stage=verify", flush=True)
        with tarfile.open(archive, "r:gz") as tar:
            seen: set[str] = set()
            for entry in tar:
                require(entry.name not in seen and not entry.issparse())
                seen.add(entry.name)
                require(entry.isfile() and re.fullmatch(r"[a-f0-9]{64}|(manifest|release)[.]json|(sso|iam-admin|file-admin)[.]tar", entry.name) is not None)
                if entry.name.endswith(".tar") or entry.name.endswith(".json"):
                    tar.extract(entry, work, filter="data")
        release = json.loads((Path(work) / "release.json").read_bytes())
        require(release["source"] == source and len(release["configs"]) == 6)
        validate_manifest(json.loads((Path(work) / "manifest.json").read_bytes()), release,
                          {name for name in seen if re.fullmatch("[a-f0-9]{64}", name)})
        for site in ("sso", "iam-admin", "file-admin"):
            path = Path(work) / (site + ".tar")
            require("sha256:" + hashlib.sha256(path.read_bytes()).hexdigest() == release["components"][site])
            target = Path(work) / site
            with tarfile.open(path, "r:") as assets:
                for entry in assets:
                    require(entry.isfile() and not entry.issparse() and not entry.name.startswith("/")
                            and ".." not in Path(entry.name).parts)
                    assets.extract(entry, target, filter="data")
            require((target / "index.html").is_file())
            for item in [target, *target.rglob("*")]:
                item.chmod(0o755 if item.is_dir() else 0o644)
        print("stage=import", flush=True)
        run("docker", "load", "-i", str(archive))
        verified_images(release)
        if not final.exists():
            Path(work).rename(final)
        elif not staging and not (final / archive.name).exists():
            os.link(archive, final / archive.name)
