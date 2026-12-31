"""Root-owned socket service on B. Receives only signed Cloud Dev application releases."""
from __future__ import annotations

import base64
import fcntl
import hashlib
import json
import os
import re
import secrets
import shutil
import sys
import tempfile
import time
import urllib.request
from pathlib import Path
from typing import Any, BinaryIO

from cloud_apps import (PROJECT, SITES_DIR, check_runtime, check_sites, migrate, migration_history,
                        pending, query)
from cloud_data import CERTS, CONFIG, compose
from cloud_host import ROOT, fixed, require, run
from cloud_receive import import_candidate, verified_images, verify_staged

APPS = CONFIG / "apps.json"
ACTIVE = ROOT / "state/staging-active"
PREVIOUS = ROOT / "state/staging-pending"
UPGRADE = ROOT / "state/staging-migration"
FIRST = ROOT / "state/first-release"
RELEASES = ROOT / "releases"
MAX_SIZE = 1024 ** 3


def parse_header(row: bytes) -> tuple[str, int, str, str]:
    match = re.fullmatch(rb"([a-f0-9]{40}) ([1-9][0-9]{0,9}) ([a-f0-9]{64}) ([A-Za-z0-9+/]{86}==)\n", row)
    if not match or int(match[2]) > MAX_SIZE:
        raise ValueError("invalid transfer")
    source, length, digest, signature = match.groups()
    require(len(base64.b64decode(signature, validate=True)) == 64)
    return source.decode(), int(length), "sha256:" + digest.decode(), signature.decode()


def gateway_credentials(services: dict[str, Any], *, provision: bool) -> None:
    gateway = services["iam-gateway"]["environment"]
    api = services["iam-api"]["environment"]
    key = "IAM__GatewayCredential"
    digest = "Authorization__Gateway__Sha256"
    if key not in gateway and digest not in api:
        require(provision)
        gateway[key] = secrets.token_hex(32)
        api[digest] = hashlib.sha256(gateway[key].encode()).hexdigest()
    token = gateway.get(key)
    expected = api.get(digest)
    require(isinstance(token, str) and len(token) >= 32 and isinstance(expected, str))
    require(secrets.compare_digest(hashlib.sha256(token.encode()).hexdigest(), expected))


def proposed(old: bytes, release: Path, images: dict[str, str]) -> bytes:
    config = json.loads(old)
    services = config["services"]
    require(set(services) == set(PROJECT) | {"edge"})
    gateway_credentials(services, provision=True)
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
    require(re.fullmatch("[a-f0-9]{40}", source) is not None)
    release = RELEASES / source
    info = verify_staged(release, staging=source != FIRST.read_text())
    images = verified_images(info)
    require(set(images) == set(PROJECT.values()) | {"Nexus.DbMigrator"})
    check_sites(APPS, release)
    services = json.loads(APPS.read_bytes())["services"]
    if ("IAM__GatewayCredential" in services["iam-gateway"]["environment"] or
            "Authorization__Gateway__Sha256" in services["iam-api"]["environment"]):
        gateway_credentials(services, provision=False)
    nginx = json.loads((CONFIG / "staging-images.json").read_text())["nginx"]
    for name, address in check_runtime(APPS, release, images, nginx).items():
        endpoint = "/api/iam/users" if name == "iam-api" else "/api/file/files"
        args = ["curl", "-qsS", "--noproxy", "*", "--max-time", "10", "--retry", "8", "--retry-delay", "2",
                "--retry-connrefused", "--cacert", str(CERTS / "trust.pem"), "--resolve",
                name + ":8443:" + address]
        url = "https://" + name + ":8443"
        require(run(*args, "-o", "/dev/null", "-w", "%{http_code}", url + endpoint) == b"401")
        if name == "file-api":
            require(run(*args, url + "/health") == b"Healthy")


def apply(source: str, content: bytes) -> None:
    atomic(APPS, content)
    compose(APPS, "config", "-q")
    compose(APPS, "up", "-d", "--pull", "never")
    # The edge resolves upstream container addresses at configuration load.
    compose(APPS, "exec", "-T", "edge", "nginx", "-t")
    compose(APPS, "exec", "-T", "edge", "nginx", "-s", "reload")
    check_running(source)


