"""Opt-in, local certificate rotation tests using a dedicated Docker network."""
import fcntl
import json
import secrets
import select
import socket
import socketserver
import ssl
import subprocess
import sys
import threading
import unittest
from dataclasses import replace

import domain_entry_integration as sample
import domain_renew
from domain_entry import Gate, render


class Rotation(sample.Entry):
    @classmethod
    def setUpClass(cls):
        super().setUpClass()
        sample.authority(cls.root / "browser")
        sample.authority(cls.root / "backend")
        cls.backends()
        (cls.root / "state").mkdir()
        (cls.entry / "webroot").mkdir()
        first = cls.entry / "initial"
        sample.issue(first, cls.root / "browser", *sample.NAMES)
        (first / "nginx.conf").write_bytes(render("initial"))
        (first / "upstream-ca.pem").write_bytes((cls.root / "backend/ca.pem").read_bytes())
        (cls.entry / "current").symlink_to("initial")
        edge = cls.start("-v", f"{cls.entry}:/entry:ro", "-p", "127.0.0.1::443",
                         "--entrypoint", "nginx", sample.IMAGE, "-c", "/entry/current/nginx.conf",
                         "-g", "daemon off;")
        port = int(sample.docker("port", edge, "443/tcp").split(":")[-1])
        cls.gate = Gate(cls.root, cls.network, edge, cls.root / "browser/ca.pem", sample.INDEXES, port)

    def test_unchanged_lineage_keeps_version(self):
        current = self.entry / "current"
        before = current.resolve()
        domain_renew.renew(self.gate, lambda: before)
        self.assertEqual(before, current.resolve())

    def test_publishing_excludes_renewal(self):
        with (self.root / "state/deployment.lock").open("a") as publishing:
            fcntl.flock(publishing, fcntl.LOCK_EX | fcntl.LOCK_NB)
            with self.assertRaises(BlockingIOError):
                domain_renew.renew(self.gate, lambda: self.fail("并发签发"))
            with self.assertRaises(BlockingIOError):
                self.gate.activate("initial")

    def test_signing_failure(self):
        before = (self.entry / "current/fullchain.pem").read_bytes()

        def unavailable():
            with self.assertRaises(BlockingIOError):
                self.gate.activate("initial")
            with (self.root / "state/deployment.lock").open("a") as publishing:
                with self.assertRaises(BlockingIOError):
                    fcntl.flock(publishing, fcntl.LOCK_EX | fcntl.LOCK_NB)
            raise OSError("sensitive exception text")

        with self.assertLogs("domain-renew", "ERROR") as events:
            with self.assertRaises(ValueError):
                domain_renew.renew(self.gate, unavailable)
        self.assertIn("stage=issue recovery=retained", events.output[0])
        self.assertNotIn("sensitive", str(events.output))
        self.verify(before)

    def test_reload_failure(self):
        before = (self.entry / "current/fullchain.pem").read_bytes()
        candidate = self.root / "reload"
        sample.issue(candidate, self.root / "browser", *sample.NAMES)
        sample.docker("exec", self.gate.edge, "mv", "/run/nginx.pid", "/run/original.pid")
        try:
            with self.assertLogs("domain-renew", "ERROR") as events:
                with self.assertRaises(ValueError):
                    domain_renew.renew(self.gate, lambda: candidate)
            self.assertIn("stage=reload recovery=retained", events.output[0])
            self.verify(before)
        finally:
            sample.docker("exec", self.gate.edge, "mv", "/run/original.pid", "/run/nginx.pid")

    def test_probe_failure(self):
        before = (self.entry / "current/fullchain.pem").read_bytes()
        candidate = self.root / "probe"
        sample.issue(candidate, self.root / "browser", *sample.NAMES)
        expected = ssl.PEM_cert_to_DER_cert((candidate / "fullchain.pem").read_text())
        observed = threading.Event()
        target = ("127.0.0.1", self.gate.port)
        context = ssl.create_default_context(cafile=str(self.gate.trust))

        class Fault(socketserver.BaseRequestHandler):
            # Drop only the production probe while the real ingress serves the new leaf.
            def handle(self):
                with socket.create_connection(target, timeout=5) as sock:
                    with context.wrap_socket(sock, server_hostname=sample.NAMES[0]) as tls:
                        if tls.getpeercert(binary_form=True) == expected:
                            observed.set()
                            return
                with socket.create_connection(target, timeout=5) as upstream:
                    pair = (self.request, upstream)
                    while True:
                        ready, _, _ = select.select(pair, [], [], 5)
                        if not ready:
                            return
                        for source in ready:
                            data = source.recv(65536)
                            if not data:
                                return
                            pair[1 - pair.index(source)].sendall(data)

        with socketserver.TCPServer(("127.0.0.1", 0), Fault) as proxy:
            threading.Thread(target=proxy.serve_forever, daemon=True).start()
            try:
                gate = replace(self.gate, port=proxy.server_address[1])
                with self.assertLogs("domain-renew", "ERROR") as events:
                    with self.assertRaises(ValueError):
                        domain_renew.renew(gate, lambda: candidate)
                self.assertTrue(observed.is_set())
                self.assertIn("stage=probe recovery=restored", events.output[0])
                self.verify(before)
            finally:
                proxy.shutdown()

    def test_no_valid_version_closes_listener(self):
        edge = sample.docker("run", "--pull=never", "-d", "--network", self.network, "-p", "127.0.0.1::443",
                             "-v", f"{self.entry}:/entry:ro", "--entrypoint", "nginx", sample.IMAGE,
                             "-c", "/entry/current/nginx.conf", "-g", "daemon off;")
        self.addCleanup(sample.docker, "rm", "-f", edge)
        port = int(sample.docker("port", edge, "443/tcp").split(":")[-1])
        gate = replace(self.gate, edge=edge, port=port, trust=self.root / "backend/ca.pem")
        with self.assertLogs("domain-renew", "ERROR") as events:
            with self.assertRaises(ValueError):
                domain_renew.renew(gate, lambda: self.root / "missing")
        self.assertIn("recovery=closed", events.output[0])
        self.assertEqual("false", sample.docker("inspect", "-f", "{{.State.Running}}", edge))
        with self.assertRaises(OSError):
            socket.create_connection(("127.0.0.1", port), timeout=3).close()

    def test_certbot(self):
        network = "renew-" + secrets.token_hex(5)
        docker = sample.docker
        docker("network", "create", "--internal", network)
        self.addCleanup(docker, "network", "rm", network)
        aliases = [arg for host in sample.NAMES for arg in ("--alias", host)]
        docker("network", "connect", *aliases, network, self.gate.edge)
        self.addCleanup(docker, "network", "disconnect", network, self.gate.edge)
        ca = self.root / "pebble"
        sample.authority(ca)
        server = self.root / "server"
        sample.issue(server, ca, "pebble")
        config = {
            "listenAddress": "0.0.0.0:14000",
            "managementListenAddress": "0.0.0.0:15000",
            "certificate": "/server/fullchain.pem", "privateKey": "/server/privkey.pem",
            "httpPort": 80, "tlsPort": 5001,
            "profiles": {"default": {"description": "test", "validityPeriod": 7776000}},
        }
        (server / "config.json").write_text(json.dumps({"pebble": config}))
        pebble = docker("run", "--pull=never", "-d", "--network", network, "--network-alias", "pebble",
                        "-v", f"{server}:/server:ro", "-e", "PEBBLE_VA_NOSLEEP=1",
                        "-e", "PEBBLE_VA_ALWAYS_VALID=0", "-e", "PEBBLE_WFE_NONCEREJECT=0",
                        "ghcr.io/letsencrypt/pebble@sha256:0c81f05db371f436c97fb894bd6d2ab8fc9c8e2ce40f8bef8a8e15941bcd75ef",
                        "-config", "/server/config.json")
        self.addCleanup(docker, "rm", "-f", pebble)
        private = self.root / "certbot"
        private.mkdir(mode=0o700)
        client = docker("run", "--pull=never", "-d", "--network", network,
                        "-v", f"{ca}/ca.pem:/ca.pem:ro", "-e", "REQUESTS_CA_BUNDLE=/ca.pem",
                        "-v", f"{private}:/etc/letsencrypt", "-v", f"{self.entry}/webroot:/webroot",
                        "--entrypoint", "sleep",
                        "certbot/certbot@sha256:9626d72120577cf72da4fc7948806e9993598981720a4cbe04340a502468d67b", "1200")
        self.addCleanup(docker, "rm", "-fv", client)
        root = docker("exec", client, "python", "-c",
                      "import requests; print(requests.get('https://pebble:15000/roots/0', timeout=5).text)")
        with self.gate.trust.open("a") as f:
            print(root, file=f)
        args = ["--non-interactive", "--server", "https://pebble:14000/dir", "--cert-name", sample.NAMES[0]]
        docker("exec", client, "certbot", "certonly", *args, "--agree-tos", "--register-unsafely-without-email",
               "--webroot", "-w", "/webroot", "-d", ",".join(sample.NAMES))
        lineage = private / "live" / sample.NAMES[0]
        before = (lineage / "cert.pem").read_bytes()

        command = ["docker", "exec", client, "certbot", "renew", *args, "--no-random-sleep-on-renew"]
        # A changed lineage without a verified handoff is never deployed.
        with self.assertLogs("domain-renew", "ERROR") as events, self.assertRaises(ValueError):
            domain_renew.renew(self.gate, lambda: domain_renew.certbot(private, command, self.gate))
        self.assertIn("stage=issue recovery=retained", events.output[0])
        self.assertFalse((private / "deployed").exists())
        self.verify((self.entry / "initial/fullchain.pem").read_bytes())

        # Install the first certonly result explicitly. A normal renew is not yet due.
        domain_renew.renew(self.gate, lambda: lineage)
        initial = (self.entry / "current").resolve()
        domain_renew.renew(self.gate, lambda: domain_renew.certbot(private, command, self.gate))
        self.assertFalse((private / "deployed").exists())
        self.assertEqual(initial, (self.entry / "current").resolve())
        self.verify(before)

        command.append("--force-renewal")
        domain_renew.renew(self.gate, lambda: domain_renew.certbot(private, command, self.gate))
        self.assertEqual((private / "deployed/fullchain.pem").read_bytes(),
                         (lineage / "fullchain.pem").read_bytes())
        after = (lineage / "cert.pem").read_bytes()
        self.assertNotEqual(before, after)
        self.assertTrue(list((private / "accounts").rglob("private_key.json")))
        mounts = json.loads(docker("inspect", "-f", "{{json .Mounts}}", self.gate.edge))
        self.assertEqual([("/entry", False)], [(m["Destination"], m["RW"]) for m in mounts])
        self.assertEqual("", docker("exec", self.gate.edge, "find", "/entry", "-name", "private_key.json"))
        self.verify(after)
        broken = self.root / "incomplete"
        broken.mkdir(mode=0o700)
        (broken / "fullchain.pem").write_bytes(after)
        (broken / "privkey.pem").write_bytes((lineage / "privkey.pem").read_bytes())
        for reason in ("missing intermediate", "wrong key"):
            if reason == "wrong key":
                (broken / "fullchain.pem").write_bytes((lineage / "fullchain.pem").read_bytes())
                (broken / "privkey.pem").write_bytes((self.entry / "initial/privkey.pem").read_bytes())
            with self.assertLogs("domain-renew", "ERROR") as events:
                with self.assertRaises(ValueError, msg=reason):
                    domain_renew.renew(self.gate, lambda: broken)
            self.assertIn("stage=candidate recovery=retained", events.output[0])
            self.verify(after)

        trust = self.root / "renewed.pem"
        trust.write_text(root + "\n")
        profile = self.root / "firefox"
        subprocess.run([sys.executable, "-I", "-B", "-S", sample.DEPLOY / "firefox_profile.py",
                        profile, trust], check=True)
        subprocess.run(["node", sample.DEPLOY / "tests/domain_browser.cjs", profile, str(self.gate.port)],
                       check=True, timeout=240)

    def verify(self, pem):
        expected = ssl.PEM_cert_to_DER_cert(pem.decode().split("-----END CERTIFICATE-----")[0]
                                           + "-----END CERTIFICATE-----")
        context = ssl.create_default_context(cafile=str(self.gate.trust))
        for host, body in zip(sample.NAMES, (None, b"auth-server", b"iam-gateway", b"file-gateway")):
            with socket.create_connection(("127.0.0.1", self.gate.port), timeout=5) as sock:
                with context.wrap_socket(sock, server_hostname=host) as tls:
                    self.assertEqual(expected, tls.getpeercert(binary_form=True))
                    cert = tls.getpeercert()
                    self.assertCountEqual([("DNS", name) for name in sample.NAMES], cert["subjectAltName"])
                    print(host, cert["serialNumber"], cert["notBefore"], cert["notAfter"])
            status, value, headers = sample.request(host, port=self.gate.port, context=context)
            if body:
                self.assertEqual((200, body), (status, value))
            else:
                self.assertEqual((302, "https://sso.nekopang.site/"), (status, headers["Location"]))

    def test_extra_names_rejected(self):
        candidate = self.entry / "extra"
        sample.issue(candidate, self.root / "browser", *sample.NAMES, "*.nekopang.site")
        (candidate / "nginx.conf").write_bytes(render("extra"))
        (candidate / "upstream-ca.pem").write_bytes((self.root / "backend/ca.pem").read_bytes())
        with self.assertRaises(ValueError):
            self.gate.activate("extra")


if __name__ == "__main__":
    unittest.main()
