#!/usr/bin/python3
"""Run one command against a fresh, throwaway PostgreSQL 16 instance."""
import os
import secrets
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(tempfile.gettempdir())
BIN = Path(os.environ["PGBIN"]).resolve()
HOST = "127.0.0.1"

def interrupt(signum, frame):
    raise SystemExit(128 + signum)

def main(command):
    if command not in (["ci"], ["pilot"], ["full"]):
        sys.exit("usage: run.py ci|pilot|full")
    minimum_gib = {"ci": 4, "full": 40}.get(command[0])
    if minimum_gib is not None and shutil.disk_usage(ROOT).free < minimum_gib * 1024**3:
        sys.exit(f"Need at least {minimum_gib} GiB free in temporary directory")
    os.umask(0o077)
    for sig in (signal.SIGTERM, signal.SIGHUP):
        signal.signal(sig, interrupt)
    with socket.socket() as listener:
        listener.bind((HOST, 0))
        port = str(listener.getsockname()[1])
    run = Path(tempfile.mkdtemp(dir=ROOT, prefix="run-"))
    data = run / "data"
    log = run / "server.log"
    pg = dict(PATH=f"{BIN}:/usr/bin:/bin", HOME=str(run), TMPDIR=str(run),
              LC_ALL="C", TZ="UTC", PGHOST=HOST, PGPORT=port,
              PGSSLMODE="disable", PGCONNECT_TIMEOUT="5",
              PGUSER="bootstrap", PGDATABASE="postgres")
    admin = secrets.token_hex(32)
    auth = dict(pg, PGPASSWORD=admin)
    client = ["psql", "-X", "-w", "-v", "ON_ERROR_STOP=1", "-qAt"]
    ctl = ["pg_ctl", "-D", str(data), "-w", "-t", "90"]
    try:
        password = run / "bootstrap.pw"
        password.write_text(admin + "\n")
        subprocess.run(["initdb", "-D", str(data), "-U", pg["PGUSER"],
                        "--pwfile", str(password), "--auth=scram-sha-256",
                        "--locale=C", "--encoding=UTF8"], env=pg, check=True,
                       stdout=subprocess.DEVNULL)
        password.unlink()
        with (data / "postgresql.conf").open("a") as config:
            config.write(f"""
listen_addresses = '{HOST}'
port = {port}
unix_socket_directories = ''
max_connections = 150
""")
        subprocess.run(ctl + ["-l", str(log), "start"], env=pg, check=True)
        identity = subprocess.check_output(client + ["-c",
            "SELECT current_setting('data_directory'), inet_server_addr(), inet_server_port(), "
            "current_setting('server_version_num')::int / 10000, current_setting('unix_socket_directories')"],
            env=auth, text=True).strip()
        if identity != f"{data}|{HOST}|{port}|16|":
            raise RuntimeError("Unexpected server identity")
        role = "test_" + secrets.token_hex(6)
        secret = secrets.token_hex(32)
        subprocess.run(client, env=auth, check=True, text=True,
            input=f"CREATE ROLE {role} LOGIN PASSWORD '{secret}';\nCREATE DATABASE nexus_file OWNER {role};\n")
        child = {k: v for k, v in os.environ.items() if not k.startswith("PG")}
        child.update(PATH=f"{BIN}:{os.environ['PATH']}", PGHOST=HOST, PGPORT=port,
                     PGUSER=role, PGPASSWORD=secret, PGDATABASE="nexus_file",
                     PGSSLMODE="disable", PGCONNECT_TIMEOUT="5",
                     NEXUS_TEST_PG_CONNECTION=f"Host={HOST};Port={port};Username={role};Password={secret};Database=nexus_file;SSL Mode=Disable")
        print(f"Isolated PostgreSQL {HOST}:{port} at {data}", flush=True)
        report = Path(__file__).resolve().parents[1] / "obj" / f"capacity-{run.name}" / "metrics.log"
        report.parent.mkdir(parents=True)
        storage = run / "storage"
        storage.mkdir()
        child.update(NEXUS_FILE_CAPACITY=command[0], NEXUS_FILE_DISK=str(storage),
                     NEXUS_FILE_METRICS=str(report))
        print("Metrics", report, flush=True)
        test = ["dotnet", "test", str(Path(__file__).resolve().parent.parent), "--no-build",
                "-m:1", "--results-directory", str(report.parent)]
        for method in ("Load_historical", "Upload_concurrent", "Recover_archive"):
            result = report.parent / f"{method}.trx"
            subprocess.run(test + ["--logger", f"trx;LogFileName={result.name}", "--filter",
                                   "FullyQualifiedName~CapacityTests." + method], env=child, check=True)
            # dotnet test may exit successfully if the filter matched nothing.
            cases = ET.parse(result).findall(".//{*}UnitTestResult")
            if len(cases) != 1 or method not in cases[0].get("testName", "") or cases[0].get("outcome") != "Passed":
                raise RuntimeError(f"Missing successful test for {method}")
        return 0
    finally:
        for sig in (signal.SIGTERM, signal.SIGHUP, signal.SIGINT):
            signal.signal(sig, signal.SIG_IGN)
        if (data / "postmaster.pid").exists():
            subprocess.run(ctl + ["-m", "fast", "stop"], env=pg, check=True)
        if (data / "postmaster.pid").exists():
            sys.exit(f"Failed to stop PostgreSQL. See {log}")
        shutil.rmtree(run)

if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
