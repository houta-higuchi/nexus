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
        self.backends()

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
        self.assertEqual((200, b"iam-gateway"),
                         request("iam.localhost:18443", sni="iam.localhost", port=port, context=context)[:2])
        with ThreadPoolExecutor(max_workers=1) as pool, socket.create_connection(("127.0.0.1", port), 40) as raw, \
                context.wrap_socket(raw, server_hostname="file.localhost") as active:
            active.sendall(b"POST /api/file/uploads HTTP/1.1\r\nHost: file.localhost:18443\r\n"
                           b"Content-Length: 2\r\nExpect: 100-continue\r\nConnection: close\r\n\r\n")
            self.assertIn(b"100 Continue", active.recv(512))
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
            active.sendall(b"{}")
            self.assertIn(b"200 OK", active.recv(1024))
            waiting.result(timeout=60)


class Recovery(unittest.TestCase):
    def test_private_cutover(self):
        from domain_recovery import Rehearsal

        with ExitStack() as stack:
            sites = Rehearsal(stack)
            sites.prepare()
            sites.switch(True)
            sites.baseline()
            sites.check_release()
            self.assertEqual(302, request("iam.localhost:18443", "/bff/login", port=sites.user_port,
                                          sni="iam.localhost", context=sites.context)[0])


            result = sites.cutover(fault="registration")
            self.assertEqual({"ok": False, "stage": "registration", "access": "private"}, result)
            sites.prove_write()
            self.recheck_failure(sites)

    def recheck_failure(self, sites):
        with self.assertLogs("recovery", level="ERROR") as alerts:
            result = sites.cutover(fault="recheck")
        self.assertEqual({"ok": False, "stage": "recheck", "access": "maintenance"}, result)
        self.assertIn("recovery=closed", alerts.output[0])
        for host in ("iam.localhost", "file.localhost"):
            with socket.create_connection(("127.0.0.1", sites.user_port), 20) as probe, \
                    self.assertRaises((ConnectionResetError, ssl.SSLEOFError)):
                sites.context.wrap_socket(probe, server_hostname=host)
        sites.resume()


if __name__ == "__main__":
    unittest.main()
