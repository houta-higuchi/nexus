"""Bootstrap private applications from a verified release on B."""
import fcntl
import json
import os
import re
from pathlib import Path
from typing import Any

from cloud_config import APPS
from cloud_receive import verified_images, verify_staged
from cloud_data import CERTS, CONFIG, NETWORK, SECRETS, compose, gateway, password, tls
from cloud_host import ROOT, fixed, require, run

SITES = {"sso": "auth-server", "iam": "iam-gateway", "file": "file-gateway"}
PROJECT = {"auth-server": "Nexus.AuthServer", "iam-api": "Nexus.Iam.HttpApi.Host",
           "file-api": "Nexus.File.HttpApi.Host", "file-worker": "Nexus.File.Worker",
           "iam-gateway": "Nexus.WebGateway", "file-gateway": "Nexus.WebGateway"}


def ingress() -> bytes:
    text = """events {}
http {
    access_log off;
    server_tokens off;
    client_max_body_size 1m;
    proxy_ssl_trusted_certificate /run/ca.pem;
    proxy_ssl_verify on;
    proxy_ssl_server_name on;
    server { listen 18443 ssl default_server; ssl_reject_handshake on; return 403; }
"""
    for site, backend in SITES.items():
        text += f"""
    server {{
        listen 18443 ssl;
        server_name {site}.localhost;
        ssl_certificate /run/{site}.crt;
        ssl_certificate_key /run/{site}.key;
        if ($http_host != "{site}.localhost:18443") {{ return 403; }}
        if ($ssl_server_name != "{site}.localhost") {{ return 403; }}
"""
        proxy = f"""            proxy_ssl_name {backend};
            proxy_set_header Host $http_host;
            proxy_set_header X-Forwarded-For $remote_addr;
            proxy_set_header X-Forwarded-Proto https;
            proxy_set_header Forwarded "";
            proxy_set_header X-Forwarded-Host "";
            proxy_buffering off;
            proxy_pass https://{backend}:8443;
"""
        text += "        location / {\n" + proxy + "        }\n"
        if site == "file":
            text += """        location ~ ^/api/file/(files$|uploads/[^/]+/parts/[0-9]+$) {
            client_max_body_size 32m;
            proxy_request_buffering off;
""" + proxy + "        }\n"
        text += "    }\n"
    return (text + "}\n").encode()


def pfx(name: str) -> str:
    path = CERTS / (name + ".pfx")
    secret = password(name + "-pfx")
    if not path.exists():
        tls(name, "DNS:" + name, 0)
        run("openssl", "pkcs12", "-export", "-out", str(path), "-inkey", str(CERTS / (name + ".key")),
            "-in", str(CERTS / (name + ".crt")), "-passout", "stdin", data=secret.encode() + b"\n")
        path.chmod(0o400)
        os.chown(path, 1654, -1)
    require(path.stat().st_uid == 1654 and path.stat().st_mode & 0o077 == 0)
    return secret


def connection(app: str, suffix: str) -> str:
    user = app + "_" + suffix
    return (f"Host=postgres.nexus.internal;Database=nexus_{app};Username={user};Password={password(user)};"
            "SSL Mode=VerifyFull;Root Certificate=/run/data.crt;Maximum Pool Size=10;Timeout=20")


def webroot(site: str) -> str:
    return "https://" + site + ".localhost:18443/"


