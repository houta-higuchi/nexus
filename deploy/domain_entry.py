"""B's domain ingress. Independent of the existing loopback-only private ingress."""
import fcntl
import hashlib
import http.client
import json
import os
import re
import socket
import ssl
import subprocess
import time
from dataclasses import dataclass
from pathlib import Path
from types import MappingProxyType
from typing import Callable, Mapping, Optional

from cloud_apps import APEX, DOMAIN_HOSTS, SITES

LOCK = Path(__file__).with_name("inventory") / "cloud-images.json"
IMAGE = json.loads(LOCK.read_text())["nginx"].split("/")[-1]

HOSTS = (APEX, *DOMAIN_HOSTS.values())


def challenge() -> bytes:
    return _start(False) + b"}\n"


def _start(ready: bool) -> bytes:
    return ("""events {}
http {
    access_log off;
    server_tokens off;
    error_log /dev/stderr crit;
    server { listen 80 default_server; return 403; }
""" + "".join(_http(name, ready) for name in HOSTS)).encode()


def _http(name: str, ready: bool) -> str:
    navigation = "return 403;"
    if ready:
        navigation = rf'if ($request_uri !~ "^/([?].*)?$") {{ return 403; }} return 302 https://{name}/;'
    host = name.replace(".", r"\.")
    return rf"""
    server {{
        listen 80;
        server_name {name};
        if ($http_host !~ "^{host}(:80)?$") {{ return 403; }}
        if ($request_method != GET) {{ return 403; }}
        location ~ ^/\.well-known/acme-challenge/[A-Za-z0-9_-]+$ {{
            root /entry/webroot;
            disable_symlinks on;
        }}
        location / {{ {navigation} }}
    }}
"""


def render(version: str) -> bytes:
    if version in ("current", "webroot") or not re.fullmatch("[A-Za-z0-9_-]+", version):
        raise ValueError("无效入口版本")
    path = "/entry/" + version
    text = _start(True).decode() + f"""
    ssl_certificate {path}/fullchain.pem;
    ssl_certificate_key {path}/privkey.pem;
    proxy_ssl_trusted_certificate {path}/upstream-ca.pem;
    proxy_ssl_server_name on;
    proxy_ssl_verify on;
    proxy_pass_request_headers off;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-For $remote_addr;
    proxy_set_header X-Forwarded-Proto https;
    proxy_set_header Origin $http_origin;
    proxy_set_header User-Agent $http_user_agent;
    proxy_set_header X-Nexus-CSRF $http_x_nexus_csrf;
    proxy_set_header X-CSRF-TOKEN $http_x_csrf_token;
    proxy_set_header Content-Type $http_content_type;
    proxy_set_header Authorization $http_authorization;
    proxy_set_header Cookie $http_cookie;
    proxy_set_header Accept $http_accept;
    proxy_set_header Accept-Language $http_accept_language;
    proxy_set_header Accept-Encoding $http_accept_encoding;
    proxy_set_header Range $http_range;
    proxy_set_header If-Range $http_if_range;
    proxy_http_version 1.1;
    proxy_buffering off;
    client_max_body_size 1m;
    map "$request_method:$uri" $upload {{
        default 0;
        "POST:/api/file/files" 1;
        "~^PUT:/api/file/uploads/[a-fA-F0-9]{{8}}-(?:[a-fA-F0-9]{{4}}-){{3}}[a-fA-F0-9]{{12}}/parts/[1-9][0-9]*$" 1;
    }}
    log_format logout '$server_name $request_method /bff/backchannel-logout $status';
    server {{ listen 443 ssl default_server; ssl_reject_handshake on; return 403; }}
    server {{
        listen 443 ssl;
        server_name {APEX};
        {_authority(APEX)}
        if ($request_method != GET) {{ return 403; }}
        if ($request_uri !~ "^/([?].*)?$") {{ return 403; }}
        location = / {{ return 302 https://{DOMAIN_HOSTS['sso']}/; }}
        location / {{ return 403; }}
    }}
"""
    for site, backend in SITES.items():
        text += f"""
    server {{
        listen 443 ssl;
        server_name {DOMAIN_HOSTS[site]};
        {_authority(DOMAIN_HOSTS[site])}
        proxy_ssl_name {backend};
        {_special(site, backend)}
        location ~ ^/({_routes(site)})$ {{ proxy_pass https://{backend}:8443; }}
        location / {{ return 403; }}
    }}
"""
    return (text + "}\n").encode()


