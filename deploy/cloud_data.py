"""Private database initialization. Only a restricted client bundle leaves A."""
import hashlib
import pwd
import re
import ipaddress
import json
import os
import secrets
import subprocess
import time
from pathlib import Path
from typing import Any

from cloud_host import ROOT, directory, fixed, require, run

SECRETS = ROOT / "secrets"
CONFIG = ROOT / "config"
CERTS = ROOT / "certificates"
CLIENTS = ("iam_run", "iam_migrate", "file_run", "file_migrate", "redis_bff")


def socket_unit(local: str, peer: str, port: int) -> str:
    for ip in (peer, local):
        require(any(ipaddress.IPv4Address(ip) in ipaddress.ip_network(net)
                    for net in ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")))
    require(local != peer and port in (5432, 6379, 443, 4317, 4318))
    return f"""[Unit]
After=network-online.target nexus-private-filter.service
Wants=network-online.target
Requires=nexus-private-filter.service
[Socket]
ListenStream={local}:{port}
IPAddressDeny=any
IPAddressAllow={peer}/32
[Install]
WantedBy=sockets.target
"""


def password(name: str) -> str:
    path = SECRETS / name
    if not path.exists():
        fixed(path, secrets.token_hex(32).encode())
    require(not path.is_symlink() and path.stat().st_mode & 0o077 == 0)
    value = path.read_text()
    require(len(value) == 64 and all(c in "0123456789abcdef" for c in value))
    return value


def tls(name: str, san: str, uid: int) -> None:
    ca_key = CERTS / "ca.key"
    ca = CERTS / "ca.crt"
    if not ca.exists() and not ca_key.exists():
        run("openssl", "req", "-new", "-x509", "-nodes", "-newkey", "rsa:3072", "-days", "1825",
            "-subj", "/CN=Nexus Cloud Dev", "-addext", "basicConstraints=critical,CA:TRUE",
            "-addext", "keyUsage=critical,keyCertSign,cRLSign", "-keyout", str(ca_key), "-out", str(ca))
    key = CERTS / (name + ".key")
    crt = CERTS / (name + ".crt")
    if not key.exists() and not crt.exists():
        csr = run("openssl", "req", "-new", "-nodes", "-newkey", "rsa:2048", "-subj", "/CN=" + name,
                  "-keyout", str(key))
        ext = CERTS / (name + ".ext")
        fixed(ext, f"subjectAltName={san}\nextendedKeyUsage=serverAuth\nbasicConstraints=CA:FALSE\n".encode())
        run("openssl", "x509", "-req", "-days", "365", "-CA", str(ca), "-CAkey", str(ca_key),
            "-extfile", str(ext), "-out", str(crt), data=csr)
        key.chmod(0o600)
        os.chown(key, uid, -1)
        crt.chmod(0o644)
    run("openssl", "verify", "-CAfile", str(ca), "-purpose", "sslserver", str(crt))
    require(key.stat().st_uid == uid and key.stat().st_mode & 0o077 == 0)


def compose(path: Path, *args: str, data: bytes = b"") -> bytes:
    return run("docker", "compose", "-p", "nexus-" + path.stem, "-f", str(path), *args, data=data)


def databases(images: dict[str, str], local: str, peer: str) -> dict[str, str]:
    print("stage=certificates", flush=True)
    tls("postgres", "DNS:postgres.nexus.internal,IP:" + local, 70)
    tls("redis", "DNS:redis.nexus.internal,IP:" + local, 999)
    users = {name: password(name) for name in CLIENTS}
    password("postgres_admin")
    digest = hashlib.sha256(users["redis_bff"].encode()).hexdigest()
    fixed(CONFIG / "redis.conf", f"""port 0
tls-port 6379
tls-cert-file /run/redis.crt
tls-key-file /run/redis.key
tls-ca-cert-file /run/ca.crt
tls-auth-clients no
user default off
user bff on #{digest} ~* &* +@read +@write +@scripting +@connection +@transaction +@pubsub +info +config|get -@dangerous +info +config|get
appendonly yes
""".encode(), 0o644)
    fixed(CONFIG / "pg_hba.conf", b"""local all postgres peer
local all all reject
hostssl nexus_iam iam_run,iam_migrate 0.0.0.0/0 scram-sha-256
hostssl nexus_file file_run,file_migrate 0.0.0.0/0 scram-sha-256
host all all 0.0.0.0/0 reject
host all all ::/0 reject
""", 0o644)
    services: dict[str, Any] = {}
    for name, port in (("postgres", 5432), ("redis", 6379)):
        services[name] = dict(image=images[name], restart="unless-stopped", ports=[f"127.0.0.1:{port}:{port}"],
                              volumes=[f"{CERTS}/{name}.{e}:/run/{name}.{e}:ro" for e in ("crt", "key")],
                              networks=[name])
    services["postgres"].update(environment={"POSTGRES_PASSWORD_FILE": "/run/admin"},
        command=["postgres", "-c", "ssl=on", "-c", "ssl_cert_file=/run/postgres.crt", "-c",
                 "ssl_key_file=/run/postgres.key", "-c", "hba_file=/run/pg_hba.conf", "-c", "log_min_error_statement=panic"])
    services["postgres"]["volumes"] += [f"{SECRETS}/postgres_admin:/run/admin:ro",
                                         f"{CONFIG}/pg_hba.conf:/run/pg_hba.conf:ro",
                                         f"{ROOT}/data/postgres:/var/lib/postgresql/data"]
    services["redis"].update(command=["redis-server", "/run/redis.conf"])
    services["redis"]["volumes"] += [f"{CONFIG}/redis.conf:/run/redis.conf:ro",
                                     f"{CERTS}/redis-ca.crt:/run/ca.crt:ro", f"{ROOT}/data/redis:/data"]
    fixed(CERTS / "redis-ca.crt", (CERTS / "ca.crt").read_bytes(), 0o644)
    path = CONFIG / "data.json"
    if not path.exists():
        for name in services:
            require(not (ROOT / "data" / name).exists())
    fixed(path, json.dumps(dict(services=services, networks={"postgres": {}, "redis": {}})).encode())
    print("stage=compose", flush=True)
    compose(path, "up", "-d", "--pull", "never")
    sql = ("exec", "-T", "-u", "postgres", "postgres", "psql", "-X", "-qAt", "-v", "ON_ERROR_STOP=1")
    for _ in range(45):
        try:
            if compose(path, *sql, data=b"SELECT pg_postmaster_start_time() IS NOT NULL;\n").strip() == b"t":
                if compose(path, "exec", "-T", "postgres", "cat", "/proc/1/comm").strip() == b"postgres":
                    break
        except subprocess.CalledProcessError:
            pass
        time.sleep(2)
    else:
        raise ValueError("postgres startup")
    print("stage=roles", flush=True)
    for app in ("iam", "file"):
        db = "nexus_" + app
        for role in (app + "_migrate", app + "_run"):
            if not compose(path, *sql, data=f"SELECT 1 FROM pg_roles WHERE rolname='{role}';".encode()).strip():
                compose(path, *sql, data=f"CREATE ROLE {role} LOGIN PASSWORD '{users[role]}';".encode())
        if not compose(path, *sql, data=f"SELECT 1 FROM pg_database WHERE datname='{db}';".encode()).strip():
            compose(path, *sql, data=f"CREATE DATABASE {db} OWNER {app}_migrate;".encode())
        compose(path, *sql, "-d", db, data=f"""
REVOKE ALL ON DATABASE {db} FROM PUBLIC;
GRANT CONNECT ON DATABASE {db} TO {app}_run;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO {app}_run;
ALTER DEFAULT PRIVILEGES FOR ROLE {app}_migrate IN SCHEMA public GRANT SELECT,INSERT,UPDATE,DELETE ON TABLES TO {app}_run;
ALTER DEFAULT PRIVILEGES FOR ROLE {app}_migrate IN SCHEMA public GRANT USAGE,SELECT ON SEQUENCES TO {app}_run;
""".encode())
    print("stage=private", flush=True)
    for port in (5432, 6379):
        unit = Path(f"/etc/systemd/system/nexus-{port}.socket")
        if unit.exists():
            require(unit.read_text() == socket_unit(local, peer, port))
            run("systemctl", "disable", "--now", unit.name)
    return {**users, "data-ca.crt": (CERTS / "ca.crt").read_text()}

PORTS = (5432, 6379, 14443, 4317, 4318)
NETWORK = "nexus-clients"


def relay_grant(peer: str, key: str, port: int) -> str:
    require(port in PORTS and re.fullmatch(r"ssh-ed25519 [A-Za-z0-9+/]{68}", key) is not None)
    require(str(ipaddress.IPv4Address(peer)) == peer and ipaddress.IPv4Address(peer).is_private)
    return f'restrict,from="{peer}",command="/usr/bin/nc -N 127.0.0.1 {port}" {key}\n'


def gateway() -> str:
    info = json.loads(run("docker", "network", "inspect", NETWORK))[0]
    require(info["Internal"] and info["Labels"].get("nexus.owner") == "cloud-dev"
            and info["Options"]["com.docker.network.bridge.name"] == NETWORK)
    return str(ipaddress.IPv4Address(info["IPAM"]["Config"][0]["Gateway"]))


def prepare_link() -> dict[str, str]:
    if NETWORK not in run("docker", "network", "ls", "--format", "{{.Name}}").decode().splitlines():
        run("docker", "network", "create", "--internal", "--label", "nexus.owner=cloud-dev",
            "-o", "com.docker.network.bridge.name=" + NETWORK, NETWORK)
    gateway()
    result = {}
    for port in PORTS:
        path = SECRETS / f"link-{port}"
        if not path.exists() and not path.with_suffix(".pub").exists():
            run("ssh-keygen", "-q", "-t", "ed25519", "-N", "", "-C", "cloud", "-f", str(path))
        result[str(port)] = " ".join(run("ssh-keygen", "-y", "-f", str(path)).decode().split()[:2])
    return result


def allow_link(peer: str, keys: dict[str, str]) -> str:
    name = "nexus-link"
    home = ROOT / "accounts" / name
    require(len(set(keys.values())) == len(PORTS))
    lines = "".join(relay_grant(peer, keys[str(p)], p) for p in PORTS)
    directory(home, 0o755)
    directory(home / ".ssh", 0o755)
    try:
        user = pwd.getpwnam(name)
    except KeyError:
        run("useradd", "--system", "--no-create-home", "--user-group", "--home-dir", str(home),
            "--shell", "/bin/sh", name)
        user = pwd.getpwnam(name)
    require(user.pw_dir == str(home) and user.pw_uid != 0 and run("id", "-Gn", name).decode().strip() == name)
    grants = home / ".ssh/authorized_keys"
    if grants.exists() and grants.read_text() != lines:
        previous = "".join(relay_grant(peer, keys[str(p)], p) for p in PORTS[:2])
        require(grants.read_text() == previous and not grants.is_symlink())
        updated = grants.with_suffix(".new")
        fixed(updated, lines.encode(), 0o644)
        updated.replace(grants)
    fixed(grants, lines.encode(), 0o644)
    return " ".join(Path("/etc/ssh/ssh_host_ed25519_key.pub").read_text().split()[:2])


def link(peer: str, bundle: dict[str, str]) -> None:
    address = gateway()
    hostkey = bundle["hostkey"]
    require(re.fullmatch(r"ssh-ed25519 [A-Za-z0-9+/]{68}", hostkey) is not None)
    fixed(CONFIG / "known_hosts", f"{peer} {hostkey}\n".encode())
    for name in (*CLIENTS, "data-ca.crt"):
        fixed(SECRETS / name, bundle[name].encode())
    for port in PORTS:
        name = f"nexus-client-{port}"
        units = Path("/etc/systemd/system")
        fixed(units / (name + ".socket"), f"""[Unit]
Requires=docker.service
After=docker.service
[Socket]
ListenStream={address}:{port}
BindToDevice={NETWORK}
Accept=yes
MaxConnections=64
[Install]
WantedBy=multi-user.target
""".encode(), 0o644)
        fixed(units / (name + "@.service"), f"""[Unit]
Description=Nexus protected service connection
[Service]
DynamicUser=yes
NoNewPrivileges=yes
ProtectSystem=strict
PrivateTmp=yes
ProtectHome=yes
LoadCredential=key:{SECRETS}/link-{port}
LoadCredential=hosts:{CONFIG}/known_hosts
StandardInput=socket
StandardOutput=socket
StandardError=null
ExecStart=/usr/bin/ssh -T -F /dev/null -o StrictHostKeyChecking=yes -o UserKnownHostsFile=%d/hosts -o GlobalKnownHostsFile=/dev/null -o BatchMode=yes -o IdentitiesOnly=yes -o ClearAllForwardings=yes -o ConnectTimeout=6 -o ServerAliveInterval=30 -i %d/key nexus-link@{peer} connect
""".encode(), 0o644)
    run("systemctl", "daemon-reload")
    for port in PORTS:
        run("systemctl", "enable", "--now", f"nexus-client-{port}.socket")


def check_data(images: dict[str, str], peer: str) -> None:
    address = gateway()
    def client(image: str, role: str, script: str, success: bool = True) -> bytes:
        args = ["docker", "run", "--rm", "--network", NETWORK, "--add-host", f"data.nexus.internal:{address}",
                "--entrypoint", "sh", "-v", f"{SECRETS}/data-ca.crt:/ca:ro",
                "-v", f"{SECRETS}/{role}:/auth:ro", images[image], "-ec", script]
        proc = subprocess.run(args, capture_output=True, timeout=30)
        if success:
            require(proc.returncode == 0)
        else:
            require(proc.returncode != 0 and any(reason in proc.stderr for reason in (
                b"pg_hba.conf", b"password authentication failed", b"certificate verify failed", b"permission denied")))
        return proc.stdout

    for app, other in (("iam", "file"), ("file", "iam")):
        print("stage=" + app, flush=True)
        for suffix in ("run", "migrate"):
            role = app + "_" + suffix
            cmd = (f"export PGPASSWORD=$(cat /auth); psql -XqAt -v ON_ERROR_STOP=1 'hostaddr={address} "
                   f"host={peer} sslmode=verify-full sslrootcert=/ca connect_timeout=8 user={role} dbname=nexus_{app}' ")
            require(client("postgres", role, cmd + "-c 'select current_user'").strip() == role.encode())
            client("postgres", role, cmd.replace("dbname=nexus_" + app, "dbname=nexus_" + other) + "-c 'select 1'", False)
            if suffix == "run":
                client("postgres", role, cmd + "-c 'begin;create table public.denied(id int);rollback'", False)
                client("postgres", role, cmd.replace("$(cat /auth)", "invalid") + "-c 'select 1'", False)
            else:
                client("postgres", role, cmd + "-c 'begin;create table public.nexus_probe(id int);rollback'")
    print("stage=redis", flush=True)
    redis = "redis-cli --tls --cacert /ca -h data.nexus.internal --user bff --raw "
    key = "probe:" + secrets.token_hex(16)
    result = client("redis", "redis_bff", f"export REDISCLI_AUTH=$(cat /auth); {redis}SET {key} ok EX 5; "
                    f"{redis}GET {key}; {redis}TTL {key}")
    lines = result.splitlines()
    require(lines[:2] == [b"OK", b"ok"] and 0 < int(lines[2]) <= 5)
    require(b"NOAUTH" in client("redis", "redis_bff", "redis-cli --tls --cacert /ca -h data.nexus.internal PING"))
