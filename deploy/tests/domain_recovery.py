"""Offline rehearsal only. No cloud configuration or persistent credentials."""
import fcntl
import hashlib
import json
import logging
import secrets
import shutil
import subprocess
import sys
import socket
import ssl
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from types import MappingProxyType

from domain_sso import DEPLOY, RUNTIME, Sites, docker, published
from domain_entry_integration import IMAGE, NAMES, site_ssh
from cloud_apps import PROJECT, SITES, SITES_DIR, check_container, check_site_content, ingress
from private_site import BIND, verify_sites


@contextmanager
def maintenance(root):
    with (root / "state/deployment.lock").open("a") as lock, (root / "releases/.receive-lock").open("a") as upload:
        for handle in (lock, upload):
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        yield


def drain(container):
    docker("kill", "--signal=QUIT", container)
    if docker("wait", container) != "0":
        raise RuntimeError("Private entrance failed to drain")


class Rehearsal(Sites):
    def site_dir(self, app):
        return self.root / "sites" / app

    def freeze_release(self):
        self.release = self.root / "releases"
        self.release.mkdir()
        expected = {}
        for app in SITES_DIR.values():
            source = super().site_dir(app)
            index = self.release / app / "index.html"
            index.parent.mkdir()
            shutil.copyfile(source / "index.html", index)
            index.chmod(0o400)
            expected[app] = hashlib.sha256(index.read_bytes()).hexdigest()
            shutil.copytree(source, self.site_dir(app))
        self.indexes = MappingProxyType(expected)
        self.assemblies = MappingProxyType({
            project: tuple(sorted((dll.name, hashlib.sha256(dll.read_bytes()).hexdigest())
                                  for dll in published(project).glob("Nexus.*.dll")))
            for project in set(PROJECT.values())
        })
        self.image = docker("image", "inspect", "-f", "{{.Id}}", RUNTIME)

    def check_host(self, name, container, mode):
        project = PROJECT[name]
        actual = json.loads(docker("inspect", container))[0]
        check_container(name, actual, self.root / "sites", RUNTIME, self.image, mode)
        [archive] = [m for m in actual["Mounts"] if m["Destination"] == "/run/app.tar"]
        if archive["RW"] or archive["Source"] != str(self.root / (project + ".tar")):
            raise ValueError("Unexpected application archive")
        sums = docker("exec", container, "sh", "-ec", "sha256sum Nexus.*.dll")
        observed = tuple(sorted((file, digest) for digest, file in (row.split() for row in sums.splitlines())))
        if not observed or observed != self.assemblies[project]:
            raise ValueError("Unexpected assembly version")
        args = docker("exec", container, "cat", "/proc/1/cmdline").split("\0")
        if not actual["State"]["Running"] or args[:2] != ["dotnet", project + ".dll"]:
            raise ValueError("Unexpected host process")
        if name in SITES_DIR:
            app = SITES_DIR[name]
            expected = self.indexes[app]
            if (hashlib.sha256((self.release / app / "index.html").read_bytes()).hexdigest() != expected
                    or docker("exec", container, "sha256sum", "/www/index.html").split()[0] != expected):
                raise ValueError("Unexpected site version")

    def prepare(self):
        self.freeze_release()
        super().prepare()
        (self.root / "state").mkdir()

        # Only callback statuses are logged, including on the private side.
        logging = b"""error_log /dev/stderr crit;
    log_format logout '$server_name $request_method /bff/backchannel-logout $status';
    map $uri $callback { default 0; /bff/backchannel-logout 1; }
    access_log /dev/stdout logout if=$callback;"""
        (self.root / "private.conf").write_bytes(ingress().replace(b"access_log off;", logging))
        (self.root / "private-ca.crt").write_bytes(self.browser_ca.read_bytes())
        front = self.network + "-ssh"
        docker("network", "create", front)
        self.stack.callback(docker, "network", "rm", front)
        self.recovery, self.ssh_port = site_ssh(self.stack, self.root, front, BIND)
        self.users, self.user_port = site_ssh(self.stack, self.root / "state", front)
        docker("network", "connect", self.network, self.users)
        self.stack.callback(self.phase.close)

    def private_edge(self, sshd):
        edge = docker("run", "--pull=never", "-d", "--network", "container:" + sshd, *self.mounts,
                      "--entrypoint", "nginx", IMAGE, "-g", "daemon off;")
        self.phase.callback(docker, "rm", "-fv", edge)
        return edge

    def expose(self, aliases, mounts, target, config):
        self.mounts = mounts
        if not self.private:
            super().expose(aliases, mounts, target, config)
            return
        docker("network", "connect", *aliases, self.network, self.recovery)
        self.phase.callback(docker, "network", "disconnect", self.network, self.recovery)
        self.edge = self.private_edge(self.recovery)
        self.port = self.ssh_port

    def check_release(self):
        mode = "private" if self.private else "domain"
        with ThreadPoolExecutor(max_workers=len(PROJECT)) as pool:
            list(pool.map(lambda name: self.check_host(name, self.services[name], mode), PROJECT))
        if self.private:
            verify_sites(self.root)
        for host in ([s + ".localhost" for s in SITES] if self.private else NAMES):
            folder = host.split(".")[0] if self.private else "entry/isolated"
            leaf = ssl.PEM_cert_to_DER_cert((self.root / folder / "fullchain.pem").read_text())
            with socket.create_connection(("127.0.0.1", self.port), 30) as raw, \
                    self.context.wrap_socket(raw, server_hostname=host) as tls:
                if tls.getpeercert(binary_form=True) != leaf:
                    raise ValueError("Unexpected certificate")
        check_site_content(self.release, mode, self.browser_ca, self.port)
        print(mode, "six hosts, mounts, certificates, issuer, endpoints and three sites verified", flush=True)

    def baseline(self):
        self.browser("prepare", "domain_recovery.cjs")
        self.user_edge = self.private_edge(self.users)

    @contextmanager
    def operator(self):
        profile = self.root / secrets.token_hex(8)
        subprocess.run([sys.executable, "-I", "-B", "-S", DEPLOY / "firefox_profile.py",
                        profile, self.browser_ca], check=True)
        setup = dict(current=self.credentials["current"], private=True, stage="operator",
                     state=str(self.root / "baseline.json"), port=self.ssh_port)
        with subprocess.Popen(["node", DEPLOY / "tests/domain_recovery.cjs", profile],
                              stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True) as process:
            def send(command):
                process.stdin.write(command + "\n")
                process.stdin.flush()
                for line in process.stdout:
                    if line.strip() == "ready":
                        return
                    if line.strip() == "failed":
                        break
                    print(line, end="", flush=True)
                raise RuntimeError("IAM registration operation failed")

            try:
                send(json.dumps(setup))
                yield send
            finally:
                process.stdin.close()
                try:
                    process.wait(timeout=60)
                except subprocess.TimeoutExpired:
                    process.kill()

    def verify(self):
        self.check_release()
        before = docker("logs", self.edge).splitlines()
        self.browser("verify", "domain_recovery.cjs")
        logs = docker("logs", self.edge).splitlines()[len(before):]
        suffix = ".localhost" if self.private else ".nekopang.site"
        expected = [site + suffix + " POST /bff/backchannel-logout 200" for site in ("file", "iam")]
        if sorted(logs) != expected:
            raise RuntimeError("Missing logout receipt")
        print("Original identity, permissions, versions and both logout callbacks verified", flush=True)

    def prove_write(self):
        port = self.port
        try:
            self.port = self.user_port
            self.browser("write", "domain_recovery.cjs")
        finally:
            self.port = port

    def resume(self):
        with maintenance(self.root):
            self.verify()
            self.user_edge = self.private_edge(self.users)

    def admit_domain(self):
        # No user listener exists while the operator is checking the candidate.
        edge = docker("create", "--pull=never", "--network", self.network + "-front", *self.mounts,
                      "-p", "127.0.0.1::443", "--entrypoint", "nginx", IMAGE,
                      "-c", "/entry/isolated/nginx.conf", "-g", "daemon off;")
        self.phase.callback(docker, "rm", "-fv", edge)
        docker("network", "connect", self.network, edge)
        docker("start", edge)
        port = int(docker("port", edge, "443/tcp").split(":")[-1])
        check_site_content(self.release, "domain", self.browser_ca, port)
        self.user_edge = edge
        self.user_port = port

    def cutover(self, fault=None):
        if fault not in (None, "registration", "recheck", "entry"):
            raise ValueError("Unexpected scenario")
        with maintenance(self.root):
            self.check_release()
            with self.operator() as change:
                drain(self.user_edge)
                try:
                    change("apply")
                    if fault in ("registration", "recheck"):
                        raise InterruptedError("After IAM registration")
                    self.switch(False)
                    if fault == "entry":
                        self.check_release()
                        raise InterruptedError("After switching the entrance")
                    self.verify()
                    self.admit_domain()
                    return {"ok": True, "stage": "verified", "access": "domain"}
                except Exception as error:
                    try:
                        if not self.private:
                            candidate = self.port
                            self.switch(True)
                            with socket.socket() as probe:
                                probe.settimeout(5)
                                if probe.connect_ex(("127.0.0.1", candidate)) == 0:
                                    raise RuntimeError("Candidate listener remained open")
                            print("Candidate closed, private services restarted", flush=True)
                        change("restore")
                        if fault == "recheck":
                            # Change only the isolated serving copy. Keep the reference sealed.
                            (self.site_dir("file-admin") / "index.html").write_bytes(b"stale")
                        self.verify()
                        self.user_edge = self.private_edge(self.users)
                    except Exception as recovery:
                        logging.getLogger("recovery").error("stage=%s recovery=closed", fault)
                        if fault != "recheck" or str(recovery) != "Unexpected site version":
                            raise
                        return {"ok": False, "stage": fault, "access": "maintenance"}
                    if not isinstance(error, InterruptedError):
                        raise
                    return {"ok": False, "stage": fault, "access": "private"}