def application(name: str, release: Path, images: dict[str, str]) -> dict[str, Any]:
    hosts = {server + ".nexus.internal": gateway() for server in ("config", "postgres", "redis")}
    env = {"DOTNET_ENVIRONMENT": "CloudDev", "ASPNETCORE_ENVIRONMENT": "CloudDev",
           "SSL_CERT_FILE": "/run/trust.pem", "DOTNET_PROCESSOR_COUNT": "2",
           "Nacos__Enabled": "true", "Nacos__ServerUrl": "https://config.nexus.internal:14443/nacos",
           "Nacos__NamespaceId": "cloud-dev", "Nacos__Group": "NEXUS", "Nacos__DataId": name + ".json",
           "Nacos__Username": "read-" + name, "Nacos__Password": password("nacos-" + name),
           "Nacos__TimeoutSeconds": "30", "Issuer": webroot("sso")}
    mounts = [f"{CERTS}/trust.pem:/run/trust.pem:ro", f"{CERTS}/data.crt:/run/data.crt:ro"]
    service: dict[str, Any] = dict(image=images[PROJECT[name]], environment=env, volumes=mounts, extra_hosts=hosts,
                                   networks=["clients", "backend"], restart="unless-stopped",
                                   security_opt=["no-new-privileges:true"], cap_drop=["ALL"])
    if name != "file-worker":
        env.update(ASPNETCORE_URLS="https://+:8443", Kestrel__Certificates__Default__Path="/run/server.pfx",
                   Kestrel__Certificates__Default__Password=pfx(name))
        mounts.append(f"{CERTS}/{name}.pfx:/run/server.pfx:ro")
    if name in SITES.values():
        ring = ROOT / "data-protection" / name
        if not ring.exists():
            ring.mkdir(mode=0o700)
            os.chown(ring, 1654, -1)
        require(not ring.is_symlink() and ring.stat().st_uid == 1654)
        env.update(Nexus__DataProtection__KeyDirectory="/keys", Nexus__DataProtection__KeyCertificate="/run/ring.pfx",
                   Nexus__DataProtection__KeyCertificatePassword=pfx(name + "-ring"))
        mounts += [f"{CERTS}/{name}-ring.pfx:/run/ring.pfx:ro", f"{ring}:/keys"]
        site = "sso" if name == "auth-server" else name.split("-")[0] + "-admin"
        mounts.append(f"{release}/{site}:/www:ro")
        service["command"] = ["--webroot=/www"]
    if name == "auth-server":
        for label in ("Signing", "Encryption"):
            env[label + "CertificatePassword"] = pfx(label.lower())
            env[label + "Certificate"] = "/run/" + label + ".pfx"
            mounts.append(f"{CERTS}/{label.lower()}.pfx:/run/{label}.pfx:ro")
    if name.endswith("-gateway"):
        site = name.split("-")[0]
        code = "IAM" if site == "iam" else "File"
        env.update({"Site": code, code + "__Home": webroot(site), code + "__Api": f"https://{site}-api:8443/",
                    code + "__Secret": password(site + "-client"),
                    "ConnectionStrings__Redis": "redis.nexus.internal:6379,ssl=True,user=bff,password=" +
                    password("redis_bff") + ",abortConnect=false,connectTimeout=15000"})
    elif name in ("file-worker", "file-api"):
        disk = ROOT / "data/file"
        if not disk.exists():
            disk.mkdir(mode=0o700)
            os.chown(disk, 1654, -1)
        require(not disk.is_symlink() and disk.stat().st_uid == 1654)
        mounts.append(f"{disk}:/files")
        env.update(ConnectionStrings__File=connection("file", "run"), File__DiskRoot="/files")
    else:
        env.update(ConnectionStrings__Default=connection("iam", "run"))
    return service


def migrate(app: str, image: str) -> None:
    values = {"SSL_CERT_FILE": "/run/data.crt", "DOTNET_PROCESSOR_COUNT": "2"}
    if app == "iam":
        values.update(ConnectionStrings__Default=connection("iam", "migrate"),
                      AdminPassword="Ax!" + password("admin-first"), IAM__Home=webroot("iam"), File__Home=webroot("file"),
                      IAM__Secret=password("iam-client"), File__Secret=password("file-client"))
    else:
        values["ConnectionStrings__File"] = connection("file", "migrate")
    import tempfile
    with tempfile.NamedTemporaryFile(dir=SECRETS) as env:
        env.write("".join(f"{k}={v}\n" for k, v in values.items()).encode())
        env.flush()
        run("docker", "run", "--rm", "--network", NETWORK, "--add-host", "postgres.nexus.internal:" + gateway(),
            "--env-file", env.name, "-v", f"{CERTS}/data.crt:/run/data.crt:ro", image,
            *(["file"] if app == "file" else []))


def needs_migration(history: list[str], expected: list[str], seeded: bool) -> bool:
    require(bool(expected))
    if not history and not seeded:
        return True
    require(history == expected and seeded)
    return False


def pending(request: dict[str, Any], app: str) -> bool:
    require(app in ("iam", "file"))
    def query(sql: str) -> list[str]:
        cmd = ("export PGPASSWORD=$(cat /auth); exec psql -XqAt -v ON_ERROR_STOP=1 "
               "'host=postgres.nexus.internal sslmode=verify-full sslrootcert=/ca connect_timeout=8 "
               f"user={app}_migrate dbname=nexus_{app}'")
        return run("docker", "run", "--rm", "-i", "--pull=never", "--network", NETWORK, "--add-host",
                   "postgres.nexus.internal:" + gateway(), "--entrypoint", "sh",
                   "-v", f"{SECRETS}/data-ca.crt:/ca:ro", "-v", f"{SECRETS}/{app}_migrate:/auth:ro",
                   request["images"]["postgres"], "-ec", cmd, data=sql.encode()).decode().splitlines()

    expected = request["migrations"][app]
    require(bool(expected))
    tables = query("SELECT tablename FROM pg_tables WHERE schemaname='public';")
    if not tables:
        return needs_migration([], expected, False)
    require("__EFMigrationsHistory" in tables)
    seeds = ["AbpUsers", "OpenIddictApplications", "Applications"] if app == "iam" else ["StorageInstances"]
    history = query('SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1;')
    require(bool(history))
    present = query("SELECT " + " AND ".join(f'EXISTS (SELECT FROM public."{table}")' for table in seeds))
    return needs_migration(history, expected, present == ["t"])


