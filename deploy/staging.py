"""Root-owned socket service on B. Receives only signed Cloud Dev application releases."""
from __future__ import annotations

import base64
import fcntl
import hashlib
import json
import os
import re
import shutil
import sys
import tempfile
import urllib.request
from pathlib import Path
from typing import Any, BinaryIO

from cloud_apps import PROJECT, SITES, check_sites, pending, webroot
from cloud_data import CERTS, CONFIG, compose
from cloud_host import ROOT, require, run
from cloud_receive import import_candidate, verified_images, verify_staged

APPS = CONFIG / "apps.json"
ACTIVE = ROOT / "state/staging-active"
PREVIOUS = ROOT / "state/staging-pending"
FIRST = ROOT / "state/first-release"
RELEASES = ROOT / "releases"
MAX_SIZE = 1024 ** 3
SITES_DIR = {"iam-gateway": "iam-admin", "file-gateway": "file-admin", "auth-server": "sso"}


def parse_header(row: bytes) -> tuple[str, int, str, str]:
    match = re.fullmatch(rb"([a-f0-9]{40}) ([1-9][0-9]{0,9}) ([a-f0-9]{64}) ([A-Za-z0-9+/]{86}==)\n", row)
    if not match or int(match[2]) > MAX_SIZE:
        raise ValueError("invalid transfer")
    source, length, digest, signature = match.groups()
    require(len(base64.b64decode(signature, validate=True)) == 64)
    return source.decode(), int(length), "sha256:" + digest.decode(), signature.decode()


def proposed(old: bytes, release: Path, images: dict[str, str]) -> bytes:
    config = json.loads(old)
    services = config["services"]
    require(set(services) == set(PROJECT) | {"edge"})
    for name, project in PROJECT.items():
        service = services[name]
        service["image"] = images[project]
        if name in SITES_DIR:
            site = SITES_DIR[name]
            mounts = service["volumes"]
            [idx] = [i for i, mount in enumerate(mounts) if mount.endswith(":/www:ro")]
            require(re.fullmatch(r"/opt/nexus/releases/[a-f0-9]{40}/" + site + ":/www:ro", mounts[idx]) is not None)
            mounts[idx] = f"{release}/{site}:/www:ro"
    return json.dumps(config).encode()


def atomic(path: Path, value: bytes) -> None:
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as f:
        f.write(value)
        f.flush()
        os.fsync(f.fileno())
    os.replace(f.name, path)


def current() -> str:
    source = (ACTIVE if ACTIVE.exists() else FIRST).read_text()
    require(re.fullmatch("[a-f0-9]{40}", source) is not None)
    return source


def github(path: str) -> dict[str, Any]:
    req = urllib.request.Request("https://api.github.com/repos/houta-higuchi/nexus/" + path,
                                 headers={"Cache-Control": "no-cache", "User-Agent": "nexus-staging"})
    with urllib.request.urlopen(req, timeout=20) as response:
        return dict(json.load(response))


def docs_only(comparison: dict[str, Any]) -> bool:
    files = comparison["files"]
    return (comparison["status"] == "ahead" and 0 < len(files) < 300 and
            all(name.lower().endswith((".md", ".excalidraw")) for row in files
                for name in (row["filename"], row.get("previous_filename", row["filename"]))))


def confirm_revision(source: str) -> None:
    result = github("git/ref/heads/staging")
    require(result["ref"] == "refs/heads/staging" and result["object"]["type"] == "commit")
    head = result["object"]["sha"]
    require(re.fullmatch("[a-f0-9]{40}", head) is not None)
    if source != head:
        require(docs_only(github(f"compare/{source}...{head}")))


def check_running(source: str) -> None:
    check_sites(APPS)
    services = json.loads(APPS.read_bytes())["services"]
    for name, service in services.items():
        container = compose(APPS, "ps", "--status", "running", "-q", name).decode().strip()
        image = run("docker", "inspect", "--format", "{{.Image}}", container)
        require(image == run("docker", "image", "inspect", "--format", "{{.Id}}", service["image"]))
        if name in ("iam-api", "file-api"):
            address = run("docker", "inspect", "--format",
                          '{{(index .NetworkSettings.Networks "nexus-apps_backend").IPAddress}}', container)
            endpoint = "/api/iam/users" if name == "iam-api" else "/api/file/files"
            args = ["curl", "-qsS", "--max-time", "10", "--retry", "8", "--retry-delay", "2",
                    "--retry-connrefused", "--cacert", str(CERTS / "trust.pem"), "--resolve",
                    name + ":8443:" + address.decode().strip()]
            url = "https://" + name + ":8443"
            require(run(*args, "-o", "/dev/null", "-w", "%{http_code}", url + endpoint) == b"401")
            if name == "file-api":
                require(run(*args, url + "/health") == b"Healthy")
        if name in PROJECT:
            require(service["image"] == "nexus/" + PROJECT[name].lower() + ":" + source)
    for site, name in SITES.items():
        index = RELEASES / source / SITES_DIR[name] / "index.html"
        body = run("curl", "-qfsS", "--max-time", "12", "--cacert", str(CERTS / "ca.crt"), webroot(site))
        require(body == index.read_bytes())