def recover() -> None:
    if UPGRADE.exists():
        # Never restart an old image after a migration may have committed.
        if current() == UPGRADE.read_text():
            check_running(current())
            PREVIOUS.unlink(missing_ok=True)
            UPGRADE.unlink()
        else:
            compose(APPS, "stop", "-t", "60")
            require(not compose(APPS, "ps", "--status", "running", "-q").strip())
        return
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


def upgrade_plan(request: dict[str, Any], installed: dict[str, Any]) -> list[str]:
    changes = []
    for app in ("iam", "file"):
        before = installed["migrations"][app]
        target = request["migrations"][app]
        require(isinstance(before, list) and isinstance(target, list) and bool(before))
        require(all(isinstance(item, str) and re.fullmatch(r"[0-9]{14}_[a-zA-Z0-9_]+", item) for item in target))
        require(target == sorted(set(target)) and target[:len(before)] == before)
        require(migration_history(request, app) == before)
        if before != target:
            changes.append(app)
    return changes


def require_migration_review(active: str, source: str) -> None:
    # The trusted operator records the review for this exact pair of signed releases.
    path = ROOT / "state/migration-review.json"
    content = path.read_bytes()
    fixed(path, content)
    review = json.loads(content)
    require(review["from"] == active and review["to"] == source)
    require(review["decision"] in ("forward-only", "compatible"))
    require(isinstance(review["evidence"], str) and bool(review["evidence"].strip()))


def drain_file_tasks(request: dict[str, Any]) -> None:
    deadline = time.monotonic() + 180
    while True:
        result = query(request, "file", """
            SELECT NOT EXISTS (SELECT FROM "FileTasks" WHERE "Status" IN ('Pending','Running'))
               AND NOT EXISTS (SELECT FROM "Tags" t JOIN "FileTags" f ON t."Id" = f."TagId"
                               WHERE t."MergeSource" AND t."MergeTaskId" IS NOT NULL);
        """)
        if result == ["t"]:
            return
        require(result == ["f"] and time.monotonic() < deadline)
        time.sleep(2)


def upgrade(source: str, candidate: bytes, request: dict[str, Any], changes: list[str], image: str) -> None:
    original = APPS.read_bytes()
    atomic(ROOT / "state/staging-last-config", original)
    atomic(PREVIOUS, source.encode())
    try:
        compose(APPS, "stop", "-t", "60", "edge")
        drain_file_tasks(request)
        compose(APPS, "stop", "-t", "60")
        require(not compose(APPS, "ps", "--status", "running", "-q").strip())
        drain_file_tasks(request)
        for app in ("iam", "file"):
            require(query(request, app, """
                SELECT NOT EXISTS (SELECT FROM pg_stat_activity
                                   WHERE datname = current_database()
                                     AND backend_type = 'client backend'
                                     AND pid <> pg_backend_pid());
            """) == ["t"])
        confirm_revision(source)
        # From this point on, even a partially committed upgrade is a maintenance incident.
        atomic(UPGRADE, source.encode())
        PREVIOUS.unlink()
        for app in ("iam", "file"):
            if app in changes:
                migrate(app, image, upgrade=True)
            require(not pending(request, app))
        confirm_revision(source)
        apply(source, candidate)
        atomic(ACTIVE, source.encode())
        UPGRADE.unlink()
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
    require(not UPGRADE.exists())
    active = current()
    installed = verify_staged(RELEASES / active, staging=active != FIRST.read_text())
    changes = upgrade_plan(request, installed)
    confirm_revision(source)
    if active == source:
        check_running(source)
    else:
        candidate = proposed(APPS.read_bytes(), release, images)
        if changes:
            require_migration_review(active, source)
            check_running(active)
            upgrade(source, candidate, request, changes, images["Nexus.DbMigrator"])
        else:
            switch(source, candidate)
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
        require(not UPGRADE.exists())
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
