"""Explicit integration suite. Requires local Docker. Never resolves a site via public DNS."""
import hashlib
import http.client
import json
import secrets
import socket
import socketserver
import ssl
import subprocess
import sys
import threading
import time
import unittest
from contextlib import ExitStack
from pathlib import Path
from tempfile import TemporaryDirectory

DEPLOY = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(DEPLOY))
NAMES = ("nekopang.site", "sso.nekopang.site", "iam.nekopang.site", "file.nekopang.site")
INDEXES = {host: hashlib.sha256(content).hexdigest() for host, content in
           zip(NAMES[1:], (b"auth-server", b"iam-gateway", b"file-gateway"))}
IMAGE = json.loads((DEPLOY / "inventory/cloud-images.json").read_text())["nginx"].split("/")[-1]


def docker(*args: str) -> str:
    return subprocess.check_output(["docker", *args], timeout=240).decode().strip()


def issue(folder: Path, ca: Path, *names: str) -> None:
    folder.mkdir(exist_ok=True)
    key = folder / "privkey.pem"
    subprocess.run(["openssl", "req", "-new", "-newkey", "ec", "-pkeyopt", "ec_paramgen_curve:P-256",
                    "-nodes", "-keyout", key, "-subj", "/CN=" + names[0],
                    "-addext", "subjectAltName=" + ",".join("DNS:" + name for name in names),
                    "-out", folder / "request"], check=True, stderr=subprocess.DEVNULL)
    subprocess.run(["openssl", "x509", "-req", "-in", folder / "request", "-CA", ca / "ca.pem",
                    "-CAkey", ca / "key", "-copy_extensions", "copy", "-days", "2",
                    "-out", folder / "fullchain.pem"], check=True, stderr=subprocess.DEVNULL)
    key.chmod(0o600)
    (folder / "request").unlink()


def authority(ca: Path) -> None:
    ca.mkdir()
    subprocess.run(["openssl", "req", "-new", "-x509", "-days", "3", "-newkey", "ec", "-nodes",
                    "-pkeyopt", "ec_paramgen_curve:P-256", "-subj", "/CN=Nexus Test CA",
                    "-addext", "basicConstraints=critical,CA:true",
                    "-keyout", ca / "key", "-out", ca / "ca.pem"], check=True, stderr=subprocess.DEVNULL)


def site_ssh(stack, directory, network, bind=("127.0.0.1", 0)):
    """Keep the SSH endpoint and its pinned identity independent of the current Nginx process."""
    from cloud_host import site_grant
    from preflight import pinned_command
    from private_site import Loopback

    sshd = docker("run", "--pull=never", "-d", "--network", network, "-p", "127.0.0.1::22", "nexus-entry-ssh:offline", "sh", "-ec",
                      "ssh-keygen -q -t ed25519 -f /etc/ssh/ssh_host_ed25519_key -N ''; "
                      "exec /usr/sbin/sshd -D -e -o MaxStartups=100 -o PasswordAuthentication=no -o PermitRootLogin=no")
    stack.callback(docker, "rm", "-fv", sshd)
    key = directory / "site"
    subprocess.check_call(["ssh-keygen", "-q", "-t", "ed25519", "-f", key, "-N", ""])
    address = docker("inspect", "-f", "{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}", sshd)
    gateway = docker("inspect", "-f", "{{range .NetworkSettings.Networks}}{{.Gateway}}{{end}}", sshd)
    public = " ".join(key.with_suffix(".pub").read_text().split()[:2])
    subprocess.run(["docker", "exec", "-i", sshd, "sh", "-ec",
                    "umask 077; cat >/home/ubuntu/.ssh/authorized_keys; chown ubuntu /home/ubuntu/.ssh/authorized_keys"],
                   input=site_grant(gateway, public).encode(), check=True)
    target = dict(address="127.0.0.1", port=int(docker("port", sshd, "22/tcp").split(":")[-1]),
                  private=address, user="ubuntu", key=str(key),
                  fingerprint=docker("exec", sshd, "ssh-keygen", "-lf", "/etc/ssh/ssh_host_ed25519_key.pub").split()[1])

    command = stack.enter_context(pinned_command(target, gateway))

    class Channel(socketserver.BaseRequestHandler):
        def handle(self):
            subprocess.run([*command, "site"], stdin=self.request, stdout=self.request,
                           stderr=subprocess.DEVNULL, timeout=900)

    tunnel = stack.enter_context(Loopback(bind, Channel))
    threading.Thread(target=tunnel.serve_forever, daemon=True).start()
    stack.callback(tunnel.shutdown)
    return sshd, tunnel.server_address[1]