def _authority(name: str) -> str:
    host = name.replace(".", r"\.")
    return f"""if ($http_host !~ "^{host}(:443)?$") {{ return 403; }}
        if ($ssl_server_name != "{name}") {{ return 403; }}"""


def _routes(site: str) -> str:
    static = r"|index[.]html|favicon[.]ico|assets/.+"
    if site == "sso":
        return (static + r"|login|profile|connect/(authorize|token)|[.]well-known/(openid-configuration|jwks([.]json)?)"
                r"|auth/(apps|context|login|logout|session|profile(/(logins|password|devices(/[a-fA-F0-9-]+/logout)?))?)")
    return (static + r"|options[.]svg|_app[.]config[.]js|(js|jse|css|svg|png|jpg|webp|woff2?|ttf)/.+"
            r"|bff/(login|callback|logout|activity|profile|portal|user(/(apps|workbench))?)"
            f"|api/{site}/.+")


def _special(site: str, backend: str) -> str:
    if site == "sso":
        return f"""location ~ ^/icons/(IAM|File)[.]svg$ {{
            limit_except GET {{ deny all; }}
            proxy_pass https://{backend}:8443;
        }}"""
    routes = f"""location = /bff/backchannel-logout {{
            if ($request_method != POST) {{ return 403; }}
            access_log /dev/stdout logout;
            proxy_pass https://{backend}:8443;
        }}"""
    if site == "file":
        # Select a regular internal location so Nginx checks Content-Length before proxying.
        # Strip the private prefix at the fixed upstream. GET /api/file/files keeps the 1 MiB limit.
        routes += f"""
        if ($upload) {{ rewrite ^ /_upload$uri last; }}
        location ^~ /_upload/ {{
            internal;
            client_max_body_size 32m;
            proxy_request_buffering off;
            proxy_pass https://{backend}:8443/;
        }}"""
    return routes


def _docker(*args: str) -> str:
    result = subprocess.run(["docker", *args], capture_output=True, timeout=120)
    if result.returncode:
        raise ValueError("入口容器操作失败")
    return result.stdout.decode().strip()


