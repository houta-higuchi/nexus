"""Isolated Cloud Dev monitoring stack using the reviewed repository assets."""
import base64
import hashlib
import io
import os
import time
import tarfile
from typing import Any

from cloud_data import CERTS, CONFIG, ROOT, password, tls
from cloud_host import directory, fixed, require, run

ASSETS = ("bootstrap.sql", "cluster.xml", "function.xml", "keeper.xml", "secure.yaml", "edge.cfg")
HISTOGRAM = "33997073eb6d82b7be4f27f9fc8ec9e28a395e0f20674d5d54bb2fa28a75488d"


def monitoring(job: dict[str, Any]) -> None:
    print("stage=assets", flush=True)
    folder = CONFIG / "monitor"
    directory(folder)
    archive = base64.b64decode(job["histogram"], validate=True)
    require(hashlib.sha256(archive).hexdigest() == HISTOGRAM)
    with tarfile.open(fileobj=io.BytesIO(archive), mode="r:gz") as tar:
        stream = tar.extractfile("histogram-quantile")
        if stream is None:
            raise ValueError("missing function")
        fixed(folder / "histogramQuantile", stream.read(), 0o755)
    images = job["images"]
    for name in ASSETS:
        text = job["assets"][name].replace('"Production"', '"CloudDev"')
        fixed(folder / name, text.encode(), 0o644)
    tls("otlp", "DNS:otlp.nexus.internal", 0)
    tls_dir = folder / "tls"
    if not tls_dir.exists():
        directory(tls_dir)
    require(tls_dir.is_dir() and not tls_dir.is_symlink() and tls_dir.stat().st_uid in (0, 10001))
    os.chown(tls_dir, 10001, 10001)
    tls_dir.chmod(0o500)
    for src, dst in (("otlp.crt", "server.pem"), ("otlp.key", "server.key"), ("ca.crt", "clients.pem")):
        target = tls_dir / dst
        if target.exists():
            require(not target.is_symlink() and target.stat().st_uid in (0, 10001)
                    and target.read_bytes() == (CERTS / src).read_bytes())
        else:
            fixed(target, (CERTS / src).read_bytes())
        os.chown(target, 10001, 10001)
        target.chmod(0o400)
    main = job["assets"]["compose.yaml"].split("\n  collector:\n")[0]
    main += "\nvolumes:\n  metadata:\n  coordination:\n  telemetry:\n"
    ingest = job["assets"]["ingestion.yaml"]
    for tag, key in (("postgres:16-alpine@" + images["postgres"].split("@")[1], "postgres"),
                     ("clickhouse/clickhouse-server:25.5.6", "clickhouse-server"),
                     ("signoz/signoz:v0.128.0", "signoz"),
                     ("signoz/signoz-otel-collector:v0.144.5", "signoz-otel-collector"),
                     ("haproxy:3.2-alpine@" + images["haproxy"].split("@")[1], "haproxy")):
        main, ingest = main.replace(tag, images[key]), ingest.replace(tag, images[key])
    fixed(folder / "stack.yaml", main.encode())
    fixed(folder / "ingest.yaml", ingest.encode())
    config = f"SIGNOZ_FILES={folder}\nINGEST_TLS={tls_dir}\n"
    for var in ("SIGNOZ_DB_ROOT_PASSWORD", "SIGNOZ_DB_PASSWORD", "SIGNOZ_JWT_SECRET"):
        config += var + "=" + password(var) + "\n"
    fixed(folder / ".env", config.encode())
    args = ["docker", "compose", "-p", "nexus-monitor", "--env-file", str(folder / ".env"),
            "-f", str(folder / "stack.yaml"), "-f", str(folder / "ingest.yaml")]
    refs = run(*args, "config", "--images").decode().splitlines()
    require(bool(refs) and set(refs) <= set(images.values()))
    print("stage=storage", flush=True)
    if not run(*args, "ps", "--status", "running", "-q", "signoz").strip():
        run(*args, "up", "-d", "--pull", "never", "signoz")
    print("stage=collector", flush=True)
    run(*args, "up", "-d", "--pull", "never", "secure-collector", "edge")
    status = run("docker", "inspect", "-f", "{{.State.Status}}", "nexus-monitor-secure-collector-1")
    if status.strip() == b"restarting":
        run(*args, "restart", "secure-collector")
    run("curl", "-qfsS", "--retry", "12", "--retry-all-errors", "--retry-delay", "3",
        "--max-time", "5", "http://127.0.0.1:8080/api/v1/health")
    time.sleep(5)
    ip = run("docker", "inspect", "-f", "{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}",
             "nexus-monitor-secure-collector-1").decode().strip()
    run("curl", "-qfsS", "--retry", "5", "--retry-all-errors", "--retry-delay", "2",
        "--max-time", "3", "http://" + ip + ":13133/")
