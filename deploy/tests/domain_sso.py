"""Explicit, offline, single-use three-site fixture. Run directly after building the sites and hosts."""
import hashlib
import json
import os
import secrets
import ssl
import subprocess
import sys
import tarfile
import time
from concurrent.futures import ThreadPoolExecutor
from contextlib import ExitStack
from pathlib import Path
from tempfile import TemporaryDirectory

from domain_entry_integration import DEPLOY, NAMES, IMAGE, authority, issue, request
from cloud_apps import SITES, PROJECT, ingress, webroot
from domain_entry import render

ROOT = Path(os.environ.get("NEXUS_SITE_BUILD_ROOT", DEPLOY.parent)).resolve()
RUNTIME = "mcr.microsoft.com/dotnet/aspnet:10.0"


def docker(*args):
    return subprocess.check_output(["docker", *args], timeout=2400).decode().strip()


def password():
    return "Az9!" + secrets.token_hex(20)


def published(project):
    area = "gateways" if project == "Nexus.WebGateway" else "services"
    path = ROOT / "aspnet-core" / area / "src" / project / "bin/Debug/net10.0"
    if not (path / (project + ".dll")).is_file():
        raise FileNotFoundError(path)
    return path


class Sites:
    def __init__(self, stack):
        self.root = Path(stack.enter_context(TemporaryDirectory()))
        self.network = "nexus-sso-" + secrets.token_hex(6)
        self.stack = stack
        self.client = {site: password() for site in ("iam", "file")}
        self.gateway = password()
        self.credentials = dict(initial=password(), current=password(), reader=password())
        self.keys = {}
        self.browser_ca = self.root / "browser/ca.pem"

    def start(self, stack, *args):
        container = docker("run", "--pull=never", "-d", "--network", self.network, *args)
        stack.callback(docker, "rm", "-fv", container)
        return container

    def environment(self, env):
        path = self.root / secrets.token_hex(8)
        with path.open("x") as stream:
            stream.writelines(f"{k}={v}\n" for k, v in env.items())
        return ["--env-file", str(path)]

    def runtime(self, project, *args):
        # Single sequential read across the macOS bind mount. Keep uncompressed DLLs in tmpfs.
        archive = self.root / (project + ".tar")
        return ["--tmpfs", "/app:rw,exec,size=192m", "-v", f"{archive}:/run/app.tar:ro",
                "-w", "/app", RUNTIME, "sh", "-ec", 'tar -xf /run/app.tar; exec dotnet "$@"',
                "host", project + ".dll", *args]

    def copy_outputs(self):
        for project in sorted(set(PROJECT.values()) | {"Nexus.DbMigrator"}):
            path = published(project)
            with tarfile.open(self.root / (project + ".tar"), "w") as bundle:
                for file in path.iterdir():
                    if file.name == "runtimes":
                        for platform in ("linux-x64", "unix", "linux"):
                            if (file / platform).exists():
                                bundle.add(file / platform, f"runtimes/{platform}")
                    elif file.is_file() and file.suffix in (".json", ".dll"):
                        bundle.add(file, file.name)

    def prepare(self):
        for project in set(PROJECT.values()) | {"Nexus.DbMigrator"}:
            published(project)
        for site in ("iam-admin", "file-admin", "sso"):
            if not (ROOT / "apps" / site / "dist/index.html").is_file():
                raise FileNotFoundError(site)
        self.copy_outputs()
        authority(self.root / "browser")
        authority(self.root / "internal")
        self.ca = self.root / "internal/ca.pem"
        (self.root / "trust.pem").write_bytes(self.ca.read_bytes() + self.browser_ca.read_bytes())
        self.context = ssl.create_default_context(cafile=str(self.browser_ca))
        for site in SITES:
            issue(self.root / site, self.root / "browser", site + ".localhost")
        candidate = self.root / "entry/isolated"
        candidate.parent.mkdir()
        issue(candidate, self.root / "browser", *NAMES)
        (candidate / "upstream-ca.pem").write_bytes(self.ca.read_bytes())
        (candidate / "nginx.conf").write_bytes(render("isolated"))
        (self.root / "private.conf").write_bytes(ingress())
        docker("network", "create", "--internal", self.network)
        self.stack.callback(docker, "network", "rm", self.network)
        db = password()
        pg = self.start(self.stack, "--network-alias", "db", "--tmpfs", "/var/lib/postgresql/data:rw,size=512m", *self.environment({"POSTGRES_PASSWORD": db}),
                        "postgres:16-alpine")
        self.start(self.stack, "--network-alias", "cache", "--tmpfs", "/data:rw,size=128m", "redis:7-alpine")
        self.phase = self.stack.enter_context(ExitStack())
        docker("exec", pg, "sh", "-ec",
               "until pg_isready -h 127.0.0.1 -U postgres; do sleep 1; done; "
               "createdb -U postgres iam; createdb -U postgres file")
        self.db = f"Host=db;Timeout=600;Command Timeout=600;GSS Encryption Mode=Disable;Username=postgres;Password={db};Database="
        seed = {"ConnectionStrings__Default": self.db + "iam", "AdminPassword": self.credentials["initial"],
                "IAM__Home": webroot("iam"), "File__Home": webroot("file"),
                "IAM__Secret": self.client["iam"], "File__Secret": self.client["file"]}
        self.migrate(seed)
        self.migrate({"ConnectionStrings__File": self.db + "file"}, "file")

    def migrate(self, env, *args):
        project = "Nexus.DbMigrator"
        print("Initialize empty database", "file" if args else "iam", flush=True)
        env["DOTNET_PROCESSOR_COUNT"] = "2"
        with ExitStack() as temp:
            job = self.start(temp, *self.environment(env), *self.runtime(project, *args))
            if docker("wait", job) != "0":
                raise RuntimeError("Empty database initialization failed")

    def key(self, name, env, mounts, prefix):
        folder = self.root / name
        if name not in self.keys:
            self.keys[name] = password()
            if name in PROJECT:
                issue(folder, self.root / "internal", name)
            else:
                folder.mkdir()
                subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "2",
                                "-subj", "/CN=" + name, "-keyout", folder / "privkey.pem",
                                "-out", folder / "fullchain.pem"], stderr=subprocess.DEVNULL, check=True)
            subprocess.run(["openssl", "pkcs12", "-export", "-out", folder / "server.pfx",
                            "-in", folder / "fullchain.pem", "-inkey", folder / "privkey.pem", "-passout", "stdin"],
                           input=(self.keys[name] + "\n").encode(), check=True)
        mounts.extend(["-v", f"{folder}/server.pfx:/run/{name}.pfx:ro"])
        env[prefix + ("__Path" if name in PROJECT else "")] = f"/run/{name}.pfx"
        env[prefix + ("__Password" if name in PROJECT else "Password")] = self.keys[name]

    def site_dir(self, app):
        return ROOT / "apps" / app / "dist"

    def service(self, name):
        project = PROJECT[name]
        env = dict(DOTNET_ENVIRONMENT="CloudDev", ASPNETCORE_ENVIRONMENT="CloudDev",
                   Issuer=self.home("sso"), DOTNET_PROCESSOR_COUNT="2", SSL_CERT_FILE="/run/trust.pem")
        mounts = ["-v", f"{self.root}/trust.pem:/run/trust.pem:ro"]
        args = []
        if name != "file-worker":
            env["ASPNETCORE_URLS"] = "https://+:8443"
            self.key(name, env, mounts, "Kestrel__Certificates__Default")
        if name in SITES.values():
            ring = self.root / (name + "-keys")
            ring.mkdir(exist_ok=True)
            env["Nexus__DataProtection__KeyDirectory"] = "/keys"
            self.key(name + "-ring", env, mounts, "Nexus__DataProtection__KeyCertificate")
            site = "sso" if name == "auth-server" else name.split("-")[0] + "-admin"
            mounts.extend(["-v", f"{ring}:/keys", "-v", f"{self.site_dir(site)}:/www:ro"])
            args.append("--webroot=/www")
        if name == "auth-server":
            for label in ("Signing", "Encryption"):
                self.key(label.lower(), env, mounts, label + "Certificate")
        if name.endswith("-gateway"):
            site = name.split("-")[0]
            code = "IAM" if site == "iam" else "File"
            env.update({"Site": code, code + "__Home": self.home(site), code + "__Secret": self.client[site],
                        code + "__Api": f"https://{site}-api:8443/", "ConnectionStrings__Redis": (
                            "cache:6379,connectTimeout=30000,syncTimeout=30000,asyncTimeout=30000")})
            if site == "iam":
                env["IAM__GatewayCredential"] = self.gateway
        elif name.startswith("file-"):
            (self.root / "files").mkdir(exist_ok=True)
            mounts.extend(["-v", f"{self.root}/files:/files"])
            env.update(ConnectionStrings__File=self.db + "file", File__DiskRoot="/files")
        else:
            env["ConnectionStrings__Default"] = self.db + "iam"
            if name == "iam-api":
                env["Authorization__Gateway__Sha256"] = hashlib.sha256(self.gateway.encode()).hexdigest()
        return self.start(self.phase, "--network-alias", name, *self.environment(env), *mounts,
                          *self.runtime(project, *args))

    def home(self, site):
        return webroot(site, "private" if self.private else "domain")

    def expose(self, aliases, mounts, target, config):
        front = self.network + "-front"
        docker("network", "create", front)
        self.phase.callback(docker, "network", "rm", front)
        self.edge = docker("create", "--pull=never", "--network", front, *mounts,
                           "-p", f"127.0.0.1::{target}", "--entrypoint", "nginx", IMAGE,
                           "-c", config, "-g", "daemon off;")
        self.phase.callback(docker, "rm", "-fv", self.edge)
        docker("network", "connect", *aliases, self.network, self.edge)
        docker("start", self.edge)
        self.port = int(docker("port", self.edge, str(target) + "/tcp").split(":")[-1])

    def switch(self, private):
        self.phase.close()
        print("Starting", "private" if private else "domain", "services", flush=True)
        self.private = private
        with ThreadPoolExecutor(max_workers=len(PROJECT)) as pool:
            self.services = dict(zip(PROJECT, pool.map(self.service, PROJECT)))
        self.open_edge()

    def open_edge(self):
        private = self.private
        aliases = []
        if private:
            target = 18443
            config = "/etc/nginx/nginx.conf"
            mounts = ["-v", f"{self.root}/private.conf:{config}:ro", "-v", f"{self.ca}:/run/ca.pem:ro"]
            for site in SITES:
                aliases += ["--alias", site + ".localhost"]
                mounts += ["-v", f"{self.root}/{site}/fullchain.pem:/run/{site}.crt:ro",
                           "-v", f"{self.root}/{site}/privkey.pem:/run/{site}.key:ro"]
        else:
            target = 443
            config = "/entry/isolated/nginx.conf"
            mounts = ["-v", f"{self.root}/entry:/entry:ro"]
            for host in NAMES:
                aliases += ["--alias", host]
        self.expose(aliases, mounts, target, config)
        self.ready()
        if not private:
            for path in ("/icons/File.svg", "/icons/IAM.svg"):
                if request(NAMES[1], path, port=self.port, context=self.context)[0] != 200:
                    raise AssertionError("SSO logo unavailable")
            for method, path in (("GET", "/icons/other.svg"), ("POST", "/icons/IAM.svg")):
                if request(NAMES[1], path, method, port=self.port, context=self.context)[0] != 403:
                    raise AssertionError("SSO static boundary")

    def ready(self):
        # Kestrel can serve index.html before Redis and OIDC discovery are ready.
        # Browser administration readiness is checked separately before business assertions.
        def probe(site):
            path, expected = ((".well-known/openid-configuration", "200")
                              if site == "sso" else ("bff/login", "302"))
            deadline = time.monotonic() + 1200
            while time.monotonic() < deadline:
                result = subprocess.run([
                    "curl", "-qs", "--max-time", "75", "--noproxy", "*", "--cacert", self.browser_ca,
                    "--connect-to", f"::127.0.0.1:{self.port}", "-o", os.devnull,
                    "-w", "%{http_code}", self.home(site) + path,
                ], stdout=subprocess.PIPE, text=True)
                if result.returncode == 0 and result.stdout == expected:
                    return
                if result.returncode == 60:
                    raise RuntimeError(site + " TLS verification failed")
                time.sleep(3)
            raise RuntimeError(site + " unavailable")

        with ThreadPoolExecutor(max_workers=len(SITES)) as pool:
            list(pool.map(probe, SITES))
        states = docker("inspect", "-f", "{{.State.Status}}", *self.services.values()).splitlines()
        if states != ["running"] * len(self.services):
            raise RuntimeError("service unavailable")

    def check_receipts(self, rounds):
        lines = docker("logs", self.edge).splitlines()
        for site in ("iam", "file"):
            receipt = f"{site}.nekopang.site POST /bff/backchannel-logout 200"
            if lines.count(receipt) != rounds:
                raise AssertionError(site + " logout receipt")
        if len(lines) != 2 * rounds:
            raise AssertionError("unexpected logout requests")
        print("Both HTTPS callbacks returned 200", flush=True)

    def browser(self, stage, script="domain_sso.cjs"):
        profile = self.root / secrets.token_hex(8)
        subprocess.run([sys.executable, "-I", "-B", "-S", DEPLOY / "firefox_profile.py",
                        profile, self.browser_ca], check=True)
        data = dict(current=self.credentials["current"], reader=self.credentials["reader"],
                    initial=self.credentials["initial"] if stage == "prepare" else None,
                    stage=stage, state=str(self.root / "baseline.json"),
                    private=self.private, ca=self.browser_ca.read_text(),
                    port=self.port)
        subprocess.run(["node", DEPLOY / "tests" / script, profile],
                       input=json.dumps(data).encode(), check=True, timeout=3600,
                       env=dict(os.environ, NEXUS_SITE_BUILD_ROOT=str(ROOT)))


if __name__ == "__main__":
    with ExitStack() as resources:
        sites = Sites(resources)
        sites.prepare()
        sites.switch(True)
        sites.browser("prepare")
        sites.switch(False)
        sites.browser("iam")
        sites.check_receipts(1)
        sites.browser("file")
        sites.check_receipts(2)
