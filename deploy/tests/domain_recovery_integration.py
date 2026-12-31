"""Opt-in, offline recovery rehearsal. Only disposable loopback resources."""
import fcntl
import socket
import ssl
import time
import unittest
from contextlib import ExitStack
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from tempfile import TemporaryDirectory

from domain_entry_integration import Entry, IMAGE, authority, docker, issue, request, site_ssh
from domain_recovery import maintenance, drain
from cloud_apps import ingress


class Publication(unittest.TestCase):
    def test_publication_and_entry_mutations_exclude_each_other(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "state").mkdir()
            (root / "releases").mkdir()
            for path in ("state/deployment.lock", "releases/.receive-lock"):
                with (root / path).open("a") as other:
                    with maintenance(root), self.assertRaises(BlockingIOError):
                        fcntl.flock(other, fcntl.LOCK_EX | fcntl.LOCK_NB)
                    fcntl.flock(other, fcntl.LOCK_EX | fcntl.LOCK_NB)
                    with self.assertRaises(BlockingIOError), maintenance(root):
                        self.fail("concurrent change accepted")


class Drain(Entry):
    def test_private_quiesce(self):
        authority(self.root / "browser")
        authority(self.root / "backend")
        # The sample HTTPS upstream must consume every byte before acknowledging the PUT.
        backend = self.root / "upstream"
        issue(backend, self.root / "backend", "auth-server", "iam-gateway", "file-gateway")
        (backend / "nginx.conf").write_text("""
events {}
http {
    access_log off;
    server {
        listen 8443 ssl;
        ssl_certificate /site/fullchain.pem;
        ssl_certificate_key /site/privkey.pem;
        location / { return 200 ready; }
        location /api/file/uploads/ {
            root /tmp;
            client_max_body_size 32m;
            dav_methods PUT;
            create_full_put_path on;
        }
    }
}
""")
        self.start("--network-alias", "auth-server", "--network-alias", "iam-gateway",
                   "--network-alias", "file-gateway", "-v", f"{backend}:/site:ro", "--entrypoint",
                   "nginx", IMAGE, "-c", "/site/nginx.conf", "-g", "daemon off;")

        context = ssl.create_default_context(cafile=str(self.root / "browser/ca.pem"))
        path = self.root / "private.conf"
        path.write_bytes(ingress())
        mounts = ["-v", f"{path}:/etc/nginx/nginx.conf:ro", "-v", f"{self.root}/backend/ca.pem:/run/ca.pem:ro"]
        for site in ("sso", "iam", "file"):
            issue(self.root / site, self.root / "browser", site + ".localhost")
            mounts += ["-v", f"{self.root}/{site}/fullchain.pem:/run/{site}.crt:ro",
                       "-v", f"{self.root}/{site}/privkey.pem:/run/{site}.key:ro"]
        sshd, port = site_ssh(self.stack, self.root, self.network)
        edge = docker("run", "--pull=never", "-d", "--network", f"container:{sshd}", *mounts,
                      "--entrypoint", "nginx", IMAGE, "-g", "daemon off;")
        self.stack.callback(docker, "rm", "-f", edge)
        self.assertEqual((200, b"ready"),
                         request("iam.localhost:18443", sni="iam.localhost", port=port, context=context)[:2])
        part = "/api/file/uploads/8fe7584d-9f0d-4755-9176-d318445d8d53/parts/1"
        body = b"upload" * 180000
        with ThreadPoolExecutor(max_workers=1) as pool, socket.create_connection(("127.0.0.1", port), 40) as raw, \
                context.wrap_socket(raw, server_hostname="file.localhost") as active:
            active.sendall((f"PUT {part} HTTP/1.1\r\nHost: file.localhost:18443\r\n"
                            f"Content-Length: {len(body)}\r\nExpect: 100-continue\r\nConnection: close\r\n\r\n").encode())
            self.assertIn(b"100 Continue", active.recv(512))
            active.sendall(body[:4096])
            waiting = pool.submit(drain, edge)
            deadline = time.monotonic() + 30
            while time.monotonic() < deadline:
                try:
                    with socket.create_connection(("127.0.0.1", port), 5) as probe, \
                            context.wrap_socket(probe, server_hostname="iam.localhost"):
                        time.sleep(.2)
                except (ConnectionResetError, ssl.SSLEOFError):
                    break
            else:
                self.fail("new logins still possible")
            self.assertFalse(waiting.done())
            active.sendall(body[4096:])
            self.assertIn(b"201 Created", active.recv(1024))
            waiting.result(timeout=60)
        docker("start", edge)
        status, saved, _ = request("file.localhost:18443", part, sni="file.localhost", port=port, context=context)
        self.assertEqual(200, status)
        self.assertEqual(body, saved)