def launch(request: dict[str, Any]) -> None:
    with (ROOT / "state/deployment.lock").open("a") as lock, (ROOT / "releases/.receive-lock").open("a") as upload:
        for handle in (lock, upload):
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        checked_launch(request)


def checked_launch(request: dict[str, Any]) -> None:
    source = request["source"]
    require(re.fullmatch("[a-f0-9]{40}", source) is not None)
    release = ROOT / "releases" / source
    print("stage=release", flush=True)
    current = ROOT / "state/staging-active"
    installed = current if current.exists() else ROOT / "state/first-release"
    info = verify_staged(release, staging=current.exists())
    require(not installed.exists() or installed.read_text() == source)
    images = verified_images(info)
    required = {}
    for app in ("iam", "file"):
        print("stage=migrate-" + app, flush=True)
        required[app] = pending(request, app)
    if installed.exists() or request["action"] == "verify":
        require(installed.exists() and not any(required.values()))
        require((CONFIG / "edge.conf").read_bytes() == ingress())
        path = CONFIG / "apps.json"
        refs = {name: images[project] for name, project in PROJECT.items()}
        refs["edge"] = request["images"]["nginx"]
        for name, image in refs.items():
            container = compose(path, "ps", "--status", "running", "-q", name).decode().strip()
            running = run("docker", "inspect", "--format", "{{.Image}}", container)
            require(running == run("docker", "image", "inspect", "--format", "{{.Id}}", image))
        check_sites(path)
        if request["action"] == "verify":
            return
        print("ca=" + __import__("base64").b64encode((CERTS / "ca.crt").read_bytes()).decode())
        return
    print("stage=credentials", flush=True)
    nginx_mounts = [f"{CONFIG}/edge.conf:/etc/nginx/nginx.conf:ro", f"{CERTS}/trust.pem:/run/ca.pem:ro"]
    for site in SITES:
        tls(site, f"DNS:{site}.localhost", 0)
        for ext in ("crt", "key"):
            nginx_mounts.append(f"{CERTS}/{site}.{ext}:/run/{site}.{ext}:ro")
    fixed(CERTS / "data.crt", (SECRETS / "data-ca.crt").read_bytes(), 0o644)
    fixed(CERTS / "trust.pem", (CERTS / "ca.crt").read_bytes() + (SECRETS / "data-ca.crt").read_bytes(), 0o644)
    fixed(CONFIG / "edge.conf", ingress())
    services = {app: application(app, release, images) for app in APPS}
    services["edge"] = dict(image=request["images"]["nginx"], volumes=nginx_mounts,
                            ports=["127.0.0.1:18443:18443"], depends_on=list(SITES.values()), restart="unless-stopped",
                            networks={"backend": {"aliases": [s + ".localhost" for s in SITES]}})
    path = CONFIG / "apps.json"
    spec = {"services": services, "networks": {"backend": {}, "clients": {"external": True, "name": NETWORK}}}
    fixed(path, json.dumps(spec).encode())
    compose(path, "config", "-q")
    for app in ("iam", "file"):
        print("stage=migrate-" + app, flush=True)
        if required[app]:
            migrate(app, images["Nexus.DbMigrator"])
            require(not pending(request, app))
    print("stage=start", flush=True)
    compose(path, "up", "-d", "--pull", "never")
    check_sites(path)
    fixed(installed, source.encode())
    print("ca=" + __import__("base64").b64encode((CERTS / "ca.crt").read_bytes()).decode())


def check_sites(path: Path) -> None:
    for site in SITES:
        print("stage=" + site, flush=True)
        url = webroot(site) + (".well-known/openid-configuration" if site == "sso" else "")
        run("curl", "-qfsS", "--retry", "30", "--retry-delay", "3", "--retry-all-errors",
            "--max-time", "5", "--cacert", str(CERTS / "ca.crt"), url)
    require(len(compose(path, "ps", "--status", "running", "-q").splitlines()) == 7)
