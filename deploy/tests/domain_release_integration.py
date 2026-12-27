"""Isolated checks only. No deployment, public DNS or cloud credentials."""
import json
import os
import secrets
import shutil
import tarfile
import ssl
import subprocess
import threading
import unittest
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

from domain_entry_integration import IMAGE, authority, docker, issue
import cloud_apps
import cloud_receive
import staging

PRIVATE = "https://sso.localhost:18443/"
DOMAIN = "https://sso.nekopang.site/"


def discovery(root):
    return json.dumps(dict(issuer=root, authorization_endpoint=root + "connect/authorize",
                           jwks_uri=root + ".well-known/jwks", token_endpoint=root + "connect/token")).encode()


class LocalTLS(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        temp = TemporaryDirectory()
        cls.addClassCleanup(temp.cleanup)
        cls.release = Path(temp.name)
        ca = cls.release / "ca"
        authority(ca)
        cls.ca = ca / "ca.pem"
        for site in ("sso", "iam-admin", "file-admin"):
            (cls.release / site).mkdir()
            (cls.release / site / "index.html").write_text("sample:" + site)

        class Server(BaseHTTPRequestHandler):
            def do_GET(self):
                status, data = cls.responses.get((self.headers["Host"], self.path), (404, b""))
                self.send_response(status)
                self.end_headers()
                self.wfile.write(data)

            def log_message(self, *args):
                pass

        leaf = cls.release / "leaf"
        issue(leaf, ca, *(site + suffix for site in ("sso", "iam", "file")
                          for suffix in (".localhost", ".nekopang.site")), "iam-api", "file-api")
        context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        context.load_cert_chain(leaf / "fullchain.pem", leaf / "privkey.pem")
        server = HTTPServer(("127.0.0.1", 0), Server)
        cls.addClassCleanup(server.server_close)
        server.socket = context.wrap_socket(server.socket, server_side=True)
        cls.port = server.server_port
        threading.Thread(target=server.serve_forever, daemon=True).start()
        cls.addClassCleanup(server.shutdown)

    def serve(self, suffix, issuer):
        type(self).responses = {
            ("sso" + suffix, "/.well-known/openid-configuration"): (200, discovery(issuer)),
            ("sso" + suffix, "/.well-known/jwks"): (200, b'{"keys":[{"kty":"RSA","use":"sig","kid":"sample","n":"sample","e":"AQAB"}]}'),
            ("sso" + suffix, "/"): (200, b"sample:sso"),
            ("iam" + suffix, "/"): (200, b"sample:iam-admin"),
            ("file" + suffix, "/"): (200, b"sample:file-admin"),
        }


def signed_release(root, release, certs, configs):
    info = dict(source=release.name, configs=configs, components={})
    for site in ("sso", "iam-admin", "file-admin"):
        shutil.copytree(root / site, release / site)
        archive = release / (site + ".tar")
        with tarfile.open(archive, "w") as out:
            out.add(release / site / "index.html", "index.html")
        info["components"][site] = cloud_receive.checksum(archive)
    (release / "release.json").write_text(json.dumps(info))
    candidate = release / "candidate.tar.gz"
    with tarfile.open(candidate, "w:gz") as out:
        out.add(release / "release.json", "release.json")
    (release / "message").write_text(cloud_receive.checksum(candidate))
    key = root / "sign"
    subprocess.run(["openssl", "genpkey", "-algorithm", "ED25519", "-out", key], check=True)
    subprocess.run(["openssl", "pkey", "-in", key, "-pubout", "-out", certs / "staging.pub"], check=True)
    subprocess.run(["openssl", "pkeyutl", "-sign", "-rawin", "-inkey", key, "-in", release / "message",
                    "-out", release / "signature"], check=True)


class Sites(LocalTLS):
    def test_status_rejects_drift_from_signed_release_before_contacting_sites(self):
        root = self.release.resolve()
        source = secrets.token_hex(20)
        release = root / source
        release.mkdir()
        certs = root / "certificates"
        certs.mkdir()
        signed_release(root, release, certs, {"Nexus.DbMigrator": "sha256:" + "a"*64, **{
            project: "sha256:" + "b"*64 for project in cloud_apps.PROJECT.values()}})
        (release / "file-admin/index.html").write_text("old release")
        (root / "first-release").write_text("f"*40)
        with patch.multiple(staging, FIRST=root / "first-release", RELEASES=root, APPS=root / "apps.json"), \
                patch.object(cloud_receive, "ROOT", root), self.assertRaisesRegex(ValueError, "site content mismatch"):
            staging.check_running(source)

    def test_discovery_must_match_selected_mode(self):
        self.serve(".nekopang.site", DOMAIN)
        key = ("sso.nekopang.site", "/.well-known/openid-configuration")
        for data in (discovery(PRIVATE), discovery(DOMAIN).replace(
                (DOMAIN + "connect/token").encode(), (PRIVATE + "connect/token").encode()), b"{}"):
            with self.subTest(data=data), self.assertRaises(ValueError):
                self.responses[key] = (200, data)
                cloud_apps.check_site_content(self.release, "domain", self.ca, self.port)

    def test_jwks_must_use_exact_path_and_return_signing_keys(self):
        for mode, suffix, issuer in (("private", ".localhost:18443", PRIVATE), ("domain", ".nekopang.site", DOMAIN)):
            self.serve(suffix, issuer)
            for path in (None, "wrong"):
                doc = json.loads(discovery(issuer))
                if path is None:
                    del doc["jwks_uri"]
                else:
                    doc["jwks_uri"] = issuer + path
                self.responses[("sso" + suffix, "/.well-known/openid-configuration")] = (200, json.dumps(doc).encode())
                with self.subTest(mode=mode, path=path), self.assertRaises(ValueError):
                    cloud_apps.check_site_content(self.release, mode, self.ca, self.port)
            self.serve(suffix, issuer)
            for body in (b'{}', b'{"keys":[]}', b'{"keys":[{}]}', b'{"keys":[{"kty":"RSA","use":"enc"}]}'):
                self.responses[("sso" + suffix, "/.well-known/jwks")] = (200, body)
                with self.subTest(mode=mode, body=body), self.assertRaises(ValueError):
                    cloud_apps.check_site_content(self.release, mode, self.ca, self.port)

    def test_rejects_stale_signing_key_address(self):
        self.serve(".nekopang.site", DOMAIN)
        value = dict(json.loads(discovery(DOMAIN)), jwks_uri=PRIVATE + ".well-known/jwks")
        self.responses[("sso.nekopang.site", "/.well-known/openid-configuration")] = (200, json.dumps(value).encode())
        with self.assertRaises(ValueError):
            cloud_apps.check_site_content(self.release, "domain", self.ca, self.port)

    def test_untrusted_chain_and_single_bad_site_block_confirmation(self):
        self.serve(".nekopang.site", DOMAIN)
        unknown = self.release / "other"
        authority(unknown)
        with self.assertRaises(subprocess.CalledProcessError) as tls:
            cloud_apps.check_site_content(self.release, "domain", unknown / "ca.pem", self.port)
        self.assertEqual(60, tls.exception.returncode)
        for key in list(self.responses):
            for status, body in [(503, b""), (302, self.responses[key][1]), (200, b"old version")]:
                with self.subTest(key=key, status=status), self.assertRaises(ValueError):
                    self.serve(".nekopang.site", DOMAIN)
                    self.responses[key] = (status, body)
                    cloud_apps.check_site_content(self.release, "domain", self.ca, self.port)

    def test_private_domain_and_restored_private(self):
        apps = self.release / "apps.json"
        for mode in ("private", "domain", "private"):
            with self.subTest(mode=mode):
                if mode == "private":
                    self.serve(".localhost:18443", PRIVATE)
                else:
                    self.serve(".nekopang.site", DOMAIN)
                root = PRIVATE if mode == "private" else DOMAIN
                services = {name: {"environment": {"Issuer": root}} for name in cloud_apps.PROJECT}
                services["iam-gateway"]["environment"]["IAM__Home"] = root.replace("sso", "iam")
                services["file-gateway"]["environment"]["File__Home"] = root.replace("sso", "file")
                services["edge"] = {}
                apps.write_text(json.dumps(dict(services=services)))
                with patch.object(cloud_apps, "CERTS", self.release):
                    shutil.copyfile(self.ca, self.release / ("ca.crt" if mode == "private" else "domain-ca.crt"))
                    cloud_apps.check_sites(apps, self.release, port=self.port)


class Runtime(LocalTLS):
    @classmethod
    def setUpClass(cls):
        super().setUpClass()
        root = cls.release.resolve()
        cls.apps = root / ("release" + secrets.token_hex(6) + ".json")
        cls.source = secrets.token_hex(20)
        cls.bundle = root / "releases" / cls.source
        cls.bundle.mkdir(parents=True)
        (root / "state").mkdir()
        (root / "state/first-release").write_text(secrets.token_hex(20))
        (root / "state/staging-active").write_text(cls.source)
        certs = root / "certificates"
        certs.mkdir()
        for name in ("ca.crt", "domain-ca.crt", "trust.pem"):
            shutil.copyfile(cls.ca, certs / name)
        # Docker Desktop container IPs are not reachable from macOS. Route all
        # test requests to the isolated TLS listener, preserving Host and SNI.
        curl = root / "curl"
        curl.write_text(f"""#!/bin/sh
exec {shutil.which('curl')} -q --noproxy '*' --connect-to ::127.0.0.1:{cls.port} "$@"
""")
        curl.chmod(0o700)
        for patcher in (
                patch.dict(os.environ, PATH=str(root) + os.pathsep + os.environ["PATH"]),
                patch.multiple(staging, ROOT=root, APPS=cls.apps, FIRST=root / "state/first-release",
                               ACTIVE=root / "state/staging-active", PREVIOUS=root / "state/staging-pending",
                               RELEASES=root / "releases", CONFIG=root, CERTS=certs),
                patch.multiple(cloud_apps, ROOT=root, CONFIG=root, CERTS=certs),
                patch.object(cloud_receive, "ROOT", root)):
            patcher.start()
            cls.addClassCleanup(patcher.stop)
        cls.prepare_signed_release(root, certs)
        services = {}
        for name, project in cloud_apps.PROJECT.items():
            service = dict(image="nexus/" + project.lower() + ":" + cls.source, environment={"Issuer": DOMAIN})
            if name in staging.SITES_DIR:
                site = staging.SITES_DIR[name]
                service["volumes"] = [f"{cls.bundle}/{site}:/www:ro"]
                if name.endswith("-gateway"):
                    label = "IAM" if name == "iam-gateway" else "File"
                    service["environment"][label + "__Home"] = DOMAIN.replace("sso", label.lower())
            services[name] = service
        services["edge"] = dict(image=IMAGE)
        for service in services.values():
            service.update(networks=["backend"], entrypoint=["sleep", "3600"])
        cls.spec = dict(services=services, networks={"backend": {}})
        cls.apps.write_text(json.dumps(cls.spec))
        (root / "staging-images.json").write_text(json.dumps(dict(nginx=IMAGE)))
        cls.project = ["compose", "-p", "nexus-" + cls.apps.stem, "-f", str(cls.apps)]
        cls.addClassCleanup(docker, *cls.project, "down", "-t", "1")
        docker(*cls.project, "up", "-d", "--no-build")

    @classmethod
    def prepare_signed_release(cls, root, certs):
        image = docker("image", "inspect", "-f", "{{.Id}}", IMAGE)
        configs = {}
        for project in set(cloud_apps.PROJECT.values()) | {"Nexus.DbMigrator"}:
            tag = "nexus/" + project.lower() + ":" + cls.source
            docker("tag", IMAGE, tag)
            cls.addClassCleanup(docker, "image", "rm", tag)
            configs[project] = image
        signed_release(root, cls.bundle, certs, configs)

    def serve_release(self, suffix, issuer):
        self.serve(suffix, issuer)
        self.responses.update({
            ("iam-api:8443", "/api/iam/users"): (401, b""),
            ("file-api:8443", "/api/file/files"): (401, b""),
            ("file-api:8443", "/health"): (200, b"Healthy"),
        })

    def test_release_status_and_recovery(self):
        self.serve_release(".nekopang.site", DOMAIN)
        self.assertEqual(self.source, staging.current())
        staging.check_running(staging.current())
        # Restore the private configuration before the interrupted confirmation is retried.
        self.apps.write_text(json.dumps(self.spec).replace(".nekopang.site/", ".localhost:18443/"))
        docker(*self.project, "up", "-d", "--no-build", "-t", "1")
        self.serve_release(".localhost:18443", PRIVATE)
        staging.PREVIOUS.write_text(self.source)
        self.responses[("file.localhost:18443", "/")] = (200, b"stale")
        with self.assertRaises(ValueError):
            staging.recover()
        self.assertTrue(staging.PREVIOUS.exists())
        self.responses[("file.localhost:18443", "/")] = (200, b"sample:file-admin")
        staging.recover()
        self.assertFalse(staging.PREVIOUS.exists())
        self.assertEqual(self.source, staging.current())


if __name__ == "__main__":
    print("ISOLATED ONLY | loopback HTTPS | no staging delivery", flush=True)
    unittest.main()