class Release(unittest.TestCase):
    def test_stale_host_assembly_is_rejected(self):
        from domain_recovery import Rehearsal
        from domain_sso import RUNTIME
        with ExitStack() as stack:
            sites = Rehearsal(stack)
            sites.freeze_release()
            sites.root.joinpath("Nexus.File.Worker.tar").touch()
            container = docker("run", "--pull=never", "-d", "--network", "none", "-w", "/app",
                               "-v", f"{sites.root}/Nexus.File.Worker.tar:/run/app.tar:ro",
                               "-e", "Issuer=https://sso.localhost:18443/", RUNTIME, "sleep", "120")
            stack.callback(docker, "rm", "-fv", container)
            docker("exec", container, "sh", "-ec", "echo old > /app/Nexus.File.Worker.dll")
            with self.assertRaisesRegex(ValueError, "assembly"):
                sites.check_host("file-worker", container, "private")


class Recovery(unittest.TestCase):
    def test_private_cutover(self):
        from domain_recovery import Rehearsal

        with ExitStack() as stack:
            sites = Rehearsal(stack)
            sites.prepare()
            sites.switch(True)
            sites.baseline()
            sites.check_release()
            # Swap only the disposable tmpfs file, never alter the mapped inode or source build.
            worker = sites.services["file-worker"]
            dll = "Nexus.File.Worker.dll"
            docker("exec", worker, "mv", dll, "original")
            try:
                docker("exec", worker, "sh", "-ec", "echo stale > " + dll)
                with self.assertRaisesRegex(ValueError, "assembly"):
                    sites.check_release()
            finally:
                docker("exec", worker, "mv", "original", dll)
            self.assertEqual(302, request("iam.localhost:18443", "/bff/login", port=sites.user_port,
                                          sni="iam.localhost", context=sites.context)[0])

            result = sites.cutover(fault="registration")
            self.assertEqual({"ok": False, "stage": "registration", "access": "private"}, result)
            sites.prove_write()
            self.recheck_failure(sites)
            self.entry_failure(sites)
            self.success(sites)

    def success(self, sites):
        result = sites.cutover()
        self.assertEqual({"ok": True, "stage": "verified", "access": "domain"}, result)
        sites.prove_write()

    def entry_failure(self, sites):
        result = sites.cutover(fault="entry")
        self.assertEqual({"ok": False, "stage": "entry", "access": "private"}, result)
        sites.prove_write()

    def recheck_failure(self, sites):
        with self.assertLogs("recovery", level="ERROR") as alerts:
            result = sites.cutover(fault="recheck")
        self.assertEqual({"ok": False, "stage": "recheck", "access": "maintenance"}, result)
        self.assertIn("recovery=closed", alerts.output[0])
        for host in ("iam.localhost", "file.localhost"):
            with socket.create_connection(("127.0.0.1", sites.user_port), 20) as probe, \
                    self.assertRaises((ConnectionResetError, ssl.SSLEOFError)):
                sites.context.wrap_socket(probe, server_hostname=host)
        index = sites.site_dir("file-admin") / "index.html"
        index.write_bytes((sites.release / "file-admin/index.html").read_bytes())
        sites.resume()


if __name__ == "__main__":
    unittest.main()
