"""Verify the signed transport and the loaded image IDs before allowing deployment."""
import base64
import hashlib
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


def receive(request: dict[str, Any]) -> None:
    print("stage=signature", flush=True)
    key = ROOT / "certificates/release-signing.pub"
    fixed(key, request["public"].encode())
    folder = ROOT / "releases"
    source = request["source"]
    require(re.fullmatch("[a-f0-9]{40}", source) is not None)
    archive = folder / "candidate.tar.gz"
    with archive.open("rb") as f:
        checksum = hashlib.sha256()
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            checksum.update(chunk)
        sha = checksum.hexdigest()
    require("sha256:" + sha == request["sha"])
    with tempfile.TemporaryDirectory(dir=folder) as work:
        signature = Path(work) / "signature"
        fixed(signature, base64.b64decode(request["signature"], validate=True))
        message = Path(work) / "message"
        fixed(message, request["sha"].encode())
        run("openssl", "pkeyutl", "-verify", "-pubin", "-inkey", str(key), "-rawin",
            "-in", str(message), "-sigfile", str(signature))
        print("stage=verify", flush=True)
        with tarfile.open(archive, "r:gz") as tar:
            for entry in tar:
                require(entry.isfile() and re.fullmatch(r"[a-f0-9]{64}|(manifest|release)[.]json|(sso|iam-admin|file-admin)[.]tar", entry.name) is not None)
                if entry.name.endswith(".tar") or entry.name == "release.json":
                    tar.extract(entry, work, filter="data")
        release = json.loads((Path(work) / "release.json").read_bytes())
        require(release["source"] == source and len(release["configs"]) == 6)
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
        final = folder / source
        if final.exists():
            require((final / "message").read_text() == request["sha"])
        else:
            Path(work).rename(final)