class Entry(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.stack = ExitStack()
        cls.addClassCleanup(cls.stack.close)
        cls.root = Path(cls.stack.enter_context(TemporaryDirectory()))
        cls.entry = cls.root / "entry"
        cls.entry.mkdir()
        cls.network = "nexus-entry-" + secrets.token_hex(6)
        docker("network", "create", cls.network)
        cls.stack.callback(docker, "network", "rm", cls.network)

    @classmethod
    def start(cls, *args):
        container = docker("run", "--pull=never", "-d", "--network", cls.network, *args)
        cls.stack.callback(docker, "rm", "-f", container)
        cls.stack.callback(cls.diagnostics, container)
        return container

    @staticmethod
    def diagnostics(container):
        if docker("inspect", "-f", "{{.State.Status}}", container) != "running":
            print(docker("logs", container))

    @classmethod
    def backends(cls):
        directory = cls.root / "upstreams"
        directory.mkdir()
        config = "events {} http { access_log off; server { listen 8443 ssl default_server; ssl_reject_handshake on; }"
        aliases = []
        for name, site in zip(("auth-server", "iam-gateway", "file-gateway"), ("sso", "iam", "file")):
            aliases += ["--network-alias", name]
            issue(directory / name, cls.root / "backend", name)
            config += f"""
            server {{
                listen 8443 ssl;
                server_name {name} {site}.nekopang.site {site}.localhost;
                if ($ssl_server_name != "{name}") {{ return 403; }}
                ssl_certificate /sites/{name}/fullchain.pem;
                ssl_certificate_key /sites/{name}/privkey.pem;
                add_header Download '$http_range|$http_if_range';
                add_header Length $http_content_length;
                add_header Seen '$http_host|$http_origin|$http_x_forwarded_proto|$http_x_nexus_csrf|$http_x_csrf_token';
                add_header Address $http_x_forwarded_for;
                add_header Spoof '$http_forwarded|$http_x_forwarded_host|$http_x_real_ip|$http_x_forwarded_port|$http_x_nexus_subject_proof';
                default_type text/html;
                return 200 '{name}';
            }}
            """
        (directory / "nginx.conf").write_text(config + "}")
        cls.upstreams = cls.start(*aliases, "-v", f"{directory}:/sites:ro", "--entrypoint", "nginx",
                                    IMAGE, "-c", "/sites/nginx.conf", "-g", "daemon off;")

class Challenge(Entry):
    def test_challenge_only(self):
        import domain_entry
        entry = self.entry
        folder = entry / "webroot/.well-known/acme-challenge"
        folder.mkdir(parents=True)
        (folder / "abc-123").write_text("sample")
        (entry / "nginx.conf").write_bytes(domain_entry.challenge())
        edge = self.start("-v", f"{entry}:/entry:ro", "-p", "127.0.0.1::80",
                          "--entrypoint", "nginx", IMAGE, "-c", "/entry/nginx.conf", "-g", "daemon off;")
        port = int(docker("port", edge, "80/tcp").split(":")[-1])
        path = "/.well-known/acme-challenge/abc-123"
        for host in NAMES:
            self.assertEqual((200, b"sample"), request(host, path, port=port)[:2])
            self.assertEqual(403, request(host, "/", port=port)[0])
            self.assertEqual(403, request(host, path, "POST", port=port)[0])
        for host in ("127.0.0.1", "other.invalid", "iam.nekopang.site:443"):
            self.assertEqual(403, request(host, path, port=port)[0])


class Domains(Entry):
    @classmethod
    def setUpClass(cls):
        super().setUpClass()
        import domain_entry
        authority(cls.root / "browser")
        authority(cls.root / "backend")
        cls.context = ssl.create_default_context(cafile=str(cls.root / "browser/ca.pem"))
        candidate = cls.entry / "v1"
        issue(candidate, cls.root / "browser", *NAMES)
        (candidate / "upstream-ca.pem").write_bytes((cls.root / "backend/ca.pem").read_bytes())
        (candidate / "nginx.conf").write_bytes(domain_entry.render("v1"))
        cls.entry.joinpath("current").symlink_to("v1")
        cls.backends()
        cls.edge = cls.start("-v", f"{cls.entry}:/entry:ro", "-p", "127.0.0.1:443:443",
                               "-p", "127.0.0.1::80", "--entrypoint", "nginx", IMAGE,
                               "-c", "/entry/current/nginx.conf", "-g", "daemon off;")
        cls.http = int(docker("port", cls.edge, "80/tcp").split(":")[-1])

    def test_candidate_rejects_iam_serving_file_over_valid_tls(self):
        import domain_entry
        (self.root / "state").mkdir(exist_ok=True)
        before = (self.entry / "current").resolve()
        candidate = self.entry / "wrong-body"
        issue(candidate, self.root / "browser", *NAMES)
        (candidate / "upstream-ca.pem").write_bytes((self.root / "backend/ca.pem").read_bytes())
        (candidate / "nginx.conf").write_bytes(domain_entry.render("wrong-body"))

        # Only the shadow ingress uses this network. Keep the IAM certificate and SNI intact.
        network = self.network + "-candidate"
        docker("network", "create", network)
        self.addCleanup(docker, "network", "rm", network)
        directory = self.root / "upstreams"
        config = (directory / "nginx.conf").read_text().replace("return 200 'iam-gateway'", "return 200 'file-gateway'")
        (directory / "wrong.conf").write_text(config)
        wrong = docker("run", "--pull=never", "-d", "--network", network,
                       "--network-alias", "auth-server", "--network-alias", "iam-gateway",
                       "--network-alias", "file-gateway", "-v", f"{directory}:/sites:ro", "--entrypoint", "nginx",
                       IMAGE, "-c", "/sites/wrong.conf", "-g", "daemon off;")
        self.addCleanup(docker, "rm", "-f", wrong)
        gate = domain_entry.Gate(self.root, network, self.edge, self.root / "browser/ca.pem", INDEXES)
        with self.assertRaisesRegex(ValueError, "iam.*首页"):
            gate.check("wrong-body")
        with self.assertRaisesRegex(ValueError, "stage=candidate recovery=retained"):
            gate.activate("wrong-body")
        self.assertEqual(before, (self.entry / "current").resolve())
        self.test_domains()

    def test_candidate(self):
        import domain_entry
        (self.root / "state").mkdir(exist_ok=True)
        gate = domain_entry.Gate(self.root, self.network, self.edge, self.root / "browser/ca.pem", INDEXES)
        for version in ("wrong-site", "wrong-key", "wrong-upstream", "wrong-host", "v2"):
            directory = self.entry / version
            issue(directory, self.root / "browser", *(NAMES[:2] if version == "wrong-host" else NAMES))
            ca = "browser" if version == "wrong-upstream" else "backend"
            (directory / "upstream-ca.pem").write_bytes((self.root / ca / "ca.pem").read_bytes())
            config = domain_entry.render(version)
            if version == "wrong-site":
                config = config.replace(b"iam-gateway", b"file-gateway")
            if version == "wrong-key":
                (directory / "privkey.pem").write_bytes((self.entry / "v1/privkey.pem").read_bytes())
            (directory / "nginx.conf").write_bytes(config)
            if version == "v2":
                gate.activate(version)
            else:
                with self.assertRaises(ValueError, msg=version):
                    gate.activate(version)
            current = "v2" if version == "v2" else "v1"
            self.assertEqual(current, (self.entry / "current").resolve().name)
            for host in NAMES:
                with socket.create_connection(("127.0.0.1", 443)) as sock:
                    with self.context.wrap_socket(sock, server_hostname=host) as tls:
                        actual = tls.getpeercert(binary_form=True)
                expected = (self.entry / current / "fullchain.pem").read_text()
                self.assertEqual(ssl.PEM_cert_to_DER_cert(expected), actual)
            self.test_domains()

    def test_file_transfer(self):
        path = "/api/file/files"
        _, _, headers = request(NAMES[3], path + "/id/download", context=self.context,
                                headers={"Range": "bytes=0-4", "If-Range": '"v1"'})
        self.assertEqual('bytes=0-4|"v1"', headers["Download"])
        part = "/api/file/uploads/ac316154-cb8a-4fb1-b9fd-3f1c7340e4dc/parts/"
        for method, url, expected in (("POST", path, 200), ("PUT", part + "1", 200),
                                      ("PUT", "/api/file/uploads/ab-cd/parts/1", 413),
                                      ("PUT", part + "0", 413), ("POST", part + "1", 413),
                                      ("POST", "/api/file/uploads", 413), ("POST", path + "/other", 413)):
            status, _, headers = request(NAMES[3], url, method, context=self.context, body=b"a" * 1050000)
            self.assertEqual(expected, status, url)
            if expected == 200:
                self.assertEqual("1050000", headers["Length"])

    def test_upload_limit_before_forwarding(self):
        part = "/api/file/uploads/ac316154-cb8a-4fb1-b9fd-3f1c7340e4dc/parts/1"
        for method, path in (("POST", "/api/file/files"), ("PUT", part)):
            status, _, _ = request(NAMES[3], path, method, context=self.context, body=b"x",
                                   headers={"Content-Length": str(32 * 1024 * 1024 + 1)})
            self.assertEqual(413, status, path)
        self.assertEqual(404, request(NAMES[3], "/_upload/api/file/files", "POST", context=self.context)[0])

    def test_backchannel_receipt(self):
        request(NAMES[2], "/bff/backchannel-logout?test=private", "POST", context=self.context)
        output = docker("logs", self.edge)
        self.assertIn("iam.nekopang.site POST /bff/backchannel-logout 200", output)
        self.assertNotIn("private", output)

    def test_private_ssh(self):
        from cloud_apps import ingress
        from private_site import BIND, verify_sites

        directory = self.root / "private"
        directory.mkdir()
        (directory / "nginx.conf").write_bytes(ingress())
        mounts = ["-v", f"{directory}/nginx.conf:/etc/nginx/nginx.conf:ro",
                  "-v", f"{self.root}/backend/ca.pem:/run/ca.pem:ro"]
        (directory / "private-ca.crt").write_bytes((self.root / "browser/ca.pem").read_bytes())
        for site in ("sso", "iam", "file"):
            issue(directory / site, self.root / "browser", site + ".localhost")
            mounts += ["-v", f"{directory}/{site}/fullchain.pem:/run/{site}.crt:ro",
                       "-v", f"{directory}/{site}/privkey.pem:/run/{site}.key:ro"]

        sshd, port = site_ssh(self.stack, directory, self.network, BIND)
        private = docker("run", "--pull=never", "-d", "--network", f"container:{sshd}", *mounts,
                         "--entrypoint", "nginx", IMAGE, "-g", "daemon off;")
        self.stack.callback(docker, "rm", "-f", private)
        verify_sites(directory)
        for host, body in zip(("sso", "iam", "file"), (b"auth-server", b"iam-gateway", b"file-gateway")):
            result = request(host + ".localhost:18443", port=port, sni=host + ".localhost", context=self.context)
            self.assertEqual((200, body), result[:2])
        self.assertEqual("", docker("port", self.upstreams))
        self.assertEqual("", docker("port", private))
        self.test_domains()

    def test_browser(self):
        profile = self.root / "firefox"
        subprocess.run([sys.executable, "-I", "-B", "-S", DEPLOY / "firefox_profile.py",
                        profile, self.root / "browser/ca.pem"], check=True)
        subprocess.run(["node", DEPLOY / "tests/domain_browser.cjs", profile], check=True, timeout=240)

    def test_domains(self):
        status, _, headers = request(NAMES[0], "/?next=https://other.invalid/", context=self.context)
        self.assertEqual(302, status)
        self.assertEqual("https://sso.nekopang.site/", headers["Location"])
        for host, body in zip(NAMES[1:], (b"auth-server", b"iam-gateway", b"file-gateway")):
            self.assertEqual((200, body), request(host, context=self.context)[:2])

    def test_only_matching_hosts_and_navigation(self):
        for host in NAMES:
            self.assertLess(request(host + ":443", sni=host, context=self.context)[0], 400)
            for invalid in ("other.invalid", host + ":80", host + ":8443", "127.0.0.1", *set(NAMES) - {host}):
                self.assertEqual(403, request(invalid, sni=host, context=self.context)[0], (host, invalid))
            status, _, headers = request(host, "/?next=other", port=self.http)
            self.assertEqual(302, status)
            self.assertEqual(f"https://{host}/", headers["Location"])
            for method, path in [("POST", "/"), ("GET", "/connect/authorize"), ("GET", "/bff/callback?code=x"),
                                 ("GET", "/auth/login"), ("GET", "/bff/../?code=x")]:
                self.assertEqual(403, request(host, path, method, port=self.http)[0])
        for host in ("other.invalid", "127.0.0.1"):
            with self.assertRaises(ssl.SSLError):
                request(host, context=self.context)
        for path, method in [("/", "POST"), ("/", "HEAD"), ("/bff/callback", "GET"), ("/a/../", "GET")]:
            self.assertEqual(403, request(NAMES[0], path, method, context=self.context)[0])

    def test_proxy_identity_and_private_routes(self):
        for host in NAMES[1:]:
            headers = {"Origin": f"https://{host}", "X-Nexus-CSRF": "1", "X-CSRF-TOKEN": "token",
                       "X-Forwarded-For": "192.0.2.1", "Forwarded": "proto=http",
                       "X-Forwarded-Host": "other.invalid", "X-Real-IP": "192.0.2.1",
                       "X-Forwarded-Proto": "http", "X-Forwarded-Port": "80",
                       "X-Nexus-Subject-Proof": "untrusted"}
            status, _, response = request(host, context=self.context, headers=headers)
            self.assertEqual(200, status)
            self.assertEqual(f"{host}|https://{host}|https|1|token", response["Seen"])
            self.assertNotIn("192.0.2.1", response["Address"])
            self.assertEqual("||||", response["Spoof"])
            for path in ("/nacos", "/metrics", "/internal/file", "/api/internal", "/health", "/swagger",
                         "/v1/traces", "/api/ops", "/api/file/files" if host != NAMES[3] else "/api/iam/users"):
                self.assertEqual(403, request(host, path, context=self.context)[0], (host, path))
        for host, path in ((NAMES[1], "/.well-known/openid-configuration"), (NAMES[1], "/connect/token"),
                           (NAMES[1], "/auth/session"), (NAMES[2], "/bff/callback?code=test"),
                           (NAMES[2], "/api/iam/users"), (NAMES[3], "/api/file/files")):
            self.assertEqual(200, request(host, path, context=self.context)[0])


def request(host, path="/", method="GET", *, port=443, context=None, sni=None, headers=None, body=None):
    for attempt in range(30):
        connection = http.client.HTTPConnection("127.0.0.1", port, timeout=4)
        try:
            if context:
                sock = socket.create_connection(("127.0.0.1", port), timeout=4)
                connection.sock = context.wrap_socket(sock, server_hostname=sni or host)
            connection.request(method, path, body=body, headers={"Host": host, **(headers or {})})
            response = connection.getresponse()
            return response.status, response.read(), response.headers
        except (ConnectionRefusedError, ConnectionResetError, http.client.RemoteDisconnected, ssl.SSLEOFError):
            if attempt == 29:
                raise
            time.sleep(.1)
        finally:
            connection.close()


if __name__ == "__main__":
    unittest.main()