@dataclass(frozen=True)
class Gate:
    """Validate a sealed version on B. The trust anchor is independent of the candidate."""

    root: Path
    network: str
    edge: str
    trust: Path
    indexes: Mapping[str, str]
    port: int = 443

    def __post_init__(self) -> None:
        expected = dict(self.indexes)
        if set(expected) != set(HOSTS[1:]) or any(
                not re.fullmatch("[0-9a-f]{64}", value) or value == hashlib.sha256(b"").hexdigest()
                for value in expected.values()):
            raise ValueError("三站首页摘要清单不符")
        object.__setattr__(self, "indexes", MappingProxyType(expected))

    def check(self, version: str) -> bytes:
        config = render(version)
        directory = self.root / "entry" / version
        files = ("nginx.conf", "fullchain.pem", "privkey.pem", "upstream-ca.pem")
        if (directory.is_symlink() or any((directory / name).is_symlink() for name in files)
                or (directory / "privkey.pem").stat().st_mode & 0o077
                or (directory / "nginx.conf").read_bytes() != config):
            raise ValueError("入口版本或站点组合不符")
        cert = subprocess.check_output(["openssl", "x509", "-in", directory / "fullchain.pem", "-outform", "DER"])
        image = _docker("image", "inspect", "-f", "{{.Id}}", IMAGE)
        if image != _docker("inspect", "-f", "{{.Image}}", self.edge):
            raise ValueError("入口镜像不符")
        path = f"/entry/{version}/nginx.conf"
        _docker("exec", self.edge, "nginx", "-t", "-c", path)
        # nginx -t cannot verify a live upstream's TLS name or the client-facing chain.
        shadow = _docker("run", "--pull=never", "-d", "--network", self.network, "-p", "127.0.0.1::443",
                         "-v", f"{self.root}/entry:/entry:ro", "--entrypoint", "nginx", image,
                         "-c", path, "-g", "daemon off;")
        try:
            port = int(_docker("port", shadow, "443/tcp").split(":")[-1])
            self.probe(cert, port)
        finally:
            _docker("rm", "-f", shadow)
        return cert

    def probe(self, cert: bytes, port: int) -> None:
        context = ssl.create_default_context(cafile=str(self.trust))
        for host in HOSTS:
            deadline = time.monotonic() + 10
            while True:
                connection = http.client.HTTPConnection("127.0.0.1", port, timeout=5)
                try:
                    with socket.create_connection(("127.0.0.1", port), timeout=5) as sock:
                        connection.sock = context.wrap_socket(sock, server_hostname=host)
                        if connection.sock.getpeercert(binary_form=True) != cert:
                            raise ConnectionError("尚未取得候选证书")
                        names = (connection.sock.getpeercert() or {}).get("subjectAltName", ())
                        if set(names) != {("DNS", name) for name in HOSTS}:
                            raise ValueError("证书名称清单不符")
                        connection.request("GET", "/", headers={"Host": host})
                        response = connection.getresponse()
                        if host == APEX:
                            if response.status != 302 or response.getheader("Location") != f"https://{DOMAIN_HOSTS['sso']}/":
                                raise ValueError("门户跳转不符")
                        else:
                            digest = hashlib.sha256()
                            for chunk in iter(lambda: response.read(65536), b""):
                                digest.update(chunk)
                            if response.status != 200 or digest.hexdigest() != self.indexes[host]:
                                raise ValueError(f"{host} 首页不符")
                        break
                except ssl.SSLCertVerificationError:
                    raise ValueError("入口证书校验失败") from None
                except (OSError, http.client.HTTPException):
                    if time.monotonic() >= deadline:
                        raise ValueError("无法确认入口版本") from None
                    time.sleep(.2)
                finally:
                    connection.close()

    def activate(self, version: str) -> None:
        self.update(lambda: version)

    def update(self, prepare: Callable[[], Optional[str]]) -> None:
        with (self.root / "state/deployment.lock").open("a") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            stage = "baseline"
            previous = None
            try:
                current = os.readlink(self.root / "entry/current")
                render(current)
                previous = current
                stage = "issue"
                version = prepare()
                if version is None:
                    self._verify_active(previous)
                    return
                stage = "candidate"
                cert = self.check(version)
                stage = "reload"
                self._switch(version)
                stage = "probe"
                self.probe(cert, self.port)
            except Exception:
                recovery = self._recover(previous, stage)
                raise ValueError(f"stage={stage} recovery={recovery}") from None

    def _recover(self, previous: Optional[str], stage: str) -> str:
        try:
            if previous is None:
                raise ValueError("没有基线")
            if stage in ("reload", "probe"):
                try:
                    self._switch(previous)
                except Exception:
                    # If signalling failed, the old workers may still be serving.
                    if os.readlink(self.root / "entry/current") != previous:
                        raise
            self._verify_active(previous)
            return "restored" if stage == "probe" else "retained"
        except Exception:
            try:
                _docker("stop", self.edge)
                if _docker("inspect", "-f", "{{.State.Running}}", self.edge) == "false":
                    return "closed"
            except Exception:
                pass
            return "close-unconfirmed"

    def _verify_active(self, version: str) -> None:
        current = self.root / "entry" / version / "fullchain.pem"
        leaf = subprocess.check_output(["openssl", "x509", "-in", current, "-outform", "DER"],
                                       stderr=subprocess.DEVNULL)
        self.probe(leaf, self.port)

    def _switch(self, version: str) -> None:
        link = self.root / "entry/.next"
        link.symlink_to(version)
        link.replace(link.with_name("current"))
        _docker("exec", self.edge, "nginx", "-c", "/entry/current/nginx.conf", "-s", "reload")