def apply(source: str, content: bytes) -> None:
    atomic(APPS, content)
    compose(APPS, "config", "-q")
    compose(APPS, "up", "-d", "--pull", "never")
    # The edge resolves upstream container addresses at configuration load.
    compose(APPS, "exec", "-T", "edge", "nginx", "-t")
    compose(APPS, "exec", "-T", "edge", "nginx", "-s", "reload")
    check_running(source)


def recover() -> None:
    if PREVIOUS.exists():
        if current() == PREVIOUS.read_text():
            check_running(current())
        else:
            apply(current(), (ROOT / "state/staging-last-config").read_bytes())
        PREVIOUS.unlink()


def switch(source: str, candidate: bytes) -> None:
    atomic(ROOT / "state/staging-last-config", APPS.read_bytes())
    atomic(PREVIOUS, source.encode())
    try:
        apply(source, candidate)
        atomic(ACTIVE, source.encode())
        PREVIOUS.unlink()
    except Exception:
        recover()
        raise


def pull_request(stream: BinaryIO, key: Path) -> tuple[bytes, bytes]:
    signature = stream.readline(96)
    require(re.fullmatch(rb"[A-Za-z0-9+/]{86}==\n", signature) is not None)
    header = stream.readline(256)
    metadata = stream.readline(4260)
    require(not stream.read(1))
    with tempfile.TemporaryDirectory() as work:
        message = Path(work) / "message"
        proof = Path(work) / "signature"
        message.write_bytes(hashlib.sha256(header + metadata).hexdigest().encode())
        proof.write_bytes(base64.b64decode(signature.strip(), validate=True))
        run("openssl", "pkeyutl", "-verify", "-pubin", "-inkey", str(key), "-rawin",
            "-in", str(message), "-sigfile", str(proof))
    return header, metadata


def deliver(stream: BinaryIO) -> str:
    header = stream.readline(256)
    metadata = None
    if header == b"fetch-v1\n":
        header, metadata = pull_request(stream, CERTS / "staging.pub")
    source, size, sha, signature = parse_header(header)
    require(shutil.disk_usage(ROOT).free > 10 * 1024**3 + 4 * size)
    archive = RELEASES / "staging.tar.gz"
    try:
        archive.unlink(missing_ok=True)
        if metadata is not None:
            from staging_pull import fetch
            fetch(metadata, archive, source, size)
        else:
            with archive.open("xb") as f:
                remaining = size
                while remaining:
                    data = stream.read(min(1024 ** 2, remaining))
                    if not data:
                        raise ValueError("incomplete transfer")
                    f.write(data)
                    remaining -= len(data)
            require(not stream.read(1))
        confirm_revision(source)
        import_candidate({"source": source, "sha": sha, "signature": signature}, staging=True)
    finally:
        archive.unlink(missing_ok=True)
    release = RELEASES / source
    info = verify_staged(release, staging=True)
    images = verified_images(info)
    require(set(images) == set(PROJECT.values()) | {"Nexus.DbMigrator"})
    request = {"migrations": info["migrations"], "images": json.loads((CONFIG / "staging-images.json").read_text())}
    for app in ("iam", "file"):
        require(not pending(request, app))
    confirm_revision(source)
    if current() != source:
        switch(source, proposed(APPS.read_bytes(), release, images))
    else:
        check_running(source)
    return source


def main() -> None:
    os.umask(0o077)
    require(os.geteuid() == 0 and (ROOT / ".owner").read_text() == "nexus-cloud-B")
    with (ROOT / "state/deployment.lock").open("a") as lock, (RELEASES / ".receive-lock").open("a") as upload:
        for handle in (lock, upload):
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        recover()
        if sys.argv[1:] == ["recover"]:
            return
        operation = sys.stdin.buffer.readline(16)
        if operation == b"status\n":
            source = current()
            check_running(source)
            print("active=" + source)
        elif operation == b"publish\n":
            with tempfile.TemporaryFile(mode="w+") as output:
                from contextlib import redirect_stdout
                with redirect_stdout(output):
                    source = deliver(sys.stdin.buffer)
            print("active=" + source)
        else:
            raise ValueError("unknown operation")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print("rejected", flush=True)
        print(type(error).__name__, file=sys.stderr)
        sys.exit(1)
